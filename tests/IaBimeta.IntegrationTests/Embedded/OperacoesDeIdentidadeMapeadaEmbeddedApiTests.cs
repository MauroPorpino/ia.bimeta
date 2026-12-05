using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IaBimeta.ContactCenter.Domain;
using IaBimeta.Identity.Domain;
using IaBimeta.IntegrationTests.Api;
using IaBimeta.IntegrationTests.ContactCenter;
using IaBimeta.IntegrationTests.Conversations;

namespace IaBimeta.IntegrationTests.Embedded;

/// <summary>
/// R4-07 (lacuna reconhecida na quarta rodada), complemento da quinta rodada (01/12/2026): as operações de ESCRITA com uma identidade Embedded MAPEADA (provisionamento <c>MappedOnly</c>: o administrador mapeou o usuário do ERP para um usuário interno existente, com vínculo de
/// unidade e setor), pela API real e PostgreSQL real, sobre o ESTADO PERSISTIDO. Cobre o contexto ativo (assumir, responder, transferir, liberar, devolver à IA, encerrar, vincular cliente), o contexto inativo e a perda de abrangência, o alcance do vínculo (outro setor, outra
/// organização, outro tenant) e a repetição idempotente depois da revogação do vínculo. A prioridade NÃO é rota embutida (política de rotas): não aplicável. CustomerOnly e FullAttendant JIT já têm cobertura própria e não são repetidos.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class OperacoesDeIdentidadeMapeadaEmbeddedApiTests(PostgresFixture banco)
{
    private const string Cliente = "CLI-100";

    private sealed record Cena(
        CenarioDeConversas C, ApiServer Api, string Admin, Guid OrgA, Guid Unidade, Guid Setor1, Guid Setor2, Guid Fila, Guid Fila2, string Token, Guid Usuario,
        Guid VinculoId, Guid Item1, Guid Sessao1, Guid Item3, Guid Sessao3, Guid ItemSetor2, Guid ItemOrgB);

    private async Task<Cena> MontarAsync(string prefixo, ApiServer? api = null)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var orgA = c.OrganizacaoId;
        var orgB = (await banco.CriarOrganizacaoAsync(c.Tenant, $"Organização B {prefixo}")).Id;
        var admin = await banco.CriarAdministradorDoTenantAsync(c.Tenant);
        api ??= await ApiServer.StartAsync("Production", EmbeddedTestSupport.Configuracao());
        var tokenAdmin = await api.LoginAsync(admin);
        var conexao = await api.CriarAsync<ConexaoDto>(tokenAdmin, "/embedded/connections", new
        {
            organizationId = orgA, name = "ERP", mode = "FullAttendant", provisioning = "MappedOnly", allowedOrigins = new[] { EmbeddedTestSupport.Origem }, allowStartConversation = false,
        });
        var chave = await api.CriarAsync<ChaveCriadaDto>(tokenAdmin, $"/embedded/connections/{conexao.Id}/keys", new { });
        var erp = new ErpAssinante(api, chave.KeyId, chave.Secret);

        var unidade = await c.CriarUnidadeAsync(orgA, "Matriz " + prefixo, matriz: true);
        var setor1 = await c.CriarSetorAsync(unidade, "Triagem");
        var setor2 = await c.CriarSetorAsync(unidade, "Coleta");
        var fila = (await c.CriarFilaAsync("Fila A", organizacao: orgA)).Id;
        var fila2 = (await c.CriarFilaAsync("Fila A2", organizacao: orgA)).Id;
        var filaB = (await c.CriarFilaAsync("Fila B", organizacao: orgB)).Id;
        var unidadeB = await c.CriarUnidadeAsync(orgB, "Matriz B " + prefixo, matriz: true);
        var canalB = await c.CriarCanalAsync(new[] { unidadeB }, unidadeB, organizacao: orgB);

        // A identidade MAPEADA: usuário interno existente (atendente), mapeado pelo administrador, com vínculo de unidade E setor (só o Setor 1) e nas duas filas.
        var atendente = await banco.CriarUsuarioAsync(c.Tenant, orgA, Role.Attendant);
        Assert.True((int)(await api.EnviarAsync(tokenAdmin, HttpMethod.Put, $"/embedded/connections/{conexao.Id}/identities", new { externalUserId = "u-mapeado-escrita", userId = atendente.Id })).StatusCode < 300);
        Guid vinculo;
        using (var v = await api.EnviarAsync(tokenAdmin, HttpMethod.Post, $"/users/{atendente.Id}/structure-links", new { organizationId = orgA, businessUnitId = unidade, departmentId = setor1 }))
        {
            Assert.Equal(HttpStatusCode.OK, v.StatusCode);
            vinculo = (await v.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        }

        await c.AdicionarAtendenteAsync(fila, atendente.Id);
        await c.AdicionarAtendenteAsync(fila2, atendente.Id);
        var verifier = EmbeddedTestSupport.NovoVerifier();
        var ticket = await erp.EmitirAsync("u-mapeado-escrita", EmbeddedTestSupport.Challenge(verifier), cliente: Cliente);
        var troca = await EmbeddedTestSupport.TrocarAsync(api, ticket.Ticket, verifier);
        Assert.Equal(atendente.Id, troca.User.Id);

        var sessao1 = (await c.EntrarAsync("5511999990811", unidade: unidade, setor: setor1)).SessionId;
        var sessao3 = (await c.EntrarAsync("5511999990812", unidade: unidade, setor: setor1)).SessionId;
        var sessaoS2 = (await c.EntrarAsync("5511999990813", unidade: unidade, setor: setor2)).SessionId;
        var sessaoB = (await c.EntrarAsync("5511999990814", organizacao: orgB, unidade: unidadeB, canal: canalB)).SessionId;
        var item1 = (await c.NaFilaAsync(sessao1, fila)).Id;
        var item3 = (await c.NaFilaAsync(sessao3, fila)).Id;
        var itemS2 = (await c.NaFilaAsync(sessaoS2, fila)).Id;
        var itemB = (await c.NaFilaAsync(sessaoB, filaB)).Id;
        return new Cena(c, api, tokenAdmin, orgA, unidade, setor1, setor2, fila, fila2, troca.Token, atendente.Id, vinculo, item1, sessao1, item3, sessao3, itemS2, itemB);
    }

    private static async Task<HttpStatusCode> PostAsync(Cena s, Guid item, string acao, object corpo, string? token = null)
    {
        using var r = await s.Api.EnviarAsync(token ?? s.Token, HttpMethod.Post, $"/contact-center/items/{item}/{acao}", corpo);
        return r.StatusCode;
    }

    private static async Task<(string Modo, Guid? Responsavel, string Situacao, long Versao)> EstadoAsync(Cena s, Guid sessao)
    {
        var v = (await s.C.SessaoAsync(sessao))!;
        return (v.HandlingMode.ToString(), v.ResponderRef, v.Status.ToString(), v.StateVersion);
    }

    private static void NaoAceita(HttpStatusCode codigo, string quem) =>
        Assert.True(codigo is not (HttpStatusCode.OK or HttpStatusCode.Accepted or HttpStatusCode.NoContent), $"{quem}: a operação deveria ser recusada, foi {(int)codigo}.");

    private static async Task AlterarAsync(Cena s, string rota, bool ativo)
    {
        using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, rota + "/status", new { active = ativo, reason = "Teste identidade mapeada", confirmed = true });
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
    }

    [Fact]
    public async Task Identidade_mapeada_com_vinculo_de_unidade_e_setor_executa_as_escritas_no_contexto_ativo_e_nao_alcanca_outro_setor_organizacao_ou_tenant()
    {
        var s = await MontarAsync("r5-mapeada");
        await using var servidor = s.Api;
        var outro = await MontarAsync("r5-mapeada2", api: s.Api);

        // Contexto ativo: o ciclo completo de escritas no setor do vínculo.
        Assert.Equal(HttpStatusCode.OK, await PostAsync(s, s.Item1, "claim", new { requestId = Guid.NewGuid() }));
        Assert.Equal(s.Usuario, (await EstadoAsync(s, s.Sessao1)).Responsavel);
        Assert.Equal(HttpStatusCode.OK, await PostAsync(s, s.Item1, "reply", new { requestId = Guid.NewGuid(), text = "Resposta do atendente mapeado" }));
        Assert.Equal(HttpStatusCode.OK, await PostAsync(s, s.Item1, "transfer", new { queueId = s.Fila2, requestId = Guid.NewGuid() }));
        Assert.Equal(HttpStatusCode.OK, await PostAsync(s, s.Item1, "claim", new { requestId = Guid.NewGuid() }));
        Assert.Equal(HttpStatusCode.OK, await PostAsync(s, s.Item1, "release", new { requestId = Guid.NewGuid() }));
        Assert.Equal(HttpStatusCode.OK, await PostAsync(s, s.Item1, "claim", new { requestId = Guid.NewGuid() }));
        Assert.Equal(HttpStatusCode.OK, await PostAsync(s, s.Item1, "return-to-ai", new { requestId = Guid.NewGuid() }));
        Assert.Equal("AiAutonomous", (await EstadoAsync(s, s.Sessao1)).Modo);
        Assert.Equal(HttpStatusCode.OK, await PostAsync(s, s.Item3, "claim", new { requestId = Guid.NewGuid() }));
        Assert.Equal(HttpStatusCode.OK, await PostAsync(s, s.Item3, "close", new { requestId = Guid.NewGuid(), reasonCode = "resolved" }));
        Assert.Equal("Closed", (await EstadoAsync(s, s.Sessao3)).Situacao);

        // O vínculo manual do cliente em foco (FullAttendant) e a prioridade (rota que não existe na sessão embutida).
        using (var vincula = await s.Api.EnviarAsync(s.Token, HttpMethod.Post, $"/contact-center/items/{s.Item1}/customer-link", new { customerRef = Cliente }))
        {
            Assert.Equal(HttpStatusCode.OK, vincula.StatusCode);
        }

        Assert.Equal(HttpStatusCode.NoContent, await s.Api.StatusAsync(s.Token, HttpMethod.Delete, $"/contact-center/items/{s.Item1}/customer-link/{Cliente}"));
        var codigoPrioridade = await PostAsync(s, s.Item1, "priority", new { priority = 9, requestId = Guid.NewGuid() });
        Assert.True(codigoPrioridade is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, $"prioridade pela sessão embutida: esperado 403/404, foi {(int)codigoPrioridade}.");

        // Fora do vínculo (outro SETOR), de outra organização e de outro tenant: a mesma resposta "fora do escopo", e o estado não muda.
        var antesS2 = await s.C.ItemAsync(s.ItemSetor2);
        foreach (var (quem, item) in new[] { ("outro setor", s.ItemSetor2), ("outra organização", s.ItemOrgB), ("outro tenant", outro.Item1) })
        {
            var codigo = await PostAsync(s, item, "claim", new { requestId = Guid.NewGuid() });
            Assert.True(codigo is HttpStatusCode.NotFound or HttpStatusCode.Forbidden, $"{quem}: esperado 404/403, foi {(int)codigo}.");
            var vinculo = await s.Api.StatusAsync(s.Token, HttpMethod.Post, $"/contact-center/items/{item}/customer-link", new { customerRef = Cliente });
            Assert.True(vinculo is HttpStatusCode.NotFound or HttpStatusCode.Forbidden, $"{quem}/vínculo: esperado 404/403, foi {(int)vinculo}.");
        }

        var depoisS2 = await s.C.ItemAsync(s.ItemSetor2);
        Assert.Equal((antesS2!.Status, antesS2.AssignedUserId, antesS2.Version), (depoisS2!.Status, depoisS2.AssignedUserId, depoisS2.Version));
        Assert.Null((await outro.C.ItemAsync(outro.Item1))!.AssignedUserId);
    }

    [Fact]
    public async Task Identidade_mapeada_em_setor_inativo_ou_sem_abrangencia_nao_escreve_e_a_retomada_e_manual()
    {
        var s = await MontarAsync("r5-mapeada-inativa");
        await using var servidor = s.Api;
        Assert.Equal(HttpStatusCode.OK, await PostAsync(s, s.Item1, "claim", new { requestId = Guid.NewGuid() })); // o item 1 fica atribuído à identidade mapeada
        using (var vincula = await s.Api.EnviarAsync(s.Token, HttpMethod.Post, $"/contact-center/items/{s.Item1}/customer-link", new { customerRef = Cliente }))
        {
            Assert.Equal(HttpStatusCode.OK, vincula.StatusCode);
        }

        foreach (var (nome, inativar, reativar) in new (string, Func<Task>, Func<Task>)[]
        {
            ("setor inativo", () => AlterarAsync(s, $"/departments/{s.Setor1}", false), () => AlterarAsync(s, $"/departments/{s.Setor1}", true)),
            ("unidade inativa", () => AlterarAsync(s, $"/business-units/{s.Unidade}", false), () => AlterarAsync(s, $"/business-units/{s.Unidade}", true)),
        })
        {
            await inativar();
            var antes = await EstadoAsync(s, s.Sessao1);
            foreach (var (acao, corpo) in new (string, object)[]
            {
                ("reply", new { requestId = Guid.NewGuid(), text = "não deve sair" }),
                ("release", new { requestId = Guid.NewGuid() }),
                ("return-to-ai", new { requestId = Guid.NewGuid() }),
                ("transfer", new { queueId = s.Fila2, requestId = Guid.NewGuid() }),
                ("close", new { requestId = Guid.NewGuid(), reasonCode = "resolved" }),
            })
            {
                NaoAceita(await PostAsync(s, s.Item1, acao, corpo), $"{nome}/{acao}");
            }

            NaoAceita(await PostAsync(s, s.Item3, "claim", new { requestId = Guid.NewGuid() }), $"{nome}/claim");
            NaoAceita(await s.Api.StatusAsync(s.Token, HttpMethod.Delete, $"/contact-center/items/{s.Item1}/customer-link/{Cliente}"), $"{nome}/desvincular");

            // Estado PERSISTIDO intacto: responsável, modo, situação e versão; o item novo segue em espera e a conversa mantém a mensagem do cliente.
            Assert.Equal(antes, await EstadoAsync(s, s.Sessao1));
            // A intenção recusada é CANCELADA (a versão do item pode avançar com o registro e o cancelamento), e NÃO resta intenção pendente capaz de produzir depois o efeito proibido.
            var depoisItem = (await s.C.ItemAsync(s.Item3))!;
            Assert.Equal((QueueItemStatus.Waiting, (Guid?)null), (depoisItem.Status, depoisItem.AssignedUserId));
            Assert.Null(depoisItem.Pending);
            var atribuido = (await s.C.ItemAsync(s.Item1))!;
            Assert.Null(atribuido.Pending);

            await reativar();
            Assert.Equal(antes, await EstadoAsync(s, s.Sessao1)); // nada reprocessado
        }

        // Reativado: a retomada é MANUAL e funciona.
        Assert.Equal(HttpStatusCode.OK, await PostAsync(s, s.Item3, "claim", new { requestId = Guid.NewGuid() }));
        Assert.Equal(HttpStatusCode.OK, await PostAsync(s, s.Item1, "release", new { requestId = Guid.NewGuid() }));
    }

    [Fact]
    public async Task Identidade_mapeada_perde_o_alcance_com_a_revogacao_do_vinculo_e_a_repeticao_idempotente_nao_produz_efeito_novo()
    {
        var s = await MontarAsync("r5-mapeada-revogada");
        await using var servidor = s.Api;
        var pedido = Guid.NewGuid();
        Assert.Equal(HttpStatusCode.OK, await PostAsync(s, s.Item1, "claim", new { requestId = pedido }));
        var antes = await EstadoAsync(s, s.Sessao1);
        Assert.Equal(s.Usuario, antes.Responsavel);

        // O administrador TROCA o vínculo (Setor 1 → Setor 2) DURANTE a sessão existente: o efeito é imediato, sem novo login. (Sem NENHUM vínculo o escopo do perfil é a organização inteira: a restrição vem dos vínculos que restam.)
        using (var outroSetor = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/users/{s.Usuario}/structure-links", new { organizationId = s.OrgA, businessUnitId = s.Unidade, departmentId = s.Setor2 }))
        {
            Assert.Equal(HttpStatusCode.OK, outroSetor.StatusCode);
        }

        Assert.Equal(HttpStatusCode.NoContent, await s.Api.StatusAsync(s.Admin, HttpMethod.Delete, $"/users/{s.Usuario}/structure-links/{s.VinculoId}"));

        // A repetição do MESMO pedido não cria efeito novo (o responsável e a versão ficam como estavam) e as operações novas deixam de ser alcançadas.
        _ = await PostAsync(s, s.Item1, "claim", new { requestId = pedido });
        Assert.Equal(antes, await EstadoAsync(s, s.Sessao1));
        var release = await PostAsync(s, s.Item1, "release", new { requestId = Guid.NewGuid() });
        Assert.True(release is HttpStatusCode.NotFound or HttpStatusCode.Forbidden, $"após a revogação: esperado 404/403, foi {(int)release}.");
        Assert.Equal(antes, await EstadoAsync(s, s.Sessao1));
        var link = await s.Api.StatusAsync(s.Token, HttpMethod.Post, $"/contact-center/items/{s.Item1}/customer-link", new { customerRef = Cliente });
        Assert.True(link is HttpStatusCode.NotFound or HttpStatusCode.Forbidden, $"vínculo após a revogação: esperado 404/403, foi {(int)link}.");
    }
}
