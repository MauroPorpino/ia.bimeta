using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.IntegrationTests.Conversations;
using IaBimeta.IntegrationTests.Embedded;
using IaBimeta.Tenancy.Application;
using Microsoft.Extensions.DependencyInjection;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// DE-E07-A04 (08/12/2026): um administrador autorizado a conceder acesso na organização de destino localiza uma pessoa existente do tenant pelo E-MAIL COMPLETO e a associa, sem ampliar a visibilidade ordinária de usuários. PostgreSQL real, API real (HTTP), dados sintéticos.
/// A localização não é autorização: a associação exige de novo, no backend e sob a trava, todas as verificações da concessão existente.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AssociacaoDescentralizadaApiTests(PostgresFixture banco)
{
    private sealed record Cena(
        IaBimeta.Tenancy.Contracts.TenantInfo Tenant,
        OrganizationView Origem,
        OrganizationView Destino,
        ApiServer Api,
        UsuarioCriado AdminTenant,
        string TokenTenant,
        UsuarioCriado AdminDestino,
        string TokenDestino,
        UsuarioCriado Pessoa);

    private async Task<Cena> MontarAsync(string prefixo, int? limite = null, Action<Dictionary<string, string?>>? configurar = null)
    {
        var tenant = await banco.RegistrarTenantAsync(prefixo);
        if (limite is not null)
        {
            await using var escopo = banco.NovoEscopo();
            await escopo.ServiceProvider.GetRequiredService<TenantUserPolicyService>().SetAsync(tenant.Slug, limite, true);
        }

        var origem = await banco.CriarOrganizacaoAsync(tenant, $"Origem {prefixo}");
        var destino = await banco.CriarOrganizacaoAsync(tenant, $"Destino {prefixo}");
        var adminTenant = await banco.CriarAdministradorDoTenantAsync(tenant);
        var adminDestino = await banco.CriarUsuarioAsync(tenant, destino.Id, Role.OrganizationAdmin);
        var pessoa = await banco.CriarUsuarioAsync(tenant, origem.Id, Role.Attendant);
        var configuracao = ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false);
        configurar?.Invoke(configuracao);
        var api = await ApiServer.StartAsync("Development", configuracao);
        return new Cena(tenant, origem, destino, api, adminTenant, await api.LoginAsync(adminTenant), adminDestino, await api.LoginAsync(adminDestino), pessoa);
    }

    private static string Lookup(Cena c) => $"/organizations/{c.Destino.Id}/users/lookup";

    private static string Associar(Cena c) => $"/organizations/{c.Destino.Id}/users/associations";

    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    /// <summary>E071-18-01: a associação apresenta a REFERÊNCIA da identidade confirmada na localização (o e-mail não vai no corpo). Faz a localização como o próprio responsável; sem referência (pessoa não elegível), manda uma referência vazia.</summary>
    private static async Task<object> Corpo(Cena c, string token, string email, string role = "Attendant", string reason = "reorganizacao", bool confirmed = true, object? vinculos = null)
    {
        var reference = await ReferenciaAsync(c, token, email);
        return vinculos is null ? new { reference, role, confirmed, reason } : new { reference, role, confirmed, reason, structureLinks = vinculos };
    }

    private static async Task<string?> ReferenciaAsync(Cena c, string token, string email)
    {
        using var r = await c.Api.EnviarAsync(token, HttpMethod.Post, Lookup(c), new { email });
        if (r.StatusCode != HttpStatusCode.OK)
        {
            return null;
        }

        var corpo = await CorpoAsync(r);
        return corpo.TryGetProperty("reference", out var v) && v.ValueKind == JsonValueKind.String ? v.GetString() : null;
    }

    private static async Task<List<Guid?>> GrantsDaPessoaAsync(Cena c, Guid userId)
    {
        var d = await c.Api.LerAsync<JsonElement>(c.TokenTenant, $"/users/{userId}");
        return d.GetProperty("grants").EnumerateArray().Select(g => g.GetProperty("organizationId").ValueKind == JsonValueKind.Null ? (Guid?)null : g.GetProperty("organizationId").GetGuid()).ToList();
    }

    private static async Task<int> SeatsAsync(Cena c) => (await c.Api.LerAsync<JsonElement>(c.TokenTenant, "/users/usage")).GetProperty("seatsUsed").GetInt32();

    // ---- Localização: limites e privacidade

    [Fact]
    public async Task Administrador_so_do_destino_localiza_pela_resposta_minima_sem_ampliar_a_visibilidade_ordinaria()
    {
        var c = await MontarAsync("a4loc");
        await using var api = c.Api;

        using var resposta = await api.EnviarAsync(c.TokenDestino, HttpMethod.Post, Lookup(c), new { email = c.Pessoa.Email });
        var corpo = await CorpoAsync(resposta);

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Contains("no-store", resposta.Headers.CacheControl?.ToString() ?? string.Empty);
        Assert.Equal("Eligible", corpo.GetProperty("outcome").GetString());
        Assert.Equal(new[] { "displayName", "outcome", "reference" }, corpo.EnumerateObject().Select(p => p.Name).Order().ToArray()); // nada de id, organizações, perfis, vínculos, situação (a referência é opaca e assinada)
        var texto = corpo.GetRawText();
        Assert.DoesNotContain(c.Origem.Id.ToString(), texto);
        Assert.DoesNotContain(c.Pessoa.Id.ToString(), texto);
        // A consulta ordinária continua exatamente como era: a pessoa não é visível ao administrador do destino.
        var busca = await api.LerAsync<JsonElement>(c.TokenDestino, $"/users?search={Uri.EscapeDataString(c.Pessoa.Email)}");
        Assert.Equal(0, busca.GetProperty("total").GetInt32());
        Assert.Equal(HttpStatusCode.NotFound, await api.StatusAsync(c.TokenDestino, HttpMethod.Get, $"/users/{c.Pessoa.Id}"));
    }

    [Fact]
    public async Task Somente_o_e_mail_completo_localiza_prefixo_parcial_e_outro_tenant_nao_e_pessoa_encontrada()
    {
        var c = await MontarAsync("a4comp");
        await using var api = c.Api;
        var outro = await banco.RegistrarTenantAsync("a4compb");
        var orgB = await banco.CriarOrganizacaoAsync(outro, "Org B a4comp");
        var deOutroTenant = await banco.CriarUsuarioAsync(outro, orgB.Id, Role.Attendant);

        async Task<string?> Resultado(string email)
        {
            using var r = await api.EnviarAsync(c.TokenDestino, HttpMethod.Post, Lookup(c), new { email });
            return r.StatusCode == HttpStatusCode.OK ? (await CorpoAsync(r)).GetProperty("outcome").GetString() : ((int)r.StatusCode).ToString();
        }

        // Entrada que não é um e-mail COMPLETO é recusada (400) antes de qualquer consulta: não há pesquisa parcial nem por prefixo.
        Assert.Equal("400", await Resultado(c.Pessoa.Email[..8])); // prefixo
        Assert.Equal("400", await Resultado(c.Pessoa.Email.Split('@')[0])); // sem o domínio
        Assert.Equal("400", await Resultado("@" + c.Pessoa.Email.Split('@')[1])); // só o domínio
        Assert.Equal("NotFound", await Resultado(c.Pessoa.Email.Replace("@", "x@"))); // um e-mail completo diferente do real não é "parecido"
        Assert.Equal("NotFound", await Resultado(deOutroTenant.Email)); // pessoa de OUTRO tenant: indistinguível de inexistente
        Assert.Equal("NotFound", await Resultado($"naoexiste{Guid.NewGuid():N}@teste.local"));
        Assert.Equal("Eligible", await Resultado($"  {c.Pessoa.Email.ToUpperInvariant()}  ")); // normalização oficial (caixa e espaços)
        Assert.Equal("400", await Resultado("   "));
        Assert.Equal("400", await Resultado("sem-arroba"));
    }

    [Fact]
    public async Task Localizar_exige_sessao_e_autoridade_de_gerir_usuarios_na_organizacao_de_destino()
    {
        var c = await MontarAsync("a4auth");
        await using var api = c.Api;
        var comum = await banco.CriarUsuarioAsync(c.Tenant, c.Destino.Id, Role.User);
        var gestorDaOrigem = await banco.CriarUsuarioAsync(c.Tenant, c.Origem.Id, Role.OrganizationAdmin);

        Assert.Equal(HttpStatusCode.Unauthorized, await api.StatusAsync(null, HttpMethod.Post, Lookup(c), new { email = c.Pessoa.Email }));
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(await api.LoginAsync(comum), HttpMethod.Post, Lookup(c), new { email = c.Pessoa.Email }));
        // Administrar a ORIGEM não dá autoridade no destino, e organização que a pessoa nem enxerga responde como inexistente (404), sem consultar ninguém.
        Assert.Equal(HttpStatusCode.NotFound, await api.StatusAsync(await api.LoginAsync(gestorDaOrigem), HttpMethod.Post, Lookup(c), new { email = c.Pessoa.Email }));
        Assert.Equal(HttpStatusCode.NotFound, await api.StatusAsync(c.TokenDestino, HttpMethod.Post, $"/organizations/{c.Origem.Id}/users/lookup", new { email = c.Pessoa.Email }));
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(c.TokenTenant, HttpMethod.Post, Lookup(c), new { email = c.Pessoa.Email }));
    }

    [Fact]
    public async Task Pessoa_nao_ativa_ou_que_ja_tem_acesso_ou_o_proprio_responsavel_nao_sao_elegiveis_e_nada_muda()
    {
        var c = await MontarAsync("a4sit");
        await using var api = c.Api;
        var jaNoDestino = await banco.CriarUsuarioAsync(c.Tenant, c.Destino.Id, Role.User);
        var inativo = await banco.CriarUsuarioAsync(c.Tenant, c.Origem.Id, Role.Attendant);
        Assert.True((await api.EnviarAsync(c.TokenTenant, HttpMethod.Post, $"/users/{inativo.Id}/deactivate", new { confirmed = true, reason = "afastamento" })).IsSuccessStatusCode);
        var pendenteEmail = $"pendente{Guid.NewGuid():N}@teste.local";
        using var admitida = await api.EnviarAsync(c.TokenTenant, HttpMethod.Post, $"/organizations/{c.Origem.Id}/users/admissions", new { email = pendenteEmail, displayName = "Pendente Sintética", role = "Attendant" });
        var pendenteId = (await CorpoAsync(admitida)).GetProperty("user").GetProperty("id").GetGuid();
        var canceladoEmail = $"cancelado{Guid.NewGuid():N}@teste.local";
        using var admitida2 = await api.EnviarAsync(c.TokenTenant, HttpMethod.Post, $"/organizations/{c.Origem.Id}/users/admissions", new { email = canceladoEmail, displayName = "Cancelada Sintética", role = "Attendant" });
        var canceladoId = (await CorpoAsync(admitida2)).GetProperty("user").GetProperty("id").GetGuid();
        Assert.True((await api.EnviarAsync(c.TokenTenant, HttpMethod.Post, $"/users/{canceladoId}/admission/cancel")).IsSuccessStatusCode);

        async Task<(string Outcome, HttpStatusCode Associacao, string? Codigo)> Tentar(string email)
        {
            using var l = await api.EnviarAsync(c.TokenDestino, HttpMethod.Post, Lookup(c), new { email });
            var outcome = (await CorpoAsync(l)).GetProperty("outcome").GetString()!;
            using var a = await api.EnviarAsync(c.TokenDestino, HttpMethod.Post, Associar(c), await Corpo(c, c.TokenDestino, email));
            string? codigo = null;
            if (a.StatusCode == HttpStatusCode.Conflict)
            {
                codigo = (await CorpoAsync(a)).GetProperty("code").GetString();
            }

            return (outcome, a.StatusCode, codigo);
        }

        // Sem referência (a localização só a emite para pessoa elegível), a associação é recusada como identificação inválida e NADA muda.
        Assert.Equal(("NotEligible", HttpStatusCode.Conflict, "association-confirmation-invalid"), await Tentar(inativo.Email)); // inativo
        Assert.Equal(("NotEligible", HttpStatusCode.Conflict, "association-confirmation-invalid"), await Tentar(pendenteEmail)); // pendente (primeiro acesso)
        Assert.Equal(("NotEligible", HttpStatusCode.Conflict, "association-confirmation-invalid"), await Tentar(canceladoEmail)); // cancelada: não é readmitida por aqui
        Assert.Equal(("AlreadyMember", HttpStatusCode.Conflict, "association-confirmation-invalid"), await Tentar(jaNoDestino.Email)); // já tem acesso: papel não é trocado
        Assert.Equal("NotEligible", (await Tentar(c.AdminDestino.Email)).Outcome); // o próprio responsável (autopromoção)
        Assert.Equal(HttpStatusCode.Conflict, (await Tentar(c.AdminDestino.Email)).Associacao); // sem referência: nada a conceder
        // Autopromoção do administrador do tenant (sem concessão no destino): localizar diz "não elegível" e a associação é recusada.
        using (var proprio = await api.EnviarAsync(c.TokenTenant, HttpMethod.Post, Lookup(c), new { email = c.AdminTenant.Email }))
        {
            Assert.Equal("NotEligible", (await CorpoAsync(proprio)).GetProperty("outcome").GetString());
        }

        Assert.Equal(HttpStatusCode.Conflict, await api.StatusAsync(c.TokenTenant, HttpMethod.Post, Associar(c), await Corpo(c, c.TokenTenant, c.AdminTenant.Email))); // sem referência para si mesmo
        // Nada mudou: nenhuma concessão no destino para as não elegíveis, papel do que já era membro preservado, situações intactas.
        Assert.DoesNotContain(c.Destino.Id, (await GrantsDaPessoaAsync(c, inativo.Id)).Select(g => g!.Value));
        Assert.DoesNotContain(c.Destino.Id, (await GrantsDaPessoaAsync(c, pendenteId)).Select(g => g!.Value));
        Assert.DoesNotContain(c.Destino.Id, (await GrantsDaPessoaAsync(c, canceladoId)).Select(g => g!.Value));
        var membro = await api.LerAsync<JsonElement>(c.TokenTenant, $"/users/{jaNoDestino.Id}");
        Assert.Equal("User", membro.GetProperty("grants").EnumerateArray().Single(g => g.GetProperty("organizationId").GetGuid() == c.Destino.Id).GetProperty("role").GetString());
        Assert.Equal("Inactive", (await api.LerAsync<JsonElement>(c.TokenTenant, $"/users/{inativo.Id}")).GetProperty("status").GetString());
        Assert.Equal("Pending", (await api.LerAsync<JsonElement>(c.TokenTenant, $"/users/{pendenteId}")).GetProperty("status").GetString());
        Assert.Equal("Cancelled", (await api.LerAsync<JsonElement>(c.TokenTenant, $"/users/{canceladoId}")).GetProperty("status").GetString());
    }

    // ---- Associação

    [Fact]
    public async Task Administrador_local_so_do_destino_associa_preserva_acessos_anteriores_e_nao_consome_vaga_mesmo_sem_vaga_livre()
    {
        var c = await MontarAsync("a4assoc", limite: 3); // administrador do tenant + administrador do destino + a pessoa = 3 vagas: nenhuma livre
        await using var api = c.Api;
        var antes = await SeatsAsync(c);
        Assert.Equal(3, antes);
        Assert.Equal(0, (await api.LerAsync<JsonElement>(c.TokenTenant, "/users/usage")).GetProperty("available").GetInt32());

        using var resposta = await api.EnviarAsync(c.TokenDestino, HttpMethod.Post, Associar(c), await Corpo(c, c.TokenDestino, c.Pessoa.Email, "Attendant", "mudanca-de-funcao"));

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        var corpo = await CorpoAsync(resposta);
        Assert.Equal(c.Pessoa.Id, corpo.GetProperty("userId").GetGuid());
        var concessoes = await api.LerAsync<JsonElement>(c.TokenTenant, $"/users/{c.Pessoa.Id}");
        var porOrg = concessoes.GetProperty("grants").EnumerateArray().ToDictionary(g => g.GetProperty("organizationId").GetGuid(), g => g.GetProperty("role").GetString());
        Assert.Equal(2, porOrg.Count); // a mesma pessoa, um só cadastro
        Assert.Equal("Attendant", porOrg[c.Origem.Id]); // acesso anterior preservado
        Assert.Equal("Attendant", porOrg[c.Destino.Id]);
        Assert.Equal("Active", concessoes.GetProperty("status").GetString());
        Assert.Equal(antes, await SeatsAsync(c)); // nenhuma vaga nova
        // Depois de associada, o administrador do destino a enxerga pela consulta ordinária (agora ela pertence à sua abrangência), mas não administra o global.
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(c.TokenDestino, HttpMethod.Get, $"/users/{c.Pessoa.Id}"));
        Assert.True((await api.EnviarAsync(c.TokenDestino, HttpMethod.Post, $"/users/{c.Pessoa.Id}/deactivate", new { confirmed = true, reason = "afastamento" })).StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound); // operação global continua protegida
        Assert.Equal("Active", (await api.LerAsync<JsonElement>(c.TokenTenant, $"/users/{c.Pessoa.Id}")).GetProperty("status").GetString());
    }

    [Fact]
    public async Task Administrador_do_tenant_tambem_associa_e_a_pessoa_continua_com_a_mesma_credencial()
    {
        var c = await MontarAsync("a4ten");
        await using var api = c.Api;
        var tokenAntes = await api.LoginAsync(c.Pessoa);

        using var resposta = await api.EnviarAsync(c.TokenTenant, HttpMethod.Post, Associar(c), await Corpo(c, c.TokenTenant, c.Pessoa.Email));

        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(tokenAntes, HttpMethod.Get, "/auth/me")); // sessão e credencial intactas
        Assert.NotNull(await api.LoginAsync(c.Pessoa));
    }

    [Fact]
    public async Task Confirmacao_e_motivo_do_catalogo_sao_exigidos_pelo_backend_e_nada_e_gravado_sem_eles()
    {
        var c = await MontarAsync("a4conf");
        await using var api = c.Api;

        Assert.Equal(HttpStatusCode.BadRequest, await api.StatusAsync(c.TokenDestino, HttpMethod.Post, Associar(c), await Corpo(c, c.TokenDestino, c.Pessoa.Email, confirmed: false)));
        Assert.Equal(HttpStatusCode.BadRequest, await api.StatusAsync(c.TokenDestino, HttpMethod.Post, Associar(c), new { email = c.Pessoa.Email, role = "Attendant", confirmed = true })); // sem motivo
        Assert.Equal(HttpStatusCode.BadRequest, await api.StatusAsync(c.TokenDestino, HttpMethod.Post, Associar(c), await Corpo(c, c.TokenDestino, c.Pessoa.Email, reason: "texto livre")));
        Assert.Equal(HttpStatusCode.BadRequest, await api.StatusAsync(c.TokenDestino, HttpMethod.Post, Associar(c), await Corpo(c, c.TokenDestino, c.Pessoa.Email, reason: "aparelho-perdido"))); // de outra operação
        Assert.Equal(HttpStatusCode.BadRequest, await api.StatusAsync(c.TokenDestino, HttpMethod.Post, Associar(c), await Corpo(c, c.TokenDestino, c.Pessoa.Email, role: "Dono")));
        Assert.DoesNotContain(c.Destino.Id, (await GrantsDaPessoaAsync(c, c.Pessoa.Id)).Select(g => g!.Value));
    }

    [Fact]
    public async Task A_associacao_exige_a_propria_autoridade_mesmo_depois_de_localizar_e_perfil_acima_da_autoridade_e_recusado()
    {
        var c = await MontarAsync("a4aut");
        await using var api = c.Api;
        // Um administrador do destino SEM permissão de perfis altos (só UserManage): o administrador do tenant restringe UserPermissionManage dele.
        var gestor = await banco.CriarUsuarioAsync(c.Tenant, c.Destino.Id, Role.Manager);
        var tokenGestor = await api.LoginAsync(gestor);
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(tokenGestor, HttpMethod.Post, Lookup(c), new { email = c.Pessoa.Email })); // Supervisor não gere usuários

        // Localiza com autoridade e a perde ANTES de associar (autoridade persistida relida sob a trava): a localização anterior não vale.
        var referencia = await ReferenciaAsync(c, c.TokenDestino, c.Pessoa.Email);
        Assert.NotNull(referencia);
        using (var retirar = await api.EnviarAsync(c.TokenTenant, HttpMethod.Delete, $"/organizations/{c.Destino.Id}/users/{c.AdminDestino.Id}/role?confirmed=true&reason=reorganizacao"))
        {
            Assert.Equal(HttpStatusCode.NoContent, retirar.StatusCode);
        }

        var recusa = await api.StatusAsync(c.TokenDestino, HttpMethod.Post, Associar(c), new { reference = referencia, role = "Attendant", confirmed = true, reason = "reorganizacao" });
        Assert.True(recusa is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, $"esperado recusa, veio {(int)recusa}"); // sem concessão a organização nem é mais visível (404); em qualquer caso, nada foi concedido
        Assert.DoesNotContain(c.Destino.Id, (await GrantsDaPessoaAsync(c, c.Pessoa.Id)).Select(g => g!.Value));
    }

    [Fact]
    public async Task Administrador_restrito_por_unidade_precisa_enviar_vinculos_e_so_os_da_sua_abrangencia()
    {
        var c = await MontarAsync("a4restr");
        await using var api = c.Api;
        async Task<Guid> Unidade(string nome)
        {
            using var u = await api.EnviarAsync(c.TokenTenant, HttpMethod.Post, $"/organizations/{c.Destino.Id}/business-units", new { name = nome, kind = "Branch" });
            Assert.Equal(HttpStatusCode.Created, u.StatusCode);
            return (await CorpoAsync(u)).GetProperty("id").GetGuid();
        }

        var minha = await Unidade("Unidade Minha");
        var outra = await Unidade("Unidade Outra");
        var restrito = await banco.CriarUsuarioAsync(c.Tenant, c.Destino.Id, Role.OrganizationAdmin);
        using (var vinculo = await api.EnviarAsync(c.TokenTenant, HttpMethod.Post, $"/users/{restrito.Id}/structure-links", new { organizationId = c.Destino.Id, businessUnitId = minha }))
        {
            Assert.True(vinculo.IsSuccessStatusCode);
        }

        var tokenRestrito = await api.LoginAsync(restrito);

        // Sem vínculos: a pessoa passaria a atuar na organização INTEIRA, o que o restrito não pode conceder.
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(tokenRestrito, HttpMethod.Post, Associar(c), await Corpo(c, tokenRestrito, c.Pessoa.Email)));
        // Com a unidade de outra: fora da abrangência.
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(tokenRestrito, HttpMethod.Post, Associar(c), await Corpo(c, tokenRestrito, c.Pessoa.Email, vinculos: new[] { new { businessUnitId = outra, departmentId = (Guid?)null } })));
        Assert.DoesNotContain(c.Destino.Id, (await GrantsDaPessoaAsync(c, c.Pessoa.Id)).Select(g => g!.Value)); // recusas desfazem tudo (nenhuma concessão parcial)
        // Com a própria unidade: concluída, e os vínculos ficaram aditivos e só os pedidos.
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(tokenRestrito, HttpMethod.Post, Associar(c), await Corpo(c, tokenRestrito, c.Pessoa.Email, vinculos: new[] { new { businessUnitId = minha, departmentId = (Guid?)null } })));
        var vinculos = await api.LerAsync<JsonElement>(c.TokenTenant, $"/users/{c.Pessoa.Id}/structure-links");
        var da = vinculos.EnumerateArray().Where(v => v.GetProperty("organizationId").GetGuid() == c.Destino.Id).ToList();
        Assert.Single(da);
        Assert.Equal(minha, da[0].GetProperty("businessUnitId").GetGuid());
    }

    [Fact]
    public async Task Perfil_acima_da_autoridade_de_quem_associa_e_recusado_e_nada_e_gravado()
    {
        var c = await MontarAsync("a4perfil");
        await using var api = c.Api;
        // O administrador do destino perde a autorização de administrar permissões nessa organização (restrição individual): pode gerir usuários, mas não conceder perfis altos.
        using (var restringir = await api.EnviarAsync(c.TokenTenant, HttpMethod.Put, $"/users/{c.AdminDestino.Id}/permissions", new { organizationId = c.Destino.Id, permission = "UserPermissionManage", effect = "Deny", confirmed = true, reason = "reducao-de-acesso" }))
        {
            Assert.True(restringir.IsSuccessStatusCode, $"{(int)restringir.StatusCode}");
        }

        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(c.TokenDestino, HttpMethod.Post, Lookup(c), new { email = c.Pessoa.Email })); // ainda gere usuários
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(c.TokenDestino, HttpMethod.Post, Associar(c), await Corpo(c, c.TokenDestino, c.Pessoa.Email, "Manager"))); // perfil acima do que ele pode atribuir
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(c.TokenDestino, HttpMethod.Post, Associar(c), await Corpo(c, c.TokenDestino, c.Pessoa.Email, "OrganizationAdmin")));
        Assert.DoesNotContain(c.Destino.Id, (await GrantsDaPessoaAsync(c, c.Pessoa.Id)).Select(g => g!.Value));
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(c.TokenDestino, HttpMethod.Post, Associar(c), await Corpo(c, c.TokenDestino, c.Pessoa.Email, "Attendant"))); // o que cabe na autoridade dele continua possível
    }

    [Fact]
    public async Task Pessoa_com_poder_de_tenant_maior_que_o_do_responsavel_e_localizada_mas_nao_e_associada_por_ele()
    {
        var c = await MontarAsync("a4maior");
        await using var api = c.Api;
        var outroAdminDoTenant = await banco.CriarAdministradorDoTenantAsync(c.Tenant);

        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(c.TokenDestino, HttpMethod.Post, Lookup(c), new { email = outroAdminDoTenant.Email })); // a localização não decide autoridade
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(c.TokenDestino, HttpMethod.Post, Associar(c), await Corpo(c, c.TokenDestino, outroAdminDoTenant.Email))); // a associação (alcança quem tem mais) é recusada
        Assert.DoesNotContain(c.Destino.Id, (await GrantsDaPessoaAsync(c, outroAdminDoTenant.Id)).Where(g => g is not null).Select(g => g!.Value));
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(c.TokenTenant, HttpMethod.Post, Associar(c), await Corpo(c, c.TokenTenant, outroAdminDoTenant.Email))); // quem tem a autoridade de tenant consegue
    }

    [Fact]
    public async Task Associacoes_concorrentes_da_mesma_pessoa_produzem_uma_unica_concessao()
    {
        var c = await MontarAsync("a4conc");
        await using var api = c.Api;
        var segundo = await banco.CriarUsuarioAsync(c.Tenant, c.Destino.Id, Role.OrganizationAdmin);
        var tokenSegundo = await api.LoginAsync(segundo);

        var resultados = await Task.WhenAll(
            Task.Run(async () => (await api.EnviarAsync(c.TokenDestino, HttpMethod.Post, Associar(c), await Corpo(c, c.TokenDestino, c.Pessoa.Email))).StatusCode),
            Task.Run(async () => (await api.EnviarAsync(tokenSegundo, HttpMethod.Post, Associar(c), await Corpo(c, tokenSegundo, c.Pessoa.Email))).StatusCode));

        Assert.Equal(1, resultados.Count(r => r == HttpStatusCode.OK));
        Assert.Equal(1, resultados.Count(r => r == HttpStatusCode.Conflict));
        Assert.Equal(1, (await GrantsDaPessoaAsync(c, c.Pessoa.Id)).Count(g => g == c.Destino.Id));
    }

    // ---- Abuso e auditoria

    [Fact]
    public async Task Consultas_acima_do_limite_por_pessoa_sao_recusadas_com_429_inclusive_as_que_nao_acham_ninguem()
    {
        var c = await MontarAsync("a4lim", configurar: cfg => cfg["Identity:LookupPermitsPerActor"] = "3");
        await using var api = c.Api;

        var status = new List<HttpStatusCode>();
        for (var i = 0; i < 5; i++)
        {
            using var r = await api.EnviarAsync(c.TokenDestino, HttpMethod.Post, Lookup(c), new { email = $"varredura{i}{Guid.NewGuid():N}@teste.local" });
            status.Add(r.StatusCode);
            if (r.StatusCode == HttpStatusCode.TooManyRequests)
            {
                Assert.True(r.Headers.RetryAfter is not null);
            }
        }

        Assert.Equal(new[] { HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.OK, HttpStatusCode.TooManyRequests, HttpStatusCode.TooManyRequests }, status);
        Assert.Equal(HttpStatusCode.TooManyRequests, await api.StatusAsync(c.TokenDestino, HttpMethod.Post, Associar(c), await Corpo(c, c.TokenDestino, c.Pessoa.Email))); // a associação por e-mail divide o mesmo orçamento
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(c.TokenTenant, HttpMethod.Post, Lookup(c), new { email = c.Pessoa.Email })); // outra pessoa tem o seu próprio orçamento
    }

    [Fact]
    public async Task A_localizacao_e_a_associacao_sao_auditadas_sem_e_mail_e_com_o_motivo_reconhecido()
    {
        var c = await MontarAsync("a4aud");
        await using var api = c.Api;
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(c.TokenDestino, HttpMethod.Post, Lookup(c), new { email = c.Pessoa.Email }));
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(c.TokenDestino, HttpMethod.Post, Lookup(c), new { email = $"nada{Guid.NewGuid():N}@teste.local" }));
        var comum = await banco.CriarUsuarioAsync(c.Tenant, c.Destino.Id, Role.User);
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(await api.LoginAsync(comum), HttpMethod.Post, Lookup(c), new { email = c.Pessoa.Email })); // enxerga a organização, mas não a gere
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(c.TokenDestino, HttpMethod.Post, Associar(c), await Corpo(c, c.TokenDestino, c.Pessoa.Email, reason: "reorganizacao")));
        await EmbeddedTestSupport.EntregarTodaAuditoriaAsync(api);

        var eventos = (await api.LerAsync<JsonElement>(c.TokenTenant, "/audit-events?take=200")).EnumerateArray().ToList();
        var texto = JsonSerializer.Serialize(eventos);

        Assert.DoesNotContain(c.Pessoa.Email, texto, StringComparison.OrdinalIgnoreCase);
        Assert.Contains(eventos, e => e.GetProperty("operation").GetString() == "identity.user.lookup" && e.GetProperty("outcome").GetString() == "Success");
        Assert.Contains(eventos, e => e.GetProperty("operation").GetString() == "identity.user.lookup" && e.GetProperty("outcome").GetString() == "Denied"); // tentativa sem autoridade registrada
        var confirmacao = Assert.Single(eventos, e => e.GetProperty("operation").GetString() == "identity.user.associate.confirmed");
        Assert.Equal("Recognized", confirmacao.GetProperty("reasonStatus").GetString());
        Assert.Equal("reorganizacao", confirmacao.GetProperty("reasonCode").GetString());
        Assert.Contains(eventos, e => e.GetProperty("operation").GetString() == "identity.grant.set" && e.GetProperty("resourceId").GetString() == c.Pessoa.Id.ToString());
    }

    [Fact]
    public async Task Os_caminhos_ordinarios_de_consulta_e_concessao_por_id_continuam_sem_alcancar_a_pessoa_invisivel()
    {
        var c = await MontarAsync("a4ord");
        await using var api = c.Api;

        // A localização por e-mail NÃO abriu a concessão por identificador: quem não enxerga a pessoa segue sem poder concedê-la pelo PUT existente.
        var status = await api.StatusAsync(c.TokenDestino, HttpMethod.Put, $"/organizations/{c.Destino.Id}/users/{c.Pessoa.Id}/role", new { role = "Attendant", confirmed = true, reason = "reorganizacao" });
        Assert.Equal(HttpStatusCode.NotFound, status);
        Assert.DoesNotContain(c.Destino.Id, (await GrantsDaPessoaAsync(c, c.Pessoa.Id)).Select(g => g!.Value));
        Assert.Equal(HttpStatusCode.NotFound, await api.StatusAsync(c.TokenDestino, HttpMethod.Get, $"/users/{c.Pessoa.Id}"));
    }

    // ---- E071-18-01: a pessoa associada é a identidade confirmada (referência opaca assinada)

    private static string Adulterar(string referencia, bool naAssinatura)
    {
        var partes = referencia.Split('.');
        var alvo = naAssinatura ? partes[1] : partes[0];
        var troca = alvo[3] == 'A' ? 'B' : 'A';
        alvo = alvo[..3] + troca + alvo[4..];
        return naAssinatura ? partes[0] + "." + alvo : alvo + "." + partes[1];
    }

    [Fact]
    public async Task A_referencia_so_acompanha_a_pessoa_elegivel_e_nao_revela_e_mail_nem_identificador()
    {
        var c = await MontarAsync("a4ref");
        await using var api = c.Api;
        var jaMembro = await banco.CriarUsuarioAsync(c.Tenant, c.Destino.Id, Role.User);

        using var elegivel = await api.EnviarAsync(c.TokenDestino, HttpMethod.Post, Lookup(c), new { email = c.Pessoa.Email });
        var corpo = await CorpoAsync(elegivel);
        var referencia = corpo.GetProperty("reference").GetString()!;

        Assert.Equal(new[] { "displayName", "outcome", "reference" }, corpo.EnumerateObject().Select(x => x.Name).Order().ToArray());
        Assert.DoesNotContain("@", referencia);
        Assert.DoesNotContain(c.Pessoa.Email, referencia, StringComparison.OrdinalIgnoreCase);
        Assert.DoesNotContain(c.Pessoa.Id.ToString("N"), referencia, StringComparison.OrdinalIgnoreCase);
        Assert.Null(await ReferenciaAsync(c, c.TokenDestino, jaMembro.Email)); // já é membro
        Assert.Null(await ReferenciaAsync(c, c.TokenDestino, $"naoexiste{Guid.NewGuid():N}@teste.local")); // inexistente
        Assert.Null(await ReferenciaAsync(c, c.TokenDestino, c.AdminDestino.Email)); // o próprio responsável
    }

    [Fact]
    public async Task Referencia_ausente_adulterada_de_outra_pessoa_ou_de_outra_organizacao_e_recusada_sem_gravar()
    {
        var c = await MontarAsync("a4refr");
        await using var api = c.Api;
        var referencia = (await ReferenciaAsync(c, c.TokenDestino, c.Pessoa.Email))!;
        var doTenant = (await ReferenciaAsync(c, c.TokenTenant, c.Pessoa.Email))!; // emitida para OUTRA pessoa que identificou
        var corpo = (string? r) => new { reference = r, role = "Attendant", confirmed = true, reason = "reorganizacao" };

        async Task<(HttpStatusCode, string?)> Tentar(string token, string rota, string? r)
        {
            using var resposta = await api.EnviarAsync(token, HttpMethod.Post, rota, corpo(r));
            return (resposta.StatusCode, resposta.StatusCode == HttpStatusCode.Conflict ? (await CorpoAsync(resposta)).GetProperty("code").GetString() : null);
        }

        var invalida = (HttpStatusCode.Conflict, "association-confirmation-invalid");
        Assert.Equal(invalida, await Tentar(c.TokenDestino, Associar(c), null));
        Assert.Equal(invalida, await Tentar(c.TokenDestino, Associar(c), ""));
        Assert.Equal(invalida, await Tentar(c.TokenDestino, Associar(c), "lixo"));
        Assert.Equal(invalida, await Tentar(c.TokenDestino, Associar(c), Adulterar(referencia, naAssinatura: false))); // carga alterada
        Assert.Equal(invalida, await Tentar(c.TokenDestino, Associar(c), Adulterar(referencia, naAssinatura: true))); // assinatura alterada
        Assert.Equal(invalida, await Tentar(c.TokenDestino, Associar(c), doTenant)); // de outra pessoa que identificou
        Assert.Equal(invalida, await Tentar(c.TokenTenant, $"/organizations/{c.Origem.Id}/users/associations", doTenant)); // de outra organização
        Assert.DoesNotContain(c.Destino.Id, (await GrantsDaPessoaAsync(c, c.Pessoa.Id)).Select(g => g!.Value));
        // O contrato antigo (e-mail no corpo, sem referência) deixou de associar.
        using var antigo = await api.EnviarAsync(c.TokenDestino, HttpMethod.Post, Associar(c), new { email = c.Pessoa.Email, role = "Attendant", confirmed = true, reason = "reorganizacao" });
        Assert.Equal(HttpStatusCode.Conflict, antigo.StatusCode);
        Assert.DoesNotContain(c.Destino.Id, (await GrantsDaPessoaAsync(c, c.Pessoa.Id)).Select(g => g!.Value));
    }

    [Fact]
    public async Task Referencia_vencida_e_recusada_e_uma_nova_identificacao_funciona()
    {
        var c = await MontarAsync("a4venc", configurar: cfg => cfg["Identity:AssociationReferenceLifetime"] = "00:00:05");
        await using var api = c.Api;
        var vencida = await ReferenciaAsync(c, c.TokenDestino, c.Pessoa.Email);
        await Task.Delay(TimeSpan.FromSeconds(6.5));

        Assert.Equal(HttpStatusCode.Conflict, await api.StatusAsync(c.TokenDestino, HttpMethod.Post, Associar(c), new { reference = vencida, role = "Attendant", confirmed = true, reason = "reorganizacao" }));
        Assert.DoesNotContain(c.Destino.Id, (await GrantsDaPessoaAsync(c, c.Pessoa.Id)).Select(g => g!.Value));
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(c.TokenDestino, HttpMethod.Post, Associar(c), await Corpo(c, c.TokenDestino, c.Pessoa.Email))); // identificar e confirmar de novo
    }

    [Fact]
    public async Task Troca_de_email_depois_da_confirmacao_nao_associa_a_outra_pessoa_nem_a_mesma_com_outro_email()
    {
        var c = await MontarAsync("a4troca");
        await using var api = c.Api;
        var outra = await banco.CriarUsuarioAsync(c.Tenant, c.Origem.Id, Role.Attendant);
        var emailConfirmado = c.Pessoa.Email;
        var referencia = (await ReferenciaAsync(c, c.TokenDestino, emailConfirmado))!;

        // Depois da confirmação: a pessoa A troca de e-mail e a pessoa B (ativa) passa a ter o e-mail que o administrador identificou.
        using (var trocaA = await api.EnviarAsync(c.TokenTenant, HttpMethod.Put, $"/users/{c.Pessoa.Id}", new { email = $"a-novo{Guid.NewGuid():N}@teste.local", displayName = "Pessoa A" }))
        {
            Assert.True(trocaA.IsSuccessStatusCode, $"{(int)trocaA.StatusCode}");
        }

        using (var trocaB = await api.EnviarAsync(c.TokenTenant, HttpMethod.Put, $"/users/{outra.Id}", new { email = emailConfirmado, displayName = "Pessoa B" }))
        {
            Assert.True(trocaB.IsSuccessStatusCode, $"{(int)trocaB.StatusCode}");
        }

        using var resposta = await api.EnviarAsync(c.TokenDestino, HttpMethod.Post, Associar(c), new { reference = referencia, role = "Attendant", confirmed = true, reason = "reorganizacao" });

        Assert.Equal(HttpStatusCode.Conflict, resposta.StatusCode);
        Assert.Equal("association-confirmation-invalid", (await CorpoAsync(resposta)).GetProperty("code").GetString());
        Assert.DoesNotContain(c.Destino.Id, (await GrantsDaPessoaAsync(c, c.Pessoa.Id)).Select(g => g!.Value)); // nem a pessoa A (que mudou de e-mail)
        Assert.DoesNotContain(c.Destino.Id, (await GrantsDaPessoaAsync(c, outra.Id)).Select(g => g!.Value)); // nem a pessoa B (que assumiu o e-mail)
        // A recusa sob a trava também fica registrada (Denied, fora da transação desfeita).
        var negacoes = (await api.LerAsync<JsonElement>(c.TokenTenant, "/audit-events?take=200&operation=identity.grant.set")).EnumerateArray().ToList();
        Assert.Contains(negacoes, e => e.GetProperty("outcome").GetString() == "Denied" && e.GetProperty("resourceId").GetString() == c.Destino.Id.ToString());
        // Uma nova identificação mostra quem tem o e-mail AGORA, e então a associação vale para ela.
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(c.TokenDestino, HttpMethod.Post, Associar(c), await Corpo(c, c.TokenDestino, emailConfirmado)));
        Assert.Contains(c.Destino.Id, (await GrantsDaPessoaAsync(c, outra.Id)).Select(g => g!.Value));
        Assert.DoesNotContain(c.Destino.Id, (await GrantsDaPessoaAsync(c, c.Pessoa.Id)).Select(g => g!.Value));
    }

    [Fact]
    public async Task Referencia_reutilizada_depois_de_associar_nao_duplica_nem_altera_nada()
    {
        var c = await MontarAsync("a4reuso");
        await using var api = c.Api;
        var referencia = (await ReferenciaAsync(c, c.TokenDestino, c.Pessoa.Email))!;
        var pedido = new { reference = referencia, role = "Attendant", confirmed = true, reason = "reorganizacao" };

        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(c.TokenDestino, HttpMethod.Post, Associar(c), pedido));
        using var segunda = await api.EnviarAsync(c.TokenDestino, HttpMethod.Post, Associar(c), new { reference = referencia, role = "Manager", confirmed = true, reason = "reorganizacao" });

        Assert.Equal(HttpStatusCode.Conflict, segunda.StatusCode);
        Assert.Equal("association-already-member", (await CorpoAsync(segunda)).GetProperty("code").GetString());
        var porOrg = (await api.LerAsync<JsonElement>(c.TokenTenant, $"/users/{c.Pessoa.Id}")).GetProperty("grants").EnumerateArray().Count(g => g.GetProperty("organizationId").GetGuid() == c.Destino.Id);
        Assert.Equal(1, porOrg);
    }

    [Fact]
    public async Task Varias_instancias_com_a_mesma_chave_aceitam_a_referencia_e_com_chave_diferente_recusam_com_seguranca()
    {
        var chave = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        var c = await MontarAsync("a4inst", configurar: cfg => cfg["Identity:AssociationReferenceKey"] = chave);
        await using var api1 = c.Api;
        var referencia = (await ReferenciaAsync(c, c.TokenDestino, c.Pessoa.Email))!;

        // Segunda instância da API (mesmo banco) com OUTRA chave: recusa a referência da primeira (nova identificação), sem associar ninguém.
        var cfgOutra = ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false);
        cfgOutra["Identity:AssociationReferenceKey"] = Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));
        await using (var api2 = await ApiServer.StartAsync("Development", cfgOutra))
        {
            var token2 = await api2.LoginAsync(c.AdminDestino);
            Assert.Equal(HttpStatusCode.Conflict, await api2.StatusAsync(token2, HttpMethod.Post, Associar(c), new { reference = referencia, role = "Attendant", confirmed = true, reason = "reorganizacao" }));
        }

        Assert.DoesNotContain(c.Destino.Id, (await GrantsDaPessoaAsync(c, c.Pessoa.Id)).Select(g => g!.Value));

        // Segunda instância com a MESMA chave: aceita a referência emitida pela primeira.
        var cfgIgual = ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false);
        cfgIgual["Identity:AssociationReferenceKey"] = chave;
        await using var api3 = await ApiServer.StartAsync("Development", cfgIgual);
        var token3 = await api3.LoginAsync(c.AdminDestino);
        Assert.Equal(HttpStatusCode.OK, await api3.StatusAsync(token3, HttpMethod.Post, Associar(c), new { reference = referencia, role = "Attendant", confirmed = true, reason = "reorganizacao" }));
        Assert.Contains(c.Destino.Id, (await GrantsDaPessoaAsync(c, c.Pessoa.Id)).Select(g => g!.Value));
    }

    // ---- E071-18-02: só pessoa ativa recebe a primeira associação, em qualquer contrato

    [Fact]
    public async Task A_primeira_associacao_por_identificador_tambem_exige_pessoa_ativa_e_nao_altera_nada()
    {
        var c = await MontarAsync("a4ativa", limite: 20);
        await using var api = c.Api;
        var inativo = await banco.CriarUsuarioAsync(c.Tenant, c.Origem.Id, Role.Attendant);
        Assert.True((await api.EnviarAsync(c.TokenTenant, HttpMethod.Post, $"/users/{inativo.Id}/deactivate", new { confirmed = true, reason = "afastamento" })).IsSuccessStatusCode);
        using var admitida = await api.EnviarAsync(c.TokenTenant, HttpMethod.Post, $"/organizations/{c.Origem.Id}/users/admissions", new { email = $"pend{Guid.NewGuid():N}@teste.local", displayName = "Pendente Sintética", role = "Attendant" });
        var pendente = (await CorpoAsync(admitida)).GetProperty("user").GetProperty("id").GetGuid();
        using var admitida2 = await api.EnviarAsync(c.TokenTenant, HttpMethod.Post, $"/organizations/{c.Origem.Id}/users/admissions", new { email = $"canc{Guid.NewGuid():N}@teste.local", displayName = "Cancelada Sintética", role = "Attendant" });
        var cancelado = (await CorpoAsync(admitida2)).GetProperty("user").GetProperty("id").GetGuid();
        Assert.True((await api.EnviarAsync(c.TokenTenant, HttpMethod.Post, $"/users/{cancelado}/admission/cancel")).IsSuccessStatusCode);
        var seatsAntes = await SeatsAsync(c);

        foreach (var (id, situacao) in new[] { (inativo.Id, "Inactive"), (pendente, "Pending"), (cancelado, "Cancelled") })
        {
            using var r = await api.EnviarAsync(c.TokenTenant, HttpMethod.Put, $"/organizations/{c.Destino.Id}/users/{id}/role", new { role = "Attendant", confirmed = true, reason = "reorganizacao" });
            Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
            Assert.Equal("association-not-eligible", (await CorpoAsync(r)).GetProperty("code").GetString());
            var depois = await api.LerAsync<JsonElement>(c.TokenTenant, $"/users/{id}");
            Assert.Equal(situacao, depois.GetProperty("status").GetString()); // nada foi reativado nem alterado
            Assert.DoesNotContain(c.Destino.Id, (await GrantsDaPessoaAsync(c, id)).Where(g => g is not null).Select(g => g!.Value));
        }

        Assert.Equal(seatsAntes, await SeatsAsync(c));
        // A pessoa ATIVA e visível continua recebendo a primeira associação por este contrato (sem vaga nova).
        Assert.Equal(HttpStatusCode.NoContent, await api.StatusAsync(c.TokenTenant, HttpMethod.Put, $"/organizations/{c.Destino.Id}/users/{c.Pessoa.Id}/role", new { role = "Attendant", confirmed = true, reason = "reorganizacao" }));
        Assert.Equal(seatsAntes, await SeatsAsync(c));
    }

    [Fact]
    public async Task Manutencao_de_concessao_existente_admissao_inicial_reativacao_e_readmissao_nao_sao_afetadas()
    {
        var c = await MontarAsync("a4manut", limite: 20);
        await using var api = c.Api;
        var inativo = await banco.CriarUsuarioAsync(c.Tenant, c.Origem.Id, Role.Attendant);
        Assert.True((await api.EnviarAsync(c.TokenTenant, HttpMethod.Post, $"/users/{inativo.Id}/deactivate", new { confirmed = true, reason = "afastamento" })).IsSuccessStatusCode);

        // Manutenção: a pessoa INATIVA já tem concessão na origem e seu perfil nela continua podendo ser mantido.
        Assert.Equal(HttpStatusCode.NoContent, await api.StatusAsync(c.TokenTenant, HttpMethod.Put, $"/organizations/{c.Origem.Id}/users/{inativo.Id}/role", new { role = "User", confirmed = true, reason = "mudanca-de-funcao" }));
        // Reativação: continua funcionando e devolve a pessoa a Ativa (e só então ela é associável por qualquer contrato).
        Assert.True((await api.EnviarAsync(c.TokenTenant, HttpMethod.Post, $"/users/{inativo.Id}/reactivate")).IsSuccessStatusCode);
        Assert.Equal("Active", (await api.LerAsync<JsonElement>(c.TokenTenant, $"/users/{inativo.Id}")).GetProperty("status").GetString());
        // Admissão inicial: cria a pessoa PENDENTE com a primeira concessão (não é "primeira associação de pessoa existente").
        using var admitida = await api.EnviarAsync(c.TokenTenant, HttpMethod.Post, $"/organizations/{c.Destino.Id}/users/admissions", new { email = $"novo{Guid.NewGuid():N}@teste.local", displayName = "Nova Sintética", role = "Attendant" });
        Assert.Equal(HttpStatusCode.Created, admitida.StatusCode);
        var novo = (await CorpoAsync(admitida)).GetProperty("user").GetProperty("id").GetGuid();
        // Cancelar e readmitir: continuam funcionando e a readmissão devolve a pessoa a Pendente, com a concessão que já tinha.
        Assert.True((await api.EnviarAsync(c.TokenTenant, HttpMethod.Post, $"/users/{novo}/admission/cancel")).IsSuccessStatusCode);
        using var readmitida = await api.EnviarAsync(c.TokenTenant, HttpMethod.Post, $"/users/{novo}/admission/readmit");
        Assert.True(readmitida.IsSuccessStatusCode, $"{(int)readmitida.StatusCode}");
        Assert.Equal("Pending", (await api.LerAsync<JsonElement>(c.TokenTenant, $"/users/{novo}")).GetProperty("status").GetString());
        Assert.Contains(c.Destino.Id, (await GrantsDaPessoaAsync(c, novo)).Where(g => g is not null).Select(g => g!.Value));
    }
}
