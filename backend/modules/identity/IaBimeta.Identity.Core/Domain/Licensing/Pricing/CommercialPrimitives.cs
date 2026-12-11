using System.Globalization;
using System.Text.RegularExpressions;

namespace IaBimeta.Identity.Domain.Licensing.Pricing;

/// <summary>
/// Limites TÉCNICOS de representação (DE-E07-H20): não são política comercial. Todos os valores monetários são <see cref="decimal"/> (nunca <c>double</c>/<c>float</c>), com escala 2;
/// percentuais com escala 4. As colunas do banco seguem: preço unitário <c>numeric(14,2)</c>, valores <c>numeric(18,2)</c> (inclusive a variação COM SINAL da mensalidade negociada), percentual <c>numeric(7,4)</c>.
/// </summary>
public static class CommercialLimits
{
    public const int MinQuantity = 1;
    public const int MaxQuantity = 100_000;
    public const decimal MinUnitPrice = 0.01m;
    public const decimal MaxUnitPrice = 99_999_999.99m;

    /// <summary>Maior valor monetário ACEITO como entrada ou resultado (desconto fixo, mensalidade negociada, totais): 9.999.999.999.999,99 (§6.1). O bruto máximo (100.000 × 99.999.999,99 = 9.999.999.999.000,00) cabe; a coluna <c>numeric(18,2)</c> (16 inteiros) tem folga para somas e diferenças com sinal.</summary>
    public const decimal MaxAmount = 9_999_999_999_999.99m;

    public const decimal MinPercent = 0.0001m;
    public const decimal MaxPercent = 100.0000m;

    /// <summary>Teto técnico de ampliações num mesmo período de simulação (§6.8).</summary>
    public const int MaxExpansionEvents = 100;
}

/// <summary>A versão da regra de cálculo gravada em cada resultado e histórico: o histórico nunca é recalculado silenciosamente por uma regra nova.</summary>
public static class CalculationRule
{
    public const string Version = "licensing-calc-v1";
}

/// <summary>Moeda ISO 4217. Lista permitida: só BRL (2 dígitos menores). Outra moeda exige decisão própria e o arredondamento por moeda (§6.2).</summary>
public sealed record CurrencyCode
{
    private static readonly Regex Format = new("^[A-Z]{3}$", RegexOptions.Compiled | RegexOptions.CultureInvariant);

    private static readonly HashSet<string> Allowed = new(StringComparer.Ordinal) { "BRL" };

    private CurrencyCode(string code) => Code = code;

    public static CurrencyCode Brl { get; } = new("BRL");

    public string Code { get; }

    public int MinorDigits => 2;

    public static CurrencyCode Parse(string? code)
    {
        var texto = code?.Trim() ?? string.Empty;
        if (!Format.IsMatch(texto) || !Allowed.Contains(texto))
        {
            throw new CommercialException(CommercialErrors.CurrencyNotAllowed, "Moeda não permitida: a única moeda habilitada é BRL.");
        }

        return new CurrencyCode(texto);
    }


    public override string ToString() => Code;
}

/// <summary>O ponto ÚNICO de arredondamento comercial: Half Up a duas casas para valores não negativos (DE-E07-H02, H04). Nunca o padrão <c>ToEven</c>; nunca valor negativo (falha fechada).</summary>
public static class CommercialRounding
{
    public static decimal HalfUp2(decimal value)
    {
        if (value < 0)
        {
            throw new InvalidOperationException("Invariante comercial violada: o motor nunca arredonda valor negativo.");
        }

        return Math.Round(value, 2, MidpointRounding.AwayFromZero);
    }
}

/// <summary>Formatação e leitura canônica de valores para a API e o histórico: cadeias decimais com ponto, sem separador de milhar, escala fixa (nunca número JSON).</summary>
public static class CommercialDecimal
{
    public static string Money(decimal value) => decimal.Round(value, 2, MidpointRounding.AwayFromZero).ToString("0.00", CultureInfo.InvariantCulture);

    public static string Percent(decimal value) => decimal.Round(value, 4, MidpointRounding.AwayFromZero).ToString("0.0000", CultureInfo.InvariantCulture);

    /// <summary>Intermediário exato no detalhamento: até 10 casas (só exibição; o cálculo usa o valor exato).</summary>
    public static string Exact(decimal value) => decimal.Round(value, 10, MidpointRounding.AwayFromZero).ToString("0.##########", CultureInfo.InvariantCulture);

    /// <summary>Lê um valor monetário: cadeia decimal com no máximo 2 casas (a API nunca aceita número JSON).</summary>
    public static decimal ParseMoney(string? text, string field) => Parse(text, field, 2);

    public static decimal ParsePercent(string? text, string field) => Parse(text, field, 4);

    private static decimal Parse(string? text, string field, int scale)
    {
        var t = text?.Trim();
        if (string.IsNullOrEmpty(t) || !Regex.IsMatch(t, @"^-?\d{1,16}(\.\d{1," + scale + "})?$")
            || !decimal.TryParse(t, NumberStyles.AllowDecimalPoint | NumberStyles.AllowLeadingSign, CultureInfo.InvariantCulture, out var valor))
        {
            throw new CommercialException(CommercialErrors.InvalidAmount, $"Valor inválido em '{field}': informe um número decimal com até {scale} casas (ex.: 1234.50).");
        }

        return valor;
    }
}
