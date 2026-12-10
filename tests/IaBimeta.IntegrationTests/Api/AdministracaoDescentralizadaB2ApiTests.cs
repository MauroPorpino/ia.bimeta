using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.IntegrationTests.Conversations;
using IaBimeta.SharedKernel;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// 07.1 B2, pela API REAL (contratos aditivos do plano, §7): a semântica dos campos opcionais da admissão e da concessão de perfil (omitido, nulo, vazio, preenchido, duplicado, inválido), a proteção das rotas LEGADAS (nenhuma rota antiga contorna
/// as regras novas), o primeiro acesso da admissão com vínculos, a autopromoção em cada rota de usuário e a enumeração das rotas de escrita (TC-10 e TC-16).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AdministracaoDescentralizadaB2ApiTests(PostgresFixture banco)
{
    private const string Motivo = "necessidade-operacional";

    private sealed record Cena(CenarioDeConversas C, ApiServer Api, string Admin, Guid OrgA, Guid OrgB, Guid U1, Guid U2, Guid U3);

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await api.LoginAsync(await banco.CriarAdministradorDoTenantAsync(c.Tenant));
        var orgB = (await banco.CriarOrganizacaoAsync(c.Tenant, "Organização B " + prefixo)).Id;
        return new Cena(c, api, admin, c.OrganizacaoId, orgB, await c.CriarUnidadeAsync(c.OrganizacaoId, "Filial 1"), await c.CriarUnidadeAsync(c.OrganizacaoId, "Filial 2"), await c.CriarUnidadeAsync(orgB, "Filial B1"));
    }

    private static string Email() => $"b2api-{Guid.NewGuid():N}"[..16] + "@teste.local";

    private static async Task<long> EscalarAsync(string sql, Guid tenant)
    {
        await using var conexao = new NpgsqlConnection(TestDatabase.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand(sql, conexao);
        comando.Parameters.AddWithValue("t", tenant);
        return Convert.ToInt64(await comando.ExecuteScalarAsync());
    }

    private static async Task<string> FotografiaAsync(Guid tenant)
    {
        var partes = new List<string>();
        foreach (var tabela in new[] { "users", "user_organization_grants", "user_permission_overrides", "user_structure_links", "password_reset_tokens", "audit_outbox" })
        {
            partes.Add($"{tabela}={await EscalarAsync($"SELECT count(*) FROM identity.{tabela} WHERE tenant_id = @t", tenant)}");
        }

        return string.Join(";", partes);
    }

    private static async Task<(HttpStatusCode Status, JsonElement Corpo)> LerRespostaAsync(HttpResponseMessage r)
    {
        using (r)
        {
            var texto = await r.Content.ReadAsStringAsync();
            return (r.StatusCode, texto.Length == 0 ? default : JsonDocument.Parse(texto).RootElement.Clone());
        }
    }

    private static async Task<(HttpStatusCode Status, JsonElement Corpo)> AdmitirAsync(Cena s, string token, Guid org, object corpo) =>
        await LerRespostaAsync(await s.Api.EnviarAsync(token, HttpMethod.Post, $"/organizations/{org}/users/admissions", corpo));

    private static async Task<JsonElement> VinculosDoUsuarioAsync(Cena s, Guid usuario) => await s.Api.LerAsync<JsonElement>(s.Admin, $"/users/{usuario}/structure-links");

    // ------------------------------------------------------------------ Semântica dos vínculos opcionais na admissão

    [Fact]
    public async Task A_semantica_dos_vinculos_opcionais_da_admissao_omitido_nulo_vazio_preenchido_duplicado_e_invalido()
    {
        var s = await MontarAsync("b2api-sem1");
        await using var servidor = s.Api;
        var tenant = s.C.Tenant.TenantId.Value;
        var rota = s.OrgA;
        object Base(string email) => new { email, displayName = "Novo", role = "Attendant" };

        // omitido == nulo == vazio: nenhum vínculo, a organização inteira (comportamento anterior preservado).
        var omitido = await AdmitirAsync(s, s.Admin, rota, new { email = Email(), displayName = "Novo", role = "Attendant" });
        var nulo = await AdmitirAsync(s, s.Admin, rota, new { email = Email(), displayName = "Novo", role = "Attendant", structureLinks = (object?)null });
        var vazio = await AdmitirAsync(s, s.Admin, rota, new { email = Email(), displayName = "Novo", role = "Attendant", structureLinks = Array.Empty<object>() });
        foreach (var r in new[] { omitido, nulo, vazio })
        {
            Assert.Equal(HttpStatusCode.Created, r.Status);
            Assert.Equal(0, (await VinculosDoUsuarioAsync(s, r.Corpo.GetProperty("user").GetProperty("id").GetGuid())).GetArrayLength());
        }

        // preenchido: unidade, setor e os dois; duplicado: um só.
        var setor = await s.C.CriarSetorAsync(s.U1, "Setor 1");
        var cheio = await AdmitirAsync(s, s.Admin, rota, new { email = Email(), displayName = "Novo", role = "Attendant", structureLinks = new object[] { new { businessUnitId = s.U1 }, new { departmentId = setor }, new { businessUnitId = s.U2, departmentId = (Guid?)null } } });
        Assert.Equal(HttpStatusCode.Created, cheio.Status);
        Assert.Equal(3, (await VinculosDoUsuarioAsync(s, cheio.Corpo.GetProperty("user").GetProperty("id").GetGuid())).GetArrayLength());
        var duplicado = await AdmitirAsync(s, s.Admin, rota, new { email = Email(), displayName = "Novo", role = "Attendant", structureLinks = new object[] { new { businessUnitId = s.U1 }, new { businessUnitId = s.U1 } } });
        Assert.Equal(HttpStatusCode.Created, duplicado.Status);
        Assert.Equal(1, (await VinculosDoUsuarioAsync(s, duplicado.Corpo.GetProperty("user").GetProperty("id").GetGuid())).GetArrayLength());

        // inválidos: 400 e NADA gravado.
        var inexistente = Guid.NewGuid();
        var invalidos = new Dictionary<string, object>
        {
            ["elemento nulo"] = new object?[] { null! },
            ["sem unidade nem setor"] = new object[] { new { } },
            ["identificador vazio"] = new object[] { new { businessUnitId = Guid.Empty } },
            ["unidade inexistente"] = new object[] { new { businessUnitId = inexistente } },
            ["unidade de outra organização"] = new object[] { new { businessUnitId = s.U3 } },
            ["setor inexistente"] = new object[] { new { departmentId = inexistente } },
            ["setor de outra unidade"] = new object[] { new { businessUnitId = s.U2, departmentId = setor } },
            ["acima do teto"] = Enumerable.Range(0, AdmissionExtras.MaxItems + 1).Select(_ => (object)new { businessUnitId = Guid.NewGuid() }).ToArray(),
        };
        foreach (var (nome, vinculos) in invalidos)
        {
            var email = Email();
            var antes = await FotografiaAsync(tenant);
            var r = await AdmitirAsync(s, s.Admin, rota, new { email, displayName = "Novo", role = "Attendant", structureLinks = vinculos });
            Assert.True(r.Status == HttpStatusCode.BadRequest, $"{nome}: esperado 400, veio {(int)r.Status}");
            Assert.Equal(antes, await FotografiaAsync(tenant));
        }

        // o mesmo corpo base, válido, é aceito (os 400 acima vêm dos vínculos, não do resto do corpo).
        Assert.Equal(HttpStatusCode.Created, (await AdmitirAsync(s, s.Admin, rota, Base(Email()))).Status);
    }

    [Fact]
    public async Task A_semantica_dos_ajustes_opcionais_da_admissao_confirmacao_motivo_duplicado_conflito_e_escopo()
    {
        var s = await MontarAsync("b2api-sem2");
        await using var servidor = s.Api;
        var tenant = s.C.Tenant.TenantId.Value;
        object Ajuste(string permissao, string efeito, string? motivo = Motivo) => new { permission = permissao, effect = efeito, reason = motivo };

        // omitido == nulo == vazio: nenhum ajuste (e sem confirmação exigida).
        foreach (var corpo in new object[]
        {
            new { email = Email(), displayName = "N", role = "Attendant" },
            new { email = Email(), displayName = "N", role = "Attendant", permissionOverrides = (object?)null },
            new { email = Email(), displayName = "N", role = "Attendant", permissionOverrides = Array.Empty<object>() },
        })
        {
            Assert.Equal(HttpStatusCode.Created, (await AdmitirAsync(s, s.Admin, s.OrgA, corpo)).Status);
        }

        // preenchido: concessão e restrição, com confirmação e motivo; duplicado idêntico vira um só.
        var ok = await AdmitirAsync(s, s.Admin, s.OrgA, new { email = Email(), displayName = "N", role = "Attendant", confirmed = true, permissionOverrides = new object[] { Ajuste("QueueSupervise", "Grant"), Ajuste("ChannelRead", "Deny"), Ajuste("ChannelRead", "Deny") } });
        Assert.Equal(HttpStatusCode.Created, ok.Status);
        var detalhe = await s.Api.LerAsync<JsonElement>(s.Admin, $"/users/{ok.Corpo.GetProperty("user").GetProperty("id").GetGuid()}");
        Assert.Contains(detalhe.GetProperty("permissions").EnumerateArray(), p => p.GetProperty("permission").GetString() == "QueueSupervise" && p.GetProperty("effective").GetBoolean() && !p.GetProperty("inProfile").GetBoolean());
        Assert.Contains(detalhe.GetProperty("permissions").EnumerateArray(), p => p.GetProperty("permission").GetString() == "ChannelRead" && !p.GetProperty("effective").GetBoolean() && p.GetProperty("inProfile").GetBoolean());
        Assert.Equal(2, await EscalarAsync($"SELECT count(*) FROM identity.user_permission_overrides WHERE tenant_id = @t AND user_id = '{ok.Corpo.GetProperty("user").GetProperty("id").GetGuid()}'", tenant));

        // inválidos: 400 e NADA gravado.
        var invalidos = new Dictionary<string, object>
        {
            ["sem confirmação"] = new { email = Email(), displayName = "N", role = "Attendant", permissionOverrides = new object[] { Ajuste("QueueSupervise", "Grant") } },
            ["sem motivo"] = new { email = Email(), displayName = "N", role = "Attendant", confirmed = true, permissionOverrides = new object[] { Ajuste("QueueSupervise", "Grant", null) } },
            ["motivo fora da lista"] = new { email = Email(), displayName = "N", role = "Attendant", confirmed = true, permissionOverrides = new object[] { Ajuste("QueueSupervise", "Grant", "texto livre") } },
            ["permissão inexistente"] = new { email = Email(), displayName = "N", role = "Attendant", confirmed = true, permissionOverrides = new object[] { Ajuste("Inexistente", "Grant") } },
            ["efeito inexistente"] = new { email = Email(), displayName = "N", role = "Attendant", confirmed = true, permissionOverrides = new object[] { Ajuste("QueueSupervise", "Talvez") } },
            ["elemento nulo"] = new { email = Email(), displayName = "N", role = "Attendant", confirmed = true, permissionOverrides = new object?[] { null! } },
            ["efeitos opostos para a mesma permissão"] = new { email = Email(), displayName = "N", role = "Attendant", confirmed = true, permissionOverrides = new object[] { Ajuste("QueueSupervise", "Grant"), Ajuste("QueueSupervise", "Deny") } },
            ["permissão só do tenant na organização"] = new { email = Email(), displayName = "N", role = "Attendant", confirmed = true, permissionOverrides = new object[] { Ajuste("AuditRead", "Grant") } },
        };
        foreach (var (nome, corpo) in invalidos)
        {
            var antes = await FotografiaAsync(tenant);
            var r = await AdmitirAsync(s, s.Admin, s.OrgA, corpo);
            Assert.True(r.Status == HttpStatusCode.BadRequest, $"{nome}: esperado 400, veio {(int)r.Status}");
            Assert.Equal(antes, await FotografiaAsync(tenant));
        }
    }

    // ------------------------------------------------------------------ Semântica dos vínculos opcionais na concessão de perfil

    [Fact]
    public async Task A_semantica_dos_vinculos_opcionais_da_concessao_de_perfil_acrescenta_nao_substitui_e_repetir_e_idempotente()
    {
        var s = await MontarAsync("b2api-sem3");
        await using var servidor = s.Api;
        var tenant = s.C.Tenant.TenantId.Value;
        var usuario = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant);
        var rota = $"/organizations/{s.OrgB}/users/{usuario.Id}/role";

        // omitido == nulo == vazio: só o perfil (sem vínculos).
        foreach (var corpo in new object[] { new { role = "Attendant", reason = "mudanca-de-funcao" }, new { role = "Attendant", reason = "mudanca-de-funcao", structureLinks = (object?)null }, new { role = "Attendant", reason = "mudanca-de-funcao", structureLinks = Array.Empty<object>() } })
        {
            Assert.Equal(HttpStatusCode.NoContent, await s.Api.StatusAsync(s.Admin, HttpMethod.Put, rota, corpo));
        }

        Assert.Equal(0, (await VinculosDoUsuarioAsync(s, usuario.Id)).GetArrayLength());
        Assert.Equal(1, await EscalarAsync($"SELECT count(*) FROM identity.user_organization_grants WHERE tenant_id = @t AND user_id = '{usuario.Id}' AND organization_id = '{s.OrgB}'", tenant));

        // preenchido: acrescenta; repetir é idempotente (nenhum vínculo a mais); um segundo envio com outro vínculo ACRESCENTA (os existentes ficam).
        Assert.Equal(HttpStatusCode.NoContent, await s.Api.StatusAsync(s.Admin, HttpMethod.Put, rota, new { role = "Attendant", reason = "mudanca-de-funcao", structureLinks = new object[] { new { businessUnitId = s.U3 } } }));
        Assert.Equal(HttpStatusCode.NoContent, await s.Api.StatusAsync(s.Admin, HttpMethod.Put, rota, new { role = "Attendant", reason = "mudanca-de-funcao", structureLinks = new object[] { new { businessUnitId = s.U3 }, new { businessUnitId = s.U3 } } }));
        Assert.Equal(1, (await VinculosDoUsuarioAsync(s, usuario.Id)).GetArrayLength());
        var u3b = await s.C.CriarUnidadeAsync(s.OrgB, "Filial B2");
        Assert.Equal(HttpStatusCode.NoContent, await s.Api.StatusAsync(s.Admin, HttpMethod.Put, rota, new { role = "Attendant", reason = "mudanca-de-funcao", structureLinks = new object[] { new { businessUnitId = u3b } } }));
        Assert.Equal(2, (await VinculosDoUsuarioAsync(s, usuario.Id)).GetArrayLength());

        // inválidos: 400 e nada muda (unidade de outra organização, elemento nulo, vazio de unidade e setor).
        foreach (var vinculos in new object[] { new[] { new { businessUnitId = s.U1 } }, new object?[] { null! }, new object[] { new { } } })
        {
            var antes = await FotografiaAsync(tenant);
            Assert.Equal(HttpStatusCode.BadRequest, await s.Api.StatusAsync(s.Admin, HttpMethod.Put, rota, new { role = "Attendant", reason = "mudanca-de-funcao", structureLinks = vinculos }));
            Assert.Equal(antes, await FotografiaAsync(tenant));
        }
    }

    // ------------------------------------------------------------------ Proteção da API legada (nenhuma rota antiga contorna as regras novas)

    [Fact]
    public async Task As_rotas_legadas_que_criam_ou_concedem_acesso_nao_contornam_a_limitacao_do_restrito_e_nada_fica_gravado()
    {
        var s = await MontarAsync("b2api-legado");
        await using var servidor = s.Api;
        var tenant = s.C.Tenant.TenantId.Value;
        var restrito = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.OrganizationAdmin);
        using (var vincular = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/users/{restrito.Id}/structure-links", new { organizationId = s.OrgA, businessUnitId = s.U1 })) { Assert.Equal(HttpStatusCode.OK, vincular.StatusCode); }
        var token = await s.Api.LoginAsync(restrito);
        var outro = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgB, Role.Attendant); // existente, só da organização B
        var doTenantInteiro = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant); // existente em A, sem vínculos: organização inteira

        var antes = await FotografiaAsync(tenant);
        var emailLegado = Email();

        // 1) Cadastro LEGADO com senha (POST /organizations/{org}/users): o restrito não cria (a mesma regra da admissão).
        Assert.Equal(HttpStatusCode.Forbidden, await s.Api.StatusAsync(token, HttpMethod.Post, $"/organizations/{s.OrgA}/users", new { email = emailLegado, displayName = "Legado", password = PostgresFixture.PasswordPadrao, role = "Attendant" }));
        // 2) Admissão sem vínculos (o corpo antigo): negada.
        Assert.Equal(HttpStatusCode.Forbidden, await s.Api.StatusAsync(token, HttpMethod.Post, $"/organizations/{s.OrgA}/users/admissions", new { email = Email(), displayName = "Legado", role = "Attendant" }));
        // 3) PUT role LEGADO (sem vínculos) sobre quem tem a organização inteira: negado (daria mais do que ele alcança).
        Assert.Equal(HttpStatusCode.Forbidden, await s.Api.StatusAsync(token, HttpMethod.Put, $"/organizations/{s.OrgA}/users/{doTenantInteiro.Id}/role", new { role = "Attendant", confirmed = true, reason = "mudanca-de-funcao" }));
        // 4) PUT role em A para quem só existe em B, sem vínculos (cria concessão com a organização inteira): negado (e 404/403 por visibilidade, nunca 204).
        Assert.NotEqual(HttpStatusCode.NoContent, await s.Api.StatusAsync(token, HttpMethod.Put, $"/organizations/{s.OrgA}/users/{outro.Id}/role", new { role = "Attendant", confirmed = true, reason = "mudanca-de-funcao" }));
        // 5) Ajustes individuais e vínculos: as regras de alcance já existentes continuam valendo (sobre quem tem a organização inteira).
        Assert.Equal(HttpStatusCode.Forbidden, await s.Api.StatusAsync(token, HttpMethod.Put, $"/users/{doTenantInteiro.Id}/permissions", new { organizationId = s.OrgA, permission = "QueueRead", effect = "Deny", confirmed = true, reason = Motivo }));
        // 6) Revogar o perfil de quem tem a organização inteira: negado (B2); redefinir senha e revogar sessões idem (R5).
        Assert.Equal(HttpStatusCode.Forbidden, await s.Api.StatusAsync(token, HttpMethod.Delete, $"/organizations/{s.OrgA}/users/{doTenantInteiro.Id}/role?confirmed=true&reason=reorganizacao"));
        Assert.Equal(HttpStatusCode.Forbidden, await s.Api.StatusAsync(token, HttpMethod.Post, $"/organizations/{s.OrgA}/users/{doTenantInteiro.Id}/password-reset"));
        Assert.Equal(HttpStatusCode.Forbidden, await s.Api.StatusAsync(token, HttpMethod.Post, $"/organizations/{s.OrgA}/users/{doTenantInteiro.Id}/sessions/revoke", new { confirmed = true }));
        // 7) E071-06-01: o contorno em DUAS rotas (acrescentar o vínculo da própria unidade a quem tem a organização inteira, avulso ou junto do PUT role) é negado: a abrangência ANTERIOR do alvo conta; a operação global que ele habilitaria segue negada.
        Assert.Equal(HttpStatusCode.Forbidden, await s.Api.StatusAsync(token, HttpMethod.Post, $"/users/{doTenantInteiro.Id}/structure-links", new { organizationId = s.OrgA, businessUnitId = s.U1 }));
        Assert.Equal(HttpStatusCode.Forbidden, await s.Api.StatusAsync(token, HttpMethod.Put, $"/organizations/{s.OrgA}/users/{doTenantInteiro.Id}/role", new { role = "Attendant", confirmed = true, reason = "mudanca-de-funcao", structureLinks = new object[] { new { businessUnitId = s.U1 } } }));
        Assert.Equal(HttpStatusCode.Forbidden, await s.Api.StatusAsync(token, HttpMethod.Post, $"/organizations/{s.OrgA}/users/{doTenantInteiro.Id}/password-reset"));

        Assert.Equal(antes, await FotografiaAsync(tenant));
        Assert.Equal(0, await EscalarAsync($"SELECT count(*) FROM identity.users WHERE tenant_id = @t AND email = '{emailLegado}'", tenant));

        // Controle: a rota legada de cadastro com senha continua funcionando para quem tem a organização inteira, e o restrito consegue o equivalente PELA rota nova (com vínculos dentro).
        Assert.Equal(HttpStatusCode.Created, await s.Api.StatusAsync(s.Admin, HttpMethod.Post, $"/organizations/{s.OrgA}/users", new { email = emailLegado, displayName = "Legado", password = PostgresFixture.PasswordPadrao, role = "Attendant" }));
        Assert.Equal(HttpStatusCode.Created, await s.Api.StatusAsync(token, HttpMethod.Post, $"/organizations/{s.OrgA}/users/admissions", new { email = Email(), displayName = "Novo", role = "Attendant", structureLinks = new object[] { new { businessUnitId = s.U1 } } }));
    }

    // ------------------------------------------------------------------ Primeiro acesso / tokens sob a nova transação

    [Fact]
    public async Task O_primeiro_acesso_da_admissao_com_vinculos_o_token_funciona_uma_vez_o_novo_usuario_ja_nasce_restrito_e_nada_do_token_vai_para_a_auditoria()
    {
        var s = await MontarAsync("b2api-pa");
        await using var servidor = s.Api;
        var tenant = s.C.Tenant.TenantId.Value;
        var email = Email();

        using var resposta = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/organizations/{s.OrgA}/users/admissions", new { email, displayName = "Novo", role = "Attendant", structureLinks = new object[] { new { businessUnitId = s.U1 } } });
        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        Assert.Contains("no-store", resposta.Headers.CacheControl?.ToString() ?? string.Empty);
        var corpo = await resposta.Content.ReadFromJsonAsync<JsonElement>();
        var token = corpo.GetProperty("token").GetString()!;
        var id = corpo.GetProperty("user").GetProperty("id").GetGuid();
        Assert.Equal("Pending", corpo.GetProperty("user").GetProperty("status").GetString());

        // A vaga está reservada pelo token; o token nunca aparece na outbox de auditoria nem nos vínculos.
        var uso = await s.Api.LerAsync<JsonElement>(s.Admin, "/users/usage");
        Assert.True(uso.GetProperty("pending").GetInt32() >= 1);
        Assert.Equal(0, await EscalarAsync($"SELECT count(*) FROM identity.audit_outbox WHERE tenant_id = @t AND concat(operation, resource_type, coalesce(resource_id, ''), coalesce(reason, ''), coalesce(last_error, '')) LIKE '%{token}%'", tenant));

        // Reemitir invalida o anterior; o novo funciona UMA vez.
        using var reemitido = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/users/{id}/first-access");
        Assert.Equal(HttpStatusCode.OK, reemitido.StatusCode);
        var novoToken = (await reemitido.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
        Assert.NotEqual(token, novoToken);
        using (var velho = await s.Api.Client.PostAsJsonAsync("/auth/password-reset/redeem", new { tenant = s.C.Tenant.Slug, email, token, newPassword = PostgresFixture.PasswordPadrao })) { Assert.Equal(HttpStatusCode.BadRequest, velho.StatusCode); }
        using (var novo = await s.Api.Client.PostAsJsonAsync("/auth/password-reset/redeem", new { tenant = s.C.Tenant.Slug, email, token = novoToken, newPassword = PostgresFixture.PasswordPadrao })) { Assert.Equal(HttpStatusCode.NoContent, novo.StatusCode); }
        using (var reuso = await s.Api.Client.PostAsJsonAsync("/auth/password-reset/redeem", new { tenant = s.C.Tenant.Slug, email, token = novoToken, newPassword = PostgresFixture.PasswordPadrao })) { Assert.Equal(HttpStatusCode.BadRequest, reuso.StatusCode); }

        // Desde o primeiro login o usuário já está restrito à unidade (sem nenhuma janela de organização inteira).
        var login = await s.Api.LoginAsync(new UsuarioCriado(id, email, PostgresFixture.PasswordPadrao, s.C.Tenant.Slug));
        var eu = await s.Api.LerAsync<JsonElement>(login, "/auth/me");
        Assert.Contains(eu.GetProperty("restrictedOrganizationIds").EnumerateArray(), o => o.GetGuid() == s.OrgA);
    }

    [Fact]
    public async Task O_token_de_uma_admissao_cancelada_ou_com_o_token_cancelado_nao_abre_o_acesso_e_a_vaga_e_liberada()
    {
        var s = await MontarAsync("b2api-pc");
        await using var servidor = s.Api;
        var email = Email();
        var admitido = await AdmitirAsync(s, s.Admin, s.OrgA, new { email, displayName = "Novo", role = "Attendant", structureLinks = new object[] { new { businessUnitId = s.U1 } } });
        var id = admitido.Corpo.GetProperty("user").GetProperty("id").GetGuid();
        var token = admitido.Corpo.GetProperty("token").GetString()!;
        var antes = (await s.Api.LerAsync<JsonElement>(s.Admin, "/users/usage")).GetProperty("seatsUsed").GetInt32();

        Assert.Equal(HttpStatusCode.NoContent, await s.Api.StatusAsync(s.Admin, HttpMethod.Post, $"/users/{id}/admission/cancel"));

        using (var usado = await s.Api.Client.PostAsJsonAsync("/auth/password-reset/redeem", new { tenant = s.C.Tenant.Slug, email, token, newPassword = PostgresFixture.PasswordPadrao })) { Assert.Equal(HttpStatusCode.BadRequest, usado.StatusCode); }
        Assert.Equal(antes - 1, (await s.Api.LerAsync<JsonElement>(s.Admin, "/users/usage")).GetProperty("seatsUsed").GetInt32());
        Assert.Equal(1, (await VinculosDoUsuarioAsync(s, id)).GetArrayLength()); // o cancelamento da admissão mantém o histórico (o vínculo fica; o usuário é cancelado)
    }

    // ------------------------------------------------------------------ TC-10 e TC-16: autopromoção em cada rota e enumeração das rotas de escrita

    private static readonly string[] RotasDeEscritaDeUsuario =
    {
        "DELETE /organizations/{organizationId}/users/{userId}/role",
        "POST /organizations/{organizationId}/users",
        "POST /organizations/{organizationId}/users/{userId}/password-reset",
        "POST /organizations/{organizationId}/users/{userId}/sessions/revoke",
        "POST /organizations/{organizationId}/users/admissions",
        "POST /organizations/{organizationId}/users/associations", // DE-E07-A04: associação por e-mail completo (autopromoção e autoridade provadas em AssociacaoDescentralizadaApiTests)
        "POST /organizations/{organizationId}/users/lookup", // DE-E07-A04: só LÊ (POST para o e-mail não ir à URL); limite, autoridade e resposta mínima provados em AssociacaoDescentralizadaApiTests
        "PUT /organizations/{organizationId}/users/{userId}/role",
        "DELETE /users/{userId}/permissions",
        "DELETE /users/{userId}/structure-links/{linkId}",
        "DELETE /users/{userId}/tokens",
        "POST /users/{userId}/admission/cancel",
        "POST /users/{userId}/admission/readmit",
        "POST /users/{userId}/deactivate",
        "POST /users/{userId}/first-access",
        "POST /users/{userId}/permissions/reset",
        "POST /users/{userId}/reactivate",
        "POST /users/{userId}/structure-links",
        "PUT /users/{userId}",
        "PUT /users/{userId}/permissions",
    };

    private static string Normalizar(string rota) => System.Text.RegularExpressions.Regex.Replace(rota, @"\{(\w+):guid\}", "{$1}");

    [Fact]
    public async Task TC16_as_rotas_de_escrita_de_usuario_sao_exatamente_as_conhecidas_e_a_lista_nao_e_vazia()
    {
        var s = await MontarAsync("b2api-tc16");
        await using var servidor = s.Api;

        var atuais = s.Api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .SelectMany(e => (e.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()?.HttpMethods ?? Array.Empty<string>()).Select(m => (Metodo: m, Padrao: Normalizar("/" + e.RoutePattern.RawText!.TrimStart('/')))))
            .Where(x => x.Metodo != "GET" && x.Metodo != "HEAD" && x.Metodo != "OPTIONS")
            .Where(x => x.Padrao.StartsWith("/users/", StringComparison.Ordinal) || System.Text.RegularExpressions.Regex.IsMatch(x.Padrao, @"^/organizations/\{organizationId\}/users(/|$)"))
            .Select(x => $"{x.Metodo} {x.Padrao.TrimEnd('/')}")
            .Distinct()
            .OrderBy(x => x, StringComparer.Ordinal)
            .ToList();

        Assert.NotEmpty(atuais);
        Assert.Equal(RotasDeEscritaDeUsuario.OrderBy(x => x, StringComparer.Ordinal).ToList(), atuais); // rota nova de escrita sem entrar nesta lista (e nos testes de autopromoção e de autoridade) falha aqui
    }

    [Fact]
    public async Task TC10_ninguem_se_administra_a_si_mesmo_em_nenhuma_das_rotas_de_escrita_de_usuario()
    {
        var s = await MontarAsync("b2api-tc10");
        await using var servidor = s.Api;
        var tenant = s.C.Tenant.TenantId.Value;
        // O ator é um administrador de organização RESTRITO (o caso que mais importa: não pode se ampliar), com vínculo próprio e perfil de administrador.
        var ator = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.OrganizationAdmin);
        using (var vincular = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/users/{ator.Id}/structure-links", new { organizationId = s.OrgA, businessUnitId = s.U1 })) { Assert.Equal(HttpStatusCode.OK, vincular.StatusCode); }
        var token = await s.Api.LoginAsync(ator);
        var proprio = (await s.Api.LerAsync<JsonElement>(s.Admin, $"/users/{ator.Id}/structure-links")).EnumerateArray().Single().GetProperty("id").GetGuid();
        var o = s.OrgA;
        var eu = ator.Id;

        var chamadas = new (HttpMethod Metodo, string Rota, object? Corpo)[]
        {
            (HttpMethod.Put, $"/users/{eu}", new { email = Email(), displayName = "Eu" }),
            (HttpMethod.Post, $"/users/{eu}/deactivate", new { confirmed = true, reason = "outro" }),
            (HttpMethod.Post, $"/users/{eu}/reactivate", null),
            (HttpMethod.Post, $"/users/{eu}/first-access", null),
            (HttpMethod.Delete, $"/users/{eu}/tokens", null),
            (HttpMethod.Post, $"/users/{eu}/admission/cancel", null),
            (HttpMethod.Post, $"/users/{eu}/admission/readmit", null),
            (HttpMethod.Put, $"/users/{eu}/permissions", new { organizationId = o, permission = "QueueRead", effect = "Deny", confirmed = true, reason = Motivo }),
            (HttpMethod.Delete, $"/users/{eu}/permissions?permission=QueueRead&organizationId={o}&confirmed=true&reason={Motivo}", null),
            (HttpMethod.Post, $"/users/{eu}/permissions/reset", new { allScopes = true, confirmed = true, reason = Motivo }),
            (HttpMethod.Post, $"/users/{eu}/structure-links", new { organizationId = o, businessUnitId = s.U2 }),
            (HttpMethod.Delete, $"/users/{eu}/structure-links/{proprio}?confirmed=true&reason=reorganizacao", null),
            (HttpMethod.Post, $"/organizations/{o}/users/{eu}/password-reset", null),
            (HttpMethod.Post, $"/organizations/{o}/users/{eu}/sessions/revoke", new { confirmed = true }),
            (HttpMethod.Put, $"/organizations/{o}/users/{eu}/role", new { role = "OrganizationAdmin", confirmed = true, reason = "mudanca-de-funcao", structureLinks = new object[] { new { businessUnitId = s.U1 } } }),
            (HttpMethod.Delete, $"/organizations/{o}/users/{eu}/role?confirmed=true&reason=reorganizacao", null),
        };

        var antes = await FotografiaAsync(tenant);
        foreach (var (metodo, rota, corpo) in chamadas)
        {
            Assert.True(HttpStatusCode.Forbidden == await s.Api.StatusAsync(token, metodo, rota, corpo), $"{metodo} {rota} deveria negar a autopromoção (403)");
        }

        Assert.Equal(antes, await FotografiaAsync(tenant)); // nada mudou (as negações são diretas na trilha, não na outbox)
        // As rotas de criação (admissão e cadastro legado) e as por e-mail (localização e associação, DE-E07-A04) não têm "alvo" por identificador: nunca produzem o próprio usuário por id. Cobertas por TC-02, pelo teste das rotas legadas e, a autopromoção por e-mail, em AssociacaoDescentralizadaApiTests.
        Assert.Equal(RotasDeEscritaDeUsuario.Length, chamadas.Length + 4);
    }
}
