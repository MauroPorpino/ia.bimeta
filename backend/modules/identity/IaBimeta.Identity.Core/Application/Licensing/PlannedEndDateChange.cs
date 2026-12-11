using IaBimeta.Identity.Domain.Licensing;

namespace IaBimeta.Identity.Application.Licensing;

/// <summary>
/// E072A-04-05 — o que a alteração do contrato faz com o término planejado: <c>keep</c> (ausência de alteração: preserva o que está gravado), <c>set</c> (alteração expressa para <see cref="Value"/>) ou <c>clear</c> (remoção expressa).
/// </summary>
public sealed record PlannedEndDateChange(string Mode, DateOnly? Value)
{
    public static readonly PlannedEndDateChange Keep = new("keep", null);

    /// <summary>
    /// A intenção a partir do pedido: ação explícita (<c>keep</c>, <c>set</c>, <c>clear</c>) ou, sem ação, <c>set</c> quando veio uma data e <c>keep</c> quando não veio (a data omitida NUNCA apaga o término). Combinações
    /// contraditórias (manter ou remover com data; alterar sem data) são recusadas.
    /// </summary>
    public static PlannedEndDateChange From(string? action, DateOnly? date)
    {
        var modo = action?.Trim().ToLowerInvariant();
        return modo switch
        {
            null or "" => date is { } d ? new("set", d) : Keep,
            "keep" when date is null => Keep,
            "clear" when date is null => new("clear", null),
            "set" when date is { } d => new("set", d),
            "keep" or "clear" => throw new CommercialException(CommercialErrors.InvalidInput, "Para manter ou remover o término planejado, não informe data."),
            "set" => throw new CommercialException(CommercialErrors.InvalidInput, "Informe a nova data de término planejado."),
            _ => throw new CommercialException(CommercialErrors.InvalidInput, "Ação do término planejado inválida: use keep, set ou clear."),
        };
    }

    public DateOnly? Apply(DateOnly? current) => Mode switch
    {
        "set" => Value,
        "clear" => null,
        _ => current,
    };
}
