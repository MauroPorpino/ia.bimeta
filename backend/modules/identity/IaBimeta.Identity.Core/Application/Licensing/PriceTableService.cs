using IaBimeta.Identity.Domain.Licensing;
using IaBimeta.Identity.Domain.Licensing.Pricing;
using IaBimeta.SharedKernel;

namespace IaBimeta.Identity.Application.Licensing;

/// <summary>Uma faixa como chega da API (preço em cadeia decimal).</summary>
public sealed record BandInput(int From, int? To, string? UnitPrice);

/// <summary>
/// B1 — tabelas comerciais e versionamento (DE-E07-H11 a H15, H24). Várias tabelas, uma padrão; versões em rascunho editáveis e versões PUBLICADAS integralmente imutáveis (aplicação e banco). Nada aqui altera contrato, limite,
/// vagas, usuários, sessões ou situação de empresa. Toda escrita passa por <see cref="CommercialAuthority.RunAsync{T}"/> (trava compartilhada + autoridade relida) e grava a auditoria (sem preços) na outbox, na mesma transação.
/// </summary>
public sealed class PriceTableService
{
    private readonly CommercialAuthority _authority;
    private readonly ILicensingStore _store;
    private readonly CommercialClock _clock;

    public PriceTableService(CommercialAuthority authority, ILicensingStore store, CommercialClock clock)
    {
        _authority = authority;
        _store = store;
        _clock = clock;
    }

    // Consultas

    public async Task<IReadOnlyList<PriceTableSummaryView>> ListAsync(CancellationToken cancellationToken = default)
    {
        await _authority.RequireAsync(Permission.PlatformCommercialRead, "platform.commercial.price-table.list", null, cancellationToken);
        var hoje = _clock.Today();
        var resultado = new List<PriceTableSummaryView>();
        foreach (var tabela in await _store.ListTablesAsync(cancellationToken))
        {
            var versoes = await _store.ListVersionsAsync(tabela.Id, cancellationToken);
            resultado.Add(ToSummary(tabela, versoes, hoje));
        }

        return resultado;
    }

    public async Task<PriceTableDetailView> GetAsync(Guid tableId, CancellationToken cancellationToken = default)
    {
        await _authority.RequireAsync(Permission.PlatformCommercialRead, "platform.commercial.price-table.read", tableId.ToString(), cancellationToken);
        return await BuildDetailAsync(tableId, cancellationToken);
    }

    /// <summary>Recalcula o hash da composição de uma versão publicada e compara com o gravado (integridade verificável, TC-2A-69).</summary>
    public async Task<CompositionIntegrityView> VerifyIntegrityAsync(Guid versionId, CancellationToken cancellationToken = default)
    {
        await _authority.RequireAsync(Permission.PlatformCommercialRead, "platform.commercial.price-version.verify", versionId.ToString(), cancellationToken);
        var versao = await _store.FindVersionAsync(versionId, false, cancellationToken) ?? throw new CommercialNotFoundException("Versão");
        if (!versao.IsPublished || versao.CompositionHash is null)
        {
            throw new CommercialException(CommercialErrors.VersionNotPublished, "Só versões publicadas têm hash de composição.");
        }

        var tabela = await _store.FindTableAsync(versao.TableId, false, cancellationToken) ?? throw new CommercialNotFoundException("Tabela");
        var faixas = (await _store.ListBandsAsync(versionId, cancellationToken)).Select(b => b.ToBand()).ToList();
        var recalculado = CommercialHashing.CompositionHash(tabela.CurrencyCode, versao.EffectiveFrom, versao.MinimumQuantity, faixas);
        return new CompositionIntegrityView(versionId, versao.CompositionHash, recalculado, string.Equals(recalculado, versao.CompositionHash, StringComparison.Ordinal));
    }

    /// <summary>Valida um conjunto de faixas e devolve TODOS os problemas com o índice; com quantidade, também a prévia do cálculo (o mesmo motor das simulações e do histórico).</summary>
    public async Task<BandValidationView> ValidateAsync(IReadOnlyList<BandInput>? bands, int? previewQuantity, CancellationToken cancellationToken = default)
    {
        await _authority.RequireAsync(Permission.PlatformPriceTableManage, "platform.commercial.price-version.validate", null, cancellationToken);
        var (faixas, problemasDeValor) = ParseBands(bands);
        var problemas = problemasDeValor.Concat(problemasDeValor.Count == 0 ? PriceBandRules.Validate(faixas) : Array.Empty<CommercialIssue>()).ToList();
        CalculationView? previa = null;
        if (problemas.Count == 0 && previewQuantity is { } q)
        {
            var calculo = PriceCalculator.Compute(faixas, q);
            previa = CommercialViewMapping.ToView(calculo, MonthlyComposer.Compose(calculo.Reference, null), CurrencyCode.Brl.Code);
        }

        return new BandValidationView(problemas.Count == 0, problemas, previa);
    }

    public static IReadOnlyList<ReasonGroupView> ReasonCatalog() =>
        CommercialReasons.Catalog().Select(g => new ReasonGroupView(g.Operation.ToString(), g.Reasons.Select(r => new ReasonView(r.Code, r.Description)).ToList())).ToList();

    public async Task<IReadOnlyList<ReasonGroupView>> GetReasonsAsync(CancellationToken cancellationToken = default)
    {
        await _authority.RequireAsync(Permission.PlatformCommercialRead, "platform.commercial.reasons.read", null, cancellationToken);
        return ReasonCatalog();
    }

    // Tabelas

    public Task<PriceTableDetailView> CreateAsync(string? name, string? description, string? currency, CancellationToken cancellationToken = default) =>
        WriteAsync(CommercialAuditOperations.TableCreate, null, async (contexto, ct) =>
        {
            var tabela = PriceTable.Create(name, description, CurrencyCode.Parse(currency ?? CurrencyCode.Brl.Code), _clock.UtcNow, contexto.Principal?.UserId);
            await _store.AddTableAsync(tabela, ct);
            await _authority.RecordAsync(contexto, CommercialAuditOperations.TableCreate, "price-table", tabela.Id.ToString(), null, ct);
            return tabela.Id;
        }, cancellationToken);

    public Task<PriceTableDetailView> UpdateAsync(Guid tableId, string? name, string? description, int revision, CancellationToken cancellationToken = default) =>
        WriteAsync(CommercialAuditOperations.TableUpdate, tableId, async (contexto, ct) =>
        {
            var tabela = await RequireTableAsync(tableId, ct);
            RequireRevision(tabela.Revision, revision);
            tabela.Rename(name, description, _clock.UtcNow, contexto.Principal?.UserId);
            await _store.SaveChangesAsync(ct);
            await _authority.RecordAsync(contexto, CommercialAuditOperations.TableUpdate, "price-table", tabela.Id.ToString(), null, ct);
            return tabela.Id;
        }, cancellationToken);

    /// <summary>Define a tabela padrão (só sugere a tabela de novos contratos preparatórios): ativa e com versão publicada. Troca em uma transação; no máximo uma padrão (índice único parcial).</summary>
    public Task<PriceTableDetailView> SetDefaultAsync(Guid tableId, bool confirmed, string? reason, CancellationToken cancellationToken = default)
    {
        CommercialReasons.RequireConfirmation(confirmed);
        var motivo = CommercialReasons.Require(CommercialOperation.SetDefaultTable, reason);
        return WriteAsync(CommercialAuditOperations.TableSetDefault, tableId, async (contexto, ct) =>
        {
            var tabela = await RequireTableAsync(tableId, ct);
            tabela.RequireActive();
            if (!(await _store.ListVersionsAsync(tableId, ct)).Any(v => v.IsPublished))
            {
                throw new CommercialException(CommercialErrors.DefaultRequiresPublishedVersion, "A tabela padrão precisa ter uma versão publicada.");
            }

            var agora = _clock.UtcNow;
            if (await _store.FindDefaultTableAsync(ct) is { } atual && atual.Id != tabela.Id)
            {
                atual.MarkDefault(false, agora, contexto.Principal?.UserId);
                await _store.SaveChangesAsync(ct);
            }

            tabela.MarkDefault(true, agora, contexto.Principal?.UserId);
            await _store.SaveChangesAsync(ct);
            await _authority.RecordAsync(contexto, CommercialAuditOperations.TableSetDefault, "price-table", tabela.Id.ToString(), motivo, ct);
            return tabela.Id;
        }, cancellationToken);
    }

    public Task<PriceTableDetailView> ArchiveAsync(Guid tableId, bool confirmed, string? reason, CancellationToken cancellationToken = default)
    {
        CommercialReasons.RequireConfirmation(confirmed);
        var motivo = CommercialReasons.Require(CommercialOperation.ArchiveTable, reason);
        return WriteAsync(CommercialAuditOperations.TableArchive, tableId, async (contexto, ct) =>
        {
            var tabela = await RequireTableAsync(tableId, ct);
            tabela.Archive(_clock.UtcNow, contexto.Principal?.UserId);
            await _store.SaveChangesAsync(ct);
            await _authority.RecordAsync(contexto, CommercialAuditOperations.TableArchive, "price-table", tabela.Id.ToString(), motivo, ct);
            return tabela.Id;
        }, cancellationToken);
    }

    // Versões

    /// <summary>Novo rascunho, vazio ou copiado de outra versão da MESMA tabela. Vigência padrão: dia 1 do mês seguinte (editável no rascunho).</summary>
    public Task<PriceTableDetailView> CreateVersionAsync(Guid tableId, Guid? copyFromVersionId, CancellationToken cancellationToken = default) =>
        WriteAsync(CommercialAuditOperations.VersionCreate, tableId, async (contexto, ct) =>
        {
            var tabela = await RequireTableAsync(tableId, ct);
            tabela.RequireActive();
            var hoje = _clock.Today();
            var minimo = 1;
            var faixas = new List<PriceBand>();
            if (copyFromVersionId is { } origemId)
            {
                var origem = await _store.FindVersionAsync(origemId, false, ct);
                if (origem is null || origem.TableId != tableId)
                {
                    throw new CommercialNotFoundException("Versão de origem");
                }

                minimo = origem.MinimumQuantity;
                faixas = (await _store.ListBandsAsync(origemId, ct)).Select(b => b.ToBand()).ToList();
            }

            var numero = await _store.NextVersionNumberAsync(tableId, ct);
            var versao = PriceTableVersion.CreateDraft(tableId, numero, CommercialPeriod.FirstOfNextMonth(hoje), minimo, _clock.UtcNow, contexto.Principal?.UserId);
            await _store.AddVersionAsync(versao, faixas.Select((b, i) => PriceBandRow.Create(versao.Id, i, b)).ToList(), ct);
            await _authority.RecordAsync(contexto, CommercialAuditOperations.VersionCreate, "price-version", versao.Id.ToString(), null, ct);
            return tabela.Id;
        }, cancellationToken);

    /// <summary>Edita um RASCUNHO: vigência, mínimo contratual (H24) e o conjunto inteiro de faixas. Versão publicada ⇒ 422 <c>commercial.version-immutable</c> (e o banco também recusa).</summary>
    public Task<PriceTableDetailView> UpdateDraftAsync(Guid versionId, DateOnly effectiveFrom, int minimumQuantity, IReadOnlyList<BandInput>? bands, int revision, CancellationToken cancellationToken = default) =>
        WriteAsync(CommercialAuditOperations.VersionUpdate, versionId, async (contexto, ct) =>
        {
            var versao = await _store.FindVersionAsync(versionId, true, ct) ?? throw new CommercialNotFoundException("Versão");
            versao.RequireDraft();
            RequireRevision(versao.Revision, revision);
            var tabela = await RequireTableAsync(versao.TableId, ct);
            tabela.RequireActive();
            var (faixas, problemas) = ParseBands(bands);
            if (problemas.Count > 0)
            {
                throw new CommercialException(problemas[0].Code, "As faixas da tabela são inválidas.", CommercialFailureKind.Validation, problemas);
            }

            // O rascunho pode guardar faixas ainda incompletas? Não: o rascunho só aceita faixas válidas (a validação sem gravar é o endpoint de validação).
            PriceBandRules.EnsureValid(faixas);
            versao.UpdateDraft(effectiveFrom, minimumQuantity, _clock.UtcNow, contexto.Principal?.UserId);
            await _store.ReplaceBandsAsync(versao.Id, faixas.Select((b, i) => PriceBandRow.Create(versao.Id, i, b)).ToList(), ct);
            await _store.SaveChangesAsync(ct);
            await _authority.RecordAsync(contexto, CommercialAuditOperations.VersionUpdate, "price-version", versao.Id.ToString(), null, ct);
            return versao.TableId;
        }, cancellationToken);

    public Task<PriceTableDetailView> DeleteDraftAsync(Guid versionId, CancellationToken cancellationToken = default) =>
        WriteAsync(CommercialAuditOperations.VersionDelete, versionId, async (contexto, ct) =>
        {
            var versao = await _store.FindVersionAsync(versionId, true, ct) ?? throw new CommercialNotFoundException("Versão");
            versao.RequireDraft();
            await _store.DeleteDraftAsync(versao, ct);
            await _authority.RecordAsync(contexto, CommercialAuditOperations.VersionDelete, "price-version", versao.Id.ToString(), null, ct);
            return versao.TableId;
        }, cancellationToken);

    /// <summary>
    /// Publica um rascunho (IRREVERSÍVEL): trava a tabela (publicações concorrentes da mesma tabela se serializam) e a versão, revalida as faixas, exige vigência ≥ hoje comercial (H15) e posterior às publicadas, grava o hash da
    /// composição na mesma transação. A data de hoje é lida DEPOIS das travas.
    /// </summary>
    public Task<PriceTableDetailView> PublishAsync(Guid versionId, bool confirmed, string? reason, CancellationToken cancellationToken = default)
    {
        CommercialReasons.RequireConfirmation(confirmed);
        var motivo = CommercialReasons.Require(CommercialOperation.PublishVersion, reason);
        return WriteAsync(CommercialAuditOperations.VersionPublish, versionId, async (contexto, ct) =>
        {
            var previa = await _store.FindVersionAsync(versionId, false, ct) ?? throw new CommercialNotFoundException("Versão");
            var tabela = await RequireTableAsync(previa.TableId, ct);
            tabela.RequireActive();
            var versao = await _store.FindVersionAsync(versionId, true, ct) ?? throw new CommercialNotFoundException("Versão");
            versao.RequireDraft();

            var faixas = (await _store.ListBandsAsync(versao.Id, ct)).OrderBy(b => b.Ordinal).Select(b => b.ToBand()).ToList();
            PriceBandRules.EnsureValid(faixas);
            var hoje = _clock.Today();
            if (versao.EffectiveFrom < hoje)
            {
                throw new CommercialException(CommercialErrors.RetroactiveDate, $"A vigência não pode ser anterior à data comercial de hoje ({hoje:dd/MM/yyyy}).");
            }

            var publicadas = (await _store.ListVersionsAsync(tabela.Id, ct)).Where(v => v.IsPublished).ToList();
            if (publicadas.Count > 0 && versao.EffectiveFrom <= publicadas.Max(v => v.EffectiveFrom))
            {
                throw new CommercialException(CommercialErrors.RetroactiveDate, "A vigência precisa ser posterior à de todas as versões já publicadas desta tabela.");
            }

            var hash = CommercialHashing.CompositionHash(tabela.CurrencyCode, versao.EffectiveFrom, versao.MinimumQuantity, faixas);
            versao.Publish(hash, _clock.UtcNow, contexto.Principal?.UserId);
            await _store.SaveChangesAsync(ct);
            await _authority.RecordAsync(contexto, CommercialAuditOperations.VersionPublish, "price-version", versao.Id.ToString(), motivo, ct);
            return tabela.Id;
        }, cancellationToken);
    }

    // Internos

    /// <summary>As faixas da API: o preço vem em cadeia decimal; problemas de formato voltam com o índice da faixa.</summary>
    public static (List<PriceBand> Bands, List<CommercialIssue> Issues) ParseBands(IReadOnlyList<BandInput>? bands)
    {
        var faixas = new List<PriceBand>();
        var problemas = new List<CommercialIssue>();
        var entrada = bands ?? Array.Empty<BandInput>();
        for (var i = 0; i < entrada.Count; i++)
        {
            try
            {
                faixas.Add(new PriceBand(entrada[i].From, entrada[i].To, CommercialDecimal.ParseMoney(entrada[i].UnitPrice, $"faixa {i + 1}")));
            }
            catch (CommercialException ex)
            {
                problemas.Add(new CommercialIssue(ex.Code, ex.Message, i));
            }
        }

        return (faixas, problemas);
    }

    private async Task<PriceTableDetailView> WriteAsync(string operation, Guid? resourceId, Func<RequestContext, CancellationToken, Task<Guid>> action, CancellationToken cancellationToken)
    {
        var tabelaId = await _authority.RunAsync(Permission.PlatformPriceTableManage, operation, resourceId?.ToString(), action, cancellationToken);
        return await BuildDetailAsync(tabelaId, cancellationToken);
    }

    private async Task<PriceTable> RequireTableAsync(Guid tableId, CancellationToken cancellationToken) =>
        await _store.FindTableAsync(tableId, true, cancellationToken) ?? throw new CommercialNotFoundException("Tabela");

    private static void RequireRevision(int current, int informed)
    {
        if (current != informed)
        {
            throw CommercialException.Conflict(CommercialErrors.Stale, "O registro foi alterado por outra pessoa: recarregue e tente de novo.");
        }
    }

    private async Task<PriceTableDetailView> BuildDetailAsync(Guid tableId, CancellationToken cancellationToken)
    {
        var tabela = await _store.FindTableAsync(tableId, false, cancellationToken) ?? throw new CommercialNotFoundException("Tabela");
        var versoes = await _store.ListVersionsAsync(tableId, cancellationToken);
        var hoje = _clock.Today();
        var atual = CurrentVersion(versoes, hoje);
        var visoes = new List<PriceVersionView>();
        foreach (var v in versoes.OrderByDescending(v => v.VersionNumber))
        {
            var faixas = await _store.ListBandsAsync(v.Id, cancellationToken);
            visoes.Add(ToView(v, faixas, atual?.Id == v.Id));
        }

        return new PriceTableDetailView(ToSummary(tabela, versoes, hoje), visoes, hoje, _clock.TimeZoneId);
    }

    /// <summary>A versão vigente numa data: a PUBLICADA de maior vigência ≤ data (o fim é implícito: o início da seguinte).</summary>
    public static PriceTableVersion? CurrentVersion(IEnumerable<PriceTableVersion> versions, DateOnly date) =>
        versions.Where(v => v.IsPublished && v.EffectiveFrom <= date).OrderByDescending(v => v.EffectiveFrom).FirstOrDefault();

    private static PriceTableSummaryView ToSummary(PriceTable t, IReadOnlyList<PriceTableVersion> versoes, DateOnly hoje)
    {
        var atual = CurrentVersion(versoes, hoje);
        return new PriceTableSummaryView(t.Id, t.Name, t.Description, t.CurrencyCode, t.IsDefault, t.Status.ToString(), t.Revision, versoes.Count, atual?.Id, atual?.VersionNumber, t.UpdatedAt);
    }

    internal static PriceVersionView ToView(PriceTableVersion v, IReadOnlyList<PriceBandRow> faixas, bool atual) =>
        new(v.Id, v.TableId, v.VersionNumber, v.Status.ToString(), v.EffectiveFrom, v.MinimumQuantity, v.CompositionHash, v.PublishedAt, v.PublishedByUserId, v.Revision,
            faixas.OrderBy(b => b.Ordinal).Select(CommercialViewMapping.ToView).ToList(), atual);
}

/// <summary>Recurso comercial inexistente (404).</summary>
public sealed class CommercialNotFoundException : Exception
{
    public CommercialNotFoundException(string what)
        : base($"{what} não encontrada.")
    {
    }
}
