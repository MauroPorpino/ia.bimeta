namespace IaBimeta.Identity.Domain.Licensing.Pricing;

/// <summary>Os termos de uma condição especial (uma por vez, de qualquer tipo; a negociada não acumula com desconto, DE-E07-H06).</summary>
public abstract record ConditionTerms
{
    private protected ConditionTerms()
    {
    }
}

/// <summary>Desconto percentual <c>d</c> (0,0001 a 100,0000; 4 casas).</summary>
public sealed record PercentDiscountTerms(decimal Percent) : ConditionTerms;

/// <summary>Desconto fixo <c>v</c> (0,01 a 9.999.999.999.999,99; 2 casas).</summary>
public sealed record FixedDiscountTerms(decimal Amount) : ConditionTerms;

/// <summary>Mensalidade negociada <c>m</c> (0,00 a 9.999.999.999.999,99; 2 casas): substitui a tabela; NÃO é desconto.</summary>
public sealed record NegotiatedFeeTerms(decimal Amount) : ConditionTerms;

/// <summary>
/// A composição da mensalidade (§6.4), DISCRIMINADA: uma variante por tipo de condição, cada uma só com os campos que fazem sentido. A negociada não tem campo de desconto: o compilador impede ler "desconto" dela.
/// </summary>
public abstract record MonthlyComposition
{
    private protected MonthlyComposition(decimal monthly) => Monthly = monthly;

    /// <summary>A mensalidade final (2 casas, ≥ 0).</summary>
    public decimal Monthly { get; }

    /// <summary>O valor de referência da tabela (soma exata das parcelas). Na negociada é a "referência"; nos descontos é o "bruto".</summary>
    public abstract decimal TableReference { get; }

    public abstract string Variant { get; }
}

public sealed record TableOnlyComposition(decimal Reference) : MonthlyComposition(Reference)
{
    public override decimal TableReference => Reference;

    public override string Variant => "TableOnly";
}

/// <summary>Desconto percentual (DE-E07-H04): arredonda SÓ a mensalidade final; o desconto apresentado é bruto − líquida (exato).</summary>
public sealed record PercentDiscountComposition(decimal Gross, decimal Percent, decimal MonthlyExact, decimal Discount, decimal FinalMonthly) : MonthlyComposition(FinalMonthly)
{
    public override decimal TableReference => Gross;

    public override string Variant => "PercentDiscount";
}

/// <summary>Desconto fixo (DE-E07-H05): nunca negativo; se o fixo supera o bruto (só alcançável em simulação), mensalidade 0,00 com revisão obrigatória e o fixo contratado intacto.</summary>
public sealed record FixedDiscountComposition(decimal Gross, decimal FixedAmount, decimal Discount, decimal FinalMonthly, bool ReviewRequired) : MonthlyComposition(FinalMonthly)
{
    public override decimal TableReference => Gross;

    public override string Variant => "FixedDiscount";
}

/// <summary>Mensalidade negociada (DE-E07-H06): a mensalidade é a negociada; <see cref="Variation"/> = negociada − referência é só informativa (com sinal) e NUNCA é desconto.</summary>
public sealed record NegotiatedFeeComposition(decimal Reference, decimal Negotiated, decimal Variation, decimal FinalMonthly) : MonthlyComposition(FinalMonthly)
{
    public override decimal TableReference => Reference;

    public override string Variant => "NegotiatedFee";

    public bool AboveTable => Variation > 0;
}

/// <summary>Compõe a mensalidade a partir da referência da tabela e da condição vigente (§6.3 passo 4).</summary>
public static class MonthlyComposer
{
    public static void ValidateTerms(ConditionTerms terms)
    {
        switch (terms)
        {
            case PercentDiscountTerms p when p.Percent < CommercialLimits.MinPercent || p.Percent > CommercialLimits.MaxPercent || decimal.Round(p.Percent, 4) != p.Percent:
                throw new CommercialException(CommercialErrors.InvalidAmount, "Percentual inválido: entre 0,0001 e 100,0000, com até 4 casas.");
            case FixedDiscountTerms f when f.Amount < 0.01m || f.Amount > CommercialLimits.MaxAmount || decimal.Round(f.Amount, 2) != f.Amount:
                throw new CommercialException(CommercialErrors.InvalidAmount, "Desconto fixo inválido: maior que zero, com até 2 casas.");
            case NegotiatedFeeTerms n when n.Amount < 0m || n.Amount > CommercialLimits.MaxAmount || decimal.Round(n.Amount, 2) != n.Amount:
                throw new CommercialException(CommercialErrors.InvalidAmount, "Mensalidade negociada inválida: zero ou mais, com até 2 casas.");
        }
    }

    public static MonthlyComposition Compose(decimal reference, ConditionTerms? terms)
    {
        if (reference < 0 || decimal.Round(reference, 2) != reference)
        {
            throw new InvalidOperationException("Invariante comercial violada: a referência da tabela é exata, não negativa e com 2 casas.");
        }

        if (terms is not null)
        {
            ValidateTerms(terms);
        }

        switch (terms)
        {
            case null:
                return new TableOnlyComposition(reference);

            case PercentDiscountTerms p:
            {
                var exata = reference - (reference * p.Percent / 100m);
                var liquida = CommercialRounding.HalfUp2(exata);
                return new PercentDiscountComposition(reference, p.Percent, exata, reference - liquida, liquida);
            }

            case FixedDiscountTerms f:
            {
                var revisao = f.Amount > reference;
                var liquida = revisao ? 0m : reference - f.Amount;
                return new FixedDiscountComposition(reference, f.Amount, reference - liquida, liquida, revisao);
            }

            case NegotiatedFeeTerms n:
                return new NegotiatedFeeComposition(reference, n.Amount, n.Amount - reference, n.Amount);

            default:
                throw new InvalidOperationException("Tipo de condição desconhecido.");
        }
    }
}
