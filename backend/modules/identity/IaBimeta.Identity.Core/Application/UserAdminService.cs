using IaBimeta.Audit.Contracts;
using IaBimeta.Audit.Contracts.Commands;
using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Contracts.Queries;

namespace IaBimeta.Identity.Application;

/// <summary>
/// A administração de usuários do tenant (Etapa 01): admissão com primeiro acesso, edição, ativação e desativação, perfis, permissões individuais, vagas. Todas as regras de segurança estão AQUI, no backend:
/// <list type="bullet">
/// <item><b>Quem administra só dá o que tem:</b> o papel atribuído e a permissão concedida precisam estar entre as permissões efetivas do responsável no escopo; papéis acima de Atendente e personalização exigem <see cref="Permission.UserPermissionManage"/>.</item>
/// <item><b>Quem tem mais não é alcançado por quem tem menos:</b> toda operação sobre um usuário exige que as permissões efetivas dele estejam cobertas pelas do responsável (<see cref="Covers"/>), o que vale para cadastro, edição, e-mail, status, redefinição, token e sessões.</item>
/// <item><b>Ninguém administra a si mesmo</b> (autopromoção); a troca da própria senha continua pelo mecanismo existente.</item>
/// <item><b>Último administrador:</b> sob a trava de admissão do tenant, nenhuma operação deixa o tenant sem um administrador ativo e utilizável, medido pelas permissões efetivas.</item>
/// <item><b>Vagas e habilitação:</b> pela <see cref="UserAdmissionGuard"/>, sempre dentro da trava.</item>
/// </list>
/// </summary>
public sealed class UserAdminService
{
    /// <summary>As permissões que fazem de um usuário um administrador essencial (no escopo do tenant).</summary>
    private static readonly Permission[] EssentialAdministratorPermissions = { Permission.UserManage, Permission.UserPermissionManage, Permission.UserStatusManage };

    private readonly IUserRepository _users;
    private readonly IGrantRepository _grants;
    private readonly IAuthenticationStore _auth;
    private readonly IUserAdminStore _store;
    private readonly IOrganizationDirectory _organizations;
    private readonly UserAdmissionGuard _guard;
    private readonly PasswordHasher _hasher;
    private readonly IdentityOptions _options;
    private readonly IRequestContextAccessor _context;
    private readonly TimeProvider _clock;
    private readonly IAuditWriter _audit;
    private readonly IStructureLinkStore? _structureLinks;
    private readonly IBusinessUnitDirectory? _units;
    private readonly IStructureDirectory? _structure;
    private readonly UserLookupRateLimiter? _lookupLimiter;
    private readonly AssociationReferenceProtector? _reference;

    public UserAdminService(
        IUserRepository users,
        IGrantRepository grants,
        IAuthenticationStore auth,
        IUserAdminStore store,
        IOrganizationDirectory organizations,
        UserAdmissionGuard guard,
        PasswordHasher hasher,
        IdentityOptions options,
        IRequestContextAccessor context,
        TimeProvider clock,
        IAuditWriter audit,
        IStructureLinkStore? structureLinks = null,
        IBusinessUnitDirectory? units = null,
        IStructureDirectory? structure = null,
        UserLookupRateLimiter? lookupLimiter = null,
        AssociationReferenceProtector? reference = null)
    {
        _reference = reference;
        _lookupLimiter = lookupLimiter;
        _units = units;
        _structure = structure;
        _users = users;
        _grants = grants;
        _auth = auth;
        _store = store;
        _organizations = organizations;
        _guard = guard;
        _hasher = hasher;
        _options = options;
        _context = context;
        _clock = clock;
        _audit = audit;
        _structureLinks = structureLinks;
    }

    // Consultas

    /// <summary>As vagas, o limite e a habilitação. Qualquer usuário com leitura de usuários consulta; só a plataforma altera.</summary>
    /// <summary>
    /// 07.1 B3: o catálogo OFICIAL de motivos predefinidos das operações sensíveis (fonte única: <see cref="SensitiveOperation"/>). Quem tem autoridade para alguma operação sensível de usuário (gerir usuários, situação ou permissões, em qualquer escopo) o consulta
    /// SEM precisar de AuditRead; consultar não autoriza executar: cada operação continua exigindo a própria autorização e o servidor continua recusando motivo inválido. Só metadados fixos: nenhum dado de usuário nem histórico.
    /// </summary>
    public IReadOnlyList<(SensitiveKind Kind, IReadOnlyList<(string Code, string Description)> Reasons)> GetSensitiveReasonCatalog()
    {
        var contexto = _context.GetRequired();
        var autorizado = new[] { Permission.UserManage, Permission.UserStatusManage, Permission.UserPermissionManage }
            .Any(p => contexto.OrganizationsWithPermission(p) is not { Count: 0 });
        if (!autorizado)
        {
            throw new AccessDeniedException(Permission.UserManage);
        }

        return SensitiveOperation.Catalog();
    }

    public async Task<UsageView> GetUsageAsync(CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        RequireUserRead(contexto);

        var politica = await _store.GetPolicyAsync(contexto.TenantId, cancellationToken);
        var uso = await _store.GetSeatUsageAsync(contexto.TenantId, _clock.GetUtcNow(), cancellationToken);
        var usadas = uso.SeatsUsed;
        int? disponiveis = politica.MaxUsers is { } max ? Math.Max(0, max - usadas) : null;
        var excesso = politica.MaxUsers is { } limite ? Math.Max(0, usadas - limite) : 0;
        return new UsageView(politica.MaxUsers, politica.RegistrationEnabled, uso.Active, uso.Inactive, uso.PendingReserved, uso.PendingExpired, uso.Cancelled, usadas, disponiveis, excesso > 0, excesso);
    }

    public async Task<UserPageView> ListAsync(string? search, Role? role, Guid? organizationId, string? status, int page, int pageSize, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        RequireUserRead(contexto);

        var visiveis = contexto.OrganizationsWithPermission(Permission.UserRead);
        if (organizationId is { } org && visiveis is not null && !visiveis.Contains(org))
        {
            throw new IdentityResourceNotFoundException("Organização");
        }

        var tamanho = Math.Clamp(pageSize, 1, 100);
        var pagina = Math.Max(1, page);
        var resultado = await _store.ListUsersAsync(new UserListQuery(search, role, organizationId, status, pagina, tamanho, visiveis), _clock.GetUtcNow(), cancellationToken);
        return new UserPageView(resultado.Items.Select(UserAdminViewMapper.ToListItem).ToList(), resultado.Total, pagina, tamanho);
    }

    public async Task<UserDetailView> GetAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        RequireUserRead(contexto);
        var detalhe = await LoadVisibleAsync(contexto, userId, cancellationToken);
        return UserAdminViewMapper.ToDetail(detalhe);
    }

    // Admissão

    /// <summary>
    /// Admite um usuário: pendente, com credencial inutilizável e token de primeiro acesso (uso único, até 24 h, mostrado só nesta resposta). Reserva uma vaga. Exige o cadastro habilitado e vaga livre.
    /// </summary>
    public async Task<AdmissionIssued> AdmitAsync(Guid organizationId, string? email, string? displayName, Role role, string? preferredLocale, CancellationToken cancellationToken = default, AdmissionExtras? extras = null)
    {
        const string operacao = "identity.user.admit";
        var contexto = _context.GetRequired();
        await RequireVisibleOrganizationAsync(contexto, organizationId, cancellationToken);
        await AuditedAccess.RequireAsync(_audit, contexto, Permission.UserManage, organizationId, operacao, "organization", organizationId.ToString(), cancellationToken);

        // 07.1 B2: vínculos e ajustes opcionais seguem na MESMA transação. O pedido é normalizado antes de qualquer efeito (400); o alcance é conferido aqui (recusa cedo) e DE NOVO sob a trava.
        var plano = AdmissionExtras.Normalize(extras);
        await RequireRoleAssignableAsync(contexto, role, organizationId, operacao, null, cancellationToken, plano.Links);

        User.ValidateProfile(email, displayName);
        var idioma = User.ParsePreferredLocale(preferredLocale);
        var agora = _clock.GetUtcNow();
        var usuario = User.CreatePending(contexto.TenantId, email, displayName, agora, idioma);
        var concessao = UserOrganizationGrant.Create(contexto.TenantId, usuario.Id, organizationId, role, agora, contexto.Principal?.UserId);

        var emitido = await _store.RunExclusiveAsync(async ct =>
        {
            var atual = await RevalidateAdmissionAuthorityAsync(contexto, organizationId, role, operacao, ct, plano.Links);
            var ajustes = await PlanOverridesAsync(atual, organizationId, usuario.Id, concessao, plano, operacao, agora, ct);
            await _guard.RequireIngressAsync(contexto.TenantId, agora, firstAdministrator: false, ct);
            await ValidateLinkTargetsAsync(organizationId, plano.Links, ct); // estrutura inválida: nada foi gravado ainda
            await _users.AddAsync(usuario, concessao, ct);
            var vinculos = await AddLinksAsync(atual, usuario.Id, organizationId, plano.Links, ct);
            await AddOverridesAsync(ajustes, ct);
            await RequireResultantAuthorityAsync(atual, usuario.Id, Array.Empty<PermissionGrant>(), operacao, ct, userIsNew: true); // E071-08-02: o usuário novo só nasce com o que o responsável cobre (estado resultante completo)
            var token = await IssueFirstAccessTokenAsync(contexto.TenantId, usuario.Id, contexto.Principal?.UserId, agora, ct);
            await StoreSuccessAsync(atual, operacao, usuario.Id, ct); // BL-60: o evento de sucesso é gravado na MESMA transação (outbox)
            await StoreExtrasEventsAsync(atual, usuario.Id, vinculos, ajustes, ct);
            return token;
        }, cancellationToken);

        var detalhe = await _store.GetDetailAsync(usuario.Id, agora, cancellationToken);
        return new AdmissionIssued(UserAdminViewMapper.ToListItem(detalhe!), emitido.Token, emitido.ExpiresAt);
    }

    /// <summary>
    /// Cria um usuário ATIVO com senha definida pelo administrador (caminho anterior à Etapa 01, mantido por compatibilidade). Passa pelas mesmas regras: papel atribuível, cadastro habilitado e vaga.
    /// O caminho recomendado é <see cref="AdmitAsync"/>.
    /// </summary>
    public async Task<UserView> CreateWithPasswordAsync(Guid organizationId, string? email, string? displayName, string? password, Role role, string? preferredLocale, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        await RequireVisibleOrganizationAsync(contexto, organizationId, cancellationToken);
        await AuditedAccess.RequireAsync(_audit, contexto, Permission.UserManage, organizationId, "identity.user.create", "organization", organizationId.ToString(), cancellationToken);
        await RequireRoleAssignableAsync(contexto, role, organizationId, "identity.user.create", null, cancellationToken);

        User.ValidateProfile(email, displayName);
        var idioma = User.ParsePreferredLocale(preferredLocale);
        PasswordPolicy.Validate(password);

        var agora = _clock.GetUtcNow();
        var usuario = User.Create(contexto.TenantId, email, displayName, _hasher.Hash(password!), agora, idioma);
        var concessao = UserOrganizationGrant.Create(contexto.TenantId, usuario.Id, organizationId, role, agora, contexto.Principal?.UserId);

        await _store.RunExclusiveAsync(async ct =>
        {
            var atual = await RevalidateAdmissionAuthorityAsync(contexto, organizationId, role, "identity.user.create", ct);
            await _guard.RequireIngressAsync(contexto.TenantId, agora, firstAdministrator: false, ct);
            await _users.AddAsync(usuario, concessao, ct);
            await RequireResultantAuthorityAsync(atual, usuario.Id, Array.Empty<PermissionGrant>(), "identity.user.create", ct, userIsNew: true); // E071-08-02
            await StoreSuccessAsync(contexto, "identity.user.create", usuario.Id, ct);
            return true;
        }, cancellationToken);

        return UserView.From(usuario);
    }

    /// <summary>Readmite uma admissão cancelada: é um NOVO ingresso (exige cadastro habilitado e vaga) e gera um novo token de primeiro acesso.</summary>
    public async Task<AdmissionIssued> ReadmitAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        const string operacao = "identity.user.readmit";
        var agora = _clock.GetUtcNow();

        var emitido = await _store.RunExclusiveAsync(async ct =>
        {
            contexto = await RefreshAuthorityAsync(contexto, ct);
            var detalhe = await RequireAdministrableAsync(contexto, userId, Permission.UserManage, operacao, ct); // 07.1 B2 (R5): operação global (E071-10-01: o alcance estrutural é parte da própria autorização global)
            if (detalhe.User.Status != UserStatus.Cancelled)
            {
                throw new IdentityValidationException("Só uma admissão cancelada pode ser readmitida.");
            }

            await _guard.RequireIngressAsync(contexto.TenantId, agora, firstAdministrator: false, ct);
            var usuario = await _users.FindForUpdateAsync(userId, ct) ?? throw new IdentityResourceNotFoundException("Usuário");
            usuario.Readmit(agora);
            await _users.SaveChangesAsync(ct);
            var token = await IssueFirstAccessTokenAsync(contexto.TenantId, userId, contexto.Principal?.UserId, agora, ct);
            await StoreSuccessAsync(contexto, operacao, userId, ct);
            return token;
        }, cancellationToken);

        var depois = await _store.GetDetailAsync(userId, agora, cancellationToken);
        return new AdmissionIssued(UserAdminViewMapper.ToListItem(depois!), emitido.Token, emitido.ExpiresAt);
    }

    /// <summary>
    /// Emite (ou SUBSTITUI) o token de primeiro acesso de um usuário pendente. Se a reserva já não estava viva (token expirado ou cancelado), é um novo ingresso: exige cadastro habilitado e vaga. O token anterior é invalidado.
    /// </summary>
    public async Task<PasswordResetIssued> IssueFirstAccessAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        const string operacao = "identity.first-access.issue";
        var agora = _clock.GetUtcNow();

        var emitido = await _store.RunExclusiveAsync(async ct =>
        {
            contexto = await RefreshAuthorityAsync(contexto, ct);
            var detalhe = await RequireAdministrableAsync(contexto, userId, Permission.UserManage, operacao, ct); // 07.1 B2 (R5): operação global (E071-10-01: o alcance estrutural é parte da própria autorização global)
            if (detalhe.User.Status != UserStatus.Pending)
            {
                throw new IdentityValidationException("O primeiro acesso só se aplica a um usuário pendente. Para um usuário ativo, use a redefinição de acesso.");
            }

            if (!detalhe.HasLiveFirstAccessToken)
            {
                await _guard.RequireIngressAsync(contexto.TenantId, agora, firstAdministrator: IsTenantScopeUser(detalhe), ct);
            }

            var token = await IssueFirstAccessTokenAsync(contexto.TenantId, userId, contexto.Principal?.UserId, agora, ct);
            await StoreSuccessAsync(contexto, operacao, userId, ct);
            return token;
        }, cancellationToken);

        return emitido;
    }

    /// <summary>Cancela o token pendente do usuário SEM tocar na situação dele (a reserva da vaga termina com o token). Para encerrar a admissão, use <see cref="CancelAdmissionAsync"/>.</summary>
    public async Task CancelTokenAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        const string operacao = "identity.token.cancel";
        await _store.RunExclusiveAsync(async ct =>
        {
            contexto = await RefreshAuthorityAsync(contexto, ct);
            _ = await RequireAdministrableAsync(contexto, userId, Permission.UserManage, operacao, ct); // 07.1 B2 (R5): operação global (E071-10-01: o alcance estrutural é parte da própria autorização global)
            await _auth.RevokePasswordResetTokensAsync(contexto.TenantId, userId, _clock.GetUtcNow(), ct);
            await StoreSuccessAsync(contexto, operacao, userId, ct);
            return true;
        }, cancellationToken);
    }

    /// <summary>Cancela a admissão pendente: o usuário vai a Cancelado, o token é invalidado e a vaga é liberada.</summary>
    public async Task CancelAdmissionAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        const string operacao = "identity.user.admission.cancel";
        var agora = _clock.GetUtcNow();
        await _store.RunExclusiveAsync(async ct =>
        {
            contexto = await RefreshAuthorityAsync(contexto, ct);
            _ = await RequireAdministrableAsync(contexto, userId, Permission.UserManage, operacao, ct); // 07.1 B2 (R5): operação global (E071-10-01: o alcance estrutural é parte da própria autorização global)
            var usuario = await _users.FindForUpdateAsync(userId, ct) ?? throw new IdentityResourceNotFoundException("Usuário");
            usuario.CancelAdmission(agora);
            await _users.SaveChangesAsync(ct);
            await _auth.RevokePasswordResetTokensAsync(contexto.TenantId, userId, agora, ct);
            await StoreSuccessAsync(contexto, operacao, userId, ct);
            return true;
        }, cancellationToken);
    }

    // Edição

    /// <summary>Edita nome e e-mail. Mudar o e-mail revoga os tokens pendentes e as sessões do usuário (a identidade de login mudou).</summary>
    public async Task<UserListItemView> UpdateProfileAsync(Guid userId, string? email, string? displayName, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        const string operacao = "identity.user.update";
        var agora = _clock.GetUtcNow();

        await _store.RunExclusiveAsync(async ct =>
        {
            contexto = await RefreshAuthorityAsync(contexto, ct);
            var detalhe = await RequireAdministrableAsync(contexto, userId, Permission.UserManage, operacao, ct); // 07.1 B2 (R5): operação global (E071-10-01: o alcance estrutural é parte da própria autorização global)
            var usuario = await _users.FindForUpdateAsync(userId, ct) ?? throw new IdentityResourceNotFoundException("Usuário");
            var emailAnterior = usuario.Email;
            usuario.UpdateProfile(email, displayName);
            await _users.SaveChangesAsync(ct);

            if (!string.Equals(emailAnterior, usuario.Email, StringComparison.Ordinal))
            {
                await _auth.RevokePasswordResetTokensAsync(contexto.TenantId, userId, agora, ct);
                if (detalhe.User.Status == UserStatus.Active)
                {
                    await _auth.RevokeSessionsAsync(contexto.TenantId, userId, null, agora, ct);
                }
            }

            await StoreSuccessAsync(contexto, operacao, userId, ct);
            return true;
        }, cancellationToken);

        return UserAdminViewMapper.ToListItem((await _store.GetDetailAsync(userId, agora, cancellationToken))!);
    }

    // Ativação e desativação

    /// <summary>Desativa: impede novos acessos, revoga as sessões e libera a vaga. Preserva histórico, auditoria e concessões. Nunca desativa o último administrador.</summary>
    public async Task DeactivateAsync(Guid userId, CancellationToken cancellationToken = default, SensitiveAudit? sensitive = null)
    {
        var contexto = _context.GetRequired();
        const string operacao = "identity.user.deactivate";
        var agora = _clock.GetUtcNow();

        await _store.RunExclusiveAsync(async ct =>
        {
            contexto = await RefreshAuthorityAsync(contexto, ct);
            var detalhe = await RequireAdministrableAsync(contexto, userId, Permission.UserStatusManage, operacao, ct); // 07.1 B2 (R5): operação global (E071-10-01: o alcance estrutural é parte da própria autorização global)
            var eraAdministrador = IsUsableAdministrator(detalhe);
            var usuario = await _users.FindForUpdateAsync(userId, ct) ?? throw new IdentityResourceNotFoundException("Usuário");
            usuario.Deactivate(agora);
            await _users.SaveChangesAsync(ct);
            await _auth.RevokeSessionsAsync(contexto.TenantId, userId, null, agora, ct);
            await _auth.RevokePasswordResetTokensAsync(contexto.TenantId, userId, agora, ct);
            await EnsureAdministratorRemainsAsync(eraAdministrador, agora, ct);
            await StoreConfirmationAsync(contexto, sensitive, userId, ct);
            await StoreSuccessAsync(contexto, operacao, userId, ct);
            return true;
        }, cancellationToken);
    }

    /// <summary>Reativa um usuário que já foi admitido: permitido mesmo com o cadastro desabilitado, mas exige vaga livre. Admissão pendente ou cancelada não se reativa por aqui.</summary>
    public async Task ReactivateAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        const string operacao = "identity.user.reactivate";
        var agora = _clock.GetUtcNow();

        await _store.RunExclusiveAsync(async ct =>
        {
            contexto = await RefreshAuthorityAsync(contexto, ct);
            var detalhe = await RequireAdministrableAsync(contexto, userId, Permission.UserStatusManage, operacao, ct); // 07.1 B2 (R5): operação global (E071-10-01: o alcance estrutural é parte da própria autorização global)
            if (detalhe.User.Status != UserStatus.Inactive)
            {
                throw new IdentityValidationException("Só um usuário inativo pode ser reativado.");
            }

            await _guard.RequireSeatForReactivationAsync(contexto.TenantId, agora, ct);
            var usuario = await _users.FindForUpdateAsync(userId, ct) ?? throw new IdentityResourceNotFoundException("Usuário");
            usuario.Activate(agora);
            await _users.SaveChangesAsync(ct);
            await StoreSuccessAsync(contexto, operacao, userId, ct);
            return true;
        }, cancellationToken);
    }

    // Perfis e vínculos organizacionais

    /// <summary>Concede (ou troca) o papel do usuário na organização. Não é ingresso: o usuário já pertence ao tenant. Exige as regras de elevação e a proteção do último administrador.</summary>
    /// <param name="confirmation">DE-E07-A04 e E071-18-01: SÓ a associação por referência (<see cref="AssociateByReferenceAsync"/>): a identidade confirmada (já verificada). Carrega a pessoa pela regra da primeira associação (do tenant, ativa, sem concessão na organização, e com o MESMO e-mail confirmado) em vez da visibilidade da consulta ordinária; todas as demais verificações valem igual. As rotas existentes nunca o informam.</param>
    /// <remarks>E071-18-02: em QUALQUER caminho, uma PRIMEIRA concessão (a pessoa ainda não tem concessão nesta organização) só é feita a pessoa ATIVA. A manutenção de uma concessão existente, a admissão inicial, a reativação e a readmissão são outros processos e não passam por esta regra.</remarks>
    /// <param name="structureLinks">07.1 B2: vínculos de unidade e setor a ACRESCENTAR na mesma transação (os existentes ficam; repetidos são idempotentes). Omitido, nulo ou vazio: nada (um restrito, que só concede dentro da própria abrangência, precisa enviá-los quando o alvo ainda não os tem).</param>
    public async Task SetRoleAsync(Guid organizationId, Guid userId, Role role, CancellationToken cancellationToken = default, SensitiveAudit? sensitive = null, IReadOnlyList<StructureLinkRequest?>? structureLinks = null, AssociationConfirmation? confirmation = null)
    {
        var contexto = _context.GetRequired();
        const string operacao = "identity.grant.set";
        UserOrganizationGrant.ValidateRole(role);
        await RequireVisibleOrganizationAsync(contexto, organizationId, cancellationToken);
        await AuditedAccess.RequireAsync(_audit, contexto, Permission.UserManage, organizationId, operacao, "user", userId.ToString(), cancellationToken);
        var plano = AdmissionExtras.Normalize(new AdmissionExtras(structureLinks)); // 400 antes de qualquer efeito
        var agora = _clock.GetUtcNow();

        await _store.RunExclusiveAsync(async ct =>
        {
            contexto = await RefreshAuthorityAsync(contexto, ct);
            var detalhe = await RequireAdministrableAsync(contexto, userId, Permission.UserManage, operacao, ct, localOrganizationId: organizationId, confirmation: confirmation); // E071-06-03: local (só o acesso a esta organização muda)
            await RequireRoleAssignableAsync(contexto, role, organizationId, operacao, userId, ct, plano.Links);
            var eraAdministrador = IsUsableAdministrator(detalhe);
            await ValidateLinkTargetsAsync(organizationId, plano.Links, ct); // estrutura inválida: nada foi gravado ainda

            var existente = await _grants.FindAsync(userId, organizationId, ct);
            if (existente is null)
            {
                // E071-18-02: a regra vale no backend, qualquer que seja o contrato (por e-mail, por identificador, serviço): só pessoa ATIVA recebe a primeira associação. Nada é reativado, readmitido nem renovado.
                if (detalhe.User.Status != UserStatus.Active)
                {
                    throw new UserNotEligibleForAssociationException(UserNotEligibleForAssociationException.NotEligibleCode);
                }

                await _grants.AddAsync(UserOrganizationGrant.Create(contexto.TenantId, userId, organizationId, role, agora, contexto.Principal?.UserId), ct);
            }
            else
            {
                existente.Reassign(role, agora, contexto.Principal?.UserId); // a troca fica PENDENTE no DbContext: quem a grava é a conferência do estado resultante (abaixo), que a enxerga
            }

            var vinculos = await AddLinksAsync(contexto, userId, organizationId, plano.Links, ct);
            await RequireResultantAuthorityAsync(contexto, userId, EffectiveOf(detalhe), operacao, ct); // E071-08-02: o que o alvo ganha, em qualquer escopo, cabe na autoridade de quem concede
            await EnsureAdministratorRemainsAsync(eraAdministrador, agora, ct);
            await StoreConfirmationAsync(contexto, sensitive, userId, ct);
            await StoreSuccessAsync(contexto, operacao, userId, ct);
            await StoreExtrasEventsAsync(contexto, userId, vinculos, Array.Empty<(UserPermissionOverride, string)>(), ct);
            return true;
        }, cancellationToken);
    }
    /// <summary>
    /// DE-E07-A04: LOCALIZA uma pessoa existente do tenant pelo e-mail COMPLETO (normalização oficial), só para associá-la à organização de destino. Exige sessão, a autoridade de gerir usuários NA organização de destino (relida da persistência), e conta no limite
    /// por pessoa autenticada. A resposta é mínima (<see cref="AssociationLookupView"/>): existência, elegibilidade e o nome só quando elegível. É uma divulgação LIMITADA expressamente autorizada para esta finalidade; não é consulta geral, não autoriza consultar nem administrar
    /// a pessoa e não antecipa a autorização da associação (esta é exigida de novo). Registra a utilização na auditoria (sem e-mail).
    /// </summary>
    public async Task<AssociationLookupView> LookupForAssociationAsync(Guid organizationId, string? email, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        const string operacao = "identity.user.lookup";
        await RequireVisibleOrganizationAsync(contexto, organizationId, cancellationToken);
        contexto = await RefreshAuthorityAsync(contexto, cancellationToken);
        await AuditedAccess.RequireAsync(_audit, contexto, Permission.UserManage, organizationId, operacao, "organization", organizationId.ToString(), cancellationToken);
        var normalizado = User.NormalizeEmail(email) ?? throw new IdentityValidationException("Informe o e-mail completo da pessoa.");
        ConsumeLookupBudget(contexto);

        var usuario = await _users.FindByEmailAsync(normalizado, cancellationToken);
        var resultado = await ClassifyForAssociationAsync(contexto, usuario, organizationId, cancellationToken);
        await _audit.WriteAsync(new AuditEntry(operacao, "user", usuario is null ? null : usuario.Id.ToString(), AuditOutcome.Success), cancellationToken);
        if (resultado.Outcome != AssociationLookupOutcome.Eligible)
        {
            return new AssociationLookupView(resultado.Outcome, null);
        }

        // E071-18-01: a identidade confirmada vira uma referência assinada, vinculada ao tenant, a quem identificou, ao destino, à pessoa e ao e-mail identificado. Sem protetor configurado, falha fechado (sem referência não há associação).
        var referencia = _reference?.Issue(contexto.TenantId.Value, contexto.Principal?.UserId ?? Guid.Empty, organizationId, usuario!.Id, normalizado);
        return new AssociationLookupView(resultado.Outcome, usuario!.DisplayName, referencia);
    }

    /// <summary>
    /// DE-E07-A04 e E071-18-01: ASSOCIA a pessoa existente (a identidade que o administrador identificou e confirmou, apresentada pela REFERÊNCIA assinada) à organização de destino reaproveitando a concessão transacional existente (<see cref="SetRoleAsync"/>): as MESMAS autorizações são exigidas de novo, sob a trava (autoridade persistida, autoridade
    /// local, permissões e abrangência anteriores e resultantes, vínculos aditivos, último administrador, auditoria na mesma transação). A localização anterior não vale como autorização. Só a PRIMEIRA associação (sem concessão na organização) de pessoa ATIVA; não reativa, não readmite,
    /// não renova token, não altera dados globais, credenciais nem sessões, e não consome vaga (a pessoa já ocupa a sua).
    /// </summary>
    public async Task<AssociationView> AssociateByReferenceAsync(Guid organizationId, string? reference, Role role, CancellationToken cancellationToken = default, SensitiveAudit? sensitive = null, IReadOnlyList<StructureLinkRequest?>? structureLinks = null)
    {
        var contexto = _context.GetRequired();
        const string operacao = "identity.grant.set";
        UserOrganizationGrant.ValidateRole(role);
        await RequireVisibleOrganizationAsync(contexto, organizationId, cancellationToken);
        contexto = await RefreshAuthorityAsync(contexto, cancellationToken);
        await AuditedAccess.RequireAsync(_audit, contexto, Permission.UserManage, organizationId, operacao, "organization", organizationId.ToString(), cancellationToken); // antes de revelar qualquer coisa sobre a pessoa
        ConsumeLookupBudget(contexto);

        // E071-18-01: a pessoa é a DA REFERÊNCIA (o e-mail não é resolvido de novo). Referência ausente, adulterada, vencida ou de outro contexto (tenant, quem identificou, destino): recusa única, orientando nova identificação.
        var confirmacao = _reference?.TryOpen(reference);
        if (confirmacao is null || confirmacao.TenantId != contexto.TenantId.Value || confirmacao.ActorUserId != contexto.Principal?.UserId || confirmacao.OrganizationId != organizationId)
        {
            await _audit.WriteAsync(new AuditEntry(operacao, "organization", organizationId.ToString(), AuditOutcome.Denied), cancellationToken);
            throw new AssociationConfirmationInvalidException();
        }

        try
        {
            await SetRoleAsync(organizationId, confirmacao.UserId, role, cancellationToken, sensitive, structureLinks, confirmation: confirmacao);
        }
        catch (AssociationConfirmationInvalidException)
        {
            // A identificação deixou de valer SOB A TRAVA (a pessoa trocou de e-mail, ou outra assumiu o e-mail): a transação foi desfeita; a recusa é registrada aqui, fora dela, como as demais negações.
            await _audit.WriteAsync(new AuditEntry(operacao, "organization", organizationId.ToString(), AuditOutcome.Denied), cancellationToken);
            throw;
        }

        var detalhe = await _store.GetDetailAsync(confirmacao.UserId, _clock.GetUtcNow(), cancellationToken);
        return new AssociationView(confirmacao.UserId, detalhe?.User.DisplayName ?? string.Empty);
    }

    private void ConsumeLookupBudget(RequestContext contexto)
    {
        if (_lookupLimiter is not null && contexto.Principal is { } responsavel)
        {
            _lookupLimiter.Consume(contexto.TenantId.Value, responsavel.UserId);
        }
    }

    private async Task<AssociationLookupView> ClassifyForAssociationAsync(RequestContext contexto, User? usuario, Guid organizationId, CancellationToken cancellationToken)
    {
        if (usuario is null)
        {
            return new AssociationLookupView(AssociationLookupOutcome.NotFound, null);
        }

        if (contexto.Principal?.UserId == usuario.Id || usuario.Status != UserStatus.Active)
        {
            return new AssociationLookupView(AssociationLookupOutcome.NotEligible, null);
        }

        var concessao = await _grants.FindAsync(usuario.Id, organizationId, cancellationToken);
        return concessao is not null
            ? new AssociationLookupView(AssociationLookupOutcome.AlreadyMember, null)
            : new AssociationLookupView(AssociationLookupOutcome.Eligible, usuario.DisplayName);
    }


    /// <summary>
    /// Retira o vínculo do usuário com a organização (e os ajustes individuais desse escopo). 07.1 B2: é uma revogação LOCAL (as demais organizações, a situação cadastral e as sessões ficam como estão); só quem alcança TODO o acesso do alvo
    /// na organização a faz (um restrito por vínculos não revoga quem tem a organização inteira nem quem está em outra unidade); e os vínculos de unidade e setor dessa organização saem junto, para não restringir às escondidas uma concessão futura
    /// (ficam só se o usuário ainda tem acesso de escopo do tenant, que eles continuam restringindo nessa organização).
    /// </summary>
    public async Task RevokeRoleAsync(Guid organizationId, Guid userId, CancellationToken cancellationToken = default, SensitiveAudit? sensitive = null)
    {
        var contexto = _context.GetRequired();
        const string operacao = "identity.grant.revoke";
        await RequireVisibleOrganizationAsync(contexto, organizationId, cancellationToken);
        await AuditedAccess.RequireAsync(_audit, contexto, Permission.UserManage, organizationId, operacao, "user", userId.ToString(), cancellationToken);
        var agora = _clock.GetUtcNow();

        await _store.RunExclusiveAsync(async ct =>
        {
            contexto = await RefreshAuthorityAsync(contexto, ct);
            var detalhe = await RequireAdministrableAsync(contexto, userId, Permission.UserManage, operacao, ct, localOrganizationId: organizationId); // E071-06-03: local (as demais organizações do alvo não são assunto)
            var eraAdministrador = IsUsableAdministrator(detalhe);
            var concessao = await _grants.FindAsync(userId, organizationId, ct) ?? throw new IdentityResourceNotFoundException("Concessão");
            await RequireGrantReachAsync(contexto, organizationId, userId, operacao, ct); // o restrito só revoga o que está inteiro dentro da própria abrangência
            await _store.RemoveOverridesAsync(userId, organizationId, ct);
            await _grants.RemoveAsync(concessao, ct);

            var orfaos = new List<UserStructureLink>();
            if (_structureLinks is not null && detalhe.Grants.All(g => g.OrganizationId is not null))
            {
                orfaos.AddRange((await _structureLinks.ListByUserAsync(userId, ct)).Where(l => l.OrganizationId == organizationId));
                foreach (var orfao in orfaos)
                {
                    var rastreado = await _structureLinks.FindAsync(userId, orfao.Id, ct);
                    if (rastreado is not null)
                    {
                        await _structureLinks.RemoveAsync(rastreado, ct);
                    }
                }
            }

            await RequireResultantAuthorityAsync(contexto, userId, EffectiveOf(detalhe), operacao, ct); // E071-08-02: sair os ajustes da organização pode restaurar uma concessão de tenant que uma restrição suprimia
            await EnsureAdministratorRemainsAsync(eraAdministrador, agora, ct);
            await StoreConfirmationAsync(contexto, sensitive, userId, ct);
            await StoreSuccessAsync(contexto, operacao, userId, ct);
            foreach (var _ in orfaos)
            {
                await StoreSuccessAsync(contexto, "identity.structure-link.remove", userId, ct); // um evento por vínculo que saiu junto com a concessão
            }

            return true;
        }, cancellationToken);
    }

    // Permissões individuais

    /// <summary>
    /// Concede ou retira (Grant/Deny) uma permissão individual no escopo. Regras: só <see cref="Permission.UserPermissionManage"/>; o responsável precisa TER a permissão no escopo para concedê-la; o alvo tem de ter concessão no escopo;
    /// restrição de organização é recusada se a permissão vem do tenant (a concessão mais abrangente não é contornada).
    /// </summary>
    public async Task SetOverrideAsync(Guid userId, Guid? organizationId, Permission permission, OverrideEffect effect, CancellationToken cancellationToken = default, SensitiveAudit? sensitive = null)
    {
        var contexto = _context.GetRequired();
        const string operacao = "identity.permission.override.set";
        var agora = _clock.GetUtcNow();

        await _store.RunExclusiveAsync(async ct =>
        {
            contexto = await RefreshAuthorityAsync(contexto, ct);
            var detalhe = await RequireAdministrableAsync(contexto, userId, Permission.UserPermissionManage, operacao, ct, localOrganizationId: organizationId); // E071-06-03: local quando o escopo é uma organização; o escopo do tenant (nulo) é global
            await RequireGrantReachAsync(contexto, organizationId, userId, operacao, ct);
            if (!PermissionCatalog.IsValidInScope(permission, organizationId))
            {
                throw new IdentityValidationException("Esta permissão não pode ser personalizada neste escopo.");
            }

            if (!detalhe.Grants.Any(g => g.OrganizationId == organizationId))
            {
                throw new IdentityValidationException("O usuário não tem vínculo neste escopo.");
            }

            // Só concede o que tem, no próprio escopo. A restrição não dá privilégio, mas exige cobertura do alvo (já conferida).
            if (effect == OverrideEffect.Grant && !contexto.IsAllowed(permission, organizationId))
            {
                await _audit.WriteAsync(new AuditEntry(operacao, "user", userId.ToString(), AuditOutcome.Denied), ct);
                throw new AccessDeniedException(permission);
            }

            // Restrição de organização contra permissão que o usuário tem por concessão de tenant: recusada (precedência entre escopos).
            if (effect == OverrideEffect.Deny && organizationId is not null)
            {
                var doTenant = EffectivePermissions.Compute(detalhe.Grants, detalhe.Overrides).Any(g => g.OrganizationId is null && g.Permission == permission);
                if (doTenant)
                {
                    throw new IdentityValidationException("O usuário tem esta permissão por vínculo com o tenant inteiro; a restrição só vale por organização se o vínculo for por organização.");
                }
            }

            var eraAdministrador = IsUsableAdministrator(detalhe);
            var existente = await _store.FindOverrideAsync(userId, organizationId, permission, ct);
            if (existente is null)
            {
                await _store.AddOverrideAsync(UserPermissionOverride.Create(contexto.TenantId, userId, organizationId, permission, effect, agora, contexto.Principal?.UserId), ct);
            }
            else
            {
                existente.Replace(effect, agora, contexto.Principal?.UserId); // a troca fica PENDENTE no DbContext: quem a grava é a conferência do estado resultante (abaixo), que a enxerga
            }

            await RequireResultantAuthorityAsync(contexto, userId, EffectiveOf(detalhe), operacao, ct); // E071-08-02: trocar a restrição por concessão também devolve o que ela suprimia
            await EnsureAdministratorRemainsAsync(eraAdministrador, agora, ct);
            await StoreConfirmationAsync(contexto, sensitive, userId, ct);
            await StoreSuccessAsync(contexto, operacao + "." + effect.ToString().ToLowerInvariant(), userId, ct);
            return true;
        }, cancellationToken);
    }

    /// <summary>Remove um ajuste individual (volta ao padrão do perfil para essa permissão).</summary>
    public async Task RemoveOverrideAsync(Guid userId, Guid? organizationId, Permission permission, CancellationToken cancellationToken = default, SensitiveAudit? sensitive = null)
    {
        var contexto = _context.GetRequired();
        const string operacao = "identity.permission.override.remove";
        var agora = _clock.GetUtcNow();

        await _store.RunExclusiveAsync(async ct =>
        {
            contexto = await RefreshAuthorityAsync(contexto, ct);
            var detalhe = await RequireAdministrableAsync(contexto, userId, Permission.UserPermissionManage, operacao, ct, localOrganizationId: organizationId); // E071-06-03: local quando o escopo é uma organização; o escopo do tenant (nulo) é global
            await RequireGrantReachAsync(contexto, organizationId, userId, operacao, ct);
            var eraAdministrador = IsUsableAdministrator(detalhe);
            var existente = await _store.FindOverrideAsync(userId, organizationId, permission, ct) ?? throw new IdentityResourceNotFoundException("Ajuste");

            // Remover uma restrição devolve a permissão: só quem a tem (e cobre o resultado) pode fazê-lo.
            if (existente.Effect == OverrideEffect.Deny && !contexto.IsAllowed(permission, organizationId))
            {
                await _audit.WriteAsync(new AuditEntry(operacao, "user", userId.ToString(), AuditOutcome.Denied), ct);
                throw new AccessDeniedException(permission);
            }

            await _store.RemoveOverrideAsync(existente, ct);
            await RequireResultantAuthorityAsync(contexto, userId, EffectiveOf(detalhe), operacao, ct); // E071-08-02: remover a restrição de organização pode restaurar a permissão de TENANT: exige a cobertura do tenant
            await EnsureAdministratorRemainsAsync(eraAdministrador, agora, ct);
            await StoreConfirmationAsync(contexto, sensitive, userId, ct);
            await StoreSuccessAsync(contexto, operacao, userId, ct);
            return true;
        }, cancellationToken);
    }

    /// <summary>Restaura o padrão do perfil: remove TODOS os ajustes do usuário (de um escopo, ou de todos com <c>scopeSpecified</c> falso).</summary>
    public async Task ResetOverridesAsync(Guid userId, bool scopeSpecified, Guid? organizationId, CancellationToken cancellationToken = default, SensitiveAudit? sensitive = null)
    {
        var contexto = _context.GetRequired();
        const string operacao = "identity.permission.override.reset";
        var agora = _clock.GetUtcNow();

        await _store.RunExclusiveAsync(async ct =>
        {
            contexto = await RefreshAuthorityAsync(contexto, ct);
            var detalhe = await RequireAdministrableAsync(contexto, userId, Permission.UserPermissionManage, operacao, ct, localOrganizationId: scopeSpecified ? organizationId : null); // E071-06-03: local só com UMA organização; o escopo do tenant e "todos os escopos" são globais
            foreach (var escopo in scopeSpecified ? new[] { organizationId } : detalhe.Grants.Select(g => g.OrganizationId).Distinct().ToArray())
            {
                await RequireGrantReachAsync(contexto, escopo, userId, operacao, ct);
            }

            var eraAdministrador = IsUsableAdministrator(detalhe);

            // Remover restrições devolve permissões: o responsável só restaura se TEM tudo o que voltaria.
            var alvos = detalhe.Overrides.Where(o => !scopeSpecified || o.OrganizationId == organizationId).ToList();
            foreach (var ajuste in alvos.Where(o => o.Effect == OverrideEffect.Deny))
            {
                if (!contexto.IsAllowed(ajuste.Permission, ajuste.OrganizationId))
                {
                    await _audit.WriteAsync(new AuditEntry(operacao, "user", userId.ToString(), AuditOutcome.Denied), ct);
                    throw new AccessDeniedException(ajuste.Permission);
                }
            }

            foreach (var escopo in alvos.Select(o => o.OrganizationId).Distinct())
            {
                await _store.RemoveOverridesAsync(userId, escopo, ct);
            }

            await RequireResultantAuthorityAsync(contexto, userId, EffectiveOf(detalhe), operacao, ct); // E071-08-02: restaurar o padrão remove restrições; o que elas suprimiam (inclusive de tenant) exige a cobertura de quem restaura
            await EnsureAdministratorRemainsAsync(eraAdministrador, agora, ct);
            await StoreConfirmationAsync(contexto, sensitive, userId, ct);
            await StoreSuccessAsync(contexto, operacao, userId, ct);
            return true;
        }, cancellationToken);
    }

    /// <summary>
    /// BL-60: o evento PRINCIPAL de sucesso de uma operação de usuário, guardado na outbox do Identity na MESMA transação e sob a mesma trava da operação (mesmo ator, origem e instante que a escrita direta tinha). Operação desfeita não deixa
    /// o evento; operação confirmada não o perde. A entrega à trilha é depois, pelo Worker, idempotente pelo Id da linha. As negações (<see cref="AuditOutcome.Denied"/>) continuam diretas. Só dentro do trecho exclusivo (falha fechado fora dele).
    /// </summary>
    internal Task StoreSuccessAsync(RequestContext contexto, string operation, Guid userId, CancellationToken cancellationToken) =>
        _store.AddPendingAuditAsync(
            PendingAudit.Create(contexto.TenantId, new AuditEntry(operation, "user", userId.ToString(), AuditOutcome.Success), contexto.Principal?.UserId, contexto.Origin, _clock.GetUtcNow()),
            cancellationToken);

    /// <summary>
    /// H06-UI-09: guarda o registro da confirmação (com o motivo) na outbox do Identity, na MESMA transação e sob a mesma trava da operação. Chamado como ÚLTIMO passo do trecho exclusivo: se qualquer regra anterior falha ou a transação é desfeita,
    /// o registro some junto; se é confirmada, o registro existe. Sem confirmação informada (chamada interna), nada a guardar.
    /// </summary>
    internal Task StoreConfirmationAsync(RequestContext contexto, SensitiveAudit? sensitive, Guid userId, CancellationToken cancellationToken)
    {
        if (sensitive is null)
        {
            return Task.CompletedTask;
        }

        var entrada = new AuditEntry(sensitive.Operation, "user", userId.ToString(), AuditOutcome.Success, Reason: sensitive.Reason);
        return _store.AddPendingAuditAsync(PendingAudit.Create(contexto.TenantId, entrada, contexto.Principal?.UserId, contexto.Origin, _clock.GetUtcNow()), cancellationToken);
    }

    /// <summary>Para os serviços irmãos do mesmo módulo que precisam do trecho exclusivo (transação e trava do tenant) em torno de uma operação própria.</summary>
    internal Task<T> RunExclusiveAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken) => _store.RunExclusiveAsync(action, cancellationToken);

    // Regras de segurança (reutilizadas pela redefinição de acesso e pela revogação de sessões)

    /// <summary>
    /// Carrega o alvo, confirma que o responsável o enxerga e o ADMINISTRA: tem a permissão da operação em todos os escopos do alvo, as permissões efetivas do alvo estão cobertas pelas dele, e não é o próprio usuário.
    /// A negação entra na auditoria.
    /// </summary>
    /// <param name="localOrganizationId">
    /// E071-06-03 e E071-06-01: operação LOCAL, que só altera o acesso do alvo NESTA organização (concessão ou troca de perfil, ajustes individuais e vínculos dela, revogação do acesso a ela). A autoridade exigida é sobre o contexto efetivamente alterado,
    /// não sobre as outras organizações do alvo: a permissão da operação nela, a cobertura das permissões efetivas do alvo nela (e as de escopo do tenant, que também a alcançam) e o alcance estrutural sobre o estado ANTERIOR do alvo nela
    /// (quem é restrito por vínculos só altera a abrangência de quem JÁ estava inteiro na dele; nunca de quem tinha a organização inteira ou unidades de fora). O estado RESULTANTE é conferido por quem grava
    /// (<see cref="RequireGrantReachAsync"/> e os vínculos próprios). Nulo: operação GLOBAL (todos os contextos do alvo: dados, situação, token, sessões, revogação, ajustes de escopo do tenant). A classificação é pelo efeito real, nunca pela rota.
    /// 07.1 B2 (R5) e E071-10-01: a operação GLOBAL exige, além das permissões, o ALCANCE ESTRUTURAL (<see cref="HasStructureReachAsync"/>): quem é RESTRITO por vínculos numa organização que o alvo alcança, por concessão da organização OU de tenant, só opera se TODO o acesso
    /// do alvo ali cabe na própria abrangência. É parte da autorização global, não um opcional de cada chamador.
    /// </param>
    internal async Task<UserDetail> RequireAdministrableAsync(RequestContext contexto, Guid userId, Permission permission, string operation, CancellationToken cancellationToken, Guid? localOrganizationId = null, AssociationConfirmation? confirmation = null)
    {
        // E06-03: também aqui a autoridade de quem administra é a PERSISTIDA agora (cruzada com a da requisição), para os chamadores que não passam pela trava de admissão (por exemplo, a emissão de redefinição de senha).
        contexto = await RefreshAuthorityAsync(contexto, cancellationToken);
        // DE-E07-A04: SÓ a primeira associação (local, por e-mail) carrega a pessoa sem a regra de visibilidade da consulta ordinária; TODAS as demais verificações abaixo valem do mesmo jeito.
        var detalhe = confirmation is not null && localOrganizationId is { } destino
            ? await LoadForFirstAssociationAsync(userId, destino, confirmation, cancellationToken)
            : await LoadVisibleAsync(contexto, userId, cancellationToken);

        var proprio = contexto.Principal?.UserId == userId;
        var permitido = !proprio && (localOrganizationId is { } local
            ? contexto.IsAllowed(permission, local) && CoversInOrganization(contexto, detalhe, local) && await HasPreviousReachInOrganizationAsync(contexto, detalhe, local, cancellationToken)
            : HoldsInAllScopes(contexto, permission, detalhe) && Covers(contexto, detalhe) && await HasStructureReachAsync(contexto, detalhe, cancellationToken));
        if (!permitido)
        {
            await _audit.WriteAsync(new AuditEntry(operation, "user", userId.ToString(), AuditOutcome.Denied), cancellationToken);
            throw new AccessDeniedException(permission);
        }

        return detalhe;
    }

    /// <summary>E071-06-03: as permissões efetivas do alvo que alcançam ESTA organização (as dela e as de escopo do tenant) estão entre as do responsável. As das outras organizações do alvo não são assunto de uma operação local.</summary>
    private static bool CoversInOrganization(RequestContext contexto, UserDetail alvo, Guid organizationId) =>
        EffectivePermissions.Compute(alvo.Grants, alvo.Overrides)
            .Where(g => g.OrganizationId is null || g.OrganizationId == organizationId)
            .All(g => contexto.IsAllowed(g.Permission, g.OrganizationId));

    /// <summary>
    /// E071-06-01: a abrangência ANTERIOR do alvo na organização cabe na do responsável. Quem tem a organização inteira não é limitado. O alvo sem acesso nenhum à organização (nem concessão dela, nem de escopo do tenant) não tem o que alcançar (primeira concessão).
    /// Com acesso, o alvo precisa ter vínculos na organização, todos dentro dos do responsável: sem vínculo o acesso anterior é a organização inteira, que um restrito não alcança (e que ele transformaria, ao acrescentar o primeiro vínculo, numa abrangência que passaria a lhe parecer alcançável).
    /// </summary>
    private async Task<bool> HasPreviousReachInOrganizationAsync(RequestContext contexto, UserDetail alvo, Guid organizationId, CancellationToken cancellationToken)
    {
        if (contexto.HasWholeOrganization(organizationId) || !alvo.Grants.Any(g => g.OrganizationId is null || g.OrganizationId == organizationId))
        {
            return true;
        }

        var vinculos = _structureLinks is null ? Array.Empty<UserStructureLink>() : (await _structureLinks.ListByUserAsync(alvo.User.Id, cancellationToken)).Where(l => l.OrganizationId == organizationId).ToArray();
        return vinculos.Length > 0 && vinculos.All(l => contexto.IsWithinStructureLinks(organizationId, l.BusinessUnitId, l.DepartmentId));
    }

    /// <summary>
    /// E071-10-01: as organizações que o alvo ALCANÇA são as das concessões organizacionais e, se ele tem concessão de TENANT (que alcança todas, inclusive as futuras), toda organização em que o RESPONSÁVEL tem vínculos restritivos (nas demais o responsável
    /// tem a organização inteira e nada há a comparar). Em cada uma: o responsável com a organização inteira alcança tudo; o restrito só alcança o alvo se este tem vínculos ali (sem vínculo, a organização inteira) e todos dentro dos do responsável.
    /// Uma concessão organizacional redundante não muda a decisão: a organização entra no conjunto (sem duplicar) de qualquer forma. Não confundir com a cobertura de permissões (<see cref="Covers"/>).
    /// </summary>
    private async Task<bool> HasStructureReachAsync(RequestContext contexto, UserDetail alvo, CancellationToken cancellationToken)
    {
        var alcancadas = alvo.Grants.Where(g => g.OrganizationId is not null).Select(g => g.OrganizationId!.Value).ToHashSet();
        if (alvo.Grants.Any(g => g.OrganizationId is null) && contexto.Principal is { } responsavel)
        {
            alcancadas.UnionWith(responsavel.StructureLinks.Select(l => l.OrganizationId));
        }

        return await HasStructureReachInAsync(contexto, alvo, alcancadas, cancellationToken);
    }

    /// <summary>A regra de abrangência (<see cref="HasStructureReachAsync"/>) sobre as organizações informadas: o responsável com a organização inteira alcança; o restrito só alcança quem tem vínculos ali, todos dentro dos dele.</summary>
    private async Task<bool> HasStructureReachInAsync(RequestContext contexto, UserDetail alvo, IEnumerable<Guid> organizacoes, CancellationToken cancellationToken)
    {
        IReadOnlyList<UserStructureLink>? vinculos = null;
        foreach (var organizacao in organizacoes)
        {
            if (contexto.HasWholeOrganization(organizacao))
            {
                continue;
            }

            vinculos ??= _structureLinks is null ? Array.Empty<UserStructureLink>() : await _structureLinks.ListByUserAsync(alvo.User.Id, cancellationToken);
            var naOrganizacao = vinculos.Where(l => l.OrganizationId == organizacao).ToList();
            if (naOrganizacao.Count == 0 || !naOrganizacao.All(l => contexto.IsWithinStructureLinks(organizacao, l.BusinessUnitId, l.DepartmentId)))
            {
                return false;
            }
        }

        return true;
    }

    /// <summary>
    /// DE-E07-A04: a pessoa da PRIMEIRA associação a uma organização: do tenant (a leitura é do tenant do contexto), ATIVA e ainda SEM concessão nessa organização. Não é a visibilidade da consulta ordinária (que não é relaxada em lugar nenhum): vale só para este caminho.
    /// Pessoa não ativa (pendente, expirada, cancelada ou inativa) nunca é reativada, readmitida nem tem token renovado por aqui.
    /// </summary>
    private async Task<UserDetail> LoadForFirstAssociationAsync(Guid userId, Guid organizationId, AssociationConfirmation confirmation, CancellationToken cancellationToken)
    {
        var detalhe = await _store.GetDetailAsync(userId, _clock.GetUtcNow(), cancellationToken) ?? throw new IdentityResourceNotFoundException("Usuário");
        // E071-18-01: SOB A TRAVA, a pessoa carregada precisa ainda ter o e-mail que o administrador identificou (troca de e-mail ou e-mail assumido por outra pessoa depois da confirmação invalida a operação inteira).
        if (_reference is null || !System.Security.Cryptography.CryptographicOperations.FixedTimeEquals(_reference.HashEmail(detalhe.User.Email), confirmation.EmailHash))
        {
            throw new AssociationConfirmationInvalidException();
        }

        if (detalhe.User.Status != UserStatus.Active)
        {
            throw new UserNotEligibleForAssociationException(UserNotEligibleForAssociationException.NotEligibleCode);
        }

        if (detalhe.Grants.Any(g => g.OrganizationId == organizationId))
        {
            throw new UserNotEligibleForAssociationException(UserNotEligibleForAssociationException.AlreadyMemberCode);
        }

        return detalhe;
    }

    /// <summary>Para os serviços irmãos (vínculos de estrutura): o usuário só existe para quem o enxerga (UserRead).</summary>
    internal Task<UserDetail> LoadVisibleForReadAsync(RequestContext contexto, Guid userId, CancellationToken cancellationToken) =>
        LoadVisibleAsync(contexto, userId, cancellationToken);

    private async Task<UserDetail> LoadVisibleAsync(RequestContext contexto, Guid userId, CancellationToken cancellationToken)
    {
        var detalhe = await _store.GetDetailAsync(userId, _clock.GetUtcNow(), cancellationToken);
        var visiveis = contexto.OrganizationsWithPermission(Permission.UserRead);
        var visivel = detalhe is not null && (visiveis is null || detalhe.Grants.Any(g => g.OrganizationId is null || visiveis.Contains(g.OrganizationId.Value)));
        return visivel ? detalhe! : throw new IdentityResourceNotFoundException("Usuário");
    }

    /// <summary>As permissões efetivas do alvo (todos os escopos) estão entre as do responsável: quem administra nunca alcança quem tem mais do que ele.</summary>
    internal static bool Covers(RequestContext contexto, UserDetail alvo) =>
        EffectivePermissions.Compute(alvo.Grants, alvo.Overrides).All(g => contexto.IsAllowed(g.Permission, g.OrganizationId));

    /// <summary>
    /// E071-08-02: o EFEITO efetivo da alteração, não a rota nem o tipo. Chamado DEPOIS das escritas e ainda dentro da trava e da transação: descarrega as pendências rastreadas pelo DbContext, relê o alvo (todas as concessões e ajustes, inclusive os
    /// recém-escritos, que a mesma transação enxerga) e compara as permissões efetivas ANTERIORES com as RESULTANTES (<see cref="EffectivePermissions.Gained"/>, sobre o cálculo oficial). Cada permissão que o alvo GANHOU, em qualquer escopo, tem de estar
    /// coberta pela autoridade (relida) de quem opera: a de TENANT exige cobertura de tenant (que vale também para as organizações futuras, sem enumerar as existentes). Pega o que a regra por tipo não vê: remover uma restrição de organização ou revogar a
    /// concessão que a carregava restaura uma concessão de tenant suprimida; trocar a restrição por concessão faz o mesmo. Recusa desfaz tudo (a transação inteira) e registra a negação.
    /// </summary>
    private async Task RequireResultantAuthorityAsync(RequestContext contexto, Guid userId, IReadOnlyList<PermissionGrant> before, string operation, CancellationToken cancellationToken, bool userIsNew = false)
    {
        await _store.SaveChangesAsync(cancellationToken); // pendências ainda rastreadas pelo DbContext entram no estado resultante
        var depois = await _store.GetDetailAsync(userId, _clock.GetUtcNow(), cancellationToken) ?? throw new IdentityResourceNotFoundException("Usuário");
        var ganhos = EffectivePermissions.Gained(before, EffectivePermissions.Compute(depois.Grants, depois.Overrides));
        foreach (var ganho in ganhos)
        {
            if (!contexto.IsAllowed(ganho.Permission, ganho.OrganizationId))
            {
                await _audit.WriteAsync(new AuditEntry(operation, "user", userIsNew ? null : userId.ToString(), AuditOutcome.Denied), cancellationToken);
                throw new AccessDeniedException(ganho.Permission);
            }
        }

        // E071-12-01: a POSSE nominal não basta; o ganho também precisa caber na ABRANGÊNCIA estrutural de quem opera, sobre o estado RESULTANTE do alvo. Ganho de TENANT alcança todas as organizações (as do alvo e as de restrição do responsável:
        // a mesma regra de toda operação global); ganho de ORGANIZAÇÃO, só as organizações afetadas. Alteração local sem ganho não é afetada, e um ganho local numa organização em que o responsável tem a organização inteira passa.
        if (ganhos.Count > 0)
        {
            var alcanca = ganhos.Any(g => g.OrganizationId is null)
                ? await HasStructureReachAsync(contexto, depois, cancellationToken)
                : await HasStructureReachInAsync(contexto, depois, ganhos.Select(g => g.OrganizationId!.Value).Distinct().ToList(), cancellationToken);
            if (!alcanca)
            {
                await _audit.WriteAsync(new AuditEntry(operation, "user", userIsNew ? null : userId.ToString(), AuditOutcome.Denied), cancellationToken);
                throw new AccessDeniedException(ganhos.First().Permission);
            }
        }
    }

    private static IReadOnlyList<PermissionGrant> EffectiveOf(UserDetail detalhe) => EffectivePermissions.Compute(detalhe.Grants, detalhe.Overrides);

    private static bool HoldsInAllScopes(RequestContext contexto, Permission permission, UserDetail alvo)
    {
        var escopos = alvo.Grants.Select(g => g.OrganizationId).Distinct().ToList();
        if (escopos.Count == 0)
        {
            escopos.Add(null);
        }

        return escopos.All(escopo => contexto.IsAllowed(permission, escopo));
    }


    /// <summary>E06-03: dentro da trava, a autoridade de quem admite é relida e cruzada com a da requisição; o papel só é atribuído se AINDA couber nela, e a permissão de gerir usuários na organização ainda existir.</summary>
    private async Task<RequestContext> RevalidateAdmissionAuthorityAsync(RequestContext contexto, Guid organizationId, Role role, string operation, CancellationToken cancellationToken, IReadOnlyList<StructureLinkRequest>? proposedLinks = null)
    {
        var atual = await RefreshAuthorityAsync(contexto, cancellationToken);
        if (!atual.IsAllowed(Permission.UserManage, organizationId))
        {
            await _audit.WriteAsync(new AuditEntry(operation, "organization", organizationId.ToString(), AuditOutcome.Denied), cancellationToken);
            throw new AccessDeniedException(Permission.UserManage);
        }

        await RequireRoleAssignableAsync(atual, role, organizationId, operation, null, cancellationToken, proposedLinks);
        return atual;
    }

    /// <summary>
    /// 07.1 B2: o que a admissão vai gravar como ajuste individual, validado SOB a trava e com a autoridade já relida, ANTES de qualquer escrita: só quem tem <see cref="Permission.UserPermissionManage"/> na organização; permissão válida no escopo;
    /// concessão só do que o responsável TEM no escopo; e as permissões efetivas resultantes do novo usuário cobertas pelas do responsável (quem administra nunca cria quem tem mais do que ele).
    /// </summary>
    private async Task<IReadOnlyList<(UserPermissionOverride Entity, string Reason)>> PlanOverridesAsync(RequestContext atual, Guid organizationId, Guid userId, UserOrganizationGrant concessao, AdmissionPlan plano, string operation, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (plano.Overrides.Count == 0)
        {
            return Array.Empty<(UserPermissionOverride, string)>();
        }

        if (!atual.IsAllowed(Permission.UserPermissionManage, organizationId))
        {
            await _audit.WriteAsync(new AuditEntry(operation, "user", null, AuditOutcome.Denied), cancellationToken);
            throw new AccessDeniedException(Permission.UserPermissionManage);
        }

        var itens = new List<(UserPermissionOverride Entity, string Reason)>();
        foreach (var ajuste in plano.Overrides)
        {
            if (!PermissionCatalog.IsValidInScope(ajuste.Permission, organizationId))
            {
                throw new IdentityValidationException("Esta permissão não pode ser personalizada neste escopo.");
            }

            if (ajuste.Effect == OverrideEffect.Grant && !atual.IsAllowed(ajuste.Permission, organizationId))
            {
                await _audit.WriteAsync(new AuditEntry(operation, "user", null, AuditOutcome.Denied), cancellationToken);
                throw new AccessDeniedException(ajuste.Permission);
            }

            itens.Add((UserPermissionOverride.Create(atual.TenantId, userId, organizationId, ajuste.Permission, ajuste.Effect, now, atual.Principal?.UserId), ajuste.Reason));
        }

        var efetivas = EffectivePermissions.Compute(new[] { concessao }, itens.Select(i => i.Entity));
        if (!efetivas.All(g => atual.IsAllowed(g.Permission, g.OrganizationId)))
        {
            await _audit.WriteAsync(new AuditEntry(operation, "user", null, AuditOutcome.Denied), cancellationToken);
            throw new AccessDeniedException(Permission.UserPermissionManage);
        }

        return itens;
    }

    /// <summary>07.1 B2: a unidade e o setor de cada vínculo pedido existem no tenant e pertencem (ou servem) à organização. Leitura do Tenancy por contrato, em outra conexão, sem trava estrutural (ver o plano, 6.2).</summary>
    private async Task ValidateLinkTargetsAsync(Guid organizationId, IReadOnlyList<StructureLinkRequest> vinculos, CancellationToken cancellationToken)
    {
        if (vinculos.Count == 0)
        {
            return;
        }

        if (_units is null || _structure is null || _structureLinks is null)
        {
            throw new InvalidOperationException("Os vínculos de estrutura não estão disponíveis neste serviço: falha fechada.");
        }

        foreach (var vinculo in vinculos)
        {
            await StructureTargets.ValidateAsync(_units, _structure, organizationId, vinculo.BusinessUnitId, vinculo.DepartmentId, cancellationToken);
        }
    }

    /// <summary>07.1 B2: grava os vínculos pedidos (os que já existem, iguais, ficam como estão: idempotente) e devolve só os CRIADOS, para a auditoria.</summary>
    private async Task<IReadOnlyList<UserStructureLink>> AddLinksAsync(RequestContext atual, Guid userId, Guid organizationId, IReadOnlyList<StructureLinkRequest> vinculos, CancellationToken cancellationToken)
    {
        var criados = new List<UserStructureLink>();
        foreach (var pedido in vinculos)
        {
            if (await _structureLinks!.FindExactAsync(userId, organizationId, pedido.BusinessUnitId, pedido.DepartmentId, cancellationToken) is not null)
            {
                continue;
            }

            var vinculo = UserStructureLink.Create(atual.TenantId, userId, organizationId, pedido.BusinessUnitId, pedido.DepartmentId, _clock.GetUtcNow(), atual.Principal?.UserId);
            await _structureLinks.AddAsync(vinculo, cancellationToken);
            criados.Add(vinculo);
        }

        return criados;
    }

    private async Task AddOverridesAsync(IReadOnlyList<(UserPermissionOverride Entity, string Reason)> ajustes, CancellationToken cancellationToken)
    {
        foreach (var (entidade, _) in ajustes)
        {
            await _store.AddOverrideAsync(entidade, cancellationToken);
        }
    }

    /// <summary>07.1 B2: os eventos de detalhe da admissão (um por vínculo criado e por ajuste, com os MESMOS nomes dos avulsos), pela outbox, na mesma transação do evento principal.</summary>
    private async Task StoreExtrasEventsAsync(RequestContext atual, Guid userId, IReadOnlyList<UserStructureLink> vinculos, IReadOnlyList<(UserPermissionOverride Entity, string Reason)> ajustes, CancellationToken cancellationToken)
    {
        foreach (var _ in vinculos)
        {
            await StoreSuccessAsync(atual, "identity.structure-link.add", userId, cancellationToken);
        }

        foreach (var (entidade, motivo) in ajustes)
        {
            await StoreSuccessAsync(atual, "identity.permission.override.set." + entidade.Effect.ToString().ToLowerInvariant(), userId, cancellationToken);
            await StoreConfirmationAsync(atual, new SensitiveAudit("identity.user.permission.set.confirmed", motivo), userId, cancellationToken);
        }
    }
    private static bool IsTenantScopeUser(UserDetail detalhe) => detalhe.Grants.Any(g => g.OrganizationId is null);

    /// <summary>
    /// E06-03: relê, DENTRO da trava de admissão do tenant, a autoridade PERSISTIDA de quem administra e a cruza com a que a requisição trouxe (o principal é capturado ao autenticar, ANTES de esperar a trava, e ficaria
    /// obsoleto se outra operação o restringiu, o desativou ou lhe tirou a permissão enquanto esta esperava). Usuário ausente ou inativo: negado. A autoridade efetiva é a INTERSEÇÃO (permissões efetivas e vínculos): nunca excede
    /// a original nem a atual. Contexto de sistema não tem autoridade a reler. Todas as operações que mudam autoridade (concessões, ajustes, vínculos, situação, admissão) rodam sob a mesma trava, então a leitura vê tudo o que foi confirmado antes.
    /// </summary>
    internal async Task<RequestContext> RefreshAuthorityAsync(RequestContext contexto, CancellationToken cancellationToken)
    {
        if (contexto.Principal is not { } principal)
        {
            return contexto;
        }

        var detalhe = await _store.GetDetailAsync(principal.UserId, _clock.GetUtcNow(), cancellationToken);
        if (detalhe is null || detalhe.User.Status != UserStatus.Active)
        {
            await _audit.WriteAsync(new AuditEntry("identity.authority.revalidate", "user", principal.UserId.ToString(), AuditOutcome.Denied), cancellationToken);
            throw new AccessDeniedException(Permission.UserManage);
        }

        var vinculos = _structureLinks is null
            ? principal.StructureLinks
            : (await _structureLinks.ListByUserAsync(principal.UserId, cancellationToken)).Select(l => new StructureLink(l.OrganizationId, l.BusinessUnitId, l.DepartmentId)).ToList();
        return contexto.NarrowTo(EffectivePermissions.Compute(detalhe.Grants, detalhe.Overrides), vinculos);
    }

    /// <summary>
    /// E06-03: o resultado efetivo de uma concessão ou de um ajuste de permissão numa organização é o que conta. Quem é RESTRITO por vínculos nessa organização só concede dentro da própria abrangência: o alvo precisa já ter vínculos
    /// ali e todos eles dentro da do responsável. Sem isso, conceder um perfil (ou remover uma restrição) a quem não tem vínculo daria a organização inteira, mais do que o responsável alcança.
    /// </summary>
    private async Task RequireGrantReachAsync(RequestContext contexto, Guid? organizationId, Guid? targetUserId, string operation, CancellationToken cancellationToken, IReadOnlyList<StructureLinkRequest>? proposedLinks = null)
    {
        if (organizationId is not { } organizacao || contexto.HasWholeOrganization(organizacao))
        {
            return;
        }

        // 07.1 B2: o acesso RESULTANTE é o que conta: os vínculos que o alvo já tem na organização MAIS os que a mesma operação vai criar. Sem nenhum vínculo, o resultado seria a organização inteira (negado ao restrito);
        // com algum fora da abrangência de quem concede, também.
        var existentes = targetUserId is { } alvo && _structureLinks is not null
            ? (await _structureLinks.ListByUserAsync(alvo, cancellationToken)).Where(l => l.OrganizationId == organizacao).Select(l => (l.BusinessUnitId, l.DepartmentId)).ToList()
            : new List<(Guid? BusinessUnitId, Guid? DepartmentId)>();
        var resultantes = existentes.Concat((proposedLinks ?? Array.Empty<StructureLinkRequest>()).Select(l => (l.BusinessUnitId, l.DepartmentId))).ToList();
        if (resultantes.Count > 0 && resultantes.All(l => contexto.IsWithinStructureLinks(organizacao, l.BusinessUnitId, l.DepartmentId)))
        {
            return;
        }

        await _audit.WriteAsync(new AuditEntry(operation, "user", targetUserId?.ToString(), AuditOutcome.Denied), cancellationToken);
        throw new AccessDeniedException(Permission.UserPermissionManage);
    }

    /// <summary>
    /// Um papel só é atribuído por quem tem TODAS as permissões dele no escopo, e papéis acima de Atendente exigem <see cref="Permission.UserPermissionManage"/>. Assim o supervisor com UserManage cadastra atendentes, e nunca administradores.
    /// </summary>
    private async Task RequireRoleAssignableAsync(RequestContext contexto, Role role, Guid? organizationId, string operation, Guid? targetUserId, CancellationToken cancellationToken, IReadOnlyList<StructureLinkRequest>? proposedLinks = null)
    {
        UserOrganizationGrant.ValidateRole(role);

        // ADR 0043: os papéis da plataforma não existem em uma empresa contratante (nem para o administrador dela): só o tenant técnico os tem.
        if (role.IsPlatform())
        {
            await _audit.WriteAsync(new AuditEntry(operation, "user", targetUserId?.ToString(), AuditOutcome.Denied), cancellationToken);
            throw new AccessDeniedException(Permission.UserPermissionManage);
        }

        await RequireGrantReachAsync(contexto, organizationId, targetUserId, operation, cancellationToken, proposedLinks);

        var tudoCoberto = RolePermissions.Expand(role, organizationId).All(p => contexto.IsAllowed(p.Permission, p.OrganizationId));
        var basico = role is Role.User or Role.Attendant;
        if (tudoCoberto && (basico || contexto.IsAllowed(Permission.UserPermissionManage, organizationId)))
        {
            return;
        }

        await _audit.WriteAsync(new AuditEntry(operation, "user", targetUserId?.ToString(), AuditOutcome.Denied), cancellationToken);
        throw new AccessDeniedException(Permission.UserPermissionManage);
    }

    /// <summary>Um administrador essencial UTILIZÁVEL: ativo, com senha (não pendente, não federado) e com as permissões essenciais no escopo do tenant, calculadas pelas permissões EFETIVAS.</summary>
    public static bool IsUsableAdministrator(UserDetail detalhe)
    {
        if (detalhe.User.Status != UserStatus.Active
            || detalhe.User.AuthMode != UserAuthMode.Password
            || detalhe.User.PasswordHash.StartsWith('!'))
        {
            return false;
        }

        var efetivas = EffectivePermissions.Compute(detalhe.Grants, detalhe.Overrides);
        return EssentialAdministratorPermissions.All(p => efetivas.Any(g => g.Permission == p && g.OrganizationId is null));
    }

    /// <summary>Depois da mudança (já gravada, ainda dentro da trava e da transação), se quem foi tocado era um administrador utilizável e não sobrou nenhum, desfaz tudo.</summary>
    private async Task EnsureAdministratorRemainsAsync(bool touchedAnAdministrator, DateTimeOffset now, CancellationToken cancellationToken)
    {
        if (!touchedAnAdministrator)
        {
            return;
        }

        var candidatos = await _store.ListTenantScopeUsersAsync(now, cancellationToken);
        if (!candidatos.Any(IsUsableAdministrator))
        {
            throw new LastAdministratorException();
        }
    }

    private async Task<PasswordResetIssued> IssueFirstAccessTokenAsync(TenantId tenantId, Guid userId, Guid? issuedBy, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var vida = _options.FirstAccessLifetime;
        var limite = TimeSpan.FromHours(24);
        var duracao = vida <= TimeSpan.Zero ? TimeSpan.FromHours(24) : vida > limite ? limite : vida;
        var (token, hash) = ResetTokens.Generate();
        var registro = PasswordResetToken.Create(tenantId, userId, hash, now, duracao, issuedBy);
        await _auth.AddPasswordResetTokenAsync(registro, now, cancellationToken);
        return new PasswordResetIssued(token, registro.ExpiresAt);
    }

    private static void RequireUserRead(RequestContext contexto)
    {
        if (contexto.OrganizationsWithPermission(Permission.UserRead) is { Count: 0 })
        {
            throw new AccessDeniedException(Permission.UserRead);
        }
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
