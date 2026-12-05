using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Domain;

namespace IaBimeta.Tenancy.Application;

/// <summary>Filtro simples das listagens administrativas: busca por parte do nome e situação cadastral.</summary>
public sealed record StructureFilter(string? Search = null, bool? IsActive = null);

/// <summary>As estruturas de um contexto, carregadas de uma vez para o cálculo da situação operacional efetiva.</summary>
public sealed record StructureChain(Organization? Organization, BusinessUnit? Unit, Department? Department, Organization? DepartmentOrganization, BusinessUnit? DepartmentUnit, IReadOnlyList<DepartmentCoverage>? Coverages = null, DateTimeOffset? ServedSince = null);

/// <summary>R8-01: a transação que aplicou a última restauração de cada elemento da cadeia (organização, unidade, setor, organização e unidade do setor, e a época de atendimento do contexto).</summary>
public sealed record ChainTxIds(long? Organization, long? Unit, long? Department, long? DepartmentOrganization, long? DepartmentUnit, long? Served);

/// <summary>R8-01: <c>RestoredAfter</c> = alguma das transações não estava confirmada no snapshot da recepção; <c>Valid</c> = o julgamento é confiável.</summary>
public sealed record ReceiptJudgement(bool Valid, bool RestoredAfter);

/// <summary>Registro (ou estrutura) com o mesmo identificador fiscal, para o aviso de duplicidade (não é erro).</summary>
/// <summary>H06-RN-01: a estrutura que já tem o CNPJ. <paramref name="OrganizationId"/> é a própria organização (quando <paramref name="Kind"/> é organização) ou a organização dona da unidade; <paramref name="IsHeadquarters"/> só vale para unidade.</summary>
public sealed record TaxIdMatch(StructureKind Kind, Guid Id, string Name, Guid OrganizationId = default, bool IsHeadquarters = false);

/// <summary>
/// Acesso do Tenancy às estruturas para edição, situação, abrangência e histórico. Tudo no tenant do contexto (filtro global), exceto <see cref="LoadChainAsync"/>, que recebe o tenant explícito e
/// filtra por ele (o gate também roda em processamento sem usuário).
/// </summary>
public interface IStructureStore
{
    Task<Organization?> FindOrganizationAsync(Guid id, CancellationToken cancellationToken);

    Task<BusinessUnit?> FindUnitAsync(Guid id, CancellationToken cancellationToken);

    Task<Department?> FindDepartmentAsync(Guid id, CancellationToken cancellationToken);

    Task<IReadOnlyList<Organization>> ListOrganizationsAsync(StructureFilter filter, CancellationToken cancellationToken);

    Task<IReadOnlyList<BusinessUnit>> ListUnitsAsync(Guid? organizationId, StructureFilter filter, CancellationToken cancellationToken);

    /// <param name="onlyWithoutUnit">Só os setores diretamente na organização.</param>
    Task<IReadOnlyList<Department>> ListDepartmentsAsync(Guid? organizationId, Guid? businessUnitId, bool onlyWithoutUnit, StructureFilter filter, CancellationToken cancellationToken);

    Task<IReadOnlyList<DepartmentCoverage>> ListCoveragesAsync(Guid departmentId, CancellationToken cancellationToken);

    Task<int> CountActiveOrganizationsAsync(CancellationToken cancellationToken);

    Task<IReadOnlyList<TaxIdMatch>> FindByTaxIdAsync(string taxId, StructureKind? exceptKind, Guid? exceptId, CancellationToken cancellationToken);

    Task<IReadOnlyList<StructureChange>> ListChangesAsync(StructureKind kind, Guid structureId, int take, CancellationToken cancellationToken);

    Task<StructureChain> LoadChainAsync(TenantId tenantId, Guid organizationId, Guid? businessUnitId, Guid? departmentId, CancellationToken cancellationToken);

    /// <summary>Marca a entidade (lida por um <c>Find*</c>) como modificada.</summary>
    void Track(object entity);

    void AddChange(StructureChange change);

    /// <summary>Substitui a lista de estruturas atendidas do setor (tudo na mesma gravação do <see cref="SaveAsync"/>).</summary>
    Task ReplaceCoveragesAsync(Guid departmentId, IReadOnlyList<DepartmentCoverage> next, CancellationToken cancellationToken);

    /// <summary>R4-05: os cortes de atendimento por contexto do setor (ver <see cref="DepartmentServiceEpoch"/>).</summary>
    Task<IReadOnlyList<DepartmentServiceEpoch>> ListServiceEpochsAsync(Guid departmentId, CancellationToken cancellationToken);

    /// <summary>
    /// R4-05: atualiza os cortes do setor (na mesma gravação do <see cref="SaveAsync"/> da abrangência). R8-01: POR DIFERENÇA: o contexto que continua atendido mantém a MESMA linha (corte e transação de origem intactos), só o que passa a ser atendido
    /// ganha linha nova e só o que deixa de ser atendido perde a sua.
    /// </summary>
    Task ReplaceServiceEpochsAsync(Guid departmentId, IReadOnlyList<DepartmentServiceEpoch> next, CancellationToken cancellationToken);

    /// <summary>R8-01: as transações que aplicaram a última restauração de cada elemento da cadeia (nulo: anterior à migração ou nunca restaurado).</summary>
    Task<ChainTxIds> LoadChainTxIdsAsync(TenantId tenantId, StructureChain chain, CancellationToken cancellationToken);

    /// <summary>
    /// R8-01: julga, só com o banco, se alguma das transações NÃO estava confirmada no instante do snapshot (<c>pg_visible_in_snapshot</c>). <c>Valid</c> falso: o snapshot ou os identificadores não são confiáveis (texto inválido, outro cluster, identificador do
    /// futuro): o chamador usa o instante, como antes.
    /// </summary>
    Task<ReceiptJudgement> JudgeReceiptAsync(IReadOnlyList<long> txIds, string snapshot, CancellationToken cancellationToken);

    /// <summary>
    /// E06-06: roda a ação numa transação com a trava consultiva do tenant para a estrutura (<c>pg_advisory_xact_lock</c>, no PostgreSQL, valendo entre instâncias da API). A contagem de organizações ativas, a validação e a gravação da
    /// situação acontecem sob ela. Reentrante: se já há transação, só a reaproveita. A trava é própria da estrutura (não é a de admissão de usuários): uma só trava por tenant, tomada antes de qualquer outra e solta no fim da transação.
    /// </summary>
    Task<T> RunExclusiveAsync<T>(TenantId tenantId, Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken);


    /// <summary>Grava tudo o que está pendente numa transação; unicidade de nome vira exceção de domínio.</summary>
    Task SaveAsync(CancellationToken cancellationToken);
}
