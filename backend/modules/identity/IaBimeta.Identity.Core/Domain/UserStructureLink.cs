using IaBimeta.SharedKernel;

namespace IaBimeta.Identity.Domain;

/// <summary>
/// Vínculo do usuário com uma unidade e/ou um setor de uma organização (Etapa 06, decisão 05). Um usuário tem quantos vínculos precisar e consome UMA licença só. O vínculo RESTRINGE o acesso operacional
/// dentro da organização (interseção com as permissões do perfil e dos ajustes individuais): nunca concede permissão, nunca amplia a abrangência. A organização, a unidade e o setor pertencem a outro esquema
/// (Tenancy): não há chave estrangeira entre esquemas, e a coerência é validada pelo caso de uso. Remover o vínculo não exclui o usuário nem seu histórico.
/// </summary>
public sealed class UserStructureLink : ITenantOwned
{
    // Usado pela fábrica e pelo EF Core (que liga os parâmetros às propriedades pelo nome).
    private UserStructureLink(Guid id, TenantId tenantId, Guid userId, Guid organizationId, Guid? businessUnitId, Guid? departmentId, DateTimeOffset createdAt, Guid? createdByUserId)
    {
        Id = id;
        TenantId = tenantId;
        UserId = userId;
        OrganizationId = organizationId;
        BusinessUnitId = businessUnitId;
        DepartmentId = departmentId;
        CreatedAt = createdAt;
        CreatedByUserId = createdByUserId;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid UserId { get; }

    public Guid OrganizationId { get; }

    public Guid? BusinessUnitId { get; }

    public Guid? DepartmentId { get; }

    public DateTimeOffset CreatedAt { get; }

    public Guid? CreatedByUserId { get; }

    public static UserStructureLink Create(TenantId tenantId, Guid userId, Guid organizationId, Guid? businessUnitId, Guid? departmentId, DateTimeOffset now, Guid? createdByUserId)
    {
        ArgumentNullException.ThrowIfNull(tenantId);

        if (userId == Guid.Empty || organizationId == Guid.Empty || businessUnitId == Guid.Empty || departmentId == Guid.Empty)
        {
            throw new IdentityValidationException("O vínculo precisa de um usuário, de uma organização e de identificadores válidos.");
        }

        if (businessUnitId is null && departmentId is null)
        {
            throw new IdentityValidationException("Informe a unidade ou o setor do vínculo (o vínculo com a organização inteira é a própria concessão do perfil).");
        }

        return new UserStructureLink(Guid.CreateVersion7(), tenantId, userId, organizationId, businessUnitId, departmentId, now, createdByUserId);
    }
}
