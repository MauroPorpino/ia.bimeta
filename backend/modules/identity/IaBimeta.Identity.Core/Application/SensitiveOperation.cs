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

    /// <summary>Os códigos permitidos para a operação (a interface espelha esta lista com as descrições).</summary>
    public static IReadOnlyList<string> AllowedCodes(SensitiveKind kind) => Codes[kind];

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
