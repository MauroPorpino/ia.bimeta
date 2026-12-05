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

public sealed record GrantRoleRequest(string? Role, bool Confirmed = false, string? Reason = null);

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

public sealed record AdmitUserRequest(string? Email, string? DisplayName, string? Role, string? PreferredLocale);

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

public sealed record PermissionInfoResponse(string Permission, string Group, string Label, bool TenantOnly);
