using IaBimeta.SharedKernel;

namespace IaBimeta.Tenancy.Domain;

/// <summary>
/// Unidade de uma organização (matriz, filial, loja...). Opcional na hierarquia: uma empresa pequena não precisa de unidades. Fuso horário próprio opcional (herda o da organização). Sem exclusão física.
/// </summary>
public sealed class BusinessUnit : ITenantOwned
{
    public const int NameMaxLength = 120;

    // Usado pela fábrica e pelo EF Core (que liga os parâmetros às propriedades pelo nome).
    private BusinessUnit(Guid id, TenantId tenantId, Guid organizationId, string name, BusinessUnitKind kind, DateTimeOffset createdAt)
    {
        Id = id;
        TenantId = tenantId;
        OrganizationId = organizationId;
        Name = name;
        Kind = kind;
        CreatedAt = createdAt;
        IsActive = true;
        StatusChangedAt = createdAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid OrganizationId { get; }

    public string Name { get; private set; }

    public BusinessUnitKind Kind { get; private set; }

    public string? TaxId { get; private set; }

    public string? Address { get; private set; }

    public string? Phone { get; private set; }

    public string? Email { get; private set; }

    /// <summary>Fuso próprio; nulo = herda o da organização.</summary>
    public string? TimeZone { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset StatusChangedAt { get; private set; }

    public DateTimeOffset? ReactivatedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public static BusinessUnit Create(TenantId tenantId, Guid organizationId, string name, BusinessUnitKind kind, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(tenantId);

        if (organizationId == Guid.Empty)
        {
            throw new TenancyValidationException("A unidade precisa pertencer a uma organização.");
        }

        var nomeValido = (name ?? string.Empty).Trim();
        if (nomeValido.Length == 0 || nomeValido.Length > NameMaxLength)
        {
            throw new TenancyValidationException($"O nome da unidade deve ter de 1 a {NameMaxLength} caracteres.");
        }

        if (!Enum.IsDefined(kind))
        {
            throw new TenancyValidationException("O tipo da unidade informado não existe.");
        }

        return new BusinessUnit(Guid.CreateVersion7(), tenantId, organizationId, nomeValido, kind, now);
    }

    /// <summary>Atualiza os dados cadastrais. <paramref name="organizationCountry"/> é o país da organização (define a validação do CNPJ).</summary>
    public void UpdateDetails(string name, BusinessUnitKind kind, string? taxId, string organizationCountry, string? address, string? phone, string? email, string? timeZone)
    {
        if (!Enum.IsDefined(kind))
        {
            throw new TenancyValidationException("O tipo da unidade informado não existe.");
        }

        Name = StructureRules.RequireName(name, "da unidade");
        Kind = kind;
        TaxId = StructureRules.NormalizeTaxId(taxId, organizationCountry);
        Address = StructureRules.OptionalText(address, StructureRules.AddressMaxLength, "O endereço");
        Phone = StructureRules.OptionalText(phone, StructureRules.PhoneMaxLength, "O telefone");
        Email = StructureRules.OptionalEmail(email);
        TimeZone = StructureRules.OptionalTimeZone(timeZone);
    }

    public bool SetActive(bool active, DateTimeOffset now)
    {
        if (IsActive == active)
        {
            return false;
        }

        IsActive = active;
        StatusChangedAt = now;
        if (active)
        {
            ReactivatedAt = now;
        }

        return true;
    }
}
