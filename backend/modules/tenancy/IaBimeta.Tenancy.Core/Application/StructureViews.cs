using IaBimeta.Tenancy.Domain;

namespace IaBimeta.Tenancy.Application;

/// <summary>Unidade. <see cref="EffectiveTimeZone"/> é o fuso próprio ou, se não há, o da organização.</summary>
public sealed record BusinessUnitView(
    Guid Id,
    Guid OrganizationId,
    string Name,
    BusinessUnitKind Kind,
    DateTimeOffset CreatedAt,
    string? TaxId = null,
    string? Address = null,
    string? Phone = null,
    string? Email = null,
    string? TimeZone = null,
    string? EffectiveTimeZone = null,
    bool IsActive = true,
    bool IsOperational = true,
    DateTimeOffset? StatusChangedAt = null,
    IReadOnlyList<string>? Warnings = null)
{
    internal static BusinessUnitView From(BusinessUnit unit, Organization? organization = null) =>
        new(
            unit.Id, unit.OrganizationId, unit.Name, unit.Kind, unit.CreatedAt, unit.TaxId, unit.Address, unit.Phone, unit.Email, unit.TimeZone, unit.TimeZone ?? organization?.TimeZone,
            unit.IsActive, unit.IsActive && (organization?.IsActive ?? true), unit.StatusChangedAt);
}

/// <summary>Setor. <see cref="BusinessUnitId"/> nulo = setor direto na organização. <see cref="Coverage"/> é a abrangência; as estruturas atendidas (modo Selected) vêm em <see cref="Covered"/>.</summary>
public sealed record DepartmentView(
    Guid Id,
    Guid? BusinessUnitId,
    string Name,
    DateTimeOffset CreatedAt,
    Guid OrganizationId = default,
    string? Description = null,
    DepartmentCoverageMode Coverage = DepartmentCoverageMode.Own,
    bool IsActive = true,
    bool IsOperational = true,
    DateTimeOffset? StatusChangedAt = null,
    IReadOnlyList<CoveredStructureView>? Covered = null)
{
    internal static DepartmentView From(Department department, bool operational = true, IReadOnlyList<CoveredStructureView>? covered = null) =>
        new(
            department.Id, department.BusinessUnitId, department.Name, department.CreatedAt, department.OrganizationId, department.Description, department.Coverage, department.IsActive,
            department.IsActive && operational, department.StatusChangedAt, covered);
}

/// <summary>Uma estrutura atendida por um setor: a organização inteira (<c>BusinessUnitId</c> nulo) ou uma unidade dela.</summary>
public sealed record CoveredStructureView(Guid OrganizationId, Guid? BusinessUnitId);

/// <summary>Uma mudança administrativa registrada (situação, abrangência, dados).</summary>
public sealed record StructureChangeView(Guid Id, StructureKind Kind, Guid StructureId, string Action, string? Previous, string? Next, string? Reason, Guid? ActorUserId, DateTimeOffset OccurredAt)
{
    internal static StructureChangeView From(StructureChange change) =>
        new(change.Id, change.StructureKind, change.StructureId, change.Action, change.Previous, change.Next, change.Reason, change.ActorUserId, change.OccurredAt);
}
