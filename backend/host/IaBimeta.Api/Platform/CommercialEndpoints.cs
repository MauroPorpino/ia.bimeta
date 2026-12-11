using IaBimeta.Audit.Application;
using IaBimeta.Audit.Contracts;
using IaBimeta.Identity.Application;
using IaBimeta.Identity.Application.Licensing;
using IaBimeta.Identity.Domain.Licensing;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Application;
using Microsoft.AspNetCore.Mvc;

namespace IaBimeta.Api.Platform;

internal sealed record CreatePriceTableRequest(string? Name, string? Description, string? Currency);

internal sealed record UpdatePriceTableRequest(string? Name, string? Description, int? Revision);

internal sealed record ConfirmedReasonRequest(bool? Confirm, string? Reason, int? Revision);

internal sealed record CreateVersionRequest(Guid? CopyFromVersionId);

internal sealed record UpdateDraftRequest(DateOnly? EffectiveFrom, int? MinimumQuantity, IReadOnlyList<BandInput>? Bands, int? Revision);

internal sealed record ValidateBandsRequest(IReadOnlyList<BandInput>? Bands, int? PreviewQuantity);

internal sealed record PrepareContractRequest(Guid? VersionId, int? Quantity, DateOnly? PlannedStartDate, DateOnly? PlannedEndDate, bool? Confirm, string? Reason);

/// <summary><c>PlannedEndDateAction</c> (E072A-04-05): <c>keep</c>, <c>set</c> ou <c>clear</c>; omitida, a data informada vale como <c>set</c> e a ausência de data como <c>keep</c> (nunca como remoção).</summary>
internal sealed record ChangeContractRequest(
    Guid? VersionId, int? Quantity, DateOnly? PlannedStartDate, DateOnly? PlannedEndDate, string? PlannedEndDateAction, int? Revision, NegotiatedFeeReview? NegotiatedFeeReview, bool? Confirm, string? Reason);

internal sealed record RegisterConditionRequest(string? Kind, string? Value, DateOnly? ValidFrom, DateOnly? ValidUntil, bool? Confirm, string? Reason);

internal sealed record ScheduleEndRequest(DateOnly? ValidUntil, bool? Confirm, string? Reason);

internal sealed record QuoteRequest(Guid? VersionId, Guid? TableId, DateOnly? Date, int? Quantity, ConditionInput? Condition);

internal sealed record ExpansionRequest(SimulationBase? Scenario, IReadOnlyList<ExpansionEventInput>? Events, string? HypotheticalNegotiatedFee);

internal sealed record ReductionRequest(SimulationBase? Scenario, int? NewQuantity, string? HypotheticalNegotiatedFee);

internal sealed record ReadjustmentRequest(SimulationBase? Scenario, Guid? SourceVersionId, Guid? TargetVersionId, DateOnly? EffectiveFrom);

/// <summary>
/// DE-E07-H18: a ocupação AGREGADA para quem tem permissão comercial — só contagens, nenhum identificador ou dado de usuário. Ilimitado é representado como tal (limite e disponíveis NULOS), nunca como zero.
/// </summary>
internal sealed record SeatSummaryView(string LimitKind, int? Limit, int Occupied, int? Available, int ExceededBy);

internal sealed record CommercialCompanyResponse(CompanyContractView Commercial, SeatSummaryView SeatSummary);

internal sealed record CommercialAuditEventView(Guid Id, DateTimeOffset OccurredAt, Guid? ActorUserId, string ActorOrigin, string Operation, string ResourceType, string? ResourceId, string Outcome, string? Reason, string? ReasonDescription);

internal sealed record CommercialAuditPage(IReadOnlyList<CommercialAuditEventView> Items, int Total, int Page, int PageSize);

/// <summary>
/// As rotas da gestão comercial da plataforma (Etapa 07.2A, B1 a B3), todas sob <c>/platform</c> (a cerca de rota recusa sessão de empresa e a de plataforma fora desta árvore). A autorização de cada operação é do serviço
/// (permissão comercial no tenant técnico; escritas sob a trava compartilhada com a autoridade relida). A empresa-alvo é o identificador do caminho, resolvido no registro do Tenancy. Valores monetários e percentuais trafegam como
/// CADEIAS decimais. Nenhuma rota altera limite, vagas, usuários, sessões ou situação de empresa, e os nomes não tratam de limite, habilitação ou política de usuários.
/// </summary>
internal static class CommercialEndpoints
{
    public static IEndpointRouteBuilder MapCommercialEndpoints(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup("/platform").AddEndpointFilter(TratarErros);

        // Catálogo de motivos (H19)

        grupo.MapGet("/commercial/reasons", async (PriceTableService servico, CancellationToken ct) => Results.Ok(await servico.GetReasonsAsync(ct)));

        // B1 — tabelas e versões

        grupo.MapGet("/commercial/price-tables", async (PriceTableService servico, CancellationToken ct) => Results.Ok(await servico.ListAsync(ct)));

        grupo.MapPost("/commercial/price-tables", async (CreatePriceTableRequest r, PriceTableService servico, CancellationToken ct) =>
            Results.Json(await servico.CreateAsync(r.Name, r.Description, r.Currency, ct), statusCode: StatusCodes.Status201Created));

        grupo.MapGet("/commercial/price-tables/{tableId:guid}", async (Guid tableId, PriceTableService servico, CancellationToken ct) => Results.Ok(await servico.GetAsync(tableId, ct)));

        grupo.MapPut("/commercial/price-tables/{tableId:guid}", async (Guid tableId, UpdatePriceTableRequest r, PriceTableService servico, CancellationToken ct) =>
            Results.Ok(await servico.UpdateAsync(tableId, r.Name, r.Description, Required(r.Revision, "revision"), ct)));

        grupo.MapPost("/commercial/price-tables/{tableId:guid}/default", async (Guid tableId, ConfirmedReasonRequest r, PriceTableService servico, CancellationToken ct) =>
            Results.Ok(await servico.SetDefaultAsync(tableId, r.Confirm == true, r.Reason, ct)));

        grupo.MapPost("/commercial/price-tables/{tableId:guid}/archive", async (Guid tableId, ConfirmedReasonRequest r, PriceTableService servico, CancellationToken ct) =>
            Results.Ok(await servico.ArchiveAsync(tableId, r.Confirm == true, r.Reason, ct)));

        grupo.MapPost("/commercial/price-tables/{tableId:guid}/versions", async (Guid tableId, CreateVersionRequest? r, PriceTableService servico, CancellationToken ct) =>
            Results.Json(await servico.CreateVersionAsync(tableId, r?.CopyFromVersionId, ct), statusCode: StatusCodes.Status201Created));

        grupo.MapPost("/commercial/price-versions/validate", async (ValidateBandsRequest r, PriceTableService servico, CancellationToken ct) =>
            Results.Ok(await servico.ValidateAsync(r.Bands, r.PreviewQuantity, ct)));

        grupo.MapPut("/commercial/price-versions/{versionId:guid}", async (Guid versionId, UpdateDraftRequest r, PriceTableService servico, CancellationToken ct) =>
            Results.Ok(await servico.UpdateDraftAsync(versionId, Required(r.EffectiveFrom, "effectiveFrom"), r.MinimumQuantity ?? 1, r.Bands, Required(r.Revision, "revision"), ct)));

        grupo.MapDelete("/commercial/price-versions/{versionId:guid}", async (Guid versionId, PriceTableService servico, CancellationToken ct) =>
            Results.Ok(await servico.DeleteDraftAsync(versionId, ct)));

        grupo.MapPost("/commercial/price-versions/{versionId:guid}/publish", async (Guid versionId, ConfirmedReasonRequest r, PriceTableService servico, CancellationToken ct) =>
            Results.Ok(await servico.PublishAsync(versionId, r.Confirm == true, r.Reason, ct)));

        grupo.MapGet("/commercial/price-versions/{versionId:guid}/integrity", async (Guid versionId, PriceTableService servico, CancellationToken ct) =>
            Results.Ok(await servico.VerifyIntegrityAsync(versionId, ct)));

        // B2 — contrato preparatório, condições e histórico

        grupo.MapGet("/companies/{slug}/commercial/contract", async (string slug, ContractPreparationService servico, PlatformCompanyService empresas, CancellationToken ct) =>
            Results.Ok(await WithSeatsAsync(await servico.GetAsync(slug, ct), empresas, ct)));

        grupo.MapGet("/companies/{slug}/commercial/contract/history", async (string slug, DateOnly? asOf, ContractPreparationService servico, CancellationToken ct) =>
            Results.Ok(await servico.GetHistoryAsync(slug, asOf, ct)));

        grupo.MapPost("/companies/{slug}/commercial/contract", async (string slug, PrepareContractRequest r, ContractPreparationService servico, PlatformCompanyService empresas, CancellationToken ct) =>
            Results.Json(
                await WithSeatsAsync(await servico.PrepareAsync(slug, Required(r.VersionId, "versionId"), Required(r.Quantity, "quantity"), Required(r.PlannedStartDate, "plannedStartDate"), r.PlannedEndDate, r.Confirm == true, r.Reason, ct), empresas, ct),
                statusCode: StatusCodes.Status201Created));

        grupo.MapPut("/companies/{slug}/commercial/contract", async (string slug, ChangeContractRequest r, ContractPreparationService servico, PlatformCompanyService empresas, CancellationToken ct) =>
            Results.Ok(await WithSeatsAsync(
                await servico.ChangeAsync(slug, Required(r.VersionId, "versionId"), Required(r.Quantity, "quantity"), Required(r.PlannedStartDate, "plannedStartDate"),
                    PlannedEndDateChange.From(r.PlannedEndDateAction, r.PlannedEndDate), Required(r.Revision, "revision"),
                    r.NegotiatedFeeReview, r.Confirm == true, r.Reason, ct), empresas, ct)));

        grupo.MapPost("/companies/{slug}/commercial/contract/discard", async (string slug, ConfirmedReasonRequest r, ContractPreparationService servico, PlatformCompanyService empresas, CancellationToken ct) =>
            Results.Ok(await WithSeatsAsync(await servico.DiscardAsync(slug, Required(r.Revision, "revision"), r.Confirm == true, r.Reason, ct), empresas, ct)));

        grupo.MapPost("/companies/{slug}/commercial/conditions", async (string slug, RegisterConditionRequest r, ContractPreparationService servico, PlatformCompanyService empresas, CancellationToken ct) =>
            Results.Json(
                await WithSeatsAsync(await servico.RegisterConditionAsync(slug, r.Kind, r.Value, Required(r.ValidFrom, "validFrom"), r.ValidUntil, r.Confirm == true, r.Reason, ct), empresas, ct),
                statusCode: StatusCodes.Status201Created));

        grupo.MapPost("/companies/{slug}/commercial/conditions/{conditionId:guid}/schedule-end", async (string slug, Guid conditionId, ScheduleEndRequest r, ContractPreparationService servico, PlatformCompanyService empresas, CancellationToken ct) =>
            Results.Ok(await WithSeatsAsync(await servico.ScheduleConditionEndAsync(slug, conditionId, Required(r.ValidUntil, "validUntil"), r.Confirm == true, r.Reason, ct), empresas, ct)));

        grupo.MapPost("/companies/{slug}/commercial/conditions/{conditionId:guid}/cancel", async (string slug, Guid conditionId, ConfirmedReasonRequest r, ContractPreparationService servico, PlatformCompanyService empresas, CancellationToken ct) =>
            Results.Ok(await WithSeatsAsync(await servico.CancelConditionAsync(slug, conditionId, r.Confirm == true, r.Reason, ct), empresas, ct)));

        // B3 — simulações (nada é gravado)

        grupo.MapPost("/commercial/simulations/quote", async (QuoteRequest r, CommercialSimulationService servico, CancellationToken ct) =>
            Results.Ok(await servico.QuoteAsync(r.VersionId, r.TableId, r.Date, Required(r.Quantity, "quantity"), r.Condition, ct)));

        grupo.MapPost("/commercial/simulations/expansion", async (ExpansionRequest r, CommercialSimulationService servico, CancellationToken ct) =>
            Results.Ok(await servico.ExpansionAsync(r.Scenario ?? new SimulationBase(null, null, null, null), r.Events, r.HypotheticalNegotiatedFee, ct)));

        grupo.MapPost("/commercial/simulations/reduction", async (ReductionRequest r, CommercialSimulationService servico, ContractPreparationService contratos, PlatformCompanyService empresas, CancellationToken ct) =>
        {
            var resultado = await servico.ReductionAsync(r.Scenario ?? new SimulationBase(null, null, null, null), Required(r.NewQuantity, "newQuantity"), r.HypotheticalNegotiatedFee, ct);
            if (!string.IsNullOrWhiteSpace(r.Scenario?.CompanySlug))
            {
                // G05 (informativo, sem efeito): ocupação atual acima da nova quantidade simulada.
                var empresa = await contratos.ResolveAsync(r.Scenario.CompanySlug, ct);
                var vagas = await empresas.GetSeatsAsync(empresa.TenantId, ct);
                if (vagas.Used > resultado.NewQuantity)
                {
                    resultado = resultado with
                    {
                        Signals = resultado.Signals.Append(new CommercialSignal("commercial.occupancy-above-quantity", $"A ocupação atual ({vagas.Used}) supera a nova quantidade simulada ({resultado.NewQuantity}). Informativo: nenhuma vaga ou usuário é alterado.")).ToList(),
                    };
                }
            }

            return Results.Ok(resultado);
        });

        grupo.MapPost("/commercial/simulations/readjustment", async (ReadjustmentRequest r, CommercialSimulationService servico, CancellationToken ct) =>
            Results.Ok(await servico.ReadjustmentAsync(r.Scenario, r.SourceVersionId, Required(r.TargetVersionId, "targetVersionId"), Required(r.EffectiveFrom, "effectiveFrom"), ct)));

        // Auditoria comercial (recorte platform.commercial.*)

        grupo.MapGet("/commercial/audit", async (int? page, int? pageSize, string? operation, string? resource, string? outcome, DateTimeOffset? from, DateTimeOffset? to, AuditQueryService servico, IEnumerable<IAuditReasonDisclosure> politicas, CancellationToken ct) =>
        {
            var tamanho = pageSize ?? 25;
            var (itens, total) = await servico.ListPlatformCommercialAsync(page ?? 1, tamanho, operation, resource, outcome, from, to, ct);
            var descricoes = politicas.ToList();
            var visao = itens.Select(e => new CommercialAuditEventView(
                e.Id, e.OccurredAt, e.ActorUserId, e.ActorOrigin, e.Operation, e.ResourceType, e.ResourceId, e.Outcome.ToString(), e.Reason,
                e.Reason is null ? null : descricoes.Select(p => p.Describe(e.Operation, e.Reason)).FirstOrDefault(d => d is not null))).ToList();
            return Results.Ok(new CommercialAuditPage(visao, total, Math.Max(1, page ?? 1), Math.Clamp(tamanho <= 0 ? 25 : tamanho, 1, AuditQueryService.MaxTake)));
        });

        return app;
    }

    private static async Task<CommercialCompanyResponse> WithSeatsAsync(CompanyContractView contrato, PlatformCompanyService empresas, CancellationToken cancellationToken)
    {
        var vagas = await empresas.GetSeatsAsync(new TenantId(contrato.CustomerTenantId), cancellationToken);
        return new CommercialCompanyResponse(contrato, ToSummary(vagas));
    }

    /// <summary>H18: limitado, ilimitado (política sem limite) ou legado (sem política); ilimitado nunca vira zero.</summary>
    internal static SeatSummaryView ToSummary(SeatsView vagas) =>
        vagas.Limit is { } limite
            ? new SeatSummaryView("Limited", limite, vagas.Used, Math.Max(limite - vagas.Used, 0), Math.Max(vagas.Used - limite, 0))
            : new SeatSummaryView(vagas.IsExplicit ? "Unlimited" : "LegacyUnlimited", null, vagas.Used, null, 0);

    private static T Required<T>(T? value, string field)
        where T : struct =>
        value ?? throw new CommercialException(CommercialErrors.InvalidInput, $"Informe '{field}'.");

    private static async ValueTask<object?> TratarErros(EndpointFilterInvocationContext contexto, EndpointFilterDelegate proximo)
    {
        try
        {
            return await proximo(contexto);
        }
        catch (CommercialException ex)
        {
            var status = ex.Kind == CommercialFailureKind.Conflict ? StatusCodes.Status409Conflict : StatusCodes.Status422UnprocessableEntity;
            return Results.Problem(
                title: ex.Kind == CommercialFailureKind.Conflict ? "Conflito" : "Operação comercial recusada",
                detail: ex.Message,
                statusCode: status,
                extensions: new Dictionary<string, object?> { ["code"] = ex.Code, ["issues"] = ex.Issues });
        }
        catch (CommercialNotFoundException ex)
        {
            return Results.Problem(title: "Não encontrado", detail: ex.Message, statusCode: StatusCodes.Status404NotFound);
        }
        catch (Exception ex) when (ex is TenantContextRequiredException or AuthenticationRequiredException)
        {
            return Results.Problem(title: "Autenticação necessária", detail: "Esta operação exige um operador autenticado.", statusCode: StatusCodes.Status401Unauthorized);
        }
        catch (AccessDeniedException)
        {
            return Results.Problem(title: "Acesso negado", detail: "Você não tem permissão para esta operação.", statusCode: StatusCodes.Status403Forbidden);
        }
        catch (TenancyResourceNotFoundException ex)
        {
            return Results.Problem(title: "Não encontrado", detail: ex.Message, statusCode: StatusCodes.Status404NotFound);
        }
        catch (Microsoft.AspNetCore.Http.BadHttpRequestException)
        {
            return Results.Problem(title: "Dados inválidos", detail: "Corpo da requisição inválido.", statusCode: StatusCodes.Status400BadRequest, extensions: new Dictionary<string, object?> { ["code"] = CommercialErrors.InvalidInput });
        }
    }
}
