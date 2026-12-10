using IaBimeta.Audit.Contracts;

namespace IaBimeta.Identity.Application;

/// <summary>A política de exibição do motivo na auditoria, sobre o catálogo oficial (<see cref="SensitiveOperation"/>): sem lista paralela.</summary>
public sealed class SensitiveReasonDisclosure : IAuditReasonDisclosure
{
    public string? Describe(string operation, string reason) => SensitiveOperation.IsRecognized(operation, reason) ? SensitiveOperation.Describe(reason) : null;
}
