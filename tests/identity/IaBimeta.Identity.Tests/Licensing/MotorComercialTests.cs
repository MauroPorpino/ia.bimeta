using IaBimeta.Identity.Application;
using IaBimeta.Identity.Application.Licensing;
using IaBimeta.Identity.Domain;
using IaBimeta.Identity.Domain.Licensing;
using IaBimeta.Identity.Domain.Licensing.Pricing;
using IaBimeta.SharedKernel;

namespace IaBimeta.Identity.Tests.Licensing;

/// <summary>
/// Etapa 07.2A, T1 — o motor comercial (puro, sem banco nem relógio). Valores SINTÉTICOS e "estranhos" de propósito; o exemplo ilustrativo (ER) aparece só no TC-2A-71, rotulado. Nenhum valor aqui é política comercial.
/// </summary>
public class MotorComercialTests
{
    private static readonly PriceBand[] Sintetica =
    {
        new(1, 3, 17.33m),
        new(4, 9, 12.07m),
        new(10, 25, 9.99m),
        new(26, null, 4.01m),
    };

    // ---- Validação das faixas (TC-2A-01 a 04; H11, H12, H13, H20) ----

    [Fact]
    public void TC_2A_01_primeira_faixa_precisa_comecar_em_1_e_contiguas_sao_aceitas()
    {
        Assert.Empty(PriceBandRules.Validate(Sintetica));
        var problemas = PriceBandRules.Validate(new[] { new PriceBand(2, 5, 1m), new PriceBand(6, null, 1m) });
        Assert.Contains(problemas, p => p.Code == CommercialErrors.BandsMustStartAtOne && p.Index == 0);
    }

    [Fact]
    public void TC_2A_02_ilimitada_so_na_ultima_e_ultima_finita_ate_100000()
    {
        Assert.Contains(PriceBandRules.Validate(new[] { new PriceBand(1, null, 1m), new PriceBand(2, 3, 1m) }), p => p.Code == CommercialErrors.OnlyLastBandUnbounded && p.Index == 0);
        Assert.Empty(PriceBandRules.Validate(new[] { new PriceBand(1, 100_000, 1m) }));
        Assert.Contains(PriceBandRules.Validate(new[] { new PriceBand(1, 100_001, 1m) }), p => p.Code == CommercialErrors.BandsInvalidRange);
    }

    [Fact]
    public void TC_2A_03_lacuna_sobreposicao_e_ordem_invalida_recusadas_com_o_indice()
    {
        var problemas = PriceBandRules.Validate(new[] { new PriceBand(1, 5, 1m), new PriceBand(7, 9, 1m), new PriceBand(8, 20, 1m), new PriceBand(21, 15, 1m) });
        Assert.Contains(problemas, p => p.Code == CommercialErrors.BandsGap && p.Index == 1);
        Assert.Contains(problemas, p => p.Code == CommercialErrors.BandsOverlap && p.Index == 2);
        Assert.Contains(problemas, p => p.Code == CommercialErrors.BandsInvalidRange && p.Index == 3);
        Assert.Contains(PriceBandRules.Validate(Array.Empty<PriceBand>()), p => p.Code == CommercialErrors.BandsEmpty);
    }

    [Theory]
    [InlineData("0.00", false)]
    [InlineData("0.01", true)]
    [InlineData("99999999.99", true)]
    [InlineData("100000000.00", false)]
    [InlineData("1.005", false)]
    public void TC_2A_04_preco_zero_recusado_e_limites_tecnicos(string preco, bool valido)
    {
        var faixas = new[] { new PriceBand(1, null, decimal.Parse(preco, System.Globalization.CultureInfo.InvariantCulture)) };
        Assert.Equal(valido, PriceBandRules.Validate(faixas).Count == 0);
    }

    // ---- Parcelas marginais (TC-2A-25 a 28) ----

    [Fact]
    public void TC_2A_25_transicoes_de_faixa_ultimo_de_uma_e_primeiro_da_seguinte()
    {
        Assert.Equal(3 * 17.33m, PriceCalculator.Compute(Sintetica, 3).Reference);
        Assert.Equal(3 * 17.33m + 12.07m, PriceCalculator.Compute(Sintetica, 4).Reference);
        Assert.Equal(3 * 17.33m + 6 * 12.07m, PriceCalculator.Compute(Sintetica, 9).Reference);
        Assert.Equal(3 * 17.33m + 6 * 12.07m + 9.99m, PriceCalculator.Compute(Sintetica, 10).Reference);
        var c = PriceCalculator.Compute(Sintetica, 26);
        Assert.Equal(c.Portions.Sum(p => p.Subtotal), c.Reference);
        Assert.Equal(new[] { 3, 6, 16, 1 }, c.Portions.Select(p => p.Quantity));
    }

    [Fact]
    public void TC_2A_26_quantidade_1_e_topo_de_faixa_finita()
    {
        Assert.Equal(17.33m, PriceCalculator.Compute(Sintetica, 1).Reference);
        var topo = new[] { new PriceBand(1, 7, 3.21m) };
        Assert.Equal(7 * 3.21m, PriceCalculator.Compute(topo, 7).Reference);
    }

    [Fact]
    public void TC_2A_27_ultima_ilimitada_com_quantidade_grande()
    {
        var c = PriceCalculator.Compute(Sintetica, 100_000);
        Assert.Equal(3 * 17.33m + 6 * 12.07m + 16 * 9.99m + (100_000 - 25) * 4.01m, c.Reference);
    }

    [Fact]
    public void TC_2A_28_ultima_finita_quantidade_acima_recusada_sem_extrapolar()
    {
        var finita = new[] { new PriceBand(1, 10, 5m), new PriceBand(11, 20, 4m) };
        var ex = Assert.Throws<CommercialException>(() => PriceCalculator.Compute(finita, 21));
        Assert.Equal(CommercialErrors.QuantityAboveTable, ex.Code);
        Assert.Throws<CommercialException>(() => PriceCalculator.Compute(Sintetica, 0));
        Assert.Throws<CommercialException>(() => PriceCalculator.Compute(Sintetica, 100_001));
    }

    // ---- Arredondamento e composições (TC-2A-29 a 34, 54, 58) ----

    [Fact]
    public void TC_2A_29_percentual_com_meio_centavo_arredonda_so_a_final_half_up()
    {
        var c = Assert.IsType<PercentDiscountComposition>(MonthlyComposer.Compose(10.00m, new PercentDiscountTerms(1.2500m)));
        Assert.Equal(9.875m, c.MonthlyExact);
        Assert.Equal(9.88m, c.Monthly);
        Assert.Equal(0.12m, c.Discount);
        Assert.Equal(c.Gross, c.Discount + c.Monthly);

        // Mutação conhecida: ToEven daria 9,88 aqui também; este caso distingue (2,5 centavos → 3 em Half Up, 2 em ToEven).
        var d = Assert.IsType<PercentDiscountComposition>(MonthlyComposer.Compose(0.05m, new PercentDiscountTerms(50m)));
        Assert.Equal(0.025m, d.MonthlyExact);
        Assert.Equal(0.03m, d.Monthly);
        Assert.Equal(0.02m, d.Discount);
    }

    [Fact]
    public void TC_2A_30_proporcional_com_dizima_arredonda_half_up_uma_vez()
    {
        var r = ProrationCalculator.Compute(100.00m, 200.00m, new DateOnly(2027, 3, 21), CommercialPeriod.MonthOf(new DateOnly(2027, 3, 1)));
        Assert.Equal(11, r.RemainingDays);
        Assert.Equal(31, r.PeriodDays);
        Assert.Equal(100m * 11 / 31, r.Exact);
        Assert.Equal(35.48m, r.Amount);
    }

    [Fact]
    public void TC_2A_32_cada_variante_tem_seus_campos()
    {
        Assert.IsType<TableOnlyComposition>(MonthlyComposer.Compose(50m, null));
        Assert.IsType<PercentDiscountComposition>(MonthlyComposer.Compose(50m, new PercentDiscountTerms(10m)));
        var f = Assert.IsType<FixedDiscountComposition>(MonthlyComposer.Compose(50m, new FixedDiscountTerms(7.5m)));
        Assert.Equal(42.5m, f.Monthly);
        Assert.False(f.ReviewRequired);
        var n = Assert.IsType<NegotiatedFeeComposition>(MonthlyComposer.Compose(50m, new NegotiatedFeeTerms(45m)));
        Assert.Equal(-5m, n.Variation);
        Assert.Null(typeof(NegotiatedFeeComposition).GetProperty("Discount"));
        Assert.Null(typeof(NegotiatedFeeCompositionView).GetProperty("Discount"));
    }

    [Fact]
    public void TC_2A_33_fixo_acima_do_bruto_em_simulacao_da_zero_com_revisao_e_nunca_negativo()
    {
        var f = Assert.IsType<FixedDiscountComposition>(MonthlyComposer.Compose(30.00m, new FixedDiscountTerms(45.00m)));
        Assert.Equal(0m, f.Monthly);
        Assert.Equal(30.00m, f.Discount);
        Assert.Equal(45.00m, f.FixedAmount);
        Assert.True(f.ReviewRequired);
        Assert.Contains(CommercialViewMapping_Signals(f), s => s.Code == CommercialErrors.ReviewRequiredFixedDiscount);
        Assert.Throws<InvalidOperationException>(() => CommercialRounding.HalfUp2(-0.01m));
    }

    [Fact]
    public void TC_2A_34_propriedade_descontos_nunca_negativos_e_reconciliam()
    {
        var aleatorio = new Random(20261210);
        for (var i = 0; i < 5000; i++)
        {
            var bruto = Math.Round((decimal)aleatorio.NextDouble() * 100000m, 2);
            var pct = Math.Round((decimal)aleatorio.NextDouble() * 99.9999m + 0.0001m, 4);
            var p = Assert.IsType<PercentDiscountComposition>(MonthlyComposer.Compose(bruto, new PercentDiscountTerms(pct)));
            Assert.True(p.Monthly >= 0 && p.Discount >= 0 && p.Discount <= bruto);
            Assert.Equal(bruto, p.Discount + p.Monthly);
            Assert.Equal(Math.Round(bruto - bruto * pct / 100m, 2, MidpointRounding.AwayFromZero), p.Monthly);

            var fixo = Math.Round((decimal)aleatorio.NextDouble() * 150000m + 0.01m, 2);
            var f = Assert.IsType<FixedDiscountComposition>(MonthlyComposer.Compose(bruto, new FixedDiscountTerms(fixo)));
            Assert.True(f.Monthly >= 0 && f.Discount >= 0 && f.Discount <= bruto);
            Assert.Equal(bruto, f.Discount + f.Monthly);
            Assert.Equal(Math.Min(fixo, bruto), f.Discount);
        }
    }

    [Fact]
    public void TC_2A_54_negociada_acima_da_tabela_variacao_positiva_com_aviso_sem_desconto_negativo()
    {
        var n = Assert.IsType<NegotiatedFeeComposition>(MonthlyComposer.Compose(80.00m, new NegotiatedFeeTerms(95.50m)));
        Assert.Equal(15.50m, n.Variation);
        Assert.True(n.AboveTable);
        Assert.Equal(95.50m, n.Monthly);
        Assert.Contains(CommercialViewMapping_Signals(n), s => s.Code == "commercial.negotiated-above-table");
        var visao = Assert.IsType<NegotiatedFeeCompositionView>(CommercialCalculation.Calculate(new[] { new PriceBand(1, null, 80m) }, 1, new NegotiatedFeeTerms(95.50m), "BRL", 1).View.Composition);
        Assert.Equal("above", visao.Direction);
        Assert.Equal("15.50", visao.Variation);
    }

    [Fact]
    public void TC_2A_58_percentual_100_e_fixo_igual_ao_bruto_dao_zero()
    {
        var p = Assert.IsType<PercentDiscountComposition>(MonthlyComposer.Compose(123.45m, new PercentDiscountTerms(100.0000m)));
        Assert.Equal(0m, p.Monthly);
        Assert.Equal(123.45m, p.Discount);
        var f = Assert.IsType<FixedDiscountComposition>(MonthlyComposer.Compose(123.45m, new FixedDiscountTerms(123.45m)));
        Assert.Equal(0m, f.Monthly);
        Assert.False(f.ReviewRequired);
    }

    // ---- Proporcional (TC-2A-35, 36) ----

    [Theory]
    [InlineData(2027, 2, 28)]
    [InlineData(2028, 2, 29)]
    [InlineData(2027, 4, 30)]
    [InlineData(2027, 1, 31)]
    public void TC_2A_35_meses_de_28_a_31_dias_dia_1_e_ultimo_dia(int ano, int mes, int dias)
    {
        var periodo = CommercialPeriod.MonthOf(new DateOnly(ano, mes, 15));
        Assert.Equal(dias, periodo.Days);
        var primeiro = ProrationCalculator.Compute(10m, 40m, periodo.Start, periodo);
        Assert.Equal(dias, primeiro.RemainingDays);
        Assert.Equal(30.00m, primeiro.Amount);
        var ultimo = ProrationCalculator.Compute(10m, 40m, periodo.End, periodo);
        Assert.Equal(1, ultimo.RemainingDays);
        Assert.Equal(CommercialRounding.HalfUp2(30m / dias), ultimo.Amount);
    }

    [Fact]
    public void TC_2A_36_tres_ampliacoes_no_mes_duas_no_mesmo_dia_total_e_a_soma()
    {
        var passos = new[]
        {
            new ExpansionStep(new DateOnly(2027, 5, 20), 130.00m),
            new ExpansionStep(new DateOnly(2027, 5, 10), 110.00m),
            new ExpansionStep(new DateOnly(2027, 5, 20), 155.55m),
        };
        var blocos = ExpansionCalculator.Compute(100.00m, passos);
        var bloco = Assert.Single(blocos);
        Assert.Equal(3, bloco.Events.Count);
        Assert.Equal(new DateOnly(2027, 5, 10), bloco.Events[0].AvailabilityDate);
        Assert.Equal(10.00m, bloco.Events[0].Delta);
        Assert.Equal(20.00m, bloco.Events[1].Delta); // 110 → 130 (ordem informada no mesmo dia)
        Assert.Equal(25.55m, bloco.Events[2].Delta); // 130 → 155,55
        Assert.Equal(bloco.Events.Sum(e => e.Amount), bloco.Total);
        Assert.Equal(CommercialRounding.HalfUp2(10m * 22 / 31) + CommercialRounding.HalfUp2(20m * 12 / 31) + CommercialRounding.HalfUp2(25.55m * 12 / 31), bloco.Total);
    }

    [Fact]
    public void Reducao_ou_igual_nao_gera_proporcional_nem_restituicao()
    {
        var r = ProrationCalculator.Compute(100m, 90m, new DateOnly(2027, 6, 2), CommercialPeriod.MonthOf(new DateOnly(2027, 6, 2)));
        Assert.True(r.NoIncrease);
        Assert.Equal(0m, r.Amount);
    }

    // ---- Moeda, limites e representabilidade (TC-2A-39, 67) ----

    [Fact]
    public void TC_2A_39_moeda_fora_da_lista_recusada()
    {
        Assert.Equal("BRL", CurrencyCode.Parse("BRL").Code);
        foreach (var invalida in new[] { "USD", "brl", "BR", "", null })
        {
            Assert.Equal(CommercialErrors.CurrencyNotAllowed, Assert.Throws<CommercialException>(() => CurrencyCode.Parse(invalida)).Code);
        }
    }

    [Fact]
    public void TC_2A_67_maximos_de_H20_cabem_em_decimal_e_nas_cadeias_da_api()
    {
        var faixa = new[] { new PriceBand(1, null, CommercialLimits.MaxUnitPrice) };
        var c = PriceCalculator.Compute(faixa, CommercialLimits.MaxQuantity);
        Assert.Equal(9_999_999_999_000.00m, c.Reference);
        Assert.Equal("9999999999000.00", CommercialDecimal.Money(c.Reference));

        var p = Assert.IsType<PercentDiscountComposition>(MonthlyComposer.Compose(c.Reference, new PercentDiscountTerms(0.0001m)));
        Assert.Equal(c.Reference, p.Discount + p.Monthly);

        var n = Assert.IsType<NegotiatedFeeComposition>(MonthlyComposer.Compose(c.Reference, new NegotiatedFeeTerms(0m)));
        Assert.Equal(-9_999_999_999_000.00m, n.Variation);
        Assert.Equal("-9999999999000.00", CommercialDecimal.Money(n.Variation));

        var maior = ProrationCalculator.Compute(0m, CommercialLimits.MaxAmount, new DateOnly(2027, 1, 1), CommercialPeriod.MonthOf(new DateOnly(2027, 1, 1)));
        Assert.Equal(CommercialLimits.MaxAmount, maior.Amount);

        // Soma de 100 eventos (teto técnico) em decimal, sem estouro.
        var passos = Enumerable.Range(1, CommercialLimits.MaxExpansionEvents).Select(i => new ExpansionStep(new DateOnly(2027, 1, 1), i * 99_999_999_999.99m)).ToList();
        var total = ExpansionCalculator.Compute(0m, passos).Sum(b => b.Total);
        Assert.Equal(passos[^1].NewMonthly, total);

        Assert.Equal(CommercialLimits.MaxAmount, CommercialDecimal.ParseMoney("9999999999999.99", "x"));
        Assert.Throws<CommercialException>(() => CommercialDecimal.ParseMoney("1e3", "x"));
        Assert.Throws<CommercialException>(() => CommercialDecimal.ParseMoney("12,50", "x"));
        Assert.Throws<CommercialException>(() => CommercialDecimal.ParseMoney("1.234", "x"));
    }

    [Fact]
    public void TC_2A_78_variacao_com_sinal_negativa_e_positiva_preservada_na_cadeia()
    {
        Assert.Equal("-0.01", CommercialDecimal.Money(-0.01m));
        Assert.Equal("0.01", CommercialDecimal.Money(0.01m));
        var abaixo = Assert.IsType<NegotiatedFeeCompositionView>(CommercialCalculation.Calculate(new[] { new PriceBand(1, null, 10.01m) }, 1, new NegotiatedFeeTerms(10.00m), "BRL", 1).View.Composition);
        Assert.Equal("-0.01", abaixo.Variation);
        Assert.Equal("below", abaixo.Direction);
        var igual = Assert.IsType<NegotiatedFeeCompositionView>(CommercialCalculation.Calculate(new[] { new PriceBand(1, null, 10.00m) }, 1, new NegotiatedFeeTerms(10.00m), "BRL", 1).View.Composition);
        Assert.Equal("0.00", igual.Variation);
        Assert.Equal("equal", igual.Direction);
    }

    // ---- Exemplo ilustrativo corrigido (TC-2A-71; ER, NÃO é política comercial) ----

    [Fact]
    public void TC_2A_71_exemplo_ilustrativo_corrigido()
    {
        var er = new[] { new PriceBand(1, 5, 99m), new PriceBand(6, 10, 89m), new PriceBand(11, 20, 79m), new PriceBand(21, 30, 69m), new PriceBand(31, 50, 59m) };
        var de25 = PriceCalculator.Compute(er, 25).Reference;
        var de35 = PriceCalculator.Compute(er, 35).Reference;
        Assert.Equal(2075.00m, de25);
        Assert.Equal(2715.00m, de35);
        Assert.Equal(640.00m, de35 - de25);

        var janeiro = CommercialPeriod.MonthOf(new DateOnly(2027, 1, 15));
        var r = ProrationCalculator.Compute(de25, de35, new DateOnly(2027, 1, 15), janeiro);
        Assert.Equal(17, r.RemainingDays);
        Assert.Equal(350.97m, r.Amount);

        // Só para o acréscimo HIPOTÉTICO de 690,00 (exemplo independente).
        Assert.Equal(378.39m, ProrationCalculator.Compute(0m, 690.00m, new DateOnly(2027, 1, 15), janeiro).Amount);
    }

    // ---- Hash, mínimo (H14, H24), fuso (H23), permissões (H17) e motivos (H19) ----

    [Fact]
    public void TC_2A_77_mínimo_contratual_entra_no_hash_e_e_independente_da_primeira_faixa()
    {
        var a = CommercialHashing.CompositionHash("BRL", new DateOnly(2027, 2, 1), 1, Sintetica);
        var b = CommercialHashing.CompositionHash("BRL", new DateOnly(2027, 2, 1), 5, Sintetica);
        Assert.NotEqual(a, b);
        Assert.Equal(a, CommercialHashing.CompositionHash("BRL", new DateOnly(2027, 2, 1), 1, Sintetica.ToList()));
        Assert.Equal(64, a.Length);
        var abaixo = CommercialCalculation.Calculate(Sintetica, 2, null, "BRL", 5);
        Assert.Contains(abaixo.Signals, s => s.Code == "commercial.below-contract-minimum");
        Assert.Equal(PriceCalculator.Compute(Sintetica, 2).Reference, abaixo.Composition.Monthly); // só informativo: nenhum efeito no valor
    }

    [Fact]
    public void TC_2A_76_fuso_comercial_iana_validado()
    {
        Assert.Equal("America/Sao_Paulo", CommercialTimeZoneOptions.DefaultTimeZone);
        _ = CommercialClock.Resolve("America/Sao_Paulo");
        Assert.Throws<InvalidOperationException>(() => CommercialClock.Resolve("E. South America Standard Time"));
        Assert.Throws<InvalidOperationException>(() => CommercialClock.Resolve("America/Nao_Existe"));
        Assert.Throws<InvalidOperationException>(() => CommercialClock.Resolve(" "));

        // TC-2A-61 (unidade): 02:30 UTC de 01/03 = 23:30 de 28/02 em São Paulo.
        var relogio = new RelogioFixo(new DateTimeOffset(2027, 3, 1, 2, 30, 0, TimeSpan.Zero));
        var comercial = new CommercialClock(relogio, new CommercialTimeZoneOptions());
        Assert.Equal(new DateOnly(2027, 2, 28), comercial.Today());
        var utc = new CommercialClock(relogio, new CommercialTimeZoneOptions { CommercialTimeZone = "UTC" });
        Assert.Equal(new DateOnly(2027, 3, 1), utc.Today());
    }

    [Fact]
    public void TC_2A_68_matriz_padrao_por_papel_e_restricao_individual_prevalece()
    {
        var comerciais = PlatformPermissions.Commercial;
        Assert.Equal(5, comerciais.Count);
        Assert.All(comerciais, p => Assert.True(PlatformPermissions.IsPlatform(p)));
        Assert.All(comerciais, p => Assert.True(PermissionCatalog.IsTenantOnly(p)));

        var admin = RolePermissions.Expand(Role.PlatformAdministrator, null).Select(g => g.Permission).ToHashSet();
        var comercial = RolePermissions.Expand(Role.PlatformCommercial, null).Select(g => g.Permission).ToHashSet();
        var consulta = RolePermissions.Expand(Role.PlatformViewer, null).Select(g => g.Permission).ToHashSet();
        Assert.True(comerciais.All(admin.Contains));
        Assert.True(comerciais.All(comercial.Contains));
        Assert.Equal(new[] { Permission.PlatformCommercialRead }, comerciais.Where(consulta.Contains));

        // Nenhum papel de EMPRESA ganha permissão comercial.
        foreach (var papel in new[] { Role.User, Role.Manager, Role.OrganizationAdmin, Role.Attendant })
        {
            Assert.DoesNotContain(RolePermissions.Expand(papel, null), g => comerciais.Contains(g.Permission));
        }

        // Restrição individual (o mecanismo híbrido que a transição H22 reaproveita) prevalece sobre o papel. Pela aplicação a restrição comercial tem autor (R2): a marca sem autor só nasce da migration
        // de transição (coberta pelos testes de API e de banco).
        var tenant = new TenantId(Guid.NewGuid());
        var usuario = Guid.NewGuid();
        var concessao = UserOrganizationGrant.Create(tenant, usuario, null, Role.PlatformCommercial, DateTimeOffset.UtcNow, null);
        var restricoes = comerciais.Select(p => UserPermissionOverride.Create(tenant, usuario, null, p, OverrideEffect.Deny, DateTimeOffset.UtcNow, Guid.NewGuid())).ToList();
        var efetivas = EffectivePermissions.Compute(new[] { concessao }, restricoes);
        Assert.DoesNotContain(efetivas, g => comerciais.Contains(g.Permission));
        Assert.Contains(efetivas, g => g.Permission == Permission.PlatformTenantRead);
    }

    [Fact]
    public void TC_2A_66_motivos_por_operacao_sem_texto_livre_e_catalogo_unico()
    {
        foreach (var (operacao, motivos) in CommercialReasons.Catalog())
        {
            Assert.NotEmpty(motivos);
            Assert.All(motivos, m => Assert.False(string.IsNullOrWhiteSpace(m.Description)));
            Assert.Equal(motivos[0].Code, CommercialReasons.Require(operacao, motivos[0].Code));
        }

        Assert.Equal(CommercialErrors.InvalidReason, Assert.Throws<CommercialException>(() => CommercialReasons.Require(CommercialOperation.PublishVersion, "texto livre qualquer")).Code);
        Assert.Throws<CommercialException>(() => CommercialReasons.Require(CommercialOperation.PublishVersion, "desistencia-do-cliente")); // de outra operação
        Assert.Throws<CommercialException>(() => CommercialReasons.Require(CommercialOperation.PublishVersion, null));
        Assert.True(CommercialReasons.IsRecognized(CommercialAuditOperations.VersionPublish, "revisao-de-precos"));
        Assert.False(CommercialReasons.IsRecognized(CommercialAuditOperations.VersionPublish, "desistencia-do-cliente"));

        // Os motivos comerciais NÃO aparecem no catálogo de motivos de usuário (rota de tenant).
        var deUsuario = SensitiveOperation.Catalog().SelectMany(g => g.Reasons).Select(r => r.Code).ToHashSet();
        Assert.DoesNotContain("revisao-de-precos", deUsuario);
    }

    // ---- Condições: regras temporais (H10) ----

    [Fact]
    public void Condicao_alinhada_ao_dia_1_sobreposicao_semiaberta_e_cancelamento_so_antes_do_inicio()
    {
        Assert.False(SpecialCondition.Overlaps(new DateOnly(2027, 1, 1), new DateOnly(2027, 3, 1), new DateOnly(2027, 3, 1), null));
        Assert.True(SpecialCondition.Overlaps(new DateOnly(2027, 1, 1), null, new DateOnly(2030, 1, 1), new DateOnly(2030, 2, 1)));
        Assert.True(SpecialCondition.Overlaps(new DateOnly(2027, 1, 1), new DateOnly(2027, 3, 1), new DateOnly(2027, 2, 1), new DateOnly(2027, 4, 1)));
    }

    private static IReadOnlyList<CommercialSignal> CommercialViewMapping_Signals(MonthlyComposition c) =>
        CommercialCalculation.Calculate(new[] { new PriceBand(1, null, c.TableReference) }, 1, c switch
        {
            FixedDiscountComposition f => new FixedDiscountTerms(f.FixedAmount),
            NegotiatedFeeComposition n => new NegotiatedFeeTerms(n.Negotiated),
            _ => null,
        }, "BRL", 1).Signals;

    private sealed class RelogioFixo(DateTimeOffset agora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => agora;
    }

    // ===================== Correções da auditoria (E072A-04-04 e 05) =====================

    [Fact]
    public void E072A_04_04_exemplo_da_auditoria_o_acrescimo_e_o_das_licencas_nao_a_mudanca_de_condicao_entre_meses()
    {
        // R$ 10,00 por licença; janeiro com 50% de desconto; fevereiro sem condição. 10 → 20 licenças em 10/01; 20 → 30 em 15/02 (28 dias).
        var faixa = new[] { new PriceBand(1, null, 10.00m) };
        decimal Mensal(int q, ConditionTerms? termos) => MonthlyComposer.Compose(PriceCalculator.Compute(faixa, q).Reference, termos).Monthly;
        var janeiro = new PercentDiscountTerms(50m);
        var passos = new[]
        {
            new ExpansionStep(new DateOnly(2027, 1, 10), Mensal(20, janeiro), Mensal(10, janeiro)),
            new ExpansionStep(new DateOnly(2027, 2, 15), Mensal(30, null), Mensal(20, null)),
        };

        var blocos = ExpansionCalculator.Compute(Mensal(10, janeiro), passos);
        var fevereiro = Assert.Single(blocos[1].Events);
        Assert.Equal((200.00m, 300.00m, 100.00m, 14, 28, 50.00m), (fevereiro.PreviousMonthly, fevereiro.NewMonthly, fevereiro.Delta, fevereiro.RemainingDays, fevereiro.PeriodDays, fevereiro.Amount));
        Assert.Equal(50.00m * 22 / 31, blocos[0].Events[0].Exact); // janeiro: 50,00 → 100,00, acréscimo 50,00 por 22 de 31 dias
        Assert.Equal(35.48m, blocos[0].Events[0].Amount);

        // Sem a mensalidade anterior do mês do evento, o encadeamento cobraria 100,00 (a diferença 100 → 300 inclui o fim do desconto): a aplicação SEMPRE informa a anterior.
        var encadeado = ExpansionCalculator.Compute(Mensal(10, janeiro), passos.Select(p => p with { PreviousMonthly = null }).ToList());
        Assert.Equal(100.00m, encadeado[1].Events[0].Amount);

        // O exemplo empresarial aprovado continua: 2.075,00 → 2.715,00 em 15/01 (31 dias) = 350,97.
        Assert.Equal(350.97m, ExpansionCalculator.Compute(2075.00m, new[] { new ExpansionStep(new DateOnly(2027, 1, 15), 2715.00m, 2075.00m) })[0].Total);
    }

    [Theory]
    [InlineData(null, null, "keep", null)]
    [InlineData("", null, "keep", null)]
    [InlineData(null, "2027-08-01", "set", "2027-08-01")]
    [InlineData("keep", null, "keep", null)]
    [InlineData("KEEP ", null, "keep", null)]
    [InlineData("set", "2027-09-01", "set", "2027-09-01")]
    [InlineData("clear", null, "clear", null)]
    public void E072A_04_05_intencao_do_termino_planejado(string? acao, string? data, string modo, string? valor)
    {
        var intencao = PlannedEndDateChange.From(acao, data is null ? null : DateOnly.Parse(data));
        Assert.Equal((modo, valor is null ? (DateOnly?)null : DateOnly.Parse(valor)), (intencao.Mode, intencao.Value));

        var atual = new DateOnly(2027, 12, 1);
        Assert.Equal(modo switch { "keep" => atual, "clear" => (DateOnly?)null, _ => intencao.Value }, intencao.Apply(atual));
    }

    [Theory]
    [InlineData("keep", "2027-08-01")]
    [InlineData("clear", "2027-08-01")]
    [InlineData("set", null)]
    [InlineData("remover", null)]
    public void E072A_04_05_intencao_contraditoria_e_recusada(string acao, string? data)
    {
        var erro = Assert.Throws<CommercialException>(() => PlannedEndDateChange.From(acao, data is null ? null : DateOnly.Parse(data)));
        Assert.Equal(CommercialErrors.InvalidInput, erro.Code);
    }
    // ===================== Prompt 07: R2 e P3 =====================

    [Theory]
    [InlineData(Permission.PlatformCommercialRead)]
    [InlineData(Permission.PlatformPriceTableManage)]
    [InlineData(Permission.PlatformContractManage)]
    [InlineData(Permission.PlatformDiscountManage)]
    [InlineData(Permission.PlatformCommercialAuditRead)]
    public void R2_restricao_comercial_sem_autor_e_reservada_a_migration_de_transicao(Permission comercial)
    {
        var tenant = new TenantId(Guid.CreateVersion7());
        var agora = DateTimeOffset.UtcNow;

        // A marca da aprovação pendente (Deny comercial sem autor) não nasce pela aplicação.
        Assert.Throws<IdentityValidationException>(() => UserPermissionOverride.Create(tenant, Guid.CreateVersion7(), null, comercial, OverrideEffect.Deny, agora, null));

        // Com autor é uma restrição INDIVIDUAL comum, distinguível da marca; concessão sem autor não é a marca.
        var individual = UserPermissionOverride.Create(tenant, Guid.CreateVersion7(), null, comercial, OverrideEffect.Deny, agora, Guid.CreateVersion7());
        Assert.False(individual.IsCommercialApprovalPending());
        Assert.False(UserPermissionOverride.Create(tenant, Guid.CreateVersion7(), null, comercial, OverrideEffect.Grant, agora, null).IsCommercialApprovalPending());

        // Substituir por uma restrição sem autor também é recusado (não se fabrica a marca por substituição).
        Assert.Throws<IdentityValidationException>(() => individual.Replace(OverrideEffect.Deny, agora, null));
    }

    [Fact]
    public void R2_restricao_nao_comercial_sem_autor_continua_permitida_no_contexto_de_sistema()
    {
        var ajuste = UserPermissionOverride.Create(new TenantId(Guid.CreateVersion7()), Guid.CreateVersion7(), null, Permission.PlatformTenantCreate, OverrideEffect.Deny, DateTimeOffset.UtcNow, null);
        Assert.False(ajuste.IsCommercialApprovalPending());
    }

    [Fact]
    public void P3_motivo_derivado_da_revisao_expressa_e_reconhecido_nas_operacoes_de_condicao_e_so_nelas()
    {
        Assert.Equal("revisao-por-ampliacao-ou-reducao", CommercialReasons.ExpressReviewDerivedReason);
        Assert.Contains(CommercialReasons.ExpressReviewDerivedReason, CommercialReasons.AllowedCodes(CommercialOperation.ExpressReview));
        Assert.Equal("Revisão por ampliação ou redução", CommercialReasons.Describe(CommercialReasons.ExpressReviewDerivedReason));
        foreach (var operacao in new[] { CommercialAuditOperations.ConditionRegister, CommercialAuditOperations.ConditionScheduleEnd, CommercialAuditOperations.ConditionCancel, CommercialAuditOperations.ExpressReview })
        {
            Assert.True(CommercialReasons.IsRecognized(operacao, CommercialReasons.ExpressReviewDerivedReason), operacao);
        }

        // Não se estende a operações que não derivam da revisão, e o motivo da alteração do contrato continua NÃO reconhecido nas condições.
        Assert.False(CommercialReasons.IsRecognized(CommercialAuditOperations.ContractChange, CommercialReasons.ExpressReviewDerivedReason));
        Assert.False(CommercialReasons.IsRecognized(CommercialAuditOperations.ConditionCancel, "revisao-de-quantidade"));

        // As rotas diretas de condição NÃO aceitam o código da revisão (o catálogo da própria operação vale).
        Assert.Throws<CommercialException>(() => CommercialReasons.Require(CommercialOperation.CancelCondition, CommercialReasons.ExpressReviewDerivedReason));
        Assert.Throws<CommercialException>(() => CommercialReasons.Require(CommercialOperation.RegisterCondition, CommercialReasons.ExpressReviewDerivedReason));
    }

    [Fact]
    public void P3_todo_codigo_do_catalogo_tem_descricao_e_e_reconhecido_na_propria_operacao()
    {
        foreach (var (operacao, motivos) in CommercialReasons.Catalog())
        {
            Assert.NotEmpty(motivos);
            Assert.All(motivos, m => Assert.Equal(m.Description, CommercialReasons.Describe(m.Code)));
        }
    }
    [Fact]
    public void R2_prompt09_pendencia_e_restricao_individual_coexistem_sem_a_permissao_ficar_efetiva()
    {
        // A linha pendente só nasce das migrations (Licensing03 + Licensing04); aqui ela é simulada marcando por reflexão uma restrição comum — a mesma marca que a migration grava.
        var tenant = new TenantId(Guid.CreateVersion7());
        var usuario = Guid.CreateVersion7();
        var linha = UserPermissionOverride.Create(tenant, usuario, null, Permission.PlatformContractManage, OverrideEffect.Deny, DateTimeOffset.UtcNow, Guid.CreateVersion7());
        typeof(UserPermissionOverride).GetProperty(nameof(UserPermissionOverride.CommercialApprovalPending))!.SetValue(linha, true);
        linha.ReleaseIndividualRestrictionWhilePending(DateTimeOffset.UtcNow); // estado da migration: pendente, sem autor
        var concessao = UserOrganizationGrant.Create(tenant, usuario, null, Role.PlatformCommercial, DateTimeOffset.UtcNow, null);
        bool Efetiva() => EffectivePermissions.Compute(new[] { concessao }, new[] { linha }).Any(g => g.Permission == Permission.PlatformContractManage);

        Assert.True(linha.IsCommercialApprovalPending());
        Assert.False(linha.IsIndividualRestriction());
        Assert.False(Efetiva());

        // Restringir individualmente: continua pendente e negada; ganha autor.
        var responsavel = Guid.CreateVersion7();
        linha.RestrictIndividuallyWhilePending(DateTimeOffset.UtcNow, responsavel);
        Assert.Equal((true, true, responsavel), (linha.IsCommercialApprovalPending(), linha.IsIndividualRestriction(), linha.CreatedByUserId!.Value));
        Assert.False(Efetiva());

        // Retirar a restrição individual: volta a ser só a pendência — NUNCA efetiva (fecha o contorno restringir → restaurar).
        linha.ReleaseIndividualRestrictionWhilePending(DateTimeOffset.UtcNow);
        Assert.Equal((true, false), (linha.IsCommercialApprovalPending(), linha.IsIndividualRestriction()));
        Assert.False(Efetiva());

        // A substituição comum é recusada numa linha pendente; a aprovação sem restrição individual não usa este caminho (a linha é removida pelo store).
        Assert.Throws<InvalidOperationException>(() => linha.Replace(OverrideEffect.Grant, DateTimeOffset.UtcNow, responsavel));
        Assert.Throws<InvalidOperationException>(() => linha.ApproveKeepingIndividualRestriction());

        // Aprovação com restrição individual: a pendência acaba e a restrição é PRESERVADA (continua negada).
        linha.RestrictIndividuallyWhilePending(DateTimeOffset.UtcNow, responsavel);
        linha.ApproveKeepingIndividualRestriction();
        Assert.Equal((false, true), (linha.IsCommercialApprovalPending(), linha.IsIndividualRestriction()));
        Assert.False(Efetiva());
        Assert.Throws<InvalidOperationException>(() => linha.RestrictIndividuallyWhilePending(DateTimeOffset.UtcNow, responsavel)); // já não pende
    }
}
