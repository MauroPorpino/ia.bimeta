using IaBimeta.AiGateway.Domain;
using IaBimeta.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace IaBimeta.AiGateway.Infrastructure;

/// <summary>
/// O estado da IA do tenant do contexto para o atendimento automatizado (<see cref="ITenantAiGate"/>): lê, SEM rastreamento e com o filtro global por tenant, só a situação e o corte da última reativação. Pedir outro tenant que não
/// o do contexto é defeito do chamador (<see cref="CrossTenantAccessException"/>). Empresa sem configuração vale como habilitada aqui; <see cref="AiTenantStatus.Disabled"/> e <see cref="AiTenantStatus.Blocked"/> valem como desativada.
/// </summary>
internal sealed class TenantAiGate : ITenantAiGate
{
    private readonly AiGatewayDbContext _db;

    public TenantAiGate(AiGatewayDbContext db)
    {
        _db = db;
    }

    public async Task<TenantAiState> GetAsync(TenantId tenantId, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(tenantId);
        if (tenantId != _db.CurrentTenant)
        {
            throw new CrossTenantAccessException("Operação bloqueada: o estado da IA de outro tenant não pode ser lido neste contexto.");
        }

        var linha = await _db.Settings.AsNoTracking().Select(s => new { s.Status, s.EnabledSince }).SingleOrDefaultAsync(cancellationToken);
        return linha is null ? new TenantAiState(true, null) : new TenantAiState(linha.Status == AiTenantStatus.Enabled, linha.EnabledSince);
    }
}
