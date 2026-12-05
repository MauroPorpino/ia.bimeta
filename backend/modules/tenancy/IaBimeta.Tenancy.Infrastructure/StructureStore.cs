using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Application;
using IaBimeta.Tenancy.Domain;
using IaBimeta.Tenancy.Infrastructure.Configurations;
using Microsoft.EntityFrameworkCore;

namespace IaBimeta.Tenancy.Infrastructure;

internal sealed class StructureStore : IStructureStore
{
    private readonly TenancyDbContext _db;

    public StructureStore(TenancyDbContext db)
    {
        _db = db;
    }

    public Task<Organization?> FindOrganizationAsync(Guid id, CancellationToken cancellationToken) =>
        _db.Organizations.FirstOrDefaultAsync(o => o.Id == id, cancellationToken);

    public Task<BusinessUnit?> FindUnitAsync(Guid id, CancellationToken cancellationToken) =>
        _db.BusinessUnits.FirstOrDefaultAsync(u => u.Id == id, cancellationToken);

    public Task<Department?> FindDepartmentAsync(Guid id, CancellationToken cancellationToken) =>
        _db.Departments.FirstOrDefaultAsync(d => d.Id == id, cancellationToken);

    public async Task<IReadOnlyList<Organization>> ListOrganizationsAsync(StructureFilter filter, CancellationToken cancellationToken)
    {
        var consulta = _db.Organizations.AsNoTracking().AsQueryable();
        if (filter.IsActive is { } ativo)
        {
            consulta = consulta.Where(o => o.IsActive == ativo);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var termo = Like(filter.Search);
            consulta = consulta.Where(o => EF.Functions.ILike(o.Name, termo) || (o.TradeName != null && EF.Functions.ILike(o.TradeName, termo)) || (o.LegalName != null && EF.Functions.ILike(o.LegalName, termo)) || (o.TaxId != null && EF.Functions.ILike(o.TaxId, termo)));
        }

        return await consulta.OrderBy(o => o.Name).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<BusinessUnit>> ListUnitsAsync(Guid? organizationId, StructureFilter filter, CancellationToken cancellationToken)
    {
        var consulta = _db.BusinessUnits.AsNoTracking().AsQueryable();
        if (organizationId is { } org)
        {
            consulta = consulta.Where(u => u.OrganizationId == org);
        }

        if (filter.IsActive is { } ativo)
        {
            consulta = consulta.Where(u => u.IsActive == ativo);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var termo = Like(filter.Search);
            consulta = consulta.Where(u => EF.Functions.ILike(u.Name, termo) || (u.TaxId != null && EF.Functions.ILike(u.TaxId, termo)));
        }

        return await consulta.OrderBy(u => u.Name).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<Department>> ListDepartmentsAsync(Guid? organizationId, Guid? businessUnitId, bool onlyWithoutUnit, StructureFilter filter, CancellationToken cancellationToken)
    {
        var consulta = _db.Departments.AsNoTracking().AsQueryable();
        if (organizationId is { } org)
        {
            consulta = consulta.Where(d => d.OrganizationId == org);
        }

        if (businessUnitId is { } unidade)
        {
            consulta = consulta.Where(d => d.BusinessUnitId == unidade);
        }

        if (onlyWithoutUnit)
        {
            consulta = consulta.Where(d => d.BusinessUnitId == null);
        }

        if (filter.IsActive is { } ativo)
        {
            consulta = consulta.Where(d => d.IsActive == ativo);
        }

        if (!string.IsNullOrWhiteSpace(filter.Search))
        {
            var termo = Like(filter.Search);
            consulta = consulta.Where(d => EF.Functions.ILike(d.Name, termo));
        }

        return await consulta.OrderBy(d => d.Name).ToListAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<DepartmentCoverage>> ListCoveragesAsync(Guid departmentId, CancellationToken cancellationToken) =>
        await _db.DepartmentCoverages.AsNoTracking().Where(c => c.DepartmentId == departmentId).ToListAsync(cancellationToken);

    public Task<int> CountActiveOrganizationsAsync(CancellationToken cancellationToken) =>
        _db.Organizations.CountAsync(o => o.IsActive, cancellationToken);

    public async Task<IReadOnlyList<TaxIdMatch>> FindByTaxIdAsync(string taxId, StructureKind? exceptKind, Guid? exceptId, CancellationToken cancellationToken)
    {
        var achados = new List<TaxIdMatch>();
        var organizacoes = await _db.Organizations.AsNoTracking().Where(o => o.TaxId == taxId).Select(o => new { o.Id, o.Name }).ToListAsync(cancellationToken);
        achados.AddRange(organizacoes.Where(o => !(exceptKind == StructureKind.Organization && exceptId == o.Id)).Select(o => new TaxIdMatch(StructureKind.Organization, o.Id, o.Name, o.Id)));
        var unidades = await _db.BusinessUnits.AsNoTracking().Where(u => u.TaxId == taxId).Select(u => new { u.Id, u.Name, u.OrganizationId, u.Kind }).ToListAsync(cancellationToken);
        achados.AddRange(unidades.Where(u => !(exceptKind == StructureKind.BusinessUnit && exceptId == u.Id)).Select(u => new TaxIdMatch(StructureKind.BusinessUnit, u.Id, u.Name, u.OrganizationId, u.Kind == BusinessUnitKind.Headquarters)));
        return achados;
    }

    public async Task<IReadOnlyList<StructureChange>> ListChangesAsync(StructureKind kind, Guid structureId, int take, CancellationToken cancellationToken) =>
        await _db.StructureChanges.AsNoTracking()
            .Where(c => c.StructureKind == kind && c.StructureId == structureId)
            .OrderByDescending(c => c.OccurredAt)
            .Take(Math.Clamp(take, 1, 200))
            .ToListAsync(cancellationToken);

    public async Task<StructureChain> LoadChainAsync(TenantId tenantId, Guid organizationId, Guid? businessUnitId, Guid? departmentId, CancellationToken cancellationToken)
    {
        // Sem rastreamento e com o tenant EXPLÍCITO (o gate roda também em processamento sem usuário; nunca confia no tenant ambiente).
        var organizacao = await _db.Organizations.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(o => o.TenantId == tenantId && o.Id == organizationId, cancellationToken);
        BusinessUnit? unidade = null;
        if (businessUnitId is { } uid)
        {
            unidade = await _db.BusinessUnits.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(u => u.TenantId == tenantId && u.Id == uid, cancellationToken);
        }

        Department? setor = null;
        Organization? orgDoSetor = null;
        BusinessUnit? unidadeDoSetor = null;
        if (departmentId is { } did)
        {
            setor = await _db.Departments.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(d => d.TenantId == tenantId && d.Id == did, cancellationToken);
            if (setor is not null)
            {
                orgDoSetor = setor.OrganizationId == organizationId
                    ? organizacao
                    : await _db.Organizations.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(o => o.TenantId == tenantId && o.Id == setor.OrganizationId, cancellationToken);
                if (setor.BusinessUnitId is { } sid)
                {
                    unidadeDoSetor = unidade is not null && unidade.Id == sid
                        ? unidade
                        : await _db.BusinessUnits.IgnoreQueryFilters().AsNoTracking().FirstOrDefaultAsync(u => u.TenantId == tenantId && u.Id == sid, cancellationToken);
                }
            }
        }

        // R4-02: as abrangências Selected valem para TODOS os contextos, inclusive o da organização responsável (propriedade não é abrangência); tenant explícito, como o resto da cadeia.
        IReadOnlyList<DepartmentCoverage>? abrangencias = null;
        if (setor is not null && setor.Coverage == DepartmentCoverageMode.Selected)
        {
            abrangencias = await _db.DepartmentCoverages.IgnoreQueryFilters().AsNoTracking().Where(c => c.TenantId == tenantId && c.DepartmentId == setor.Id).ToListAsync(cancellationToken);
        }

        // R4-05: o corte de atendimento do CONTEXTO consultado (organização e unidade exatas); sem linha, atendido desde sempre.
        DateTimeOffset? desde = null;
        if (setor is not null)
        {
            desde = await _db.DepartmentServiceEpochs.IgnoreQueryFilters().AsNoTracking()
                .Where(e => e.TenantId == tenantId && e.DepartmentId == setor.Id && e.OrganizationId == organizationId && e.BusinessUnitId == businessUnitId)
                .Select(e => (DateTimeOffset?)e.ServedSince)
                .FirstOrDefaultAsync(cancellationToken);
        }

        return new StructureChain(organizacao, unidade, setor, orgDoSetor, unidadeDoSetor, abrangencias, desde);
    }

    public async Task<IReadOnlyList<DepartmentServiceEpoch>> ListServiceEpochsAsync(Guid departmentId, CancellationToken cancellationToken) =>
        await _db.DepartmentServiceEpochs.AsNoTracking().Where(e => e.DepartmentId == departmentId).ToListAsync(cancellationToken);

    public async Task ReplaceServiceEpochsAsync(Guid departmentId, IReadOnlyList<DepartmentServiceEpoch> next, CancellationToken cancellationToken)
    {
        // R8-01: por diferença (a chave do corte é o contexto: organização e unidade). A linha de um contexto que continua atendido NÃO é recriada: o corte e a transação que o carimbou (served_since_txid) ficam intactos.
        var atuais = await _db.DepartmentServiceEpochs.Where(e => e.DepartmentId == departmentId).ToListAsync(cancellationToken);
        var desejadas = next.Select(n => (n.OrganizationId, n.BusinessUnitId)).ToHashSet();
        var existentes = atuais.Select(a => (a.OrganizationId, a.BusinessUnitId)).ToHashSet();
        _db.DepartmentServiceEpochs.RemoveRange(atuais.Where(a => !desejadas.Contains((a.OrganizationId, a.BusinessUnitId))));
        _db.DepartmentServiceEpochs.AddRange(next.Where(n => !existentes.Contains((n.OrganizationId, n.BusinessUnitId))));
    }

    public async Task<ChainTxIds> LoadChainTxIdsAsync(TenantId tenantId, StructureChain chain, CancellationToken cancellationToken)
    {
        var tenant = tenantId.Value;

        async Task<long?> Org(Guid? id) => id is not { } o ? null : (await _db.Database.SqlQuery<long?>($"SELECT reactivated_txid AS \"Value\" FROM tenancy.organizations WHERE tenant_id = {tenant} AND id = {o}").ToListAsync(cancellationToken)).FirstOrDefault();
        async Task<long?> Unit(Guid? id) => id is not { } u ? null : (await _db.Database.SqlQuery<long?>($"SELECT reactivated_txid AS \"Value\" FROM tenancy.business_units WHERE tenant_id = {tenant} AND id = {u}").ToListAsync(cancellationToken)).FirstOrDefault();
        async Task<long?> Dept(Guid? id) => id is not { } d ? null : (await _db.Database.SqlQuery<long?>($"SELECT reactivated_txid AS \"Value\" FROM tenancy.departments WHERE tenant_id = {tenant} AND id = {d}").ToListAsync(cancellationToken)).FirstOrDefault();

        long? servido = null;
        if (chain.Department is { } setor && chain.Organization is { } organizacao)
        {
            var unidade = chain.Unit?.Id;
            servido = (await _db.Database.SqlQuery<long?>($"SELECT served_since_txid AS \"Value\" FROM tenancy.department_service_epochs WHERE tenant_id = {tenant} AND department_id = {setor.Id} AND organization_id = {organizacao.Id} AND business_unit_id IS NOT DISTINCT FROM {unidade}").ToListAsync(cancellationToken)).FirstOrDefault();
        }

        return new ChainTxIds(await Org(chain.Organization?.Id), await Unit(chain.Unit?.Id), await Dept(chain.Department?.Id), await Org(chain.DepartmentOrganization?.Id), await Unit(chain.DepartmentUnit?.Id), servido);
    }

    private static readonly System.Text.RegularExpressions.Regex SnapshotTexto = new(@"^[0-9]+:[0-9]+:([0-9]+(,[0-9]+)*)?$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public async Task<ReceiptJudgement> JudgeReceiptAsync(IReadOnlyList<long> txIds, string snapshot, CancellationToken cancellationToken)
    {
        // O texto vem de um evento durável: entrada NÃO confiável. Forma inválida (ou xmin > xmax) não chega ao SQL (um cast malformado seria um evento venenoso): vale o instante.
        if (txIds.Count == 0 || !SnapshotTexto.IsMatch(snapshot))
        {
            return new ReceiptJudgement(false, false);
        }

        var partes = snapshot.Split(':');
        if (!ulong.TryParse(partes[0], out var xmin) || !ulong.TryParse(partes[1], out var xmax) || xmin > xmax)
        {
            return new ReceiptJudgement(false, false);
        }

        var ids = txIds.ToArray();
        var linha = (await _db.Database.SqlQuery<JulgamentoRow>(
            $@"SELECT (pg_snapshot_xmax({snapshot}::pg_snapshot) <= pg_snapshot_xmax(pg_current_snapshot()) AND bool_and(t::text::xid8 < pg_snapshot_xmax(pg_current_snapshot()))) AS ""Valid"",
                      COALESCE(bool_or(NOT pg_visible_in_snapshot(t::text::xid8, {snapshot}::pg_snapshot)), false) AS ""RestoredAfter""
               FROM unnest({ids}::bigint[]) AS t").ToListAsync(cancellationToken)).Single();
        return new ReceiptJudgement(linha.Valid, linha.Valid && linha.RestoredAfter);
    }

    private sealed record JulgamentoRow(bool Valid, bool RestoredAfter);

    public void Track(object entity) => _db.Update(entity);

    public void AddChange(StructureChange change) => _db.StructureChanges.Add(change);

    public async Task ReplaceCoveragesAsync(Guid departmentId, IReadOnlyList<DepartmentCoverage> next, CancellationToken cancellationToken)
    {
        var atuais = await _db.DepartmentCoverages.Where(c => c.DepartmentId == departmentId).ToListAsync(cancellationToken);
        _db.DepartmentCoverages.RemoveRange(atuais);
        _db.DepartmentCoverages.AddRange(next);
    }

    public async Task<T> RunExclusiveAsync<T>(TenantId tenantId, Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        if (_db.Database.CurrentTransaction is not null)
        {
            // R4-08 (11.3): reaproveitar a transação só é seguro se ELA já detém a trava deste store (reentrância). Uma transação aberta por outro caminho, sem a trava, NÃO garante a coordenação: falha fechada em vez de presumir.
            if (!_lockHeld)
            {
                throw new InvalidOperationException("Já existe uma transação aberta que não detém a trava estrutural do tenant: a operação exclusiva não pode presumir a coordenação.");
            }

            return await action(cancellationToken);
        }

        await using var transacao = await _db.Database.BeginTransactionAsync(cancellationToken);
        var chave = StructureLock.KeyFor(tenantId);
        await _db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({chave}, 0))", cancellationToken);
        _lockHeld = true;
        try
        {
            var resultado = await action(cancellationToken);
            await transacao.CommitAsync(cancellationToken);
            return resultado;
        }
        finally
        {
            _lockHeld = false;
        }
    }

    private bool _lockHeld;

    public async Task SaveAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex, "ix_organizations_tenant_id_name"))
        {
            throw new DuplicateOrganizationNameException("(nome informado)");
        }
        catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex, BusinessUnitConfiguration.UniqueNameIndex))
        {
            throw new DuplicateBusinessUnitNameException("(nome informado)");
        }
        catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex, BusinessUnitConfiguration.SingleHeadquartersIndex))
        {
            throw new HeadquartersAlreadyExistsException();
        }
        catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex, DepartmentConfiguration.UniqueNameIndex)
            || PostgresErrors.IsUniqueViolation(ex, DepartmentConfiguration.UniqueOrganizationNameIndex))
        {
            throw new DuplicateDepartmentNameException("(nome informado)");
        }
    }

    private static string Like(string termo) => "%" + termo.Trim().Replace("\\", "\\\\").Replace("%", "\\%").Replace("_", "\\_") + "%";
}
