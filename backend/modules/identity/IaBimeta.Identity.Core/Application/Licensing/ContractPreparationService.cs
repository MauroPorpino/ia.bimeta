using System.Text.Json;
using IaBimeta.Identity.Domain.Licensing;
using IaBimeta.Identity.Domain.Licensing.Pricing;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Contracts;
using IaBimeta.Tenancy.Contracts.Queries;

namespace IaBimeta.Identity.Application.Licensing;

public sealed record ConditionView(
    Guid Id, string Kind, string? Percent, string? Amount, DateOnly ValidFrom, DateOnly? ValidUntil, string Status, string Phase, DateOnly RecordedOn, DateOnly? CancelledOn, DateOnly? EndScheduledOn, int Revision);

public sealed record ContractView(
    Guid Id, Guid CustomerTenantId, string Status, string Currency, Guid PriceTableId, string PriceTableName, Guid PriceTableVersionId, int PriceTableVersionNumber, string? VersionCompositionHash, int VersionMinimumQuantity,
    int LicensedQuantity, DateOnly PlannedStartDate, DateOnly? PlannedEndDate, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt, DateTimeOffset? DiscardedAt, int Revision,
    DateOnly ReferenceDate, CalculationView Calculation, IReadOnlyList<CommercialSignal> Signals, IReadOnlyList<ConditionView> Conditions);

public sealed record ContractSummaryView(Guid Id, string Status, int LicensedQuantity, DateTimeOffset CreatedAt, DateTimeOffset? DiscardedAt);

/// <summary>O contrato preparatório (ou nenhum) de uma empresa, com a faixa de aviso: nada aqui tem efeito operacional.</summary>
public sealed record CompanyContractView(string Slug, Guid CustomerTenantId, ContractView? Contract, IReadOnlyList<ContractSummaryView> Previous, DateOnly CommercialToday, string CommercialTimeZone, string Notice);

public sealed record HistoryEntryView(Guid Id, int Sequence, string Kind, DateOnly RecordedOn, string CommercialTimeZone, string CalculationRuleVersion, string? CompositionHash, Guid? ActorUserId, string? ReasonCode, string? ReasonDescription, DateTimeOffset OccurredAt, JsonElement Snapshot);

/// <summary>
/// Ajuste técnico 3: a consulta por data separa (a) o EFETIVO na data segundo o conhecimento atual, (b) o que foi REGISTRADO até a data (entradas do histórico com data comercial ≤ data, com o instantâneo de então) e (c) as condições
/// FUTURAS conhecidas na data (registradas até ela, com início posterior e não canceladas até ela).
/// </summary>
public sealed record ContractHistoryView(Guid ContractId, DateOnly? AsOf, ContractAsOfView? Effective, IReadOnlyList<HistoryEntryView> Recorded, IReadOnlyList<ConditionView> FutureKnownAtDate);

public sealed record ContractAsOfView(DateOnly Date, int LicensedQuantity, Guid PriceTableVersionId, ConditionView? Condition, CalculationView Calculation);

/// <summary>Revisão expressa da mensalidade negociada numa mudança de quantidade (H06): manter ou substituir por um novo valor.</summary>
public sealed record NegotiatedFeeReview(string? Mode, string? Amount);

/// <summary>
/// B2 — estrutura contratual PREPARATÓRIA (DE-E07-H01, H03, H05, H06, H10, H16). Um contrato "Em preparação" por empresa (inclusive legada), vinculado a uma versão publicada; condições especiais alinhadas a meses inteiros e sem
/// sobreposição; histórico somente acréscimo. Nada aqui altera limite, vagas, usuários, sessões, permissões, classificação ou situação da empresa, nem gera cobrança ou ativação. A empresa-alvo vem do registro do Tenancy pelo
/// identificador da rota, resolvida ANTES da transação.
/// </summary>
public sealed class ContractPreparationService
{
    public const string PreparatoryNotice = "Registro preparatório — não altera vagas, limite nem situação da empresa.";

    private readonly CommercialAuthority _authority;
    private readonly ILicensingStore _store;
    private readonly CommercialClock _clock;
    private readonly ITenantDirectory _tenants;

    public ContractPreparationService(CommercialAuthority authority, ILicensingStore store, CommercialClock clock, ITenantDirectory tenants)
    {
        _authority = authority;
        _store = store;
        _clock = clock;
        _tenants = tenants;
    }

    // Consultas

    public async Task<CompanyContractView> GetAsync(string slug, CancellationToken cancellationToken = default)
    {
        await _authority.RequireAsync(Permission.PlatformCommercialRead, "platform.commercial.contract.read", slug, cancellationToken);
        var empresa = await ResolveAsync(slug, cancellationToken);
        return await BuildAsync(empresa, cancellationToken);
    }

    public async Task<ContractHistoryView> GetHistoryAsync(string slug, DateOnly? asOf, CancellationToken cancellationToken = default)
    {
        await _authority.RequireAsync(Permission.PlatformCommercialRead, "platform.commercial.contract.history", slug, cancellationToken);
        var empresa = await ResolveAsync(slug, cancellationToken);
        var contratos = await _store.ListContractsAsync(empresa.TenantId.Value, cancellationToken);
        var hoje = _clock.Today();

        if (asOf is not { } data)
        {
            var atual = contratos.FirstOrDefault(c => c.Status == LicenseContractStatus.Preparation)
                ?? contratos.OrderByDescending(c => c.CreatedAt).FirstOrDefault()
                ?? throw new CommercialNotFoundException("Contrato");
            var todos = (await _store.ListHistoryAsync(atual.Id, cancellationToken)).OrderBy(h => h.Sequence).Select(ToView).ToList();
            return new ContractHistoryView(atual.Id, null, null, todos, Array.Empty<ConditionView>());
        }

        // E072A-04-03 — o RECORTE da data vale também para a escolha do contrato: entre os que já tinham registro até a data, o que estava em preparação NAQUELA data (o último registro dele até a data não é o
        // descarte); se todos já estavam descartados, o mais recente deles. Um preparatório criado depois da data não aparece, e um descartado e substituído depois da data é o que vale para ela.
        var candidatos = new List<(LicenseContract Contrato, IReadOnlyList<ContractHistoryEntry> AteAData)>();
        foreach (var c in contratos)
        {
            var ateAData = (await _store.ListHistoryAsync(c.Id, cancellationToken)).Where(h => h.RecordedOn <= data).OrderBy(h => h.Sequence).ToList();
            if (ateAData.Count > 0)
            {
                candidatos.Add((c, ateAData));
            }
        }

        if (candidatos.Count == 0)
        {
            throw new CommercialNotFoundException("Contrato na data");
        }

        var abertosNaData = candidatos.Where(x => x.AteAData[^1].Kind != "contract.discarded").OrderByDescending(x => x.Contrato.CreatedAt).ToList();
        var escolhido = abertosNaData.Count > 0 ? abertosNaData[0] : candidatos.OrderByDescending(x => x.AteAData[^1].OccurredAt).First();
        var (contrato, registradosAteAData) = escolhido;

        // (1) O REGISTRADO até a data: as entradas do histórico com data comercial ≤ data, com o instantâneo de então.
        var registrados = registradosAteAData.Select(ToView).ToList();

        // O estado do contrato NAQUELA data é o do último instantâneo gravado até ela (quantidade e versão nunca mudam retroativamente).
        var ultimo = registradosAteAData[^1];
        var estado = JsonSerializer.Deserialize<SnapshotState>(ultimo.Snapshot, CommercialCalculation.SnapshotJson)
            ?? throw new InvalidOperationException("Instantâneo do histórico comercial ilegível.");

        // (3) As FUTURAS conhecidas na data: SÓ o que o último instantâneo até a data conhecia (validade e situação de então). Encerramentos, cancelamentos e condições registrados depois não aparecem.
        var futuras = (estado.Conditions ?? new List<ConditionView>())
            .Where(k => k.Status == nameof(SpecialConditionStatus.Registered) && k.ValidFrom > data)
            .Select(k => k with { Phase = "Future" })
            .OrderBy(k => k.ValidFrom)
            .ToList();

        // (2) O EFETIVO na data segundo o conhecimento ATUAL: o estado do contrato na data e a condição que hoje se sabe vigente no mês da data (inclui correções registradas depois, que valem para a data).
        ContractAsOfView? efetivo = null;
        if (estado.Status != nameof(LicenseContractStatus.Discarded))
        {
            var (versao, faixas) = await LoadVersionAsync(estado.PriceTableVersionId, cancellationToken);
            var condicoes = await _store.ListConditionsAsync(contrato.Id, cancellationToken);
            var vigente = condicoes.FirstOrDefault(c => c.IsEffectiveOn(new DateOnly(data.Year, data.Month, 1)));
            var calculo = CommercialCalculation.Calculate(faixas, estado.LicensedQuantity, vigente?.Terms, contrato.CurrencyCode, versao.MinimumQuantity);
            efetivo = new ContractAsOfView(data, estado.LicensedQuantity, estado.PriceTableVersionId, vigente is null ? null : ToView(vigente, hoje), calculo.View);
        }

        return new ContractHistoryView(contrato.Id, data, efetivo, registrados, futuras);
    }

    /// <summary>As partes do instantâneo do histórico que a consulta por data reaproveita (o instantâneo é gravado por <see cref="RecordHistoryAsync"/>).</summary>
    private sealed record SnapshotState(string Status, int LicensedQuantity, Guid PriceTableVersionId, List<ConditionView>? Conditions);

    // Contrato

    public async Task<CompanyContractView> PrepareAsync(string slug, Guid versionId, int quantity, DateOnly plannedStart, DateOnly? plannedEnd, bool confirmed, string? reason, CancellationToken cancellationToken = default)
    {
        CommercialReasons.RequireConfirmation(confirmed);
        var motivo = CommercialReasons.Require(CommercialOperation.PrepareContract, reason);
        var empresa = await ResolveAsync(slug, cancellationToken);
        await _authority.RunAsync(Permission.PlatformContractManage, CommercialAuditOperations.ContractPrepare, empresa.TenantId.Value.ToString(), async (contexto, ct) =>
        {
            var (versao, tabela, faixas) = await LoadPublishedAsync(versionId, ct);
            _ = CommercialCalculation.Calculate(faixas, quantity, null, tabela.CurrencyCode, versao.MinimumQuantity); // valida a quantidade contra a tabela (H12)
            if (await _store.FindOpenContractAsync(empresa.TenantId.Value, true, ct) is not null)
            {
                throw CommercialException.Conflict(CommercialErrors.ContractExists, "A empresa já tem um contrato em preparação.");
            }

            var contrato = LicenseContract.Prepare(empresa.TenantId.Value, versao, tabela.CurrencyCode, quantity, plannedStart, plannedEnd, _clock.UtcNow, contexto.Principal?.UserId);
            await _store.AddContractAsync(contrato, ct);
            await RecordHistoryAsync(contexto, contrato, "contract.prepared", motivo, null, ct);
            await _authority.RecordAsync(contexto, CommercialAuditOperations.ContractPrepare, "license-contract", contrato.Id.ToString(), motivo, ct);
            return true;
        }, cancellationToken);
        return await BuildAsync(empresa, cancellationToken);
    }

    /// <summary>
    /// Altera quantidade, versão e datas planejadas. Revisão expressa exigida: desconto fixo vigente/futuro que ficaria acima do bruto (H05) ⇒ 422, condição preservada; mudança de quantidade com negociada vigente/futura (H06) ⇒ exige
    /// <paramref name="negotiatedReview"/> (<c>keep</c>, ou <c>replace</c> com novo valor: a atual se encerra no fim do mês corrente — ou é cancelada, se ainda não começou — e a nova vale a partir do mês seguinte).
    /// </summary>
    public async Task<CompanyContractView> ChangeAsync(
        string slug, Guid versionId, int quantity, DateOnly plannedStart, PlannedEndDateChange plannedEnd, int revision, NegotiatedFeeReview? negotiatedReview, bool confirmed, string? reason, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(plannedEnd);
        CommercialReasons.RequireConfirmation(confirmed);
        var motivo = CommercialReasons.Require(CommercialOperation.ChangeContract, reason);
        var empresa = await ResolveAsync(slug, cancellationToken);

        // E072A-04-01 (H17, H21): substituir a mensalidade negociada altera condições especiais (encerra ou cancela a atual e registra a nova). Isso exige TAMBÉM a permissão de descontos e condições, na borda e
        // relida sob a trava; "manter" não altera condição alguma e fica só com a permissão de contrato.
        var substituiNegociada = string.Equals(negotiatedReview?.Mode?.Trim(), "replace", StringComparison.Ordinal);
        var exigidas = substituiNegociada
            ? new[] { Permission.PlatformContractManage, Permission.PlatformDiscountManage }
            : new[] { Permission.PlatformContractManage };
        await _authority.RunAsync(exigidas, CommercialAuditOperations.ContractChange, empresa.TenantId.Value.ToString(), async (contexto, ct) =>
        {
            var contrato = await RequireOpenAsync(empresa, ct);
            RequireRevision(contrato.Revision, revision);
            var (versao, tabela, faixas) = await LoadPublishedAsync(versionId, ct);
            if (!string.Equals(tabela.CurrencyCode, contrato.CurrencyCode, StringComparison.Ordinal))
            {
                throw new CommercialException(CommercialErrors.CurrencyMismatch, "A versão escolhida é de outra moeda.");
            }

            var calculo = CommercialCalculation.Calculate(faixas, quantity, null, contrato.CurrencyCode, versao.MinimumQuantity);
            var hoje = _clock.Today();
            var condicoes = await _store.ListConditionsAsync(contrato.Id, ct);
            var vivas = condicoes.Where(c => c.Status == SpecialConditionStatus.Registered && (c.ValidUntil is null || c.ValidUntil.Value > hoje)).ToList();

            if (vivas.FirstOrDefault(c => c.Kind == SpecialConditionKind.FixedDiscount && c.Amount > calculo.Table.Reference) is not null)
            {
                throw new CommercialException(CommercialErrors.ReviewRequiredFixedDiscount, "Com esta alteração o desconto fixo ficaria acima do valor bruto: revise a condição (encerre ou substitua) antes de alterar.");
            }

            var agora = _clock.UtcNow;
            string? revisao = null;
            var eventosDeCondicao = new List<(string Operation, Guid ConditionId)>();
            if (quantity != contrato.LicensedQuantity && vivas.FirstOrDefault(c => c.Kind == SpecialConditionKind.NegotiatedFee) is { } negociada)
            {
                var modo = negotiatedReview?.Mode?.Trim();
                if (modo is not ("keep" or "replace"))
                {
                    throw new CommercialException(CommercialErrors.ReviewRequiredNegotiatedFee, "A empresa tem mensalidade negociada: informe a revisão expressa (manter ou substituir o valor) para alterar a quantidade.");
                }

                revisao = modo;
                if (modo == "replace")
                {
                    var novo = new NegotiatedFeeTerms(CommercialDecimal.ParseMoney(negotiatedReview!.Amount, "nova mensalidade negociada"));
                    MonthlyComposer.ValidateTerms(novo);
                    var fimAnterior = negociada.ValidUntil;
                    var inicioDaNova = CommercialPeriod.FirstOfNextMonth(hoje);
                    if (negociada.ValidFrom >= inicioDaNova)
                    {
                        // Ainda não começou: é cancelada e a nova ocupa exatamente o mesmo período.
                        inicioDaNova = negociada.ValidFrom;
                        negociada.Cancel(hoje, agora, contexto.Principal?.UserId);
                        eventosDeCondicao.Add((CommercialAuditOperations.ConditionCancel, negociada.Id));
                    }
                    else if (fimAnterior != inicioDaNova)
                    {
                        // Em vigor: encerra no fim do mês corrente; a nova vale a partir do mês seguinte, até o fim que a anterior já tinha (se havia).
                        negociada.ScheduleEnd(inicioDaNova, hoje, agora, contexto.Principal?.UserId);
                        eventosDeCondicao.Add((CommercialAuditOperations.ConditionScheduleEnd, negociada.Id));
                    }

                    await _store.SaveChangesAsync(ct);
                    if (fimAnterior is { } fim && fim <= inicioDaNova)
                    {
                        throw new CommercialException(CommercialErrors.ConditionAlignment, "A mensalidade negociada atual já se encerra no fim deste mês: registre a nova condição diretamente.");
                    }

                    var nova = SpecialCondition.Register(contrato, novo, inicioDaNova, fimAnterior, hoje, agora, contexto.Principal?.UserId);
                    var outras = (await _store.ListConditionsAsync(contrato.Id, ct)).Where(c => c.Id != negociada.Id && c.Status == SpecialConditionStatus.Registered);
                    if (outras.Any(c => SpecialCondition.Overlaps(c.ValidFrom, c.ValidUntil, nova.ValidFrom, nova.ValidUntil)))
                    {
                        throw CommercialException.Conflict(CommercialErrors.ConditionOverlap, "A nova mensalidade negociada sobreporia outra condição registrada.");
                    }

                    await _store.AddConditionAsync(nova, ct);
                    eventosDeCondicao.Add((CommercialAuditOperations.ConditionRegister, nova.Id));
                }
            }

            // E072A-04-05: o término planejado só muda por alteração ou remoção EXPRESSA; omitido, preserva o gravado (lido sob a trava da linha).
            contrato.Change(versao, quantity, plannedStart, plannedEnd.Apply(contrato.PlannedEndDate), agora, contexto.Principal?.UserId);
            await _store.SaveChangesAsync(ct);
            var detalhe = string.Join(';', new[] { revisao is null ? null : "negotiated-fee:" + revisao, "planned-end:" + plannedEnd.Mode }.Where(d => d is not null));
            await RecordHistoryAsync(contexto, contrato, "contract.changed", motivo, detalhe, ct);
            await _authority.RecordAsync(contexto, CommercialAuditOperations.ContractChange, "license-contract", contrato.Id.ToString(), motivo, ct);
            if (revisao is not null)
            {
                await _authority.RecordAsync(contexto, CommercialAuditOperations.ExpressReview, "license-contract", contrato.Id.ToString(), CommercialReasons.ExpressReviewDerivedReason, ct);
            }

            // As condições alteradas pela substituição aparecem na auditoria como as operações de condição que são (mesma transação), com o motivo da revisão expressa de que derivam (P3, H19).
            foreach (var (operacao, condicaoId) in eventosDeCondicao)
            {
                await _authority.RecordAsync(contexto, operacao, "special-condition", condicaoId.ToString(), CommercialReasons.ExpressReviewDerivedReason, ct);
            }

            return true;
        }, cancellationToken);
        return await BuildAsync(empresa, cancellationToken);
    }

    public async Task<CompanyContractView> DiscardAsync(string slug, int revision, bool confirmed, string? reason, CancellationToken cancellationToken = default)
    {
        CommercialReasons.RequireConfirmation(confirmed);
        var motivo = CommercialReasons.Require(CommercialOperation.DiscardContract, reason);
        var empresa = await ResolveAsync(slug, cancellationToken);
        await _authority.RunAsync(Permission.PlatformContractManage, CommercialAuditOperations.ContractDiscard, empresa.TenantId.Value.ToString(), async (contexto, ct) =>
        {
            var contrato = await RequireOpenAsync(empresa, ct);
            RequireRevision(contrato.Revision, revision);
            contrato.Discard(_clock.UtcNow, contexto.Principal?.UserId);
            await _store.SaveChangesAsync(ct);
            await RecordHistoryAsync(contexto, contrato, "contract.discarded", motivo, null, ct);
            await _authority.RecordAsync(contexto, CommercialAuditOperations.ContractDiscard, "license-contract", contrato.Id.ToString(), motivo, ct);
            return true;
        }, cancellationToken);
        return await BuildAsync(empresa, cancellationToken);
    }

    // Condições especiais

    public async Task<CompanyContractView> RegisterConditionAsync(string slug, string? kind, string? value, DateOnly validFrom, DateOnly? validUntil, bool confirmed, string? reason, CancellationToken cancellationToken = default)
    {
        CommercialReasons.RequireConfirmation(confirmed);
        var motivo = CommercialReasons.Require(CommercialOperation.RegisterCondition, reason);
        var termos = CommercialCalculation.ParseTerms(kind, value);
        var empresa = await ResolveAsync(slug, cancellationToken);
        await _authority.RunAsync(Permission.PlatformDiscountManage, CommercialAuditOperations.ConditionRegister, empresa.TenantId.Value.ToString(), async (contexto, ct) =>
        {
            // A trava da LINHA do contrato vem antes de ler as condições (e o gatilho do banco faz o mesmo): duas condições sobrepostas nunca entram juntas.
            var contrato = await RequireOpenAsync(empresa, ct);
            var hoje = _clock.Today();
            var condicao = SpecialCondition.Register(contrato, termos, validFrom, validUntil, hoje, _clock.UtcNow, contexto.Principal?.UserId);
            var existentes = await _store.ListConditionsAsync(contrato.Id, ct);
            if (existentes.Any(c => c.Status == SpecialConditionStatus.Registered && SpecialCondition.Overlaps(c.ValidFrom, c.ValidUntil, condicao.ValidFrom, condicao.ValidUntil)))
            {
                throw CommercialException.Conflict(CommercialErrors.ConditionOverlap, "Já existe condição especial registrada neste período: encerre a atual antes (uma condição por vez; a negociada não acumula com desconto).");
            }

            if (termos is FixedDiscountTerms fixo)
            {
                var (versao, faixas) = await LoadVersionAsync(contrato.PriceTableVersionId, ct);
                var bruto = PriceCalculator.Compute(faixas, contrato.LicensedQuantity).Reference;
                _ = versao;
                if (fixo.Amount > bruto)
                {
                    throw new CommercialException(CommercialErrors.ReviewRequiredFixedDiscount, "O desconto fixo não pode ser maior que o valor bruto do contrato.");
                }
            }

            await _store.AddConditionAsync(condicao, ct);
            await RecordHistoryAsync(contexto, contrato, "condition.registered", motivo, condicao.Id.ToString(), ct);
            await _authority.RecordAsync(contexto, CommercialAuditOperations.ConditionRegister, "special-condition", condicao.Id.ToString(), motivo, ct);
            return true;
        }, cancellationToken);
        return await BuildAsync(empresa, cancellationToken);
    }

    public async Task<CompanyContractView> ScheduleConditionEndAsync(string slug, Guid conditionId, DateOnly validUntil, bool confirmed, string? reason, CancellationToken cancellationToken = default)
    {
        CommercialReasons.RequireConfirmation(confirmed);
        var motivo = CommercialReasons.Require(CommercialOperation.ScheduleConditionEnd, reason);
        var empresa = await ResolveAsync(slug, cancellationToken);
        await _authority.RunAsync(Permission.PlatformDiscountManage, CommercialAuditOperations.ConditionScheduleEnd, conditionId.ToString(), async (contexto, ct) =>
        {
            var contrato = await RequireOpenAsync(empresa, ct);
            var condicao = await _store.FindConditionAsync(contrato.Id, conditionId, ct) ?? throw new CommercialNotFoundException("Condição");
            condicao.ScheduleEnd(validUntil, _clock.Today(), _clock.UtcNow, contexto.Principal?.UserId);
            await _store.SaveChangesAsync(ct);
            await RecordHistoryAsync(contexto, contrato, "condition.end-scheduled", motivo, condicao.Id.ToString(), ct);
            await _authority.RecordAsync(contexto, CommercialAuditOperations.ConditionScheduleEnd, "special-condition", condicao.Id.ToString(), motivo, ct);
            return true;
        }, cancellationToken);
        return await BuildAsync(empresa, cancellationToken);
    }

    public async Task<CompanyContractView> CancelConditionAsync(string slug, Guid conditionId, bool confirmed, string? reason, CancellationToken cancellationToken = default)
    {
        CommercialReasons.RequireConfirmation(confirmed);
        var motivo = CommercialReasons.Require(CommercialOperation.CancelCondition, reason);
        var empresa = await ResolveAsync(slug, cancellationToken);
        await _authority.RunAsync(Permission.PlatformDiscountManage, CommercialAuditOperations.ConditionCancel, conditionId.ToString(), async (contexto, ct) =>
        {
            var contrato = await RequireOpenAsync(empresa, ct);
            var condicao = await _store.FindConditionAsync(contrato.Id, conditionId, ct) ?? throw new CommercialNotFoundException("Condição");
            condicao.Cancel(_clock.Today(), _clock.UtcNow, contexto.Principal?.UserId);
            await _store.SaveChangesAsync(ct);
            await RecordHistoryAsync(contexto, contrato, "condition.cancelled", motivo, condicao.Id.ToString(), ct);
            await _authority.RecordAsync(contexto, CommercialAuditOperations.ConditionCancel, "special-condition", condicao.Id.ToString(), motivo, ct);
            return true;
        }, cancellationToken);
        return await BuildAsync(empresa, cancellationToken);
    }

    // Internos

    /// <summary>A empresa-alvo pelo registro do Tenancy (antes da trava). O tenant técnico não é licenciável (H16).</summary>
    public async Task<TenantInfo> ResolveAsync(string slug, CancellationToken cancellationToken)
    {
        var empresa = await _tenants.FindBySlugAsync((slug ?? string.Empty).Trim(), cancellationToken) ?? throw new CommercialNotFoundException("Empresa");
        if (empresa.Kind == TenantKind.Platform)
        {
            throw new CommercialException(CommercialErrors.PlatformTenantNotLicensable, "O tenant técnico da plataforma não recebe contrato comercial.");
        }

        return empresa;
    }

    private async Task<LicenseContract> RequireOpenAsync(TenantInfo empresa, CancellationToken cancellationToken) =>
        await _store.FindOpenContractAsync(empresa.TenantId.Value, true, cancellationToken) ?? throw new CommercialNotFoundException("Contrato em preparação");

    private async Task<(PriceTableVersion Version, PriceTable Table, IReadOnlyList<PriceBand> Bands)> LoadPublishedAsync(Guid versionId, CancellationToken cancellationToken)
    {
        var versao = await _store.FindVersionAsync(versionId, false, cancellationToken) ?? throw new CommercialNotFoundException("Versão");
        if (!versao.IsPublished)
        {
            throw new CommercialException(CommercialErrors.VersionNotPublished, "O contrato só pode usar uma versão publicada.");
        }

        var tabela = await _store.FindTableAsync(versao.TableId, false, cancellationToken) ?? throw new CommercialNotFoundException("Tabela");
        tabela.RequireActive();
        var faixas = (await _store.ListBandsAsync(versao.Id, cancellationToken)).OrderBy(b => b.Ordinal).Select(b => b.ToBand()).ToList();
        return (versao, tabela, faixas);
    }

    private async Task<(PriceTableVersion Version, IReadOnlyList<PriceBand> Bands)> LoadVersionAsync(Guid versionId, CancellationToken cancellationToken)
    {
        var versao = await _store.FindVersionAsync(versionId, false, cancellationToken) ?? throw new CommercialNotFoundException("Versão");
        var faixas = (await _store.ListBandsAsync(versao.Id, cancellationToken)).OrderBy(b => b.Ordinal).Select(b => b.ToBand()).ToList();
        return (versao, faixas);
    }

    /// <summary>A data de referência do contrato: o início planejado, ou hoje se ele já passou. A condição considerada é a vigente no dia 1 do mês dessa data (R-C7).</summary>
    private static DateOnly ReferenceDate(LicenseContract contrato, DateOnly hoje) => contrato.PlannedStartDate > hoje ? contrato.PlannedStartDate : hoje;

    private async Task RecordHistoryAsync(RequestContext contexto, LicenseContract contrato, string kind, string? reason, string? detail, CancellationToken cancellationToken)
    {
        var hoje = _clock.Today();
        var (versao, faixas) = await LoadVersionAsync(contrato.PriceTableVersionId, cancellationToken);
        var condicoes = await _store.ListConditionsAsync(contrato.Id, cancellationToken);
        var referencia = ReferenceDate(contrato, hoje);
        var vigente = condicoes.FirstOrDefault(c => c.IsEffectiveOn(new DateOnly(referencia.Year, referencia.Month, 1)));
        var calculo = CommercialCalculation.Calculate(faixas, contrato.LicensedQuantity, vigente?.Terms, contrato.CurrencyCode, versao.MinimumQuantity);
        var instantaneo = new
        {
            status = contrato.Status.ToString(),
            licensedQuantity = contrato.LicensedQuantity,
            priceTableId = contrato.PriceTableId,
            priceTableVersionId = contrato.PriceTableVersionId,
            versionNumber = versao.VersionNumber,
            compositionHash = versao.CompositionHash,
            currency = contrato.CurrencyCode,
            plannedStartDate = contrato.PlannedStartDate,
            plannedEndDate = contrato.PlannedEndDate,
            referenceDate = referencia,
            condition = vigente is null ? null : ToView(vigente, hoje),
            conditions = condicoes.Select(c => ToView(c, hoje)).ToList(),
            calculation = calculo.View,
            signals = calculo.Signals,
            detail,
        };

        var sequencia = await _store.NextHistorySequenceAsync(contrato.Id, cancellationToken);
        var entrada = ContractHistoryEntry.Create(
            contrato, sequencia, kind, hoje, _clock.TimeZoneId, versao.CompositionHash, JsonSerializer.Serialize(instantaneo, CommercialCalculation.SnapshotJson), contexto.Principal?.UserId, reason, _clock.UtcNow);
        await _store.AddHistoryAsync(entrada, cancellationToken);
    }

    private async Task<CompanyContractView> BuildAsync(TenantInfo empresa, CancellationToken cancellationToken)
    {
        var hoje = _clock.Today();
        var todos = await _store.ListContractsAsync(empresa.TenantId.Value, cancellationToken);
        var aberto = todos.FirstOrDefault(c => c.Status == LicenseContractStatus.Preparation);
        ContractView? visao = null;
        if (aberto is not null)
        {
            var versao = await _store.FindVersionAsync(aberto.PriceTableVersionId, false, cancellationToken) ?? throw new CommercialNotFoundException("Versão");
            var tabela = await _store.FindTableAsync(aberto.PriceTableId, false, cancellationToken) ?? throw new CommercialNotFoundException("Tabela");
            var faixas = (await _store.ListBandsAsync(versao.Id, cancellationToken)).OrderBy(b => b.Ordinal).Select(b => b.ToBand()).ToList();
            var condicoes = await _store.ListConditionsAsync(aberto.Id, cancellationToken);
            var referencia = ReferenceDate(aberto, hoje);
            var vigente = condicoes.FirstOrDefault(c => c.IsEffectiveOn(new DateOnly(referencia.Year, referencia.Month, 1)));
            var calculo = CommercialCalculation.Calculate(faixas, aberto.LicensedQuantity, vigente?.Terms, aberto.CurrencyCode, versao.MinimumQuantity);
            visao = new ContractView(
                aberto.Id, aberto.CustomerTenantId, aberto.Status.ToString(), aberto.CurrencyCode, aberto.PriceTableId, tabela.Name, versao.Id, versao.VersionNumber, versao.CompositionHash, versao.MinimumQuantity,
                aberto.LicensedQuantity, aberto.PlannedStartDate, aberto.PlannedEndDate, aberto.CreatedAt, aberto.UpdatedAt, aberto.DiscardedAt, aberto.Revision,
                referencia, calculo.View, calculo.Signals, condicoes.OrderBy(c => c.ValidFrom).ThenBy(c => c.CreatedAt).Select(c => ToView(c, hoje)).ToList());
        }

        var anteriores = todos.Where(c => c.Status != LicenseContractStatus.Preparation).OrderByDescending(c => c.CreatedAt)
            .Select(c => new ContractSummaryView(c.Id, c.Status.ToString(), c.LicensedQuantity, c.CreatedAt, c.DiscardedAt)).ToList();
        return new CompanyContractView(empresa.Slug, empresa.TenantId.Value, visao, anteriores, hoje, _clock.TimeZoneId, PreparatoryNotice);
    }

    private static void RequireRevision(int current, int informed)
    {
        if (current != informed)
        {
            throw CommercialException.Conflict(CommercialErrors.Stale, "O contrato foi alterado por outra pessoa: recarregue e tente de novo.");
        }
    }

    public static ConditionView ToView(SpecialCondition c, DateOnly hoje)
    {
        var fase = c.Status == SpecialConditionStatus.Cancelled ? "Cancelled"
            : c.ValidFrom > hoje ? "Future"
            : c.ValidUntil is { } fim && fim <= hoje ? "Ended"
            : "Active";
        return new ConditionView(
            c.Id, c.Kind.ToString(), c.Percent is { } p ? CommercialDecimal.Percent(p) : null, c.Amount is { } a ? CommercialDecimal.Money(a) : null,
            c.ValidFrom, c.ValidUntil, c.Status.ToString(), fase, c.RecordedOn, c.CancelledOn, c.EndScheduledOn, c.Revision);
    }

    private static HistoryEntryView ToView(ContractHistoryEntry h)
    {
        using var documento = JsonDocument.Parse(h.Snapshot);
        return new HistoryEntryView(h.Id, h.Sequence, h.Kind, h.RecordedOn, h.CommercialTimeZone, h.CalculationRuleVersion, h.CompositionHash, h.ActorUserId, h.ReasonCode,
            h.ReasonCode is null ? null : CommercialReasons.Describe(h.ReasonCode), h.OccurredAt, documento.RootElement.Clone());
    }
}
