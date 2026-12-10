using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IaBimeta.Identity.Domain;
using IaBimeta.IntegrationTests.Channels;
using IaBimeta.IntegrationTests.Conversations;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// Etapa 06, correções finais da homologação (03/12/2026), pela API REAL (HTTP, PostgreSQL real):
/// H06-RN-01 (CNPJ único no tenant, com a exceção da organização e da própria matriz, e proteção contra concorrência) e
/// H06-UI-09 (confirmação e motivo das operações sensíveis validados no backend; o motivo da remoção do ÚLTIMO vínculo decidido pelo estado transacional; auditoria com o motivo).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class CorrecoesFinaisDaEtapa06ApiTests(PostgresFixture banco)
{
    private sealed record Cena(CenarioDeConversas C, ApiServer Api, UsuarioCriado AdminCriado, string Admin);

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var adminCriado = await banco.CriarAdministradorDoTenantAsync(c.Tenant);
        return new Cena(c, api, adminCriado, await api.LoginAsync(adminCriado));
    }

    private static async Task<JsonElement> CorpoAsync(HttpResponseMessage r) => await r.Content.ReadFromJsonAsync<JsonElement>();

    private static string Sufixo() => Guid.NewGuid().ToString("N")[..8];

    // CNPJs sintéticos com dígitos verificadores válidos (numéricos) e um alfanumérico calculado aqui.
    private const string Cnpj1 = "11222333000181";
    private const string Cnpj1Formatado = "11.222.333/0001-81";
    private const string Cnpj2 = "11444777000161";
    private const string Cnpj3 = "45723174000110";

    private static string CnpjAlfanumerico(string base12)
    {
        static int Valor(char ch) => ch - '0';
        static int Digito(string texto, int[] pesos)
        {
            var soma = texto.Select((ch, i) => Valor(ch) * pesos[i]).Sum();
            var resto = soma % 11;
            return resto < 2 ? 0 : 11 - resto;
        }

        var dv1 = Digito(base12, [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]);
        var dv2 = Digito(base12 + dv1, [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]);
        return base12 + dv1 + dv2;
    }

    private static Task<HttpResponseMessage> OrgAsync(Cena s, string? cnpj, string? nome = null) =>
        s.Api.EnviarAsync(s.Admin, HttpMethod.Post, "/organizations", new { name = nome ?? "Org " + Sufixo(), taxId = cnpj });

    private static Task<HttpResponseMessage> UnidadeAsync(Cena s, Guid org, string? cnpj, string kind = "Branch") =>
        s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/organizations/{org}/business-units", new { name = "Un " + Sufixo(), kind, taxId = cnpj });

    private static async Task<Guid> IdAsync(HttpResponseMessage r)
    {
        using (r)
        {
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);
            return (await CorpoAsync(r)).GetProperty("id").GetGuid();
        }
    }

    private static async Task AssertDuplicadoAsync(HttpResponseMessage r)
    {
        using (r)
        {
            Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
            Assert.Equal("TaxIdAlreadyRegistered", (await CorpoAsync(r)).GetProperty("code").GetString());
        }
    }

    // ---------------------------------------------------------------- H06-RN-01

    [Fact]
    public async Task Cnpj_so_repete_entre_a_organizacao_e_a_propria_matriz_e_toda_outra_combinacao_do_tenant_e_recusada()
    {
        var s = await MontarAsync("rn01-tabela");
        await using var servidor = s.Api;

        var orgX = await IdAsync(await OrgAsync(s, Cnpj1));
        await AssertDuplicadoAsync(await OrgAsync(s, Cnpj1Formatado)); // duas organizações (formatação diferente, mesmo CNPJ normalizado)
        var orgY = await IdAsync(await OrgAsync(s, null)); // opcional: sem CNPJ

        using (var invalido = await OrgAsync(s, "11222333000182")) { Assert.Equal(HttpStatusCode.BadRequest, invalido.StatusCode); }

        await AssertDuplicadoAsync(await UnidadeAsync(s, orgX, Cnpj1)); // organização e a PRÓPRIA filial
        await IdAsync(await UnidadeAsync(s, orgX, Cnpj1, "Headquarters")); // organização e a PRÓPRIA matriz: permitido
        await AssertDuplicadoAsync(await UnidadeAsync(s, orgX, Cnpj1, "Store")); // outra unidade não matriz da própria organização
        await AssertDuplicadoAsync(await UnidadeAsync(s, orgY, Cnpj1)); // organização X e unidade de OUTRA organização
        await AssertDuplicadoAsync(await UnidadeAsync(s, orgY, Cnpj1, "Headquarters")); // nem a matriz de outra organização

        var unidadeY = await IdAsync(await UnidadeAsync(s, orgY, Cnpj2));
        await AssertDuplicadoAsync(await UnidadeAsync(s, orgX, Cnpj2)); // duas unidades (de organizações diferentes)
        using (var orgComCnpjDaUnidade = await s.Api.EnviarAsync(s.Admin, HttpMethod.Put, $"/organizations/{orgX}", new { name = "Org X", taxId = Cnpj2 })) { await AssertDuplicadoAsync(orgComCnpjDaUnidade); } // organização e unidade de outra organização
        using (var orgY2 = await s.Api.EnviarAsync(s.Admin, HttpMethod.Put, $"/organizations/{orgY}", new { name = "Org Y", taxId = Cnpj2 })) { await AssertDuplicadoAsync(orgY2); } // organização Y e a unidade NÃO matriz dela (a unidade é filial)

        // Setores não têm CNPJ e unidades sem CNPJ convivem.
        await IdAsync(await UnidadeAsync(s, orgY, null));
        await IdAsync(await UnidadeAsync(s, orgY, null));
        Assert.NotEqual(Guid.Empty, unidadeY);
    }

    [Fact]
    public async Task Mudar_a_matriz_para_outro_tipo_ou_inativar_a_estrutura_nao_contorna_a_unicidade_e_o_mesmo_cnpj_em_outro_tenant_e_permitido()
    {
        var s = await MontarAsync("rn01-tipo");
        await using var servidor = s.Api;
        var orgX = await IdAsync(await OrgAsync(s, Cnpj1));
        var matriz = await IdAsync(await UnidadeAsync(s, orgX, Cnpj1, "Headquarters"));

        // A matriz deixa de ser matriz: passa a coincidir com a organização como filial, o que não é permitido.
        using (var comoFilial = await s.Api.EnviarAsync(s.Admin, HttpMethod.Put, $"/business-units/{matriz}", new { name = "Matriz", kind = "Branch", taxId = Cnpj1 })) { await AssertDuplicadoAsync(comoFilial); }
        using (var ainda = await s.Api.EnviarAsync(s.Admin, HttpMethod.Get, $"/business-units/{matriz}")) { Assert.Equal("Headquarters", (await CorpoAsync(ainda)).GetProperty("kind").GetString()); }

        // Desativar não libera o CNPJ: a estrutura inativa continua dona dele.
        using (var desativa = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/organizations/{orgX}/status", new { active = false, reason = "teste", confirmed = true })) { Assert.Equal(HttpStatusCode.NoContent, desativa.StatusCode); }
        await AssertDuplicadoAsync(await OrgAsync(s, Cnpj1));
        using (var reativa = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/organizations/{orgX}/status", new { active = true, reason = "teste", confirmed = true })) { Assert.Equal(HttpStatusCode.NoContent, reativa.StatusCode); }

        // Outro tenant: o mesmo CNPJ é independente.
        var outro = await MontarAsync("rn01-tipo-outro");
        await using var servidorOutro = outro.Api;
        await IdAsync(await OrgAsync(outro, Cnpj1));
    }

    [Fact]
    public async Task Cnpj_alfanumerico_valido_e_aceito_e_a_equivalencia_de_formatacao_e_caixa_conta_como_duplicidade()
    {
        var s = await MontarAsync("rn01-alfa");
        await using var servidor = s.Api;
        var alfanumerico = CnpjAlfanumerico("12ABC34501DE");

        await IdAsync(await OrgAsync(s, alfanumerico));
        await AssertDuplicadoAsync(await OrgAsync(s, alfanumerico.ToLowerInvariant()));
        await AssertDuplicadoAsync(await OrgAsync(s, $"{alfanumerico[..2]}.{alfanumerico[2..5]}.{alfanumerico[5..8]}/{alfanumerico[8..12]}-{alfanumerico[12..]}"));
        using (var invalido = await OrgAsync(s, alfanumerico[..13] + (alfanumerico[13] == '0' ? '1' : '0'))) { Assert.Equal(HttpStatusCode.BadRequest, invalido.StatusCode); }
    }

    [Fact]
    public async Task Cadastros_simultaneos_do_mesmo_cnpj_entre_organizacoes_e_unidades_gravam_um_so()
    {
        var s = await MontarAsync("rn01-conc");
        await using var servidor = s.Api;
        var orgBase = await IdAsync(await OrgAsync(s, null));

        // 4 organizações e 4 unidades tentam o MESMO CNPJ ao mesmo tempo.
        var tentativas = new List<Task<HttpResponseMessage>>();
        for (var i = 0; i < 4; i++)
        {
            tentativas.Add(OrgAsync(s, Cnpj3));
            tentativas.Add(UnidadeAsync(s, orgBase, Cnpj3));
        }

        var respostas = await Task.WhenAll(tentativas);
        try
        {
            Assert.Equal(1, respostas.Count(r => r.StatusCode == HttpStatusCode.Created));
            Assert.Equal(7, respostas.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        }
        finally
        {
            foreach (var r in respostas)
            {
                r.Dispose();
            }
        }

        var orgs = await s.Api.LerAsync<JsonElement>(s.Admin, "/organizations");
        var unidades = await s.Api.LerAsync<JsonElement>(s.Admin, $"/organizations/{orgBase}/business-units");
        var donos = orgs.EnumerateArray().Count(o => o.TryGetProperty("taxId", out var t) && t.GetString() == Cnpj3)
            + unidades.EnumerateArray().Count(u => u.TryGetProperty("taxId", out var t) && t.GetString() == Cnpj3);
        Assert.Equal(1, donos);
    }

    [Fact]
    public async Task Alteracoes_simultaneas_de_cnpj_entre_organizacoes_e_unidades_nunca_deixam_duas_estruturas_com_o_mesmo_cnpj()
    {
        var s = await MontarAsync("rn01-conc2");
        await using var servidor = s.Api;
        var orgA = await IdAsync(await OrgAsync(s, null));
        var orgB = await IdAsync(await OrgAsync(s, null));
        var unidadeB = await IdAsync(await UnidadeAsync(s, orgB, null));

        var a = s.Api.EnviarAsync(s.Admin, HttpMethod.Put, $"/organizations/{orgA}", new { name = "Org A", taxId = Cnpj2 });
        var b = s.Api.EnviarAsync(s.Admin, HttpMethod.Put, $"/business-units/{unidadeB}", new { name = "Un B", kind = "Branch", taxId = Cnpj2 });
        var c = s.Api.EnviarAsync(s.Admin, HttpMethod.Put, $"/organizations/{orgB}", new { name = "Org B", taxId = Cnpj2 });
        var respostas = await Task.WhenAll(a, b, c);
        try
        {
            Assert.Equal(1, respostas.Count(r => r.StatusCode == HttpStatusCode.OK));
            Assert.Equal(2, respostas.Count(r => r.StatusCode == HttpStatusCode.Conflict));
        }
        finally
        {
            foreach (var r in respostas)
            {
                r.Dispose();
            }
        }
    }

    // ---------------------------------------------------------------- H06-UI-09

    private async Task<(Guid Alvo, Guid Org, Guid UnidadeA, Guid UnidadeB)> AlvoComDoisVinculosAsync(Cena s)
    {
        var uA = await s.C.CriarUnidadeAsync(s.C.OrganizacaoId, "Un A " + Sufixo());
        var uB = await s.C.CriarUnidadeAsync(s.C.OrganizacaoId, "Un B " + Sufixo());
        var alvo = await banco.CriarUsuarioAsync(s.C.Tenant, s.C.OrganizacaoId, Role.Attendant);
        return (alvo.Id, s.C.OrganizacaoId, uA, uB);
    }

    private static async Task<Guid> VincularAsync(Cena s, Guid usuario, Guid org, Guid unidade)
    {
        using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/users/{usuario}/structure-links", new { organizationId = org, businessUnitId = unidade });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        return (await CorpoAsync(r)).GetProperty("id").GetGuid();
    }

    private static async Task<int> VinculosAsync(Cena s, Guid usuario)
    {
        var lista = await s.Api.LerAsync<JsonElement>(s.Admin, $"/users/{usuario}/structure-links");
        return lista.GetArrayLength();
    }

    [Fact]
    public async Task Operacoes_sensiveis_de_usuario_sao_recusadas_sem_confirmacao_ou_sem_o_motivo_obrigatorio_e_nada_muda()
    {
        var s = await MontarAsync("ui09-corpo");
        await using var servidor = s.Api;
        var alvo = await banco.CriarUsuarioAsync(s.C.Tenant, s.C.OrganizacaoId, Role.Attendant);
        using var sem = ApiTestSupport.SemConfirmacaoAutomatica(); // este teste prova a própria exigência: nada é completado

        // Desativação: confirmação E motivo.
        Assert.Equal(HttpStatusCode.BadRequest, await s.Api.StatusAsync(s.Admin, HttpMethod.Post, $"/users/{alvo.Id}/deactivate"));
        Assert.Equal(HttpStatusCode.BadRequest, await s.Api.StatusAsync(s.Admin, HttpMethod.Post, $"/users/{alvo.Id}/deactivate", new { confirmed = false, reason = "x" }));
        Assert.Equal(HttpStatusCode.BadRequest, await s.Api.StatusAsync(s.Admin, HttpMethod.Post, $"/users/{alvo.Id}/deactivate", new { confirmed = true }));
        Assert.Equal(HttpStatusCode.BadRequest, await s.Api.StatusAsync(s.Admin, HttpMethod.Post, $"/users/{alvo.Id}/deactivate", new { confirmed = true, reason = "   " }));
        Assert.Equal(HttpStatusCode.BadRequest, await s.Api.StatusAsync(s.Admin, HttpMethod.Post, $"/users/{alvo.Id}/deactivate", new { confirmed = true, reason = "saiu da empresa por decisão própria" })); // texto livre: recusado (motivos são códigos predefinidos)
        var detalhe = await s.Api.LerAsync<JsonElement>(s.Admin, $"/users/{alvo.Id}");
        Assert.Equal("Active", detalhe.GetProperty("status").GetString());

        // Alteração de perfil e retirada de vínculo com a organização: confirmação E motivo.
        var rotaPerfil = $"/organizations/{s.C.OrganizacaoId}/users/{alvo.Id}/role";
        Assert.Equal(HttpStatusCode.BadRequest, await s.Api.StatusAsync(s.Admin, HttpMethod.Put, rotaPerfil, new { role = "Manager" }));
        Assert.Equal(HttpStatusCode.BadRequest, await s.Api.StatusAsync(s.Admin, HttpMethod.Put, rotaPerfil, new { role = "Manager", confirmed = true }));
        Assert.Equal(HttpStatusCode.BadRequest, await s.Api.StatusAsync(s.Admin, HttpMethod.Delete, rotaPerfil));
        Assert.Equal(HttpStatusCode.BadRequest, await s.Api.StatusAsync(s.Admin, HttpMethod.Delete, rotaPerfil + "?confirmed=true"));

        // Permissões: confirmação E motivo (conceder, retirar a personalização e restaurar).
        Assert.Equal(HttpStatusCode.BadRequest, await s.Api.StatusAsync(s.Admin, HttpMethod.Put, $"/users/{alvo.Id}/permissions", new { organizationId = s.C.OrganizacaoId, permission = "QueueRead", effect = "Deny" }));
        Assert.Equal(HttpStatusCode.BadRequest, await s.Api.StatusAsync(s.Admin, HttpMethod.Delete, $"/users/{alvo.Id}/permissions?permission=QueueRead&organizationId={s.C.OrganizacaoId}&confirmed=true"));
        Assert.Equal(HttpStatusCode.BadRequest, await s.Api.StatusAsync(s.Admin, HttpMethod.Post, $"/users/{alvo.Id}/permissions/reset", new { allScopes = true, confirmed = true }));

        // Revogar sessões: confirmação (motivo opcional).
        var rotaSessoes = $"/organizations/{s.C.OrganizacaoId}/users/{alvo.Id}/sessions/revoke";
        _ = await IaBimeta.IntegrationTests.Embedded.EmbeddedTestSupport.EntregarAuditoriaAsync(s.Api, s.C.Tenant.TenantId); // BL-60 (07.1 B1): descarrega a outbox do preparo; a contagem abaixo e so das operacoes deste teste
        Assert.Equal(HttpStatusCode.BadRequest, await s.Api.StatusAsync(s.Admin, HttpMethod.Post, rotaSessoes));
        Assert.Equal(HttpStatusCode.OK, await s.Api.StatusAsync(s.Admin, HttpMethod.Post, rotaSessoes, new { confirmed = true }));

        // Com confirmação e motivo, a operação acontece e a CONFIRMAÇÃO entra na trilha com o motivo.
        Assert.Equal(HttpStatusCode.NoContent, await s.Api.StatusAsync(s.Admin, HttpMethod.Post, $"/users/{alvo.Id}/deactivate", new { confirmed = true, reason = "saiu-da-empresa" }));
        // H06-UI-09 (atomicidade): o registro nasceu na transação da operação (outbox) e chega à trilha na entrega do Worker.
        Assert.Equal(4, await IaBimeta.IntegrationTests.Embedded.EmbeddedTestSupport.EntregarAuditoriaAsync(s.Api, s.C.Tenant.TenantId)); // BL-60: sessoes e desativacao, cada uma com o evento principal E a confirmacao (distintos, ambos legitimos)
        var trilha = await s.C.AuditoriaAsync("identity.user.deactivate.confirmed", alvo.Id.ToString());
        Assert.Equal("saiu-da-empresa", Assert.Single(trilha).Reason);
    }


    [Fact]
    public async Task O_motivo_e_um_codigo_predefinido_pertinente_a_operacao_texto_livre_ou_codigo_de_outra_operacao_e_recusado_e_nada_muda()
    {
        var s = await MontarAsync("ui09-codigos");
        await using var servidor = s.Api;
        var alvo = await banco.CriarUsuarioAsync(s.C.Tenant, s.C.OrganizacaoId, Role.Attendant);
        using var sem = ApiTestSupport.SemConfirmacaoAutomatica();
        var rotaPerfil = $"/organizations/{s.C.OrganizacaoId}/users/{alvo.Id}/role";
        var rotaSessoes = $"/organizations/{s.C.OrganizacaoId}/users/{alvo.Id}/sessions/revoke";

        // Texto livre, caixa diferente, espaços internos e código inexistente: recusados em todas as operações.
        foreach (var invalido in new[] { "saiu da empresa", "SAIU-DA-EMPRESA", "inexistente", "<script>" })
        {
            Assert.Equal(HttpStatusCode.BadRequest, await s.Api.StatusAsync(s.Admin, HttpMethod.Post, $"/users/{alvo.Id}/deactivate", new { confirmed = true, reason = invalido }));
            Assert.Equal(HttpStatusCode.BadRequest, await s.Api.StatusAsync(s.Admin, HttpMethod.Post, rotaSessoes, new { confirmed = true, reason = invalido })); // mesmo onde o motivo é opcional: se informado, tem de ser válido
        }

        // Código válido de OUTRA operação: recusado (a lista é por operação).
        Assert.Equal(HttpStatusCode.BadRequest, await s.Api.StatusAsync(s.Admin, HttpMethod.Post, $"/users/{alvo.Id}/deactivate", new { confirmed = true, reason = "aparelho-perdido" }));
        Assert.Equal(HttpStatusCode.BadRequest, await s.Api.StatusAsync(s.Admin, HttpMethod.Put, rotaPerfil, new { role = "Manager", confirmed = true, reason = "saiu-da-empresa" }));
        Assert.Equal(HttpStatusCode.BadRequest, await s.Api.StatusAsync(s.Admin, HttpMethod.Put, $"/users/{alvo.Id}/permissions", new { organizationId = s.C.OrganizacaoId, permission = "QueueRead", effect = "Deny", confirmed = true, reason = "saiu-da-empresa" }));
        Assert.Equal("Active", (await s.Api.LerAsync<JsonElement>(s.Admin, $"/users/{alvo.Id}")).GetProperty("status").GetString());

        _ = await IaBimeta.IntegrationTests.Embedded.EmbeddedTestSupport.EntregarAuditoriaAsync(s.Api, s.C.Tenant.TenantId); // BL-60 (07.1 B1): descarrega a outbox do preparo (as recusas acima nao deixam linha)
        // Os códigos da lista de cada operação são aceitos; sessões aceita também a ausência (motivo opcional).
        Assert.Equal(HttpStatusCode.OK, await s.Api.StatusAsync(s.Admin, HttpMethod.Post, rotaSessoes, new { confirmed = true, reason = "aparelho-perdido" }));
        Assert.Equal(HttpStatusCode.OK, await s.Api.StatusAsync(s.Admin, HttpMethod.Post, rotaSessoes, new { confirmed = true }));
        Assert.Equal(HttpStatusCode.NoContent, await s.Api.StatusAsync(s.Admin, HttpMethod.Put, rotaPerfil, new { role = "Manager", confirmed = true, reason = "mudanca-de-funcao" }));
        Assert.Equal(HttpStatusCode.NoContent, await s.Api.StatusAsync(s.Admin, HttpMethod.Put, $"/users/{alvo.Id}/permissions", new { organizationId = s.C.OrganizacaoId, permission = "QueueRead", effect = "Deny", confirmed = true, reason = "reducao-de-acesso" }));
        Assert.Equal(HttpStatusCode.NoContent, await s.Api.StatusAsync(s.Admin, HttpMethod.Post, $"/users/{alvo.Id}/deactivate", new { confirmed = true, reason = "erro-de-cadastro" }));

        // O que vai à trilha é o CÓDIGO.
        Assert.Equal(10, await IaBimeta.IntegrationTests.Embedded.EmbeddedTestSupport.EntregarAuditoriaAsync(s.Api, s.C.Tenant.TenantId)); // BL-60: sessoes (2), perfil, permissao e desativacao, cada uma com o evento principal E a confirmacao; recusadas nao deixam registro
        Assert.Equal("erro-de-cadastro", Assert.Single(await s.C.AuditoriaAsync("identity.user.deactivate.confirmed", alvo.Id.ToString())).Reason);
        Assert.Equal("mudanca-de-funcao", Assert.Single(await s.C.AuditoriaAsync("identity.user.role.change.confirmed", alvo.Id.ToString())).Reason);
        Assert.Equal("reducao-de-acesso", Assert.Single(await s.C.AuditoriaAsync("identity.user.permission.set.confirmed", alvo.Id.ToString())).Reason);
    }

    [Fact]
    public async Task Remover_vinculo_exige_confirmacao_e_so_o_ultimo_da_organizacao_que_amplia_o_acesso_exige_motivo_e_fica_na_auditoria()
    {
        var s = await MontarAsync("ui09-vinculo");
        await using var servidor = s.Api;
        var (alvo, org, uA, uB) = await AlvoComDoisVinculosAsync(s);
        var vA = await VincularAsync(s, alvo, org, uA);
        var vB = await VincularAsync(s, alvo, org, uB);
        using var sem = ApiTestSupport.SemConfirmacaoAutomatica();
        _ = await IaBimeta.IntegrationTests.Embedded.EmbeddedTestSupport.EntregarAuditoriaAsync(s.Api, s.C.Tenant.TenantId); // BL-60 (07.1 B1): descarrega a outbox do preparo; a contagem abaixo e so das remocoes

        // Sem confirmação: recusado, nada muda.
        Assert.Equal(HttpStatusCode.BadRequest, await s.Api.StatusAsync(s.Admin, HttpMethod.Delete, $"/users/{alvo}/structure-links/{vA}"));
        Assert.Equal(2, await VinculosAsync(s, alvo));

        // Há outro vínculo: remover RESTRINGE menos, mas o acesso continua restrito: confirmação basta, motivo não.
        Assert.Equal(HttpStatusCode.NoContent, await s.Api.StatusAsync(s.Admin, HttpMethod.Delete, $"/users/{alvo}/structure-links/{vA}?confirmed=true"));
        Assert.Equal(1, await VinculosAsync(s, alvo));

        // É o ÚLTIMO: amplia o acesso para a organização inteira. Sem motivo (decidido pelo estado de agora), recusado.
        Assert.Equal(HttpStatusCode.BadRequest, await s.Api.StatusAsync(s.Admin, HttpMethod.Delete, $"/users/{alvo}/structure-links/{vB}?confirmed=true"));
        Assert.Equal(HttpStatusCode.BadRequest, await s.Api.StatusAsync(s.Admin, HttpMethod.Delete, $"/users/{alvo}/structure-links/{vB}?confirmed=true&reason=%20%20"));
        Assert.Equal(1, await VinculosAsync(s, alvo));

        Assert.Equal(HttpStatusCode.NoContent, await s.Api.StatusAsync(s.Admin, HttpMethod.Delete, $"/users/{alvo}/structure-links/{vB}?confirmed=true&reason=reorganizacao"));
        Assert.Equal(0, await VinculosAsync(s, alvo));
        // O evento direto distingue o último vínculo, SEM texto livre; o motivo vai no registro da confirmação, que nasceu na transação da remoção (outbox) e chega à trilha na entrega.
        Assert.Equal(4, await IaBimeta.IntegrationTests.Embedded.EmbeddedTestSupport.EntregarAuditoriaAsync(s.Api, s.C.Tenant.TenantId)); // BL-60: a 1.a remocao (principal e confirmacao, sem motivo) e a da ultima (principal e confirmacao)
        Assert.Null(Assert.Single(await s.C.AuditoriaAsync("identity.structure-link.remove-last", alvo.ToString())).Reason);
        Assert.Equal("reorganizacao", Assert.Single(await s.C.AuditoriaAsync("identity.structure-link.remove-last.confirmed", alvo.ToString())).Reason);
        Assert.Null(Assert.Single(await s.C.AuditoriaAsync("identity.structure-link.remove.confirmed", alvo.ToString())).Reason);
    }

    [Fact]
    public async Task Duas_remocoes_simultaneas_com_confirmacao_e_sem_motivo_nunca_removem_o_ultimo_vinculo_sem_o_motivo()
    {
        var s = await MontarAsync("ui09-conc");
        await using var servidor = s.Api;
        var (alvo, org, uA, uB) = await AlvoComDoisVinculosAsync(s);
        var vA = await VincularAsync(s, alvo, org, uA);
        var vB = await VincularAsync(s, alvo, org, uB);
        using var sem = ApiTestSupport.SemConfirmacaoAutomatica();

        // A interface classificou as duas como "só restringe menos" (havia 2). No banco, a segunda a entrar na trava encontra o ÚLTIMO e exige o motivo: o estado transacional decide, não a classificação anterior.
        var r1 = s.Api.EnviarAsync(s.Admin, HttpMethod.Delete, $"/users/{alvo}/structure-links/{vA}?confirmed=true");
        var r2 = s.Api.EnviarAsync(s.Admin, HttpMethod.Delete, $"/users/{alvo}/structure-links/{vB}?confirmed=true");
        var respostas = await Task.WhenAll(r1, r2);
        try
        {
            Assert.Equal(1, respostas.Count(r => r.StatusCode == HttpStatusCode.NoContent));
            Assert.Equal(1, respostas.Count(r => r.StatusCode == HttpStatusCode.BadRequest));
        }
        finally
        {
            foreach (var r in respostas)
            {
                r.Dispose();
            }
        }

        Assert.Equal(1, await VinculosAsync(s, alvo)); // o último continua: ninguém ganhou a organização inteira sem informar o motivo
    }
}
