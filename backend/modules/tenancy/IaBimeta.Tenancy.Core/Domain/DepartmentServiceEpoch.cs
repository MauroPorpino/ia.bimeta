using IaBimeta.SharedKernel;

namespace IaBimeta.Tenancy.Domain;

/// <summary>
/// R4-02/R4-05 (quarta auditoria, 01/12/2026): o instante a partir do qual um CONTEXTO (organização e, opcionalmente, unidade) passou a ser atendido por um setor DE FORMA CONTÍNUA. É gravado só quando uma alteração de abrangência
/// FAZ o contexto passar a ser atendido (não atendido antes, atendido depois); sai quando o contexto deixa de ser atendido; os contextos cuja situação não mudou NÃO são tocados (nenhum corte global no setor ou no tenant). O gate o soma ao
/// <c>OperationalSince</c>: o que nasceu antes (turno, envio, fluxo, consulta) pertence ao período em que o contexto não era atendido e NÃO é executado automaticamente quando a abrangência volta, mesmo que nenhum Worker tenha
/// observado o bloqueio. Contexto sem linha = atendido desde sempre (sem corte). Nunca concede permissão.
/// </summary>
public sealed class DepartmentServiceEpoch : ITenantOwned
{
    private DepartmentServiceEpoch(Guid id, TenantId tenantId, Guid departmentId, Guid organizationId, Guid? businessUnitId, DateTimeOffset servedSince)
    {
        Id = id;
        TenantId = tenantId;
        DepartmentId = departmentId;
        OrganizationId = organizationId;
        BusinessUnitId = businessUnitId;
        ServedSince = servedSince;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid DepartmentId { get; }

    public Guid OrganizationId { get; }

    public Guid? BusinessUnitId { get; }

    public DateTimeOffset ServedSince { get; }

    public static DepartmentServiceEpoch Create(TenantId tenantId, Guid departmentId, Guid organizationId, Guid? businessUnitId, DateTimeOffset servedSince) =>
        new(Guid.CreateVersion7(), tenantId, departmentId, organizationId, businessUnitId, servedSince);
}
