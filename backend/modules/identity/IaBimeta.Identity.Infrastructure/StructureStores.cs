using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.Identity.Infrastructure.Configurations;
using IaBimeta.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace IaBimeta.Identity.Infrastructure;

internal sealed class StructureLinkStore : IStructureLinkStore, IStructureLinkReader
{
    private readonly IdentityDbContext _db;

    public StructureLinkStore(IdentityDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<UserStructureLink>> ListByUserAsync(Guid userId, CancellationToken cancellationToken) =>
        await _db.StructureLinks.AsNoTracking().Where(l => l.UserId == userId).OrderBy(l => l.CreatedAt).ToListAsync(cancellationToken);

    public Task<UserStructureLink?> FindAsync(Guid userId, Guid linkId, CancellationToken cancellationToken) =>
        _db.StructureLinks.FirstOrDefaultAsync(l => l.UserId == userId && l.Id == linkId, cancellationToken);

    public Task<UserStructureLink?> FindExactAsync(Guid userId, Guid organizationId, Guid? businessUnitId, Guid? departmentId, CancellationToken cancellationToken) =>
        _db.StructureLinks.AsNoTracking().FirstOrDefaultAsync(
            l => l.UserId == userId && l.OrganizationId == organizationId && l.BusinessUnitId == businessUnitId && l.DepartmentId == departmentId, cancellationToken);

    public async Task AddAsync(UserStructureLink link, CancellationToken cancellationToken)
    {
        _db.StructureLinks.Add(link);
        await _db.SaveChangesAsync(cancellationToken);
    }

    public async Task RemoveAsync(UserStructureLink link, CancellationToken cancellationToken)
    {
        _db.StructureLinks.Remove(link);
        await _db.SaveChangesAsync(cancellationToken);
    }

    // Leitura da autenticação: tenant EXPLÍCITO, sem depender do contexto ambiente (a sessão acabou de ser validada).
    async Task<IReadOnlyList<StructureLink>> IStructureLinkReader.ListAsync(TenantId tenantId, Guid userId, CancellationToken cancellationToken) =>
        await _db.StructureLinks.IgnoreQueryFilters().AsNoTracking()
            .Where(l => l.TenantId == tenantId && l.UserId == userId)
            .Select(l => new StructureLink(l.OrganizationId, l.BusinessUnitId, l.DepartmentId))
            .ToListAsync(cancellationToken);
}

internal sealed class StructureMappingStore : IStructureMappingStore
{
    private readonly IdentityDbContext _db;

    public StructureMappingStore(IdentityDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<StructureMapping>> ListAsync(Guid connectionId, MappedStructureKind? kind, string? search, CancellationToken cancellationToken)
    {
        var consulta = _db.StructureMappings.AsNoTracking().Where(m => m.ConnectionId == connectionId);
        if (kind is { } tipo)
        {
            consulta = consulta.Where(m => m.Kind == tipo);
        }

        if (!string.IsNullOrWhiteSpace(search))
        {
            var termo = "%" + search.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
            consulta = consulta.Where(m => EF.Functions.ILike(m.ExternalCode, termo));
        }

        return await consulta.OrderBy(m => m.Kind).ThenBy(m => m.ExternalCode).ToListAsync(cancellationToken);
    }

    public Task<StructureMapping?> FindAsync(Guid connectionId, Guid mappingId, CancellationToken cancellationToken) =>
        _db.StructureMappings.FirstOrDefaultAsync(m => m.ConnectionId == connectionId && m.Id == mappingId, cancellationToken);

    public Task<StructureMapping?> FindByCodeAsync(Guid connectionId, MappedStructureKind kind, string externalCode, CancellationToken cancellationToken) =>
        _db.StructureMappings.AsNoTracking().FirstOrDefaultAsync(m => m.ConnectionId == connectionId && m.Kind == kind && m.ExternalCode == externalCode, cancellationToken);

    public async Task AddAsync(StructureMapping mapping, CancellationToken cancellationToken)
    {
        _db.StructureMappings.Add(mapping);
        await SaveAsync(cancellationToken);
    }

    public Task SaveChangesAsync(CancellationToken cancellationToken) => SaveAsync(cancellationToken);

    private async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (IsUnique(ex, StructureMappingConfiguration.UniqueCodeIndex))
        {
            throw new StructureMappingConflictException("Este código externo já está mapeado nesta conexão para o mesmo tipo de estrutura.");
        }
        catch (DbUpdateException ex) when (IsUnique(ex, StructureMappingConfiguration.UniqueTargetIndex))
        {
            throw new StructureMappingConflictException("Esta estrutura já tem um código externo nesta conexão.");
        }
    }

    private static bool IsUnique(DbUpdateException ex, string index) =>
        ex.InnerException is Npgsql.PostgresException { SqlState: "23505" } pg && string.Equals(pg.ConstraintName, index, StringComparison.Ordinal);
}
