using IaBimeta.Identity.Application;

namespace IaBimeta.Identity.Presentation;

/// <summary>
/// Corpo do login. O <c>Tenant</c> (slug) só escolhe onde procurar o usuário: a identidade e o tenant do contexto
/// vêm da sessão criada, nunca deste campo.
/// </summary>
public sealed record LoginRequest(string? Tenant, string? Email, string? Password);

public sealed record LoginResponse(string Token, DateTimeOffset ExpiresAt);

/// <summary>Troca da própria senha: a atual e a nova. Sem campo de usuário: o alvo é sempre o da sessão.</summary>
public sealed record ChangePasswordRequest(string? CurrentPassword, string? NewPassword);

/// <summary>Uso do token de redefinição (anônimo, como o login): o <c>Tenant</c> (slug) só escolhe onde procurar o usuário; o token é o segredo.</summary>
public sealed record RedeemPasswordResetRequest(string? Tenant, string? Email, string? Token, string? NewPassword);

/// <summary>O token de redefinição EM CLARO: aparece só nesta resposta (e nada o guarda em cache, log ou auditoria).</summary>
public sealed record PasswordResetResponse(string Token, DateTimeOffset ExpiresAt);

public sealed record RevokedSessionsResponse(int Revoked);

/// <summary>Corpo da criação de usuário. Sem campo de tenant nem de organização: a organização vem da rota e é validada.</summary>
public sealed record CreateUserRequest(string? Email, string? DisplayName, string? Password, string? Role, string? PreferredLocale = null);

public sealed record UserResponse(Guid Id, string Email, string DisplayName, DateTimeOffset CreatedAt, string? PreferredLocale)
{
    public static UserResponse From(UserView view) => new(view.Id, view.Email, view.DisplayName, view.CreatedAt, view.PreferredLocale?.ToString());
}

/// <summary>Corpo da troca do idioma preferido do próprio usuário (<c>null</c> limpa). Sem campo de usuário: o alvo é o da sessão.</summary>
public sealed record SetPreferredLocaleRequest(string? Locale);

/// <param name="StructureLinks">07.1 B2: vínculos de unidade e setor a acrescentar NA MESMA operação (opcional; omitido, nulo ou vazio: nenhum). A organização é a da rota.</param>
public sealed record GrantRoleRequest(string? Role, bool Confirmed = false, string? Reason = null, IReadOnlyList<StructureLinkDto?>? StructureLinks = null);

/// <summary>07.1 B2: um vínculo pedido junto da admissão ou da concessão. A organização vem da rota, nunca do corpo.</summary>
public sealed record StructureLinkDto(Guid? BusinessUnitId, Guid? DepartmentId);

/// <summary>07.1 B2: um ajuste individual pedido na admissão (permissão, efeito Grant ou Deny e o código do motivo), no escopo da organização da rota.</summary>
public sealed record AdmissionOverrideDto(string? Permission, string? Effect, string? Reason);

public sealed record UserAccessResponse(Guid UserId, string Email, string DisplayName, string Role, bool TenantWide)
{
    public static UserAccessResponse From(UserAccessView view) =>
        new(view.UserId, view.Email, view.DisplayName, view.Role.ToString(), view.TenantWide);
}

public sealed record GrantResponse(Guid? OrganizationId, string Role);

public sealed record PermissionGrantResponse(string Permission, Guid? OrganizationId);

/// <param name="Permissions">As permissões EFETIVAS da sessão (perfil + ajustes individuais, com o teto do Embedded). A interface as usa para decidir o que mostrar; o servidor continua sendo a autoridade.</param>
/// <param name="RestrictedOrganizationIds">H06-UI-02: organizações em que a abrangência do usuário é parcial (vínculos). Só apresentação.</param>
public sealed record CurrentUserResponse(Guid Id, string Email, string DisplayName, IReadOnlyList<GrantResponse> Grants, string? PreferredLocale, IReadOnlyList<PermissionGrantResponse> Permissions, IReadOnlyList<Guid>? RestrictedOrganizationIds = null)
{
    public static CurrentUserResponse From(CurrentUserView view) =>
        new(
            view.Id,
            view.Email,
            view.DisplayName,
            view.Grants.Select(g => new GrantResponse(g.OrganizationId, g.Role.ToString())).ToList(),
            view.PreferredLocale?.ToString(),
            (view.Permissions ?? Array.Empty<IaBimeta.SharedKernel.PermissionGrant>()).Select(p => new PermissionGrantResponse(p.Permission.ToString(), p.OrganizationId)).ToList());
}

// Administração de usuários (Etapa 01)

/// <param name="StructureLinks">07.1 B2: vínculos de unidade e setor gravados NA MESMA transação da admissão (opcional; omitido, nulo ou vazio: nenhum, e a abrangência é a organização inteira).</param>
/// <param name="PermissionOverrides">07.1 B2: ajustes individuais gravados na mesma transação (opcional; exigem <paramref name="Confirmed"/> e um motivo por ajuste).</param>
public sealed record AdmitUserRequest(string? Email, string? DisplayName, string? Role, string? PreferredLocale, IReadOnlyList<StructureLinkDto?>? StructureLinks = null, IReadOnlyList<AdmissionOverrideDto?>? PermissionOverrides = null, bool Confirmed = false);

/// <summary>DE-E07-A04: a localização por e-mail COMPLETO, só para associar. O tenant vem da sessão; a organização, da rota.</summary>
public sealed record LookupUserRequest(string? Email);

/// <param name="Outcome">NotFound | Eligible | AlreadyMember | NotEligible (a situação exata nunca é revelada).</param>
/// <param name="DisplayName">Só quando Eligible.</param>
/// <param name="Reference">E071-18-01: só quando Eligible: a referência opaca e assinada da identidade confirmada, que a associação apresenta de volta.</param>
public sealed record LookupUserResponse(string Outcome, string? DisplayName, string? Reference = null);

/// <summary>DE-E07-A04 e E071-18-01: a associação da pessoa identificada e confirmada, apresentada pela REFERÊNCIA devolvida na localização (o e-mail não é enviado nem resolvido de novo). Confirmação, motivo predefinido e vínculos como em <see cref="GrantRoleRequest"/>.</summary>
public sealed record AssociateUserRequest(string? Reference, string? Role, bool Confirmed = false, string? Reason = null, IReadOnlyList<StructureLinkDto?>? StructureLinks = null);

public sealed record AssociationResponse(Guid UserId, string DisplayName);

public sealed record UpdateUserRequest(string? Email, string? DisplayName);

public sealed record SetPermissionOverrideRequest(Guid? OrganizationId, string? Permission, string? Effect, bool Confirmed = false, string? Reason = null);

public sealed record ResetPermissionOverridesRequest(bool AllScopes, Guid? OrganizationId, bool Confirmed = false, string? Reason = null);

/// <summary>H06-UI-09: a confirmação explícita e o motivo das operações administrativas sensíveis (validados no backend).</summary>
public sealed record SensitiveRequest(bool Confirmed = false, string? Reason = null);

/// <summary>Vínculo do usuário com uma unidade e/ou um setor de uma organização (Etapa 06). Restringe; nunca concede.</summary>
public sealed record AddStructureLinkRequest(Guid OrganizationId, Guid? BusinessUnitId, Guid? DepartmentId);

/// <summary>Mapeamento de identificador externo (Etapa 06). O código é texto (zeros à esquerda preservados); Kind: Organization, BusinessUnit ou Department.</summary>
public sealed record CreateStructureMappingRequest(string? Kind, string? ExternalCode, Guid? OrganizationId, Guid? BusinessUnitId, Guid? DepartmentId);

public sealed record ChangeStructureMappingRequest(string? ExternalCode);

public sealed record AdmissionResponse(UserListItemView User, string Token, DateTimeOffset ExpiresAt);

public sealed record FirstAccessResponse(string Token, DateTimeOffset ExpiresAt);

public sealed record RoleDefaultResponse(string Role, string Profile, IReadOnlyList<string> OrganizationPermissions, IReadOnlyList<string> TenantPermissions);

public sealed record PermissionCatalogResponse(IReadOnlyList<PermissionInfoResponse> Permissions, IReadOnlyList<RoleDefaultResponse> Roles);

/// <summary>07.1 B3: o catálogo oficial de motivos predefinidos por operação sensível (<c>Kind</c> em camelCase: deactivate, roleChange, roleRevoke, permission, sessions, linkRemoval).</summary>
public sealed record SensitiveReasonCatalogResponse(IReadOnlyList<SensitiveReasonOperationResponse> Operations);

public sealed record SensitiveReasonOperationResponse(string Kind, IReadOnlyList<SensitiveReasonResponse> Reasons);

public sealed record SensitiveReasonResponse(string Code, string Description);

public sealed record PermissionInfoResponse(string Permission, string Group, string Label, bool TenantOnly);
