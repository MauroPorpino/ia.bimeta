using IaBimeta.Audit.Contracts;
using IaBimeta.Audit.Contracts.Commands;
using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Contracts;
using IaBimeta.Tenancy.Contracts.Queries;

namespace IaBimeta.Identity.Application;

/// <summary>
/// Login e logout. O login roda antes de existir contexto: o tenant é localizado pelo registro de tenants a partir
/// do slug (que só escolhe onde procurar o usuário, não concede nada) e o usuário só entra se a senha conferir.
/// Todas as falhas de credencial viram a mesma <see cref="InvalidCredentialsException"/>, sem revelar o que existe.
/// Depois de falhas demais para o mesmo e-mail no tenant, o login fica bloqueado por um tempo (<see cref="LoginThrottle"/>):
/// o bloqueio vale para e-mail que existe e para e-mail que não existe, e enquanto durar a senha nem é verificada.
/// </summary>
public sealed class AuthenticationService
{
    private readonly ITenantDirectory _tenants;
    private readonly IAuthenticationStore _store;
    private readonly ISessionRepository _sessions;
    private readonly PasswordHasher _hasher;
    private readonly IdentityOptions _options;
    private readonly TimeProvider _clock;
    private readonly IAuditWriter _audit;
    private readonly IRequestContextAccessor _context;
    private readonly ITenantOperationGate? _gate;

    public AuthenticationService(
        ITenantDirectory tenants,
        IAuthenticationStore store,
        ISessionRepository sessions,
        PasswordHasher hasher,
        IdentityOptions options,
        TimeProvider clock,
        IAuditWriter audit,
        IRequestContextAccessor context,
        ITenantOperationGate? operationGate = null)
    {
        _gate = operationGate;
        _tenants = tenants;
        _store = store;
        _sessions = sessions;
        _hasher = hasher;
        _options = options;
        _clock = clock;
        _audit = audit;
        _context = context;
    }

    /// <summary>E071-08-03: quantas vezes a senha é validada quando a credencial muda entre a validação e a gravação da sessão (a primeira conta). Limite pequeno: a contenção real é rara.</summary>
    private const int MaxRevalidations = 3;

    private LoginThrottlePolicy Policy => new(_options.MaxFailedLogins, _options.FailedLoginWindow, _options.LockoutDuration);

    /// <exception cref="InvalidCredentialsException">Tenant, usuário ou senha não conferem (a mesma resposta para todos os casos).</exception>
    /// <exception cref="LoginThrottledException">Falhas demais para este e-mail: o login está bloqueado por um tempo.</exception>
    public Task<LoginResult> LoginAsync(string? tenantSlug, string? email, string? password, CancellationToken cancellationToken = default) =>
        LoginCoreAsync(tenantSlug, platform: false, email, password, cancellationToken);

    /// <summary>Login da administração da plataforma BImeta (ADR 0043): o tenant é SEMPRE o técnico da plataforma; sessão e permissões separadas das de qualquer empresa.</summary>
    public Task<LoginResult> PlatformLoginAsync(string? email, string? password, CancellationToken cancellationToken = default) =>
        LoginCoreAsync(PlatformTenant.Slug, platform: true, email, password, cancellationToken);

    private async Task<LoginResult> LoginCoreAsync(string? tenantSlug, bool platform, string? email, string? password, CancellationToken cancellationToken)
    {
        var tenant = await _tenants.FindBySlugAsync(tenantSlug ?? string.Empty, cancellationToken);

        // O login de empresa nunca autentica no tenant da plataforma, e o da plataforma nunca em uma empresa: a mesma recusa de tenant desconhecido.
        if (tenant is not null && (tenant.Kind == TenantKind.Platform) != platform)
        {
            tenant = null;
        }

        var tenantAtivo = tenant is { Status: TenantStatus.Active };
        var emailNormalizado = User.NormalizeEmail(email);

        // Tenant desconhecido ou suspenso e e-mail malformado não têm onde guardar contagem: quem insiste nisso é contido
        // pelo limite de taxa por origem do host, e nada disso chega a verificar senha.
        var chave = tenantAtivo ? emailNormalizado : null;

        var agora = _clock.GetUtcNow();
        LoginThrottle? contagem = null;
        if (chave is not null)
        {
            contagem = await _store.FindLoginThrottleAsync(tenant!.TenantId, chave, cancellationToken);
            if (contagem is not null && contagem.IsLockedAt(agora))
            {
                throw new LoginThrottledException(contagem.LockedUntil!.Value - agora);
            }
        }

        User? usuario = null;
        if (chave is not null)
        {
            usuario = await _store.FindUserByEmailAsync(tenant!.TenantId, chave, cancellationToken);
        }

        // E071-08-03: a senha é validada (PBKDF2, fora de qualquer trava) contra o hash lido, e a sessão só nasce se, SOB a trava de linha do usuário, o hash armazenado ainda é esse. Se a credencial foi substituída entre a leitura e a
        // gravação (redefinição, troca, regravação técnica de outro login), nenhuma sessão é gravada e a senha é REVALIDADA contra o estado vigente (um número pequeno de vezes): se ainda confere, o login prossegue (equivale a ele ter
        // vindo depois); se já não confere, é a mesma recusa e a mesma contagem de falha de um login que chegasse depois da substituição.
        PasswordVerification verificacao;
        var sessaoGravada = false;
        string? token = null;
        Session? sessao = null;
        for (var tentativa = 0; ; tentativa++)
        {
            // Senha vazia ou além do limite nem chega ao hash (não vira custo de CPU para quem chama).
            verificacao = PasswordPolicy.IsWithinLimits(password)
                ? _hasher.Verify(password!, usuario?.PasswordHash)
                : PasswordVerification.Failed;

            // Usuário federado (Embedded, ADR 0039) nunca entra por senha, nem que alguém grave um hash para ele: a mesma recusa de credencial.
            if (verificacao == PasswordVerification.Failed || usuario is null || usuario.AuthMode == UserAuthMode.Federated || usuario.Status != UserStatus.Active)
            {
                break;
            }

            // P1-05: a autenticação começou em "agora" (instante gravado na sessão). Antes de gravar, reconfere o estado PERSISTIDO da empresa (a leitura do início pode estar velha: o hash da senha leva tempo): suspensa ou
            // reativada depois do início da autenticação, a mesma recusa de credencial.
            if (!await TenantStillValidAsync(tenant!.TenantId, agora, cancellationToken))
            {
                throw new InvalidCredentialsException();
            }

            var (tokenDaTentativa, hashDoToken) = SessionTokens.Generate();
            var candidata = Session.Create(tenant.TenantId, usuario.Id, hashDoToken, agora, _options.SessionLifetime);
            var criacao = await _store.AddSessionAsync(candidata, usuario.PasswordHash, cancellationToken);
            if (criacao == SessionAddOutcome.Created)
            {
                (token, sessao, sessaoGravada) = (tokenDaTentativa, candidata, true);
                break;
            }

            if (criacao == SessionAddOutcome.UserNotActive)
            {
                // O usuário foi desativado entre a verificação da senha e a gravação da sessão: a mesma recusa de credencial (com a negação na trilha e sem contar falha de senha: a senha conferia).
                await DenyAsync(tenant.TenantId, usuario.Id, cancellationToken);
                throw new InvalidCredentialsException();
            }

            if (tentativa + 1 >= MaxRevalidations)
            {
                // Contenção esgotada com a senha ainda conferindo: recusa SEM contar falha de senha, com a negação na trilha.
                await DenyAsync(tenant.TenantId, usuario.Id, cancellationToken);
                throw new InvalidCredentialsException();
            }

            usuario = await _store.FindUserByEmailAsync(tenant.TenantId, chave!, cancellationToken);
        }

        if (!sessaoGravada)
        {
            // A contagem vem primeiro: é a proteção, e não pode depender de a trilha de auditoria estar disponível.
            var bloqueou = chave is not null
                && await _store.RecordLoginFailureAsync(tenant!.TenantId, chave, agora, Policy, cancellationToken);

            if (tenantAtivo)
            {
                await _audit.WriteForAuthenticationAsync(
                    tenant!.TenantId,
                    usuario?.Id,
                    new AuditEntry("identity.login", "user", usuario?.Id.ToString(), AuditOutcome.Denied),
                    cancellationToken);
            }

            if (bloqueou)
            {
                // O bloqueio entra na trilha uma vez, quando acontece (e não a cada tentativa bloqueada, para o
                // atacante não encher a trilha).
                await _audit.WriteForAuthenticationAsync(
                    tenant!.TenantId,
                    usuario?.Id,
                    new AuditEntry("identity.login.lockout", "user", usuario?.Id.ToString(), AuditOutcome.Denied),
                    cancellationToken);
            }

            throw new InvalidCredentialsException();
        }

        // Daqui em diante a sessão está gravada (a credencial validada era a vigente sob a trava), o usuário e o token são os da tentativa que a criou.
        // Depois da gravação, a conferência final: uma suspensão (com as revogações em lote) e a reativação podem ter acontecido entre a primeira conferência e a gravação, e a sessão nova não estaria entre as revogadas.
        // Ela é revogada na hora e o login recusado (a validação a cada requisição também a recusa: sessão iniciada antes da reativação nunca vale).
        if (!await TenantStillValidAsync(tenant!.TenantId, agora, cancellationToken))
        {
            await _store.RevokeSessionAsync(tenant.TenantId, sessao!.Id, _clock.GetUtcNow(), cancellationToken);

            throw new InvalidCredentialsException();
        }

        if (verificacao == PasswordVerification.SuccessRehashNeeded)
        {
            // Os parâmetros do hash melhoraram desde que a senha foi gravada: regrava com os atuais. E071-08-03: SÓ se o hash armazenado ainda é o validado (UPDATE condicional): uma redefinição, troca ou regravação concorrente que o
            // substituiu nunca é desfeita por esta validação obsoleta (a regravação é otimização e não é repetida; o próximo login a refaz).
            await _store.UpdatePasswordHashAsync(tenant.TenantId, usuario!.Id, usuario.PasswordHash, _hasher.Hash(password!), cancellationToken);
        }

        if (contagem is not null && contagem.FailedCount > 0)
        {
            await _store.ClearLoginThrottleAsync(tenant.TenantId, chave!, cancellationToken);
        }

        await _audit.WriteForAuthenticationAsync(
            tenant.TenantId,
            usuario!.Id,
            new AuditEntry("identity.login", "session", sessao!.Id.ToString(), AuditOutcome.Success),
            cancellationToken);

        return new LoginResult(token!, sessao.ExpiresAt);
    }

    private Task DenyAsync(TenantId tenantId, Guid userId, CancellationToken cancellationToken) =>
        _audit.WriteForAuthenticationAsync(tenantId, userId, new AuditEntry("identity.login", "user", userId.ToString(), AuditOutcome.Denied), cancellationToken);

    /// <summary>A empresa continua operacional e NÃO foi reativada depois do início desta autenticação (estado persistido, sem rastreamento). Sem a porta registrada (host sem o Tenancy) vale o estado lido no início.</summary>
    private async Task<bool> TenantStillValidAsync(TenantId tenantId, DateTimeOffset authenticationStartedAt, CancellationToken cancellationToken)
    {
        if (_gate is null)
        {
            return true;
        }

        var estado = await _gate.GetAsync(tenantId, cancellationToken);
        return estado.IsOperational && (estado.OperationalSince is not { } reativadaEm || reativadaEm <= authenticationStartedAt);
    }

    /// <summary>Revoga a sessão do contexto atual. Depois disso o token é recusado.</summary>
    /// <exception cref="TenantContextRequiredException">Não há contexto de tenant confiável.</exception>
    /// <exception cref="AuthenticationRequiredException">O contexto não tem usuário autenticado.</exception>
    public async Task LogoutAsync(CancellationToken cancellationToken = default)
    {
        var principal = _context.GetRequired().RequirePrincipal();

        var sessao = await _sessions.FindByIdAsync(principal.SessionId, cancellationToken);
        if (sessao is not null && sessao.Revoke(_clock.GetUtcNow()))
        {
            await _sessions.SaveChangesAsync(cancellationToken);
        }

        await _audit.WriteAsync(new AuditEntry("identity.logout", "session", principal.SessionId.ToString(), AuditOutcome.Success), cancellationToken);
    }
}
