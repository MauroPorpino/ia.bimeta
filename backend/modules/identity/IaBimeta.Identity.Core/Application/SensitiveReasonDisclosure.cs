using IaBimeta.Audit.Contracts;
using IaBimeta.Identity.Application.Licensing;

namespace IaBimeta.Identity.Application;

/// <summary>A descrição de um motivo registrado na trilha: só códigos OFICIAIS da operação (sensíveis de usuário ou comerciais, Etapa 07.2A); qualquer outro texto não é descrito.</summary>
public sealed class SensitiveReasonDisclosure : IAuditReasonDisclosure
{
    public string? Describe(string operation, string reason) =>
        SensitiveOperation.IsRecognized(operation, reason) ? SensitiveOperation.Describe(reason)
        : CommercialReasons.IsRecognized(operation, reason) ? CommercialReasons.Describe(reason)
        : null;
}
