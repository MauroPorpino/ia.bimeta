namespace IaBimeta.Identity.Application.Licensing;

/// <summary>
/// DE-E07-H08 e H23: o fuso comercial ÚNICO da plataforma, numa chave de configuração de implantação (<c>Licensing:CommercialTimeZone</c>), padrão <c>America/Sao_Paulo</c>. Sem interface de alteração nesta etapa. Os fusos
/// operacionais de organizações e filas não são lidos nem alterados.
/// </summary>
public sealed class CommercialTimeZoneOptions
{
    public const string Section = "Licensing";

    public const string Key = "CommercialTimeZone";

    public const string DefaultTimeZone = "America/Sao_Paulo";

    public string CommercialTimeZone { get; set; } = DefaultTimeZone;
}

/// <summary>
/// A data comercial (data civil no fuso comercial) e o fuso usado. Valida a configuração na construção: o identificador precisa ser IANA e existir no sistema; id do Windows ou inexistente FALHA FECHADO (a plataforma não sobe com fuso
/// comercial inválido). Instantes continuam em UTC; o histórico grava o fuso e as datas já resolvidas, então mudar a configuração depois não altera datas gravadas.
/// </summary>
public sealed class CommercialClock
{
    private readonly TimeProvider _clock;
    private readonly TimeZoneInfo _zone;

    public CommercialClock(TimeProvider clock, CommercialTimeZoneOptions options)
    {
        ArgumentNullException.ThrowIfNull(clock);
        ArgumentNullException.ThrowIfNull(options);
        _clock = clock;
        _zone = Resolve(options.CommercialTimeZone);
        TimeZoneId = options.CommercialTimeZone.Trim();
    }

    public string TimeZoneId { get; }

    /// <summary>Resolve e valida o identificador IANA do fuso comercial.</summary>
    /// <exception cref="InvalidOperationException">Identificador vazio, não IANA (por exemplo, um id do Windows) ou inexistente.</exception>
    public static TimeZoneInfo Resolve(string? timeZoneId)
    {
        var id = timeZoneId?.Trim();
        if (string.IsNullOrEmpty(id) || !id.Contains('/', StringComparison.Ordinal) && !string.Equals(id, "UTC", StringComparison.Ordinal))
        {
            throw new InvalidOperationException($"{CommercialTimeZoneOptions.Section}:{CommercialTimeZoneOptions.Key} precisa ser um identificador de fuso IANA (por exemplo, {CommercialTimeZoneOptions.DefaultTimeZone}).");
        }

        TimeZoneInfo fuso;
        try
        {
            fuso = TimeZoneInfo.FindSystemTimeZoneById(id);
        }
        catch (Exception ex) when (ex is TimeZoneNotFoundException or InvalidTimeZoneException)
        {
            throw new InvalidOperationException($"{CommercialTimeZoneOptions.Section}:{CommercialTimeZoneOptions.Key}: o fuso '{id}' não existe neste sistema.", ex);
        }

        if (!fuso.HasIanaId && !TimeZoneInfo.TryConvertIanaIdToWindowsId(id, out _))
        {
            throw new InvalidOperationException($"{CommercialTimeZoneOptions.Section}:{CommercialTimeZoneOptions.Key}: '{id}' não é um identificador IANA.");
        }

        return fuso;
    }

    public DateTimeOffset UtcNow => _clock.GetUtcNow();

    public DateOnly Today() => ToCommercialDate(_clock.GetUtcNow());

    public DateOnly ToCommercialDate(DateTimeOffset instant) => DateOnly.FromDateTime(TimeZoneInfo.ConvertTime(instant, _zone).DateTime);
}
