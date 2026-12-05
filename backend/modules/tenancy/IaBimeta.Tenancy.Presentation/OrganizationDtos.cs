using IaBimeta.Tenancy.Application;

namespace IaBimeta.Tenancy.Presentation;

/// <summary>Corpo da criação e da edição de organização. Não existe campo de tenant: o tenant vem do contexto confiável. País (padrão BR) e fuso (padrão America/Sao_Paulo) são opcionais na criação.</summary>
public sealed record CreateOrganizationRequest(string? Name, string? LegalName = null, string? TradeName = null, string? TaxId = null, string? Country = null, string? TimeZone = null, string? Phone = null, string? Email = null, string? Address = null)
{
    public OrganizationInput ToInput() => new(Name ?? string.Empty, LegalName, TradeName, TaxId, Country, TimeZone, Phone, Email, Address);
}

public sealed record OrganizationResponse(
    Guid Id, string Name, DateTimeOffset CreatedAt, string? LegalName, string? TradeName, string? TaxId, string Country, string TimeZone, string? Phone, string? Email, string? Address,
    bool IsActive, bool IsOperational, DateTimeOffset? StatusChangedAt, IReadOnlyList<string> Warnings)
{
    public static OrganizationResponse From(OrganizationView v) =>
        new(v.Id, v.Name, v.CreatedAt, v.LegalName, v.TradeName, v.TaxId, v.Country, v.TimeZone, v.Phone, v.Email, v.Address, v.IsActive, v.IsOperational, v.StatusChangedAt, v.Warnings ?? []);
}

/// <summary>Corpo da criação e da edição de unidade. Sem campo de tenant nem de organização: a organização vem da rota e é validada. O tipo é opcional.</summary>
public sealed record CreateBusinessUnitRequest(string? Name, string? Kind = null, string? TaxId = null, string? Address = null, string? Phone = null, string? Email = null, string? TimeZone = null);

public sealed record BusinessUnitResponse(
    Guid Id, Guid OrganizationId, string Name, string Kind, DateTimeOffset CreatedAt, string? TaxId, string? Address, string? Phone, string? Email, string? TimeZone, string? EffectiveTimeZone,
    bool IsActive, bool IsOperational, DateTimeOffset? StatusChangedAt, IReadOnlyList<string> Warnings)
{
    public static BusinessUnitResponse From(BusinessUnitView v) =>
        new(v.Id, v.OrganizationId, v.Name, v.Kind.ToString(), v.CreatedAt, v.TaxId, v.Address, v.Phone, v.Email, v.TimeZone, v.EffectiveTimeZone, v.IsActive, v.IsOperational, v.StatusChangedAt, v.Warnings ?? []);
}

/// <summary>Corpo da criação e da edição de setor. Sem campo de tenant nem de organização: a unidade ou a organização vem da rota e é validada.</summary>
public sealed record CreateDepartmentRequest(string? Name, string? Description = null);

public sealed record CoveredStructureResponse(Guid OrganizationId, Guid? BusinessUnitId);

public sealed record DepartmentResponse(
    Guid Id, Guid? BusinessUnitId, string Name, DateTimeOffset CreatedAt, Guid OrganizationId, string? Description, string Coverage, bool IsActive, bool IsOperational, DateTimeOffset? StatusChangedAt,
    IReadOnlyList<CoveredStructureResponse> Covered)
{
    public static DepartmentResponse From(DepartmentView v) =>
        new(v.Id, v.BusinessUnitId, v.Name, v.CreatedAt, v.OrganizationId, v.Description, v.Coverage.ToString(), v.IsActive, v.IsOperational, v.StatusChangedAt,
            (v.Covered ?? []).Select(c => new CoveredStructureResponse(c.OrganizationId, c.BusinessUnitId)).ToList());
}

/// <summary>Abrangência do setor: Own, Selected (com a lista), AllOrganization ou AllTenant.</summary>
public sealed record SetCoverageRequest(string? Mode, IReadOnlyList<CoveredStructureResponse>? Targets);

/// <summary>Ativação ou desativação: exige confirmação e motivo (decisão 08).</summary>
public sealed record SetStatusRequest(bool Active, string? Reason, bool Confirmed);

public sealed record StructureChangeResponse(Guid Id, string Kind, Guid StructureId, string Action, string? Previous, string? Next, string? Reason, Guid? ActorUserId, DateTimeOffset OccurredAt)
{
    public static StructureChangeResponse From(StructureChangeView v) => new(v.Id, v.Kind.ToString(), v.StructureId, v.Action, v.Previous, v.Next, v.Reason, v.ActorUserId, v.OccurredAt);
}
