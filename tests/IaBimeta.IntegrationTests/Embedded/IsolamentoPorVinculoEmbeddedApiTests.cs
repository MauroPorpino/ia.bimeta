using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IaBimeta.IntegrationTests.Api;
using IaBimeta.IntegrationTests.Conversations;
using IaBimeta.IntegrationTests.ContactCenter;
using IaBimeta.IntegrationTests.Channels;

namespace IaBimeta.IntegrationTests.Embedded;

/// <summary>
/// Validação complementar da Etapa 06: a sessão EMBEDDED (API real, PostgreSQL real, ticket e troca reais) respeita os vínculos de unidade do usuário federado, além do limite de organização da conexão: listagem de itens, consulta
/// direta por identificador (item, conversa, mensagens) e REVOGAÇÃO do vínculo valendo na requisição seguinte da MESMA sessão. Sem vínculo, o comportamento anterior (a organização da conexão) é preservado.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class IsolamentoPorVinculoEmbeddedApiTests(PostgresFixture banco)
{
    private static async Task<List<Guid>> IdsAsync(EmbeddedCenario e, string token, string rota)
    {
        var lista = await e.Api.LerAsync<JsonElement>(token, rota);
        return lista.EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToList();
    }

    [Fact]
    public async Task Sessao_embutida_com_vinculo_de_unidade_so_alcanca_a_unidade_e_a_revogacao_vale_na_mesma_sessao()
    {
        var e = await EmbeddedCenario.CriarAsync(banco, "emb-vinculo");
        await using var servidor = e.Api;
        var c = CenarioDeConversas.DoTenantExistente(banco, e.Tenant, e.Organizacao.Id);
        var uA = await c.CriarUnidadeAsync(e.Organizacao.Id, "Unidade A");
        var uB = await c.CriarUnidadeAsync(e.Organizacao.Id, "Unidade B");
        var fila = await c.CriarFilaAsync("Fila geral"); // da organização inteira
        var itensB = new List<Guid>();
        for (var i = 0; i < 2; i++)
        {
            itensB.Add((await c.NaFilaAsync(await c.NovaConversaAsync(unidade: uB), fila.Id)).Id); // os mais antigos
        }

        var itensA = new List<Guid>();
        for (var i = 0; i < 2; i++)
        {
            itensA.Add((await c.NaFilaAsync(await c.NovaConversaAsync(unidade: uA), fila.Id)).Id);
        }

        var (troca, _) = await e.EntrarAsync("u-vinculo-embutido");
        var token = troca.Token;
        var usuario = troca.User.Id;
        await c.AdicionarAtendenteAsync(fila.Id, usuario);

        // Sem vínculo (como antes): a organização da conexão inteira.
        Assert.Equal(4, (await IdsAsync(e, token, "/contact-center/items?take=50")).Count);

        // Vínculo à unidade A (feito pelo administrador): a MESMA sessão passa a alcançar só ela, e a página vem cheia com os itens dela.
        using (var vincular = await e.Api.EnviarAsync(e.TokenDoAdmin, HttpMethod.Post, $"/users/{usuario}/structure-links", new { organizationId = e.Organizacao.Id, businessUnitId = uA })) { Assert.Equal(HttpStatusCode.OK, vincular.StatusCode); }
        Assert.Equal(itensA.Order(), (await IdsAsync(e, token, "/contact-center/items?take=2")).Order());
        Assert.Equal(HttpStatusCode.OK, await e.Api.StatusAsync(token, HttpMethod.Get, $"/contact-center/items/{itensA[0]}"));
        Assert.Equal(HttpStatusCode.OK, await e.Api.StatusAsync(token, HttpMethod.Get, $"/contact-center/items/{itensA[0]}/messages"));
        Assert.Equal(HttpStatusCode.NotFound, await e.Api.StatusAsync(token, HttpMethod.Get, $"/contact-center/items/{itensB[0]}"));
        Assert.Equal(HttpStatusCode.NotFound, await e.Api.StatusAsync(token, HttpMethod.Get, $"/contact-center/items/{itensB[0]}/conversation"));
        Assert.Equal(HttpStatusCode.NotFound, await e.Api.StatusAsync(token, HttpMethod.Get, $"/contact-center/items/{itensB[0]}/messages"));

        // Vínculo também à B, depois REVOGADO: na requisição seguinte da mesma sessão a B deixa de ser alcançada (e a A continua).
        Guid vinculoB;
        using (var vincularB = await e.Api.EnviarAsync(e.TokenDoAdmin, HttpMethod.Post, $"/users/{usuario}/structure-links", new { organizationId = e.Organizacao.Id, businessUnitId = uB }))
        {
            Assert.Equal(HttpStatusCode.OK, vincularB.StatusCode);
            vinculoB = (await vincularB.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        }

        Assert.Equal(4, (await IdsAsync(e, token, "/contact-center/items?take=50")).Count);
        Assert.Equal(HttpStatusCode.OK, await e.Api.StatusAsync(token, HttpMethod.Get, $"/contact-center/items/{itensB[0]}"));
        Assert.Equal(HttpStatusCode.NoContent, await e.Api.StatusAsync(e.TokenDoAdmin, HttpMethod.Delete, $"/users/{usuario}/structure-links/{vinculoB}"));
        Assert.Equal(itensA.Order(), (await IdsAsync(e, token, "/contact-center/items?take=50")).Order());
        Assert.Equal(HttpStatusCode.NotFound, await e.Api.StatusAsync(token, HttpMethod.Get, $"/contact-center/items/{itensB[0]}"));
        Assert.Equal(HttpStatusCode.NotFound, await e.Api.StatusAsync(token, HttpMethod.Get, $"/contact-center/items/{itensB[0]}/messages"));
    }

    /// <summary>
    /// R4-07: vínculo COMBINADO (unidade + setor) na sessão Embedded FullAttendant: leitura direta, conversa, mensagens, histórico do item, anexo e as ESCRITAS (assumir, liberar, transferir, encerrar, responder) fora do vínculo são 404 e não mudam o estado
    /// persistido; dentro dele funcionam; a revogação do vínculo vale na MESMA sessão e a repetição idempotente (mesmo requestId) depois da revogação não tem efeito.
    /// </summary>
    [Fact]
    public async Task Vinculo_de_unidade_e_setor_na_sessao_embutida_restringe_leitura_historico_anexo_e_escritas_e_a_repeticao_apos_a_revogacao_nao_tem_efeito()
    {
        var e = await EmbeddedCenario.CriarAsync(banco, "emb-vinculo-setor");
        await using var servidor = e.Api;
        var c = CenarioDeConversas.DoTenantExistente(banco, e.Tenant, e.Organizacao.Id);
        var uA = await c.CriarUnidadeAsync(e.Organizacao.Id, "Unidade A");
        var uB = await c.CriarUnidadeAsync(e.Organizacao.Id, "Unidade B");
        var sA1 = await c.CriarSetorAsync(uA, "Coleta");
        var sA2 = await c.CriarSetorAsync(uA, "Balcão");
        var fila = await c.CriarFilaAsync("Fila geral");
        var sessao1 = (await c.EntrarAsync("5511999992301", "pergunta no setor Coleta", unidade: uA, setor: sA1)).SessionId;
        var sessao2 = (await c.EntrarAsync("5511999992302", "pergunta no setor Balcão", unidade: uA, setor: sA2)).SessionId;
        var sessao3 = (await c.EntrarAsync("5511999992303", "pergunta na unidade B", unidade: uB)).SessionId;
        var item1 = (await c.NaFilaAsync(sessao1, fila.Id)).Id;
        var item2 = (await c.NaFilaAsync(sessao2, fila.Id)).Id;
        var item3 = (await c.NaFilaAsync(sessao3, fila.Id)).Id;

        var (troca, _) = await e.EntrarAsync("u-vinculo-setor");
        var token = troca.Token;
        var usuario = troca.User.Id;
        await c.AdicionarAtendenteAsync(fila.Id, usuario);
        Guid vinculo1;
        using (var vincular = await e.Api.EnviarAsync(e.TokenDoAdmin, HttpMethod.Post, $"/users/{usuario}/structure-links", new { organizationId = e.Organizacao.Id, businessUnitId = uA, departmentId = sA1 }))
        {
            Assert.Equal(HttpStatusCode.OK, vincular.StatusCode);
            vinculo1 = (await vincular.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        }

        var primeiraMensagem2 = (await c.HistoricoAsync(sessao2, 10))!.Items[0].Id;

        // Leituras: só o item do vínculo combinado (Coleta da Unidade A). O setor vizinho e a outra unidade são inexistentes: item, conversa, mensagens, histórico do item e anexo.
        Assert.Equal(new[] { item1 }, await IdsAsync(e, token, "/contact-center/items?take=50"));
        foreach (var rota in new[] { "", "/conversation", "/messages", "/history" })
        {
            Assert.Equal(HttpStatusCode.OK, await e.Api.StatusAsync(token, HttpMethod.Get, $"/contact-center/items/{item1}{rota}"));
            foreach (var fora in new[] { item2, item3 })
            {
                Assert.Equal(HttpStatusCode.NotFound, await e.Api.StatusAsync(token, HttpMethod.Get, $"/contact-center/items/{fora}{rota}"));
            }
        }

        Assert.Equal(HttpStatusCode.NotFound, await e.Api.StatusAsync(token, HttpMethod.Get, $"/contact-center/items/{item2}/messages/{primeiraMensagem2}/attachment"));

        // Escritas fora do vínculo: 404 e NADA muda no estado persistido (a sessão e o item).
        var antes2 = (await c.SessaoAsync(sessao2))!;
        foreach (var (acao, corpo) in new (string, object)[]
        {
            ("claim", new { requestId = Guid.NewGuid() }), ("release", new { requestId = Guid.NewGuid() }), ("return-to-ai", new { requestId = Guid.NewGuid() }),
            ("transfer", new { queueId = fila.Id, requestId = Guid.NewGuid() }), ("close", new { requestId = Guid.NewGuid(), reasonCode = "resolved" }), ("reply", new { requestId = Guid.NewGuid(), text = "intrusão" }),
        })
        {
            using var r = await e.Api.EnviarAsync(token, HttpMethod.Post, $"/contact-center/items/{item2}/{acao}", corpo);
            Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
        }

        var depois2 = (await c.SessaoAsync(sessao2))!;
        Assert.Equal((antes2.HandlingMode, antes2.ResponderRef, antes2.Status, antes2.StateVersion), (depois2.HandlingMode, depois2.ResponderRef, depois2.Status, depois2.StateVersion));
        Assert.Null((await c.ItemAsync(item2))!.AssignedUserId);

        // Dentro do vínculo: assumir funciona (controle positivo); a repetição com o MESMO requestId é idempotente.
        var pedido = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.OK, await e.Api.StatusAsync(token, HttpMethod.Post, $"/contact-center/items/{item1}/claim", new { requestId = pedido }));
        Assert.Equal(usuario, (await c.SessaoAsync(sessao1))!.ResponderRef);

        // Revogação NA MESMA sessão: um novo vínculo (Balcão) e a remoção do da Coleta; a Coleta passa a 404 e a repetição idempotente do pedido antigo não tem efeito.
        using (var vincular2 = await e.Api.EnviarAsync(e.TokenDoAdmin, HttpMethod.Post, $"/users/{usuario}/structure-links", new { organizationId = e.Organizacao.Id, businessUnitId = uA, departmentId = sA2 })) { Assert.Equal(HttpStatusCode.OK, vincular2.StatusCode); }
        Assert.Equal(HttpStatusCode.NoContent, await e.Api.StatusAsync(e.TokenDoAdmin, HttpMethod.Delete, $"/users/{usuario}/structure-links/{vinculo1}"));
        var antes1 = (await c.SessaoAsync(sessao1))!;
        Assert.Equal(HttpStatusCode.NotFound, await e.Api.StatusAsync(token, HttpMethod.Get, $"/contact-center/items/{item1}"));
        // A repetição do MESMO pedido já concluído devolve a resposta gravada (o que o autor já recebeu: design documentado em ReplayOfAsync) e NÃO tem efeito algum; uma operação NOVA sobre o item agora fora do vínculo é 404.
        Assert.Equal(HttpStatusCode.OK, await e.Api.StatusAsync(token, HttpMethod.Post, $"/contact-center/items/{item1}/claim", new { requestId = pedido }));
        Assert.Equal(HttpStatusCode.NotFound, await e.Api.StatusAsync(token, HttpMethod.Post, $"/contact-center/items/{item1}/claim", new { requestId = Guid.NewGuid() }));
        Assert.Equal(HttpStatusCode.NotFound, await e.Api.StatusAsync(token, HttpMethod.Post, $"/contact-center/items/{item1}/release", new { requestId = Guid.NewGuid() }));
        var depois1 = (await c.SessaoAsync(sessao1))!;
        Assert.Equal((antes1.HandlingMode, antes1.ResponderRef, antes1.StateVersion), (depois1.HandlingMode, depois1.ResponderRef, depois1.StateVersion));
        Assert.Equal(new[] { item2 }, await IdsAsync(e, token, "/contact-center/items?take=50")); // agora só o Balcão
    }

    private const string FoneA = "5511999992201";
    private const string FoneB = "5511999992202";

    [Fact]
    public async Task CustomerOnly_com_cliente_autorizado_nao_alcanca_atendimento_de_unidade_fora_do_vinculo_e_a_alteracao_do_vinculo_vale_sem_novo_login_E06_01()
    {
        var e = await EmbeddedCenario.CriarAsync(banco, "emb-customeronly-vinculo", modo: "CustomerOnly");
        await using var servidor = e.Api;
        var c = CenarioDeConversas.DoTenantExistente(banco, e.Tenant, e.Organizacao.Id);
        var uA = await c.CriarUnidadeAsync(e.Organizacao.Id, "Unidade A");
        var uB = await c.CriarUnidadeAsync(e.Organizacao.Id, "Unidade B");
        var fila = await c.CriarFilaAsync("Fila geral");
        var itemB = (await c.NaFilaAsync((await c.EntrarAsync(FoneB, "pergunta privada da unidade B", unidade: uB)).SessionId, fila.Id)).Id; // o mais antigo
        var itemA = (await c.NaFilaAsync((await c.EntrarAsync(FoneA, "pergunta da unidade A", unidade: uA)).SessionId, fila.Id)).Id;

        // O MESMO cliente do sistema externo está autorizado e vinculado aos dois contatos: a autorização por cliente cobre os dois atendimentos.
        foreach (var fone in new[] { FoneA, FoneB })
        {
            using var vinculoDoCliente = await e.Erp.EnviarAsync("/embed/v1/customer-links", new { customerRef = "CLI-100", phone = "+" + fone }, metodo: HttpMethod.Put);
            Assert.Equal(HttpStatusCode.OK, vinculoDoCliente.StatusCode);
        }

        var (troca, _) = await e.EntrarAsync("u-customeronly", cliente: "CLI-100");
        Assert.Equal("CustomerOnly", troca.Mode);
        var token = troca.Token;
        var usuario = troca.User.Id;

        // Sem vínculo estrutural (como antes): a autorização por cliente alcança os dois atendimentos.
        Assert.Equal(new[] { itemA, itemB }.Order(), (await IdsAsync(e, token, "/contact-center/items?take=50")).Order());
        Assert.Equal(HttpStatusCode.OK, await e.Api.StatusAsync(token, HttpMethod.Get, $"/contact-center/items/{itemB}"));

        // Vínculo à unidade A: a autorização por cliente NÃO amplia a abrangência do usuário. A B some da listagem, da consulta direta, da conversa, das mensagens e do histórico do cliente; a A (controle positivo) continua.
        using (var vincular = await e.Api.EnviarAsync(e.TokenDoAdmin, HttpMethod.Post, $"/users/{usuario}/structure-links", new { organizationId = e.Organizacao.Id, businessUnitId = uA })) { Assert.Equal(HttpStatusCode.OK, vincular.StatusCode); }
        Assert.Equal(new[] { itemA }, (await IdsAsync(e, token, "/contact-center/items?take=50")).ToArray());
        Assert.Equal(HttpStatusCode.OK, await e.Api.StatusAsync(token, HttpMethod.Get, $"/contact-center/items/{itemA}"));
        Assert.Equal(HttpStatusCode.OK, await e.Api.StatusAsync(token, HttpMethod.Get, $"/contact-center/items/{itemA}/messages"));
        Assert.Equal(HttpStatusCode.NotFound, await e.Api.StatusAsync(token, HttpMethod.Get, $"/contact-center/items/{itemB}"));
        Assert.Equal(HttpStatusCode.NotFound, await e.Api.StatusAsync(token, HttpMethod.Get, $"/contact-center/items/{itemB}/conversation"));
        Assert.Equal(HttpStatusCode.NotFound, await e.Api.StatusAsync(token, HttpMethod.Get, $"/contact-center/items/{itemB}/messages"));
        var historico = await e.Api.LerAsync<JsonElement>(token, "/contact-center/customers/CLI-100/history");
        Assert.Equal(new[] { itemA }, historico.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("itemId").GetGuid()).ToArray());

        // Vínculo também à B e depois removido, SEM novo login: a mesma sessão deixa de alcançá-la na requisição seguinte.
        Guid vinculoB;
        using (var vincularB = await e.Api.EnviarAsync(e.TokenDoAdmin, HttpMethod.Post, $"/users/{usuario}/structure-links", new { organizationId = e.Organizacao.Id, businessUnitId = uB }))
        {
            Assert.Equal(HttpStatusCode.OK, vincularB.StatusCode);
            vinculoB = (await vincularB.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        }

        Assert.Equal(2, (await IdsAsync(e, token, "/contact-center/items?take=50")).Count);
        Assert.Equal(HttpStatusCode.NoContent, await e.Api.StatusAsync(e.TokenDoAdmin, HttpMethod.Delete, $"/users/{usuario}/structure-links/{vinculoB}"));
        Assert.Equal(new[] { itemA }, (await IdsAsync(e, token, "/contact-center/items?take=50")).ToArray());
        Assert.Equal(HttpStatusCode.NotFound, await e.Api.StatusAsync(token, HttpMethod.Get, $"/contact-center/items/{itemB}/messages"));
    }

    [Fact]
    public async Task R03_na_sessao_embutida_remover_o_ultimo_vinculo_amplia_para_a_organizacao_da_conexao_so_com_autoridade_e_vale_na_mesma_sessao()
    {
        var e = await EmbeddedCenario.CriarAsync(banco, "emb-r03");
        await using var servidor = e.Api;
        var c = CenarioDeConversas.DoTenantExistente(banco, e.Tenant, e.Organizacao.Id);
        var uA = await c.CriarUnidadeAsync(e.Organizacao.Id, "Unidade A");
        var uB = await c.CriarUnidadeAsync(e.Organizacao.Id, "Unidade B");
        var fila = await c.CriarFilaAsync("Fila geral");
        var itemB = (await c.NaFilaAsync(await c.NovaConversaAsync(unidade: uB), fila.Id)).Id;
        var itemA = (await c.NaFilaAsync(await c.NovaConversaAsync(unidade: uA), fila.Id)).Id;
        var (troca, _) = await e.EntrarAsync("u-r03-embutido");
        var token = troca.Token;
        var usuario = troca.User.Id;
        await c.AdicionarAtendenteAsync(fila.Id, usuario);

        Guid vinculoA;
        using (var vincular = await e.Api.EnviarAsync(e.TokenDoAdmin, HttpMethod.Post, $"/users/{usuario}/structure-links", new { organizationId = e.Organizacao.Id, businessUnitId = uA }))
        {
            Assert.Equal(HttpStatusCode.OK, vincular.StatusCode);
            vinculoA = (await vincular.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        }

        Assert.Equal(new[] { itemA }, (await IdsAsync(e, token, "/contact-center/items?take=50")).ToArray());

        // Administrador RESTRITO por vínculo (sem a organização inteira) não remove o último vínculo restritivo: a remoção ampliaria o acesso. A sessão embutida continua restrita.
        var restrito = await banco.CriarUsuarioAsync(e.Tenant, e.Organizacao.Id, IaBimeta.Identity.Domain.Role.OrganizationAdmin);
        var tokenRestrito = await e.Api.LoginAsync(restrito);
        using (var vinculoDoAdmin = await e.Api.EnviarAsync(e.TokenDoAdmin, HttpMethod.Post, $"/users/{restrito.Id}/structure-links", new { organizationId = e.Organizacao.Id, businessUnitId = uA })) { Assert.Equal(HttpStatusCode.OK, vinculoDoAdmin.StatusCode); }
        var recusa = await e.Api.StatusAsync(tokenRestrito, HttpMethod.Delete, $"/users/{usuario}/structure-links/{vinculoA}");
        Assert.NotEqual(HttpStatusCode.NoContent, recusa);
        Assert.Equal(new[] { itemA }, (await IdsAsync(e, token, "/contact-center/items?take=50")).ToArray());
        Assert.Equal(HttpStatusCode.NotFound, await e.Api.StatusAsync(token, HttpMethod.Get, $"/contact-center/items/{itemB}"));

        // Quem tem a organização inteira remove (auditado como remove-last): na requisição seguinte da MESMA sessão vale a organização da conexão inteira (e só ela).
        Assert.Equal(HttpStatusCode.NoContent, await e.Api.StatusAsync(e.TokenDoAdmin, HttpMethod.Delete, $"/users/{usuario}/structure-links/{vinculoA}"));
        Assert.Equal(new[] { itemA, itemB }.Order(), (await IdsAsync(e, token, "/contact-center/items?take=50")).Order());
        Assert.Equal(HttpStatusCode.OK, await e.Api.StatusAsync(token, HttpMethod.Get, $"/contact-center/items/{itemB}"));
        _ = await EmbeddedTestSupport.EntregarTodaAuditoriaAsync(e.Api); // BL-60 (07.1 B1): o sucesso sai pela outbox, entregue pelo Worker
        Assert.Contains(await c.AuditoriaAsync("identity.structure-link.remove-last"), x => x.Outcome == IaBimeta.Audit.Contracts.AuditOutcome.Success);
    }
}
