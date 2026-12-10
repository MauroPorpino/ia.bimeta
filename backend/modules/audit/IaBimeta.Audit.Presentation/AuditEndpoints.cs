using IaBimeta.Audit.Application;
using IaBimeta.Audit.Contracts;
using IaBimeta.SharedKernel;
using Microsoft.AspNetCore.Builder;
using Microsoft.AspNetCore.Http;
using Microsoft.AspNetCore.Routing;

namespace IaBimeta.Audit.Presentation;

public static class AuditEndpoints
{
    /// <summary>
    /// Consulta da trilha de auditoria do tenant, a mais recente primeiro. Exige contexto confiável e a permissão
    /// de auditoria de escopo do tenant. Não há rota para alterar ou excluir eventos.
    /// </summary>
    public static IEndpointRouteBuilder MapAuditEndpoints(this IEndpointRouteBuilder app)
    {
        var grupo = app.MapGroup("/audit-events").AddEndpointFilter(TratarErrosDaAuditoria);

        grupo.MapGet("/", async (int? take, string? operation, string? resourceId, AuditQueryService servico, IEnumerable<IAuditReasonDisclosure> politicas, CancellationToken ct) =>
        {
            var eventos = await servico.ListAsync(take, operation, resourceId, ct);
            var lista = politicas.ToList();
            return Results.Ok(eventos.Select(e => AuditEventResponse.From(e, lista)));
        });

        return app;
    }

    private static async ValueTask<object?> TratarErrosDaAuditoria(EndpointFilterInvocationContext contexto, EndpointFilterDelegate proximo)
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
                detail: "Você não tem permissão para consultar a auditoria do tenant.",
                statusCode: StatusCodes.Status403Forbidden);
        }
    }
}

public sealed record AuditEventResponse(
    Guid Id,
    DateTimeOffset OccurredAt,
    Guid? ActorUserId,
    string ActorOrigin,
    string Operation,
    string ResourceType,
    string? ResourceId,
    string Outcome,
    string ReasonStatus = AuditEventResponse.ReasonNone,
    string? ReasonCode = null,
    string? ReasonDescription = null)
{
    public const string ReasonNone = "None";
    public const string ReasonRecognized = "Recognized";
    public const string ReasonUnavailable = "Unavailable";

    /// <summary>
    /// O motivo NUNCA sai bruto: só o código de um motivo oficial reconhecido para a operação (<c>Recognized</c>); sem motivo gravado, <c>None</c>; qualquer outro valor (registro histórico, texto livre antigo, código de outra operação) vira <c>Unavailable</c>,
    /// sem revelar o conteúdo. A projeção é só de leitura: nada é alterado na trilha.
    /// </summary>
    public static AuditEventResponse From(AuditEventView evento, IReadOnlyCollection<IAuditReasonDisclosure>? politicas = null)
    {
        var status = ReasonNone;
        string? codigo = null;
        string? descricao = null;
        if (evento.Reason is not null)
        {
            descricao = politicas?.Select(p => p.Describe(evento.Operation, evento.Reason)).FirstOrDefault(d => d is not null);
            if (descricao is not null)
            {
                status = ReasonRecognized;
                codigo = evento.Reason;
            }
            else
            {
                status = ReasonUnavailable;
            }
        }

        return new(evento.Id, evento.OccurredAt, evento.ActorUserId, evento.ActorOrigin, evento.Operation, evento.ResourceType, evento.ResourceId, evento.Outcome.ToString(), status, codigo, descricao);
    }
}
