using System.Net;
using IaBimeta.ContactCenter.Domain;
using IaBimeta.Conversations.Contracts;
using IaBimeta.Identity.Domain;
using IaBimeta.IntegrationTests.Api;
using IaBimeta.IntegrationTests.ContactCenter;
using IaBimeta.IntegrationTests.Conversations;

namespace IaBimeta.IntegrationTests.Embedded;

/// <summary>
/// R4-01 (quarta auditoria, 01/12/2026), pela API REAL e PostgreSQL real, Standalone e Embedded FullAttendant: assumir, liberar, devolver à IA, transferir e encerrar são operações NOVAS de atendimento e, com o contexto estrutural da conversa inativo
/// (unidade ou setor), são recusadas no backend (chamada direta à API), no ponto de efetivação (Conversations, sob a trava estrutural), e o ESTADO PERSISTIDO não muda (responsável, modo, item da fila, situação da sessão). Depois da reativação a retomada é manual.
/// A organização inativa derruba a sessão Embedded (401) e é recusada para o painel. CustomerOnly não tem rota de escrita (coberto por HistoricoPorClienteApiTests).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OperacoesDeAtendimentoEmEstruturaInativaApiTests(PostgresFixture banco)
{
    private sealed record Cena(CenarioDeConversas C, ApiServer Api, string Admin, Guid OrgA, Guid Unidade, Guid Setor, Guid Fila, Guid Fila2, string TokenPainel, Guid UsuarioPainel, string TokenEmbutido, Guid UsuarioEmbutido, Guid ItemPainel, Guid ItemEmbutido, Guid SessaoPainel, Guid SessaoEmbutida);

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var orgA = c.OrganizacaoId;
        _ = await banco.CriarOrganizacaoAsync(c.Tenant, $"Organização B {prefixo}");
        var admin = await banco.CriarAdministradorDoTenantAsync(c.Tenant);
        var api = await ApiServer.StartAsync("Production", EmbeddedTestSupport.Configuracao());
        var token = await api.LoginAsync(admin);
        var conexao = await api.CriarAsync<ConexaoDto>(token, "/embedded/connections", new
        {
            organizationId = orgA, name = "ERP", mode = "FullAttendant", provisioning = "JitAttendant", allowedOrigins = new[] { EmbeddedTestSupport.Origem }, allowStartConversation = false,
        });
        var chave = await api.CriarAsync<ChaveCriadaDto>(token, $"/embedded/connections/{conexao.Id}/keys", new { });
        var erp = new ErpAssinante(api, chave.KeyId, chave.Secret);

        var unidade = await c.CriarUnidadeAsync(orgA, "Matriz " + prefixo, matriz: true);
        var setor = await c.CriarSetorAsync(unidade, "Triagem");
        var fila = (await c.CriarFilaAsync("Fila A", organizacao: orgA)).Id;
        var fila2 = (await c.CriarFilaAsync("Fila A2", organizacao: orgA)).Id;

        var painel = await banco.CriarUsuarioAsync(c.Tenant, orgA, Role.Attendant);
        var tokenPainel = await api.LoginAsync(painel);
        await c.AdicionarAtendenteAsync(fila, painel.Id);
        await c.AdicionarAtendenteAsync(fila2, painel.Id);

        var verifier = EmbeddedTestSupport.NovoVerifier();
        var ticket = await erp.EmitirAsync("u-operacoes", EmbeddedTestSupport.Challenge(verifier));
        var troca = await EmbeddedTestSupport.TrocarAsync(api, ticket.Ticket, verifier);
        await c.AdicionarAtendenteAsync(fila, troca.User.Id);
        await c.AdicionarAtendenteAsync(fila2, troca.User.Id);

        var sessaoPainel = (await c.EntrarAsync("5511999990801", unidade: unidade, setor: setor)).SessionId;
        var sessaoEmbutida = (await c.EntrarAsync("5511999990802", unidade: unidade, setor: setor)).SessionId;
        var itemPainel = (await c.NaFilaAsync(sessaoPainel, fila)).Id;
        var itemEmbutido = (await c.NaFilaAsync(sessaoEmbutida, fila)).Id;
        return new Cena(c, api, token, orgA, unidade, setor, fila, fila2, tokenPainel, painel.Id, troca.Token, troca.User.Id, itemPainel, itemEmbutido, sessaoPainel, sessaoEmbutida);
    }

    private static async Task AlterarAsync(Cena s, string rota, bool ativo)
    {
        using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, rota + "/status", new { active = ativo, reason = "Teste R4-01", confirmed = true });
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
    }

    private static Task<HttpResponseMessage> PostAsync(Cena s, string token, Guid item, string acao, object corpo) =>
        s.Api.EnviarAsync(token, HttpMethod.Post, $"/contact-center/items/{item}/{acao}", corpo);

    private static void NaoAceita(HttpResponseMessage r, string quem) =>
        Assert.True(r.StatusCode is not (HttpStatusCode.OK or HttpStatusCode.Accepted), $"{quem}: a operação deveria ser recusada, foi {(int)r.StatusCode}.");

    private static async Task<(string Modo, Guid? Responsavel, string Situacao, long Versao)> EstadoAsync(Cena s, Guid sessao)
    {
        var v = (await s.C.SessaoAsync(sessao))!;
        return (v.HandlingMode.ToString(), v.ResponderRef, v.Status.ToString(), v.StateVersion);
    }

    [Fact]
    public async Task Assumir_com_unidade_ou_setor_inativos_e_recusado_e_nada_muda_e_a_retomada_manual_vale_depois()
    {
        var s = await MontarAsync("r401-claim");
        await using var servidor = s.Api;

        foreach (var (nome, rota) in new[] { ("unidade", $"/business-units/{s.Unidade}"), ("setor", $"/departments/{s.Setor}") })
        {
            await AlterarAsync(s, rota, false);
            foreach (var (quem, token, item, sessao) in new[] { ("painel", s.TokenPainel, s.ItemPainel, s.SessaoPainel), ("embutido", s.TokenEmbutido, s.ItemEmbutido, s.SessaoEmbutida) })
            {
                var antes = await EstadoAsync(s, sessao);
                using var r = await PostAsync(s, token, item, "claim", new { requestId = Guid.NewGuid() });
                NaoAceita(r, $"{quem}/{nome}");

                // Estado PERSISTIDO: a sessão não mudou (nenhum responsável novo, nenhuma versão nova) e o item segue esperando.
                Assert.Equal(antes, await EstadoAsync(s, sessao));
                var linha = (await s.C.ItemAsync(item))!;
                Assert.Equal(QueueItemStatus.Waiting, linha.Status);
                Assert.Null(linha.AssignedUserId);
            }

            await AlterarAsync(s, rota, true);
        }

        // Reativado, a retomada é manual e funciona nas duas modalidades.
        Assert.Equal(HttpStatusCode.OK, await s.Api.StatusAsync(s.TokenPainel, HttpMethod.Post, $"/contact-center/items/{s.ItemPainel}/claim", new { requestId = Guid.NewGuid() }));
        Assert.Equal(HttpStatusCode.OK, await s.Api.StatusAsync(s.TokenEmbutido, HttpMethod.Post, $"/contact-center/items/{s.ItemEmbutido}/claim", new { requestId = Guid.NewGuid() }));
        Assert.Equal(s.UsuarioPainel, (await EstadoAsync(s, s.SessaoPainel)).Responsavel);
        Assert.Equal(s.UsuarioEmbutido, (await EstadoAsync(s, s.SessaoEmbutida)).Responsavel);
    }

    [Fact]
    public async Task Liberar_devolver_a_IA_transferir_e_encerrar_com_o_contexto_inativo_sao_recusados_e_o_estado_persistido_nao_muda()
    {
        var s = await MontarAsync("r401-escritas");
        await using var servidor = s.Api;
        Assert.Equal(HttpStatusCode.OK, await s.Api.StatusAsync(s.TokenPainel, HttpMethod.Post, $"/contact-center/items/{s.ItemPainel}/claim", new { requestId = Guid.NewGuid() }));
        Assert.Equal(HttpStatusCode.OK, await s.Api.StatusAsync(s.TokenEmbutido, HttpMethod.Post, $"/contact-center/items/{s.ItemEmbutido}/claim", new { requestId = Guid.NewGuid() }));

        await AlterarAsync(s, $"/business-units/{s.Unidade}", false);
        foreach (var (quem, token, item, sessao, usuario) in new[]
        {
            ("painel", s.TokenPainel, s.ItemPainel, s.SessaoPainel, s.UsuarioPainel),
            ("embutido", s.TokenEmbutido, s.ItemEmbutido, s.SessaoEmbutida, s.UsuarioEmbutido),
        })
        {
            var antes = await EstadoAsync(s, sessao);
            foreach (var (acao, corpo) in new (string, object)[]
            {
                ("release", new { requestId = Guid.NewGuid() }),
                ("return-to-ai", new { requestId = Guid.NewGuid() }),
                ("transfer", new { queueId = s.Fila2, requestId = Guid.NewGuid() }),
                ("close", new { requestId = Guid.NewGuid(), reasonCode = "resolved" }),
            })
            {
                using var r = await PostAsync(s, token, item, acao, corpo);
                NaoAceita(r, $"{quem}/{acao}");
            }

            // Nada mudou: mesmo responsável, mesmo modo, sessão aberta, mesma versão; o item continua atribuído ao mesmo atendente.
            Assert.Equal(antes, await EstadoAsync(s, sessao));
            Assert.Equal(usuario, antes.Responsavel);
            var linha = (await s.C.ItemAsync(item))!;
            Assert.Equal((QueueItemStatus.Assigned, (Guid?)usuario), (linha.Status, linha.AssignedUserId));
            Assert.Single((await s.C.HistoricoAsync(sessao, 100))!.Items, m => m.Direction == MessageDirection.Inbound); // a mensagem do cliente segue guardada
        }

        // Reativada a unidade: a retomada é manual (o painel devolve à IA e o embutido libera).
        await AlterarAsync(s, $"/business-units/{s.Unidade}", true);
        Assert.Equal(HttpStatusCode.OK, await s.Api.StatusAsync(s.TokenPainel, HttpMethod.Post, $"/contact-center/items/{s.ItemPainel}/return-to-ai", new { requestId = Guid.NewGuid() }));
        Assert.Equal("AiAutonomous", (await EstadoAsync(s, s.SessaoPainel)).Modo);
        Assert.Equal(HttpStatusCode.OK, await s.Api.StatusAsync(s.TokenEmbutido, HttpMethod.Post, $"/contact-center/items/{s.ItemEmbutido}/release", new { requestId = Guid.NewGuid() }));
        Assert.Null((await EstadoAsync(s, s.SessaoEmbutida)).Responsavel);
    }
}
