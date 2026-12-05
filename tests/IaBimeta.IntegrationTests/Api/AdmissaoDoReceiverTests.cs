using System.Net;
using IaBimeta.Channels.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.IntegrationTests.Agents;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Application;
using IaBimeta.Tenancy.Contracts;
using IaBimeta.Tenancy.Contracts.Queries;
using IaBimeta.Tenancy.Domain;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// Sexta auditoria (02/12/2026), R6-01 (BL-50), com PostgreSQL real, Api, Worker e Receiver reais (só a OpenAI e a Graph API são simuladas): a mensagem que o Receiver aceitou durante o bloqueio estrutural e que
/// esperou no Inbox durável NÃO vira turno de IA, fluxo nem envio automático depois da restauração, porque a admissão é decidida pelo instante em que o RECEIVER a aceitou (carimbado sob a trava estrutural do tenant) e,
/// no intervalo anterior ao commit da restauração, pela marca gravada no próprio evento. Ela fica preservada no histórico. O que chega depois da restauração é normal, e o que é de contexto não afetado segue.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AdmissaoDoReceiverTests(PostgresFixture banco)
{
    private const string ClienteA = "5511999990601"; // contexto bloqueado
    private const string ClienteB = "5511999990602"; // depois da restauração
    private const string ClienteC = "5511999990603"; // contexto que nunca é afetado

    // O banco de teste é compartilhado entre as execuções: os identificadores do provedor são únicos por execução, e as consultas por eles nunca enxergam linhas de execuções anteriores.
    private static readonly string Execucao = Guid.NewGuid().ToString("N")[..8];

    private static string Id(string nome) => $"wamid.{nome}-{Execucao}";

    private static Func<CapturaHttp, CancellationToken, Task<HttpResponseMessage>> Responde(string texto) =>
        (_, _) => Task.FromResult(ServidorOpenAiSimulado.Sucesso(CenarioDeAgentes.Responder(texto), 150, 0, 25, "req_r601"));

    private sealed record Cena(EnsaioDeWhatsApp E, string Admin, Guid UnidadeBloqueada, string NumeroNaoAfetado);

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var e = await EnsaioDeWhatsApp.IniciarAsync(banco, prefixo);
        await e.Ia.CadastrarChaveAsync();
        e.Ia.OpenAi.Roteiros.Definir(EnsaioDeIa.ChaveCanario, Responde("Resposta automática do ensaio."));

        TenantInfo tenant;
        await using (var consulta = banco.NovoEscopo())
        {
            tenant = await consulta.ServiceProvider.GetRequiredService<ITenantDirectory>().FindBySlugAsync(e.Ia.Slug) ?? throw new InvalidOperationException("O tenant do ensaio não existe.");
        }

        var admin = await e.Ia.Api.LoginAsync(await banco.CriarAdministradorDoTenantAsync(tenant));
        var unidade = (Guid)(await EscalarAsync("SELECT default_business_unit_id FROM channels.channel_instances WHERE id = @i", ("i", e.InstanciaId)))!;

        // Um SEGUNDO número do mesmo tenant, numa unidade que nunca é tocada: o contexto não afetado.
        var numeroC = $"5511{Random.Shared.NextInt64(100000000, 999999999)}";
        await e.Ia.ComoSistemaAsync(async sp =>
        {
            var unidadeC = await sp.GetRequiredService<BusinessUnitService>().CreateAsync(e.OrganizacaoId, "Filial " + prefixo, BusinessUnitKind.Branch);
            var instancias = sp.GetRequiredService<ChannelInstanceService>();
            var instancia = await instancias.RegisterAsync(e.ContaId, "Número C " + prefixo, numeroC, "+55 11 3000-0001", null);
            await instancias.AuthorizeUnitAsync(instancia.Id, unidadeC.Id);
            await instancias.SetDefaultsAsync(instancia.Id, unidadeC.Id, null);
            await instancias.ActivateAsync(instancia.Id);
            return 0;
        });

        return new Cena(e, admin, unidade, numeroC);
    }

    private NpgsqlConnection Abrir()
    {
        var conexao = new NpgsqlConnection(banco.ConnectionString);
        conexao.Open();
        return conexao;
    }

    private async Task<object?> EscalarAsync(string sql, params (string Nome, object Valor)[] parametros)
    {
        await using var conexao = Abrir();
        await using var comando = new NpgsqlCommand(sql, conexao);
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        var resultado = await comando.ExecuteScalarAsync();
        return resultado is DBNull ? null : resultado;
    }

    private static async Task UnidadeAsync(Cena c, bool ativa)
    {
        using var r = await c.E.Ia.Api.EnviarAsync(c.Admin, HttpMethod.Post, $"/business-units/{c.UnidadeBloqueada}/status", new { active = ativa, reason = "R6-01", confirmed = true });
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
    }

    private async Task<bool?> MarcadaAsync(string idDoProvedor) =>
        (bool?)await EscalarAsync("SELECT received_while_structure_blocked FROM conversations.messages WHERE provider_event_id = @p", ("p", idDoProvedor));

    private async Task<long> LinhasDoInboxDaMensagemAsync(string idDoProvedor) =>
        Convert.ToInt64(await EscalarAsync("SELECT count(*) FROM channels.outbox_message WHERE event_type LIKE '%message-received%' AND payload::text LIKE '%' || @p || '%'", ("p", idDoProvedor)));

    private async Task AguardarRegistradaAsync(string idDoProvedor) =>
        await EnsaioDeIa.AguardarAsync(async () => await MarcadaAsync(idDoProvedor) is not null, $"a mensagem {idDoProvedor} deveria ser registrada no Conversations");

    private static async Task AguardarRespostasAsync(Cena c, int quantidade) =>
        await c.E.EsperarAsync(async () => c.E.Graph.Capturas.Count == quantidade, $"deveriam sair {quantidade} resposta(s) pelo WhatsApp");

    /// <summary>Depois de tudo registrado e respondido, dá tempo para um processamento indevido aparecer e confere que NADA a mais saiu (turno, chamada externa ou envio).</summary>
    private static async Task NadaAMaisAsync(Cena c, int respostasEsperadas)
    {
        await Task.Delay(TimeSpan.FromSeconds(3));
        Assert.Equal(respostasEsperadas, c.E.Graph.Capturas.Count);
        Assert.Equal(respostasEsperadas, (await c.E.Ia.LedgerAsync()).AsArray().Count);
        Assert.Equal(respostasEsperadas, (await c.E.Ia.TurnosAsync()).AsArray().Count);
    }

    // 1, 4, 5: bloqueio, restauração, mensagem legítima depois e contexto não afetado (e a prova do comportamento anterior)

    [Fact]
    public async Task Mensagem_aceita_durante_o_bloqueio_e_mantida_no_Inbox_so_e_processada_apos_a_reativacao_e_nao_vira_turno_nem_envio_enquanto_o_legitimo_e_o_nao_afetado_seguem()
    {
        var c = await MontarAsync("r601a");
        await using var ensaio = c.E;
        await ensaio.Ia.PararWorkerAsync(); // o Inbox durável é o único lugar onde as mensagens esperam

        await UnidadeAsync(c, false);
        Assert.Equal(HttpStatusCode.OK, await ensaio.EnviarWebhookAsync(ensaio.PayloadDeTexto(Id("R601A"), ClienteA, "Mauro", "Preciso de jejum para o hemograma?")));
        Assert.Equal(HttpStatusCode.OK, await ensaio.EnviarWebhookAsync(ensaio.PayloadDeTexto(Id("R601C"), ClienteC, "Ana", "Qual o horário de atendimento?", numero: c.NumeroNaoAfetado)));
        Assert.Equal(1, await LinhasDoInboxDaMensagemAsync(Id("R601A"))); // mantida no Inbox, nada processado ainda
        Assert.Null(await MarcadaAsync(Id("R601A")));

        await UnidadeAsync(c, true); // a restauração confirma ANTES de qualquer Worker olhar a mensagem
        await ensaio.Ia.SubirWorkerAsync();

        await AguardarRegistradaAsync(Id("R601A"));
        await AguardarRespostasAsync(c, 1); // só a do contexto não afetado
        Assert.Equal(ClienteC, Assert.Single(ensaio.Graph.Capturas).Para);
        Assert.True(await MarcadaAsync(Id("R601A"))); // preservada e marcada: a restauração não a torna elegível
        Assert.False(await MarcadaAsync(Id("R601C")));

        // Uma mensagem NOVA, depois da restauração, é normal: a IA a responde (e só ela).
        Assert.Equal(HttpStatusCode.OK, await ensaio.EnviarWebhookAsync(ensaio.PayloadDeTexto(Id("R601B"), ClienteB, "Pedro", "Quanto custa o hemograma?")));
        await AguardarRespostasAsync(c, 2);
        Assert.Equal(new[] { ClienteB, ClienteC }, ensaio.Graph.Capturas.Select(x => x.Para).OrderBy(x => x).ToArray());
        Assert.False(await MarcadaAsync(Id("R601B")));
        Assert.DoesNotContain(ensaio.Graph.Capturas, x => x.Para == ClienteA);

        await NadaAMaisAsync(c, 2); // a de Mauro nunca gerou turno, chamada externa nem envio
    }

    // 2: a mensagem chega com a restauração ainda SEM commit

    [Fact]
    public async Task Mensagem_aceita_pelo_Receiver_com_a_restauracao_ainda_sem_commit_e_marcada_no_proprio_evento_e_nao_vira_turno()
    {
        var c = await MontarAsync("r601b");
        await using var ensaio = c.E;
        await ensaio.Ia.PararWorkerAsync();
        await UnidadeAsync(c, false);

        var tenant = (Guid)(await EscalarAsync("SELECT tenant_id FROM channels.channel_instances WHERE id = @i", ("i", ensaio.InstanciaId)))!;

        // A restauração como o Tenancy a faz: a reativação é gravada numa transação que SÓ confirma depois (o gatilho carimba a transação, reactivated_txid). Aqui ela continua aberta quando a mensagem chega ao Receiver.
        await using var conexao = Abrir();
        await using var tx = await conexao.BeginTransactionAsync();
        await using (var restaura = new NpgsqlCommand("UPDATE tenancy.business_units SET is_active = TRUE, reactivated_at = now() WHERE tenant_id = @t AND id = @u", conexao, tx))
        {
            restaura.Parameters.AddWithValue("t", tenant);
            restaura.Parameters.AddWithValue("u", c.UnidadeBloqueada);
            Assert.Equal(1, await restaura.ExecuteNonQueryAsync());
        }

        // O Receiver NÃO espera a restauração (responde 200 sem demora) e deixa a evidência durável da ordem: o snapshot transacional, em que a transação de restauração ainda NÃO está confirmada.
        Assert.Equal(HttpStatusCode.OK, await ensaio.EnviarWebhookAsync(ensaio.PayloadDeTexto(Id("R601D"), ClienteA, "Mauro", "Preciso de jejum?")));
        Assert.Equal(1, Convert.ToInt64(await EscalarAsync($"SELECT count(*) FROM channels.outbox_message WHERE COALESCE(payload->>'receiptSnapshot', payload->>'ReceiptSnapshot') IS NOT NULL AND payload::text LIKE '%{Id("R601D")}%'")));
        await tx.CommitAsync();

        await ensaio.Ia.SubirWorkerAsync();
        await AguardarRegistradaAsync(Id("R601D"));
        Assert.True(await MarcadaAsync(Id("R601D")));

        // O contexto já opera: uma mensagem nova é atendida; a do intervalo nunca.
        Assert.Equal(HttpStatusCode.OK, await ensaio.EnviarWebhookAsync(ensaio.PayloadDeTexto(Id("R601E"), ClienteB, "Pedro", "E o preço?")));
        await AguardarRespostasAsync(c, 1);
        Assert.Equal(ClienteB, Assert.Single(ensaio.Graph.Capturas).Para);
        Assert.False(await MarcadaAsync(Id("R601E")));
        await NadaAMaisAsync(c, 1);
    }

    // 3: retirada e restauração rápidas, sem que nenhum Worker observe o bloqueio, de uma mensagem aceita ANTES delas

    [Fact]
    public async Task Retirada_e_restauracao_rapidas_sem_observacao_do_Worker_tornam_obsoleta_a_mensagem_que_esperava_no_Inbox()
    {
        var c = await MontarAsync("r601c");
        await using var ensaio = c.E;
        await ensaio.Ia.PararWorkerAsync();

        // O contexto opera quando o Receiver aceita a mensagem.
        Assert.Equal(HttpStatusCode.OK, await ensaio.EnviarWebhookAsync(ensaio.PayloadDeTexto(Id("R601F"), ClienteA, "Mauro", "Preciso de jejum?")));
        await Task.Delay(50);
        await UnidadeAsync(c, false);
        await UnidadeAsync(c, true); // restaurada antes de qualquer Worker olhar: o estado atual é "operando"

        await ensaio.Ia.SubirWorkerAsync();
        await AguardarRegistradaAsync(Id("R601F"));
        Assert.True(await MarcadaAsync(Id("R601F"))); // recebida antes do corte do contexto: pertence ao período em que ele não era atendido

        Assert.Equal(HttpStatusCode.OK, await ensaio.EnviarWebhookAsync(ensaio.PayloadDeTexto(Id("R601G"), ClienteB, "Pedro", "Quanto custa?")));
        await AguardarRespostasAsync(c, 1);
        Assert.Equal(ClienteB, Assert.Single(ensaio.Graph.Capturas).Para);
        await NadaAMaisAsync(c, 1);
    }

    // 6: a repetição idempotente do evento

    [Fact]
    public async Task O_mesmo_evento_repetido_e_uma_linha_so_no_Inbox_uma_mensagem_so_e_o_instante_de_recepcao_original_prevalece()
    {
        var c = await MontarAsync("r601d");
        await using var ensaio = c.E;
        await ensaio.Ia.PararWorkerAsync();
        await UnidadeAsync(c, false);

        var corpo = ensaio.PayloadDeTexto(Id("R601H"), ClienteA, "Mauro", "Preciso de jejum?");
        Assert.Equal(HttpStatusCode.OK, await ensaio.EnviarWebhookAsync(corpo));
        var primeiro = await EscalarAsync($"SELECT occurred_at FROM channels.outbox_message WHERE payload::text LIKE '%{Id("R601H")}%'");
        await Task.Delay(100);
        Assert.Equal(HttpStatusCode.OK, await ensaio.EnviarWebhookAsync(corpo)); // o provedor reenvia
        Assert.Equal(1, await LinhasDoInboxDaMensagemAsync(Id("R601H")));
        Assert.Equal(primeiro, await EscalarAsync($"SELECT occurred_at FROM channels.outbox_message WHERE payload::text LIKE '%{Id("R601H")}%'"));

        await UnidadeAsync(c, true);
        await ensaio.Ia.SubirWorkerAsync();
        await AguardarRegistradaAsync(Id("R601H"));
        Assert.Equal(HttpStatusCode.OK, await ensaio.EnviarWebhookAsync(corpo)); // e de novo, já processada
        await Task.Delay(1500);
        Assert.Equal(1, Convert.ToInt64(await EscalarAsync($"SELECT count(*) FROM conversations.messages WHERE provider_event_id = '{Id("R601H")}'")));
        Assert.True(await MarcadaAsync(Id("R601H")));
        await NadaAMaisAsync(c, 0);
    }

    // Compatibilidade: evento já persistido no Inbox ANTES desta correção, sem o campo novo no payload

    [Fact]
    public async Task Evento_antigo_do_Inbox_sem_o_campo_novo_continua_valendo_pelo_instante_de_recepcao_que_a_linha_sempre_teve()
    {
        var c = await MontarAsync("r601e");
        await using var ensaio = c.E;
        await ensaio.Ia.PararWorkerAsync();
        await UnidadeAsync(c, false);
        Assert.Equal(HttpStatusCode.OK, await ensaio.EnviarWebhookAsync(ensaio.PayloadDeTexto(Id("R601I"), ClienteA, "Mauro", "Preciso de jejum?")));

        // Reproduz a linha como era gravada antes: o payload sem o campo novo.
        Assert.Equal(1, Convert.ToInt64(await EscalarAsync(
            $"WITH u AS (UPDATE channels.outbox_message SET payload = payload - 'receiptSnapshot' - 'ReceiptSnapshot' WHERE payload::text LIKE '%{Id("R601I")}%' RETURNING 1) SELECT count(*) FROM u")));
        Assert.Equal(0, Convert.ToInt64(await EscalarAsync($"SELECT count(*) FROM channels.outbox_message WHERE payload::text ILIKE '%receiptSnapshot%' AND payload::text LIKE '%{Id("R601I")}%'")));

        await UnidadeAsync(c, true);
        await ensaio.Ia.SubirWorkerAsync();
        await AguardarRegistradaAsync(Id("R601I"));
        Assert.True(await MarcadaAsync(Id("R601I"))); // só pelo occurred_at da linha, anterior ao corte
        await NadaAMaisAsync(c, 0);
    }

    // 7: sem mensagem acionando IA, fluxo, chamada externa ou envio enquanto o contexto segue bloqueado

    [Fact]
    public async Task Mensagem_do_Inbox_processada_com_o_contexto_ainda_bloqueado_fica_preservada_sem_turno_chamada_externa_nem_envio()
    {
        var c = await MontarAsync("r601f");
        await using var ensaio = c.E;
        await UnidadeAsync(c, false); // o Worker segue ligado: processa o Inbox já com o contexto bloqueado

        Assert.Equal(HttpStatusCode.OK, await ensaio.EnviarWebhookAsync(ensaio.PayloadDeTexto(Id("R601J"), ClienteA, "Mauro", "Preciso de jejum?")));
        await AguardarRegistradaAsync(Id("R601J"));
        Assert.True(await MarcadaAsync(Id("R601J")));

        await UnidadeAsync(c, true); // restaurar depois NÃO a torna elegível: nenhum Worker a pega
        await NadaAMaisAsync(c, 0);
        Assert.Empty(ensaio.Graph.Capturas);
        Assert.Empty((await ensaio.Ia.LedgerAsync()).AsArray());
    }
}
