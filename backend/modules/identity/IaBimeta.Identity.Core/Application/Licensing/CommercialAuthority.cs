using IaBimeta.Audit.Contracts;
using IaBimeta.Audit.Contracts.Commands;
using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Contracts;
using IaBimeta.Tenancy.Contracts.Queries;

namespace IaBimeta.Identity.Application.Licensing;

/// <summary>
/// A autorização das operações comerciais (DE-E07-H17, H21; plano §13.2):
/// <list type="number">
/// <item><b>Borda:</b> contexto de USUÁRIO do tenant técnico da plataforma com a permissão comercial no escopo do tenant (a consulta ao Tenancy acontece AQUI, antes da trava).</item>
/// <item><b>Transação comercial:</b> trava COMPARTILHADA da autoridade da plataforma (a mesma chave que toda mudança de autoridade de operador toma em modo EXCLUSIVO).</item>
/// <item><b>Sob a trava:</b> relê o operador (ativo), concessões, ajustes e a SESSÃO da requisição (não revogada, não expirada); vale a INTERSEÇÃO com o contexto da requisição; sem a permissão, nada é gravado.</item>
/// <item>Escrita, histórico e outbox na mesma transação; o commit libera a trava.</item>
/// </list>
/// Prova (linearização): a mudança de autoridade X detém a trava exclusiva do início ao commit; a operação comercial C detém a compartilhada da releitura ao commit; os intervalos não se sobrepõem. Ou C confirma antes de X começar
/// (o operador ainda tinha a permissão), ou C relê depois do commit de X e é recusada. Recusas são auditadas como <c>Denied</c> DEPOIS de liberada a trava (nenhuma chamada a outro módulo com a trava detida).
/// </summary>
public sealed class CommercialAuthority
{
    private readonly IRequestContextAccessor _context;
    private readonly ITenantDirectory _tenants;
    private readonly IAuditWriter _audit;
    private readonly ILicensingStore _store;
    private readonly TimeProvider _clock;

    public CommercialAuthority(IRequestContextAccessor context, ITenantDirectory tenants, IAuditWriter audit, ILicensingStore store, TimeProvider clock)
    {
        _context = context;
        _tenants = tenants;
        _audit = audit;
        _store = store;
        _clock = clock;
    }

    /// <summary>Primeira camada (leituras e borda das escritas): usuário do tenant técnico com a permissão comercial. Qualquer outro contexto ⇒ <c>Denied</c> auditado e <see cref="AccessDeniedException"/>.</summary>
    public Task<RequestContext> RequireAsync(Permission permission, string operation, string? resourceId, CancellationToken cancellationToken) =>
        RequireAsync(new[] { permission }, operation, resourceId, cancellationToken);

    /// <summary>A borda quando a operação exige VÁRIAS permissões comerciais (E072A-04-01): todas precisam valer; a recusa nomeia a primeira que falta.</summary>
    public async Task<RequestContext> RequireAsync(IReadOnlyList<Permission> permissions, string operation, string? resourceId, CancellationToken cancellationToken)
    {
        if (permissions.Count == 0)
        {
            throw new ArgumentException("Informe ao menos uma permissão comercial.", nameof(permissions));
        }

        var contexto = _context.GetRequired();
        var faltantes = permissions.Where(p => !PlatformPermissions.Commercial.Contains(p) || !contexto.IsAllowed(p, null)).ToList();
        var permitido = contexto.Principal is not null
            && faltantes.Count == 0
            && await _tenants.FindByIdAsync(contexto.TenantId, cancellationToken) is { Kind: TenantKind.Platform };

        if (!permitido)
        {
            await _audit.WriteAsync(new AuditEntry(operation, "commercial", resourceId, AuditOutcome.Denied), cancellationToken);
            throw new AccessDeniedException(faltantes.Count > 0 ? faltantes[0] : permissions[0]);
        }

        return contexto;
    }

    /// <summary>Uma ESCRITA comercial: borda + transação com a trava compartilhada + autoridade relida sob a trava. A ação recebe o contexto e roda na transação.</summary>
    public Task<T> RunAsync<T>(Permission permission, string operation, string? resourceId, Func<RequestContext, CancellationToken, Task<T>> action, CancellationToken cancellationToken) =>
        RunAsync(new[] { permission }, operation, resourceId, action, cancellationToken);

    /// <summary>
    /// Uma ESCRITA comercial que exige VÁRIAS permissões (E072A-04-01): a alteração do contrato que também substitui a mensalidade negociada exige <see cref="Permission.PlatformContractManage"/> E
    /// <see cref="Permission.PlatformDiscountManage"/>. Todas são conferidas na borda e relidas, numa única leitura, sob a trava; faltando qualquer uma, nada é gravado.
    /// </summary>
    public async Task<T> RunAsync<T>(IReadOnlyList<Permission> permissions, string operation, string? resourceId, Func<RequestContext, CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        var contexto = await RequireAsync(permissions, operation, resourceId, cancellationToken);
        try
        {
            return await _store.RunCommercialAsync(async ct =>
            {
                await RevalidateAsync(contexto, permissions, ct);
                return await action(contexto, ct);
            }, cancellationToken);
        }
        catch (AccessDeniedException)
        {
            await _audit.WriteAsync(new AuditEntry(operation, "commercial", resourceId, AuditOutcome.Denied), cancellationToken);
            throw;
        }
    }

    /// <summary>Guarda o evento de auditoria comercial (sem valores) na outbox, na transação corrente. O motivo é um código do catálogo.</summary>
    public Task RecordAsync(RequestContext context, string operation, string resourceType, string? resourceId, string? reason, CancellationToken cancellationToken) =>
        _store.AddPendingAuditAsync(
            PendingAudit.Create(context.TenantId, new AuditEntry(operation, resourceType, resourceId, AuditOutcome.Success, null, reason), context.Principal?.UserId, context.Origin, _clock.GetUtcNow()),
            cancellationToken);

    private async Task RevalidateAsync(RequestContext contexto, IReadOnlyList<Permission> permissions, CancellationToken cancellationToken)
    {
        if (contexto.Principal is not { } principal)
        {
            throw new AccessDeniedException(permissions[0]);
        }

        var estado = await _store.GetOperatorAuthorityAsync(principal.UserId, principal.SessionId, _clock.GetUtcNow(), cancellationToken);
        var efetivas = estado.UserActive ? EffectivePermissions.Compute(estado.Grants, estado.Overrides) : Array.Empty<PermissionGrant>();
        foreach (var permission in permissions)
        {
            var autorizado = estado.UserActive
                && estado.SessionActive
                && contexto.IsAllowed(permission, null)
                && efetivas.Any(g => g.Permission == permission && g.OrganizationId is null);
            if (!autorizado)
            {
                throw new AccessDeniedException(permission);
            }
        }
    }
}
