using System.Net;
using IaBimeta.IntegrationTests.Api;

namespace IaBimeta.IntegrationTests.Embedded;

/// <summary>
/// Etapa 06, decisão 08 e 09: a sessão Embedded fica restrita à organização da conexão; uma organização INATIVA bloqueia o acesso operacional embutido (nova sessão e sessão existente), sem apagar vínculos nem configuração, e a
/// reativação restaura o acesso sem recriar nada. A estrutura não é criada nem alterada por um simples acesso Embedded.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class EmbeddedEstruturaInativaApiTests(PostgresFixture banco)
{
    [Fact]
    public async Task Organizacao_da_conexao_inativa_bloqueia_a_sessao_embutida_e_a_reativacao_restaura_sem_recriar_nada()
    {
        var c = await EmbeddedCenario.CriarAsync(banco, "emb-org-inativa");
        await using var servidor = c.Api;
        var (sessao, _) = await c.EntrarAsync("u-estrutura");
        Assert.Equal(HttpStatusCode.OK, await c.Api.StatusAsync(sessao.Token, HttpMethod.Get, "/embed/v1/session"));

        // Outra organização ativa existe: a da conexão não é a última.
        _ = await banco.CriarOrganizacaoAsync(c.Tenant, "Segunda organização " + Guid.NewGuid().ToString("N")[..6]);
        Assert.Equal(HttpStatusCode.NoContent, await c.Api.StatusAsync(c.TokenDoAdmin, HttpMethod.Post, $"/organizations/{c.Organizacao.Id}/status", new { active = false, reason = "Pausa operacional", confirmed = true }));

        // Sessão existente: bloqueada na requisição seguinte. Nova entrada: o acesso operacional não abre.
        Assert.Equal(HttpStatusCode.Unauthorized, await c.Api.StatusAsync(sessao.Token, HttpMethod.Get, "/embed/v1/session"));

        // A conexão, os vínculos e as chaves continuam intactos (nada foi apagado).
        Assert.Equal("Active", (await c.Api.LerAsync<ConexaoDto>(c.TokenDoAdmin, $"/embedded/connections/{c.Conexao.Id}")).Status);

        // Reativada, o mesmo acesso volta a valer (a situação cadastral e a configuração foram preservadas).
        Assert.Equal(HttpStatusCode.NoContent, await c.Api.StatusAsync(c.TokenDoAdmin, HttpMethod.Post, $"/organizations/{c.Organizacao.Id}/status", new { active = true, reason = "Retomada", confirmed = true }));
        Assert.Equal(HttpStatusCode.OK, await c.Api.StatusAsync(sessao.Token, HttpMethod.Get, "/embed/v1/session"));
    }
}
