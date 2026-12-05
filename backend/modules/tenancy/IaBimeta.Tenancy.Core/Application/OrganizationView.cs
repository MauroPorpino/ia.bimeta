using IaBimeta.Tenancy.Domain;

namespace IaBimeta.Tenancy.Application;

/// <summary>
/// Organização para a administração. <see cref="IsActive"/> é a situação CADASTRAL; <see cref="IsOperational"/> é a efetiva (para a organização, é a mesma: não há estrutura superior além do tenant, cuja suspensão é do
/// mecanismo da Etapa 02). <see cref="Warnings"/> traz avisos que não impedem a gravação (por exemplo, CNPJ repetido em outra estrutura).
/// </summary>
public sealed record OrganizationView(
    Guid Id,
    string Name,
    DateTimeOffset CreatedAt,
    string? LegalName = null,
    string? TradeName = null,
    string? TaxId = null,
    string Country = StructureRules.DefaultCountry,
    string TimeZone = StructureRules.DefaultTimeZone,
    string? Phone = null,
    string? Email = null,
    string? Address = null,
    bool IsActive = true,
    bool IsOperational = true,
    DateTimeOffset? StatusChangedAt = null,
    IReadOnlyList<string>? Warnings = null)
{
    internal static OrganizationView From(Organization organization) =>
        new(
            organization.Id, organization.Name, organization.CreatedAt, organization.LegalName, organization.TradeName, organization.TaxId, organization.Country, organization.TimeZone,
            organization.Phone, organization.Email, organization.Address, organization.IsActive, organization.IsActive, organization.StatusChangedAt);
}
