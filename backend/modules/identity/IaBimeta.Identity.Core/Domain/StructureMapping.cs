using IaBimeta.SharedKernel;

namespace IaBimeta.Identity.Domain;

/// <summary>O tipo de estrutura mapeada.</summary>
public enum MappedStructureKind
{
    Organization = 1,
    BusinessUnit = 2,
    Department = 3,
}

/// <summary>
/// Mapeamento de um identificador EXTERNO (do ERP, CRM, loja virtual ou sistema legado) para uma estrutura interna do ia.bimeta (Etapa 06, decisão 09). Cada conexão tem o SEU espaço de identificação: o mesmo código
/// pode existir em conexões diferentes. O código é TEXTO opaco (zeros à esquerda preservados; numérico, alfanumérico, UUID ou composto) e nunca é comparado como número. O mapeamento NÃO concede permissão
/// alguma, NÃO cria estrutura e NÃO é prova de identidade (e-mail e CNPJ isolados também não). A estrutura alvo pertence ao Tenancy (outro esquema): a coerência é validada pelo caso de uso.
/// </summary>
public sealed class StructureMapping : ITenantOwned
{
    public const int ExternalCodeMaxLength = 200;

    // Usado pela fábrica e pelo EF Core (que liga os parâmetros às propriedades pelo nome).
    private StructureMapping(Guid id, TenantId tenantId, Guid connectionId, MappedStructureKind kind, string externalCode, Guid organizationId, Guid? businessUnitId, Guid? departmentId, DateTimeOffset createdAt, Guid? createdByUserId)
    {
        Id = id;
        TenantId = tenantId;
        ConnectionId = connectionId;
        Kind = kind;
        ExternalCode = externalCode;
        OrganizationId = organizationId;
        BusinessUnitId = businessUnitId;
        DepartmentId = departmentId;
        CreatedAt = createdAt;
        UpdatedAt = createdAt;
        CreatedByUserId = createdByUserId;
        IsActive = true;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid ConnectionId { get; }

    public MappedStructureKind Kind { get; }

    /// <summary>O código externo, como TEXTO exato (sem trim interno, sem normalização numérica).</summary>
    public string ExternalCode { get; private set; }

    public Guid OrganizationId { get; private set; }

    public Guid? BusinessUnitId { get; private set; }

    public Guid? DepartmentId { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? CreatedByUserId { get; }

    /// <summary>Valida o código externo: texto não vazio, sem espaços nas pontas e sem caracteres de controle, até <see cref="ExternalCodeMaxLength"/>. Zeros à esquerda são preservados.</summary>
    public static string RequireExternalCode(string? value)
    {
        var codigo = value ?? string.Empty;
        if (codigo.Length == 0 || codigo.Length > ExternalCodeMaxLength || codigo != codigo.Trim() || codigo.Any(char.IsControl))
        {
            throw new IdentityValidationException($"O código externo deve ter de 1 a {ExternalCodeMaxLength} caracteres, sem espaços nas pontas nem caracteres de controle.");
        }

        return codigo;
    }

    public static StructureMapping Create(TenantId tenantId, Guid connectionId, MappedStructureKind kind, string externalCode, Guid organizationId, Guid? businessUnitId, Guid? departmentId, DateTimeOffset now, Guid? createdByUserId)
    {
        ArgumentNullException.ThrowIfNull(tenantId);

        if (!Enum.IsDefined(kind) || connectionId == Guid.Empty || organizationId == Guid.Empty)
        {
            throw new IdentityValidationException("O mapeamento precisa de uma conexão, de um tipo válido e de uma organização.");
        }

        // A forma do alvo é fixa por tipo: organização = só a organização; unidade = organização e unidade; setor = organização e setor (a unidade do setor, se houver, é derivada do cadastro).
        var formaValida = kind switch
        {
            MappedStructureKind.Organization => businessUnitId is null && departmentId is null,
            MappedStructureKind.BusinessUnit => businessUnitId is not null && departmentId is null,
            _ => departmentId is not null,
        };
        if (!formaValida)
        {
            throw new IdentityValidationException("O alvo do mapeamento não corresponde ao tipo informado.");
        }

        return new StructureMapping(Guid.CreateVersion7(), tenantId, connectionId, kind, RequireExternalCode(externalCode), organizationId, businessUnitId, departmentId, now, createdByUserId);
    }

    /// <summary>Troca o código externo (mantém o alvo). A unicidade é do banco.</summary>
    public void ChangeCode(string externalCode, DateTimeOffset now)
    {
        ExternalCode = RequireExternalCode(externalCode);
        UpdatedAt = now;
    }

    public bool SetActive(bool active, DateTimeOffset now)
    {
        if (IsActive == active)
        {
            return false;
        }

        IsActive = active;
        UpdatedAt = now;
        return true;
    }
}
