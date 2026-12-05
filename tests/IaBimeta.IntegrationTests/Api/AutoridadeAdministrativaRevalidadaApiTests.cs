using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IaBimeta.Audit.Contracts;
using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.IntegrationTests.Channels;
using IaBimeta.IntegrationTests.Conversations;
using IaBimeta.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// E06-03 (segunda rodada), API REAL e PostgreSQL real: a autoridade de quem administra é RELIDA dentro da trava de admissão e cruzada com a da requisição. A barreira é DETERMINÍSTICA: um "processo" segura a trava, a requisição
/// do administrador (autenticada com a autoridade ANTIGA) fica esperando — a evidência é a espera por trava consultiva vista no próprio banco —, e DENTRO da trava a autoridade dele é restringida, revogada ou ele é desativado.
/// Quando a requisição obtém a trava, a operação indevida é recusada e o estado do usuário afetado fica intacto; com a autoridade mantida, a mesma operação conclui.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AutoridadeAdministrativaRevalidadaApiTests(PostgresFixture banco)
{
    private sealed record Cena(CenarioDeConversas C, ApiServer Api, string Geral, Guid UnidadeA, Guid UnidadeB, UsuarioCriado Administrador, string TokenDoAdministrador, UsuarioCriado Alvo, Guid VinculoDoAlvo);

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var geral = await api.LoginAsync(await banco.CriarAdministradorDoTenantAsync(c.Tenant));
        var uA = await c.CriarUnidadeAsync(c.OrganizacaoId, "Unidade A");
        var uB = await c.CriarUnidadeAsync(c.OrganizacaoId, "Unidade B");
        var administrador = await banco.CriarUsuarioAsync(c.Tenant, c.OrganizacaoId, Role.OrganizationAdmin); // da organização inteira (sem vínculos)
        var alvo = await banco.CriarUsuarioAsync(c.Tenant, c.OrganizacaoId, Role.Attendant);
        using var vinculo = await api.EnviarAsync(geral, HttpMethod.Post, $"/users/{alvo.Id}/structure-links", new { organizationId = c.OrganizacaoId, businessUnitId = uA });
        Assert.Equal(HttpStatusCode.OK, vinculo.StatusCode);
        var vinculoId = (await vinculo.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        return new Cena(c, api, geral, uA, uB, administrador, await api.LoginAsync(administrador), alvo, vinculoId);
    }

    /// <summary>Espera, olhando o banco, até haver uma sessão aguardando trava consultiva (a requisição do administrador está parada na trava de admissão).</summary>
    private async Task AguardarEsperaPorTravaAsync()
    {
        await using var conexao = new NpgsqlConnection(banco.ConnectionString);
        await conexao.OpenAsync();
        var limite = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < limite)
        {
            await using var comando = new NpgsqlCommand("SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND NOT granted AND database = (SELECT oid FROM pg_database WHERE datname = current_database())", conexao);
            if ((long)(await comando.ExecuteScalarAsync())! > 0)
            {
                return;
            }

            await Task.Delay(25);
        }

        throw new TimeoutException("A requisição do administrador não chegou à espera pela trava.");
    }

    /// <summary>
    /// Segura a trava de admissão do tenant; com ela segura, espera a requisição do administrador ficar presa na trava e só então roda <paramref name="mudarAutoridade"/> DENTRO da mesma transação (como outra operação de
    /// autoridade faria), confirmando-a ao liberar. Devolve a requisição, já concluída.
    /// </summary>
    private async Task<HttpResponseMessage> ComAutoridadeMudadaEnquantoEsperaAsync(Cena s, Func<Task<HttpResponseMessage>> requisicao, Func<IServiceProvider, CancellationToken, Task>? mudarAutoridade)
    {
        var dentro = new TaskCompletionSource();
        var presa = new TaskCompletionSource();
        var segurando = s.C.ComoAsync(s.C.ContextoDeSistema, sp => sp.GetRequiredService<IUserAdminStore>().RunExclusiveAsync(s.C.Tenant.TenantId, async ct =>
        {
            dentro.SetResult();
            await presa.Task;
            if (mudarAutoridade is not null)
            {
                await mudarAutoridade(sp, ct);
            }

            return true;
        }, default));
        await dentro.Task;

        var chamada = requisicao();
        await AguardarEsperaPorTravaAsync();
        Assert.False(chamada.IsCompleted, "a requisição deveria estar parada na trava de admissão");
        presa.SetResult();
        await segurando;
        return await chamada;
    }

    private static Task<HttpResponseMessage> Remover(Cena s) => s.Api.EnviarAsync(s.TokenDoAdministrador, HttpMethod.Delete, $"/users/{s.Alvo.Id}/structure-links/{s.VinculoDoAlvo}");

    private async Task AssertEstadoDoAlvoIntactoAsync(Cena s)
    {
        var vinculos = await s.Api.LerAsync<JsonElement>(s.Geral, $"/users/{s.Alvo.Id}/structure-links");
        Assert.Equal(new[] { s.VinculoDoAlvo }, vinculos.EnumerateArray().Select(v => v.GetProperty("id").GetGuid()).ToArray());
    }

    // Autoridade restringida DURANTE a espera

    [Fact]
    public async Task Administrador_geral_que_e_restringido_enquanto_espera_a_trava_nao_remove_o_ultimo_vinculo_e_o_estado_do_alvo_fica_intacto()
    {
        var s = await MontarAsync("autor-restringe");
        await using var servidor = s.Api;

        using var resposta = await ComAutoridadeMudadaEnquantoEsperaAsync(s, () => Remover(s), async (sp, ct) =>
        {
            // Outra operação de autoridade, DENTRO da trava: o administrador passa a ser restrito à unidade A.
            await sp.GetRequiredService<IStructureLinkStore>().AddAsync(UserStructureLink.Create(s.C.Tenant.TenantId, s.Administrador.Id, s.C.OrganizacaoId, s.UnidadeA, null, DateTimeOffset.UtcNow, null), ct);
        });

        Assert.Equal(HttpStatusCode.Forbidden, resposta.StatusCode); // remover o último vínculo devolveria a organização inteira, e a autoridade ATUAL dele já não a tem
        await AssertEstadoDoAlvoIntactoAsync(s);
        Assert.Contains(await s.C.AuditoriaAsync("identity.structure-link.remove", s.Alvo.Id.ToString()), e => e.Outcome == AuditOutcome.Denied);
    }

    [Fact]
    public async Task Controle_positivo_com_a_autoridade_mantida_a_mesma_remocao_conclui()
    {
        var s = await MontarAsync("autor-mantida");
        await using var servidor = s.Api;

        using var resposta = await ComAutoridadeMudadaEnquantoEsperaAsync(s, () => Remover(s), mudarAutoridade: null);

        Assert.Equal(HttpStatusCode.NoContent, resposta.StatusCode);
        Assert.Empty((await s.Api.LerAsync<JsonElement>(s.Geral, $"/users/{s.Alvo.Id}/structure-links")).EnumerateArray());
    }

    // Permissão funcional revogada e administrador desativado DURANTE a espera

    [Fact]
    public async Task Permissao_funcional_revogada_enquanto_espera_impede_a_operacao()
    {
        var s = await MontarAsync("autor-revoga");
        await using var servidor = s.Api;

        using var resposta = await ComAutoridadeMudadaEnquantoEsperaAsync(s, () => Remover(s), async (sp, ct) =>
            await sp.GetRequiredService<UserAdminService>().SetOverrideAsync(s.Administrador.Id, s.C.OrganizacaoId, Permission.UserManage, OverrideEffect.Deny, ct));

        Assert.Equal(HttpStatusCode.Forbidden, resposta.StatusCode);
        await AssertEstadoDoAlvoIntactoAsync(s);
    }

    [Fact]
    public async Task Administrador_desativado_enquanto_espera_nao_conclui_a_operacao()
    {
        var s = await MontarAsync("autor-desativa");
        await using var servidor = s.Api;

        using var resposta = await ComAutoridadeMudadaEnquantoEsperaAsync(s, () => Remover(s), async (sp, ct) =>
            await sp.GetRequiredService<UserAdminService>().DeactivateAsync(s.Administrador.Id, ct));

        Assert.True(resposta.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized, $"esperava recusa, veio {(int)resposta.StatusCode}");
        await AssertEstadoDoAlvoIntactoAsync(s);
    }

    // Admissão concorrente

    [Fact]
    public async Task Admissao_pedida_por_administrador_desativado_enquanto_espera_nao_cria_o_usuario()
    {
        var s = await MontarAsync("autor-admissao");
        await using var servidor = s.Api;
        var email = $"novo-{Guid.NewGuid():N}@demo.local";

        using var resposta = await ComAutoridadeMudadaEnquantoEsperaAsync(
            s,
            () => s.Api.EnviarAsync(s.TokenDoAdministrador, HttpMethod.Post, $"/organizations/{s.C.OrganizacaoId}/users/admissions", new { email, displayName = "Novo Usuário", role = "Attendant" }),
            async (sp, ct) => await sp.GetRequiredService<UserAdminService>().DeactivateAsync(s.Administrador.Id, ct));

        Assert.True(resposta.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.Unauthorized, $"esperava recusa, veio {(int)resposta.StatusCode}");
        var usuarios = await s.Api.LerAsync<JsonElement>(s.Geral, $"/users?search={Uri.EscapeDataString(email)}");
        Assert.Empty(usuarios.GetProperty("items").EnumerateArray()); // nenhum usuário foi criado
    }

    [Fact]
    public async Task Admissao_com_a_autoridade_mantida_conclui_controle_positivo()
    {
        var s = await MontarAsync("autor-admissao-ok");
        await using var servidor = s.Api;
        var email = $"novo-{Guid.NewGuid():N}@demo.local";

        using var resposta = await ComAutoridadeMudadaEnquantoEsperaAsync(
            s,
            () => s.Api.EnviarAsync(s.TokenDoAdministrador, HttpMethod.Post, $"/organizations/{s.C.OrganizacaoId}/users/admissions", new { email, displayName = "Novo Usuário", role = "Attendant" }),
            mudarAutoridade: null);

        Assert.True(resposta.IsSuccessStatusCode, $"esperava sucesso, veio {(int)resposta.StatusCode}");
        Assert.Single((await s.Api.LerAsync<JsonElement>(s.Geral, $"/users?search={Uri.EscapeDataString(email)}")).GetProperty("items").EnumerateArray());
    }
}
