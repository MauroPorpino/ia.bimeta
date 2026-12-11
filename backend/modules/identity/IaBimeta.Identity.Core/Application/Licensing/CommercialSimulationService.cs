using System.Globalization;
using System.Text;
using IaBimeta.Identity.Domain.Licensing;
using IaBimeta.Identity.Domain.Licensing.Pricing;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Contracts.Queries;

namespace IaBimeta.Identity.Application.Licensing;

/// <summary>Uma condição hipotética informada na simulação (tipo + valor em cadeia decimal).</summary>
public sealed record ConditionInput(string? Kind, string? Value);

/// <summary>O cenário base de uma simulação: o contrato preparatório de uma empresa (<see cref="CompanySlug"/>) OU um cenário livre (versão + quantidade + condição).</summary>
public sealed record SimulationBase(string? CompanySlug, Guid? VersionId, int? Quantity, ConditionInput? Condition);

public sealed record ExpansionEventInput(int Quantity, DateOnly AvailabilityDate);

public sealed record VersionRefView(Guid TableId, string TableName, Guid VersionId, int VersionNumber, DateOnly EffectiveFrom, int MinimumQuantity, string? CompositionHash, string Currency);

public sealed record QuoteResult(VersionRefView Version, CalculationView Calculation, IReadOnlyList<CommercialSignal> Signals, bool HypotheticalCondition, string Fingerprint);

public sealed record ExpansionEventView(
    int Order, DateOnly AvailabilityDate, int PreviousQuantity, int NewQuantity, string PreviousMonthly, string NewMonthly, string Delta, int RemainingDays, int PeriodDays, string ProratedExact, string Prorated, bool NoIncrease,
    CalculationView After);

public sealed record ExpansionMonthView(DateOnly PeriodStart, DateOnly PeriodEnd, int PeriodDays, IReadOnlyList<ExpansionEventView> Events, string Total);

public sealed record ExpansionResult(VersionRefView Version, int InitialQuantity, CalculationView Initial, IReadOnlyList<ExpansionMonthView> Months, string GrandTotal, IReadOnlyList<CommercialSignal> Signals, bool HypotheticalNegotiatedFee, string Fingerprint);

public sealed record ReductionResult(VersionRefView Version, int CurrentQuantity, int NewQuantity, DateOnly EffectiveFrom, CalculationView Current, CalculationView Reduced, IReadOnlyList<CommercialSignal> Signals, bool HypotheticalNegotiatedFee, string Fingerprint);

public sealed record ReadjustmentItemView(string? CompanySlug, Guid? ContractId, int Quantity, string? ConditionKind, CalculationView Current, CalculationView Readjusted, string Difference, IReadOnlyList<CommercialSignal> Signals);

public sealed record ReadjustmentResult(string Mode, VersionRefView Source, VersionRefView Target, DateOnly EffectiveFrom, IReadOnlyList<ReadjustmentItemView> Items, string Fingerprint);

/// <summary>
/// B3 — simulações (DE-E07-H04 a H07, H09, H12, H20): cotação, ampliação (vários eventos), redução e reajuste individual e coletivo, com negociada hipotética. NADA é gravado (sem transação, sem trava, sem auditoria de escrita):
/// as simulações não provocam alteração contratual, financeira ou operacional. Cada resposta traz a impressão digital (SHA-256 dos insumos + versão da regra) para a 07.2B vincular uma aceitação, sem tabela de simulações agora.
/// </summary>
public sealed class CommercialSimulationService
{
    private readonly CommercialAuthority _authority;
    private readonly ILicensingStore _store;
    private readonly CommercialClock _clock;
    private readonly ITenantDirectory _tenants;
    private readonly ContractPreparationService _contracts;

    public CommercialSimulationService(CommercialAuthority authority, ILicensingStore store, CommercialClock clock, ITenantDirectory tenants, ContractPreparationService contracts)
    {
        _authority = authority;
        _store = store;
        _clock = clock;
        _tenants = tenants;
        _contracts = contracts;
    }

    public async Task<QuoteResult> QuoteAsync(Guid? versionId, Guid? tableId, DateOnly? date, int quantity, ConditionInput? condition, CancellationToken cancellationToken = default)
    {
        await _authority.RequireAsync(Permission.PlatformCommercialRead, "platform.commercial.simulation.quote", null, cancellationToken);
        var (versao, tabela, faixas) = await ResolveVersionAsync(versionId, tableId, date, cancellationToken);
        var termos = condition is null || string.IsNullOrWhiteSpace(condition.Kind) ? null : CommercialCalculation.ParseTerms(condition.Kind, condition.Value);
        var calculo = CommercialCalculation.Calculate(faixas, quantity, termos, tabela.CurrencyCode, versao.MinimumQuantity);
        var impressao = Fingerprint("quote", versao, quantity.ToString(CultureInfo.InvariantCulture), Terms(termos));
        return new QuoteResult(Ref(versao, tabela), calculo.View, calculo.Signals, termos is not null, impressao);
    }

    /// <summary>Ampliações: cada evento usa a mensalidade imediatamente anterior; proporcional = R((Δ × r) / n), com o dia da disponibilização incluído; um bloco por mês comercial (014.17, H07).</summary>
    public async Task<ExpansionResult> ExpansionAsync(SimulationBase scenario, IReadOnlyList<ExpansionEventInput>? events, string? hypotheticalNegotiatedFee, CancellationToken cancellationToken = default)
    {
        await _authority.RequireAsync(Permission.PlatformCommercialRead, "platform.commercial.simulation.expansion", scenario.CompanySlug, cancellationToken);
        var eventos = events ?? Array.Empty<ExpansionEventInput>();
        if (eventos.Count == 0 || eventos.Count > CommercialLimits.MaxExpansionEvents)
        {
            throw new CommercialException(CommercialErrors.TooManyEvents, $"Informe de 1 a {CommercialLimits.MaxExpansionEvents} eventos de ampliação.");
        }

        var (versao, tabela, faixas, quantidade, condicaoDe) = await ResolveScenarioAsync(scenario, cancellationToken);
        NegotiatedFeeTerms? hipotetica = string.IsNullOrWhiteSpace(hypotheticalNegotiatedFee) ? null : new NegotiatedFeeTerms(CommercialDecimal.ParseMoney(hypotheticalNegotiatedFee, "negociada hipotética"));
        if (hipotetica is not null)
        {
            MonthlyComposer.ValidateTerms(hipotetica);
        }

        var ordenados = eventos.Select((e, i) => (e, i)).OrderBy(x => x.e.AvailabilityDate).ThenBy(x => x.i).Select(x => x.e).ToList();
        var primeiraData = ordenados[0].AvailabilityDate;
        var inicial = CommercialCalculation.Calculate(faixas, quantidade, condicaoDe(primeiraData), tabela.CurrencyCode, versao.MinimumQuantity);

        var passos = new List<ExpansionStep>();
        var depois = new List<CommercialResult>();
        var sinais = new List<CommercialSignal>(inicial.Signals);
        var anteriorQ = quantidade;
        foreach (var evento in ordenados)
        {
            if (evento.Quantity <= anteriorQ)
            {
                throw new CommercialException(CommercialErrors.InvalidInput, "Cada ampliação precisa aumentar a quantidade em relação à anterior.");
            }

            var termos = hipotetica ?? condicaoDe(evento.AvailabilityDate);
            var resultado = CommercialCalculation.Calculate(faixas, evento.Quantity, termos, tabela.CurrencyCode, versao.MinimumQuantity);
            if (termos is NegotiatedFeeTerms && hipotetica is null)
            {
                sinais.Add(new CommercialSignal(CommercialErrors.ReviewRequiredNegotiatedFee, "Com mensalidade negociada a ampliação exige revisão expressa: a mensalidade não muda sozinha (informe uma negociada hipotética para simular)."));
            }

            // E072A-04-04: a mensalidade ANTERIOR é a da quantidade anterior com as condições do MÊS deste evento (não a nova mensalidade do evento anterior, que pode ser de outro mês, com outra condição). Assim o
            // proporcional reflete só o acréscimo de licenças. Com negociada hipotética, a partir do 2.º evento a anterior já é a negociada (a substituição aconteceu no 1.º).
            var termosAnteriores = hipotetica is not null && passos.Count > 0 ? hipotetica : condicaoDe(evento.AvailabilityDate);
            var anteriorMensal = CommercialCalculation.Calculate(faixas, anteriorQ, termosAnteriores, tabela.CurrencyCode, versao.MinimumQuantity).Composition.Monthly;
            passos.Add(new ExpansionStep(evento.AvailabilityDate, resultado.Composition.Monthly, anteriorMensal));
            depois.Add(resultado);
            anteriorQ = evento.Quantity;
        }

        var blocos = ExpansionCalculator.Compute(inicial.Composition.Monthly, passos);
        var meses = new List<ExpansionMonthView>();
        var indice = 0;
        var quantidadeAnterior = quantidade;
        foreach (var bloco in blocos)
        {
            var visoes = new List<ExpansionEventView>();
            foreach (var r in bloco.Events)
            {
                var evento = ordenados[indice];
                if (r.NoIncrease)
                {
                    sinais.Add(new CommercialSignal("commercial.no-increase", $"A ampliação de {evento.AvailabilityDate:dd/MM/yyyy} não aumenta a mensalidade: sem proporcional e sem restituição."));
                }

                visoes.Add(new ExpansionEventView(
                    indice + 1, r.AvailabilityDate, quantidadeAnterior, evento.Quantity, CommercialDecimal.Money(r.PreviousMonthly), CommercialDecimal.Money(r.NewMonthly), CommercialDecimal.Money(r.Delta),
                    r.RemainingDays, r.PeriodDays, CommercialDecimal.Exact(r.Exact), CommercialDecimal.Money(r.Amount), r.NoIncrease, depois[indice].View));
                quantidadeAnterior = evento.Quantity;
                indice++;
            }

            meses.Add(new ExpansionMonthView(bloco.Period.Start, bloco.Period.End, bloco.Period.Days, visoes, CommercialDecimal.Money(bloco.Total)));
        }

        var total = blocos.Sum(b => b.Total);
        var insumos = string.Join(";", ordenados.Select(e => $"{e.Quantity}@{e.AvailabilityDate:yyyy-MM-dd}"));
        var impressao = Fingerprint("expansion", versao, $"{quantidade}|{Terms(condicaoDe(primeiraData))}|{insumos}|{Terms(hipotetica)}", scenario.CompanySlug ?? string.Empty);
        return new ExpansionResult(Ref(versao, tabela), quantidade, inicial.View, meses, CommercialDecimal.Money(total), sinais.DistinctBy(s => s.Message).ToList(), hipotetica is not null, impressao);
    }

    /// <summary>Redução: a nova mensalidade vale a partir do dia 1 do mês comercial seguinte; sem proporcional e sem restituição (014.8, 014.17); sinais de revisão (H05, H06).</summary>
    public async Task<ReductionResult> ReductionAsync(SimulationBase scenario, int newQuantity, string? hypotheticalNegotiatedFee, CancellationToken cancellationToken = default)
    {
        await _authority.RequireAsync(Permission.PlatformCommercialRead, "platform.commercial.simulation.reduction", scenario.CompanySlug, cancellationToken);
        var (versao, tabela, faixas, quantidade, condicaoDe) = await ResolveScenarioAsync(scenario, cancellationToken);
        if (newQuantity >= quantidade)
        {
            throw new CommercialException(CommercialErrors.InvalidInput, "A redução precisa diminuir a quantidade atual.");
        }

        var hoje = _clock.Today();
        var efeito = CommercialPeriod.FirstOfNextMonth(hoje);
        NegotiatedFeeTerms? hipotetica = string.IsNullOrWhiteSpace(hypotheticalNegotiatedFee) ? null : new NegotiatedFeeTerms(CommercialDecimal.ParseMoney(hypotheticalNegotiatedFee, "negociada hipotética"));
        var atual = CommercialCalculation.Calculate(faixas, quantidade, condicaoDe(hoje), tabela.CurrencyCode, versao.MinimumQuantity);
        var termosNovos = hipotetica ?? condicaoDe(efeito);
        var reduzida = CommercialCalculation.Calculate(faixas, newQuantity, termosNovos, tabela.CurrencyCode, versao.MinimumQuantity);
        var sinais = new List<CommercialSignal>(reduzida.Signals);
        if (termosNovos is NegotiatedFeeTerms && hipotetica is null)
        {
            sinais.Add(new CommercialSignal(CommercialErrors.ReviewRequiredNegotiatedFee, "Com mensalidade negociada a redução exige revisão expressa: a mensalidade não muda sozinha."));
        }

        var impressao = Fingerprint("reduction", versao, $"{quantidade}|{newQuantity}|{efeito:yyyy-MM-dd}|{Terms(termosNovos)}", scenario.CompanySlug ?? string.Empty);
        return new ReductionResult(Ref(versao, tabela), quantidade, newQuantity, efeito, atual.View, reduzida.View, sinais, hipotetica is not null, impressao);
    }

    /// <summary>
    /// Reajuste (H09): individual (uma empresa ou cenário) ou coletivo (todos os contratos preparatórios de uma versão de origem); a data de efeito é o DIA 1 de um mês civil FUTURO (senão 422); nunca retroativo; condições respeitadas
    /// (a negociada permanece e mostra a nova referência). Só simulação: a efetivação e a programação persistida são da 07.2B.
    /// </summary>
    public async Task<ReadjustmentResult> ReadjustmentAsync(SimulationBase? scenario, Guid? sourceVersionId, Guid targetVersionId, DateOnly effectiveFrom, CancellationToken cancellationToken = default)
    {
        await _authority.RequireAsync(Permission.PlatformCommercialRead, "platform.commercial.simulation.readjustment", scenario?.CompanySlug, cancellationToken);
        var hoje = _clock.Today();
        if (!CommercialPeriod.IsFirstOfMonth(effectiveFrom) || effectiveFrom < CommercialPeriod.FirstOfNextMonth(hoje))
        {
            throw new CommercialException(CommercialErrors.ReadjustmentDate, "O reajuste só pode valer a partir do dia 1 de um mês civil futuro.");
        }

        var (destino, tabelaDestino, faixasDestino) = await LoadAsync(targetVersionId, cancellationToken);
        var itens = new List<ReadjustmentItemView>();
        VersionRefView origemRef;
        string modo;
        if (scenario is not null && (scenario.CompanySlug is not null || scenario.VersionId is not null))
        {
            modo = "individual";
            var (versao, tabela, faixas, quantidade, condicaoDe) = await ResolveScenarioAsync(scenario, cancellationToken);
            RequireSameCurrency(tabela, tabelaDestino);
            origemRef = Ref(versao, tabela);
            itens.Add(Item(scenario.CompanySlug, null, quantidade, condicaoDe(effectiveFrom), faixas, versao, faixasDestino, destino, tabela.CurrencyCode));
        }
        else if (sourceVersionId is { } origemId)
        {
            modo = "collective";
            var (versao, tabela, faixas) = await LoadAsync(origemId, cancellationToken);
            RequireSameCurrency(tabela, tabelaDestino);
            origemRef = Ref(versao, tabela);
            foreach (var contrato in await _store.ListPreparationContractsByVersionAsync(origemId, cancellationToken))
            {
                var condicoes = await _store.ListConditionsAsync(contrato.Id, cancellationToken);
                var termos = condicoes.FirstOrDefault(c => c.IsEffectiveOn(effectiveFrom))?.Terms;
                var empresa = await _tenants.FindByIdAsync(new TenantId(contrato.CustomerTenantId), cancellationToken);
                itens.Add(Item(empresa?.Slug, contrato.Id, contrato.LicensedQuantity, termos, faixas, versao, faixasDestino, destino, tabela.CurrencyCode));
            }
        }
        else
        {
            throw new CommercialException(CommercialErrors.InvalidInput, "Informe a empresa ou o cenário (reajuste individual) ou a versão de origem (reajuste coletivo).");
        }

        var insumos = string.Join(";", itens.Select(i => $"{i.ContractId}|{i.Quantity}|{i.ConditionKind}"));
        var impressao = Fingerprint("readjustment", destino, $"{origemRef.VersionId}|{effectiveFrom:yyyy-MM-dd}|{modo}", insumos);
        return new ReadjustmentResult(modo, origemRef, Ref(destino, tabelaDestino), effectiveFrom, itens, impressao);
    }

    // Internos

    private static ReadjustmentItemView Item(string? slug, Guid? contractId, int quantity, ConditionTerms? terms, IReadOnlyList<PriceBand> faixasOrigem, PriceTableVersion origem, IReadOnlyList<PriceBand> faixasDestino, PriceTableVersion destino, string moeda)
    {
        var atual = CommercialCalculation.Calculate(faixasOrigem, quantity, terms, moeda, origem.MinimumQuantity);
        var novo = CommercialCalculation.Calculate(faixasDestino, quantity, terms, moeda, destino.MinimumQuantity);
        return new ReadjustmentItemView(slug, contractId, quantity, terms switch { null => null, PercentDiscountTerms => "PercentDiscount", FixedDiscountTerms => "FixedDiscount", _ => "NegotiatedFee" },
            atual.View, novo.View, CommercialDecimal.Money(novo.Composition.Monthly - atual.Composition.Monthly), novo.Signals);
    }

    private static void RequireSameCurrency(PriceTable a, PriceTable b)
    {
        if (!string.Equals(a.CurrencyCode, b.CurrencyCode, StringComparison.Ordinal))
        {
            throw new CommercialException(CommercialErrors.CurrencyMismatch, "As versões de origem e de destino são de moedas diferentes.");
        }
    }

    /// <summary>O cenário: a empresa (contrato preparatório, versão, quantidade e a condição VIGENTE no dia 1 do mês de cada data) ou um cenário livre.</summary>
    private async Task<(PriceTableVersion Version, PriceTable Table, IReadOnlyList<PriceBand> Bands, int Quantity, Func<DateOnly, ConditionTerms?> ConditionAt)> ResolveScenarioAsync(
        SimulationBase scenario, CancellationToken cancellationToken)
    {
        if (!string.IsNullOrWhiteSpace(scenario.CompanySlug))
        {
            var empresa = await _contracts.ResolveAsync(scenario.CompanySlug, cancellationToken);
            var contrato = await _store.FindOpenContractAsync(empresa.TenantId.Value, false, cancellationToken) ?? throw new CommercialNotFoundException("Contrato em preparação");
            var (versao, tabela, faixas) = await LoadAsync(contrato.PriceTableVersionId, cancellationToken);
            var condicoes = await _store.ListConditionsAsync(contrato.Id, cancellationToken);
            return (versao, tabela, faixas, contrato.LicensedQuantity, d => condicoes.FirstOrDefault(c => c.IsEffectiveOn(new DateOnly(d.Year, d.Month, 1)))?.Terms);
        }

        if (scenario.VersionId is not { } versaoId || scenario.Quantity is not { } quantidade)
        {
            throw new CommercialException(CommercialErrors.InvalidInput, "Informe a empresa ou a versão e a quantidade do cenário.");
        }

        var (v, t, f) = await LoadAsync(versaoId, cancellationToken);
        var termos = scenario.Condition is null || string.IsNullOrWhiteSpace(scenario.Condition.Kind) ? null : CommercialCalculation.ParseTerms(scenario.Condition.Kind, scenario.Condition.Value);
        return (v, t, f, quantidade, _ => termos);
    }

    private async Task<(PriceTableVersion Version, PriceTable Table, IReadOnlyList<PriceBand> Bands)> ResolveVersionAsync(Guid? versionId, Guid? tableId, DateOnly? date, CancellationToken cancellationToken)
    {
        if (versionId is { } id)
        {
            return await LoadAsync(id, cancellationToken);
        }

        if (tableId is not { } tabelaId)
        {
            throw new CommercialException(CommercialErrors.InvalidInput, "Informe a versão, ou a tabela e a data.");
        }

        var data = date ?? _clock.Today();
        var vigente = PriceTableService.CurrentVersion(await _store.ListVersionsAsync(tabelaId, cancellationToken), data)
            ?? throw new CommercialException(CommercialErrors.VersionNotPublished, "A tabela não tem versão publicada vigente nessa data.");
        return await LoadAsync(vigente.Id, cancellationToken);
    }

    private async Task<(PriceTableVersion Version, PriceTable Table, IReadOnlyList<PriceBand> Bands)> LoadAsync(Guid versionId, CancellationToken cancellationToken)
    {
        var versao = await _store.FindVersionAsync(versionId, false, cancellationToken) ?? throw new CommercialNotFoundException("Versão");
        if (!versao.IsPublished)
        {
            throw new CommercialException(CommercialErrors.VersionNotPublished, "Simulações usam apenas versões publicadas (o rascunho tem a prévia do editor).");
        }

        var tabela = await _store.FindTableAsync(versao.TableId, false, cancellationToken) ?? throw new CommercialNotFoundException("Tabela");
        var faixas = (await _store.ListBandsAsync(versao.Id, cancellationToken)).OrderBy(b => b.Ordinal).Select(b => b.ToBand()).ToList();
        return (versao, tabela, faixas);
    }

    private static VersionRefView Ref(PriceTableVersion v, PriceTable t) => new(t.Id, t.Name, v.Id, v.VersionNumber, v.EffectiveFrom, v.MinimumQuantity, v.CompositionHash, t.CurrencyCode);

    private static string Terms(ConditionTerms? termos) => termos switch
    {
        null => "none",
        PercentDiscountTerms p => "pct:" + CommercialDecimal.Percent(p.Percent),
        FixedDiscountTerms f => "fix:" + CommercialDecimal.Money(f.Amount),
        NegotiatedFeeTerms n => "neg:" + CommercialDecimal.Money(n.Amount),
        _ => "?",
    };

    private static string Fingerprint(string kind, PriceTableVersion versao, params string[] partes)
    {
        var texto = new StringBuilder(kind).Append('|').Append(versao.Id).Append('|').Append(versao.CompositionHash);
        foreach (var parte in partes)
        {
            texto.Append('|').Append(parte);
        }

        return CommercialHashing.Fingerprint(texto.ToString());
    }
}
