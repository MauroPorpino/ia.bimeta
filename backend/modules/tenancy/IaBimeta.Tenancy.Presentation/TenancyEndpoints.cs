using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Application;
using IaBimeta.Tenancy.Domain;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace IaBimeta.Tenancy.Presentation;

public static class TenancyEndpoints
{
    /// <summary>
    /// Rotas de organizações, unidades e setores. Todas exigem contexto de tenant confiável, estabelecido pelo host;
    /// sem ele respondem 401. Nenhuma rota aceita tenant em corpo, query string ou rota, e a organização de uma
    /// unidade ou setor é a do recurso carregado, nunca um parâmetro. Recurso sem permissão de leitura responde 404;
    /// com leitura mas sem a permissão da ação, 403. Não há exclusão física (Etapa 06): só ativar e desativar, com motivo.
    /// </summary>
    public static IEndpointRouteBuilder MapTenancyEndpoints(this IEndpointRouteBuilder app)
    {
        var organizacoes = app.MapGroup("/organizations").AddEndpointFilter(TratarErrosDoTenancy);

        organizacoes.MapPost("/", async (CreateOrganizationRequest requisicao, StructureAdminService servico, CancellationToken ct) =>
        {
            var criada = await servico.CreateOrganizationAsync(requisicao.ToInput(), ct);
            return Results.Created($"/organizations/{criada.Id}", OrganizationResponse.From(criada));
        });

        organizacoes.MapGet("/", async (string? search, bool? active, StructureAdminService servico, CancellationToken ct) =>
        {
            var lista = await servico.ListOrganizationsAsync(new StructureFilter(search, active), ct);
            return Results.Ok(lista.Select(OrganizationResponse.From));
        });

        organizacoes.MapGet("/{id:guid}", async (Guid id, StructureAdminService servico, CancellationToken ct) =>
        {
            var organizacao = await servico.GetOrganizationAsync(id, ct);
            return organizacao is null ? Results.NotFound() : Results.Ok(OrganizationResponse.From(organizacao));
        });

        organizacoes.MapPut("/{id:guid}", async (Guid id, CreateOrganizationRequest requisicao, StructureAdminService servico, CancellationToken ct) =>
            Results.Ok(OrganizationResponse.From(await servico.UpdateOrganizationAsync(id, requisicao.ToInput(), ct))));

        organizacoes.MapPost("/{id:guid}/status", async (Guid id, SetStatusRequest requisicao, StructureAdminService servico, CancellationToken ct) =>
        {
            await servico.SetStatusAsync(StructureKind.Organization, id, requisicao.Active, requisicao.Reason, requisicao.Confirmed, ct);
            return Results.NoContent();
        });

        organizacoes.MapGet("/{id:guid}/changes", async (Guid id, int? take, StructureAdminService servico, CancellationToken ct) =>
            Results.Ok((await servico.ListChangesAsync(StructureKind.Organization, id, take ?? 50, ct)).Select(StructureChangeResponse.From)));

        organizacoes.MapPost("/{organizationId:guid}/business-units", async (Guid organizationId, CreateBusinessUnitRequest requisicao, StructureAdminService servico, CancellationToken ct) =>
        {
            if (!TryParseKind(requisicao.Kind, out var tipo))
            {
                return Results.Problem(title: "Dados inválidos", detail: "O tipo da unidade informado não existe.", statusCode: StatusCodes.Status400BadRequest);
            }

            var criada = await servico.CreateUnitAsync(organizationId, ToInput(requisicao, tipo), ct);
            return Results.Created($"/business-units/{criada.Id}", BusinessUnitResponse.From(criada));
        });

        organizacoes.MapGet("/{organizationId:guid}/business-units", async (Guid organizationId, string? search, bool? active, StructureAdminService servico, CancellationToken ct) =>
            Results.Ok((await servico.ListUnitsAsync(organizationId, new StructureFilter(search, active), ct)).Select(BusinessUnitResponse.From)));

        // Setor direto na organização (sem unidade).
        organizacoes.MapPost("/{organizationId:guid}/departments", async (Guid organizationId, CreateDepartmentRequest requisicao, StructureAdminService servico, CancellationToken ct) =>
        {
            var criado = await servico.CreateDepartmentAsync(organizationId, null, requisicao.Name ?? string.Empty, requisicao.Description, ct);
            return Results.Created($"/departments/{criado.Id}", DepartmentResponse.From(criado));
        });

        organizacoes.MapGet("/{organizationId:guid}/departments", async (Guid organizationId, bool? directOnly, string? search, bool? active, StructureAdminService servico, CancellationToken ct) =>
            Results.Ok((await servico.ListDepartmentsAsync(organizationId, null, directOnly ?? false, new StructureFilter(search, active), ct)).Select(DepartmentResponse.From)));

        var unidades = app.MapGroup("/business-units").AddEndpointFilter(TratarErrosDoTenancy);

        unidades.MapGet("/{id:guid}", async (Guid id, StructureAdminService servico, CancellationToken ct) =>
        {
            var unidade = await servico.GetUnitAsync(id, ct);
            return unidade is null ? Results.NotFound() : Results.Ok(BusinessUnitResponse.From(unidade));
        });

        unidades.MapPut("/{id:guid}", async (Guid id, CreateBusinessUnitRequest requisicao, StructureAdminService servico, CancellationToken ct) =>
        {
            if (!TryParseKind(requisicao.Kind, out var tipo))
            {
                return Results.Problem(title: "Dados inválidos", detail: "O tipo da unidade informado não existe.", statusCode: StatusCodes.Status400BadRequest);
            }

            return Results.Ok(BusinessUnitResponse.From(await servico.UpdateUnitAsync(id, ToInput(requisicao, tipo), ct)));
        });

        unidades.MapPost("/{id:guid}/status", async (Guid id, SetStatusRequest requisicao, StructureAdminService servico, CancellationToken ct) =>
        {
            await servico.SetStatusAsync(StructureKind.BusinessUnit, id, requisicao.Active, requisicao.Reason, requisicao.Confirmed, ct);
            return Results.NoContent();
        });

        unidades.MapGet("/{id:guid}/changes", async (Guid id, int? take, StructureAdminService servico, CancellationToken ct) =>
            Results.Ok((await servico.ListChangesAsync(StructureKind.BusinessUnit, id, take ?? 50, ct)).Select(StructureChangeResponse.From)));

        unidades.MapPost("/{businessUnitId:guid}/departments", async (Guid businessUnitId, CreateDepartmentRequest requisicao, StructureAdminService servico, CancellationToken ct) =>
        {
            var criado = await servico.CreateDepartmentAsync(null, businessUnitId, requisicao.Name ?? string.Empty, requisicao.Description, ct);
            return Results.Created($"/departments/{criado.Id}", DepartmentResponse.From(criado));
        });

        unidades.MapGet("/{businessUnitId:guid}/departments", async (Guid businessUnitId, string? search, bool? active, StructureAdminService servico, CancellationToken ct) =>
            Results.Ok((await servico.ListDepartmentsAsync(null, businessUnitId, false, new StructureFilter(search, active), ct)).Select(DepartmentResponse.From)));

        var setores = app.MapGroup("/departments").AddEndpointFilter(TratarErrosDoTenancy);

        setores.MapGet("/", async (Guid? organizationId, Guid? businessUnitId, bool? directOnly, string? search, bool? active, StructureAdminService servico, CancellationToken ct) =>
            Results.Ok((await servico.ListDepartmentsAsync(organizationId, businessUnitId, directOnly ?? false, new StructureFilter(search, active), ct)).Select(DepartmentResponse.From)));

        setores.MapGet("/{id:guid}", async (Guid id, StructureAdminService servico, CancellationToken ct) =>
        {
            var setor = await servico.GetDepartmentAsync(id, ct);
            return setor is null ? Results.NotFound() : Results.Ok(DepartmentResponse.From(setor));
        });

        setores.MapPut("/{id:guid}", async (Guid id, CreateDepartmentRequest requisicao, StructureAdminService servico, CancellationToken ct) =>
            Results.Ok(DepartmentResponse.From(await servico.UpdateDepartmentAsync(id, requisicao.Name ?? string.Empty, requisicao.Description, ct))));

        setores.MapPut("/{id:guid}/coverage", async (Guid id, SetCoverageRequest requisicao, StructureAdminService servico, CancellationToken ct) =>
        {
            if (!Enum.TryParse<DepartmentCoverageMode>(requisicao.Mode, ignoreCase: true, out var modo) || !Enum.IsDefined(modo))
            {
                return Results.Problem(title: "Dados inválidos", detail: "A abrangência deve ser Own, Selected, AllOrganization ou AllTenant.", statusCode: StatusCodes.Status400BadRequest);
            }

            var alvos = (requisicao.Targets ?? []).Select(t => new CoverageTarget(t.OrganizationId, t.BusinessUnitId)).ToList();
            return Results.Ok(DepartmentResponse.From(await servico.SetCoverageAsync(id, modo, alvos, ct)));
        });

        setores.MapPost("/{id:guid}/status", async (Guid id, SetStatusRequest requisicao, StructureAdminService servico, CancellationToken ct) =>
        {
            await servico.SetStatusAsync(StructureKind.Department, id, requisicao.Active, requisicao.Reason, requisicao.Confirmed, ct);
            return Results.NoContent();
        });

        setores.MapGet("/{id:guid}/changes", async (Guid id, int? take, StructureAdminService servico, CancellationToken ct) =>
            Results.Ok((await servico.ListChangesAsync(StructureKind.Department, id, take ?? 50, ct)).Select(StructureChangeResponse.From)));

        // Configurações do tenant do contexto. Ler vale para qualquer usuário autenticado do tenant; alterar exige a
        // concessão de escopo do tenant (TenantSettingsManage).
        var configuracoes = app.MapGroup("/tenant/settings").AddEndpointFilter(TratarErrosDoTenancy);

        configuracoes.MapGet("/", async (TenantSettingsService servico, CancellationToken ct) =>
            Results.Ok(new TenantSettingsResponse((await servico.GetDefaultLocaleAsync(ct)).ToString())));

        configuracoes.MapPut("/default-locale", async (SetDefaultLocaleRequest requisicao, TenantSettingsService servico, CancellationToken ct) =>
        {
            await servico.SetDefaultLocaleAsync(requisicao.Locale, ct);
            return Results.NoContent();
        });

        return app;
    }

    private static bool TryParseKind(string? valor, out BusinessUnitKind tipo)
    {
        if (string.IsNullOrWhiteSpace(valor))
        {
            tipo = BusinessUnitKind.Unspecified;
            return true;
        }

        return Enum.TryParse(valor, ignoreCase: true, out tipo) && Enum.IsDefined(tipo);
    }

    private static BusinessUnitInput ToInput(CreateBusinessUnitRequest r, BusinessUnitKind tipo) =>
        new(r.Name ?? string.Empty, tipo, r.TaxId, r.Address, r.Phone, r.Email, r.TimeZone);

    private static async ValueTask<object?> TratarErrosDoTenancy(EndpointFilterInvocationContext contexto, EndpointFilterDelegate proximo)
    {
        try
        {
            return await proximo(contexto);
        }
        catch (TenantContextRequiredException)
        {
            return Results.Problem(
                title: "Contexto de tenant ausente",
                detail: "Esta operação exige um contexto de tenant confiável.",
                statusCode: StatusCodes.Status401Unauthorized);
        }
        catch (AccessDeniedException)
        {
            return Results.Problem(
                title: "Acesso negado",
                detail: "Você não tem permissão para esta operação.",
                statusCode: StatusCodes.Status403Forbidden);
        }
        catch (TenancyResourceNotFoundException ex)
        {
            return Results.Problem(title: "Não encontrado", detail: ex.Message, statusCode: StatusCodes.Status404NotFound);
        }
        catch (TenancyValidationException ex)
        {
            return Results.Problem(title: "Dados inválidos", detail: ex.Message, statusCode: StatusCodes.Status400BadRequest);
        }
        catch (StructureRuleException ex)
        {
            return Results.Problem(title: "Conflito", detail: ex.Message, statusCode: StatusCodes.Status409Conflict, extensions: new Dictionary<string, object?> { ["code"] = ex.Code });
        }
        catch (Exception ex) when (ex is DuplicateOrganizationNameException or DuplicateBusinessUnitNameException
            or HeadquartersAlreadyExistsException or DuplicateDepartmentNameException)
        {
            return Results.Problem(title: "Conflito", detail: ex.Message, statusCode: StatusCodes.Status409Conflict);
        }
    }
}
