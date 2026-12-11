using System.Net;
using System.Text.Json;
using IaBimeta.Identity.Infrastructure;
using IaBimeta.Identity.Domain;
using Npgsql;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// Prompt 07 (reauditoria do Prompt 06): R1 (autorização administrativa consolidada — toda alteração de permissão confere o RESULTADO contra a autoridade RELIDA sob a trava), R2 (a aprovação comercial pendente da
/// transição H22 é preservada em todas as operações administrativas) e P3 (motivo dos eventos derivados coerente com o catálogo). API real, PostgreSQL real, identidades SINTÉTICAS.
/// </summary>
public sealed partial class GestaoComercialApiTests
{
    private static readonly string[] Comerciais = { "PlatformCommercialRead", "PlatformPriceTableManage", "PlatformContractManage", "PlatformDiscountManage", "PlatformCommercialAuditRead" };

    private Task<long> RestricoesDaTransicaoAsync(Guid usuario) =>
        ContarAsync("SELECT count(*) FROM identity.user_permission_overrides WHERE user_id = @u AND effect = 'Deny' AND created_by_user_id IS NULL AND organization_id IS NULL AND permission IN ('PlatformCommercialRead','PlatformPriceTableManage','PlatformContractManage','PlatformDiscountManage','PlatformCommercialAuditRead')", ("u", usuario));

    private async Task AplicarTransicaoAsync(params Guid[] existentes)
    {
        await using var c = new NpgsqlConnection(Banco.ConnectionString);
        await c.OpenAsync();
        await using var comando = new NpgsqlCommand(CommercialAccessTransitionSql.Build(existentes), c);
        Assert.Equal(5 * existentes.Length, await comando.ExecuteNonQueryAsync());
        await using var marca = new NpgsqlCommand(CommercialAccessTransitionSql.MarkPending(existentes), c); // o que a Licensing04 grava (R2, Prompt 09)
        Assert.Equal(5 * existentes.Length, await marca.ExecuteNonQueryAsync());
    }

    // ===================== R2 =====================

    [Fact]
    public async Task R2_aprovacao_comercial_pendente_e_preservada_e_restricao_individual_legitima_coexiste_e_sobrevive_a_aprovacao()
    {
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await OperadorAsync(api, Role.PlatformAdministrator); // NOVO: matriz completa
        var existente = await OperadorAsync(api, Role.PlatformCommercial);
        await AplicarTransicaoAsync(existente.Id);
        var negadosAntes = await ContarAsync("SELECT count(*) FROM audit.audit_events WHERE outcome = 2 AND actor_user_id = @a AND resource_id = @r", ("a", admin.Id), ("r", existente.Id.ToString()));
        Task<long> PendentesAsync() => ContarAsync("SELECT count(*) FROM identity.user_permission_overrides WHERE user_id = @u AND commercial_approval_pending AND effect = 'Deny'", ("u", existente.Id));
        Task<long> IndividuaisAsync() => ContarAsync("SELECT count(*) FROM identity.user_permission_overrides WHERE user_id = @u AND effect = 'Deny' AND created_by_user_id IS NOT NULL", ("u", existente.Id));
        async Task SemAcessoComercialAsync()
        {
            var token = await LoginAsync(api, existente.Email);
            foreach (var rota in new[] { "/platform/commercial/price-tables", "/platform/commercial/audit" })
            {
                Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(token, HttpMethod.Get, rota));
            }
        }

        Assert.Equal(5L, await PendentesAsync());

        // Conceder e remover a pendência em si são recusados (só a aprovação expressa a resolve), um a um, com Denied auditado.
        foreach (var p in Comerciais)
        {
            Assert.NotEqual(HttpStatusCode.OK, await api.StatusAsync(admin.Token, HttpMethod.Put, $"/platform/operators/{existente.Id}/permissions", new { permission = p, effect = "Grant" }));
            Assert.NotEqual(HttpStatusCode.OK, await api.StatusAsync(admin.Token, HttpMethod.Delete, $"/platform/operators/{existente.Id}/permissions/{p}"));
        }

        Assert.Equal(negadosAntes + 10, await ContarAsync("SELECT count(*) FROM audit.audit_events WHERE outcome = 2 AND actor_user_id = @a AND resource_id = @r", ("a", admin.Id), ("r", existente.Id.ToString())));

        // R2 (Prompt 09): RESTRINGIR uma permissão pendente é legítimo e não exige autorização comercial prévia — a linha continua pendente e negada, agora com autor (restrição individual).
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(admin.Token, HttpMethod.Put, $"/platform/operators/{existente.Id}/permissions", new { permission = "PlatformCommercialAuditRead", effect = "Deny" }));
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(admin.Token, HttpMethod.Put, $"/platform/operators/{existente.Id}/permissions", new { permission = "PlatformContractManage", effect = "Deny" }));
        Assert.Equal((5L, 2L), (await PendentesAsync(), await IndividuaisAsync()));
        await SemAcessoComercialAsync();

        // O antigo contorno (restringir → remover/restaurar) agora só retira a restrição individual: a permissão volta a ser pendente e continua NEGADA — nunca efetiva.
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(admin.Token, HttpMethod.Delete, $"/platform/operators/{existente.Id}/permissions/PlatformContractManage"));
        Assert.Equal((5L, 1L), (await PendentesAsync(), await IndividuaisAsync()));
        await SemAcessoComercialAsync();
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(admin.Token, HttpMethod.Post, $"/platform/operators/{existente.Id}/permissions/reset", new { }));
        Assert.Equal((5L, 0L), (await PendentesAsync(), await IndividuaisAsync()));
        await SemAcessoComercialAsync();

        // Restrição individual decidida de novo; as manutenções legítimas a preservam junto da pendência.
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(admin.Token, HttpMethod.Put, $"/platform/operators/{existente.Id}/permissions", new { permission = "PlatformCommercialAuditRead", effect = "Deny" }));
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(admin.Token, HttpMethod.Put, $"/platform/operators/{existente.Id}/role", new { role = "PlatformAdministrator" }));
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(admin.Token, HttpMethod.Put, $"/platform/operators/{existente.Id}/role", new { role = "PlatformCommercial" }));
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(admin.Token, HttpMethod.Post, $"/platform/operators/{existente.Id}/deactivate", new { }));
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(admin.Token, HttpMethod.Post, $"/platform/operators/{existente.Id}/reactivate", new { }));
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(admin.Token, HttpMethod.Put, $"/platform/operators/{existente.Id}", new { email = existente.Email, displayName = "Operador comercial sintético renomeado" }));
        Assert.Equal((5L, 1L), (await PendentesAsync(), await IndividuaisAsync()));
        await SemAcessoComercialAsync();

        // As situações ficam distinguíveis no detalhe (pendente; pendente + individual) e no relatório.
        var detalhe = await api.LerAsync<JsonElement>(admin.Token, $"/platform/operators/{existente.Id}");
        var comerciais = detalhe.GetProperty("permissions").EnumerateArray().Where(p => Comerciais.Contains(p.GetProperty("code").GetString())).ToList();
        Assert.All(comerciais, p => Assert.Equal((true, false), (p.GetProperty("transitionRestricted").GetBoolean(), p.GetProperty("effective").GetBoolean())));
        Assert.Equal(new[] { "PlatformCommercialAuditRead" }, comerciais.Where(p => p.GetProperty("individualRestriction").GetBoolean()).Select(p => p.GetProperty("code").GetString()));
        var relatorio = new StringWriter();
        Assert.Equal(0, await IaBimeta.Api.Provisioning.CommercialAccessCommand.ExecuteAsync(api.Services, new[] { "report" }, relatorio));
        Assert.Contains("restrições individuais: [PlatformCommercialAuditRead]", relatorio.ToString());

        // A aprovação expressa encerra as pendências e PRESERVA a restrição individual (sem janela em que ela fique efetiva: a linha nunca sai).
        var saida = new StringWriter();
        Assert.Equal(0, await IaBimeta.Api.Provisioning.CommercialAccessCommand.ExecuteAsync(api.Services, new[] { "approve", "--operator", existente.Email, "--confirm" }, saida));
        Assert.Contains("4 restrição(ões) da transição removida(s)", saida.ToString());
        Assert.Contains("1 restrição(ões) individual(is) preservada(s)", saida.ToString());
        Assert.Equal((0L, 1L), (await PendentesAsync(), await IndividuaisAsync()));
        Assert.Equal(1L, await ContarAsync("SELECT count(*) FROM identity.user_permission_overrides WHERE user_id = @u AND permission = 'PlatformCommercialAuditRead' AND effect = 'Deny' AND created_by_user_id = @a AND NOT commercial_approval_pending", ("u", existente.Id), ("a", admin.Id)));
        Assert.Equal(1L, await ContarAsync("SELECT count(*) FROM identity.audit_outbox WHERE operation = 'platform.commercial.access.approve' AND resource_id = @r", ("r", existente.Id.ToString())));
        var tokenAprovado = await LoginAsync(api, existente.Email);
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(tokenAprovado, HttpMethod.Get, "/platform/commercial/price-tables"));
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(tokenAprovado, HttpMethod.Get, "/platform/commercial/audit"));

        // Depois da aprovação, a restrição individual é uma restrição comum: restaurar o padrão a remove (decisão administrativa, coberta pelo administrador).
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(admin.Token, HttpMethod.Post, $"/platform/operators/{existente.Id}/permissions/reset", new { }));
        Assert.Equal(0L, await ContarAsync("SELECT count(*) FROM identity.user_permission_overrides WHERE user_id = @u", ("u", existente.Id)));
    }

    [Fact]
    public async Task R2_o_banco_recusa_pendencia_que_nao_seja_restricao_comercial()
    {
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var existente = await OperadorAsync(api, Role.PlatformCommercial);
        await AplicarTransicaoAsync(existente.Id);
        await using var c = new NpgsqlConnection(Banco.ConnectionString);
        await c.OpenAsync();
        foreach (var sql in new[]
        {
            "UPDATE identity.user_permission_overrides SET effect = 'Grant' WHERE user_id = @u AND permission = 'PlatformContractManage'",
            "UPDATE identity.user_permission_overrides SET commercial_approval_pending = TRUE, effect = 'Deny' WHERE user_id = @u AND permission = 'PlatformTenantRead'",
        })
        {
            if (sql.Contains("PlatformTenantRead", StringComparison.Ordinal))
            {
                await using var insere = new NpgsqlCommand("INSERT INTO identity.user_permission_overrides (tenant_id, id, user_id, organization_id, permission, effect, created_at, created_by_user_id) SELECT tenant_id, gen_random_uuid(), id, NULL, 'PlatformTenantRead', 'Deny', now(), id FROM identity.users WHERE id = @u", c);
                insere.Parameters.AddWithValue("u", existente.Id);
                await insere.ExecuteNonQueryAsync();
            }

            await using var comando = new NpgsqlCommand(sql, c);
            comando.Parameters.AddWithValue("u", existente.Id);
            var erro = await Assert.ThrowsAsync<PostgresException>(() => comando.ExecuteNonQueryAsync());
            Assert.Equal(PostgresErrorCodes.CheckViolation, erro.SqlState);
        }

        Assert.Equal(5L, await ContarAsync("SELECT count(*) FROM identity.user_permission_overrides WHERE user_id = @u AND commercial_approval_pending AND effect = 'Deny'", ("u", existente.Id)));
    }

    // ===================== R1 =====================

    [Fact]
    public async Task R1_concessao_individual_rele_a_autoridade_do_responsavel_sob_a_trava()
    {
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await OperadorAsync(api, Role.PlatformAdministrator);
        var outroAdmin = await OperadorAsync(api, Role.PlatformAdministrator);
        var alvo = await OperadorAsync(api, Role.PlatformViewer); // o Visualizador não tem a gestão de contratos

        // Uma mudança de autoridade (trava exclusiva) está em curso; a concessão passa pela borda e espera; a retirada da permissão do RESPONSÁVEL confirma; a releitura sob a trava recusa.
        var (c, tx) = await TravaDaPlataformaAsync(compartilhada: false);
        await using (c)
        {
            var concessao = api.StatusAsync(admin.Token, HttpMethod.Put, $"/platform/operators/{alvo.Id}/permissions", new { permission = "PlatformContractManage", effect = "Grant" });
            await EsperarNaTravaDaPlataformaAsync(concessao, "a concessão deveria esperar a mudança de autoridade em curso");
            await using (var retira = new NpgsqlCommand("INSERT INTO identity.user_permission_overrides (tenant_id, id, user_id, organization_id, permission, effect, created_at, created_by_user_id) SELECT tenant_id, gen_random_uuid(), id, NULL, 'PlatformContractManage', 'Deny', now(), @o FROM identity.users WHERE id = @u", c, tx))
            {
                retira.Parameters.AddWithValue("u", admin.Id);
                retira.Parameters.AddWithValue("o", outroAdmin.Id);
                Assert.Equal(1, await retira.ExecuteNonQueryAsync());
            }

            await tx.CommitAsync();
            Assert.Equal(HttpStatusCode.Forbidden, await concessao);
        }

        Assert.Equal(0L, await ContarAsync("SELECT count(*) FROM identity.user_permission_overrides WHERE user_id = @u", ("u", alvo.Id)));
        Assert.True(await ContarAsync("SELECT count(*) FROM audit.audit_events WHERE operation = 'platform.operator.permission.set' AND outcome = 2 AND actor_user_id = @a AND resource_id = @r", ("a", admin.Id), ("r", alvo.Id.ToString())) >= 1);

        // Sem corrida, a mesma concessão por quem TEM a permissão é aceita (a correção não bloqueia a administração legítima).
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(outroAdmin.Token, HttpMethod.Put, $"/platform/operators/{alvo.Id}/permissions", new { permission = "PlatformContractManage", effect = "Grant" }));
    }

    [Fact]
    public async Task R1_admissao_rele_a_permissao_de_gestao_de_operadores_sob_a_trava()
    {
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await OperadorAsync(api, Role.PlatformAdministrator);
        var outroAdmin = await OperadorAsync(api, Role.PlatformAdministrator);
        var email = $"r1{Guid.NewGuid():N}"[..14] + "@plataforma.local";

        var (c, tx) = await TravaDaPlataformaAsync(compartilhada: false);
        await using (c)
        {
            var admissao = api.StatusAsync(admin.Token, HttpMethod.Post, "/platform/operators", new { email, displayName = "Operador sintético R1", role = "PlatformViewer" });
            await EsperarNaTravaDaPlataformaAsync(admissao, "a admissão deveria esperar a mudança de autoridade em curso");
            await using (var retira = new NpgsqlCommand("INSERT INTO identity.user_permission_overrides (tenant_id, id, user_id, organization_id, permission, effect, created_at, created_by_user_id) SELECT tenant_id, gen_random_uuid(), id, NULL, 'PlatformOperatorManage', 'Deny', now(), @o FROM identity.users WHERE id = @u", c, tx))
            {
                retira.Parameters.AddWithValue("u", admin.Id);
                retira.Parameters.AddWithValue("o", outroAdmin.Id);
                Assert.Equal(1, await retira.ExecuteNonQueryAsync());
            }

            await tx.CommitAsync();
            Assert.Equal(HttpStatusCode.Forbidden, await admissao);
        }

        Assert.Equal(0L, await ContarAsync("SELECT count(*) FROM identity.users WHERE email = @e", ("e", email)));

        // O operador NOVO admitido por quem tem a autoridade nasce pela matriz vigente: sem nenhum ajuste (nem marca de aprovação pendente).
        var (s, corpo) = await ChamarAsync(api, outroAdmin.Token, HttpMethod.Post, "/platform/operators", new { email, displayName = "Operador sintético R1", role = "PlatformCommercial" });
        Assert.Equal(HttpStatusCode.Created, s);
        var novoId = corpo.GetProperty("operator").GetProperty("id").GetGuid();
        Assert.Equal(0L, await ContarAsync("SELECT count(*) FROM identity.user_permission_overrides WHERE user_id = @u", ("u", novoId)));
    }

    // ===================== P3 =====================

    [Fact]
    public async Task P3_eventos_derivados_da_revisao_expressa_tem_motivo_do_catalogo_e_descricao_na_auditoria_comercial()
    {
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await OperadorAsync(api, Role.PlatformAdministrator);
        var slug = await EmpresaAsync(api, admin.Token);
        var (_, versao) = await TabelaPublicadaAsync(api, admin.Token);
        var rota = $"/platform/companies/{slug}/commercial";
        var (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Post, rota + "/contract", new { versionId = versao, quantity = 6, plannedStartDate = ProximoMes(), confirm = true, reason = "nova-contratacao-em-preparacao" });
        Assert.Equal(HttpStatusCode.Created, s);
        (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Post, rota + "/conditions", new { kind = "NegotiatedFee", value = "90.00", validFrom = ProximoMes(), confirm = true, reason = "negociacao-comercial" });
        Assert.Equal(HttpStatusCode.Created, s);
        var negociada = Contrato(t).GetProperty("conditions")[0].GetProperty("id").GetGuid();
        (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Put, rota + "/contract",
            new { versionId = versao, quantity = 8, plannedStartDate = ProximoMes(), revision = Contrato(t).GetProperty("revision").GetInt32(), negotiatedFeeReview = new { mode = "replace", amount = "120.00" }, confirm = true, reason = "revisao-de-quantidade" });
        Assert.Equal(HttpStatusCode.OK, s);
        var contrato = Contrato(t).GetProperty("id").GetGuid().ToString();
        var nova = Contrato(t).GetProperty("conditions").EnumerateArray().Single(c => c.GetProperty("status").GetString() == "Registered").GetProperty("id").GetGuid().ToString();

        // Entrega pelo mesmo laço do Worker e lê pela consulta administrativa comercial.
        await IaBimeta.IntegrationTests.Embedded.EmbeddedTestSupport.EntregarTodaAuditoriaAsync(api);
        async Task<JsonElement> EventoAsync(string operacao, string recurso) =>
            (await api.LerAsync<JsonElement>(admin.Token, $"/platform/commercial/audit?operation={operacao}&pageSize=200")).GetProperty("items").EnumerateArray().Single(e => e.GetProperty("resourceId").GetString() == recurso);

        var alteracao = await EventoAsync("platform.commercial.contract.change", contrato);
        Assert.Equal(("revisao-de-quantidade", "Revisão de quantidade"), (alteracao.GetProperty("reason").GetString(), alteracao.GetProperty("reasonDescription").GetString()));
        var revisao = await EventoAsync("platform.commercial.condition.express-review", contrato);
        Assert.Equal(("revisao-por-ampliacao-ou-reducao", "Revisão por ampliação ou redução"), (revisao.GetProperty("reason").GetString(), revisao.GetProperty("reasonDescription").GetString()));

        // Os eventos DERIVADOS (cancelamento da negociada que ainda não começou e registro da nova) levam o motivo da revisão expressa de que derivam — código do catálogo, com descrição.
        foreach (var (operacao, recurso) in new[] { ("platform.commercial.condition.cancel", negociada.ToString()), ("platform.commercial.condition.register", nova) })
        {
            var e = await EventoAsync(operacao, recurso);
            Assert.Equal(("revisao-por-ampliacao-ou-reducao", "Revisão por ampliação ou redução"), (e.GetProperty("reason").GetString(), e.GetProperty("reasonDescription").GetString()));
        }

        // O código da revisão expressa NÃO é aceito numa rota direta de condição (o catálogo da própria operação vale): o evento de condição com esse motivo só nasce da revisão.
        (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Post, $"{rota}/conditions/{nova}/cancel", new { confirm = true, reason = "revisao-por-ampliacao-ou-reducao" });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "commercial.invalid-reason"), (s, Codigo(t)));
    }
}
