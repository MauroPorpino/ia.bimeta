using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Contracts.Queries;
using IaBimeta.Tenancy.Domain;

namespace IaBimeta.Tenancy.Application;

/// <summary>Implementação da consulta pública à estrutura (setores e abrangência) do tenant do contexto.</summary>
public sealed class StructureDirectory : IStructureDirectory
{
    private readonly IStructureStore _store;
    private readonly IRequestContextAccessor _context;

    public StructureDirectory(IStructureStore store, IRequestContextAccessor context)
    {
        _store = store;
        _context = context;
    }

    public async Task<DepartmentPlacement?> FindDepartmentAsync(Guid departmentId, CancellationToken cancellationToken = default)
    {
        _ = _context.GetRequired();
        var setor = await _store.FindDepartmentAsync(departmentId, cancellationToken);
        return setor is null ? null : new DepartmentPlacement(setor.OrganizationId, setor.BusinessUnitId, setor.IsActive);
    }

    public async Task<bool> DepartmentServesAsync(Guid departmentId, Guid organizationId, Guid? businessUnitId, CancellationToken cancellationToken = default)
    {
        _ = _context.GetRequired();
        var setor = await _store.FindDepartmentAsync(departmentId, cancellationToken);
        if (setor is null)
        {
            return false;
        }

        var cobertas = setor.Coverage == DepartmentCoverageMode.Selected ? await _store.ListCoveragesAsync(departmentId, cancellationToken) : null;
        return setor.ServesContext(organizationId, businessUnitId, cobertas);
    }
}
