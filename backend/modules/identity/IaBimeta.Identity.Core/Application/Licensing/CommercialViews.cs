using System.Text.Json.Serialization;
using IaBimeta.Identity.Domain.Licensing;
using IaBimeta.Identity.Domain.Licensing.Pricing;

namespace IaBimeta.Identity.Application.Licensing;

// Todas as grandezas monetárias e percentuais saem como CADEIAS decimais canônicas ("2075.00", "12.5000", "-640.00"): nunca número JSON e nunca recalculadas no frontend (plano §6.1, ajuste técnico 1).

public sealed record CommercialSignal(string Code, string Message);

public sealed record BandView(int Index, int From, int? To, string UnitPrice);

public sealed record BandPortionView(int Index, int From, int? To, string UnitPrice, int Quantity, string Subtotal);

/// <summary>A composição DISCRIMINADA (§6.4): cada variante é um tipo próprio, serializado pelo tipo real; a negociada não tem campo de desconto.</summary>
[JsonDerivedType(typeof(TableOnlyCompositionView))]
[JsonDerivedType(typeof(PercentDiscountCompositionView))]
[JsonDerivedType(typeof(FixedDiscountCompositionView))]
[JsonDerivedType(typeof(NegotiatedFeeCompositionView))]
public abstract record CompositionView(string Variant, string Monthly);

public sealed record TableOnlyCompositionView(string Reference, string Monthly) : CompositionView("TableOnly", Monthly);

public sealed record PercentDiscountCompositionView(string Gross, string Percent, string MonthlyExact, string Discount, string Monthly) : CompositionView("PercentDiscount", Monthly);

public sealed record FixedDiscountCompositionView(string Gross, string FixedAmount, string Discount, string Monthly, bool ReviewRequired) : CompositionView("FixedDiscount", Monthly);

/// <summary><see cref="Variation"/> com sinal (negociada − referência); <see cref="Direction"/> = above, below ou equal. Nunca "desconto negativo".</summary>
public sealed record NegotiatedFeeCompositionView(string Reference, string Negotiated, string Variation, string Direction, string Monthly) : CompositionView("NegotiatedFee", Monthly);

public sealed record CalculationView(int Quantity, string Currency, IReadOnlyList<BandPortionView> Portions, string TableReference, CompositionView Composition, string CalculationRuleVersion);

public sealed record PriceTableSummaryView(Guid Id, string Name, string? Description, string Currency, bool IsDefault, string Status, int Revision, int VersionCount, Guid? CurrentVersionId, int? CurrentVersionNumber, DateTimeOffset UpdatedAt);

public sealed record PriceVersionView(
    Guid Id, Guid TableId, int VersionNumber, string Status, DateOnly EffectiveFrom, int MinimumQuantity, string? CompositionHash, DateTimeOffset? PublishedAt, Guid? PublishedByUserId, int Revision, IReadOnlyList<BandView> Bands, bool IsCurrent);

public sealed record PriceTableDetailView(PriceTableSummaryView Table, IReadOnlyList<PriceVersionView> Versions, DateOnly CommercialToday, string CommercialTimeZone);

public sealed record BandValidationView(bool Valid, IReadOnlyList<CommercialIssue> Issues, CalculationView? Preview);

public sealed record CompositionIntegrityView(Guid VersionId, string StoredHash, string RecalculatedHash, bool Matches);

public sealed record ReasonView(string Code, string Description);

public sealed record ReasonGroupView(string Operation, IReadOnlyList<ReasonView> Reasons);

internal static class CommercialViewMapping
{
    public static CompositionView ToView(MonthlyComposition composicao) => composicao switch
    {
        TableOnlyComposition t => new TableOnlyCompositionView(CommercialDecimal.Money(t.Reference), CommercialDecimal.Money(t.Monthly)),
        PercentDiscountComposition p => new PercentDiscountCompositionView(
            CommercialDecimal.Money(p.Gross), CommercialDecimal.Percent(p.Percent), CommercialDecimal.Exact(p.MonthlyExact), CommercialDecimal.Money(p.Discount), CommercialDecimal.Money(p.Monthly)),
        FixedDiscountComposition f => new FixedDiscountCompositionView(
            CommercialDecimal.Money(f.Gross), CommercialDecimal.Money(f.FixedAmount), CommercialDecimal.Money(f.Discount), CommercialDecimal.Money(f.Monthly), f.ReviewRequired),
        NegotiatedFeeComposition n => new NegotiatedFeeCompositionView(
            CommercialDecimal.Money(n.Reference), CommercialDecimal.Money(n.Negotiated), CommercialDecimal.Money(n.Variation), n.Variation > 0 ? "above" : n.Variation < 0 ? "below" : "equal", CommercialDecimal.Money(n.Monthly)),
        _ => throw new InvalidOperationException("Composição desconhecida."),
    };

    public static CalculationView ToView(TableComputation tabela, MonthlyComposition composicao, string currency) =>
        new(
            tabela.Quantity,
            currency,
            tabela.Portions.Select(p => new BandPortionView(p.Index, p.From, p.To, CommercialDecimal.Money(p.UnitPrice), p.Quantity, CommercialDecimal.Money(p.Subtotal))).ToList(),
            CommercialDecimal.Money(tabela.Reference),
            ToView(composicao),
            CalculationRule.Version);

    public static IReadOnlyList<CommercialSignal> Signals(MonthlyComposition composicao, int quantity, int minimumQuantity)
    {
        var sinais = new List<CommercialSignal>();
        if (composicao is FixedDiscountComposition { ReviewRequired: true })
        {
            sinais.Add(new CommercialSignal(CommercialErrors.ReviewRequiredFixedDiscount, "O desconto fixo supera o valor bruto: mensalidade apresentada como 0,00 e revisão comercial obrigatória (o desconto contratado não muda)."));
        }

        if (composicao is NegotiatedFeeComposition { AboveTable: true })
        {
            sinais.Add(new CommercialSignal("commercial.negotiated-above-table", "A mensalidade negociada está acima da referência da tabela (informativo)."));
        }

        if (quantity < minimumQuantity)
        {
            sinais.Add(new CommercialSignal("commercial.below-contract-minimum", $"A quantidade está abaixo do mínimo contratual da versão ({minimumQuantity}). Informativo na 07.2A: nenhum efeito."));
        }

        return sinais;
    }

    public static BandView ToView(PriceBandRow faixa) => new(faixa.Ordinal, faixa.FromQuantity, faixa.ToQuantity, CommercialDecimal.Money(faixa.UnitPrice));
}
