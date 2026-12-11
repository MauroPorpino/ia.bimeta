using System.Security.Cryptography;
using System.Text;

namespace IaBimeta.Identity.Domain.Licensing.Pricing;

/// <summary>O mês civil comercial (DE-E07-H07): do dia 1 ao último dia (28 a 31). O motor recebe início e fim como parâmetros; a aplicação os deriva daqui.</summary>
public readonly record struct CommercialPeriod(DateOnly Start, DateOnly End)
{
    public int Days => End.DayNumber - Start.DayNumber + 1;

    public static CommercialPeriod MonthOf(DateOnly date)
    {
        var inicio = new DateOnly(date.Year, date.Month, 1);
        return new CommercialPeriod(inicio, inicio.AddMonths(1).AddDays(-1));
    }

    public static bool IsFirstOfMonth(DateOnly date) => date.Day == 1;

    public static DateOnly FirstOfNextMonth(DateOnly date) => new DateOnly(date.Year, date.Month, 1).AddMonths(1);
}

/// <summary>O proporcional de uma ampliação (014.17, DE-E07-H07): <c>A = R((Δ × r) / n)</c>, multiplicando antes de dividir, com o dia da disponibilização INCLUÍDO.</summary>
public sealed record ProrationResult(
    DateOnly AvailabilityDate, decimal PreviousMonthly, decimal NewMonthly, decimal Delta, int RemainingDays, int PeriodDays, decimal Exact, decimal Amount, bool NoIncrease);

public static class ProrationCalculator
{
    public static ProrationResult Compute(decimal previousMonthly, decimal newMonthly, DateOnly availabilityDate, CommercialPeriod period)
    {
        if (availabilityDate < period.Start || availabilityDate > period.End || period.End < period.Start)
        {
            throw new CommercialException(CommercialErrors.InvalidDate, "A data de disponibilização precisa estar dentro do período.");
        }

        var delta = newMonthly - previousMonthly;
        var n = period.Days;
        var r = period.End.DayNumber - availabilityDate.DayNumber + 1;
        if (delta <= 0)
        {
            // 014.17: sem acréscimo não há proporcional nem restituição; o motor nunca arredonda negativo.
            return new ProrationResult(availabilityDate, previousMonthly, newMonthly, delta, r, n, 0m, 0m, NoIncrease: true);
        }

        var exato = delta * r / n;
        return new ProrationResult(availabilityDate, previousMonthly, newMonthly, delta, r, n, exato, CommercialRounding.HalfUp2(exato), NoIncrease: false);
    }
}

/// <summary>
/// Um evento de ampliação: a nova mensalidade passa a valer na data de disponibilização. <see cref="PreviousMonthly"/> (E072A-04-04) é a mensalidade da quantidade ANTERIOR calculada com as condições comerciais do MÊS do evento:
/// assim o proporcional mede só o acréscimo decorrente da quantidade, nunca uma mudança independente de condição entre meses. Nula, vale a nova mensalidade do evento anterior (mesmo mês, mesmas condições).
/// </summary>
public sealed record ExpansionStep(DateOnly AvailabilityDate, decimal NewMonthly, decimal? PreviousMonthly = null);

/// <summary>As ampliações de um mês comercial e o total (soma exata de valores de 2 casas).</summary>
public sealed record MonthProration(CommercialPeriod Period, IReadOnlyList<ProrationResult> Events, decimal Total);

public static class ExpansionCalculator
{
    /// <summary>
    /// Várias ampliações (§6.3 passo 7): ordenadas por data (no mesmo dia, pela ordem informada); cada uma usa a mensalidade imediatamente anterior (ou a <see cref="ExpansionStep.PreviousMonthly"/> informada, recalculada com as condições do mês do evento — E072A-04-04), então cada evento cobra só o próprio acréscimo de quantidade. Um bloco por mês comercial.
    /// </summary>
    public static IReadOnlyList<MonthProration> Compute(decimal initialMonthly, IReadOnlyList<ExpansionStep> steps)
    {
        ArgumentNullException.ThrowIfNull(steps);
        if (steps.Count == 0 || steps.Count > CommercialLimits.MaxExpansionEvents)
        {
            throw new CommercialException(CommercialErrors.TooManyEvents, $"Informe de 1 a {CommercialLimits.MaxExpansionEvents} eventos de ampliação.");
        }

        var ordenados = steps.Select((s, i) => (s, i)).OrderBy(x => x.s.AvailabilityDate).ThenBy(x => x.i).Select(x => x.s).ToList();
        var anterior = initialMonthly;
        var blocos = new List<MonthProration>();
        foreach (var grupo in ordenados.GroupBy(s => CommercialPeriod.MonthOf(s.AvailabilityDate)))
        {
            var eventos = new List<ProrationResult>();
            foreach (var passo in grupo)
            {
                var resultado = ProrationCalculator.Compute(passo.PreviousMonthly ?? anterior, passo.NewMonthly, passo.AvailabilityDate, grupo.Key);
                eventos.Add(resultado);
                anterior = passo.NewMonthly;
            }

            blocos.Add(new MonthProration(grupo.Key, eventos, eventos.Sum(e => e.Amount)));
        }

        return blocos;
    }
}

/// <summary>Hashes canônicos (SHA-256, hexadecimal minúsculo): a composição de uma versão publicada (DE-E07-H14) e a impressão digital de uma simulação (para a 07.2B vincular aceitação).</summary>
public static class CommercialHashing
{
    public static string CompositionHash(string currency, DateOnly effectiveFrom, int minimumQuantity, IReadOnlyList<PriceBand> bands)
    {
        var texto = new StringBuilder("licensing-composition-v1|");
        texto.Append(currency).Append('|').Append(effectiveFrom.ToString("yyyy-MM-dd", System.Globalization.CultureInfo.InvariantCulture)).Append('|').Append(minimumQuantity);
        foreach (var faixa in bands)
        {
            texto.Append('|').Append(faixa.From).Append('-').Append(faixa.To?.ToString(System.Globalization.CultureInfo.InvariantCulture) ?? "*").Append('@').Append(CommercialDecimal.Money(faixa.UnitPrice));
        }

        return Sha256(texto.ToString());
    }

    public static string Fingerprint(string canonicalInputs) => Sha256(CalculationRule.Version + "|" + canonicalInputs);

    private static string Sha256(string texto) => Convert.ToHexStringLower(SHA256.HashData(Encoding.UTF8.GetBytes(texto)));
}
