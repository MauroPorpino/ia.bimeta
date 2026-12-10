using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IaBimeta.Identity.Domain;
using IaBimeta.IntegrationTests.Conversations;
using IaBimeta.Tenancy.Application;
using Microsoft.Extensions.DependencyInjection;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// Correções da auditoria da Etapa 06 pela API REAL (HTTP, PostgreSQL real): E06-01 (isolamento estrutural nas conversas e na administração), E06-03 (remoção do último vínculo e concessões que ampliariam a abrangência, inclusive
/// concorrentes, e revogação refletida em sessão existente) e E06-06 (a última organização ativa sob trava transacional por tenant, com a intercalação controlada).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class EstruturaCorrecoesApiTests(PostgresFixture banco)
{
    private sealed record Cena(CenarioDeConversas C, ApiServer Api, string Admin, Guid UnidadeA, Guid UnidadeB, Guid UnidadeC, Guid SessaoA, Guid SessaoB);

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await api.LoginAsync(await banco.CriarAdministradorDoTenantAsync(c.Tenant));
        var uA = await c.CriarUnidadeAsync(c.OrganizacaoId, "Unidade A");
        var uB = await c.CriarUnidadeAsync(c.OrganizacaoId, "Unidade B");
        var uC = await c.CriarUnidadeAsync(c.OrganizacaoId, "Unidade C");
        var canal = await c.CriarCanalAsync([uA, uB, uC], uA);
        var sA = (await c.EntrarAsync("cliente-a", "pergunta da A", unidade: uA, canal: canal)).SessionId;
        var sB = (await c.EntrarAsync("cliente-b", "pergunta privada da B", unidade: uB, canal: canal)).SessionId;
        return new Cena(c, api, admin, uA, uB, uC, sA, sB);
    }

    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task<Guid> VincularAsync(Cena s, string token, Guid usuario, Guid unidade)
    {
        using var r = await s.Api.EnviarAsync(token, HttpMethod.Post, $"/users/{usuario}/structure-links", new { organizationId = s.C.OrganizacaoId, businessUnitId = unidade });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await CorpoAsync(r)).GetProperty("id").GetGuid();
    }

    private static async Task<HashSet<Guid>> SessoesVisiveisAsync(Cena s, string token)
    {
        var pagina = await s.Api.LerAsync<JsonElement>(token, "/conversations/sessions?take=50");
        return pagina.GetProperty("items").EnumerateArray().Select(i => i.GetProperty("id").GetGuid()).ToHashSet();
    }

    // E06-01: o atendente restrito, pelas rotas reais de conversas; e a revogação refletida na MESMA sessão (E06-03)

    [Fact]
    public async Task Atendente_restrito_por_vinculo_nao_alcanca_outra_unidade_pelas_rotas_de_conversas_e_a_revogacao_vale_na_proxima_requisicao()
    {
        var s = await MontarAsync("corr-conv");
        await using var servidor = s.Api;
        var atendente = await banco.CriarUsuarioAsync(s.C.Tenant, s.C.OrganizacaoId, Role.Attendant);
        var token = await s.Api.LoginAsync(atendente);

        // Sem vínculo (usuário antigo): a organização inteira, como antes.
        Assert.Equal(new[] { s.SessaoA, s.SessaoB }.Order(), (await SessoesVisiveisAsync(s, token)).Order());

        var vinculoA = await VincularAsync(s, s.Admin, atendente.Id, s.UnidadeA);
        var vinculoB = await VincularAsync(s, s.Admin, atendente.Id, s.UnidadeB);
        Assert.Equal(2, (await SessoesVisiveisAsync(s, token)).Count);

        // Revogar o vínculo da B (o da A continua): a MESMA sessão (mesmo token) deixa de alcançar a B na próxima requisição.
        using (var remover = await s.Api.EnviarAsync(s.Admin, HttpMethod.Delete, $"/users/{atendente.Id}/structure-links/{vinculoB}")) { Assert.Equal(HttpStatusCode.NoContent, remover.StatusCode); }
        Assert.Equal(new[] { s.SessaoA }, (await SessoesVisiveisAsync(s, token)).ToArray());
        using (var sessaoA = await s.Api.EnviarAsync(token, HttpMethod.Get, $"/conversations/sessions/{s.SessaoA}")) { Assert.Equal(HttpStatusCode.OK, sessaoA.StatusCode); }
        using (var sessaoB = await s.Api.EnviarAsync(token, HttpMethod.Get, $"/conversations/sessions/{s.SessaoB}")) { Assert.Equal(HttpStatusCode.NotFound, sessaoB.StatusCode); }
        using (var mensagensB = await s.Api.EnviarAsync(token, HttpMethod.Get, $"/conversations/sessions/{s.SessaoB}/messages")) { Assert.Equal(HttpStatusCode.NotFound, mensagensB.StatusCode); }
        using (var mensagensA = await s.Api.EnviarAsync(token, HttpMethod.Get, $"/conversations/sessions/{s.SessaoA}/messages")) { Assert.Equal(HttpStatusCode.OK, mensagensA.StatusCode); }
        _ = vinculoA;
    }

    // E06-01: o administrador restrito só altera o que a própria abrangência cobre

    [Fact]
    public async Task Administrador_restrito_edita_so_a_propria_unidade_e_nunca_a_organizacao_nem_outras_unidades_nem_o_que_ele_nao_ve()
    {
        var s = await MontarAsync("corr-admin");
        await using var servidor = s.Api;
        var org = s.C.OrganizacaoId;
        var restrito = await banco.CriarUsuarioAsync(s.C.Tenant, org, Role.OrganizationAdmin);
        _ = await VincularAsync(s, s.Admin, restrito.Id, s.UnidadeA);
        var token = await s.Api.LoginAsync(restrito);

        using (var propria = await s.Api.EnviarAsync(token, HttpMethod.Put, $"/business-units/{s.UnidadeA}", new { name = "Unidade A renomeada", kind = "Branch" })) { Assert.Equal(HttpStatusCode.OK, propria.StatusCode); }
        using (var alheia = await s.Api.EnviarAsync(token, HttpMethod.Put, $"/business-units/{s.UnidadeB}", new { name = "Invasão", kind = "Branch" })) { Assert.Equal(HttpStatusCode.Forbidden, alheia.StatusCode); }
        using (var organizacao = await s.Api.EnviarAsync(token, HttpMethod.Put, $"/organizations/{org}", new { name = "Invasão da organização" })) { Assert.Equal(HttpStatusCode.Forbidden, organizacao.StatusCode); }
        using (var criar = await s.Api.EnviarAsync(token, HttpMethod.Post, $"/organizations/{org}/business-units", new { name = "Nova", kind = "Branch" })) { Assert.Equal(HttpStatusCode.Forbidden, criar.StatusCode); }
        using (var setorDireto = await s.Api.EnviarAsync(token, HttpMethod.Post, $"/organizations/{org}/departments", new { name = "Direto" })) { Assert.Equal(HttpStatusCode.Forbidden, setorDireto.StatusCode); }
        using (var desativarAlheia = await s.Api.EnviarAsync(token, HttpMethod.Post, $"/business-units/{s.UnidadeB}/status", new { active = false, reason = "x", confirmed = true })) { Assert.Equal(HttpStatusCode.Forbidden, desativarAlheia.StatusCode); }
        using (var setorNaPropria = await s.Api.EnviarAsync(token, HttpMethod.Post, $"/business-units/{s.UnidadeA}/departments", new { name = "Setor da A" })) { Assert.Equal(HttpStatusCode.Created, setorNaPropria.StatusCode); }
        using (var setorNaAlheia = await s.Api.EnviarAsync(token, HttpMethod.Post, $"/business-units/{s.UnidadeB}/departments", new { name = "Setor da B" })) { Assert.Equal(HttpStatusCode.Forbidden, setorNaAlheia.StatusCode); }

        // O que está fora da abrangência nem aparece (leitura), e o administrador geral continua vendo tudo.
        using (var leituraAlheia = await s.Api.EnviarAsync(token, HttpMethod.Get, $"/business-units/{s.UnidadeB}")) { Assert.Equal(HttpStatusCode.NotFound, leituraAlheia.StatusCode); }
        var visiveis = (await s.Api.LerAsync<JsonElement>(token, $"/organizations/{org}/business-units")).EnumerateArray().Select(u => u.GetProperty("id").GetGuid()).ToList();
        Assert.Equal(new[] { s.UnidadeA }, visiveis);
        Assert.Equal(3, (await s.Api.LerAsync<JsonElement>(s.Admin, $"/organizations/{org}/business-units")).GetArrayLength());
    }

    // E06-03: a abrangência RESULTANTE nunca excede a de quem administra

    [Fact]
    public async Task Administrador_restrito_nao_remove_o_ultimo_vinculo_nem_concede_perfil_a_quem_nao_tem_vinculo_e_o_geral_pode()
    {
        var s = await MontarAsync("corr-resultado");
        await using var servidor = s.Api;
        var org = s.C.OrganizacaoId;
        var restrito = await banco.CriarUsuarioAsync(s.C.Tenant, org, Role.OrganizationAdmin);
        _ = await VincularAsync(s, s.Admin, restrito.Id, s.UnidadeA);
        _ = await VincularAsync(s, s.Admin, restrito.Id, s.UnidadeC);
        var token = await s.Api.LoginAsync(restrito);

        var alvo = await banco.CriarUsuarioAsync(s.C.Tenant, org, Role.Attendant);
        // E071-06-01 (07/12/2026): o alvo sem vínculo tem a organização inteira; o restrito não pode lhe acrescentar o PRIMEIRO vínculo (seria transformar a abrangência anterior). Quem tem a organização inteira o vincula.
        var vinculoA = await VincularAsync(s, s.Admin, alvo.Id, s.UnidadeA);
        var vinculoC = await VincularAsync(s, s.Admin, alvo.Id, s.UnidadeC);

        // Remoção que NÃO amplia (sobra um vínculo): continua funcionando.
        using (var primeiro = await s.Api.EnviarAsync(token, HttpMethod.Delete, $"/users/{alvo.Id}/structure-links/{vinculoA}")) { Assert.Equal(HttpStatusCode.NoContent, primeiro.StatusCode); }
        // Remover o ÚLTIMO devolveria a organização inteira: o administrador restrito não pode conceder isso.
        using (var ultimo = await s.Api.EnviarAsync(token, HttpMethod.Delete, $"/users/{alvo.Id}/structure-links/{vinculoC}")) { Assert.Equal(HttpStatusCode.Forbidden, ultimo.StatusCode); }
        Assert.Single((await s.Api.LerAsync<JsonElement>(s.Admin, $"/users/{alvo.Id}/structure-links")).EnumerateArray());

        // Quem tem a organização inteira faz a operação legítima.
        using (var geral = await s.Api.EnviarAsync(s.Admin, HttpMethod.Delete, $"/users/{alvo.Id}/structure-links/{vinculoC}")) { Assert.Equal(HttpStatusCode.NoContent, geral.StatusCode); }
        Assert.Empty((await s.Api.LerAsync<JsonElement>(s.Admin, $"/users/{alvo.Id}/structure-links")).EnumerateArray());

        // Concessão de permissão individual a quem NÃO tem vínculo (daria a organização inteira): o restrito não pode; com vínculo dentro da abrangência dele, pode.
        using (var semVinculo = await s.Api.EnviarAsync(token, HttpMethod.Put, $"/users/{alvo.Id}/permissions", new { permission = "QueueManage", effect = "Grant", organizationId = org })) { Assert.Equal(HttpStatusCode.Forbidden, semVinculo.StatusCode); }
        _ = await VincularAsync(s, s.Admin, alvo.Id, s.UnidadeA);
        using (var comVinculo = await s.Api.EnviarAsync(token, HttpMethod.Put, $"/users/{alvo.Id}/permissions", new { permission = "QueueManage", effect = "Grant", organizationId = org })) { Assert.Equal(HttpStatusCode.NoContent, comVinculo.StatusCode); }
        // O vínculo FORA da abrangência do restrito (a unidade B) o impede de mexer nas permissões de quem a alcança.
        _ = await VincularAsync(s, s.Admin, alvo.Id, s.UnidadeB);
        using (var alcancaB = await s.Api.EnviarAsync(token, HttpMethod.Delete, $"/users/{alvo.Id}/permissions?permission=QueueManage&organizationId={org}")) { Assert.Equal(HttpStatusCode.Forbidden, alcancaB.StatusCode); }
    }

    [Fact]
    public async Task Remocoes_concorrentes_dos_ultimos_vinculos_nao_contornam_a_protecao()
    {
        var s = await MontarAsync("corr-concorrente");
        await using var servidor = s.Api;
        var org = s.C.OrganizacaoId;
        var restrito = await banco.CriarUsuarioAsync(s.C.Tenant, org, Role.OrganizationAdmin);
        _ = await VincularAsync(s, s.Admin, restrito.Id, s.UnidadeA);
        _ = await VincularAsync(s, s.Admin, restrito.Id, s.UnidadeC);
        var token = await s.Api.LoginAsync(restrito);

        for (var rodada = 0; rodada < 4; rodada++)
        {
            var alvo = await banco.CriarUsuarioAsync(s.C.Tenant, org, Role.Attendant);
            // E071-06-01: o primeiro vínculo de um alvo sem vínculo (organização inteira) é concedido por quem tem a organização inteira.
            var vA = await VincularAsync(s, s.Admin, alvo.Id, s.UnidadeA);
            var vC = await VincularAsync(s, s.Admin, alvo.Id, s.UnidadeC);

            var largada = new TaskCompletionSource();
            async Task<HttpStatusCode> RemoverAsync(Guid vinculo)
            {
                await largada.Task;
                using var r = await s.Api.EnviarAsync(token, HttpMethod.Delete, $"/users/{alvo.Id}/structure-links/{vinculo}");
                return r.StatusCode;
            }

            var a = RemoverAsync(vA);
            var c = RemoverAsync(vC);
            largada.SetResult();
            var resultados = await Task.WhenAll(a, c);

            Assert.Equal(1, resultados.Count(x => x == HttpStatusCode.NoContent)); // exatamente uma remoção vale
            Assert.Equal(1, resultados.Count(x => x == HttpStatusCode.Forbidden)); // a que deixaria a organização inteira é recusada
            Assert.Single((await s.Api.LerAsync<JsonElement>(s.Admin, $"/users/{alvo.Id}/structure-links")).EnumerateArray()); // sobrou um vínculo
        }
    }

    // E06-06: a última organização ativa

    private static async Task<Guid> CriarOrgAsync(Cena s, string nome)
    {
        using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, "/organizations", new { name = nome });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await CorpoAsync(r)).GetProperty("id").GetGuid();
    }

    private static Task<HttpResponseMessage> StatusOrgAsync(Cena s, Guid org, bool ativo) =>
        s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/organizations/{org}/status", new { active = ativo, reason = "teste de concorrencia", confirmed = true });

    private static async Task<int> AtivasAsync(Cena s) =>
        (await s.Api.LerAsync<JsonElement>(s.Admin, "/organizations")).EnumerateArray().Count(o => o.GetProperty("isActive").GetBoolean());

    [Fact]
    public async Task Duas_desativacoes_concorrentes_das_unicas_organizacoes_ativas_aceitam_exatamente_uma_em_varias_rodadas()
    {
        var s = await MontarAsync("corr-ultima");
        await using var servidor = s.Api;
        var a = s.C.OrganizacaoId;
        var b = await CriarOrgAsync(s, "Segunda organização");
        Assert.Equal(2, await AtivasAsync(s));

        for (var rodada = 0; rodada < 6; rodada++)
        {
            var largada = new TaskCompletionSource();
            async Task<HttpResponseMessage> DesativarAsync(Guid org)
            {
                await largada.Task;
                return await StatusOrgAsync(s, org, false);
            }

            var t1 = DesativarAsync(a);
            var t2 = DesativarAsync(b);
            largada.SetResult();
            using var r1 = await t1;
            using var r2 = await t2;

            var aceitas = new[] { r1, r2 }.Count(r => r.IsSuccessStatusCode);
            Assert.Equal(1, aceitas); // exatamente uma operação aceita
            var recusada = new[] { r1, r2 }.Single(r => !r.IsSuccessStatusCode);
            Assert.Equal(HttpStatusCode.Conflict, recusada.StatusCode);
            Assert.Equal(1, await AtivasAsync(s)); // pelo menos uma permanece ativa

            // Reativação legítima das duas para a próxima rodada.
            foreach (var org in new[] { a, b })
            {
                using var reativar = await StatusOrgAsync(s, org, true);
                Assert.True(reativar.IsSuccessStatusCode);
            }

            Assert.Equal(2, await AtivasAsync(s));
        }
    }

    [Fact]
    public async Task A_trava_da_estrutura_e_transacional_por_tenant_a_desativacao_espera_quem_a_segura_e_outro_tenant_nao_e_afetado()
    {
        var s = await MontarAsync("corr-trava");
        await using var servidor = s.Api;
        var b = await CriarOrgAsync(s, "Segunda organização");
        var outro = await MontarAsync("corr-trava-outro");
        await using var servidorOutro = outro.Api;
        var bOutro = await CriarOrgAsync(outro, "Segunda do outro");

        // Controla a intercalação: um "processo" segura a trava do tenant (como faria outra instância da API no meio de uma desativação).
        var dentro = new TaskCompletionSource();
        var liberar = new TaskCompletionSource();
        var segurando = s.C.ComoAsync(s.C.ContextoDeSistema, sp => sp.GetRequiredService<IStructureStore>().RunExclusiveAsync(s.C.Tenant.TenantId, async _ =>
        {
            dentro.SetResult();
            await liberar.Task;
            return true;
        }, default));
        await dentro.Task;

        var bloqueada = StatusOrgAsync(s, b, false);
        // Outro tenant não depende da trava deste: a desativação dele conclui enquanto a do primeiro espera.
        using (var doOutro = await StatusOrgAsync(outro, bOutro, false)) { Assert.True(doOutro.IsSuccessStatusCode); }
        await Task.Delay(1500);
        Assert.False(bloqueada.IsCompleted, "a desativação deveria esperar a trava do tenant");

        liberar.SetResult();
        await segurando;
        using var concluida = await bloqueada;
        Assert.True(concluida.IsSuccessStatusCode);
        Assert.Equal(1, await AtivasAsync(s));
    }
}
