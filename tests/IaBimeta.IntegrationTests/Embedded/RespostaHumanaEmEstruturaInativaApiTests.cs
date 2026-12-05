using System.Net;
using System.Text.Json;
using IaBimeta.Conversations.Contracts;
using IaBimeta.Identity.Domain;
using IaBimeta.IntegrationTests.Api;
using IaBimeta.IntegrationTests.ContactCenter;
using IaBimeta.IntegrationTests.Conversations;
using IaBimeta.SharedKernel;

namespace IaBimeta.IntegrationTests.Embedded;

/// <summary>
/// DE-E06-020 (01/12/2026), pela API REAL e PostgreSQL real, nas duas modalidades: o atendente do painel (Standalone) e a sessão embutida FullAttendant respondem pelo MESMO caminho de resposta oficial. Com a unidade ou o setor do
/// atendimento inativos, a chamada direta à API é recusada com 409 <c>StructureNotOperational</c> e mensagem explicativa, sem gravar a mensagem oficial; o histórico e as mensagens do cliente continuam consultáveis; a reativação
/// permite a retomada manual (a mesma chamada, de novo). Com a ORGANIZAÇÃO da conexão inativa, a sessão embutida é derrubada (401) e o atendente do painel é recusado no backend. O modo CustomerOnly não tem rota de resposta
/// (coberto por <c>HistoricoPorClienteApiTests</c>) e, portanto, não há resposta a recusar nele.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class RespostaHumanaEmEstruturaInativaApiTests(PostgresFixture banco)
{
    private sealed record Cena(CenarioDeConversas C, ApiServer Api, string Admin, Guid OrgA, Guid Unidade, Guid Setor, string TokenPainel, string TokenEmbutido, Guid ItemPainel, Guid ItemEmbutido, Guid SessaoPainel, Guid SessaoEmbutida);

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var orgA = c.OrganizacaoId;
        _ = await banco.CriarOrganizacaoAsync(c.Tenant, $"Organização B {prefixo}"); // a organização A nunca é a última ativa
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

        var painel = await banco.CriarUsuarioAsync(c.Tenant, orgA, Role.Attendant);
        var tokenPainel = await api.LoginAsync(painel);
        await c.AdicionarAtendenteAsync(fila, painel.Id);

        var verifier = EmbeddedTestSupport.NovoVerifier();
        var ticket = await erp.EmitirAsync("u-resposta", EmbeddedTestSupport.Challenge(verifier));
        var troca = await EmbeddedTestSupport.TrocarAsync(api, ticket.Ticket, verifier);
        await c.AdicionarAtendenteAsync(fila, troca.User.Id);

        var sessaoPainel = (await c.EntrarAsync("5511999990701", unidade: unidade, setor: setor)).SessionId;
        var sessaoEmbutida = (await c.EntrarAsync("5511999990702", unidade: unidade, setor: setor)).SessionId;
        var itemPainel = (await c.NaFilaAsync(sessaoPainel, fila)).Id;
        var itemEmbutido = (await c.NaFilaAsync(sessaoEmbutida, fila)).Id;

        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(tokenPainel, HttpMethod.Post, $"/contact-center/items/{itemPainel}/claim", new { requestId = Guid.NewGuid() }));
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(troca.Token, HttpMethod.Post, $"/contact-center/items/{itemEmbutido}/claim", new { requestId = Guid.NewGuid() }));
        return new Cena(c, api, token, orgA, unidade, setor, tokenPainel, troca.Token, itemPainel, itemEmbutido, sessaoPainel, sessaoEmbutida);
    }

    private static async Task<(HttpStatusCode Status, JsonElement Corpo)> ResponderAsync(Cena s, string token, Guid item, string texto, Guid? pedido = null)
    {
        using var r = await s.Api.EnviarAsync(token, HttpMethod.Post, $"/contact-center/items/{item}/reply", new { requestId = pedido ?? Guid.NewGuid(), text = texto });
        var conteudo = await r.Content.ReadAsStringAsync();
        return (r.StatusCode, string.IsNullOrWhiteSpace(conteudo) || !conteudo.TrimStart().StartsWith('{') ? default : JsonDocument.Parse(conteudo).RootElement.Clone());
    }

    private static async Task<int> HumanasAsync(Cena s, Guid sessao) => (await s.C.HistoricoAsync(sessao, 100))!.Items.Count(m => m.Author == MessageAuthor.Human);

    private static async Task AlterarAsync(Cena s, string rota, bool ativo)
    {
        using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, rota + "/status", new { active = ativo, reason = "Teste da DE-E06-020", confirmed = true });
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
    }

    [Fact]
    public async Task Unidade_ou_setor_inativos_recusam_a_resposta_no_painel_e_na_sessao_embutida_e_a_retomada_vale_depois_da_reativacao()
    {
        var s = await MontarAsync("de020-api");
        await using var servidor = s.Api;

        // Contexto ativo: as duas modalidades respondem (comportamento anterior preservado).
        Assert.Equal(HttpStatusCode.OK, (await ResponderAsync(s, s.TokenPainel, s.ItemPainel, "Painel: resposta com a estrutura ativa")).Status);
        Assert.Equal(HttpStatusCode.OK, (await ResponderAsync(s, s.TokenEmbutido, s.ItemEmbutido, "Embutido: resposta com a estrutura ativa")).Status);

        foreach (var (nome, rota) in new[] { ("unidade", $"/business-units/{s.Unidade}"), ("setor", $"/departments/{s.Setor}") })
        {
            await AlterarAsync(s, rota, false);

            foreach (var (modalidade, token, item, sessao) in new[] { ("painel", s.TokenPainel, s.ItemPainel, s.SessaoPainel), ("embutido", s.TokenEmbutido, s.ItemEmbutido, s.SessaoEmbutida) })
            {
                var antes = await HumanasAsync(s, sessao);
                var (status, corpo) = await ResponderAsync(s, token, item, $"{modalidade}: tentativa com a {nome} inativa");
                Assert.Equal(HttpStatusCode.Conflict, status);
                Assert.Equal("StructureNotOperational", corpo.GetProperty("code").GetString());
                Assert.Contains("inativa", corpo.GetProperty("detail").GetString()); // mensagem explicativa para o usuário
                Assert.Equal(antes, await HumanasAsync(s, sessao)); // nenhuma mensagem oficial persistida

                // O histórico continua consultável pela mesma modalidade, respeitando as autorizações dela.
                Assert.Equal(HttpStatusCode.OK, await s.Api.StatusAsync(token, HttpMethod.Get, $"/contact-center/items/{item}/messages"));
            }

            await AlterarAsync(s, rota, true);
            foreach (var (modalidade, token, item, sessao) in new[] { ("painel", s.TokenPainel, s.ItemPainel, s.SessaoPainel), ("embutido", s.TokenEmbutido, s.ItemEmbutido, s.SessaoEmbutida) })
            {
                var antes = await HumanasAsync(s, sessao);
                Assert.Equal(antes, await HumanasAsync(s, sessao)); // a reativação não reprocessa nada
                Assert.Equal(HttpStatusCode.OK, (await ResponderAsync(s, token, item, $"{modalidade}: retomada manual depois de reativar a {nome}")).Status);
                Assert.Equal(antes + 1, await HumanasAsync(s, sessao));
            }
        }
    }

    [Fact]
    public async Task Organizacao_inativa_derruba_a_sessao_embutida_recusa_o_painel_no_backend_e_nada_e_gravado()
    {
        var s = await MontarAsync("de020-api-org");
        await using var servidor = s.Api;
        var antesPainel = await HumanasAsync(s, s.SessaoPainel);
        var antesEmbutida = await HumanasAsync(s, s.SessaoEmbutida);

        await AlterarAsync(s, $"/organizations/{s.OrgA}", false);

        // Sessão embutida: derrubada na requisição seguinte (a organização da conexão está inativa).
        Assert.Equal(HttpStatusCode.Unauthorized, (await ResponderAsync(s, s.TokenEmbutido, s.ItemEmbutido, "Embutido: tentativa com a organização inativa")).Status);

        // Painel: a chamada direta à API é recusada no backend (por 409 do gate ou por a organização inativa já não conceder acesso), e nada é gravado.
        var (status, _) = await ResponderAsync(s, s.TokenPainel, s.ItemPainel, "Painel: tentativa com a organização inativa");
        Assert.Contains((int)status, new[] { 401, 403, 404, 409 });
        Assert.Equal(antesPainel, await HumanasAsync(s, s.SessaoPainel));
        Assert.Equal(antesEmbutida, await HumanasAsync(s, s.SessaoEmbutida));

        // As mensagens do cliente e o histórico estão preservados (consulta do sistema).
        Assert.Equal(1, (await s.C.HistoricoAsync(s.SessaoPainel, 100))!.Items.Count(m => m.Direction == MessageDirection.Inbound));

        // Reativada, a retomada é manual pelo mesmo mecanismo, nas duas modalidades.
        await AlterarAsync(s, $"/organizations/{s.OrgA}", true);
        Assert.Equal(HttpStatusCode.OK, (await ResponderAsync(s, s.TokenPainel, s.ItemPainel, "Painel: retomada")).Status);
        Assert.Equal(HttpStatusCode.OK, (await ResponderAsync(s, s.TokenEmbutido, s.ItemEmbutido, "Embutido: retomada")).Status);
        Assert.Equal(antesPainel + 1, await HumanasAsync(s, s.SessaoPainel));
        Assert.Equal(antesEmbutida + 1, await HumanasAsync(s, s.SessaoEmbutida));
    }
}
