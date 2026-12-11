using IaBimeta.Identity.Application.Licensing;
using IaBimeta.Identity.Domain;
using IaBimeta.Identity.Domain.Licensing;
using IaBimeta.Identity.Infrastructure.Configurations;
using IaBimeta.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace IaBimeta.Identity.Infrastructure;

/// <summary>
/// A persistência do subdomínio comercial (Etapa 07.2A). A transação comercial toma a trava de autoridade da plataforma em modo COMPARTILHADO (<c>pg_advisory_xact_lock_shared</c>) na chave do tenant técnico — a mesma que toda mudança
/// de autoridade de operador toma em modo exclusivo (<see cref="UserAdminStore.RunExclusiveAsync{T}(TenantId, Func{CancellationToken, Task{T}}, CancellationToken)"/>). Compartilhado × exclusivo conflitam; compartilhado ×
/// compartilhado não (operações comerciais não se bloqueiam). Nunca toma a trava de admissão de um tenant cliente. A trava sai sozinha no commit ou rollback.
/// </summary>
internal sealed class LicensingStore : ILicensingStore
{
    private readonly IdentityDbContext _db;
    private readonly IRequestContextAccessor _context;
    private bool _lockHeld;

    public LicensingStore(IdentityDbContext db, IRequestContextAccessor context)
    {
        _db = db;
        _context = context;
    }

    public async Task<T> RunCommercialAsync<T>(Func<CancellationToken, Task<T>> action, CancellationToken cancellationToken)
    {
        if (_db.Database.CurrentTransaction is not null)
        {
            // Reentrância só se ESTA transação já detém a trava comercial; uma transação aberta por outro caminho falha fechada.
            if (!_lockHeld)
            {
                throw new InvalidOperationException("Já existe uma transação aberta que não detém a trava comercial da plataforma.");
            }

            return await action(cancellationToken);
        }

        // A chave é a do tenant do contexto, que a CommercialAuthority já conferiu ser o tenant técnico da plataforma (na borda, antes da trava).
        var tenant = _context.GetRequired().TenantId;
        await using var transacao = await _db.Database.BeginTransactionAsync(cancellationToken);
        var chave = UserAdmissionLock.KeyFor(tenant);
        await _db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock_shared(hashtextextended({chave}, 0))", cancellationToken);
        _lockHeld = true;
        try
        {
            var resultado = await action(cancellationToken);
            await transacao.CommitAsync(cancellationToken);
            return resultado;
        }
        catch (DbUpdateException ex) when (Translate(ex) is { } traduzida)
        {
            throw traduzida;
        }
        catch (PostgresException ex) when (Translate(ex) is { } traduzida)
        {
            throw traduzida;
        }
        finally
        {
            _lockHeld = false;
            _db.ChangeTracker.Clear();
        }
    }

    public async Task AddPendingAuditAsync(PendingAudit audit, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(audit);
        if (_db.Database.CurrentTransaction is null || !_lockHeld)
        {
            throw new InvalidOperationException("A auditoria comercial só é guardada dentro da transação comercial (trava de autoridade da plataforma).");
        }

        _db.AuditOutbox.Add(audit);
        await SaveChangesAsync(cancellationToken);
    }

    public async Task<OperatorAuthoritySnapshot> GetOperatorAuthorityAsync(Guid userId, Guid? sessionId, DateTimeOffset now, CancellationToken cancellationToken)
    {
        RequireLock();
        var usuario = await _db.Users.AsNoTracking().FirstOrDefaultAsync(u => u.Id == userId, cancellationToken);
        var concessoes = await _db.Grants.AsNoTracking().Where(g => g.UserId == userId).ToListAsync(cancellationToken);
        var ajustes = await _db.PermissionOverrides.AsNoTracking().Where(o => o.UserId == userId).ToListAsync(cancellationToken);
        var sessaoAtiva = sessionId is { } id
            && await _db.Sessions.AsNoTracking().AnyAsync(s => s.Id == id && s.UserId == userId && s.RevokedAt == null && s.ExpiresAt > now, cancellationToken);
        return new OperatorAuthoritySnapshot(usuario is { Status: UserStatus.Active }, concessoes, ajustes, sessaoAtiva);
    }

    // Tabelas e versões

    public async Task<IReadOnlyList<PriceTable>> ListTablesAsync(CancellationToken cancellationToken) =>
        await _db.Set<PriceTable>().AsNoTracking().OrderByDescending(t => t.IsDefault).ThenBy(t => t.Name).ToListAsync(cancellationToken);

    public async Task<PriceTable?> FindTableAsync(Guid tableId, bool forUpdate, CancellationToken cancellationToken)
    {
        if (forUpdate)
        {
            RequireLock();
            return await _db.Set<PriceTable>().FromSqlInterpolated($"SELECT * FROM identity.license_price_tables WHERE id = {tableId} FOR UPDATE").FirstOrDefaultAsync(cancellationToken);
        }

        return await _db.Set<PriceTable>().AsNoTracking().FirstOrDefaultAsync(t => t.Id == tableId, cancellationToken);
    }

    public async Task<PriceTable?> FindDefaultTableAsync(CancellationToken cancellationToken)
    {
        RequireLock();
        return await _db.Set<PriceTable>().FromSqlRaw("SELECT * FROM identity.license_price_tables WHERE is_default FOR UPDATE").FirstOrDefaultAsync(cancellationToken);
    }

    public async Task AddTableAsync(PriceTable table, CancellationToken cancellationToken)
    {
        RequireLock();
        _db.Add(table);
        await SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<PriceTableVersion>> ListVersionsAsync(Guid tableId, CancellationToken cancellationToken) =>
        await _db.Set<PriceTableVersion>().AsNoTracking().Where(v => v.TableId == tableId).OrderBy(v => v.VersionNumber).ToListAsync(cancellationToken);

    public async Task<PriceTableVersion?> FindVersionAsync(Guid versionId, bool forUpdate, CancellationToken cancellationToken)
    {
        if (forUpdate)
        {
            RequireLock();
            return await _db.Set<PriceTableVersion>().FromSqlInterpolated($"SELECT * FROM identity.license_price_table_versions WHERE id = {versionId} FOR UPDATE").FirstOrDefaultAsync(cancellationToken);
        }

        return await _db.Set<PriceTableVersion>().AsNoTracking().FirstOrDefaultAsync(v => v.Id == versionId, cancellationToken);
    }

    public async Task<IReadOnlyList<PriceBandRow>> ListBandsAsync(Guid versionId, CancellationToken cancellationToken) =>
        await _db.Set<PriceBandRow>().AsNoTracking().Where(b => b.VersionId == versionId).OrderBy(b => b.Ordinal).ToListAsync(cancellationToken);

    public async Task<int> NextVersionNumberAsync(Guid tableId, CancellationToken cancellationToken) =>
        (await _db.Set<PriceTableVersion>().Where(v => v.TableId == tableId).MaxAsync(v => (int?)v.VersionNumber, cancellationToken) ?? 0) + 1;

    public async Task AddVersionAsync(PriceTableVersion version, IReadOnlyList<PriceBandRow> bands, CancellationToken cancellationToken)
    {
        RequireLock();
        _db.Add(version);
        await SaveChangesAsync(cancellationToken);
        if (bands.Count > 0)
        {
            _db.AddRange(bands);
            await SaveChangesAsync(cancellationToken);
        }
    }

    public async Task ReplaceBandsAsync(Guid versionId, IReadOnlyList<PriceBandRow> bands, CancellationToken cancellationToken)
    {
        RequireLock();
        // Remove por instrução (o gatilho recusa se a versão estiver publicada) e grava o novo conjunto inteiro.
        await _db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM identity.license_price_bands WHERE version_id = {versionId}", cancellationToken);
        _db.AddRange(bands);
        await SaveChangesAsync(cancellationToken);
    }

    public async Task DeleteDraftAsync(PriceTableVersion version, CancellationToken cancellationToken)
    {
        RequireLock();
        await _db.Database.ExecuteSqlInterpolatedAsync($"DELETE FROM identity.license_price_bands WHERE version_id = {version.Id}", cancellationToken);
        _db.Remove(version);
        await SaveChangesAsync(cancellationToken);
    }

    // Contratos, condições e histórico

    public async Task<IReadOnlyList<LicenseContract>> ListContractsAsync(Guid customerTenantId, CancellationToken cancellationToken) =>
        await _db.Set<LicenseContract>().AsNoTracking().Where(c => c.CustomerTenantId == customerTenantId).OrderBy(c => c.CreatedAt).ToListAsync(cancellationToken);

    public async Task<LicenseContract?> FindOpenContractAsync(Guid customerTenantId, bool forUpdate, CancellationToken cancellationToken)
    {
        if (forUpdate)
        {
            // A trava da LINHA do contrato: serializa as escritas no mesmo contrato (condições inclusive) antes de qualquer leitura delas.
            RequireLock();
            return await _db.Set<LicenseContract>()
                .FromSqlInterpolated($"SELECT * FROM identity.license_contracts WHERE tenant_id = {customerTenantId} AND status = 1 FOR UPDATE")
                .FirstOrDefaultAsync(cancellationToken);
        }

        return await _db.Set<LicenseContract>().AsNoTracking().FirstOrDefaultAsync(c => c.CustomerTenantId == customerTenantId && c.Status == LicenseContractStatus.Preparation, cancellationToken);
    }

    public async Task<IReadOnlyList<LicenseContract>> ListPreparationContractsByVersionAsync(Guid versionId, CancellationToken cancellationToken) =>
        await _db.Set<LicenseContract>().AsNoTracking().Where(c => c.PriceTableVersionId == versionId && c.Status == LicenseContractStatus.Preparation).OrderBy(c => c.CreatedAt).ToListAsync(cancellationToken);

    public async Task AddContractAsync(LicenseContract contract, CancellationToken cancellationToken)
    {
        RequireLock();
        _db.Add(contract);
        await SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<SpecialCondition>> ListConditionsAsync(Guid contractId, CancellationToken cancellationToken)
    {
        // Dentro da transação comercial as condições são rastreadas (podem ser encerradas ou canceladas na mesma operação); fora dela, só leitura.
        var consulta = _lockHeld ? _db.Set<SpecialCondition>().AsQueryable() : _db.Set<SpecialCondition>().AsNoTracking();
        return await consulta.Where(c => c.ContractId == contractId).OrderBy(c => c.ValidFrom).ThenBy(c => c.CreatedAt).ToListAsync(cancellationToken);
    }

    public async Task<SpecialCondition?> FindConditionAsync(Guid contractId, Guid conditionId, CancellationToken cancellationToken)
    {
        RequireLock();
        return await _db.Set<SpecialCondition>().FirstOrDefaultAsync(c => c.ContractId == contractId && c.Id == conditionId, cancellationToken);
    }

    public async Task AddConditionAsync(SpecialCondition condition, CancellationToken cancellationToken)
    {
        RequireLock();
        _db.Add(condition);
        await SaveChangesAsync(cancellationToken);
    }

    public async Task<int> NextHistorySequenceAsync(Guid contractId, CancellationToken cancellationToken) =>
        (await _db.Set<ContractHistoryEntry>().Where(h => h.ContractId == contractId).MaxAsync(h => (int?)h.Sequence, cancellationToken) ?? 0) + 1;

    public async Task AddHistoryAsync(ContractHistoryEntry entry, CancellationToken cancellationToken)
    {
        RequireLock();
        _db.Add(entry);
        await SaveChangesAsync(cancellationToken);
    }

    public async Task<IReadOnlyList<ContractHistoryEntry>> ListHistoryAsync(Guid contractId, CancellationToken cancellationToken) =>
        await _db.Set<ContractHistoryEntry>().AsNoTracking().Where(h => h.ContractId == contractId).OrderBy(h => h.Sequence).ToListAsync(cancellationToken);

    public async Task SaveChangesAsync(CancellationToken cancellationToken)
    {
        try
        {
            await _db.SaveChangesAsync(cancellationToken);
        }
        catch (DbUpdateConcurrencyException)
        {
            throw CommercialException.Conflict(CommercialErrors.Stale, "O registro foi alterado por outra operação: recarregue e tente de novo.");
        }
        catch (DbUpdateException ex) when (Translate(ex) is { } traduzida)
        {
            throw traduzida;
        }
    }

    private void RequireLock()
    {
        if (!_lockHeld || _db.Database.CurrentTransaction is null)
        {
            throw new InvalidOperationException("Escrita comercial fora da transação comercial (trava de autoridade da plataforma).");
        }
    }

    /// <summary>Traduz as recusas do banco (unicidade, gatilhos com o código comercial na mensagem, CHECK, serialização) em recusas comerciais com código estável.</summary>
    internal static CommercialException? Translate(Exception exception)
    {
        for (var atual = exception; atual is not null; atual = atual.InnerException)
        {
            if (atual is not PostgresException pg)
            {
                continue;
            }

            switch (pg.SqlState)
            {
                case PostgresErrorCodes.UniqueViolation:
                    return pg.ConstraintName switch
                    {
                        LicenseContractConfiguration.UniqueOpenIndex => CommercialException.Conflict(CommercialErrors.ContractExists, "A empresa já tem um contrato em preparação."),
                        PriceTableConfiguration.UniqueDefaultIndex => CommercialException.Conflict(CommercialErrors.DefaultConflict, "Outra tabela foi definida como padrão ao mesmo tempo: recarregue e tente de novo."),
                        PriceTableConfiguration.UniqueNameIndex => CommercialException.Conflict(CommercialErrors.TableNameInUse, "Já existe uma tabela com este nome."),
                        PriceTableVersionConfiguration.UniquePublishedDateIndex => CommercialException.Conflict(CommercialErrors.VersionDateInUse, "Já existe versão publicada desta tabela com a mesma vigência."),
                        PriceTableVersionConfiguration.UniqueNumberIndex or ContractHistoryEntryConfiguration.UniqueSequenceIndex =>
                            CommercialException.Conflict(CommercialErrors.Stale, "Outra operação gravou ao mesmo tempo: recarregue e tente de novo."),
                        _ => null,
                    };
                case "40001" or "40P01":
                    return CommercialException.Conflict(CommercialErrors.Stale, "Outra operação concorrente alterou os mesmos dados: recarregue e tente de novo.");
                case "P0001" when pg.MessageText.StartsWith("commercial.", StringComparison.Ordinal):
                {
                    var codigo = pg.MessageText.Split(':', 2)[0].Trim();
                    return codigo == CommercialErrors.ConditionOverlap
                        ? CommercialException.Conflict(codigo, "Já existe condição especial registrada neste período.")
                        : new CommercialException(codigo, codigo == CommercialErrors.VersionImmutable ? "A versão publicada é imutável." : "Operação recusada pelo banco: " + codigo);
                }
            }
        }

        return null;
    }
}
