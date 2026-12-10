using IaBimeta.Identity.Domain;

namespace IaBimeta.Identity.Application;

/// <summary>
/// H06-UI-09: a confirmação e o motivo (CÓDIGO predefinido) das operações administrativas sensíveis de usuário, validados NO BACKEND (a interface só ajuda): sem confirmação explícita a operação é recusada (400); onde o motivo é obrigatório, a ausência é recusada (400); código fora da lista é recusado (400). A decisão sobre o que é obrigatório numa operação cujo efeito depende do estado (remover um vínculo que AMPLIA o acesso) é tomada pelo serviço, dentro da trava transacional.
/// </summary>
public sealed record SensitiveInput(bool Confirmed, string? Reason);

/// <summary>As operações sensíveis de usuário que pedem motivo, cada uma com a sua lista fechada de códigos.</summary>
public enum SensitiveKind
{
    Deactivate,
    RoleChange,
    RoleRevoke,
    Permission,
    Sessions,
    LinkRemoval,
}

/// <summary>
/// Decisão do responsável (alternativa B, 05/12/2026): o motivo é um CÓDIGO PREDEFINIDO, pertinente à operação, nunca texto livre (compatível com a política da trilha). A lista é fixa no código (sem módulo administrativo); o backend recusa qualquer
/// código fora dela. As descrições em português ficam na interface; o que se registra na auditoria é o código.
/// </summary>
public static class SensitiveOperation
{
    private static readonly IReadOnlyDictionary<SensitiveKind, string[]> Codes = new Dictionary<SensitiveKind, string[]>
    {
        [SensitiveKind.Deactivate] = ["saiu-da-empresa", "afastamento", "solicitacao-do-usuario", "erro-de-cadastro", "outro"],
        [SensitiveKind.RoleChange] = ["mudanca-de-funcao", "reorganizacao", "correcao-de-cadastro", "outro"],
        [SensitiveKind.RoleRevoke] = ["saiu-da-organizacao", "reorganizacao", "correcao-de-cadastro", "outro"],
        [SensitiveKind.Permission] = ["necessidade-operacional", "reducao-de-acesso", "correcao-de-cadastro", "outro"],
        [SensitiveKind.Sessions] = ["suspeita-de-vazamento", "aparelho-perdido", "troca-de-acesso", "outro"],
        [SensitiveKind.LinkRemoval] = ["reorganizacao", "mudanca-de-funcao", "correcao-de-cadastro", "outro"],
    };

    /// <summary>
    /// A descrição em português de cada código (fonte ÚNICA: a interface a consulta pelo catálogo, não a mantém). Todo código de <see cref="Codes"/> precisa ter descrição (garantido por teste).
    /// </summary>
    private static readonly IReadOnlyDictionary<string, string> Descriptions = new Dictionary<string, string>
    {
        ["saiu-da-empresa"] = "A pessoa saiu da empresa",
        ["afastamento"] = "Afastamento temporário",
        ["solicitacao-do-usuario"] = "Solicitação do próprio usuário",
        ["erro-de-cadastro"] = "Erro de cadastro",
        ["mudanca-de-funcao"] = "Mudança de função",
        ["reorganizacao"] = "Reorganização da equipe",
        ["correcao-de-cadastro"] = "Correção de cadastro",
        ["saiu-da-organizacao"] = "A pessoa saiu da organização",
        ["necessidade-operacional"] = "Necessidade operacional",
        ["reducao-de-acesso"] = "Redução de acesso",
        ["suspeita-de-vazamento"] = "Suspeita de vazamento de acesso",
        ["aparelho-perdido"] = "Aparelho perdido ou roubado",
        ["troca-de-acesso"] = "Troca de acesso",
        ["outro"] = "Outro motivo",
    };

    /// <summary>A operação de auditoria (registro de confirmação) → a operação sensível cujo catálogo de motivos vale para ela.</summary>
    private static readonly IReadOnlyDictionary<string, SensitiveKind> KindsByAuditOperation = new Dictionary<string, SensitiveKind>(StringComparer.Ordinal)
    {
        ["identity.user.deactivate.confirmed"] = SensitiveKind.Deactivate,
        ["identity.user.role.change.confirmed"] = SensitiveKind.RoleChange,
        ["identity.user.role.revoke.confirmed"] = SensitiveKind.RoleRevoke,
        ["identity.user.associate.confirmed"] = SensitiveKind.RoleChange,
        ["identity.user.permission.set.confirmed"] = SensitiveKind.Permission,
        ["identity.user.permission.remove.confirmed"] = SensitiveKind.Permission,
        ["identity.user.permission.reset.confirmed"] = SensitiveKind.Permission,
        ["identity.user.sessions.revoke.confirmed"] = SensitiveKind.Sessions,
        ["identity.structure-link.remove.confirmed"] = SensitiveKind.LinkRemoval,
        ["identity.structure-link.remove-last.confirmed"] = SensitiveKind.LinkRemoval,
    };

    /// <summary>Os códigos permitidos para a operação (o catálogo consultável pela interface é montado a partir desta lista).</summary>
    public static IReadOnlyList<string> AllowedCodes(SensitiveKind kind) => Codes[kind];

    /// <summary>A descrição de um código oficial; nula para código desconhecido (nunca devolve o próprio texto recebido).</summary>
    public static string? Describe(string code) => Descriptions.TryGetValue(code, out var d) ? d : null;

    /// <summary>O catálogo oficial: cada operação sensível com seus códigos e descrições, na ordem de <see cref="Codes"/>. Só metadados fixos; nenhum dado histórico.</summary>
    public static IReadOnlyList<(SensitiveKind Kind, IReadOnlyList<(string Code, string Description)> Reasons)> Catalog() =>
        Enum.GetValues<SensitiveKind>()
            .Select(k => (k, (IReadOnlyList<(string Code, string Description)>)Codes[k].Select(c => (c, Descriptions[c])).ToList()))
            .ToList();

    /// <summary>
    /// Verdadeiro SOMENTE se o registro de auditoria é de uma operação sensível conhecida E o motivo é, byte a byte, um dos códigos oficiais DESTA operação. Qualquer outra coisa (texto antigo, código de outra operação, valor desconhecido) não é reconhecida.
    /// </summary>
    public static bool IsRecognized(string auditOperation, string reason) =>
        KindsByAuditOperation.TryGetValue(auditOperation, out var kind) && Array.Exists(Codes[kind], c => string.Equals(c, reason, StringComparison.Ordinal));

    /// <summary>Exige a confirmação e, se pedido, o motivo; devolve o código validado (ou nulo, quando não obrigatório e não informado).</summary>
    /// <exception cref="IdentityValidationException">Sem confirmação, sem o motivo obrigatório ou com código fora da lista da operação.</exception>
    public static string? Require(bool confirmed, string? reason, SensitiveKind kind, bool reasonRequired)
    {
        if (!confirmed)
        {
            throw new IdentityValidationException("Confirme a operação para continuar.");
        }

        var codigo = reason?.Trim();
        if (string.IsNullOrEmpty(codigo))
        {
            return reasonRequired ? throw new IdentityValidationException("Informe o motivo da operação.") : null;
        }

        return Array.Exists(Codes[kind], c => string.Equals(c, codigo, StringComparison.Ordinal))
            ? codigo
            : throw new IdentityValidationException("Motivo inválido para esta operação: escolha um dos motivos oferecidos.");
    }
}

/// <summary>
/// A CONFIRMAÇÃO de uma operação sensível a registrar na trilha (<paramref name="Operation"/>, por exemplo <c>identity.user.deactivate.confirmed</c>) com o motivo já validado. O serviço a guarda na outbox do Identity DENTRO da mesma transação (e sob a mesma trava)
/// da operação: ou a operação e o registro são confirmados juntos, ou nenhum (a entrega à trilha é depois, pelo Worker). Só o motivo (texto curto) vai ao evento; nada de dado do usuário.
/// </summary>
public sealed record SensitiveAudit(string Operation, string? Reason);
