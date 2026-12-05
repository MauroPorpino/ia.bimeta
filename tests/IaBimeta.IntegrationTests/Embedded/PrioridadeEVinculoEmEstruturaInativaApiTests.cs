using System.Net;
using System.Text.Json;
using IaBimeta.Audit.Contracts;
using IaBimeta.ContactCenter.Domain;
using IaBimeta.Identity.Domain;
using IaBimeta.IntegrationTests.Api;
using IaBimeta.IntegrationTests.Channels;
using IaBimeta.IntegrationTests.ContactCenter;
using IaBimeta.IntegrationTests.Conversations;
using IaBimeta.SharedKernel;
using Npgsql;

namespace IaBimeta.IntegrationTests.Embedded;

/// <summary>
/// DE-E06-022 (alteração manual de PRIORIDADE) e DE-E06-023 (vínculo manual ORDINÁRIO de cliente) em contexto operacionalmente inativo (unidade, setor ou abrangência retirada), pela API REAL e PostgreSQL real: a recusa é do backend, no ponto de efetivação, sob a trava
/// estrutural compartilhada, e o ESTADO PERSISTIDO (prioridade, histórico, recibos, vínculos, auditoria de sucesso) não muda. Depois da reativação a retomada é MANUAL (nada é reprocessado). As exceções legítimas continuam: revogação de acesso da sessão
/// embutida, consentimento e a chamada assinada do servidor do sistema externo (contrato de integração). A concorrência é DETERMINÍSTICA: as barreiras são travas e linhas reais do PostgreSQL e o estado é OBSERVADO em <c>pg_locks</c> (sem Task.Delay decidindo a ordem).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PrioridadeEVinculoEmEstruturaInativaApiTests(PostgresFixture banco)
{
    private const string Cliente = "CLI-100";
    private const string Telefone = "5511999990701";

    private sealed record Cena(
        CenarioDeConversas C, ApiServer Api, string Admin, Guid OrgA, Guid OrgB, Guid Unidade, Guid Setor, Guid Fila, string TokenSupervisor,
        string TokenEmbutido, Guid ConexaoId, ErpAssinante Erp, Guid Sessao, Guid Item, Guid ItemOrgB);

    private async Task<Cena> MontarAsync(string prefixo, string modo = "FullAttendant", ApiServer? api = null)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var orgA = c.OrganizacaoId;
        var orgB = (await banco.CriarOrganizacaoAsync(c.Tenant, $"Organização B {prefixo}")).Id;
        var admin = await banco.CriarAdministradorDoTenantAsync(c.Tenant);
        api ??= await ApiServer.StartAsync("Production", EmbeddedTestSupport.Configuracao());
        var token = await api.LoginAsync(admin);
        var conexao = await api.CriarAsync<ConexaoDto>(token, "/embedded/connections", new
        {
            organizationId = orgA, name = "ERP", mode = modo, provisioning = "JitAttendant", allowedOrigins = new[] { EmbeddedTestSupport.Origem }, allowStartConversation = false,
        });
        var chave = await api.CriarAsync<ChaveCriadaDto>(token, $"/embedded/connections/{conexao.Id}/keys", new { });
        var erp = new ErpAssinante(api, chave.KeyId, chave.Secret);

        var unidade = await c.CriarUnidadeAsync(orgA, "Matriz " + prefixo, matriz: true);
        var setor = await c.CriarSetorAsync(unidade, "Triagem");
        var fila = (await c.CriarFilaAsync("Fila A", organizacao: orgA)).Id;
        var filaB = (await c.CriarFilaAsync("Fila B", organizacao: orgB)).Id;
        var unidadeB = await c.CriarUnidadeAsync(orgB, "Matriz B " + prefixo, matriz: true);
        var canalB = await c.CriarCanalAsync(new[] { unidadeB }, unidadeB, organizacao: orgB);

        var supervisor = await banco.CriarUsuarioAsync(c.Tenant, orgA, Role.Attendant);
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(token, HttpMethod.Put, $"/contact-center/queues/{fila}/members/{supervisor.Id}", new { role = "Supervisor" }));
        var tokenSupervisor = await api.LoginAsync(supervisor);

        var verifier = EmbeddedTestSupport.NovoVerifier();
        var ticket = await erp.EmitirAsync("u-prio-vinculo", EmbeddedTestSupport.Challenge(verifier), cliente: Cliente);
        var troca = await EmbeddedTestSupport.TrocarAsync(api, ticket.Ticket, verifier);
        await c.AdicionarAtendenteAsync(fila, troca.User.Id);

        var sessao = (await c.EntrarAsync(Telefone, unidade: unidade, setor: setor)).SessionId;
        var item = (await c.NaFilaAsync(sessao, fila)).Id;
        var sessaoB = (await c.EntrarAsync("5511999990702", organizacao: orgB, unidade: unidadeB, canal: canalB)).SessionId;
        var itemB = (await c.NaFilaAsync(sessaoB, filaB)).Id;
        return new Cena(c, api, token, orgA, orgB, unidade, setor, fila, tokenSupervisor, troca.Token, conexao.Id, erp, sessao, item, itemB);
    }

    // ---- Acesso ao estado persistido (só leitura) ----

    private async Task<long> EscalarAsync(string sql, params (string Nome, object Valor)[] parametros)
    {
        await using var conexao = new NpgsqlConnection(banco.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand(sql, conexao);
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        return Convert.ToInt64(await comando.ExecuteScalarAsync());
    }

    private async Task<(int Prioridade, int Historico, long Recibos, int AuditoriasDeSucesso)> PrioridadeAsync(Cena s)
    {
        var item = (await s.C.ItemAsync(s.Item))!;
        var historico = (await s.C.HistoricoDoItemAsync(s.Item))!.Count;
        var recibos = await EscalarAsync("select count(*) from contact_center.queue_operations where tenant_id = @t and item_id = @i", ("t", s.C.Tenant.TenantId.Value), ("i", s.Item));
        var auditorias = (await s.C.AuditoriaAsync("contact-center.item.priority", s.Item.ToString())).Count(e => e.Outcome == AuditOutcome.Success);
        return (item.Priority, historico, recibos, auditorias);
    }

    private Task<long> VinculosAtivosAsync(Cena s) =>
        EscalarAsync("select count(*) from conversations.contact_external_links where tenant_id = @t and unlinked_at is null", ("t", s.C.Tenant.TenantId.Value));

    private Task<long> VinculosTotaisAsync(Cena s) =>
        EscalarAsync("select count(*) from conversations.contact_external_links where tenant_id = @t", ("t", s.C.Tenant.TenantId.Value));

    private Task<long> AuditoriasDoVinculoAsync(Cena s) =>
        EscalarAsync("select count(*) from conversations.outbox_message where tenant_id = @t and event_type = 'conversations.audit-requested'", ("t", s.C.Tenant.TenantId.Value));

    // ---- Alterações de estrutura (a API real) ----

    private static async Task AlterarAsync(Cena s, string rota, bool ativo)
    {
        using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, rota + "/status", new { active = ativo, reason = "Teste DE-E06-022/023", confirmed = true });
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
    }

    private static async Task CoberturaAsync(Cena s, object corpo)
    {
        using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Put, $"/departments/{s.Setor}/coverage", corpo);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    private static object Selecionada(params (Guid Org, Guid? Unidade)[] alvos) =>
        new { mode = "Selected", targets = alvos.Select(a => new { organizationId = a.Org, businessUnitId = a.Unidade }).ToArray() };

    /// <summary>Os três contextos que deixam de operar: a unidade, o setor e a retirada da abrangência (o setor deixa de atender a unidade), cada um com a sua reativação.</summary>
    private static IEnumerable<(string Nome, Func<Cena, Task> Inativar, Func<Cena, Task> Reativar)> Contextos()
    {
        yield return ("unidade", s => AlterarAsync(s, $"/business-units/{s.Unidade}", false), s => AlterarAsync(s, $"/business-units/{s.Unidade}", true));
        yield return ("setor", s => AlterarAsync(s, $"/departments/{s.Setor}", false), s => AlterarAsync(s, $"/departments/{s.Setor}", true));
        yield return (
            "abrangencia",
            async s =>
            {
                await CoberturaAsync(s, Selecionada((s.OrgA, s.Unidade)));
                await CoberturaAsync(s, Selecionada((s.OrgB, null)));
            },
            s => CoberturaAsync(s, Selecionada((s.OrgA, s.Unidade))));
    }

    private static Task<HttpResponseMessage> PrioridadePostAsync(Cena s, int prioridade, Guid? requestId = null, string? token = null, Guid? item = null) =>
        s.Api.EnviarAsync(token ?? s.TokenSupervisor, HttpMethod.Post, $"/contact-center/items/{item ?? s.Item}/priority", new { priority = prioridade, requestId = requestId ?? Guid.NewGuid(), reason = "urgent-case" });

    private static Task<HttpResponseMessage> VincularAsync(Cena s, string? token = null, Guid? item = null) =>
        s.Api.EnviarAsync(token ?? s.TokenEmbutido, HttpMethod.Post, $"/contact-center/items/{item ?? s.Item}/customer-link", new { customerRef = Cliente });

    private static Task<HttpResponseMessage> DesvincularAsync(Cena s, string? token = null, Guid? item = null) =>
        s.Api.EnviarAsync(token ?? s.TokenEmbutido, HttpMethod.Delete, $"/contact-center/items/{item ?? s.Item}/customer-link/{Cliente}");

    private static async Task AssertEstruturaInativaAsync(HttpResponseMessage r, string quem)
    {
        using (r)
        {
            Assert.True(r.StatusCode == HttpStatusCode.Conflict, $"{quem}: esperado 409, foi {(int)r.StatusCode}.");
            var corpo = await r.Content.ReadAsStringAsync();
            Assert.Contains("StructureNotOperational", corpo); // o desfecho estável da API, com a mensagem explicativa ao usuário
            Assert.Contains("preservad", corpo);
        }
    }

    // =================================================================== DE-E06-022 — prioridade

    [Fact]
    public async Task Prioridade_em_contexto_ativo_altera_e_em_unidade_setor_ou_abrangencia_inativos_e_recusada_sem_alterar_prioridade_historico_recibo_ou_auditoria_e_a_retomada_e_manual()
    {
        var s = await MontarAsync("de022-prio");
        await using var servidor = s.Api;

        // Contexto ativo: a alteração autorizada vale (prioridade, histórico, recibo e auditoria de sucesso).
        using (var ok = await PrioridadePostAsync(s, 5))
        {
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }

        var inicial = await PrioridadeAsync(s);
        Assert.Equal(5, inicial.Prioridade);

        foreach (var (nome, inativar, reativar) in Contextos())
        {
            await inativar(s);
            var recusado = Guid.NewGuid();
            await AssertEstruturaInativaAsync(await PrioridadePostAsync(s, 8, recusado), $"prioridade/{nome}");

            // O ESTADO PERSISTIDO é o de antes: prioridade, histórico, recibos (inclusive o do pedido recusado) e a auditoria de sucesso. A consulta continua autorizada.
            Assert.Equal(inicial, await PrioridadeAsync(s));
            Assert.Equal(0, await EscalarAsync("select count(*) from contact_center.queue_operations where tenant_id = @t and operation_id = @r", ("t", s.C.Tenant.TenantId.Value), ("r", recusado)));
            var anterior = inicial.Prioridade;
            Assert.Equal(anterior, (await s.C.ItemAsync(s.Item))!.Priority);

            // Pedir o MESMO valor também é operação manual ordinária: recusada, sem gravar nem o recibo.
            await AssertEstruturaInativaAsync(await PrioridadePostAsync(s, anterior), $"mesmo valor/{nome}");
            Assert.Equal(inicial, await PrioridadeAsync(s));

            await reativar(s);

            // Reativado: NADA foi reprocessado (a prioridade segue a anterior, nunca a recusada), e a retomada é manual com um pedido novo.
            Assert.Equal(inicial, await PrioridadeAsync(s));
            var nova = anterior + 1; // o teto da prioridade é 9: 5 → 6 → 7 → 8
            using var retomada = await PrioridadePostAsync(s, nova);
            Assert.Equal(HttpStatusCode.OK, retomada.StatusCode);
            Assert.Equal(nova, (await s.C.ItemAsync(s.Item))!.Priority);
            inicial = await PrioridadeAsync(s);
            Assert.Equal(nova, inicial.Prioridade);
        }
    }

    [Fact]
    public async Task Prioridade_com_a_organizacao_inativa_nao_e_alterada_e_a_repeticao_idempotente_de_um_pedido_ja_aplicado_continua_reconhecida()
    {
        var s = await MontarAsync("de022-org");
        await using var servidor = s.Api;
        var aplicado = Guid.NewGuid();
        using (var ok = await PrioridadePostAsync(s, 4, aplicado))
        {
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }

        var inicial = await PrioridadeAsync(s);

        await AlterarAsync(s, $"/organizations/{s.OrgA}", false);
        using (var r = await PrioridadePostAsync(s, 9))
        {
            Assert.True(r.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.Accepted), $"organização inativa: a alteração deveria ser recusada, foi {(int)r.StatusCode}.");
        }

        Assert.Equal(inicial, await PrioridadeAsync(s));
        await AlterarAsync(s, $"/organizations/{s.OrgA}", true);
        Assert.Equal(inicial, await PrioridadeAsync(s));

        // O reconhecimento idempotente do mesmo pedido já aplicado não produz efeito novo (nem recibo, nem histórico).
        await AlterarAsync(s, $"/business-units/{s.Unidade}", false);
        using (var repetido = await PrioridadePostAsync(s, 4, aplicado))
        {
            Assert.Equal(HttpStatusCode.OK, repetido.StatusCode);
        }

        Assert.Equal(inicial, await PrioridadeAsync(s));
    }

    [Fact]
    public async Task Prioridade_de_outro_tenant_ou_outra_organizacao_e_recusada_como_fora_do_escopo_e_o_contexto_inativo_de_um_tenant_nao_afeta_o_outro()
    {
        var s = await MontarAsync("de022-iso");
        await using var servidor = s.Api;
        var outro = await MontarAsync("de022-iso2", api: s.Api);

        // Item de OUTRA organização do mesmo tenant e item de OUTRO tenant: a mesma resposta "não encontrado", sem alteração.
        Assert.Equal(HttpStatusCode.NotFound, (await PrioridadePostAsync(s, 3, item: s.ItemOrgB)).StatusCode);
        Assert.Equal(HttpStatusCode.NotFound, (await PrioridadePostAsync(s, 3, item: outro.Item)).StatusCode);
        Assert.Equal(0, (await s.C.ItemAsync(s.ItemOrgB))!.Priority);

        // A inativação de um tenant não bloqueia o outro.
        await AlterarAsync(s, $"/business-units/{s.Unidade}", false);
        Assert.Equal(HttpStatusCode.OK, (await PrioridadePostAsync(outro, 6)).StatusCode);
        Assert.Equal(6, (await outro.C.ItemAsync(outro.Item))!.Priority);
        await AssertEstruturaInativaAsync(await PrioridadePostAsync(s, 6), "tenant inativo");
    }

    [Fact]
    public async Task A_prioridade_nao_esta_entre_as_rotas_da_sessao_embutida_nem_do_CustomerOnly()
    {
        var s = await MontarAsync("de022-emb");
        await using var servidor = s.Api;
        var antes = await PrioridadeAsync(s);

        // A sessão embutida FullAttendant não tem a rota de prioridade (a política de rotas a recusa), e o estado não muda.
        using (var r = await PrioridadePostAsync(s, 9, token: s.TokenEmbutido))
        {
            Assert.True(r.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, $"embutido: esperado 403/404, foi {(int)r.StatusCode}.");
        }

        Assert.Equal(antes, await PrioridadeAsync(s));

        var somenteCliente = await MontarAsync("de022-co", modo: "CustomerOnly", api: s.Api);
        using var co = await PrioridadePostAsync(somenteCliente, 9, token: somenteCliente.TokenEmbutido);
        Assert.True(co.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, $"CustomerOnly: esperado 403/404, foi {(int)co.StatusCode}.");
        Assert.Equal(0, (await somenteCliente.C.ItemAsync(somenteCliente.Item))!.Priority);
    }

    // =================================================================== DE-E06-023 — vínculo manual ordinário

    [Fact]
    public async Task Vinculo_manual_em_contexto_ativo_vale_e_em_unidade_setor_ou_abrangencia_inativos_criacao_e_remocao_sao_recusadas_sem_alterar_vinculo_historico_ou_auditoria_e_a_retomada_e_manual()
    {
        var s = await MontarAsync("de023-vinc");
        await using var servidor = s.Api;
        var contexto = Contextos().ToList();

        foreach (var (nome, inativar, reativar) in contexto)
        {
            // Contexto ativo: vincula (efeito + auditoria na mesma transação).
            using (var ok = await VincularAsync(s))
            {
                Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
            }

            Assert.Equal(1, await VinculosAtivosAsync(s));
            var totais = await VinculosTotaisAsync(s);
            var auditorias = await AuditoriasDoVinculoAsync(s);

            await inativar(s);

            // REMOÇÃO manual ordinária recusada: o vínculo ativo continua, sem desvinculação e sem auditoria nova.
            await AssertEstruturaInativaAsync(await DesvincularAsync(s), $"remocao/{nome}");
            Assert.Equal((1L, totais, auditorias), (await VinculosAtivosAsync(s), await VinculosTotaisAsync(s), await AuditoriasDoVinculoAsync(s)));

            // Reativa, remove (manual), inativa de novo: a CRIAÇÃO é recusada e nada é gravado.
            await reativar(s);
            using (var remove = await DesvincularAsync(s))
            {
                Assert.Equal(HttpStatusCode.NoContent, remove.StatusCode);
            }

            Assert.Equal(0, await VinculosAtivosAsync(s));
            totais = await VinculosTotaisAsync(s);
            auditorias = await AuditoriasDoVinculoAsync(s);

            await inativar(s);
            await AssertEstruturaInativaAsync(await VincularAsync(s), $"criacao/{nome}");
            Assert.Equal((0L, totais, auditorias), (await VinculosAtivosAsync(s), await VinculosTotaisAsync(s), await AuditoriasDoVinculoAsync(s)));

            // Reativado, NADA é reprocessado (segue sem vínculo) e a retomada é manual.
            await reativar(s);
            Assert.Equal(0, await VinculosAtivosAsync(s));
            using var retomada = await VincularAsync(s);
            Assert.Equal(HttpStatusCode.OK, retomada.StatusCode);
            Assert.Equal(1, await VinculosAtivosAsync(s));
            using var limpar = await DesvincularAsync(s);
            Assert.Equal(HttpStatusCode.NoContent, limpar.StatusCode);
        }
    }

    [Fact]
    public async Task Vinculo_manual_recusado_nao_amplia_acesso_e_tentativas_de_outra_organizacao_tenant_ou_do_CustomerOnly_continuam_nao_encontradas_ou_proibidas()
    {
        var s = await MontarAsync("de023-iso");
        await using var servidor = s.Api;
        var outro = await MontarAsync("de023-iso2", api: s.Api);

        // Contexto inativo: a recusa estrutural vem DEPOIS da autorização; quem não pode agir continua recebendo 404/403, sem oráculo do estado estrutural.
        await AlterarAsync(s, $"/business-units/{s.Unidade}", false);
        Assert.Equal(HttpStatusCode.NotFound, (await VincularAsync(s, item: s.ItemOrgB)).StatusCode); // outra organização
        Assert.Equal(HttpStatusCode.NotFound, (await VincularAsync(s, item: outro.Item)).StatusCode); // outro tenant
        Assert.Equal(HttpStatusCode.NotFound, (await VincularAsync(s, token: s.Admin)).StatusCode); // quem não é sessão embutida
        Assert.Equal(0, await VinculosTotaisAsync(s));
        Assert.Equal(0, await VinculosTotaisAsync(outro));

        // O contexto inativo de um tenant não bloqueia o outro.
        using (var ok = await VincularAsync(outro))
        {
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }

        Assert.Equal(1, await VinculosAtivosAsync(outro));

        // CustomerOnly não tem rota de escrita: 403 e nenhum efeito, em contexto ativo ou inativo.
        var somenteCliente = await MontarAsync("de023-co", modo: "CustomerOnly", api: s.Api);
        Assert.Equal(HttpStatusCode.Forbidden, (await VincularAsync(somenteCliente, token: somenteCliente.TokenEmbutido)).StatusCode);
        Assert.Equal(HttpStatusCode.Forbidden, (await DesvincularAsync(somenteCliente, token: somenteCliente.TokenEmbutido)).StatusCode);
        Assert.Equal(0, await VinculosTotaisAsync(somenteCliente));
    }

    [Fact]
    public async Task As_excecoes_de_seguranca_continuam_com_o_contexto_inativo_revogacao_de_acesso_consentimento_e_a_chamada_assinada_do_servidor_do_sistema_externo()
    {
        var s = await MontarAsync("de023-exc");
        await using var servidor = s.Api;
        using (var ok = await VincularAsync(s))
        {
            Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        }

        await AlterarAsync(s, $"/business-units/{s.Unidade}", false);

        // Consentimento (e opt-out): o registro pelo gestor segue valendo (a inativação não o impede nem o amplia).
        using (var consentimento = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/contact-center/items/{s.Item}/consents", new { purpose = "Utility", status = "Revoked", evidence = "teste", collectedAt = "2026-12-01T10:00:00Z" }))
        {
            Assert.True((int)consentimento.StatusCode < 300, $"o consentimento deveria continuar valendo, foi {(int)consentimento.StatusCode}.");
        }

        // A chamada ASSINADA do servidor do sistema externo é o contrato de integração: não é vínculo manual ordinário e segue com o comportamento aprovado.
        using (var integracao = await s.Erp.EnviarAsync("/embed/v1/customer-links", new { customerRef = "CLI-200", phone = "+" + Telefone }, metodo: HttpMethod.Put))
        {
            Assert.Equal(HttpStatusCode.OK, integracao.StatusCode);
        }

        // A REVOGAÇÃO de acesso é mecanismo de segurança: o administrador revoga as sessões embutidas e o token deixa de valer, mesmo com a unidade inativa.
        using (var revogacao = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/embedded/connections/{s.ConexaoId}/sessions/revoke", new { }))
        {
            Assert.True((int)revogacao.StatusCode < 300, $"a revogação deveria funcionar, foi {(int)revogacao.StatusCode}.");
        }

        Assert.Equal(HttpStatusCode.Unauthorized, (await VincularAsync(s)).StatusCode);
        Assert.Equal(HttpStatusCode.Unauthorized, (await DesvincularAsync(s)).StatusCode);
    }

    // =================================================================== Concorrência determinística (travas reais observadas em pg_locks)

    private NpgsqlConnection Abrir()
    {
        var conexao = new NpgsqlConnection(banco.ConnectionString);
        conexao.Open();
        return conexao;
    }

    private static void Comando(NpgsqlConnection conexao, NpgsqlTransaction? tx, string sql, params (string Nome, object Valor)[] parametros)
    {
        using var comando = new NpgsqlCommand(sql, conexao, tx);
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        comando.ExecuteNonQuery();
    }

    private static string ChaveEstrutura(Cena s) => StructureLock.KeyFor(s.C.Tenant.TenantId);

    private static string ChaveDoVinculo(Cena s) => $"contact-link:{s.C.Tenant.TenantId.Value:N}:{s.ConexaoId:N}:customer:{Cliente}";

    private int Travas(string chave, bool concedida, string modo)
    {
        using var conexao = Abrir();
        using var comando = new NpgsqlCommand(
            "SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND objsubid = 1 AND granted = @g AND mode = @m AND ((classid::bigint << 32) | objid::bigint) = hashtextextended(@k, 0)", conexao);
        comando.Parameters.AddWithValue("g", concedida);
        comando.Parameters.AddWithValue("m", modo);
        comando.Parameters.AddWithValue("k", chave);
        return Convert.ToInt32(comando.ExecuteScalar());
    }

    /// <summary>Quantas sessões do banco DETÊM a trava estrutural compartilhada e ao mesmo tempo ESPERAM uma linha (transactionid): a prioridade já passou pelo gate e está entre as fases, antes do commit.</summary>
    private int DetemEstruturaEEsperaLinha(string chaveEstrutura)
    {
        using var conexao = Abrir();
        using var comando = new NpgsqlCommand(
            "SELECT count(*) FROM pg_locks w JOIN pg_locks h ON h.pid = w.pid WHERE w.locktype = 'transactionid' AND NOT w.granted AND h.locktype = 'advisory' AND h.granted AND h.mode = 'ShareLock' AND ((h.classid::bigint << 32) | h.objid::bigint) = hashtextextended(@k, 0)", conexao);
        comando.Parameters.AddWithValue("k", chaveEstrutura);
        return Convert.ToInt32(comando.ExecuteScalar());
    }

    private static async Task EsperarAsync(Func<bool> condicao, string descricao)
    {
        var limite = DateTime.UtcNow.AddSeconds(30);
        while (!condicao())
        {
            Assert.True(DateTime.UtcNow < limite, $"Condição nunca observada em pg_locks: {descricao}");
            await Task.Yield();
            Thread.Sleep(20); // só a cadência da OBSERVAÇÃO do estado das travas; a ordem dos eventos não depende dele
        }
    }

    private static Task<HttpResponseMessage> OperacaoAsync(Cena s, string operacao) => operacao == "prioridade" ? PrioridadePostAsync(s, 9) : VincularAsync(s);

    private async Task<(object Estado, Func<Task> ConferirIntacto)> EstadoAsync(Cena s, string operacao)
    {
        var antes = operacao == "prioridade" ? (object)await PrioridadeAsync(s) : (await VinculosAtivosAsync(s), await VinculosTotaisAsync(s), await AuditoriasDoVinculoAsync(s));
        return (antes, async () => Assert.Equal(antes, operacao == "prioridade" ? (object)await PrioridadeAsync(s) : (await VinculosAtivosAsync(s), await VinculosTotaisAsync(s), await AuditoriasDoVinculoAsync(s))));
    }

    [Theory]
    [InlineData("prioridade")]
    [InlineData("vinculo")]
    public async Task A_inativacao_obtem_a_trava_estrutural_primeiro_a_operacao_espera_o_commit_depois_recusa_e_nada_e_gravado(string operacao)
    {
        var s = await MontarAsync("de022-a-" + operacao);
        await using var servidor = s.Api;
        var (_, conferirIntacto) = await EstadoAsync(s, operacao);

        using var inativacao = Abrir();
        using var tx = inativacao.BeginTransaction();
        Comando(inativacao, tx, "SELECT pg_advisory_xact_lock(hashtextextended(@k, 0))", ("k", ChaveEstrutura(s))); // a inativação (exclusiva) tomou a trava e ainda não confirmou

        var requisicao = OperacaoAsync(s, operacao);
        await EsperarAsync(() => Travas(ChaveEstrutura(s), concedida: false, modo: "ShareLock") == 1, "a operação aguarda a trava estrutural compartilhada");
        Assert.False(requisicao.IsCompleted); // enquanto a inativação não confirma, a operação NÃO decide nem grava

        Comando(inativacao, tx, "UPDATE tenancy.business_units SET is_active = FALSE, status_changed_at = now() WHERE tenant_id = @t AND id = @u", ("t", s.C.Tenant.TenantId.Value), ("u", s.Unidade));
        tx.Commit();

        await AssertEstruturaInativaAsync(await requisicao, operacao); // só agora a operação é avaliada, e vê o contexto inativo
        await conferirIntacto(); // nenhuma alteração persistida
    }

    [Theory]
    [InlineData("prioridade", "inativacao")]
    [InlineData("prioridade", "abrangencia")]
    [InlineData("vinculo", "inativacao")]
    [InlineData("vinculo", "abrangencia")]
    public async Task A_operacao_obtem_a_trava_primeiro_e_espera_entre_as_fases_a_alteracao_concorrente_so_prossegue_depois_do_commit_dela(string operacao, string alteracao)
    {
        var s = await MontarAsync($"de022-bc-{operacao}-{alteracao}");
        await using var servidor = s.Api;
        var ponto = s.C.Tenant.TenantId.Value;

        // A barreira ENTRE AS FASES. Prioridade: a linha do item retida pelo teste (o UPDATE do efeito espera, já com o gate lido). Vínculo: a trava do cliente (a última antes do efeito).
        using var barreira = Abrir();
        using var tx = barreira.BeginTransaction();
        if (operacao == "prioridade")
        {
            Comando(barreira, tx, "SELECT 1 FROM contact_center.queue_items WHERE tenant_id = @t AND id = @i FOR UPDATE", ("t", ponto), ("i", s.Item));
        }
        else
        {
            Comando(barreira, tx, "SELECT pg_advisory_xact_lock(hashtextextended(@k, 0))", ("k", ChaveDoVinculo(s)));
        }

        var requisicao = OperacaoAsync(s, operacao);
        if (operacao == "prioridade")
        {
            await EsperarAsync(() => DetemEstruturaEEsperaLinha(ChaveEstrutura(s)) == 1, "a prioridade detém a trava estrutural compartilhada e espera a linha entre as fases");
        }
        else
        {
            await EsperarAsync(() => Travas(ChaveEstrutura(s), concedida: true, modo: "ShareLock") == 1, "o vínculo detém a trava estrutural compartilhada (gate já lido)");
            await EsperarAsync(() => Travas(ChaveDoVinculo(s), concedida: false, modo: "ExclusiveLock") == 1, "o vínculo espera a trava do cliente entre as fases");
        }

        // A alteração concorrente (a API real) pede a trava estrutural EXCLUSIVA e fica em espera: a operação foi admitida antes.
        var concorrente = alteracao == "inativacao"
            ? s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/business-units/{s.Unidade}/status", new { active = false, reason = "Teste", confirmed = true })
            : s.Api.EnviarAsync(s.Admin, HttpMethod.Put, $"/departments/{s.Setor}/coverage", new { mode = "AllTenant" });
        await EsperarAsync(() => Travas(ChaveEstrutura(s), concedida: false, modo: "ExclusiveLock") == 1, "a alteração aguarda a trava estrutural exclusiva");
        Assert.False(concorrente.IsCompleted);
        Assert.False(requisicao.IsCompleted);

        // A barreira cai: a operação confirma PRIMEIRO (efeito anterior preservado) e só então a alteração prossegue.
        tx.Commit();
        using (var resposta = await requisicao)
        {
            Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        }

        using var resultado = await concorrente;
        Assert.Contains(resultado.StatusCode, new[] { HttpStatusCode.NoContent, HttpStatusCode.OK });
        if (operacao == "prioridade")
        {
            Assert.Equal(9, (await s.C.ItemAsync(s.Item))!.Priority); // o efeito anterior à alteração está preservado e persistido
        }
        else
        {
            Assert.Equal(1, await VinculosAtivosAsync(s));
        }

        if (alteracao == "inativacao")
        {
            // Depois da inativação efetiva, a operação seguinte é recusada e o efeito anterior continua intacto.
            await AssertEstruturaInativaAsync(operacao == "prioridade" ? await PrioridadePostAsync(s, 2) : await DesvincularAsync(s), operacao);
            if (operacao == "prioridade")
            {
                Assert.Equal(9, (await s.C.ItemAsync(s.Item))!.Priority);
            }
            else
            {
                Assert.Equal(1, await VinculosAtivosAsync(s));
            }
        }
    }

    [Theory]
    [InlineData("prioridade")]
    [InlineData("vinculo")]
    public async Task A_recusa_estrutural_desfaz_a_transacao_libera_as_travas_e_a_alteracao_estrutural_seguinte_nao_espera(string operacao)
    {
        var s = await MontarAsync("de022-d-" + operacao);
        await using var servidor = s.Api;
        var (_, conferirIntacto) = await EstadoAsync(s, operacao);

        await AlterarAsync(s, $"/business-units/{s.Unidade}", false);
        await AssertEstruturaInativaAsync(await OperacaoAsync(s, operacao), operacao);
        await conferirIntacto(); // sem persistência parcial

        // Nenhuma trava ficou retida pela operação recusada (a compartilhada saiu com o rollback) e a próxima alteração estrutural completa na hora.
        Assert.Equal(0, Travas(ChaveEstrutura(s), concedida: true, modo: "ShareLock"));
        await AlterarAsync(s, $"/business-units/{s.Unidade}", true);
        await conferirIntacto();
    }

    // =================================================================== Quinta auditoria: R5-01 (localização da sessão), R5-05 (mesmo valor) e R5-08 (contrato HTTP)

    private static string ChaveDaLocalizacao(Cena s) => SessionLocationLock.KeyFor(s.C.Tenant.TenantId, s.Sessao);

    private static void MoverSessao(NpgsqlConnection conexao, NpgsqlTransaction tx, Cena s, Guid unidade)
    {
        // O efeito da transferência (a localização nova e a geração da colocação): o que ela grava sob a trava de localização exclusiva.
        Comando(
            conexao, tx, "UPDATE conversations.service_sessions SET business_unit_id = @u, department_id = NULL, placement_epoch = placement_epoch + 1 WHERE tenant_id = @t AND id = @s",
            ("u", unidade), ("t", s.C.Tenant.TenantId.Value), ("s", s.Sessao));
    }

    private static async Task AssertCodigoExatoAsync(HttpResponseMessage r, HttpStatusCode status, string codigo, string quem)
    {
        using (r)
        {
            Assert.True(r.StatusCode == status, $"{quem}: esperado {(int)status}, foi {(int)r.StatusCode}.");
            using var json = JsonDocument.Parse(await r.Content.ReadAsStringAsync());
            Assert.True(json.RootElement.TryGetProperty("code", out var c) && c.GetString() == codigo, $"{quem}: esperado code={codigo}.");
        }
    }

    [Theory]
    [InlineData("prioridade")]
    [InlineData("vinculo")]
    public async Task A_operacao_espera_a_transferencia_em_curso_e_depois_nao_usa_a_localizacao_antiga(string operacao)
    {
        var s = await MontarAsync("r501-" + operacao);
        await using var servidor = s.Api;
        var destino = await s.C.CriarUnidadeAsync(s.OrgA, "Filial inativa " + operacao);
        await AlterarAsync(s, $"/business-units/{destino}", false); // o destino da transferência não opera
        var (_, conferirIntacto) = await EstadoAsync(s, operacao);

        // A transferência (exclusiva na localização) tomou a trava e ainda não confirmou.
        using var transferencia = Abrir();
        using var tx = transferencia.BeginTransaction();
        Comando(transferencia, tx, "SELECT pg_advisory_xact_lock(hashtextextended(@k, 0))", ("k", ChaveDaLocalizacao(s)));

        var requisicao = OperacaoAsync(s, operacao);
        await EsperarAsync(() => Travas(ChaveDaLocalizacao(s), concedida: false, modo: "ShareLock") == 1, "a operação aguarda a trava de localização da sessão");
        Assert.False(requisicao.IsCompleted); // não decide por uma localização que a transferência está mudando

        MoverSessao(transferencia, tx, s, destino);
        tx.Commit();

        var r = await requisicao;
        if (operacao == "vinculo")
        {
            await AssertEstruturaInativaAsync(r, operacao); // a localização válida é o destino: inativo, a operação é recusada
        }
        else
        {
            // Prioridade: o item ainda é da localização antiga; a sessão já não é a dele: conflito (nenhuma autorização antiga é usada).
            Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
            r.Dispose();
        }

        await conferirIntacto();
    }

    [Fact]
    public async Task A_transferencia_real_espera_a_prioridade_em_curso_e_so_entao_move_a_localizacao()
    {
        var s = await MontarAsync("r501-transferencia");
        await using var servidor = s.Api;
        var destino = await s.C.CriarUnidadeAsync(s.OrgA, "Filial destino");
        var versao = (await s.C.SessaoAsync(s.Sessao))!.StateVersion;

        // Uma operação em curso (compartilhada na localização) segura a trava: a transferência real precisa esperá-la.
        using var emCurso = Abrir();
        using var tx = emCurso.BeginTransaction();
        Comando(emCurso, tx, "SELECT pg_advisory_xact_lock_shared(hashtextextended(@k, 0))", ("k", ChaveDaLocalizacao(s)));

        var transferencia = s.C.EncaminharAsync(s.Sessao, destino, null, versao);
        await EsperarAsync(() => Travas(ChaveDaLocalizacao(s), concedida: false, modo: "ExclusiveLock") == 1, "a transferência aguarda a trava de localização exclusiva");
        Assert.False(transferencia.IsCompleted);
        Assert.NotEqual(destino, (await s.C.SessaoAsync(s.Sessao))!.BusinessUnitId); // a localização NÃO mudou enquanto a operação segura a trava

        tx.Rollback();
        Assert.Equal(IaBimeta.Conversations.Contracts.Commands.TransferOutcome.Applied, (await transferencia).Outcome);
        Assert.Equal(destino, (await s.C.SessaoAsync(s.Sessao))!.BusinessUnitId);
    }

    [Fact]
    public async Task Prioridade_com_o_mesmo_valor_nao_grava_recibo_de_sucesso_quando_a_inativacao_confirma_antes_da_efetivacao()
    {
        var s = await MontarAsync("r505-mesmo-valor");
        await using var servidor = s.Api;
        using (var primeira = await PrioridadePostAsync(s, 9)) { Assert.Equal(HttpStatusCode.OK, primeira.StatusCode); }
        var antes = await PrioridadeAsync(s);

        using var inativacao = Abrir();
        using var tx = inativacao.BeginTransaction();
        Comando(inativacao, tx, "SELECT pg_advisory_xact_lock(hashtextextended(@k, 0))", ("k", ChaveEstrutura(s)));

        var repeticao = PrioridadePostAsync(s, 9); // novo requestId, MESMO valor
        await EsperarAsync(() => Travas(ChaveEstrutura(s), concedida: false, modo: "ShareLock") == 1, "o pedido de mesmo valor aguarda a trava estrutural");
        Assert.False(repeticao.IsCompleted); // nem o recibo "sem alteração" é decidido fora da coordenação

        Comando(inativacao, tx, "UPDATE tenancy.business_units SET is_active = FALSE, status_changed_at = now() WHERE tenant_id = @t AND id = @u", ("t", s.C.Tenant.TenantId.Value), ("u", s.Unidade));
        tx.Commit();

        await AssertEstruturaInativaAsync(await repeticao, "mesmo valor");
        Assert.Equal(antes, await PrioridadeAsync(s)); // nenhum recibo novo
    }

    [Fact]
    public async Task As_recusas_estruturais_das_operacoes_humanas_tem_sempre_409_com_o_codigo_StructureNotOperational()
    {
        var s = await MontarAsync("r508-contrato");
        await using var servidor = s.Api;
        var filaDestino = (await s.C.CriarFilaAsync("Fila destino " + s.Fila.ToString("N")[..6], organizacao: s.OrgA)).Id;
        Assert.Equal(HttpStatusCode.OK, await s.Api.StatusAsync(s.Admin, HttpMethod.Put, $"/contact-center/queues/{filaDestino}/members/{(await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant)).Id}", new { role = "Supervisor" }));

        // Um segundo atendimento, ainda na fila, para o "assumir"; o primeiro é assumido ANTES da inativação para "soltar", "devolver à IA" e "transferir".
        var sessao2 = (await s.C.EntrarAsync("5511999990799", unidade: s.Unidade, setor: s.Setor)).SessionId;
        var item2 = (await s.C.NaFilaAsync(sessao2, s.Fila)).Id;
        using (var assumir = await s.Api.EnviarAsync(s.TokenSupervisor, HttpMethod.Post, $"/contact-center/items/{s.Item}/claim", new { requestId = Guid.NewGuid() })) { Assert.Equal(HttpStatusCode.OK, assumir.StatusCode); }

        await AlterarAsync(s, $"/business-units/{s.Unidade}", false);

        Task<HttpResponseMessage> Enviar(Guid item, string rota, object corpo) => s.Api.EnviarAsync(s.TokenSupervisor, HttpMethod.Post, $"/contact-center/items/{item}/{rota}", corpo);

        await AssertCodigoExatoAsync(await Enviar(item2, "claim", new { requestId = Guid.NewGuid() }), HttpStatusCode.Conflict, "StructureNotOperational", "claim");
        await AssertCodigoExatoAsync(await Enviar(s.Item, "release", new { requestId = Guid.NewGuid() }), HttpStatusCode.Conflict, "StructureNotOperational", "release");
        await AssertCodigoExatoAsync(await Enviar(s.Item, "return-to-ai", new { requestId = Guid.NewGuid() }), HttpStatusCode.Conflict, "StructureNotOperational", "return-to-ai");
        await AssertCodigoExatoAsync(await Enviar(s.Item, "transfer", new { queueId = filaDestino, requestId = Guid.NewGuid() }), HttpStatusCode.Conflict, "StructureNotOperational", "transfer");
        await AssertCodigoExatoAsync(await Enviar(s.Item, "priority", new { priority = 9, requestId = Guid.NewGuid() }), HttpStatusCode.Conflict, "StructureNotOperational", "priority");

        // Outras causas conservam o próprio código: item inexistente continua 404 (nunca vira StructureNotOperational).
        using var inexistente = await Enviar(Guid.NewGuid(), "claim", new { requestId = Guid.NewGuid() });
        Assert.Equal(HttpStatusCode.NotFound, inexistente.StatusCode);
    }
}