using IaBimeta.SharedKernel;

namespace IaBimeta.Tenancy.Domain;

/// <summary>
/// Uma estrutura atendida por um setor no modo <see cref="DepartmentCoverageMode.Selected"/>: uma organização inteira (<c>BusinessUnitId</c> nulo) ou uma unidade dela. Participar do setor NÃO concede acesso à
/// estrutura atendida: a abrangência é sempre intersectada com a autorização efetiva do usuário.
/// </summary>
public sealed class DepartmentCoverage : ITenantOwned
{
    private DepartmentCoverage(Guid id, TenantId tenantId, Guid departmentId, Guid organizationId, Guid? businessUnitId)
    {
        Id = id;
        TenantId = tenantId;
        DepartmentId = departmentId;
        OrganizationId = organizationId;
        BusinessUnitId = businessUnitId;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid DepartmentId { get; }

    public Guid OrganizationId { get; }

    public Guid? BusinessUnitId { get; }

    public static DepartmentCoverage Create(TenantId tenantId, Guid departmentId, Guid organizationId, Guid? businessUnitId) =>
        new(Guid.CreateVersion7(), tenantId, departmentId, organizationId, businessUnitId);
}
