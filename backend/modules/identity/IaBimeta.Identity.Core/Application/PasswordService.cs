using IaBimeta.Audit.Contracts;
using IaBimeta.Audit.Contracts.Commands;
using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Contracts;
using IaBimeta.Tenancy.Contracts.Queries;

namespace IaBimeta.Identity.Application;

/// <summary>O token de redefinição EM CLARO, entregue uma única vez a quem o emitiu (nunca registrado em log nem em auditoria).</summary>
public sealed record PasswordResetIssued(string Token, DateTimeOffset ExpiresAt);

/// <summary>O token de primeiro acesso do administrador inicial (mostrado uma vez). <see cref="Reissued"/>: a conta já existia e o token anterior foi invalidado.</summary>
public sealed record FirstAdministratorIssued(string Token, DateTimeOffset ExpiresAt, bool Reissued);

/// <summary>
/// Senha e sessões, sobre o MESMO mecanismo de autenticação (sessões revogáveis, hash PBKDF2, bloqueio por tentativas): trocar a própria senha, redefinir senha por token de uso único e revogar sessões.
/// <list type="bullet">
/// <item>Trocar: o usuário autenticado informa a senha atual. Erro na senha atual conta no mesmo bloqueio do login. Ao trocar, as OUTRAS sessões do usuário são revogadas (a atual continua).</item>
/// <item>Redefinir: não há serviço de e-mail, então o token é emitido por um administrador (ou pelo operador, com contexto de sistema), tem expiração curta e vale uma vez. Quem o usa não está autenticado: a resposta a qualquer
/// falha (tenant, e-mail ou token errados, expirado, já usado, revogado) é a mesma, e as tentativas têm bloqueio próprio por e-mail. Ao redefinir, TODAS as sessões do usuário são revogadas.</item>
/// </list>
/// Nenhum segredo (senha, token) vai para auditoria ou exceção.
/// </summary>
public sealed class PasswordService
{
    private static readonly TimeSpan MinResetLifetime = TimeSpan.FromMinutes(1);
    private static readonly TimeSpan MaxResetLifetime = TimeSpan.FromHours(24);

    /// <summary>E071-08-03: quantas vezes a senha atual é (re)validada quando a credencial muda entre a validação e a efetivação (a primeira validação conta). Limite pequeno: a contenção real é rara e nunca vira laço.</summary>
    private const int MaxRevalidations = 3;

    private readonly ITenantDirectory _tenants;
    private readonly IAuthenticationStore _store;
    private readonly IGrantRepository _grants;
    private readonly IOrganizationDirectory _organizations;
    private readonly PasswordHasher _hasher;
    private readonly IdentityOptions _options;
    private readonly TimeProvider _clock;
    private readonly IAuditWriter _audit;
    private readonly IRequestContextAccessor _context;
    private readonly UserAdminService _admin;
    private readonly IUserAdminStore _adminStore;
    private readonly UserAdmissionGuard _guard;

    public PasswordService(
        ITenantDirectory tenants,
        IAuthenticationStore store,
        IGrantRepository grants,
        IOrganizationDirectory organizations,
        PasswordHasher hasher,
        IdentityOptions options,
        TimeProvider clock,
        IAuditWriter audit,
        IRequestContextAccessor context,
        UserAdminService admin,
        IUserAdminStore adminStore,
        UserAdmissionGuard guard)
    {
        _admin = admin;
        _adminStore = adminStore;
        _guard = guard;
        _tenants = tenants;
        _store = store;
        _grants = grants;
        _organizations = organizations;
        _hasher = hasher;
        _options = options;
        _clock = clock;
        _audit = audit;
        _context = context;
    }

    private LoginThrottlePolicy Policy => new(_options.MaxFailedLogins, _options.FailedLoginWindow, _options.LockoutDuration);

    private TimeSpan ResetLifetime => _options.PasswordResetLifetime < MinResetLifetime ? MinResetLifetime : _options.PasswordResetLifetime > MaxResetLifetime ? MaxResetLifetime : _options.PasswordResetLifetime;

    private static string ResetKey(string normalizedEmail) => "reset:" + normalizedEmail;

    // Troca pelo próprio usuário

    /// <summary>O usuário autenticado troca a própria senha, informando a atual. As outras sessões dele são revogadas; a atual continua.</summary>
    /// <exception cref="AuthenticationRequiredException">O contexto não tem usuário autenticado.</exception>
    /// <exception cref="IdentityValidationException">Senha atual errada, nova senha fora da política ou igual à atual.</exception>
    /// <exception cref="LoginThrottledException">Erros demais na senha atual: bloqueado por um tempo (o mesmo bloqueio do login).</exception>
    public async Task ChangeOwnPasswordAsync(string? currentPassword, string? newPassword, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        var principal = contexto.RequirePrincipal();
        var tenantId = contexto.TenantId;
        var agora = _clock.GetUtcNow();

        var usuario = await _store.FindUserByIdAsync(tenantId, principal.UserId, cancellationToken)
            ?? throw new IdentityResourceNotFoundException("Usuário");

        var chave = usuario.Email;
        var contagem = await _store.FindLoginThrottleAsync(tenantId, chave, cancellationToken);
        if (contagem is not null && contagem.IsLockedAt(agora))
        {
            throw new LoginThrottledException(contagem.LockedUntil!.Value - agora);
        }

        // A política da nova senha vale antes de gastar CPU com o hash da atual.
        PasswordPolicy.Validate(newPassword);

        // E071-08-03: a validação da senha atual (PBKDF2, FORA de qualquer trava) fica VINCULADA à efetivação: a troca leva o hash contra o qual a senha foi validada, a situação cadastral lida e a exigência de a sessão que autorizou
        // a operação continuar viva, e o armazenamento confere os três SOB a trava de linha do usuário. Se a credencial foi substituída entre a validação e a trava (redefinição, outra troca, regravação técnica), a troca não grava nada e
        // a senha é REVALIDADA contra o hash vigente (um número pequeno de vezes): se ainda confere, a troca prossegue (a serialização é equivalente a esta operação ter vindo depois); se já não confere, o resultado é o mesmo da
        // operação ter chegado depois da substituição (senha atual errada). Nenhuma validação obsoleta sobrescreve uma credencial mais nova.
        string? novoHash = null;
        for (var tentativa = 0; ; tentativa++)
        {
            var verificacao = PasswordPolicy.IsWithinLimits(currentPassword)
                ? _hasher.Verify(currentPassword!, usuario.PasswordHash)
                : PasswordVerification.Failed;
            if (verificacao == PasswordVerification.Failed)
            {
                var bloqueou = await _store.RecordLoginFailureAsync(tenantId, chave, agora, Policy, cancellationToken);
                await _audit.WriteAsync(new AuditEntry("identity.password.change", "user", usuario.Id.ToString(), AuditOutcome.Denied), cancellationToken);
                if (bloqueou)
                {
                    await _audit.WriteAsync(new AuditEntry("identity.login.lockout", "user", usuario.Id.ToString(), AuditOutcome.Denied), cancellationToken);
                }

                throw new IdentityValidationException("A senha atual não confere.");
            }

            if (string.Equals(currentPassword, newPassword, StringComparison.Ordinal))
            {
                throw new IdentityValidationException("A nova senha deve ser diferente da atual.");
            }

            // E071-06-04: o hash novo, a revogação das outras sessões e dos tokens, o zeramento do bloqueio e os eventos de sucesso confirmam numa ÚNICA transação local (sem a trava de admissão do tenant: nada aqui muda vagas nem
            // autoridade). Antes, a interrupção entre a gravação do hash e o evento direto deixava a credencial alterada sem obrigação durável de auditoria (e, entre o hash e a revogação, as sessões antigas vivas com a senha nova). O
            // evento sai da outbox pelo Worker (idempotente pelo Id), nunca contém senha nem hash, e uma alteração desfeita não deixa evento. As negações acima continuam diretas.
            var instante = _clock.GetUtcNow();
            novoHash ??= _hasher.Hash(newPassword!); // calculado uma vez, também fora da seção crítica
            var hashCalculado = novoHash;
            var resultado = await _store.ReplaceCredentialAsync(
                new CredentialChange(
                    tenantId, usuario.Id, () => hashCalculado, null, principal.SessionId, new[] { chave }, agora,
                    PendingAudit.Create(tenantId, new AuditEntry("identity.password.change", "user", usuario.Id.ToString(), AuditOutcome.Success), principal.UserId, contexto.Origin, instante),
                    PendingAudit.Create(tenantId, new AuditEntry("identity.session.revoke-others", "user", usuario.Id.ToString(), AuditOutcome.Success), principal.UserId, contexto.Origin, instante),
                    ExpectedPasswordHash: usuario.PasswordHash,
                    ExpectedStatus: UserStatus.Active,
                    RequireKeptSessionActive: true),
                cancellationToken);
            if (resultado.Applied)
            {
                return;
            }

            if (resultado.Failure == CredentialChangeFailure.StateChanged)
            {
                // O usuário foi desativado, ou a sessão que autorizou a troca foi revogada, depois da validação: a operação já não tem autoridade (nada foi gravado).
                await _audit.WriteAsync(new AuditEntry("identity.password.change", "user", usuario.Id.ToString(), AuditOutcome.Denied), cancellationToken);
                throw new AuthenticationRequiredException();
            }

            if (resultado.Failure != CredentialChangeFailure.CredentialChanged || tentativa + 1 >= MaxRevalidations)
            {
                // Contenção esgotada (a senha ainda conferia a cada validação): nada foi gravado, sem contar falha de senha, com a negação na trilha.
                await _audit.WriteAsync(new AuditEntry("identity.password.change", "user", usuario.Id.ToString(), AuditOutcome.Denied), cancellationToken);
                throw new IdentityValidationException("A credencial foi alterada por outra operação. Tente novamente.");
            }

            usuario = await _store.FindUserByIdAsync(tenantId, principal.UserId, cancellationToken)
                ?? throw new IdentityResourceNotFoundException("Usuário");
        }
    }

    // Emissão (administrador ou operador)

    /// <summary>
    /// O administrador (gestão de usuários da organização) emite o token de redefinição de um usuário que tem acesso à organização. Os tokens anteriores ainda não usados do usuário são revogados. Quem tem só gestão da
    /// organização não redefine a senha de quem tem acesso ao tenant inteiro.
    /// </summary>
    /// <exception cref="IdentityResourceNotFoundException">A organização ou o usuário não existem ou não são visíveis.</exception>
    /// <exception cref="AccessDeniedException">Falta a permissão de gerir usuários, ou o alvo tem acesso ao tenant inteiro e quem pede não.</exception>
    public async Task<PasswordResetIssued> IssueResetAsync(Guid organizationId, Guid userId, CancellationToken cancellationToken = default)
    {
        const string operacao = "identity.password.reset.issue";
        var contexto = _context.GetRequired();
        await RequireVisibleOrganizationAsync(contexto, organizationId, cancellationToken);
        await AuditedAccess.RequireAsync(
            _audit, contexto, Permission.UserManage, organizationId,
            operacao, "user", userId.ToString(), cancellationToken);

        var acessos = await _grants.ListAccessAsync(organizationId, cancellationToken);
        var alvo = acessos.Where(a => a.User.Id == userId).ToList();
        if (alvo.Count == 0)
        {
            throw new IdentityResourceNotFoundException("Usuário");
        }

        // 07.1 B1: a autoridade de quem emite e a do alvo são relidas DENTRO da trava de admissão, e o token e o evento de auditoria entram na MESMA transação. Antes a verificação rodava sem a trava: uma operação concorrente que tirasse a
        // autoridade do responsável (ou promovesse o alvo acima dele) entre a verificação e a emissão ainda resultava num token válido.
        return await _admin.RunExclusiveAsync(async ct =>
        {
            var atual = await _admin.RefreshAuthorityAsync(contexto, ct);
            await AuditedAccess.RequireAsync(_audit, atual, Permission.UserManage, organizationId, operacao, "user", userId.ToString(), ct);

            // Quem administra não toma a conta de quem tem mais permissões que ele (escalada de privilégio), nem a própria por esta via: as permissões efetivas do alvo precisam estar cobertas pelas do responsável.
            var detalhe = await _admin.RequireAdministrableAsync(atual, userId, Permission.UserManage, operacao, ct); // 07.1 B2 (R5): operação global (E071-10-01: o alcance estrutural é parte da própria autorização global) (BL-58: também os vínculos do alvo)
            if (!detalhe.Grants.Any(g => g.OrganizationId == organizationId || g.OrganizationId is null))
            {
                throw new IdentityResourceNotFoundException("Usuário");
            }

            if (detalhe.User.Status != UserStatus.Active)
            {
                throw new IdentityValidationException("A redefinição só se aplica a um usuário ativo. Para um usuário pendente, emita o primeiro acesso.");
            }

            var emitido = await IssueAsync(atual.TenantId, userId, atual.Principal?.UserId, ct);
            await _admin.StoreSuccessAsync(atual, operacao, userId, ct); // BL-60: a auditoria registra QUEM emitiu e PARA QUEM, nunca o token
            return emitido;
        }, cancellationToken);
    }

    /// <summary>
    /// O OPERADOR (contexto de sistema, no comando do host) emite o token pelo e-mail, para recuperar uma conta quando nenhum administrador pode fazê-lo (por exemplo, o único administrador esqueceu a senha).
    /// </summary>
    /// <exception cref="AccessDeniedException">O contexto é de um usuário autenticado.</exception>
    /// <exception cref="IdentityResourceNotFoundException">Não há usuário com este e-mail no tenant.</exception>
    public async Task<PasswordResetIssued> IssueResetForOperatorAsync(string? email, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        if (!contexto.IsSystem)
        {
            throw new AccessDeniedException(Permission.UserManage);
        }

        var normalizado = User.NormalizeEmail(email) ?? throw new IdentityValidationException("Informe um e-mail válido.");

        // 07.1 B1 (BL-60): o usuário é relido e o token e o evento entram na MESMA transação (sob a trava). Contexto de sistema não tem autoridade a reler.
        return await _admin.RunExclusiveAsync(async ct =>
        {
            var usuario = await _store.FindUserByEmailAsync(contexto.TenantId, normalizado, ct)
                ?? throw new IdentityResourceNotFoundException("Usuário");
            // O operador só redefine o acesso de usuário ATIVO. Admissão pendente (inclusive vencida ou cancelada) segue exclusivamente o fluxo de primeiro acesso (habilitação, reserva e limite): o comando nunca recria uma reserva.
            if (usuario.Status != UserStatus.Active)
            {
                throw new IdentityValidationException("A redefinição do operador só vale para usuário ativo. Para uma admissão pendente, o administrador da empresa emite o primeiro acesso (sujeito ao cadastro habilitado e ao limite).");
            }

            var emitido = await IssueAsync(contexto.TenantId, usuario.Id, null, ct);
            await _admin.StoreSuccessAsync(contexto, "identity.password.reset.issue", usuario.Id, ct);
            return emitido;
        }, cancellationToken);
    }

    /// <summary>Gera e grava o token (sem auditoria: quem chama grava o evento de sucesso na MESMA transação, pela outbox).</summary>
    private async Task<PasswordResetIssued> IssueAsync(TenantId tenantId, Guid userId, Guid? issuedBy, CancellationToken cancellationToken)
    {
        var agora = _clock.GetUtcNow();
        var (token, hash) = ResetTokens.Generate();
        var registro = PasswordResetToken.Create(tenantId, userId, hash, agora, ResetLifetime, issuedBy);
        await _store.AddPasswordResetTokenAsync(registro, agora, cancellationToken);
        return new PasswordResetIssued(token, registro.ExpiresAt);
    }

    // Uso do token (anônimo)

    /// <summary>
    /// Redefine a senha com um token de uso único. Anterior a qualquer contexto, como o login: todas as falhas viram a mesma <see cref="InvalidPasswordResetException"/>, o bloqueio por tentativas é por e-mail (existindo ou
    /// não) e o custo da consulta é o mesmo para usuário existente e inexistente. Se a NOVA senha viola a política, o token não é consumido (a mensagem não depende do token).
    /// </summary>
    /// <exception cref="IdentityValidationException">A nova senha não atende à política.</exception>
    /// <exception cref="InvalidPasswordResetException">Tenant, e-mail ou token não conferem, ou o token expirou, foi usado ou revogado.</exception>
    /// <exception cref="LoginThrottledException">Tentativas demais para este e-mail.</exception>
    public async Task RedeemResetAsync(string? tenantSlug, string? email, string? token, string? newPassword, CancellationToken cancellationToken = default)
    {
        PasswordPolicy.Validate(newPassword);

        var tenant = await _tenants.FindBySlugAsync(tenantSlug ?? string.Empty, cancellationToken);
        var tenantAtivo = tenant is { Status: TenantStatus.Active };
        var emailNormalizado = User.NormalizeEmail(email);
        var chave = tenantAtivo && emailNormalizado is not null ? ResetKey(emailNormalizado) : null;
        var agora = _clock.GetUtcNow();

        if (chave is not null)
        {
            var contagem = await _store.FindLoginThrottleAsync(tenant!.TenantId, chave, cancellationToken);
            if (contagem is not null && contagem.IsLockedAt(agora))
            {
                throw new LoginThrottledException(contagem.LockedUntil!.Value - agora);
            }
        }

        User? usuario = null;
        if (chave is not null)
        {
            usuario = await _store.FindUserByEmailAsync(tenant!.TenantId, emailNormalizado!, cancellationToken);
        }

        // A consulta do token roda sempre (com um usuário "nenhum" quando não existe): o custo não revela se o e-mail existe.
        var formatoValido = ResetTokens.TryHash(token, out var hash);
        string? hashCalculado = null;
        string NovoHash() => hashCalculado ??= _hasher.Hash(newPassword!);
        bool consumiu;
        if (tenantAtivo && formatoValido && usuario is { Status: UserStatus.Pending })
        {
            // PRIMEIRO ACESSO (admissão pendente): consumir o token, definir a senha e ativar acontecem juntos, sob a trava de admissão. A vaga já está reservada; aceitar a admissão não pode contornar a desabilitação do cadastro
            // (a única exceção é o primeiro administrador, de escopo de tenant, provisionado pela plataforma).
            var tenantId0 = tenant!.TenantId;
            var pendente = usuario;
            try
            {
                consumiu = await _adminStore.RunExclusiveAsync(tenantId0, async ct =>
                {
                    // O instante de validação é o de DENTRO da seção exclusiva: a reserva pode ter vencido enquanto a requisição esperava a trava (e outra admissão ter ocupado a vaga liberada). O consumo condicional
                    // do token (não usado, não revogado, ainda não expirado nesse instante) é a confirmação atômica de que ele ainda é uma reserva válida.
                    var agoraNaTrava = _clock.GetUtcNow();
                    var concessoes = await _store.ListGrantsAsync(tenantId0, pendente.Id, ct);
                    var primeiroAdministrador = concessoes.Any(c => c.OrganizationId is null);
                    if (!primeiroAdministrador && !await _guard.IsRegistrationEnabledAsync(tenantId0, ct))
                    {
                        return false;
                    }

                    // E071-06-04: o consumo do token, o hash, a revogação (sessões e tokens restantes), o zeramento do bloqueio e o evento de sucesso confirmam na transação da própria trava, junto com a ativação.
                    if (!(await _store.ReplaceCredentialAsync(RedeemChange(tenantId0, pendente, hash, NovoHash, chave!, agoraNaTrava), ct)).Applied)
                    {
                        return false;
                    }

                    if (!await _store.ActivatePendingUserAsync(tenantId0, pendente.Id, agoraNaTrava, ct))
                    {
                        // O usuário deixou de estar pendente entre a leitura e a trava: desfaz a transação INTEIRA (token, senha e evento), em vez de confirmar um resgate sem ativação.
                        throw new RedeemActivationLostException();
                    }

                    return true;
                }, cancellationToken);
            }
            catch (RedeemActivationLostException)
            {
                consumiu = false;
            }
        }
        else
        {
            // Só o usuário ATIVO redefine a senha por token; inativo e cancelado são recusados sem consumir o token. E071-06-04: o consumo do token, o hash novo, a revogação de TODAS as sessões e dos tokens restantes, o zeramento
            // dos bloqueios e o evento de sucesso confirmam numa ÚNICA transação local (sem a trava de admissão). `UsedAt` continua sendo a evidência durável do resgate, mas NÃO é garantia de entrega do evento: a garantia é a linha
            // da outbox gravada na mesma transação.
            consumiu = tenantAtivo
                && formatoValido
                && usuario is { Status: UserStatus.Active }
                && (await _store.ReplaceCredentialAsync(RedeemChange(tenant!.TenantId, usuario, hash, NovoHash, chave!, agora), cancellationToken)).Applied;
        }

        if (!consumiu)
        {
            if (chave is not null)
            {
                var bloqueou = await _store.RecordLoginFailureAsync(tenant!.TenantId, chave, agora, Policy, cancellationToken);
                await _audit.WriteForAuthenticationAsync(
                    tenant.TenantId,
                    usuario?.Id,
                    new AuditEntry("identity.password.reset.redeem", "user", usuario?.Id.ToString(), AuditOutcome.Denied),
                    cancellationToken);
                if (bloqueou)
                {
                    await _audit.WriteForAuthenticationAsync(
                        tenant.TenantId,
                        usuario?.Id,
                        new AuditEntry("identity.password.reset.lockout", "user", usuario?.Id.ToString(), AuditOutcome.Denied),
                        cancellationToken);
                }
            }

            throw new InvalidPasswordResetException();
        }

        // O hash, a revogação, o zeramento dos bloqueios e o evento de sucesso já confirmaram junto com o consumo do token (ver acima).
    }

    /// <summary>
    /// A troca de credencial do resgate: ator o próprio usuário, origem <c>authentication</c> (anterior ao contexto), todas as sessões revogadas, nunca senha, hash ou token no evento. E071-08-03: a prova é o token (consumo
    /// condicional, sem hash de senha validado); a situação cadastral lida (ativo, ou pendente no primeiro acesso) é conferida sob a trava de linha do usuário: um usuário desativado depois da leitura não tem a senha trocada.
    /// </summary>
    private static CredentialChange RedeemChange(TenantId tenantId, User usuario, byte[]? tokenHash, Func<string> novoHash, string chaveDeRedefinicao, DateTimeOffset instante) =>
        new(
            tenantId, usuario.Id, novoHash, tokenHash, null, new[] { chaveDeRedefinicao, usuario.Email }, instante,
            PendingAudit.Create(tenantId, new AuditEntry("identity.password.reset.redeem", "user", usuario.Id.ToString(), AuditOutcome.Success), usuario.Id, PendingAudit.AuthenticationOrigin, instante),
            null,
            ExpectedStatus: usuario.Status);

    private sealed class RedeemActivationLostException : Exception
    {
    }

    // Sessões

    /// <summary>
    /// O administrador revoga TODAS as sessões ativas de um usuário da organização (por exemplo, aparelho perdido): o token deixa de valer na próxima requisição. Quem tem só a organização não revoga as de quem tem o
    /// tenant inteiro.
    /// </summary>
    /// <exception cref="IdentityResourceNotFoundException">A organização ou o usuário não existem ou não são visíveis.</exception>
    /// <exception cref="AccessDeniedException">Falta a permissão de gerir usuários, ou o alvo tem acesso ao tenant inteiro e quem pede não.</exception>
    public async Task<int> RevokeUserSessionsAsync(Guid organizationId, Guid userId, CancellationToken cancellationToken = default, SensitiveAudit? sensitive = null)
    {
        const string operacao = "identity.session.revoke-all";
        var contexto = _context.GetRequired();

        // Pré-checagens baratas, só para recusar cedo (sem tomar a trava). A decisão que vale é a de DENTRO da trava, logo abaixo.
        await RequireVisibleOrganizationAsync(contexto, organizationId, cancellationToken);
        await AuditedAccess.RequireAsync(_audit, contexto, Permission.UserManage, organizationId, operacao, "user", userId.ToString(), cancellationToken);

        // 07.1 B1 (BL-58): a autoridade do responsável e o estado do alvo são RELIDOS sob a trava de admissão (a do requisitante pode ter sido revogada ou restringida enquanto esperava), e a revogação, a confirmação e o evento de sucesso
        // ficam na MESMA transação. O mecanismo de sessões do Identity é GLOBAL por usuário (RevokeSessionsAsync derruba todas as sessões dele no tenant, de qualquer organização): por isso a organização da rota NÃO basta; vale a regra das
        // operações globais, <see cref="UserAdminService.RequireAdministrableAsync"/> (a permissão em TODOS os escopos do alvo e a cobertura das permissões efetivas dele).
        return await _admin.RunExclusiveAsync(async ct =>
        {
            var atual = await _admin.RefreshAuthorityAsync(contexto, ct);
            await AuditedAccess.RequireAsync(_audit, atual, Permission.UserManage, organizationId, operacao, "user", userId.ToString(), ct);

            var detalhe = await _admin.LoadVisibleForReadAsync(atual, userId, ct);
            if (!detalhe.Grants.Any(g => g.OrganizationId == organizationId || g.OrganizationId is null))
            {
                throw new IdentityResourceNotFoundException("Usuário");
            }

            _ = await _admin.RequireAdministrableAsync(atual, userId, Permission.UserManage, operacao, ct); // 07.1 B2 (R5): operação global (E071-10-01: o alcance estrutural é parte da própria autorização global) (BL-58: também os vínculos do alvo)

            // H06-UI-09: a revogação e o registro da confirmação na MESMA transação (e sob a trava do tenant): ou os dois, ou nenhum.
            var total = await _store.RevokeSessionsAsync(atual.TenantId, userId, null, _clock.GetUtcNow(), ct);
            await _admin.StoreConfirmationAsync(atual, sensitive, userId, ct);
            await _admin.StoreSuccessAsync(atual, operacao, userId, ct);
            return total;
        }, cancellationToken);
    }

    private async Task RequireVisibleOrganizationAsync(RequestContext contexto, Guid organizationId, CancellationToken cancellationToken)
    {
        if (!contexto.IsAllowed(Permission.OrganizationRead, organizationId)
            || !await _organizations.ExistsAsync(organizationId, cancellationToken))
        {
            throw new IdentityResourceNotFoundException("Organização");
        }
    }
}
