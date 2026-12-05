using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IaBimeta.Conversations.Contracts;
using IaBimeta.Conversations.Contracts.Commands;
using IaBimeta.Conversations.Contracts.Queries;
using IaBimeta.IntegrationTests.Api;
using IaBimeta.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace IaBimeta.IntegrationTests.Conversations;

/// <summary>
/// DE-E06-020 (01/12/2026), no Conversations, com PostgreSQL real e a API real para a administração estrutural: quando o contexto operacional do atendimento (organização, unidade ou setor) está inativo, a resposta oficial do
/// atendente e o reenvio são recusados ANTES de gravar qualquer coisa (nem mensagem oficial, nem evento de solicitação de envio); as mensagens do cliente e o histórico ficam; depois da reativação a retomada é manual, pelos
/// mesmos mecanismos, e nada é reprocessado sozinho. A decisão e a gravação acontecem sob a trava estrutural compartilhada do tenant, a mesma que a desativação toma em modo exclusivo (sem janela entre a leitura do gate e o commit).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class RespostaHumanaEmEstruturaInativaTests(PostgresFixture banco)
{
    private sealed record Cena(CenarioDeConversas C, ApiServer Api, string Admin, Guid OrgA, Guid OrgB, Guid Unidade, Guid Setor, Guid Sessao, Guid Autor);

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await api.LoginAsync(await banco.CriarAdministradorDoTenantAsync(c.Tenant));

        // Uma segunda organização ativa: a organização do atendimento nunca é a última ativa do tenant.
        var orgB = (await banco.CriarOrganizacaoAsync(c.Tenant, "Organização B " + prefixo)).Id;
        var unidade = await c.CriarUnidadeAsync(c.OrganizacaoId, "Matriz " + prefixo, matriz: true);
        var setor = await c.CriarSetorAsync(unidade, "Triagem");
        var sessao = (await c.EntrarAsync("5511999990601", unidade: unidade, setor: setor)).SessionId;
        var autor = Guid.NewGuid();
        var versao = (await SessaoAsync(c, sessao)).StateVersion;
        Assert.Equal(TransitionOutcome.Applied, (await c.TransicionarAsync(sessao, HandlingMode.HumanAssisted, autor, versao)).Outcome);
        return new Cena(c, api, admin, c.OrganizacaoId, orgB, unidade, setor, sessao, autor);
    }

    private static Task<SessionView> SessaoAsync(CenarioDeConversas c, Guid sessao) =>
        c.ComoAsync(c.ContextoDeSistema, async sp => (await sp.GetRequiredService<IConversationQueries>().GetSessionAsync(sessao))!);

    private static async Task<RegisterHumanReplyResult> ResponderAsync(Cena s, string texto, Guid? operacao = null)
    {
        var sessao = await SessaoAsync(s.C, s.Sessao);
        return await s.C.ComoAsync(
            s.C.ContextoDeSistema,
            sp => sp.GetRequiredService<IHandlingCommands>().RegisterHumanReplyAsync(new RegisterHumanReplyCommand(
                s.Sessao, operacao ?? Guid.NewGuid(), s.Autor, new ReplyPrecondition(sessao.HandlingPeriod, sessao.PlacementEpoch, ResponderMatch.Exact, s.Autor), sessao.StateVersion, 0, new ReplyContent(texto))));
    }

    private static async Task<IReadOnlyList<MessageView>> HistoricoAsync(Cena s) => (await s.C.HistoricoAsync(s.Sessao, 100))!.Items;

    private static Task<HttpResponseMessage> StatusAsync(Cena s, string rota, bool ativo) =>
        s.Api.EnviarAsync(s.Admin, HttpMethod.Post, rota + "/status", new { active = ativo, reason = "Teste da DE-E06-020", confirmed = true });

    private static async Task AlterarAsync(Cena s, string rota, bool ativo)
    {
        using var r = await StatusAsync(s, rota, ativo);
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
    }

    private static IEnumerable<(string Nome, string Rota)> Contextos(Cena s) => new[]
    {
        ("organização", $"/organizations/{s.OrgA}"),
        ("unidade", $"/business-units/{s.Unidade}"),
        ("setor", $"/departments/{s.Setor}"),
    };

    [Fact]
    public async Task Resposta_humana_com_o_contexto_inativo_e_recusada_antes_de_gravar_e_a_retomada_e_manual_depois_da_reativacao()
    {
        var s = await MontarAsync("de020");
        await using var servidor = s.Api;

        // Contexto ativo: a resposta é registrada (comportamento anterior preservado).
        var primeira = await ResponderAsync(s, "Primeira resposta");
        Assert.Equal(RegisterHumanReplyOutcome.Applied, primeira.Outcome);
        var humanas = 1;
        var entrantes = (await HistoricoAsync(s)).Count(m => m.Direction == MessageDirection.Inbound);
        Assert.Equal(1, entrantes);

        foreach (var (nome, rota) in Contextos(s))
        {
            var eventosAntes = s.C.TotalDeEventosDoTenant;
            await AlterarAsync(s, rota, false);

            // Recusa: nada gravado (nem mensagem oficial, nem evento de solicitação de envio); o resultado é distinto e explicável.
            var recusada = await ResponderAsync(s, $"Resposta com {nome} inativa");
            Assert.Equal(RegisterHumanReplyOutcome.StructureNotOperational, recusada.Outcome);
            Assert.Null(recusada.MessageId);
            Assert.Equal(eventosAntes, s.C.TotalDeEventosDoTenant);

            // O histórico anterior e as mensagens do cliente ficam intactos e consultáveis.
            var historico = await HistoricoAsync(s);
            Assert.Equal(humanas, historico.Count(m => m.Author == MessageAuthor.Human));
            Assert.Equal(entrantes, historico.Count(m => m.Direction == MessageDirection.Inbound));
            Assert.DoesNotContain(historico, m => m.Text is { } t && t.StartsWith("Resposta com", StringComparison.Ordinal));

            // O mesmo identificador de operação repetido continua recusado (não há resposta "pendente" que a reativação conclua sozinha).
            var operacao = Guid.NewGuid();
            Assert.Equal(RegisterHumanReplyOutcome.StructureNotOperational, (await ResponderAsync(s, "Repetida", operacao)).Outcome);

            // Reativação: nada é reprocessado automaticamente (o histórico não ganha mensagem alguma) e a retomada é manual, pelo mesmo mecanismo.
            await AlterarAsync(s, rota, true);
            Assert.Equal(humanas, (await HistoricoAsync(s)).Count(m => m.Author == MessageAuthor.Human));
            var retomada = await ResponderAsync(s, $"Retomada depois de reativar a {nome}", operacao);
            Assert.Equal(RegisterHumanReplyOutcome.Applied, retomada.Outcome);
            humanas++;
            Assert.Equal(humanas, (await HistoricoAsync(s)).Count(m => m.Author == MessageAuthor.Human));
        }
    }

    [Fact]
    public async Task Reenvio_com_o_contexto_inativo_e_recusado_e_a_retomada_manual_vale_depois_da_reativacao()
    {
        var s = await MontarAsync("de020-reenvio");
        await using var servidor = s.Api;
        var resposta = await ResponderAsync(s, "Resposta que vai falhar");
        Assert.Equal(RegisterHumanReplyOutcome.Applied, resposta.Outcome);
        await s.C.EntregaAsync(resposta.MessageId!.Value, DeliveryState.Queued);
        await s.C.EntregaAsync(resposta.MessageId.Value, DeliveryState.Sending);
        Assert.Equal(DeliveryStatusOutcome.Applied, (await s.C.EntregaAsync(resposta.MessageId.Value, DeliveryState.Failed, "recipient-unreachable")).Outcome);

        var atendente = PostgresFixture.ContextoDeUsuario(s.C.Tenant, s.Autor, new PermissionGrant(Permission.ConversationRead, null), new PermissionGrant(Permission.ConversationManage, null));
        await AlterarAsync(s, $"/business-units/{s.Unidade}", false);
        var eventosAntes = s.C.TotalDeEventosDoTenant;
        var pedido = Guid.NewGuid();
        var recusado = await s.C.PedirReenvioAsync(resposta.MessageId.Value, pedido, atendente);
        Assert.Equal(ResendOutcome.StructureNotOperational, recusado.Outcome);
        Assert.Null(recusado.NewMessageId);
        Assert.Equal(eventosAntes, s.C.TotalDeEventosDoTenant);
        Assert.Equal(1, (await HistoricoAsync(s)).Count(m => m.Author == MessageAuthor.Human));

        await AlterarAsync(s, $"/business-units/{s.Unidade}", true);
        Assert.Equal(1, (await HistoricoAsync(s)).Count(m => m.Author == MessageAuthor.Human)); // nada reenviado sozinho
        var retomado = await s.C.PedirReenvioAsync(resposta.MessageId.Value, pedido, atendente);
        Assert.Equal(ResendOutcome.Requested, retomado.Outcome);
        Assert.Equal(2, (await HistoricoAsync(s)).Count(m => m.Author == MessageAuthor.Human));
    }

    [Fact]
    public async Task Concorrencia_entre_respostas_e_a_inativacao_nenhuma_resposta_e_registrada_depois_da_inativacao_efetiva()
    {
        var s = await MontarAsync("de020-conc");
        await using var servidor = s.Api;

        var inicio = new TaskCompletionSource();
        var resultados = new System.Collections.Concurrent.ConcurrentBag<RegisterHumanReplyResult>();
        var respondentes = Enumerable.Range(0, 6).Select(i => Task.Run(async () =>
        {
            await inicio.Task;
            for (var n = 0; n < 12; n++)
            {
                resultados.Add(await ResponderAsync(s, $"Concorrente {i}-{n}"));
            }
        })).ToArray();

        inicio.SetResult();
        await Task.Delay(120); // as respostas já estão em curso quando a inativação chega
        await AlterarAsync(s, $"/organizations/{s.OrgA}", false);
        await Task.WhenAll(respondentes);

        // O instante efetivo da inativação, como o histórico estrutural o registra (tomado sob a trava exclusiva, depois de todas as respostas admitidas).
        using var mudancas = await s.Api.EnviarAsync(s.Admin, HttpMethod.Get, $"/organizations/{s.OrgA}/changes");
        var momento = (await mudancas.Content.ReadFromJsonAsync<JsonElement>()).EnumerateArray()
            .Where(e => e.GetProperty("action").GetString() == "deactivate").Select(e => e.GetProperty("occurredAt").GetDateTimeOffset()).Single();

        var aplicadas = resultados.Where(r => r.Outcome == RegisterHumanReplyOutcome.Applied).ToList();
        Assert.NotEmpty(aplicadas); // houve respostas admitidas ANTES da inativação (o cenário é de corrida, não só de recusa)
        Assert.All(resultados, r => Assert.Contains(r.Outcome, new[] { RegisterHumanReplyOutcome.Applied, RegisterHumanReplyOutcome.StructureNotOperational, RegisterHumanReplyOutcome.StaleState }));
        Assert.All(aplicadas, r => Assert.True(r.RegisteredAt <= momento, "uma resposta foi registrada DEPOIS da inativação efetiva"));

        // O que está gravado é exatamente o que foi aplicado, e depois da inativação nenhuma resposta nova entra.
        var humanas = (await HistoricoAsync(s)).Where(m => m.Author == MessageAuthor.Human).ToList();
        Assert.Equal(aplicadas.Count, humanas.Count);
        Assert.Equal(RegisterHumanReplyOutcome.StructureNotOperational, (await ResponderAsync(s, "Depois da inativação")).Outcome);
        Assert.Equal(aplicadas.Count, (await HistoricoAsync(s)).Count(m => m.Author == MessageAuthor.Human));
    }

    [Fact]
    public async Task Setor_de_outra_organizacao_nao_e_alvo_valido_da_sessao_limitacao_do_produto_registrada_sem_antecipar_a_Etapa_07()
    {
        var s = await MontarAsync("de020-limite");
        await using var servidor = s.Api;
        var unidadeB = await s.C.CriarUnidadeAsync(s.OrgB, "Matriz B", matriz: true);

        // A sessão da organização B não nasce no setor (da unidade) da organização A: o setor compartilhado cuja responsável esteja inativa e cuja atendida esteja ativa não é colocação possível de uma sessão hoje, então o
        // caso "atendida ativa" da DE-E06-020 se resolve no gate (provado em AdministracaoDeSetorCompartilhadoApiTests) e não por uma resposta humana. Segue para a Etapa 07 qualquer colocação de sessão em setor de outra organização.
        await Assert.ThrowsAnyAsync<Exception>(() => s.C.EntrarAsync("5511999990699", organizacao: s.OrgB, unidade: unidadeB, setor: s.Setor));
    }
}
