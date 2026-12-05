using System.Text.RegularExpressions;

namespace IaBimeta.Tenancy.Domain;

/// <summary>
/// Validações cadastrais da estrutura empresarial (Etapa 06, decisões 02 e 03). O CNPJ e qualquer identificação fiscal são INFORMAÇÃO CADASTRAL: nunca chave de identidade, de isolamento nem de permissão.
/// </summary>
public static class StructureRules
{
    public const int TaxIdMaxLength = 40;
    public const int TextMaxLength = 200;
    public const int AddressMaxLength = 400;
    public const int PhoneMaxLength = 40;
    public const int EmailMaxLength = 200;
    public const int DescriptionMaxLength = 400;
    public const int ReasonMaxLength = 400;
    public const string DefaultCountry = "BR";
    public const string DefaultTimeZone = "America/Sao_Paulo";

    private static readonly Regex AlphanumericCnpj = new("^[0-9A-Z]{12}[0-9]{2}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    /// <summary>
    /// Normaliza e valida a identificação fiscal. Brasil: CNPJ numérico ou alfanumérico (14 posições; dois dígitos verificadores módulo 11, letras valendo código ASCII menos 48). Outros países: texto livre
    /// até <see cref="TaxIdMaxLength"/>. Nulo ou vazio = não informada.
    /// </summary>
    public static string? NormalizeTaxId(string? value, string country)
    {
        var texto = (value ?? string.Empty).Trim();
        if (texto.Length == 0)
        {
            return null;
        }

        if (!string.Equals(country, DefaultCountry, StringComparison.OrdinalIgnoreCase))
        {
            if (texto.Length > TaxIdMaxLength)
            {
                throw new TenancyValidationException($"A identificação fiscal deve ter até {TaxIdMaxLength} caracteres.");
            }

            return texto;
        }

        var limpo = new string(texto.Where(char.IsLetterOrDigit).ToArray()).ToUpperInvariant();
        if (!IsValidCnpj(limpo))
        {
            throw new TenancyValidationException("O CNPJ informado é inválido (14 posições, numérico ou alfanumérico, com dígitos verificadores corretos).");
        }

        return limpo;
    }

    public static bool IsValidCnpj(string normalized)
    {
        if (!AlphanumericCnpj.IsMatch(normalized) || normalized.Distinct().Count() == 1)
        {
            return false;
        }

        int[] pesos1 = [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
        int[] pesos2 = [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2];
        var d1 = CheckDigit(normalized, pesos1, 12);
        var d2 = CheckDigit(normalized, pesos2, 13);
        return normalized[12] - '0' == d1 && normalized[13] - '0' == d2;
    }

    private static int CheckDigit(string cnpj, int[] pesos, int length)
    {
        var soma = 0;
        for (var i = 0; i < length; i++)
        {
            soma += (cnpj[i] - '0') * pesos[i];
        }

        var resto = soma % 11;
        return resto < 2 ? 0 : 11 - resto;
    }

    public static string RequireCountry(string? value)
    {
        var pais = (value ?? string.Empty).Trim().ToUpperInvariant();
        if (pais.Length != 2 || !pais.All(char.IsAsciiLetterUpper))
        {
            throw new TenancyValidationException("O país deve ser um código ISO de duas letras (por exemplo, BR).");
        }

        return pais;
    }

    public static string RequireTimeZone(string? value)
    {
        var id = (value ?? string.Empty).Trim();
        if (id.Length == 0 || id.Length > 64 || !TimeZoneInfo.TryFindSystemTimeZoneById(id, out _))
        {
            throw new TenancyValidationException("O fuso horário informado não existe (use um identificador como America/Sao_Paulo).");
        }

        return id;
    }

    public static string? OptionalTimeZone(string? value) => string.IsNullOrWhiteSpace(value) ? null : RequireTimeZone(value);

    public static string? OptionalText(string? value, int maxLength, string field)
    {
        var texto = (value ?? string.Empty).Trim();
        if (texto.Length == 0)
        {
            return null;
        }

        if (texto.Length > maxLength)
        {
            throw new TenancyValidationException($"{field} deve ter até {maxLength} caracteres.");
        }

        return texto;
    }

    public static string? OptionalEmail(string? value)
    {
        var email = OptionalText(value, EmailMaxLength, "O e-mail");
        if (email is not null && (!email.Contains('@') || email.StartsWith('@') || email.EndsWith('@') || email.Contains(' ')))
        {
            throw new TenancyValidationException("O e-mail informado é inválido.");
        }

        return email;
    }

    public static string RequireName(string? value, string what)
    {
        var nome = (value ?? string.Empty).Trim();
        if (nome.Length == 0 || nome.Length > 120)
        {
            throw new TenancyValidationException($"O nome {what} deve ter de 1 a 120 caracteres.");
        }

        return nome;
    }
}
