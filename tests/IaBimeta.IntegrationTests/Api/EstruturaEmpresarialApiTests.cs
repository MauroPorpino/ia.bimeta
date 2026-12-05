using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IaBimeta.Identity.Domain;
using IaBimeta.IntegrationTests.Conversations;
using IaBimeta.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// Etapa 06: a estrutura empresarial pela API REAL (HTTP, PostgreSQL real): empresa simples, setor direto na organização, dados cadastrais e CNPJ, desativação hierárquica com motivo, última organização ativa, abrangência
/// dos setores, isolamento entre tenants, vínculos de usuário, mapeamentos externos (zeros à esquerda, ambiguidade, conexões distintas) e o gate operacional.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class EstruturaEmpresarialApiTests(PostgresFixture banco)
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

    private static string Sufixo() => Guid.NewGuid().ToString("N")[..6];

    private static async Task<Guid> CriarOrgAsync(Cena s, string nome, object? extra = null)
    {
        using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, "/organizations", extra ?? new { name = nome });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await CorpoAsync(r)).GetProperty("id").GetGuid();
    }

    private static async Task<Guid> CriarUnidadeAsync(Cena s, Guid org, string nome)
    {
        using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/organizations/{org}/business-units", new { name = nome, kind = "Branch" });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await CorpoAsync(r)).GetProperty("id").GetGuid();
    }

    private static async Task<Guid> CriarSetorAsync(Cena s, string rota, string nome)
    {
        using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, rota, new { name = nome });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await CorpoAsync(r)).GetProperty("id").GetGuid();
    }

    private static Task<HttpResponseMessage> StatusAsync(Cena s, string rota, bool ativo, string? motivo, bool confirmado = true) =>
        s.Api.EnviarAsync(s.Admin, HttpMethod.Post, rota + "/status", new { active = ativo, reason = motivo, confirmed = confirmado });

    // 1. Empresa simples, setor direto, dados cadastrais

    [Fact]
    public async Task Empresa_simples_sem_unidades_aceita_setor_direto_na_organizacao_e_recusa_nome_repetido()
    {
        var s = await MontarAsync("est-simples");
        await using var servidor = s.Api;
        var org = s.C.OrganizacaoId;

        var lista = await s.Api.LerAsync<JsonElement>(s.Admin, "/organizations");
        var item = lista.EnumerateArray().Single();
        Assert.Equal("BR", item.GetProperty("country").GetString());
        Assert.Equal("America/Sao_Paulo", item.GetProperty("timeZone").GetString());
        Assert.True(item.GetProperty("isActive").GetBoolean());
        Assert.True(item.GetProperty("isOperational").GetBoolean());

        var setorId = await CriarSetorAsync(s, $"/organizations/{org}/departments", "Financeiro");
        var setor = await s.Api.LerAsync<JsonElement>(s.Admin, $"/departments/{setorId}");
        Assert.Equal(JsonValueKind.Null, setor.GetProperty("businessUnitId").ValueKind);
        Assert.Equal(org, setor.GetProperty("organizationId").GetGuid());
        Assert.Equal("Own", setor.GetProperty("coverage").GetString());

        using var repetido = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/organizations/{org}/departments", new { name = "Financeiro" });
        Assert.Equal(HttpStatusCode.Conflict, repetido.StatusCode);

        var diretos = await s.Api.LerAsync<JsonElement>(s.Admin, $"/organizations/{org}/departments?directOnly=true");
        Assert.Single(diretos.EnumerateArray());

        // A unidade é opcional e o tipo também: o mesmo nome de setor pode existir DENTRO de uma unidade.
        var unidade = await CriarUnidadeAsync(s, org, "Loja Centro");
        _ = await CriarSetorAsync(s, $"/business-units/{unidade}/departments", "Financeiro");
        Assert.Equal(2, (await s.Api.LerAsync<JsonElement>(s.Admin, $"/organizations/{org}/departments")).GetArrayLength());
    }

    [Fact]
    public async Task Dados_cadastrais_cnpj_validacao_duplicidade_so_aviso_e_o_identificador_nunca_muda()
    {
        var s = await MontarAsync("est-cnpj");
        await using var servidor = s.Api;
        var org = s.C.OrganizacaoId;

        using var invalido = await s.Api.EnviarAsync(s.Admin, HttpMethod.Put, $"/organizations/{org}", new { name = "Org", taxId = "11222333000182" });
        Assert.Equal(HttpStatusCode.BadRequest, invalido.StatusCode);

        using var ok = await s.Api.EnviarAsync(s.Admin, HttpMethod.Put, $"/organizations/{org}", new { name = "Org Renomeada", legalName = "Org Ltda", taxId = "11.222.333/0001-81", country = "BR", timeZone = "America/Manaus", email = "a@org.com.br" });
        Assert.Equal(HttpStatusCode.OK, ok.StatusCode);
        var corpo = await CorpoAsync(ok);
        Assert.Equal(org, corpo.GetProperty("id").GetGuid());
        Assert.Equal("11222333000181", corpo.GetProperty("taxId").GetString());
        Assert.Equal("America/Manaus", corpo.GetProperty("timeZone").GetString());

        // H06-RN-01 (revisão da DE-E06-003 em 03/12/2026): a regra anterior permitia o mesmo CNPJ em outra estrutura, com aviso. Agora é RECUSADO (409), salvo organização e a própria matriz. Cobertura completa em CorrecoesFinaisDaEtapa06ApiTests.
        using var outra = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, "/organizations", new { name = "Filial jurídica " + Sufixo(), taxId = "11222333000181" });
        Assert.Equal(HttpStatusCode.Conflict, outra.StatusCode);
        Assert.Equal("TaxIdAlreadyRegistered", (await CorpoAsync(outra)).GetProperty("code").GetString());

        // Identificação estrangeira e fuso inválido.
        using var estrangeira = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, "/organizations", new { name = "Sucursal " + Sufixo(), country = "AR", taxId = "30-12345678-9" });
        Assert.Equal(HttpStatusCode.Created, estrangeira.StatusCode);
        using var fusoRuim = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, "/organizations", new { name = "Fuso " + Sufixo(), timeZone = "Marte/Olympus" });
        Assert.Equal(HttpStatusCode.BadRequest, fusoRuim.StatusCode);

        // Unidade sem tipo e com fuso próprio; o efetivo herda o da organização quando não informado.
        var unidade = await CriarUnidadeAsync(s, org, "U " + Sufixo());
        var u = await s.Api.LerAsync<JsonElement>(s.Admin, $"/business-units/{unidade}");
        Assert.Equal("America/Manaus", u.GetProperty("effectiveTimeZone").GetString());
        using var semTipo = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/organizations/{org}/business-units", new { name = "Sem tipo " + Sufixo() });
        Assert.Equal(HttpStatusCode.Created, semTipo.StatusCode);
        Assert.Equal("Unspecified", (await CorpoAsync(semTipo)).GetProperty("kind").GetString());

        // Alterações registradas.
        var historico = await s.Api.LerAsync<JsonElement>(s.Admin, $"/organizations/{org}/changes");
        Assert.Contains(historico.EnumerateArray(), h => h.GetProperty("action").GetString() == "update");
    }

    // 2. Desativação hierárquica

    [Fact]
    public async Task Desativacao_exige_motivo_e_confirmacao_bloqueia_os_subordinados_sem_altera_los_e_a_reativacao_preserva_o_desativado_individualmente()
    {
        var s = await MontarAsync("est-desat");
        await using var servidor = s.Api;
        var orgA = s.C.OrganizacaoId;
        _ = await CriarOrgAsync(s, "Outra " + Sufixo()); // a primeira não é a última ativa
        var u1 = await CriarUnidadeAsync(s, orgA, "U1");
        var u2 = await CriarUnidadeAsync(s, orgA, "U2");
        var d1 = await CriarSetorAsync(s, $"/business-units/{u1}/departments", "D1");

        using (var semMotivo = await StatusAsync(s, $"/organizations/{orgA}", false, null)) { Assert.Equal(HttpStatusCode.BadRequest, semMotivo.StatusCode); }
        using (var semConfirmar = await StatusAsync(s, $"/organizations/{orgA}", false, "teste", confirmado: false)) { Assert.Equal(HttpStatusCode.BadRequest, semConfirmar.StatusCode); }

        using (var u2Off = await StatusAsync(s, $"/business-units/{u2}", false, "Unidade fechada")) { Assert.Equal(HttpStatusCode.NoContent, u2Off.StatusCode); }
        using (var orgOff = await StatusAsync(s, $"/organizations/{orgA}", false, "Pausa operacional")) { Assert.Equal(HttpStatusCode.NoContent, orgOff.StatusCode); }

        // Cadastralmente ativos, operacionalmente bloqueados pela organização inativa.
        var u1Lida = await s.Api.LerAsync<JsonElement>(s.Admin, $"/business-units/{u1}");
        Assert.True(u1Lida.GetProperty("isActive").GetBoolean());
        Assert.False(u1Lida.GetProperty("isOperational").GetBoolean());
        var d1Lido = await s.Api.LerAsync<JsonElement>(s.Admin, $"/departments/{d1}");
        Assert.True(d1Lido.GetProperty("isActive").GetBoolean());
        Assert.False(d1Lido.GetProperty("isOperational").GetBoolean());

        // O gate operacional diz o mesmo (o que Sender, Agents, Workflows, Capabilities e Embedded consultam).
        await using (var escopo = banco.NovoEscopo())
        {
            var gate = escopo.ServiceProvider.GetRequiredService<IStructureOperationGate>();
            var bloqueado = await gate.GetAsync(s.C.Tenant.TenantId, orgA, u1, d1);
            Assert.False(bloqueado.IsOperational);
            Assert.Equal("organization", bloqueado.BlockedBy);
        }

        using (var reativar = await StatusAsync(s, $"/organizations/{orgA}", true, "Retomada")) { Assert.Equal(HttpStatusCode.NoContent, reativar.StatusCode); }
        Assert.True((await s.Api.LerAsync<JsonElement>(s.Admin, $"/business-units/{u1}")).GetProperty("isOperational").GetBoolean());
        Assert.True((await s.Api.LerAsync<JsonElement>(s.Admin, $"/departments/{d1}")).GetProperty("isOperational").GetBoolean());
        var u2Lida = await s.Api.LerAsync<JsonElement>(s.Admin, $"/business-units/{u2}");
        Assert.False(u2Lida.GetProperty("isActive").GetBoolean()); // desativada individualmente: continua inativa

        await using (var escopo = banco.NovoEscopo())
        {
            var gate = escopo.ServiceProvider.GetRequiredService<IStructureOperationGate>();
            var liberado = await gate.GetAsync(s.C.Tenant.TenantId, orgA, u1, d1);
            Assert.True(liberado.IsOperational);
            Assert.NotNull(liberado.OperationalSince); // corte: o que nasceu antes da reativação não é reprocessado automaticamente
            Assert.Equal("business-unit", (await gate.GetAsync(s.C.Tenant.TenantId, orgA, u2, null)).BlockedBy);
        }

        // Situação anterior e posterior, motivo e responsável ficam no histórico.
        var historico = await s.Api.LerAsync<JsonElement>(s.Admin, $"/organizations/{orgA}/changes");
        var desativacao = historico.EnumerateArray().Single(h => h.GetProperty("action").GetString() == "deactivate");
        Assert.Equal("active", desativacao.GetProperty("previous").GetString());
        Assert.Equal("inactive", desativacao.GetProperty("next").GetString());
        Assert.Equal("Pausa operacional", desativacao.GetProperty("reason").GetString());
        Assert.Equal(s.AdminCriado.Id, desativacao.GetProperty("actorUserId").GetGuid());
    }

    [Fact]
    public async Task A_ultima_organizacao_ativa_do_tenant_nao_pode_ser_desativada()
    {
        var s = await MontarAsync("est-ultima");
        await using var servidor = s.Api;

        using var r = await StatusAsync(s, $"/organizations/{s.C.OrganizacaoId}", false, "Tentativa");
        Assert.Equal(HttpStatusCode.Conflict, r.StatusCode);
        Assert.Equal("last-active-organization", (await CorpoAsync(r)).GetProperty("code").GetString());
        Assert.True((await s.Api.LerAsync<JsonElement>(s.Admin, $"/organizations/{s.C.OrganizacaoId}")).GetProperty("isActive").GetBoolean());
    }

    [Fact]
    public async Task Nao_se_cria_estrutura_sob_um_superior_inativo()
    {
        var s = await MontarAsync("est-pai-inativo");
        await using var servidor = s.Api;
        var orgB = await CriarOrgAsync(s, "B " + Sufixo());
        using (var off = await StatusAsync(s, $"/organizations/{orgB}", false, "fechada")) { Assert.Equal(HttpStatusCode.NoContent, off.StatusCode); }

        using var unidade = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/organizations/{orgB}/business-units", new { name = "U" });
        Assert.Equal(HttpStatusCode.Conflict, unidade.StatusCode);
        using var setor = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/organizations/{orgB}/departments", new { name = "S" });
        Assert.Equal(HttpStatusCode.Conflict, setor.StatusCode);
    }

    // 3. Abrangência dos setores

    [Fact]
    public async Task Abrangencia_do_setor_selecionada_centralizada_e_de_todo_o_tenant_com_auditoria_e_sem_cruzar_tenants()
    {
        var s = await MontarAsync("est-abrang");
        await using var servidor = s.Api;
        var orgA = s.C.OrganizacaoId;
        var orgB = await CriarOrgAsync(s, "B " + Sufixo());
        var u1 = await CriarUnidadeAsync(s, orgA, "U1");
        var u2 = await CriarUnidadeAsync(s, orgA, "U2");
        var central = await CriarSetorAsync(s, $"/organizations/{orgA}/departments", "Central de atendimento");

        // Compartilhado entre unidades da MESMA organização (selecionadas) e depois entre organizações.
        using (var sel = await s.Api.EnviarAsync(s.Admin, HttpMethod.Put, $"/departments/{central}/coverage", new { mode = "Selected", targets = new object[] { new { organizationId = orgA, businessUnitId = u1 }, new { organizationId = orgA, businessUnitId = u2 } } }))
        {
            Assert.Equal(HttpStatusCode.OK, sel.StatusCode);
            Assert.Equal(2, (await CorpoAsync(sel)).GetProperty("covered").GetArrayLength());
        }

        using (var entreOrgs = await s.Api.EnviarAsync(s.Admin, HttpMethod.Put, $"/departments/{central}/coverage", new { mode = "Selected", targets = new object[] { new { organizationId = orgA }, new { organizationId = orgB } } }))
        {
            Assert.Equal(HttpStatusCode.OK, entreOrgs.StatusCode);
        }

        // A listagem também traz as estruturas atendidas (a tela mostra o compartilhamento sem uma consulta por setor).
        var listados = await s.Api.LerAsync<JsonElement>(s.Admin, $"/departments?organizationId={orgA}");
        Assert.Equal(2, listados.EnumerateArray().Single(d => d.GetProperty("id").GetGuid() == central).GetProperty("covered").GetArrayLength());

        // Organização de OUTRO tenant: recusada (nunca compartilha entre tenants).
        var outro = await MontarAsync("est-abrang-x");
        await using var servidorOutro = outro.Api;
        using (var cruzado = await s.Api.EnviarAsync(s.Admin, HttpMethod.Put, $"/departments/{central}/coverage", new { mode = "Selected", targets = new object[] { new { organizationId = outro.C.OrganizacaoId } } }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, cruzado.StatusCode);
        }

        // Unidade que não pertence à organização informada.
        using (var incoerente = await s.Api.EnviarAsync(s.Admin, HttpMethod.Put, $"/departments/{central}/coverage", new { mode = "Selected", targets = new object[] { new { organizationId = orgB, businessUnitId = u1 } } }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, incoerente.StatusCode);
        }

        using (var todas = await s.Api.EnviarAsync(s.Admin, HttpMethod.Put, $"/departments/{central}/coverage", new { mode = "AllOrganization" }))
        {
            Assert.Equal(HttpStatusCode.OK, todas.StatusCode);
            Assert.Empty((await CorpoAsync(todas)).GetProperty("covered").EnumerateArray());
        }

        using (var tenantInteiro = await s.Api.EnviarAsync(s.Admin, HttpMethod.Put, $"/departments/{central}/coverage", new { mode = "AllTenant" }))
        {
            Assert.Equal(HttpStatusCode.OK, tenantInteiro.StatusCode);
        }

        using (var semLista = await s.Api.EnviarAsync(s.Admin, HttpMethod.Put, $"/departments/{central}/coverage", new { mode = "Selected", targets = Array.Empty<object>() }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, semLista.StatusCode);
        }

        var historico = await s.Api.LerAsync<JsonElement>(s.Admin, $"/departments/{central}/changes");
        Assert.True(historico.EnumerateArray().Count(h => h.GetProperty("action").GetString() == "coverage") >= 4);
    }

    // 4. Isolamento e permissões

    [Fact]
    public async Task Outro_tenant_nao_enxerga_a_estrutura_e_quem_nao_tem_a_permissao_especifica_nao_altera_a_situacao()
    {
        var s = await MontarAsync("est-iso");
        await using var servidor = s.Api;
        var outro = await MontarAsync("est-iso-x");
        await using var servidorOutro = outro.Api;
        var unidade = await CriarUnidadeAsync(s, s.C.OrganizacaoId, "U");

        using (var alheia = await outro.Api.EnviarAsync(outro.Admin, HttpMethod.Get, $"/organizations/{s.C.OrganizacaoId}")) { Assert.Equal(HttpStatusCode.NotFound, alheia.StatusCode); }
        using (var alheiaUnidade = await outro.Api.EnviarAsync(outro.Admin, HttpMethod.Get, $"/business-units/{unidade}")) { Assert.Equal(HttpStatusCode.NotFound, alheiaUnidade.StatusCode); }
        using (var tentativa = await outro.Api.EnviarAsync(outro.Admin, HttpMethod.Post, $"/business-units/{unidade}/status", new { active = false, reason = "x", confirmed = true })) { Assert.Equal(HttpStatusCode.NotFound, tentativa.StatusCode); }

        // O atendente lê a organização, mas não edita nem muda a situação.
        var atendente = await banco.CriarUsuarioAsync(s.C.Tenant, s.C.OrganizacaoId, Role.Attendant);
        var tokenAtendente = await s.Api.LoginAsync(atendente);
        using (var editar = await s.Api.EnviarAsync(tokenAtendente, HttpMethod.Put, $"/organizations/{s.C.OrganizacaoId}", new { name = "Invasão" })) { Assert.Equal(HttpStatusCode.Forbidden, editar.StatusCode); }
        using (var desativar = await s.Api.EnviarAsync(tokenAtendente, HttpMethod.Post, $"/business-units/{unidade}/status", new { active = false, reason = "x", confirmed = true })) { Assert.Equal(HttpStatusCode.Forbidden, desativar.StatusCode); }
        using (var criar = await s.Api.EnviarAsync(tokenAtendente, HttpMethod.Post, $"/organizations/{s.C.OrganizacaoId}/departments", new { name = "S" })) { Assert.Equal(HttpStatusCode.Forbidden, criar.StatusCode); }
        Assert.True((await s.Api.LerAsync<JsonElement>(s.Admin, $"/business-units/{unidade}")).GetProperty("isActive").GetBoolean());
    }

    // 5. Vínculos do usuário

    [Fact]
    public async Task Vinculos_do_usuario_com_unidade_e_setor_restringem_nao_concedem_e_nao_usam_licenca_extra()
    {
        var s = await MontarAsync("est-vinc");
        await using var servidor = s.Api;
        var orgA = s.C.OrganizacaoId;
        var orgB = await CriarOrgAsync(s, "B " + Sufixo());
        var u1 = await CriarUnidadeAsync(s, orgA, "U1");
        var s1 = await CriarSetorAsync(s, $"/business-units/{u1}/departments", "S1");
        var uB = await CriarUnidadeAsync(s, orgB, "UB");
        var atendente = await banco.CriarUsuarioAsync(s.C.Tenant, orgA, Role.Attendant);

        var usoAntes = (await s.Api.LerAsync<JsonElement>(s.Admin, "/users/usage")).GetProperty("seatsUsed").GetInt32();

        using var vinculoUnidade = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/users/{atendente.Id}/structure-links", new { organizationId = orgA, businessUnitId = u1 });
        Assert.Equal(HttpStatusCode.OK, vinculoUnidade.StatusCode);
        var vinculoId = (await CorpoAsync(vinculoUnidade)).GetProperty("id").GetGuid();
        using (var setor = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/users/{atendente.Id}/structure-links", new { organizationId = orgA, departmentId = s1 })) { Assert.Equal(HttpStatusCode.OK, setor.StatusCode); }

        // Idempotente.
        using (var repetido = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/users/{atendente.Id}/structure-links", new { organizationId = orgA, businessUnitId = u1 }))
        {
            Assert.Equal(vinculoId, (await CorpoAsync(repetido)).GetProperty("id").GetGuid());
        }

        Assert.Equal(2, (await s.Api.LerAsync<JsonElement>(s.Admin, $"/users/{atendente.Id}/structure-links")).GetArrayLength());

        // Uma única licença, qualquer que seja o número de vínculos.
        Assert.Equal(usoAntes, (await s.Api.LerAsync<JsonElement>(s.Admin, "/users/usage")).GetProperty("seatsUsed").GetInt32());

        // Recusas: unidade de outra organização; organização em que o usuário não tem perfil; sem unidade nem setor.
        using (var unidadeAlheia = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/users/{atendente.Id}/structure-links", new { organizationId = orgA, businessUnitId = uB })) { Assert.Equal(HttpStatusCode.BadRequest, unidadeAlheia.StatusCode); }
        using (var semPerfil = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/users/{atendente.Id}/structure-links", new { organizationId = orgB, businessUnitId = uB })) { Assert.Equal(HttpStatusCode.BadRequest, semPerfil.StatusCode); }
        using (var vazio = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/users/{atendente.Id}/structure-links", new { organizationId = orgA })) { Assert.Equal(HttpStatusCode.BadRequest, vazio.StatusCode); }

        // O próprio atendente não se vincula (nem se amplia).
        var tokenAtendente = await s.Api.LoginAsync(atendente);
        using (var proprio = await s.Api.EnviarAsync(tokenAtendente, HttpMethod.Post, $"/users/{atendente.Id}/structure-links", new { organizationId = orgA, businessUnitId = u1 })) { Assert.Equal(HttpStatusCode.Forbidden, proprio.StatusCode); }

        // Remover o vínculo não exclui o usuário.
        using (var remover = await s.Api.EnviarAsync(s.Admin, HttpMethod.Delete, $"/users/{atendente.Id}/structure-links/{vinculoId}")) { Assert.Equal(HttpStatusCode.NoContent, remover.StatusCode); }
        Assert.Single((await s.Api.LerAsync<JsonElement>(s.Admin, $"/users/{atendente.Id}/structure-links")).EnumerateArray());
        Assert.Equal("Active", (await s.Api.LerAsync<JsonElement>(s.Admin, $"/users/{atendente.Id}")).GetProperty("status").GetString());
    }

    // 6. Mapeamentos externos

    private static async Task<Guid> ConexaoAsync(Cena s, Guid org, string nome)
    {
        using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, "/embedded/connections", new
        {
            organizationId = org,
            name = nome,
            mode = "FullAttendant",
            provisioning = "MappedOnly",
            allowedOrigins = new[] { "https://erp.exemplo.com" },
            allowStartConversation = false,
        });
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await CorpoAsync(r)).GetProperty("id").GetGuid();
    }

    [Fact]
    public async Task Mapeamentos_codigo_como_texto_sem_ambiguidade_por_conexao_sem_criar_estrutura_nem_conceder_permissao()
    {
        var s = await MontarAsync("est-map");
        await using var servidor = s.Api;
        var org = s.C.OrganizacaoId;
        var orgB = await CriarOrgAsync(s, "B " + Sufixo());
        var u1 = await CriarUnidadeAsync(s, org, "U1");
        var u2 = await CriarUnidadeAsync(s, org, "U2");
        var d1 = await CriarSetorAsync(s, $"/business-units/{u1}/departments", "D1");
        var conexao = await ConexaoAsync(s, org, "ERP A " + Sufixo());
        var outraConexao = await ConexaoAsync(s, org, "ERP B " + Sufixo());
        var rota = $"/embedded/connections/{conexao}/structure-mappings";

        // Zeros à esquerda preservados (texto, nunca número).
        using var criado = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, rota, new { kind = "BusinessUnit", externalCode = "00123", businessUnitId = u1 });
        Assert.Equal(HttpStatusCode.Created, criado.StatusCode);
        var corpo = await CorpoAsync(criado);
        Assert.Equal("00123", corpo.GetProperty("externalCode").GetString());
        Assert.Equal(org, corpo.GetProperty("organizationId").GetGuid());
        Assert.Equal("00123", (await s.Api.LerAsync<JsonElement>(s.Admin, rota)).EnumerateArray().Single().GetProperty("externalCode").GetString());

        // "123" é OUTRO código (não equivale a "00123"); uuid e composto são aceitos.
        using (var semZeros = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, rota, new { kind = "BusinessUnit", externalCode = "123", businessUnitId = u2 })) { Assert.Equal(HttpStatusCode.Created, semZeros.StatusCode); }
        using (var composto = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, rota, new { kind = "Department", externalCode = "FIL-01/SET-" + Guid.NewGuid(), departmentId = d1 })) { Assert.Equal(HttpStatusCode.Created, composto.StatusCode); }

        // Ambiguidade na MESMA conexão: mesmo código para outra estrutura do tipo, ou segunda chave para a mesma estrutura.
        using (var codigoRepetido = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, rota, new { kind = "BusinessUnit", externalCode = "00123", businessUnitId = u2 })) { Assert.Equal(HttpStatusCode.Conflict, codigoRepetido.StatusCode); }
        using (var estruturaRepetida = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, rota, new { kind = "BusinessUnit", externalCode = "999", businessUnitId = u1 })) { Assert.Equal(HttpStatusCode.Conflict, estruturaRepetida.StatusCode); }

        // O mesmo código em OUTRA conexão é permitido.
        using (var emOutra = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/embedded/connections/{outraConexao}/structure-mappings", new { kind = "BusinessUnit", externalCode = "00123", businessUnitId = u2 })) { Assert.Equal(HttpStatusCode.Created, emOutra.StatusCode); }

        // Alvo incompatível com o tipo, estrutura inexistente, código com espaço nas pontas.
        using (var incompativel = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, rota, new { kind = "BusinessUnit", externalCode = "X1", departmentId = d1 })) { Assert.Equal(HttpStatusCode.BadRequest, incompativel.StatusCode); }
        using (var inexistente = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, rota, new { kind = "BusinessUnit", externalCode = "X2", businessUnitId = Guid.NewGuid() })) { Assert.Equal(HttpStatusCode.BadRequest, inexistente.StatusCode); }
        using (var espaco = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, rota, new { kind = "Organization", externalCode = " 7 ", organizationId = orgB })) { Assert.Equal(HttpStatusCode.BadRequest, espaco.StatusCode); }

        // Resolver: encontrado e operacional; estrutura inativa: encontrado, porém bloqueado; mapeamento desativado: não encontrado.
        var ok = await s.Api.LerAsync<JsonElement>(s.Admin, $"{rota}/resolve?kind=BusinessUnit&code=00123");
        Assert.True(ok.GetProperty("found").GetBoolean());
        Assert.True(ok.GetProperty("operational").GetBoolean());
        Assert.False((await s.Api.LerAsync<JsonElement>(s.Admin, $"{rota}/resolve?kind=BusinessUnit&code=123123")).GetProperty("found").GetBoolean()); // não cria estrutura nem aproxima

        using (var off = await StatusAsync(s, $"/business-units/{u1}", false, "Unidade fechada")) { Assert.Equal(HttpStatusCode.NoContent, off.StatusCode); }
        var bloqueada = await s.Api.LerAsync<JsonElement>(s.Admin, $"{rota}/resolve?kind=BusinessUnit&code=00123");
        Assert.True(bloqueada.GetProperty("found").GetBoolean());
        Assert.False(bloqueada.GetProperty("operational").GetBoolean());
        Assert.Equal("business-unit", bloqueada.GetProperty("blockedBy").GetString());

        var mapeamentoId = corpo.GetProperty("id").GetGuid();
        using (var desativar = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"{rota}/{mapeamentoId}/disable")) { Assert.Equal(HttpStatusCode.OK, desativar.StatusCode); }
        Assert.False((await s.Api.LerAsync<JsonElement>(s.Admin, $"{rota}/resolve?kind=BusinessUnit&code=00123")).GetProperty("found").GetBoolean());

        // Conexão desativada: nenhuma operação nova de mapeamento.
        using (var desativarConexao = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/embedded/connections/{conexao}/disable")) { Assert.Equal(HttpStatusCode.OK, desativarConexao.StatusCode); }
        using (var novo = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, rota, new { kind = "Organization", externalCode = "ORG-9", organizationId = orgB })) { Assert.Equal(HttpStatusCode.Conflict, novo.StatusCode); }

        // O atendente não administra mapeamentos (exige EmbedManage, do tenant).
        var atendente = await banco.CriarUsuarioAsync(s.C.Tenant, org, Role.Attendant);
        var tokenAtendente = await s.Api.LoginAsync(atendente);
        using (var negado = await s.Api.EnviarAsync(tokenAtendente, HttpMethod.Get, rota)) { Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode); }
    }

    [Fact]
    public async Task Mapeamentos_de_outro_tenant_nao_existem_para_quem_pede()
    {
        var s = await MontarAsync("est-map-iso");
        await using var servidor = s.Api;
        var outro = await MontarAsync("est-map-iso-x");
        await using var servidorOutro = outro.Api;
        var conexao = await ConexaoAsync(s, s.C.OrganizacaoId, "ERP " + Sufixo());

        using var r = await outro.Api.EnviarAsync(outro.Admin, HttpMethod.Get, $"/embedded/connections/{conexao}/structure-mappings");
        Assert.Equal(HttpStatusCode.NotFound, r.StatusCode);
    }
}
