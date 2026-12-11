using IaBimeta.Identity.Domain;
using IaBimeta.Identity.Domain.Licensing;

namespace IaBimeta.Identity.Application.Licensing;

/// <summary>O estado de autoridade de um operador RELIDO dentro da transação comercial (sob a trava compartilhada da plataforma).</summary>
public sealed record OperatorAuthoritySnapshot(bool UserActive, IReadOnlyList<UserOrganizationGrant> Grants, IReadOnlyList<UserPermissionOverride> Overrides, bool SessionActive);

/// <summary>
/// A porta de persistência do subdomínio comercial (Licensing) do Identity, SEPARADA da porta de administração de usuários: não lê nem grava política de vagas, usuários de clientes nem situação de tenants. As escritas só acontecem dentro de
/// <see cref="RunCommercialAsync{T}"/>: transação no <c>IdentityDbContext</c> com a trava de autoridade da plataforma em modo COMPARTILHADO (<c>pg_advisory_xact_lock_shared</c> na chave <c>identity.user-admission|{tenant técnico}</c>, a mesma
/// que toda mudança de autoridade de operador toma em modo EXCLUSIVO). Nunca toma a trava de admissão de um tenant cliente (DE-E07-H21).
/// </summary>
public interface ILicensingStore
{
    /// <summary>Executa a operação comercial numa transação com a trava compartilhada de autoridade da plataforma; commit no fim. Falha fechada se já existe transação aberta sem essa trava.</summary>
    Task<T> RunCommercialAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken);

    /// <summary>Guarda a entrada de auditoria comercial na outbox do Identity, na MESMA transação. Só com a trava comercial detida (falha fechada fora dela).</summary>
    Task AddPendingAuditAsync(PendingAudit audit, CancellationToken cancellationToken);

    /// <summary>Relê o operador (situação, concessões, ajustes) e a sessão da requisição. Só dentro da transação comercial.</summary>
    Task<OperatorAuthoritySnapshot> GetOperatorAuthorityAsync(Guid userId, Guid? sessionId, DateTimeOffset now, CancellationToken cancellationToken);

    // Tabelas e versões

    Task<IReadOnlyList<PriceTable>> ListTablesAsync(CancellationToken cancellationToken);

    Task<PriceTable?> FindTableAsync(Guid tableId, bool forUpdate, CancellationToken cancellationToken);

    Task<PriceTable?> FindDefaultTableAsync(CancellationToken cancellationToken);

    Task AddTableAsync(PriceTable table, CancellationToken cancellationToken);

    Task<IReadOnlyList<PriceTableVersion>> ListVersionsAsync(Guid tableId, CancellationToken cancellationToken);

    Task<PriceTableVersion?> FindVersionAsync(Guid versionId, bool forUpdate, CancellationToken cancellationToken);

    Task<IReadOnlyList<PriceBandRow>> ListBandsAsync(Guid versionId, CancellationToken cancellationToken);

    Task<int> NextVersionNumberAsync(Guid tableId, CancellationToken cancellationToken);

    Task AddVersionAsync(PriceTableVersion version, IReadOnlyList<PriceBandRow> bands, CancellationToken cancellationToken);

    Task ReplaceBandsAsync(Guid versionId, IReadOnlyList<PriceBandRow> bands, CancellationToken cancellationToken);

    Task DeleteDraftAsync(PriceTableVersion version, CancellationToken cancellationToken);

    // Contratos, condições e histórico

    Task<IReadOnlyList<LicenseContract>> ListContractsAsync(Guid customerTenantId, CancellationToken cancellationToken);

    Task<LicenseContract?> FindOpenContractAsync(Guid customerTenantId, bool forUpdate, CancellationToken cancellationToken);

    Task<IReadOnlyList<LicenseContract>> ListPreparationContractsByVersionAsync(Guid versionId, CancellationToken cancellationToken);

    Task AddContractAsync(LicenseContract contract, CancellationToken cancellationToken);

    Task<IReadOnlyList<SpecialCondition>> ListConditionsAsync(Guid contractId, CancellationToken cancellationToken);

    Task<SpecialCondition?> FindConditionAsync(Guid contractId, Guid conditionId, CancellationToken cancellationToken);

    Task AddConditionAsync(SpecialCondition condition, CancellationToken cancellationToken);

    Task<int> NextHistorySequenceAsync(Guid contractId, CancellationToken cancellationToken);

    Task AddHistoryAsync(ContractHistoryEntry entry, CancellationToken cancellationToken);

    Task<IReadOnlyList<ContractHistoryEntry>> ListHistoryAsync(Guid contractId, CancellationToken cancellationToken);

    /// <summary>Grava as mudanças rastreadas. Traduz violações de unicidade, recusas dos gatilhos e falhas de serialização em <see cref="CommercialException"/>.</summary>
    Task SaveChangesAsync(CancellationToken cancellationToken);
}
