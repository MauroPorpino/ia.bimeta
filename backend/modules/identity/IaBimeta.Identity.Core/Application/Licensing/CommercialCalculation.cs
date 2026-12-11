using System.Text.Json;
using IaBimeta.Identity.Domain.Licensing;
using IaBimeta.Identity.Domain.Licensing.Pricing;

namespace IaBimeta.Identity.Application.Licensing;

/// <summary>O resultado completo de um cálculo: a visão (cadeias decimais), os sinais e a composição de domínio.</summary>
public sealed record CommercialResult(CalculationView View, IReadOnlyList<CommercialSignal> Signals, MonthlyComposition Composition, TableComputation Table);

/// <summary>
/// O ÚNICO caminho de cálculo da aplicação: prévia do B1, instantâneo do histórico do B2 e simulações do B3 chamam esta função com os mesmos insumos, então os resultados são idênticos (TC-2A-46). O frontend não calcula.
/// </summary>
public static class CommercialCalculation
{
    public static readonly JsonSerializerOptions SnapshotJson = new(JsonSerializerDefaults.Web);

    public static CommercialResult Calculate(IReadOnlyList<PriceBand> bands, int quantity, ConditionTerms? terms, string currency, int minimumQuantity)
    {
        var tabela = PriceCalculator.Compute(bands, quantity);
        var composicao = MonthlyComposer.Compose(tabela.Reference, terms);
        return new CommercialResult(CommercialViewMapping.ToView(tabela, composicao, currency), CommercialViewMapping.Signals(composicao, quantity, minimumQuantity), composicao, tabela);
    }

    /// <summary>Lê os termos de uma condição a partir da API (tipo + valor em cadeia decimal).</summary>
    public static ConditionTerms ParseTerms(string? kind, string? value)
    {
        ConditionTerms termos = (kind ?? string.Empty).Trim() switch
        {
            "PercentDiscount" => new PercentDiscountTerms(CommercialDecimal.ParsePercent(value, "percentual")),
            "FixedDiscount" => new FixedDiscountTerms(CommercialDecimal.ParseMoney(value, "desconto fixo")),
            "NegotiatedFee" => new NegotiatedFeeTerms(CommercialDecimal.ParseMoney(value, "mensalidade negociada")),
            _ => throw new CommercialException(CommercialErrors.InvalidInput, "Tipo de condição inválido: PercentDiscount, FixedDiscount ou NegotiatedFee."),
        };
        MonthlyComposer.ValidateTerms(termos);
        return termos;
    }
}
