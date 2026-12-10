namespace IaBimeta.Audit.Contracts;

/// <summary>
/// Política de EXIBIÇÃO do motivo de um evento de auditoria. Quem conhece o catálogo oficial de motivos (hoje, o Identity) a implementa; a consulta de auditoria só devolve o código de um motivo que alguma política reconheça
/// para aquela operação. Um registro histórico não reconhecido (por exemplo, texto livre anterior à decisão de 05/12/2026) NÃO é devolvido: a consulta informa apenas que o motivo não está disponível para exibição.
/// </summary>
public interface IAuditReasonDisclosure
{
    /// <summary>Se o motivo gravado é um código oficial da operação de auditoria informada, devolve a descrição oficial dele; senão, nulo (e o conteúdo NÃO deve ser exibido).</summary>
    string? Describe(string operation, string reason);
}
