using IaBimeta.SharedKernel;

namespace IaBimeta.Tenancy.Domain;

/// <summary>
/// Organização do tenant (pessoa jurídica ou frente de negócio). Identificador interno permanente e automático: o CNPJ é só informação cadastral (decisão 03). A situação cadastral (<see cref="IsActive"/>)
/// é distinta da operacional efetiva, que também depende das estruturas superiores (decisão 08). Sem exclusão física.
/// </summary>
public sealed class Organization : ITenantOwned
{
    public const int NameMaxLength = 120;

    // Usado pela fábrica e pelo EF Core (que liga os parâmetros às propriedades pelo nome).
    private Organization(Guid id, TenantId tenantId, string name, DateTimeOffset createdAt)
    {
        Id = id;
        TenantId = tenantId;
        Name = name;
        CreatedAt = createdAt;
        Country = StructureRules.DefaultCountry;
        TimeZone = StructureRules.DefaultTimeZone;
        IsActive = true;
        StatusChangedAt = createdAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public string Name { get; private set; }

    public string? LegalName { get; private set; }

    public string? TradeName { get; private set; }

    public string? TaxId { get; private set; }

    public string Country { get; private set; }

    public string TimeZone { get; private set; }

    public string? Phone { get; private set; }

    public string? Email { get; private set; }

    public string? Address { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset StatusChangedAt { get; private set; }

    /// <summary>Quando a organização foi reativada pela última vez (corte temporal: o que nasceu antes não é reprocessado automaticamente).</summary>
    public DateTimeOffset? ReactivatedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    public static Organization Create(TenantId tenantId, string name, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(tenantId);

        var nomeValido = (name ?? string.Empty).Trim();
        if (nomeValido.Length == 0 || nomeValido.Length > NameMaxLength)
        {
            throw new TenancyValidationException($"O nome da organização deve ter de 1 a {NameMaxLength} caracteres.");
        }

        return new Organization(Guid.CreateVersion7(), tenantId, nomeValido, now);
    }

    /// <summary>Atualiza os dados cadastrais (o identificador interno nunca muda; mudar o CNPJ não rompe vínculos).</summary>
    public void UpdateDetails(string name, string? legalName, string? tradeName, string? taxId, string country, string timeZone, string? phone, string? email, string? address)
    {
        var pais = StructureRules.RequireCountry(country);
        Name = StructureRules.RequireName(name, "da organização");
        LegalName = StructureRules.OptionalText(legalName, StructureRules.TextMaxLength, "A razão social");
        TradeName = StructureRules.OptionalText(tradeName, StructureRules.TextMaxLength, "O nome fantasia");
        TaxId = StructureRules.NormalizeTaxId(taxId, pais);
        Country = pais;
        TimeZone = StructureRules.RequireTimeZone(timeZone);
        Phone = StructureRules.OptionalText(phone, StructureRules.PhoneMaxLength, "O telefone");
        Email = StructureRules.OptionalEmail(email);
        Address = StructureRules.OptionalText(address, StructureRules.AddressMaxLength, "O endereço");
    }

    /// <summary>Muda a situação cadastral. Devolve false se já estava assim (nada muda).</summary>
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
