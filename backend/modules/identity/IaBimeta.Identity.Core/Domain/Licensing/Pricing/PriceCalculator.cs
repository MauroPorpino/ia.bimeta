namespace IaBimeta.Identity.Domain.Licensing.Pricing;

/// <summary>Uma faixa progressiva: de <see cref="From"/> até <see cref="To"/> (inclusive; nulo = sem limite, só na última) ao preço unitário MARGINAL <see cref="UnitPrice"/>.</summary>
public sealed record PriceBand(int From, int? To, decimal UnitPrice);

/// <summary>A parcela de uma faixa no cálculo: quantas licenças caem nela e o subtotal EXATO (n × p).</summary>
public sealed record BandPortion(int Index, int From, int? To, decimal UnitPrice, int Quantity, decimal Subtotal);

/// <summary>O valor de referência da tabela para uma quantidade: soma exata das parcelas marginais (§6.3 passos 1 a 3).</summary>
public sealed record TableComputation(int Quantity, IReadOnlyList<BandPortion> Portions, decimal Reference);

/// <summary>
/// Validação das faixas (DE-E07-H11, H12, H13, H20): ao menos uma; a primeira começa em 1; contíguas, sem lacuna nem sobreposição; só a última pode ser ilimitada; limite final finito ≤ 100.000; preço entre 0,01 e
/// 99.999.999,99 com no máximo 2 casas. Devolve TODOS os problemas, com o índice da faixa.
/// </summary>
public static class PriceBandRules
{
    public static IReadOnlyList<CommercialIssue> Validate(IReadOnlyList<PriceBand> bands)
    {
        ArgumentNullException.ThrowIfNull(bands);
        var problemas = new List<CommercialIssue>();
        if (bands.Count == 0)
        {
            problemas.Add(new CommercialIssue(CommercialErrors.BandsEmpty, "Informe ao menos uma faixa."));
            return problemas;
        }

        if (bands.Count > 1000)
        {
            problemas.Add(new CommercialIssue(CommercialErrors.BandsInvalidRange, "Número de faixas acima do limite técnico (1000)."));
            return problemas;
        }

        for (var i = 0; i < bands.Count; i++)
        {
            var faixa = bands[i];
            if (i == 0 && faixa.From != 1)
            {
                problemas.Add(new CommercialIssue(CommercialErrors.BandsMustStartAtOne, "A primeira faixa precisa começar em 1 licença.", i));
            }

            if (i > 0 && bands[i - 1].To is { } anterior)
            {
                if (faixa.From > anterior + 1)
                {
                    problemas.Add(new CommercialIssue(CommercialErrors.BandsGap, $"Há uma lacuna entre {anterior} e {faixa.From}: a faixa precisa começar em {anterior + 1}.", i));
                }
                else if (faixa.From <= anterior)
                {
                    problemas.Add(new CommercialIssue(CommercialErrors.BandsOverlap, $"A faixa sobrepõe a anterior: precisa começar em {anterior + 1}.", i));
                }
            }

            if (faixa.To is null && i < bands.Count - 1)
            {
                problemas.Add(new CommercialIssue(CommercialErrors.OnlyLastBandUnbounded, "Só a última faixa pode ficar sem limite.", i));
            }

            if (faixa.From < CommercialLimits.MinQuantity || faixa.From > CommercialLimits.MaxQuantity
                || (faixa.To is { } ate && (ate < faixa.From || ate > CommercialLimits.MaxQuantity)))
            {
                problemas.Add(new CommercialIssue(CommercialErrors.BandsInvalidRange, $"Limites inválidos: o fim deve ser maior ou igual ao início e no máximo {CommercialLimits.MaxQuantity}.", i));
            }

            if (faixa.UnitPrice < CommercialLimits.MinUnitPrice || faixa.UnitPrice > CommercialLimits.MaxUnitPrice || decimal.Round(faixa.UnitPrice, 2) != faixa.UnitPrice)
            {
                problemas.Add(new CommercialIssue(CommercialErrors.InvalidAmount, "Preço unitário inválido: entre 0,01 e 99.999.999,99, com até 2 casas (preço zero não é permitido).", i));
            }
        }

        return problemas;
    }

    public static void EnsureValid(IReadOnlyList<PriceBand> bands)
    {
        var problemas = Validate(bands);
        if (problemas.Count > 0)
        {
            throw new CommercialException(problemas[0].Code, "As faixas da tabela são inválidas.", CommercialFailureKind.Validation, problemas);
        }
    }
}

/// <summary>O cálculo das parcelas marginais (§6.3 passos 1 a 3). Puro: sem banco e sem relógio. Exato: nenhum arredondamento aqui.</summary>
public static class PriceCalculator
{
    public static TableComputation Compute(IReadOnlyList<PriceBand> bands, int quantity)
    {
        PriceBandRules.EnsureValid(bands);
        if (quantity < CommercialLimits.MinQuantity || quantity > CommercialLimits.MaxQuantity)
        {
            throw new CommercialException(CommercialErrors.QuantityOutOfRange, $"A quantidade de licenças deve estar entre {CommercialLimits.MinQuantity} e {CommercialLimits.MaxQuantity}.");
        }

        if (bands[^1].To is { } teto && quantity > teto)
        {
            // DE-E07-H12: sem cotação nem contratação acima da última faixa limitada; nunca se extrapola o preço da última.
            throw new CommercialException(CommercialErrors.QuantityAboveTable, $"A quantidade ({quantity}) está acima da última faixa da tabela ({teto}).");
        }

        var parcelas = new List<BandPortion>(bands.Count);
        var referencia = 0m;
        for (var i = 0; i < bands.Count; i++)
        {
            var faixa = bands[i];
            var limite = faixa.To is { } ate ? Math.Min(quantity, ate) : quantity;
            var n = Math.Max(0, limite - faixa.From + 1);
            var subtotal = n * faixa.UnitPrice;
            parcelas.Add(new BandPortion(i, faixa.From, faixa.To, faixa.UnitPrice, n, subtotal));
            referencia += subtotal;
        }

        return new TableComputation(quantity, parcelas, referencia);
    }
}
