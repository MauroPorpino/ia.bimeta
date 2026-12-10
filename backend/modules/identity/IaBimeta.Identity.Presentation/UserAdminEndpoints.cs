using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace IaBimeta.Identity.Presentation;

/// <summary>
/// Administração de usuários do tenant (Etapa 01). Nenhuma rota aceita tenant em corpo, query ou rota. As regras de elevação, de último administrador, de vagas e de habilitação vivem no <see cref="UserAdminService"/>: aqui só se traduz HTTP.
/// O token de primeiro acesso aparece só na resposta que o emite, sempre com <c>Cache-Control: no-store</c>.
/// </summary>
public static class UserAdminEndpoints
{
    public static IEndpointRouteBuilder MapUserAdminEndpoints(this IEndpointRouteBuilder app)
    {
        var usuarios = app.MapGroup("/users").AddEndpointFilter(IdentityEndpoints.TratarErrosDoIdentity);

        usuarios.MapGet("/usage", async (UserAdminService servico, CancellationToken ct) => Results.Ok(await servico.GetUsageAsync(ct)));

        usuarios.MapGet("/permission-catalog", () => Results.Ok(BuildCatalog()));

        // 07.1 B3: o catálogo oficial de motivos predefinidos (autorização e fonte única no UserAdminService/SensitiveOperation; resposta sem cache compartilhado).
        usuarios.MapGet("/sensitive-reasons", (UserAdminService servico, HttpContext http) =>
        {
            var catalogo = servico.GetSensitiveReasonCatalog();
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new SensitiveReasonCatalogResponse(catalogo
                .Select(o => new SensitiveReasonOperationResponse(
                    char.ToLowerInvariant(o.Kind.ToString()[0]) + o.Kind.ToString()[1..],
                    o.Reasons.Select(r => new SensitiveReasonResponse(r.Code, r.Description)).ToList()))
                .ToList()));
        });

        usuarios.MapGet("/", async (string? search, string? role, Guid? organizationId, string? status, int? page, int? pageSize, UserAdminService servico, CancellationToken ct) =>
        {
            Role? papel = null;
            if (!string.IsNullOrWhiteSpace(role))
            {
                if (!Enum.TryParse<Role>(role, ignoreCase: true, out var lido) || !Enum.IsDefined(lido))
                {
                    return IdentityEndpoints.RoleInvalidoResult();
                }

                papel = lido;
            }

            return Results.Ok(await servico.ListAsync(search, papel, organizationId, status, page ?? 1, pageSize ?? 20, ct));
        });

        usuarios.MapGet("/{userId:guid}", async (Guid userId, UserAdminService servico, CancellationToken ct) => Results.Ok(await servico.GetAsync(userId, ct)));

        usuarios.MapPut("/{userId:guid}", async (Guid userId, UpdateUserRequest requisicao, UserAdminService servico, CancellationToken ct) =>
            Results.Ok(await servico.UpdateProfileAsync(userId, requisicao.Email, requisicao.DisplayName, ct)));

        // H06-UI-09: desativar um usuário exige confirmação e motivo (validados aqui, antes de qualquer efeito).
        usuarios.MapPost("/{userId:guid}/deactivate", async (Guid userId, SensitiveRequest? pedido, UserAdminService servico, CancellationToken ct) =>
        {
            var motivo = SensitiveOperation.Require(pedido?.Confirmed ?? false, pedido?.Reason, SensitiveKind.Deactivate, reasonRequired: true);
            await servico.DeactivateAsync(userId, ct, new SensitiveAudit("identity.user.deactivate.confirmed", motivo));
            return Results.NoContent();
        });

        usuarios.MapPost("/{userId:guid}/reactivate", async (Guid userId, UserAdminService servico, CancellationToken ct) =>
        {
            await servico.ReactivateAsync(userId, ct);
            return Results.NoContent();
        });

        // Primeiro acesso: emite ou SUBSTITUI o token do usuário pendente (o anterior deixa de valer).
        usuarios.MapPost("/{userId:guid}/first-access", async (Guid userId, UserAdminService servico, HttpContext http, CancellationToken ct) =>
        {
            var emitido = await servico.IssueFirstAccessAsync(userId, ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new FirstAccessResponse(emitido.Token, emitido.ExpiresAt));
        });

        usuarios.MapDelete("/{userId:guid}/tokens", async (Guid userId, UserAdminService servico, CancellationToken ct) =>
        {
            await servico.CancelTokenAsync(userId, ct);
            return Results.NoContent();
        });

        usuarios.MapPost("/{userId:guid}/admission/cancel", async (Guid userId, UserAdminService servico, CancellationToken ct) =>
        {
            await servico.CancelAdmissionAsync(userId, ct);
            return Results.NoContent();
        });

        usuarios.MapPost("/{userId:guid}/admission/readmit", async (Guid userId, UserAdminService servico, HttpContext http, CancellationToken ct) =>
        {
            var emitido = await servico.ReadmitAsync(userId, ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new AdmissionResponse(emitido.User, emitido.Token, emitido.ExpiresAt));
        });

        // Permissões individuais (diferenças sobre o perfil).
        // H06-UI-09: conceder ou retirar permissões exige confirmação e motivo.
        usuarios.MapPut("/{userId:guid}/permissions", async (Guid userId, SetPermissionOverrideRequest requisicao, UserAdminService servico, CancellationToken ct) =>
        {
            if (!Enum.TryParse<Permission>(requisicao.Permission, ignoreCase: true, out var permissao) || !Enum.IsDefined(permissao)
                || !Enum.TryParse<OverrideEffect>(requisicao.Effect, ignoreCase: true, out var efeito) || !Enum.IsDefined(efeito))
            {
                return Results.Problem(title: "Dados inválidos", detail: "Informe uma permissão e um efeito (Grant ou Deny) válidos.", statusCode: StatusCodes.Status400BadRequest);
            }

            var motivo = SensitiveOperation.Require(requisicao.Confirmed, requisicao.Reason, SensitiveKind.Permission, reasonRequired: true);
            await servico.SetOverrideAsync(userId, requisicao.OrganizationId, permissao, efeito, ct, new SensitiveAudit("identity.user.permission.set.confirmed", motivo));
            return Results.NoContent();
        });

        usuarios.MapDelete("/{userId:guid}/permissions", async (Guid userId, string? permission, Guid? organizationId, bool? confirmed, string? reason, UserAdminService servico, CancellationToken ct) =>
        {
            if (!Enum.TryParse<Permission>(permission, ignoreCase: true, out var permissao) || !Enum.IsDefined(permissao))
            {
                return Results.Problem(title: "Dados inválidos", detail: "Informe uma permissão válida.", statusCode: StatusCodes.Status400BadRequest);
            }

            var motivo = SensitiveOperation.Require(confirmed ?? false, reason, SensitiveKind.Permission, reasonRequired: true);
            await servico.RemoveOverrideAsync(userId, organizationId, permissao, ct, new SensitiveAudit("identity.user.permission.remove.confirmed", motivo));
            return Results.NoContent();
        });

        usuarios.MapPost("/{userId:guid}/permissions/reset", async (Guid userId, ResetPermissionOverridesRequest requisicao, UserAdminService servico, CancellationToken ct) =>
        {
            var motivo = SensitiveOperation.Require(requisicao.Confirmed, requisicao.Reason, SensitiveKind.Permission, reasonRequired: true);
            await servico.ResetOverridesAsync(userId, !requisicao.AllScopes, requisicao.OrganizationId, ct, new SensitiveAudit("identity.user.permission.reset.confirmed", motivo));
            return Results.NoContent();
        });

        // Vínculos do usuário com unidades e setores (Etapa 06): restringem o acesso operacional, nunca concedem permissão; uma licença por usuário.
        usuarios.MapGet("/{userId:guid}/structure-links", async (Guid userId, UserStructureLinkService servico, CancellationToken ct) =>
            Results.Ok(await servico.ListAsync(userId, ct)));

        usuarios.MapPost("/{userId:guid}/structure-links", async (Guid userId, AddStructureLinkRequest requisicao, UserStructureLinkService servico, CancellationToken ct) =>
        {
            var criado = await servico.AddAsync(userId, requisicao.OrganizationId, requisicao.BusinessUnitId, requisicao.DepartmentId, ct);
            return Results.Ok(criado);
        });

        // H06-UI-09: a remoção exige confirmação; o MOTIVO só é obrigatório quando a remoção amplia o acesso (último vínculo da organização), decidido pelo serviço sob a trava, não pelo que a interface classificou.
        usuarios.MapDelete("/{userId:guid}/structure-links/{linkId:guid}", async (Guid userId, Guid linkId, bool? confirmed, string? reason, UserStructureLinkService servico, CancellationToken ct) =>
        {
            await servico.RemoveAsync(userId, linkId, ct, new SensitiveInput(confirmed ?? false, reason));
            return Results.NoContent();
        });

        // Admissão (cadastro com primeiro acesso) numa organização.
        app.MapGroup("/organizations/{organizationId:guid}/users/admissions").AddEndpointFilter(IdentityEndpoints.TratarErrosDoIdentity)
            .MapPost("/", async (Guid organizationId, AdmitUserRequest requisicao, UserAdminService servico, HttpContext http, CancellationToken ct) =>
            {
                if (!Enum.TryParse<Role>(requisicao.Role, ignoreCase: true, out var papel) || !Enum.IsDefined(papel))
                {
                    return IdentityEndpoints.RoleInvalidoResult();
                }

                if (!TryMapExtras(requisicao.StructureLinks, requisicao.PermissionOverrides, requisicao.Confirmed, out var extras))
                {
                    return Results.Problem(title: "Dados inválidos", detail: "Ajuste individual inválido: informe uma permissão e um efeito (Grant ou Deny) válidos.", statusCode: StatusCodes.Status400BadRequest);
                }

                var admitido = await servico.AdmitAsync(organizationId, requisicao.Email, requisicao.DisplayName, papel, requisicao.PreferredLocale, ct, extras);
                http.Response.Headers.CacheControl = "no-store";
                return Results.Created($"/users/{admitido.User.Id}", new AdmissionResponse(admitido.User, admitido.Token, admitido.ExpiresAt));
            });

        // DE-E07-A04: localizar (e-mail completo, só para associar) e associar a pessoa existente. POST: o e-mail vai no corpo, nunca na URL nem em log de acesso.
        var associacao = app.MapGroup("/organizations/{organizationId:guid}/users").AddEndpointFilter(IdentityEndpoints.TratarErrosDoIdentity);
        associacao.MapPost("/lookup", async (Guid organizationId, LookupUserRequest requisicao, UserAdminService servico, HttpContext http, CancellationToken ct) =>
        {
            var achado = await servico.LookupForAssociationAsync(organizationId, requisicao?.Email, ct);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new LookupUserResponse(achado.Outcome.ToString(), achado.DisplayName, achado.Reference));
        });
        associacao.MapPost("/associations", async (Guid organizationId, AssociateUserRequest requisicao, UserAdminService servico, HttpContext http, CancellationToken ct) =>
        {
            if (!Enum.TryParse<Role>(requisicao?.Role, ignoreCase: true, out var papel) || !Enum.IsDefined(papel))
            {
                return IdentityEndpoints.RoleInvalidoResult();
            }

            var motivo = SensitiveOperation.Require(requisicao!.Confirmed, requisicao.Reason, SensitiveKind.RoleChange, reasonRequired: true);
            var vinculos = requisicao.StructureLinks?.Select(l => l is null ? null : new StructureLinkRequest(l.BusinessUnitId, l.DepartmentId)).ToList();
            var associada = await servico.AssociateByReferenceAsync(organizationId, requisicao.Reference, papel, ct, new SensitiveAudit("identity.user.associate.confirmed", motivo), vinculos);
            http.Response.Headers.CacheControl = "no-store";
            return Results.Ok(new AssociationResponse(associada.UserId, associada.DisplayName));
        });

        return app;
    }

    /// <summary>07.1 B2: traduz os campos opcionais do corpo. Omitido ou nulo vira "nenhum"; permissão ou efeito que não existem ou ajuste nulo viram falso (400). Elementos nulos de vínculos seguem ao serviço, que os recusa.</summary>
    internal static bool TryMapExtras(IReadOnlyList<StructureLinkDto?>? vinculos, IReadOnlyList<AdmissionOverrideDto?>? ajustes, bool confirmed, out AdmissionExtras extras)
    {
        var links = vinculos?.Select(l => l is null ? null : new StructureLinkRequest(l.BusinessUnitId, l.DepartmentId)).ToList();
        List<AdmissionOverrideRequest?>? overrides = null;
        if (ajustes is not null)
        {
            overrides = new List<AdmissionOverrideRequest?>();
            foreach (var ajuste in ajustes)
            {
                if (ajuste is null
                    || !Enum.TryParse<Permission>(ajuste.Permission, ignoreCase: true, out var permissao) || !Enum.IsDefined(permissao)
                    || !Enum.TryParse<OverrideEffect>(ajuste.Effect, ignoreCase: true, out var efeito) || !Enum.IsDefined(efeito))
                {
                    extras = new AdmissionExtras();
                    return false;
                }

                overrides.Add(new AdmissionOverrideRequest(permissao, efeito, ajuste.Reason));
            }
        }

        extras = new AdmissionExtras(links, overrides, confirmed);
        return true;
    }

    private static PermissionCatalogResponse BuildCatalog()
    {
        // Os perfis funcionais (Supervisor = Manager) com as permissões padrão de cada um, por escopo.
        var perfis = new[]
        {
            (Role.OrganizationAdmin, "Administrador"),
            (Role.Manager, "Supervisor"),
            (Role.Attendant, "Atendente"),
            (Role.User, "Usuário"),
        };

        var roles = perfis.Select(p => new RoleDefaultResponse(
            p.Item1.ToString(),
            p.Item2,
            IaBimeta.Identity.Application.RolePermissions.Expand(p.Item1, Guid.Empty).Select(g => g.Permission.ToString()).OrderBy(n => n, StringComparer.Ordinal).ToList(),
            IaBimeta.Identity.Application.RolePermissions.Expand(p.Item1, null).Select(g => g.Permission.ToString()).OrderBy(n => n, StringComparer.Ordinal).ToList())).ToList();

        return new PermissionCatalogResponse(
            PermissionCatalog.All.Select(i => new PermissionInfoResponse(i.Permission.ToString(), i.Group, i.Label, i.TenantOnly)).ToList(),
            roles);
    }
}
