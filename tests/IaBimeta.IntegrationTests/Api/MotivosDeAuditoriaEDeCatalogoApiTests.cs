using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IaBimeta.Audit.Contracts;
using IaBimeta.Audit.Contracts.Commands;
using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.IntegrationTests.Embedded;
using Microsoft.Extensions.DependencyInjection;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// 07.1 B3 (complementação): (a) a consulta de auditoria passa a trazer o motivo SOMENTE como código oficial reconhecido (nunca o texto bruto) e (b) o catálogo oficial de motivos predefinidos é consultável por quem tem autoridade
/// em alguma operação sensível, sem AuditRead. PostgreSQL real, API real (HTTP), dados sintéticos. Não altera a gravação, a outbox nem a entrega da auditoria.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class MotivosDeAuditoriaEDeCatalogoApiTests(PostgresFixture banco)
{
    private sealed record Cena(IaBimeta.Tenancy.Contracts.TenantInfo Tenant, ApiServer Api, UsuarioCriado AdminDoTenant, string TokenDoTenant, UsuarioCriado AdminLocal, string TokenLocal, UsuarioCriado Comum, string TokenComum, UsuarioCriado Alvo);

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var tenant = await banco.RegistrarTenantAsync(prefixo);
        var org = await banco.CriarOrganizacaoAsync(tenant, $"Org {prefixo}");
        var adminTenant = await banco.CriarAdministradorDoTenantAsync(tenant);
        var adminLocal = await banco.CriarUsuarioAsync(tenant, org.Id, Role.OrganizationAdmin);
        var comum = await banco.CriarUsuarioAsync(tenant, org.Id, Role.User);
        var alvo = await banco.CriarUsuarioAsync(tenant, org.Id, Role.Attendant);
        var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        return new Cena(tenant, api, adminTenant, await api.LoginAsync(adminTenant), adminLocal, await api.LoginAsync(adminLocal), comum, await api.LoginAsync(comum), alvo);
    }

    private static async Task<JsonElement> LerAsync(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    private static async Task GravarHistoricoAsync(PostgresFixture banco, Cena c, string operacao, string? motivo)
    {
        await using var escopo = banco.NovoEscopo();
        var escritor = escopo.ServiceProvider.GetRequiredService<IAuditWriter>();
        await escritor.WriteForAuthenticationAsync(c.Tenant.TenantId, c.AdminDoTenant.Id, new AuditEntry(operacao, "user", c.Alvo.Id.ToString(), AuditOutcome.Success, Reason: motivo));
    }

    // ---- Catálogo oficial de motivos

    [Fact]
    public async Task O_catalogo_devolve_exatamente_o_catalogo_oficial_do_backend_com_descricao_para_cada_codigo()
    {
        var c = await MontarAsync("motcat");
        await using var api = c.Api;

        using var resposta = await api.EnviarAsync(c.TokenDoTenant, HttpMethod.Get, "/users/sensitive-reasons");

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Contains("no-store", resposta.Headers.CacheControl?.ToString() ?? string.Empty);
        var corpo = await LerAsync(resposta);
        var operacoes = corpo.GetProperty("operations").EnumerateArray().ToList();
        var oficial = SensitiveOperation.Catalog();
        Assert.Equal(oficial.Count, operacoes.Count);
        foreach (var (tipo, motivos) in oficial)
        {
            var chave = char.ToLowerInvariant(tipo.ToString()[0]) + tipo.ToString()[1..];
            var op = Assert.Single(operacoes, o => o.GetProperty("kind").GetString() == chave);
            var devolvidos = op.GetProperty("reasons").EnumerateArray().Select(r => (r.GetProperty("code").GetString()!, r.GetProperty("description").GetString()!)).ToList();
            Assert.Equal(motivos.Select(m => (m.Code, m.Description)).ToList(), devolvidos);
            Assert.Equal(SensitiveOperation.AllowedCodes(tipo).ToList(), devolvidos.Select(d => d.Item1).ToList()); // mesma fonte que o servidor usa para recusar
            Assert.All(devolvidos, d => Assert.False(string.IsNullOrWhiteSpace(d.Item2)));
        }
    }

    [Fact]
    public async Task O_catalogo_so_traz_metadados_fixos_sem_dados_de_usuario_historico_ou_segredo()
    {
        var c = await MontarAsync("motmeta");
        await using var api = c.Api;

        using var resposta = await api.EnviarAsync(c.TokenDoTenant, HttpMethod.Get, "/users/sensitive-reasons");
        var texto = await resposta.Content.ReadAsStringAsync();

        Assert.DoesNotContain(c.Alvo.Email, texto);
        Assert.DoesNotContain(c.AdminDoTenant.Email, texto);
        Assert.DoesNotContain(c.Tenant.TenantId.Value.ToString(), texto);
        var chaves = JsonDocument.Parse(texto).RootElement.GetProperty("operations").EnumerateArray()
            .SelectMany(o => o.EnumerateObject().Select(p => p.Name).Concat(o.GetProperty("reasons").EnumerateArray().SelectMany(r => r.EnumerateObject().Select(p => p.Name)))).Distinct().Order().ToArray();
        Assert.Equal(new[] { "code", "description", "kind", "reasons" }, chaves);
    }

    [Fact]
    public async Task Administrador_local_consulta_o_catalogo_sem_AuditRead_e_continua_sem_auditoria()
    {
        var c = await MontarAsync("motlocal");
        await using var api = c.Api;

        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(c.TokenLocal, HttpMethod.Get, "/users/sensitive-reasons"));
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(c.TokenLocal, HttpMethod.Get, "/audit-events")); // ter outras permissões administrativas não dá AuditRead
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(c.TokenDoTenant, HttpMethod.Get, "/audit-events"));
    }

    [Fact]
    public async Task O_catalogo_exige_autenticacao_e_autoridade_em_alguma_operacao_sensivel()
    {
        var c = await MontarAsync("motauth");
        await using var api = c.Api;

        Assert.Equal(HttpStatusCode.Unauthorized, await api.StatusAsync(null, HttpMethod.Get, "/users/sensitive-reasons"));
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(c.TokenComum, HttpMethod.Get, "/users/sensitive-reasons")); // perfil Usuário não administra ninguém
    }

    [Fact]
    public async Task Consultar_o_catalogo_nao_autoriza_a_operacao_e_motivo_invalido_ou_de_outra_operacao_segue_recusado()
    {
        var c = await MontarAsync("motrecusa");
        await using var api = c.Api;

        // O administrador local lê o catálogo, mas não desativa quem está fora da sua autoridade (o administrador do tenant).
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(c.TokenLocal, HttpMethod.Get, "/users/sensitive-reasons"));
        using (var fora = await api.EnviarAsync(c.TokenLocal, HttpMethod.Post, $"/users/{c.AdminDoTenant.Id}/deactivate", new { confirmed = true, reason = "saiu-da-empresa" }))
        {
            Assert.True(fora.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, $"esperado 403/404, veio {(int)fora.StatusCode}");
        }

        // O servidor continua recusando motivo inventado ou de outra operação, mesmo para quem tem autoridade.
        using (var inventado = await api.EnviarAsync(c.TokenDoTenant, HttpMethod.Post, $"/users/{c.Alvo.Id}/deactivate", new { confirmed = true, reason = "motivo-inventado" }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, inventado.StatusCode);
        }

        using (var deOutra = await api.EnviarAsync(c.TokenDoTenant, HttpMethod.Post, $"/users/{c.Alvo.Id}/deactivate", new { confirmed = true, reason = "aparelho-perdido" }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, deOutra.StatusCode); // pertence a "sessões"
        }

        using var valido = await api.EnviarAsync(c.TokenDoTenant, HttpMethod.Post, $"/users/{c.Alvo.Id}/deactivate", new { confirmed = true, reason = "saiu-da-empresa" });
        Assert.True(valido.IsSuccessStatusCode);
    }

    [Fact]
    public void Todo_codigo_do_catalogo_tem_descricao_e_a_descricao_de_codigo_desconhecido_e_nula()
    {
        foreach (var (tipo, motivos) in SensitiveOperation.Catalog())
        {
            Assert.Equal(SensitiveOperation.AllowedCodes(tipo).Count, motivos.Count);
            Assert.All(motivos, m => Assert.Equal(m.Description, SensitiveOperation.Describe(m.Code)));
        }

        Assert.Null(SensitiveOperation.Describe("texto qualquer"));
    }

    // ---- Localização de usuário existente para associação (sem descoberta de usuários inacessíveis)

    [Fact]
    public async Task Administrador_de_uma_organizacao_nao_localiza_nem_consulta_usuario_de_outra_organizacao_nem_de_outro_tenant()
    {
        var tenant = await banco.RegistrarTenantAsync("motloc");
        var org1 = await banco.CriarOrganizacaoAsync(tenant, "Org 1 motloc");
        var org2 = await banco.CriarOrganizacaoAsync(tenant, "Org 2 motloc");
        var adminTenant = await banco.CriarAdministradorDoTenantAsync(tenant);
        var adminOrg2 = await banco.CriarUsuarioAsync(tenant, org2.Id, Role.OrganizationAdmin);
        var soNaOrg1 = await banco.CriarUsuarioAsync(tenant, org1.Id, Role.Attendant);
        var outroTenant = await banco.RegistrarTenantAsync("motlocb");
        var orgB = await banco.CriarOrganizacaoAsync(outroTenant, "Org B motloc");
        var deOutroTenant = await banco.CriarUsuarioAsync(outroTenant, orgB.Id, Role.Attendant);
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var tokenOrg2 = await api.LoginAsync(adminOrg2);
        var tokenTenant = await api.LoginAsync(adminTenant);

        // Quem administra só a organização 2 não vê, não busca e não consulta quem só existe na organização 1 (nem o e-mail confirma a existência).
        var busca = await api.LerAsync<JsonElement>(tokenOrg2, $"/users?search={Uri.EscapeDataString(soNaOrg1.Email)}");
        Assert.Equal(0, busca.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, await api.StatusAsync(tokenOrg2, HttpMethod.Get, $"/users/{soNaOrg1.Id}"));
        // Usuário de OUTRO tenant: indistinguível de inexistente, tanto para o administrador local quanto para o do tenant.
        Assert.Equal(HttpStatusCode.NotFound, await api.StatusAsync(tokenOrg2, HttpMethod.Get, $"/users/{deOutroTenant.Id}"));
        Assert.Equal(HttpStatusCode.NotFound, await api.StatusAsync(tokenTenant, HttpMethod.Get, $"/users/{deOutroTenant.Id}"));
        // O administrador do tenant enxerga e pode associar (HF-04 / DE-E07-A03 pelo administrador autorizado em ambas as organizações).
        var visto = await api.LerAsync<JsonElement>(tokenTenant, $"/users?search={Uri.EscapeDataString(soNaOrg1.Email)}");
        Assert.Equal(1, visto.GetProperty("total").GetInt32());
    }

    // ---- Motivo na consulta de auditoria

    [Fact]
    public async Task Motivo_oficial_da_operacao_reconhecido_aparece_como_codigo_e_evento_sem_motivo_aparece_como_None()
    {
        var c = await MontarAsync("motaud");
        await using var api = c.Api;
        using (var desativar = await api.EnviarAsync(c.TokenDoTenant, HttpMethod.Post, $"/users/{c.Alvo.Id}/deactivate", new { confirmed = true, reason = "afastamento" }))
        {
            Assert.True(desativar.IsSuccessStatusCode);
        }

        await EmbeddedTestSupport.EntregarTodaAuditoriaAsync(api);
        var eventos = (await api.LerAsync<JsonElement>(c.TokenDoTenant, "/audit-events?take=200")).EnumerateArray().ToList();

        var confirmacao = Assert.Single(eventos, e => e.GetProperty("operation").GetString() == "identity.user.deactivate.confirmed");
        Assert.Equal("Recognized", confirmacao.GetProperty("reasonStatus").GetString());
        Assert.Equal("afastamento", confirmacao.GetProperty("reasonCode").GetString());
        Assert.Equal("Afastamento temporário", confirmacao.GetProperty("reasonDescription").GetString()); // descrição oficial do servidor (sem catálogo na interface)
        var semMotivo = eventos.First(e => e.GetProperty("operation").GetString() == "identity.login");
        Assert.Equal("None", semMotivo.GetProperty("reasonStatus").GetString());
        Assert.Equal(JsonValueKind.Null, semMotivo.GetProperty("reasonCode").ValueKind);
        Assert.Equal(JsonValueKind.Null, semMotivo.GetProperty("reasonDescription").ValueKind);
        Assert.False(confirmacao.TryGetProperty("reason", out _)); // o campo bruto não existe no contrato
    }

    [Fact]
    public async Task Registro_historico_com_conteudo_sensivel_sintetico_nao_vaza_pela_projecao()
    {
        var c = await MontarAsync("mothist");
        await using var api = c.Api;
        const string segredoA = "SEGREDO-SINTETICO-ibr_ABCDEF0123456789";
        const string segredoB = "senha=Hunter2-sintetica";
        await GravarHistoricoAsync(banco, c, "identity.user.deactivate.confirmed", segredoA); // texto livre histórico numa operação conhecida
        await GravarHistoricoAsync(banco, c, "identity.user.deactivate.confirmed", "aparelho-perdido"); // código oficial, mas de OUTRA operação
        await GravarHistoricoAsync(banco, c, "identity.alguma.operacao.antiga", "saiu-da-empresa"); // operação desconhecida: nada é reconhecido
        await GravarHistoricoAsync(banco, c, "identity.user.admit", segredoB);
        await GravarHistoricoAsync(banco, c, "identity.user.deactivate.confirmed", "Saiu-da-empresa"); // diferença de caixa não é o código oficial

        using var resposta = await api.EnviarAsync(c.TokenDoTenant, HttpMethod.Get, "/audit-events?take=200");
        var texto = await resposta.Content.ReadAsStringAsync();

        Assert.DoesNotContain(segredoA, texto);
        Assert.DoesNotContain("Hunter2", texto);
        Assert.DoesNotContain("aparelho-perdido", texto);
        Assert.DoesNotContain("saiu-da-empresa", texto);
        Assert.DoesNotContain("Saiu-da-empresa", texto);
        var historicos = JsonDocument.Parse(texto).RootElement.EnumerateArray()
            .Where(e => e.GetProperty("operation").GetString() is "identity.user.deactivate.confirmed" or "identity.alguma.operacao.antiga" or "identity.user.admit").ToList();
        Assert.Equal(5, historicos.Count);
        Assert.All(historicos, e =>
        {
            Assert.Equal("Unavailable", e.GetProperty("reasonStatus").GetString());
            Assert.Equal(JsonValueKind.Null, e.GetProperty("reasonCode").ValueKind);
            Assert.Equal(JsonValueKind.Null, e.GetProperty("reasonDescription").ValueKind);
        });
    }

    // Cada operação de confirmação realmente emitida pelo Identity (lista escrita AQUI, independente do mapa de produção) tem o motivo do SEU catálogo reconhecido; o de outra operação não.
    [Theory]
    [InlineData("identity.user.deactivate.confirmed", "Deactivate", "afastamento", "troca-de-acesso")]
    [InlineData("identity.user.role.change.confirmed", "RoleChange", "reorganizacao", "afastamento")]
    [InlineData("identity.user.role.revoke.confirmed", "RoleRevoke", "saiu-da-organizacao", "mudanca-de-funcao")]
    [InlineData("identity.user.permission.set.confirmed", "Permission", "reducao-de-acesso", "afastamento")]
    [InlineData("identity.user.permission.remove.confirmed", "Permission", "necessidade-operacional", "afastamento")]
    [InlineData("identity.user.permission.reset.confirmed", "Permission", "correcao-de-cadastro", "afastamento")]
    [InlineData("identity.user.sessions.revoke.confirmed", "Sessions", "aparelho-perdido", "afastamento")]
    [InlineData("identity.structure-link.remove.confirmed", "LinkRemoval", "mudanca-de-funcao", "afastamento")]
    [InlineData("identity.structure-link.remove-last.confirmed", "LinkRemoval", "reorganizacao", "afastamento")]
    public async Task Toda_operacao_de_confirmacao_emitida_tem_o_motivo_do_seu_catalogo_reconhecido_e_nao_o_de_outra(string operacao, string tipo, string codigoDaOperacao, string codigoDeOutra)
    {
        var c = await MontarAsync("motmapa");
        await using var api = c.Api;
        Assert.Contains(codigoDaOperacao, SensitiveOperation.AllowedCodes(Enum.Parse<SensitiveKind>(tipo))); // a tabela do teste concorda com o catálogo oficial
        Assert.DoesNotContain(codigoDeOutra, SensitiveOperation.AllowedCodes(Enum.Parse<SensitiveKind>(tipo)));
        await GravarHistoricoAsync(banco, c, operacao, codigoDaOperacao);
        await GravarHistoricoAsync(banco, c, operacao, codigoDeOutra);

        var eventos = (await api.LerAsync<JsonElement>(c.TokenDoTenant, $"/audit-events?take=200&operation={operacao}")).EnumerateArray().ToList();

        Assert.Equal(2, eventos.Count);
        var reconhecido = Assert.Single(eventos, e => e.GetProperty("reasonStatus").GetString() == "Recognized");
        Assert.Equal(codigoDaOperacao, reconhecido.GetProperty("reasonCode").GetString());
        Assert.Equal(SensitiveOperation.Describe(codigoDaOperacao), reconhecido.GetProperty("reasonDescription").GetString());
        var outro = Assert.Single(eventos, e => e.GetProperty("reasonStatus").GetString() == "Unavailable");
        Assert.Equal(JsonValueKind.Null, outro.GetProperty("reasonCode").ValueKind);
    }

    [Fact]
    public async Task A_consulta_de_auditoria_segue_exigindo_AuditRead_isola_tenants_e_mantem_filtros_e_limite()
    {
        var a = await MontarAsync("motisoa");
        var b = await MontarAsync("motisob");
        await using var apiA = a.Api;
        await using var apiB = b.Api;
        await GravarHistoricoAsync(banco, a, "identity.user.deactivate.confirmed", "saiu-da-empresa");
        await GravarHistoricoAsync(banco, b, "identity.user.deactivate.confirmed", "afastamento");

        Assert.Equal(HttpStatusCode.Forbidden, await apiA.StatusAsync(a.TokenComum, HttpMethod.Get, "/audit-events"));
        var deA = (await apiA.LerAsync<JsonElement>(a.TokenDoTenant, "/audit-events?take=200&operation=identity.user.deactivate.confirmed")).EnumerateArray().ToList();
        var deB = (await apiB.LerAsync<JsonElement>(b.TokenDoTenant, "/audit-events?take=200&operation=identity.user.deactivate.confirmed")).EnumerateArray().ToList();
        Assert.Single(deA);
        Assert.Equal("saiu-da-empresa", deA[0].GetProperty("reasonCode").GetString());
        Assert.Single(deB);
        Assert.Equal("afastamento", deB[0].GetProperty("reasonCode").GetString()); // o código de um tenant nunca aparece no outro
        Assert.Equal(1, (await apiA.LerAsync<JsonElement>(a.TokenDoTenant, "/audit-events?take=1")).GetArrayLength());
        Assert.All(deA, e => Assert.Equal("identity.user.deactivate.confirmed", e.GetProperty("operation").GetString()));
    }

    [Fact]
    public async Task O_contrato_anterior_continua_presente_e_a_projecao_so_acrescenta_campos()
    {
        var c = await MontarAsync("motcompat");
        await using var api = c.Api;
        await GravarHistoricoAsync(banco, c, "identity.user.deactivate.confirmed", "saiu-da-empresa");

        var evento = (await api.LerAsync<JsonElement>(c.TokenDoTenant, "/audit-events?take=200&operation=identity.user.deactivate.confirmed")).EnumerateArray().Single();
        var chaves = evento.EnumerateObject().Select(p => p.Name).Order().ToArray();

        Assert.Equal(new[] { "actorOrigin", "actorUserId", "id", "occurredAt", "operation", "outcome", "reasonCode", "reasonDescription", "reasonStatus", "resourceId", "resourceType" }, chaves);
    }
}
