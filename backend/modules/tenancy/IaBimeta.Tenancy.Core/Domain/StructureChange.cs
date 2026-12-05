using IaBimeta.SharedKernel;

namespace IaBimeta.Tenancy.Domain;

/// <summary>
/// Registro imutável de uma mudança administrativa da estrutura (criação, edição, situação, abrangência): quem, quando, o quê e o motivo. Guarda situação anterior e posterior (decisão 08) e a abrangência
/// (decisão 04), que o <c>AuditEntry</c> genérico não comporta. O texto de detalhe não carrega dado pessoal nem segredo.
/// </summary>
public sealed class StructureChange : ITenantOwned
{
    public const int DetailMaxLength = 800;

    private StructureChange(Guid id, TenantId tenantId, StructureKind structureKind, Guid structureId, string action, string? previous, string? next, string? reason, Guid? actorUserId, DateTimeOffset occurredAt)
    {
        Id = id;
        TenantId = tenantId;
        StructureKind = structureKind;
        StructureId = structureId;
        Action = action;
        Previous = previous;
        Next = next;
        Reason = reason;
        ActorUserId = actorUserId;
        OccurredAt = occurredAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public StructureKind StructureKind { get; }

    public Guid StructureId { get; }

    public string Action { get; }

    public string? Previous { get; }

    public string? Next { get; }

    public string? Reason { get; }

    public Guid? ActorUserId { get; }

    public DateTimeOffset OccurredAt { get; }

    public static StructureChange Record(TenantId tenantId, StructureKind kind, Guid structureId, string action, string? previous, string? next, string? reason, Guid? actorUserId, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(tenantId);
        static string? Trunc(string? v) => v is null ? null : (v.Length > DetailMaxLength ? v[..DetailMaxLength] : v);
        return new StructureChange(Guid.CreateVersion7(), tenantId, kind, structureId, action, Trunc(previous), Trunc(next), Trunc(reason), actorUserId, now);
    }
}
