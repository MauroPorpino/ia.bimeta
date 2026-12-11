using Microsoft.Extensions.Configuration;
using System.Net;
using System.Text.Json;
using IaBimeta.Identity.Application.Licensing;
using IaBimeta.Identity.Domain;
using IaBimeta.Identity.Infrastructure;
using IaBimeta.SharedKernel;
using Npgsql;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// Regressões dos seis achados da auditoria independente do Prompt 04 (E072A-04-01 a 06) pela API REAL, com PostgreSQL real e dados SINTÉTICOS. A parte principal da classe está em <c>GestaoComercialApiTests.cs</c>.
/// </summary>
public sealed partial class GestaoComercialApiTests
{
    /// <summary>Relógio ajustável (só nestes testes): a data comercial avança sem depender do calendário real.</summary>
    private sealed class RelogioAjustavel(DateTimeOffset inicio) : TimeProvider
    {
        public DateTimeOffset Agora { get; set; } = inicio;

        public override DateTimeOffset GetUtcNow() => Agora;
    }

    private static readonly object[] FaixaUnicaDeDezReais = { new { from = 1, to = (int?)null, unitPrice = "10.00" } };

    private static JsonElement Contrato(JsonElement corpo) => corpo.GetProperty("commercial").GetProperty("contract");

    private async Task<(string Created, string? Updated, int Revisao, string? Fim)> LinhaDoContratoAsync(Guid tenant)
    {
        await using var c = new NpgsqlConnection(Banco.ConnectionString);
        await c.OpenAsync();
        await using var comando = new NpgsqlCommand("SELECT created_at::text, updated_at::text, revision, planned_end_date::text FROM identity.license_contracts WHERE tenant_id = @t AND status = 1", c);
        comando.Parameters.AddWithValue("t", tenant);
        await using var leitor = await comando.ExecuteReaderAsync();
        Assert.True(await leitor.ReadAsync());
        return (leitor.GetString(0), leitor.IsDBNull(1) ? null : leitor.GetString(1), leitor.GetInt32(2), leitor.IsDBNull(3) ? null : leitor.GetString(3));
    }

    // ===================== E072A-04-01 =====================

    [Fact]
    public async Task E072A_04_01_substituir_a_negociada_na_alteracao_do_contrato_exige_tambem_a_permissao_de_condicoes()
    {
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await OperadorAsync(api, Role.PlatformAdministrator);
        var contratos = await OperadorAsync(api, Role.PlatformCommercial);
        var slug = await EmpresaAsync(api, admin.Token);
        var tenant = await TenantIdAsync(slug);
        var (_, versao) = await TabelaPublicadaAsync(api, admin.Token);
        var rota = $"/platform/companies/{slug}/commercial";

        var (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Post, rota + "/contract", new { versionId = versao, quantity = 6, plannedStartDate = ProximoMes(), confirm = true, reason = "nova-contratacao-em-preparacao" });
        Assert.Equal(HttpStatusCode.Created, s);
        (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Post, rota + "/conditions", new { kind = "NegotiatedFee", value = "90.00", validFrom = ProximoMes(), confirm = true, reason = "negociacao-comercial" });
        Assert.Equal(HttpStatusCode.Created, s);
        var negociada = Contrato(t).GetProperty("conditions")[0].GetProperty("id").GetGuid();

        // O operador de contratos perde (restrição individual) a gestão de descontos e condições; continua com a de contratos.
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(admin.Token, HttpMethod.Put, $"/platform/operators/{contratos.Id}/permissions", new { permission = "PlatformDiscountManage", effect = "Deny" }));
        var condicoesAntes = await ContarAsync("SELECT count(*) FROM identity.license_special_conditions WHERE contract_id = (SELECT id FROM identity.license_contracts WHERE tenant_id = @t AND status = 1)", ("t", tenant));
        var linhaAntes = await LinhaDoContratoAsync(tenant);
        var negadosAntes = await ContarAsync("SELECT count(*) FROM audit.audit_events WHERE operation = 'platform.commercial.contract.change' AND outcome = 2 AND actor_user_id = @u", ("u", contratos.Id));
        var revisao = Contrato(t).GetProperty("revision").GetInt32();

        // Substituir a negociada (altera condições): 403, e NADA é gravado — contrato, condições e histórico intactos; a recusa é auditada.
        (s, t) = await ChamarAsync(api, contratos.Token, HttpMethod.Put, rota + "/contract",
            new { versionId = versao, quantity = 8, plannedStartDate = ProximoMes(), revision = revisao, negotiatedFeeReview = new { mode = "replace", amount = "120.00" }, confirm = true, reason = "revisao-de-quantidade" });
        Assert.Equal(HttpStatusCode.Forbidden, s);
        Assert.Equal(condicoesAntes, await ContarAsync("SELECT count(*) FROM identity.license_special_conditions WHERE contract_id = (SELECT id FROM identity.license_contracts WHERE tenant_id = @t AND status = 1)", ("t", tenant)));
        Assert.Equal(linhaAntes, await LinhaDoContratoAsync(tenant));
        Assert.Equal(1L, await ContarAsync("SELECT count(*) FROM identity.license_special_conditions WHERE id = @c AND status = 1 AND valid_until IS NULL AND cancelled_on IS NULL", ("c", negociada)));
        Assert.Equal(negadosAntes + 1, await ContarAsync("SELECT count(*) FROM audit.audit_events WHERE operation = 'platform.commercial.contract.change' AND outcome = 2 AND actor_user_id = @u", ("u", contratos.Id)));

        // "Manter" não altera condição: basta a permissão de contratos.
        (s, t) = await ChamarAsync(api, contratos.Token, HttpMethod.Put, rota + "/contract",
            new { versionId = versao, quantity = 8, plannedStartDate = ProximoMes(), revision = revisao, negotiatedFeeReview = new { mode = "keep" }, confirm = true, reason = "revisao-de-quantidade" });
        Assert.Equal(HttpStatusCode.OK, s);
        revisao = Contrato(t).GetProperty("revision").GetInt32();

        // Quem tem as duas permissões substitui; as alterações de condição aparecem na auditoria como as operações de condição que são, na mesma transação.
        (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Put, rota + "/contract",
            new { versionId = versao, quantity = 9, plannedStartDate = ProximoMes(), revision = revisao, negotiatedFeeReview = new { mode = "replace", amount = "130.00" }, confirm = true, reason = "revisao-de-quantidade" });
        Assert.Equal(HttpStatusCode.OK, s);
        var nova = Contrato(t).GetProperty("conditions").EnumerateArray().Single(c => c.GetProperty("status").GetString() == "Registered" && c.GetProperty("amount").GetString() == "130.00").GetProperty("id").GetGuid();
        Assert.Equal(1L, await ContarAsync("SELECT count(*) FROM identity.audit_outbox WHERE operation IN ('platform.commercial.condition.cancel', 'platform.commercial.condition.schedule-end') AND resource_id = @r", ("r", negociada.ToString())));
        Assert.Equal(1L, await ContarAsync("SELECT count(*) FROM identity.audit_outbox WHERE operation = 'platform.commercial.condition.register' AND resource_id = @r", ("r", nova.ToString())));

        // A interface só oferece "substituir" a quem tem a permissão de condições (testes do frontend); a API recusa de qualquer forma.
    }

    // ===================== E072A-04-02 =====================

    [Fact]
    public async Task E072A_04_02_restricao_da_transicao_so_sai_pela_aprovacao_e_manutencao_legitima_continua_sem_elevacao()
    {
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var novoAdmin = await OperadorAsync(api, Role.PlatformAdministrator); // operador NOVO: matriz completa pelo papel
        var adminExistente = await OperadorAsync(api, Role.PlatformAdministrator);
        var existente = await OperadorAsync(api, Role.PlatformCommercial);

        // "Existentes" na migration = estes dois (o banco de teste é compartilhado).
        await using (var c = new NpgsqlConnection(Banco.ConnectionString))
        {
            await c.OpenAsync();
            await using var comando = new NpgsqlCommand(CommercialAccessTransitionSql.Build(new[] { adminExistente.Id, existente.Id }), c);
            Assert.Equal(10, await comando.ExecuteNonQueryAsync());
            await using var marca = new NpgsqlCommand(CommercialAccessTransitionSql.MarkPending(new[] { adminExistente.Id, existente.Id }), c);
            Assert.Equal(10, await marca.ExecuteNonQueryAsync());
        }

        async Task<long> TransicaoAsync(Guid u) =>
            await ContarAsync("SELECT count(*) FROM identity.user_permission_overrides WHERE user_id = @u AND effect = 'Deny' AND created_by_user_id IS NULL AND organization_id IS NULL AND permission IN ('PlatformCommercialRead','PlatformPriceTableManage','PlatformContractManage','PlatformDiscountManage','PlatformCommercialAuditRead')", ("u", u));

        // 1) Nem um administrador com a matriz completa remove, concede por cima ou restaura a restrição da transição: só a aprovação expressa.
        var detalhe = await api.LerAsync<JsonElement>(novoAdmin.Token, $"/platform/operators/{existente.Id}");
        Assert.All(detalhe.GetProperty("permissions").EnumerateArray().Where(p => p.GetProperty("group").GetString() == "Comercial"), p => Assert.True(p.GetProperty("transitionRestricted").GetBoolean()));
        Assert.NotEqual(HttpStatusCode.OK, await api.StatusAsync(novoAdmin.Token, HttpMethod.Delete, $"/platform/operators/{existente.Id}/permissions/PlatformCommercialRead"));
        Assert.NotEqual(HttpStatusCode.OK, await api.StatusAsync(novoAdmin.Token, HttpMethod.Put, $"/platform/operators/{existente.Id}/permissions", new { permission = "PlatformContractManage", effect = "Grant" }));
        Assert.Equal(5L, await TransicaoAsync(existente.Id));

        // Restaurar o perfil preserva as restrições da transição (descarta só as demais).
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(novoAdmin.Token, HttpMethod.Put, $"/platform/operators/{existente.Id}/permissions", new { permission = "PlatformTenantCreate", effect = "Deny" }));
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(novoAdmin.Token, HttpMethod.Post, $"/platform/operators/{existente.Id}/permissions/reset", new { }));
        Assert.Equal(5L, await TransicaoAsync(existente.Id));
        Assert.Equal(0L, await ContarAsync("SELECT count(*) FROM identity.user_permission_overrides WHERE user_id = @u AND permission = 'PlatformTenantCreate'", ("u", existente.Id)));
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(await LoginAsync(api, existente.Email), HttpMethod.Get, "/platform/commercial/price-tables"));

        // R2 (Prompt 09): restringir uma permissão pendente é legítimo — a linha ganha autor (restrição individual) e CONTINUA pendente e negada; a aprovação a preservará.
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(novoAdmin.Token, HttpMethod.Put, $"/platform/operators/{existente.Id}/permissions", new { permission = "PlatformCommercialAuditRead", effect = "Deny" }));
        Assert.Equal(5L, await ContarAsync("SELECT count(*) FROM identity.user_permission_overrides WHERE user_id = @u AND commercial_approval_pending AND effect = 'Deny'", ("u", existente.Id)));

        // 2) Manutenção legítima pelo administrador EXISTENTE (ainda não aprovado, também restrito): trocar o papel de um operador existente sem ampliar privilégio é permitido (o resultado continua coberto).
        var tokenAdminExistente = await LoginAsync(api, adminExistente.Email);
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(tokenAdminExistente, HttpMethod.Put, $"/platform/operators/{existente.Id}/role", new { role = "PlatformViewer" }));
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(await LoginAsync(api, existente.Email), HttpMethod.Get, "/platform/commercial/price-tables")); // segue restrito: o papel não levanta a transição

        // ...mas ele NÃO admite operador novo (que nasceria com permissões comerciais que ele não tem) nem dá papel a quem não tem as restrições.
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(tokenAdminExistente, HttpMethod.Post, "/platform/operators", new { email = $"n{Guid.NewGuid():N}"[..12] + "@plataforma.local", displayName = "Novo sintético", role = "PlatformViewer" }));
        var novoViewer = await OperadorAsync(api, Role.PlatformViewer);
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(tokenAdminExistente, HttpMethod.Put, $"/platform/operators/{novoViewer.Id}/role", new { role = "PlatformCommercial" }));

        // 3) Aprovação expressa: remove as restrições da transição; a restrição INDIVIDUAL decidida depois, com autor, vale normalmente.
        Assert.Equal(0, await IaBimeta.Api.Provisioning.CommercialAccessCommand.ExecuteAsync(api.Services, new[] { "approve", "--operator", existente.Email, "--confirm" }, new StringWriter()));
        Assert.Equal(0L, await ContarAsync("SELECT count(*) FROM identity.user_permission_overrides WHERE user_id = @u AND created_by_user_id IS NULL", ("u", existente.Id)));
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(novoAdmin.Token, HttpMethod.Put, $"/platform/operators/{existente.Id}/permissions", new { permission = "PlatformCommercialAuditRead", effect = "Deny" }));
        Assert.Equal(1L, await ContarAsync("SELECT count(*) FROM identity.user_permission_overrides WHERE user_id = @u AND permission = 'PlatformCommercialAuditRead' AND created_by_user_id = @a", ("u", existente.Id), ("a", novoAdmin.Id)));
        var tokenExistente = await LoginAsync(api, existente.Email);
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(tokenExistente, HttpMethod.Get, "/platform/commercial/price-tables"));
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(tokenExistente, HttpMethod.Get, "/platform/commercial/audit"));
    }

    // ===================== E072A-04-03 =====================

    [Fact]
    public async Task E072A_04_03_consulta_por_data_escolhe_o_contrato_da_data_e_nao_mostra_conhecimento_posterior()
    {
        var relogio = new RelogioAjustavel(DateTimeOffset.UtcNow);
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false), relogio);
        var admin = await OperadorAsync(api, Role.PlatformAdministrator);
        var token = await LoginAsync(api, admin.Email);
        var slug = await EmpresaAsync(api, token);
        var (_, versao) = await TabelaPublicadaAsync(api, token);
        var rota = $"/platform/companies/{slug}/commercial";
        var relogioComercial = new CommercialClock(relogio, new CommercialTimeZoneOptions());

        // D0: contrato A (5 licenças) e condição C1 (10%) a partir de M1, sem fim.
        var d0 = relogioComercial.Today();
        var m1 = new DateOnly(d0.Year, d0.Month, 1).AddMonths(1);
        var (s, t) = await ChamarAsync(api, token, HttpMethod.Post, rota + "/contract", new { versionId = versao, quantity = 5, plannedStartDate = m1, confirm = true, reason = "nova-contratacao-em-preparacao" });
        Assert.Equal(HttpStatusCode.Created, s);
        var contratoA = Contrato(t).GetProperty("id").GetGuid();
        (s, t) = await ChamarAsync(api, token, HttpMethod.Post, rota + "/conditions", new { kind = "PercentDiscount", value = "10.0000", validFrom = m1, confirm = true, reason = "negociacao-comercial" });
        Assert.Equal(HttpStatusCode.Created, s);
        var c1 = Contrato(t).GetProperty("conditions")[0].GetProperty("id").GetGuid();

        // D1 = M1 + 2 dias: o encerramento de C1 em M3 é programado (conhecimento POSTERIOR a D0).
        relogio.Agora = relogio.Agora.AddDays(m1.DayNumber - d0.DayNumber + 2);
        token = await LoginAsync(api, admin.Email);
        var d1 = relogioComercial.Today();
        (s, _) = await ChamarAsync(api, token, HttpMethod.Post, $"{rota}/conditions/{c1}/schedule-end", new { validUntil = m1.AddMonths(2), confirm = true, reason = "fim-da-negociacao" });
        Assert.Equal(HttpStatusCode.OK, s);

        // D2 = D1 + 7 dias: A é descartado e substituído por B (8 licenças).
        relogio.Agora = relogio.Agora.AddDays(7);
        token = await LoginAsync(api, admin.Email);
        var d2 = relogioComercial.Today();
        var atual = await api.LerAsync<JsonElement>(token, rota + "/contract");
        (s, _) = await ChamarAsync(api, token, HttpMethod.Post, rota + "/contract/discard", new { confirm = true, reason = "desistencia-do-cliente", revision = Contrato(atual).GetProperty("revision").GetInt32() });
        Assert.Equal(HttpStatusCode.OK, s);
        (s, t) = await ChamarAsync(api, token, HttpMethod.Post, rota + "/contract", new { versionId = versao, quantity = 8, plannedStartDate = m1.AddMonths(1), confirm = true, reason = "nova-contratacao-em-preparacao" });
        Assert.Equal(HttpStatusCode.Created, s);
        var contratoB = Contrato(t).GetProperty("id").GetGuid();

        // Em D0: o contrato é A; registrado = só o que existia em D0; a futura C1 aparece COMO ERA EM D0 (sem fim), não com o fim programado depois.
        var emD0 = await api.LerAsync<JsonElement>(token, $"{rota}/contract/history?asOf={d0:yyyy-MM-dd}");
        Assert.Equal(contratoA, emD0.GetProperty("contractId").GetGuid());
        Assert.Equal(new[] { "contract.prepared", "condition.registered" }, emD0.GetProperty("recorded").EnumerateArray().Select(e => e.GetProperty("kind").GetString()));
        var futura = Assert.Single(emD0.GetProperty("futureKnownAtDate").EnumerateArray());
        Assert.Equal(c1, futura.GetProperty("id").GetGuid());
        Assert.Equal(JsonValueKind.Null, futura.GetProperty("validUntil").ValueKind);
        Assert.Equal(JsonValueKind.Null, futura.GetProperty("endScheduledOn").ValueKind);
        Assert.Equal(5, emD0.GetProperty("effective").GetProperty("licensedQuantity").GetInt32());

        // Entre D1 e D2: ainda A (5 licenças), e o efetivo usa o conhecimento ATUAL (C1 vigente no mês da data).
        var emD1 = await api.LerAsync<JsonElement>(token, $"{rota}/contract/history?asOf={d1:yyyy-MM-dd}");
        Assert.Equal(contratoA, emD1.GetProperty("contractId").GetGuid());
        Assert.Equal((5, c1), (emD1.GetProperty("effective").GetProperty("licensedQuantity").GetInt32(), emD1.GetProperty("effective").GetProperty("condition").GetProperty("id").GetGuid()));
        Assert.DoesNotContain("contract.discarded", emD1.GetProperty("recorded").EnumerateArray().Select(e => e.GetProperty("kind").GetString()));

        // Em D2 (descarte e substituição): o contrato aberto naquela data é B.
        var emD2 = await api.LerAsync<JsonElement>(token, $"{rota}/contract/history?asOf={d2:yyyy-MM-dd}");
        Assert.Equal(contratoB, emD2.GetProperty("contractId").GetGuid());
        Assert.Equal(8, emD2.GetProperty("effective").GetProperty("licensedQuantity").GetInt32());

        // Antes de qualquer registro: não há contrato na data.
        Assert.Equal(HttpStatusCode.NotFound, await api.StatusAsync(token, HttpMethod.Get, $"{rota}/contract/history?asOf={d0.AddDays(-1):yyyy-MM-dd}"));
    }

    // ===================== E072A-04-04 =====================

    [Fact]
    public async Task E072A_04_04_ampliacoes_sucessivas_entre_meses_com_condicoes_diferentes_cobram_so_o_acrescimo_de_licencas()
    {
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await OperadorAsync(api, Role.PlatformAdministrator);
        var slug = await EmpresaAsync(api, admin.Token);
        var (_, versao) = await TabelaPublicadaAsync(api, admin.Token, FaixaUnicaDeDezReais);
        var rota = $"/platform/companies/{slug}/commercial";
        var m1 = ProximoMes();
        var m2 = ProximoMes(2);

        // R$ 10,00 por licença; 50% de desconto só em M1; 10 licenças.
        Assert.Equal(HttpStatusCode.Created, (await ChamarAsync(api, admin.Token, HttpMethod.Post, rota + "/contract", new { versionId = versao, quantity = 10, plannedStartDate = m1, confirm = true, reason = "nova-contratacao-em-preparacao" })).Status);
        Assert.Equal(HttpStatusCode.Created, (await ChamarAsync(api, admin.Token, HttpMethod.Post, rota + "/conditions", new { kind = "PercentDiscount", value = "50.0000", validFrom = m1, validUntil = m2, confirm = true, reason = "negociacao-comercial" })).Status);

        // 20 licenças no dia 10 de M1; 30 licenças no dia 15 de M2.
        var (s, exp) = await ChamarAsync(api, admin.Token, HttpMethod.Post, "/platform/commercial/simulations/expansion",
            new { scenario = new { companySlug = slug }, events = new[] { new { quantity = 20, availabilityDate = m1.AddDays(9) }, new { quantity = 30, availabilityDate = m2.AddDays(14) } } });
        Assert.Equal(HttpStatusCode.OK, s);

        var e1 = exp.GetProperty("months")[0].GetProperty("events")[0];
        var n1 = DateTime.DaysInMonth(m1.Year, m1.Month);
        Assert.Equal(("50.00", "100.00", "50.00"), (e1.GetProperty("previousMonthly").GetString(), e1.GetProperty("newMonthly").GetString(), e1.GetProperty("delta").GetString()));
        Assert.Equal(Esperado(50m, n1 - 10 + 1, n1), e1.GetProperty("prorated").GetString());

        // Em M2 o desconto já não vale: a anterior é 20 × 10,00 = 200,00 (não os 100,00 de M1), a nova 300,00, o acréscimo 100,00 — só o das licenças.
        var e2 = exp.GetProperty("months")[1].GetProperty("events")[0];
        var n2 = DateTime.DaysInMonth(m2.Year, m2.Month);
        Assert.Equal(("200.00", "300.00", "100.00"), (e2.GetProperty("previousMonthly").GetString(), e2.GetProperty("newMonthly").GetString(), e2.GetProperty("delta").GetString()));
        Assert.Equal((n2 - 15 + 1, n2), (e2.GetProperty("remainingDays").GetInt32(), e2.GetProperty("periodDays").GetInt32()));
        Assert.Equal(Esperado(100m, n2 - 15 + 1, n2), e2.GetProperty("prorated").GetString());
        if (n2 == 28)
        {
            Assert.Equal("50.00", e2.GetProperty("prorated").GetString()); // o exemplo da auditoria, literalmente
        }

        static string Esperado(decimal delta, int r, int n) => Math.Round(delta * r / n, 2, MidpointRounding.AwayFromZero).ToString("0.00", System.Globalization.CultureInfo.InvariantCulture);
    }

    // ===================== E072A-04-05 =====================

    [Fact]
    public async Task E072A_04_05_alterar_o_contrato_preserva_o_termino_planejado_salvo_alteracao_ou_remocao_expressa()
    {
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await OperadorAsync(api, Role.PlatformAdministrator);
        var slug = await EmpresaAsync(api, admin.Token);
        var (_, versao) = await TabelaPublicadaAsync(api, admin.Token);
        var rota = $"/platform/companies/{slug}/commercial";
        var fim = ProximoMes(7);

        var (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Post, rota + "/contract", new { versionId = versao, quantity = 3, plannedStartDate = ProximoMes(), plannedEndDate = fim, confirm = true, reason = "nova-contratacao-em-preparacao" });
        Assert.Equal(HttpStatusCode.Created, s);

        async Task<JsonElement> AlterarAsync(int quantidade, object extra, HttpStatusCode esperado)
        {
            var atual = Contrato(await api.LerAsync<JsonElement>(admin.Token, rota + "/contract"));
            var corpo = new Dictionary<string, object?>
            {
                ["versionId"] = versao, ["quantity"] = quantidade, ["plannedStartDate"] = ProximoMes(), ["revision"] = atual.GetProperty("revision").GetInt32(), ["confirm"] = true, ["reason"] = "revisao-de-quantidade",
            };
            foreach (var p in extra.GetType().GetProperties())
            {
                corpo[p.Name] = p.GetValue(extra);
            }

            var (st, r) = await ChamarAsync(api, admin.Token, HttpMethod.Put, rota + "/contract", corpo);
            Assert.Equal(esperado, st);
            return r;
        }

        // Ausência de alteração (como a interface antiga enviava, sem o campo): o término é PRESERVADO.
        var r1 = await AlterarAsync(4, new { }, HttpStatusCode.OK);
        Assert.Equal(fim, DateOnly.Parse(Contrato(r1).GetProperty("plannedEndDate").GetString()!));
        var r2 = await AlterarAsync(5, new { plannedEndDateAction = "keep" }, HttpStatusCode.OK);
        Assert.Equal(fim, DateOnly.Parse(Contrato(r2).GetProperty("plannedEndDate").GetString()!));

        // Alteração expressa.
        var r3 = await AlterarAsync(5, new { plannedEndDateAction = "set", plannedEndDate = ProximoMes(9) }, HttpStatusCode.OK);
        Assert.Equal(ProximoMes(9), DateOnly.Parse(Contrato(r3).GetProperty("plannedEndDate").GetString()!));

        // Combinações contraditórias são recusadas, sem gravar.
        Assert.Equal("commercial.invalid-input", Codigo(await AlterarAsync(6, new { plannedEndDateAction = "set" }, HttpStatusCode.UnprocessableEntity)));
        Assert.Equal("commercial.invalid-input", Codigo(await AlterarAsync(6, new { plannedEndDateAction = "clear", plannedEndDate = ProximoMes(9) }, HttpStatusCode.UnprocessableEntity)));
        Assert.Equal("commercial.invalid-input", Codigo(await AlterarAsync(6, new { plannedEndDateAction = "apagar" }, HttpStatusCode.UnprocessableEntity)));

        // Remoção expressa.
        var r4 = await AlterarAsync(6, new { plannedEndDateAction = "clear" }, HttpStatusCode.OK);
        Assert.Equal(JsonValueKind.Null, Contrato(r4).GetProperty("plannedEndDate").ValueKind);

        // O histórico registra a intenção e o instantâneo de cada alteração.
        var hist = await api.LerAsync<JsonElement>(admin.Token, rota + "/contract/history");
        var mudancas = hist.GetProperty("recorded").EnumerateArray().Where(e => e.GetProperty("kind").GetString() == "contract.changed").ToList();
        Assert.Equal(4, mudancas.Count);
        Assert.Equal(new[] { fim.ToString("yyyy-MM-dd"), fim.ToString("yyyy-MM-dd"), ProximoMes(9).ToString("yyyy-MM-dd"), null },
            mudancas.Select(e => e.GetProperty("snapshot").GetProperty("plannedEndDate").ValueKind == JsonValueKind.Null ? null : e.GetProperty("snapshot").GetProperty("plannedEndDate").GetString()));
        Assert.Equal(new[] { "planned-end:keep", "planned-end:keep", "planned-end:set", "planned-end:clear" }, mudancas.Select(e => e.GetProperty("snapshot").GetProperty("detail").GetString()));
    }
    // ===================== VC-2A-02 =====================

    [Fact]
    public async Task VC_2A_02_auditoria_comercial_vai_da_outbox_a_trilha_pelo_reconciliador_real_do_Worker_uma_vez_so_e_aparece_na_consulta()
    {
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var comercial = await OperadorAsync(api, Role.PlatformCommercial);
        var nome = "SINTÉTICA auditoria " + Guid.NewGuid().ToString("N")[..8];
        var (s, t) = await ChamarAsync(api, comercial.Token, HttpMethod.Post, "/platform/commercial/price-tables", new { name = nome, currency = "BRL" });
        Assert.Equal(HttpStatusCode.Created, s);
        var tabela = t.GetProperty("table").GetProperty("id").GetGuid().ToString();
        const string Operacao = "platform.commercial.price-table.create";

        // 1) A operação autorizada deixou exatamente UMA linha na outbox (mesma transação da escrita), com o ator e o recurso, sem valores; ainda não está na trilha nem na consulta.
        Assert.Equal(1L, await ContarAsync("SELECT count(*) FROM identity.audit_outbox WHERE operation = @o AND resource_id = @r AND actor_user_id = @u AND outcome = 1", ("o", Operacao), ("r", tabela), ("u", comercial.Id)));
        Assert.Equal(0L, await ContarAsync("SELECT count(*) FROM audit.audit_events WHERE operation = @o AND resource_id = @r", ("o", Operacao), ("r", tabela)));
        bool NaConsulta(JsonElement pagina) => pagina.GetProperty("items").EnumerateArray().Any(e => e.GetProperty("resourceId").GetString() == tabela);
        Assert.False(NaConsulta(await api.LerAsync<JsonElement>(comercial.Token, $"/platform/commercial/audit?operation={Operacao}&pageSize=200")));

        // Cópia da linha (para simular a reentrega de uma linha já aceita pela trilha: o Worker caiu antes de apagá-la).
        await using var copia = new NpgsqlConnection(Banco.ConnectionString);
        await copia.OpenAsync();
        await using (var guardar = new NpgsqlCommand("CREATE TEMP TABLE copia_outbox AS SELECT * FROM identity.audit_outbox WHERE operation = @o AND resource_id = @r", copia))
        {
            guardar.Parameters.AddWithValue("o", Operacao);
            guardar.Parameters.AddWithValue("r", tabela);
            await guardar.ExecuteNonQueryAsync();
        }

        await using (var contar = new NpgsqlCommand("SELECT count(*) FROM copia_outbox", copia))
        {
            Assert.Equal(1L, Convert.ToInt64(await contar.ExecuteScalarAsync()));
        }

        // 2) O reconciliador REAL do Worker (host do Worker montado com a configuração de desenvolvimento, não iniciado; um ciclo).
        using var worker = IaBimeta.Worker.WorkerHost.Build(["--environment=Development"], builder => builder.Configuration.AddInMemoryCollection(new Dictionary<string, string?>
        {
            ["ConnectionStrings:Default"] = Banco.ConnectionString,
            ["Channels:Secrets:ActiveKeyId"] = PostgresFixture.IdDaChaveDeTeste,
            [$"Channels:Secrets:Keys:{PostgresFixture.IdDaChaveDeTeste}"] = PostgresFixture.ChaveDeCifraDeTeste,
        }));
        var tipo = typeof(IaBimeta.Worker.WorkerHost).Assembly.GetType("IaBimeta.Worker.IdentityAuditReconciler", throwOnError: true)!;
        var reconciliador = worker.Services.GetService(tipo)!;
        async Task<int> CicloAsync() => await (Task<int>)tipo.GetMethod("RunOnceAsync")!.Invoke(reconciliador, new object[] { CancellationToken.None })!;
        var entregues = 0;
        for (var i = 0; i < 20 && await ContarAsync("SELECT count(*) FROM identity.audit_outbox WHERE operation = @o AND resource_id = @r", ("o", Operacao), ("r", tabela)) > 0; i++)
        {
            entregues += await CicloAsync();
        }

        Assert.True(entregues >= 1);
        Assert.Equal(0L, await ContarAsync("SELECT count(*) FROM identity.audit_outbox WHERE operation = @o AND resource_id = @r", ("o", Operacao), ("r", tabela)));
        Assert.Equal(1L, await ContarAsync("SELECT count(*) FROM audit.audit_events WHERE operation = @o AND resource_id = @r AND actor_user_id = @u AND outcome = 1 AND reason IS NULL", ("o", Operacao), ("r", tabela), ("u", comercial.Id)));

        // 3) A consulta administrativa comercial mostra o evento (ator, tipo de recurso, resultado), sem valores.
        var evento = (await api.LerAsync<JsonElement>(comercial.Token, $"/platform/commercial/audit?operation={Operacao}&pageSize=200")).GetProperty("items").EnumerateArray().Single(e => e.GetProperty("resourceId").GetString() == tabela);
        Assert.Equal((comercial.Id, "price-table", "Success"), (evento.GetProperty("actorUserId").GetGuid(), evento.GetProperty("resourceType").GetString(), evento.GetProperty("outcome").GetString()));
        Assert.DoesNotContain("unitPrice", evento.GetRawText(), StringComparison.OrdinalIgnoreCase);

        // 4) Idempotência: a mesma linha entregue DE NOVO (reentrega) não duplica o evento na trilha.
        await using (var reinserir = new NpgsqlCommand("INSERT INTO identity.audit_outbox SELECT * FROM copia_outbox", copia))
        {
            Assert.Equal(1, await reinserir.ExecuteNonQueryAsync());
        }

        for (var i = 0; i < 20 && await ContarAsync("SELECT count(*) FROM identity.audit_outbox WHERE operation = @o AND resource_id = @r", ("o", Operacao), ("r", tabela)) > 0; i++)
        {
            await CicloAsync();
        }

        Assert.Equal(0L, await ContarAsync("SELECT count(*) FROM identity.audit_outbox WHERE operation = @o AND resource_id = @r", ("o", Operacao), ("r", tabela)));
        Assert.Equal(1L, await ContarAsync("SELECT count(*) FROM audit.audit_events WHERE operation = @o AND resource_id = @r", ("o", Operacao), ("r", tabela)));
    }
}
