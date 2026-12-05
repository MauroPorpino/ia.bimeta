using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IaBimeta.IntegrationTests.Channels;
using IaBimeta.IntegrationTests.Conversations;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// P1 da 10ª auditoria (Etapa 06): o país é normalizado (trim + maiúsculas) ANTES da verificação de unicidade do CNPJ. Com " BR " o CNPJ formatado não pode escapar da duplicidade, e o cadastro legítimo continua aceito.
/// API real, PostgreSQL real.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class PaisNormalizadoNaUnicidadeDoCnpjTests(PostgresFixture banco)
{
    private const string Cnpj = "11222333000181";
    private const string CnpjFormatado = "11.222.333/0001-81";
    private const string CnpjOutro = "11444777000161";

    private static string Sufixo() => Guid.NewGuid().ToString("N")[..8];

    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    private async Task<(ApiServer Api, string Admin)> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await banco.CriarAdministradorDoTenantAsync(c.Tenant);
        return (api, await api.LoginAsync(admin));
    }

    private static async Task<Guid> CriarAsync(ApiServer api, string token, string? cnpj, string? pais)
    {
        using var r = await api.EnviarAsync(token, HttpMethod.Post, "/organizations", new { name = "Org " + Sufixo(), taxId = cnpj, country = pais });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await CorpoAsync(r)).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Criar_com_pais_com_espacos_e_cnpj_formatado_de_outra_organizacao_e_recusado_com_409()
    {
        var (api, admin) = await MontarAsync("pais-criar");
        await using var servidor = api;
        await CriarAsync(api, admin, Cnpj, null);

        using var duplicada = await api.EnviarAsync(admin, HttpMethod.Post, "/organizations", new { name = "Duplicada", taxId = CnpjFormatado, country = " BR " });
        Assert.Equal(HttpStatusCode.Conflict, duplicada.StatusCode);
        Assert.Equal("TaxIdAlreadyRegistered", (await CorpoAsync(duplicada)).GetProperty("code").GetString());

        using var lista = await api.EnviarAsync(admin, HttpMethod.Get, "/organizations");
        Assert.DoesNotContain((await CorpoAsync(lista)).EnumerateArray(), o => o.GetProperty("name").GetString() == "Duplicada");
    }

    [Fact]
    public async Task Editar_com_pais_com_espacos_e_cnpj_formatado_de_outra_organizacao_e_recusado_com_409_sem_alterar_os_dados()
    {
        var (api, admin) = await MontarAsync("pais-editar");
        await using var servidor = api;
        await CriarAsync(api, admin, Cnpj, null);
        var segunda = await CriarAsync(api, admin, CnpjOutro, null);

        using var recusada = await api.EnviarAsync(admin, HttpMethod.Put, $"/organizations/{segunda}", new { name = "Renomeada", taxId = CnpjFormatado, country = " BR " });
        Assert.Equal(HttpStatusCode.Conflict, recusada.StatusCode);
        Assert.Equal("TaxIdAlreadyRegistered", (await CorpoAsync(recusada)).GetProperty("code").GetString());

        using var depois = await api.EnviarAsync(admin, HttpMethod.Get, $"/organizations/{segunda}");
        var corpo = await CorpoAsync(depois);
        Assert.Equal(CnpjOutro, corpo.GetProperty("taxId").GetString());
        Assert.NotEqual("Renomeada", corpo.GetProperty("name").GetString());
        Assert.Equal("BR", corpo.GetProperty("country").GetString());
    }

    [Fact]
    public async Task Pais_com_espacos_e_minusculas_continua_aceito_em_cadastro_legitimo_e_e_gravado_normalizado()
    {
        var (api, admin) = await MontarAsync("pais-legitimo");
        await using var servidor = api;

        var id = await CriarAsync(api, admin, CnpjFormatado, " br ");
        using (var lida = await api.EnviarAsync(admin, HttpMethod.Get, $"/organizations/{id}"))
        {
            var corpo = await CorpoAsync(lida);
            Assert.Equal("BR", corpo.GetProperty("country").GetString());
            Assert.Equal(Cnpj, corpo.GetProperty("taxId").GetString());
        }

        using var edita = await api.EnviarAsync(admin, HttpMethod.Put, $"/organizations/{id}", new { name = "Editada", taxId = CnpjOutro, country = " BR " });
        Assert.Equal(HttpStatusCode.OK, edita.StatusCode);
        Assert.Equal("BR", (await CorpoAsync(edita)).GetProperty("country").GetString());

        using var invalido = await api.EnviarAsync(admin, HttpMethod.Put, $"/organizations/{id}", new { name = "Editada", taxId = CnpjOutro, country = "BRA" });
        Assert.Equal(HttpStatusCode.BadRequest, invalido.StatusCode);
    }
}
