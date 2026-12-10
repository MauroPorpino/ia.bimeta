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
/// As cinco ratificações empresariais de 30/11/2026 (Etapa 06), pela API REAL e PostgreSQL real. R01 setor compartilhado após a inativação da organização responsável; R02 última organização ativa (inclusive concorrente);
/// R03 remoção de vínculos que amplia o acesso (inclusive concorrente, com barreira determinística na trava); R04 abrangência AllTenant dinâmica e restrita ao tenant. A R05 (admissão descentralizada) é da Etapa 07 e
/// NÃO é implementada: o teste de R03 confirma que a limitação preventiva do BL-38 continua valendo.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class RatificacoesDaEtapa06ApiTests(PostgresFixture banco)
{
    private sealed record Cena(CenarioDeConversas C, ApiServer Api, string Admin);

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        return new Cena(c, api, await api.LoginAsync(await banco.CriarAdministradorDoTenantAsync(c.Tenant)));
    }

    private static string Sufixo() => Guid.NewGuid().ToString("N")[..6];

    private static async Task<Guid> IdAsync(HttpResponseMessage r, HttpStatusCode esperado = HttpStatusCode.Created)
    {
        Assert.Equal(esperado, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<Guid> OrgAsync(Cena s, string nome)
    {
        using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, "/organizations", new { name = nome + " " + Sufixo() });
        return await IdAsync(r);
    }

    private static async Task<Guid> UnidadeAsync(Cena s, Guid org, string nome)
    {
        using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/organizations/{org}/business-units", new { name = nome, kind = "Branch" });
        return await IdAsync(r);
    }

    private static async Task<Guid> SetorAsync(Cena s, Guid org, string nome)
    {
        using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/organizations/{org}/departments", new { name = nome });
        return await IdAsync(r);
    }

    private static async Task<HttpResponseMessage> StatusAsync(Cena s, string rota, bool ativo, string token = "") =>
        await s.Api.EnviarAsync(token.Length == 0 ? s.Admin : token, HttpMethod.Post, rota + "/status", new { active = ativo, reason = "Teste da ratificação", confirmed = true });

    private static async Task DefinirAbrangenciaAsync(Cena s, Guid setor, object corpo, HttpStatusCode esperado = HttpStatusCode.OK, string token = "")
    {
        using var r = await s.Api.EnviarAsync(token.Length == 0 ? s.Admin : token, HttpMethod.Put, $"/departments/{setor}/coverage", corpo);
        Assert.Equal(esperado, r.StatusCode);
    }

    private async Task<StructureOperationState> GateAsync(Cena s, Guid org, Guid? unidade, Guid? setor, TenantId? tenant = null)
    {
        await using var escopo = banco.NovoEscopo();
        return await escopo.ServiceProvider.GetRequiredService<IStructureOperationGate>().GetAsync(tenant ?? s.C.Tenant.TenantId, org, unidade, setor);
    }

    // ---------------------------------------------------------------- R01

    [Fact]
    public async Task R01_setor_compartilhado_A_atende_A_e_B_nunca_C_e_a_inativacao_de_A_so_bloqueia_as_operacoes_de_A()
    {
        var s = await MontarAsync("rat01");
        await using var servidor = s.Api;
        var a = s.C.OrganizacaoId;
        var b = await OrgAsync(s, "B");
        var c = await OrgAsync(s, "C");
        var unidadeDeB = await UnidadeAsync(s, b, "Loja B");
        var compartilhado = await SetorAsync(s, a, "Atendimento compartilhado");
        await DefinirAbrangenciaAsync(s, compartilhado, new { mode = "Selected", targets = new object[] { new { organizationId = a }, new { organizationId = b } } });

        // A, B e o setor ativos: opera em A e em B; C ativa, mas fora da abrangência, é negada.
        Assert.True((await GateAsync(s, a, null, compartilhado)).IsOperational);
        Assert.True((await GateAsync(s, b, null, compartilhado)).IsOperational);
        Assert.True((await GateAsync(s, b, unidadeDeB, compartilhado)).IsOperational);
        var foraDaAbrangencia = await GateAsync(s, c, null, compartilhado);
        Assert.False(foraDaAbrangencia.IsOperational);
        Assert.Equal("coverage", foraDaAbrangencia.BlockedBy);

        // A inativa e B ativa: A bloqueada; B preservada. O cadastro do setor, a propriedade e a abrangência não mudam.
        using (var off = await StatusAsync(s, $"/organizations/{a}", false)) { Assert.Equal(HttpStatusCode.NoContent, off.StatusCode); }
        Assert.Equal("organization", (await GateAsync(s, a, null, compartilhado)).BlockedBy);
        Assert.True((await GateAsync(s, b, null, compartilhado)).IsOperational);
        var setor = await s.Api.LerAsync<JsonElement>(s.Admin, $"/departments/{compartilhado}");
        Assert.True(setor.GetProperty("isActive").GetBoolean());
        Assert.Equal(a, setor.GetProperty("organizationId").GetGuid());
        Assert.Equal("Selected", setor.GetProperty("coverage").GetString());
        Assert.Equal(2, setor.GetProperty("covered").GetArrayLength());

        // Unidade atendida inativa: a operação nessa unidade é bloqueada; a organização atendida segue.
        using (var uOff = await StatusAsync(s, $"/business-units/{unidadeDeB}", false)) { Assert.Equal(HttpStatusCode.NoContent, uOff.StatusCode); }
        Assert.Equal("business-unit", (await GateAsync(s, b, unidadeDeB, compartilhado)).BlockedBy);
        Assert.True((await GateAsync(s, b, null, compartilhado)).IsOperational);
        using (var uOn = await StatusAsync(s, $"/business-units/{unidadeDeB}", true)) { Assert.Equal(HttpStatusCode.NoContent, uOn.StatusCode); }

        // A ativa e B inativa: A preservada (a organização de A é a última ativa? não: C e B existem) e B bloqueada.
        using (var aOn = await StatusAsync(s, $"/organizations/{a}", true)) { Assert.Equal(HttpStatusCode.NoContent, aOn.StatusCode); }
        using (var bOff = await StatusAsync(s, $"/organizations/{b}", false)) { Assert.Equal(HttpStatusCode.NoContent, bOff.StatusCode); }
        Assert.True((await GateAsync(s, a, null, compartilhado)).IsOperational);
        Assert.Equal("organization", (await GateAsync(s, b, null, compartilhado)).BlockedBy);

        // A e B inativas: nenhuma operação autorizada nesses contextos.
        using (var aOff2 = await StatusAsync(s, $"/organizations/{a}", false)) { Assert.Equal(HttpStatusCode.NoContent, aOff2.StatusCode); }
        Assert.False((await GateAsync(s, a, null, compartilhado)).IsOperational);
        Assert.False((await GateAsync(s, b, null, compartilhado)).IsOperational);

        // Reativação da responsável: A volta (com o corte da reativação) e o corte de B NÃO é movido por isso (nada de B é reprocessado por causa de A).
        using (var bOn = await StatusAsync(s, $"/organizations/{b}", true)) { Assert.Equal(HttpStatusCode.NoContent, bOn.StatusCode); }
        var bAntes = await GateAsync(s, b, null, compartilhado);
        using (var aOn2 = await StatusAsync(s, $"/organizations/{a}", true)) { Assert.Equal(HttpStatusCode.NoContent, aOn2.StatusCode); }
        var aDepois = await GateAsync(s, a, null, compartilhado);
        var bDepois = await GateAsync(s, b, null, compartilhado);
        Assert.True(aDepois.IsOperational);
        Assert.NotNull(aDepois.OperationalSince);
        Assert.Equal(bAntes.OperationalSince, bDepois.OperationalSince);

        // Setor inativo: ninguém opera, qualquer que seja a situação das organizações.
        using (var sOff = await StatusAsync(s, $"/departments/{compartilhado}", false)) { Assert.Equal(HttpStatusCode.NoContent, sOff.StatusCode); }
        Assert.Equal("department", (await GateAsync(s, a, null, compartilhado)).BlockedBy);
        Assert.Equal("department", (await GateAsync(s, b, null, compartilhado)).BlockedBy);
    }

    [Fact]
    public async Task R01_outro_tenant_e_usuario_sem_autorizacao_em_B_sao_negados_e_o_setor_exclusivo_nao_regride()
    {
        var s = await MontarAsync("rat01-iso");
        await using var servidor = s.Api;
        var outro = await MontarAsync("rat01-iso-x");
        await using var servidorOutro = outro.Api;
        var a = s.C.OrganizacaoId;
        var b = await OrgAsync(s, "B");
        var unidadeA = await UnidadeAsync(s, a, "Filial A");
        var compartilhado = await SetorAsync(s, a, "Compartilhado");
        await DefinirAbrangenciaAsync(s, compartilhado, new { mode = "Selected", targets = new object[] { new { organizationId = b } } });

        // Outro tenant: integralmente negado (a estrutura não existe para ele), mesmo com ids reais.
        Assert.Equal("not-found", (await GateAsync(s, a, null, compartilhado, outro.C.Tenant.TenantId)).BlockedBy);
        Assert.Equal("not-found", (await GateAsync(s, b, null, compartilhado, outro.C.Tenant.TenantId)).BlockedBy);

        // Usuário autorizado só em A: não alcança B, mesmo com B e o setor ativos (a abrangência do setor não concede acesso).
        var atendenteDeA = await banco.CriarUsuarioAsync(s.C.Tenant, a, Role.Attendant);
        var token = await s.Api.LoginAsync(atendenteDeA);
        using (var emB = await s.Api.EnviarAsync(token, HttpMethod.Get, $"/organizations/{b}")) { Assert.NotEqual(HttpStatusCode.OK, emB.StatusCode); }
        Assert.True((await GateAsync(s, b, null, compartilhado)).IsOperational); // o estado operacional existe; a autorização é outra camada

        // Setor exclusivo da unidade: inativar a unidade o bloqueia; a organização inativa o bloqueia (sem regressão).
        var exclusivo = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/business-units/{unidadeA}/departments", new { name = "Exclusivo " + Sufixo() });
        var setorExclusivo = await IdAsync(exclusivo);
        Assert.True((await GateAsync(s, a, unidadeA, setorExclusivo)).IsOperational);
        using (var uOff = await StatusAsync(s, $"/business-units/{unidadeA}", false)) { Assert.Equal(HttpStatusCode.NoContent, uOff.StatusCode); }
        Assert.Equal("business-unit", (await GateAsync(s, a, unidadeA, setorExclusivo)).BlockedBy);
    }

    // ---------------------------------------------------------------- R02

    [Fact]
    public async Task R02_a_unica_organizacao_ativa_nao_se_inativa_e_so_com_outra_ativa_ela_pode_ser_inativada()
    {
        var s = await MontarAsync("rat02");
        await using var servidor = s.Api;
        var a = s.C.OrganizacaoId;

        using (var unica = await StatusAsync(s, $"/organizations/{a}", false))
        {
            Assert.Equal(HttpStatusCode.Conflict, unica.StatusCode);
            Assert.Equal("last-active-organization", (await unica.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("code").GetString());
        }

        var b = await OrgAsync(s, "B");
        using (var comOutra = await StatusAsync(s, $"/organizations/{a}", false)) { Assert.Equal(HttpStatusCode.NoContent, comOutra.StatusCode); }
        using (var agoraUnica = await StatusAsync(s, $"/organizations/{b}", false)) { Assert.Equal(HttpStatusCode.Conflict, agoraUnica.StatusCode); }
        Assert.Equal(1, await AtivasAsync(s));

        // Isolamento: outro tenant tem a própria contagem e não é afetado.
        var outro = await MontarAsync("rat02-x");
        await using var servidorOutro = outro.Api;
        using (var dele = await outro.Api.EnviarAsync(outro.Admin, HttpMethod.Post, $"/organizations/{a}/status", new { active = false, reason = "x", confirmed = true })) { Assert.Equal(HttpStatusCode.NotFound, dele.StatusCode); }

        // A auditoria da inativação permitida foi preservada (situação anterior e posterior).
        var historico = await s.Api.LerAsync<JsonElement>(s.Admin, $"/organizations/{a}/changes");
        Assert.Contains(historico.EnumerateArray(), h => h.GetProperty("action").GetString() == "deactivate" && h.GetProperty("previous").GetString() == "active");
    }

    [Fact]
    public async Task R02_tentativas_concorrentes_de_inativar_as_duas_ultimas_organizacoes_nunca_deixam_o_tenant_sem_organizacao_ativa()
    {
        var s = await MontarAsync("rat02-conc");
        await using var servidor = s.Api;
        var a = s.C.OrganizacaoId;
        var b = await OrgAsync(s, "B");

        for (var rodada = 0; rodada < 6; rodada++)
        {
            var emA = StatusAsync(s, $"/organizations/{a}", false);
            var emB = StatusAsync(s, $"/organizations/{b}", false);
            var respostas = await Task.WhenAll(emA, emB);
            var aceitas = respostas.Count(r => r.StatusCode == HttpStatusCode.NoContent);
            var recusadas = respostas.Count(r => r.StatusCode == HttpStatusCode.Conflict);
            foreach (var r in respostas) { r.Dispose(); }

            Assert.Equal(1, aceitas); // exatamente uma passa (a trava do tenant serializa a contagem e a gravação)
            Assert.Equal(1, recusadas);
            Assert.Equal(1, await AtivasAsync(s)); // nunca zero

            // Reativa a inativada para a rodada seguinte.
            var inativa = (await s.Api.LerAsync<JsonElement>(s.Admin, $"/organizations/{a}")).GetProperty("isActive").GetBoolean() ? b : a;
            using var reativa = await StatusAsync(s, $"/organizations/{inativa}", true);
            Assert.Equal(HttpStatusCode.NoContent, reativa.StatusCode);
        }
    }

    private static async Task<int> AtivasAsync(Cena s) =>
        (await s.Api.LerAsync<JsonElement>(s.Admin, "/organizations")).EnumerateArray().Count(o => o.GetProperty("isActive").GetBoolean());

    // ---------------------------------------------------------------- R03

    /// <summary>Espera, olhando o banco, até haver <paramref name="quantas"/> sessões aguardando trava consultiva (as requisições estão paradas na trava de admissão).</summary>
    private Task AguardarEsperasPorTravaAsync(Cena s, int quantas) => BarreiraDaAdmissaoPorPid.AguardarEsperasAsync(s.C.Tenant.TenantId, quantas);

    [Fact]
    public async Task R03_remover_o_ultimo_vinculo_restritivo_amplia_o_acesso_e_so_quem_tem_a_organizacao_inteira_o_faz_com_auditoria_propria()
    {
        var s = await MontarAsync("rat03");
        await using var servidor = s.Api;
        var a = s.C.OrganizacaoId;
        var u1 = await UnidadeAsync(s, a, "Filial 01");
        var u2 = await UnidadeAsync(s, a, "Filial 02");
        var alvo = await banco.CriarUsuarioAsync(s.C.Tenant, a, Role.Attendant);
        var vinculo1 = await VincularAsync(s, alvo.Id, a, u1);

        // Administrador restrito à Filial 01 (OrganizationAdmin + vínculo): só administra dentro dela.
        var restrito = await banco.CriarUsuarioAsync(s.C.Tenant, a, Role.OrganizationAdmin);
        _ = await VincularAsync(s, restrito.Id, a, u1);
        var tokenRestrito = await s.Api.LoginAsync(restrito);

        // Remover o ÚLTIMO vínculo devolveria a organização inteira: negado ao restrito, estado intacto.
        using (var negado = await s.Api.EnviarAsync(tokenRestrito, HttpMethod.Delete, $"/users/{alvo.Id}/structure-links/{vinculo1}")) { Assert.Equal(HttpStatusCode.Forbidden, negado.StatusCode); }
        Assert.Single((await s.Api.LerAsync<JsonElement>(s.Admin, $"/users/{alvo.Id}/structure-links")).EnumerateArray());

        // Autopromoção: o restrito não remove o próprio último vínculo (também devolveria a organização inteira).
        var proprio = (await s.Api.LerAsync<JsonElement>(s.Admin, $"/users/{restrito.Id}/structure-links")).EnumerateArray().Single().GetProperty("id").GetGuid();
        using (var autopromocao = await s.Api.EnviarAsync(tokenRestrito, HttpMethod.Delete, $"/users/{restrito.Id}/structure-links/{proprio}")) { Assert.NotEqual(HttpStatusCode.NoContent, autopromocao.StatusCode); }
        Assert.Single((await s.Api.LerAsync<JsonElement>(s.Admin, $"/users/{restrito.Id}/structure-links")).EnumerateArray());

        // Fora da própria abrangência: o restrito à Filial 01 não vincula nem mexe na Filial 02.
        using (var fora = await s.Api.EnviarAsync(tokenRestrito, HttpMethod.Post, $"/users/{alvo.Id}/structure-links", new { organizationId = a, businessUnitId = u2 })) { Assert.Equal(HttpStatusCode.Forbidden, fora.StatusCode); }

        // Limitação preventiva do BL-38 (Ratificação 05, Etapa 07): o restrito não admite nem cria usuário na organização onde é restrito.
        // 07.1 B1 (TC-18): a prova antiga enviava um corpo INVÁLIDO ({ name, email }, sem role) e só exigia "diferente de 201", então passaria também por 400. A prova forte é a do helper: corpo válido e 403 pela regra de alcance.
        await ProvarLimitacaoPreventivaDoBl38Async(s, tokenRestrito, restrito.Id, a);

        // Restringir mais não amplia: o restrito pode vincular o alvo à própria Filial 01 mesmo (idempotente) e quem tem a organização inteira remove o último com auditoria PRÓPRIA.
        using (var geral = await s.Api.EnviarAsync(s.Admin, HttpMethod.Delete, $"/users/{alvo.Id}/structure-links/{vinculo1}")) { Assert.Equal(HttpStatusCode.NoContent, geral.StatusCode); }
        _ = await IaBimeta.IntegrationTests.Embedded.EmbeddedTestSupport.EntregarAuditoriaAsync(s.Api, s.C.Tenant.TenantId); // BL-60: o sucesso sai pela outbox, entregue pelo Worker
        Assert.Contains(await s.C.AuditoriaAsync("identity.structure-link.remove-last", alvo.Id.ToString()), e => e.Outcome == AuditOutcome.Success);
        Assert.Contains(await s.C.AuditoriaAsync("identity.structure-link.remove", alvo.Id.ToString()), e => e.Outcome == AuditOutcome.Denied);
    }

    /// <summary>
    /// A fotografia do que o tenant guarda nas tabelas que uma admissão tocaria (usuários, concessões, ajustes, vínculos de estrutura, tokens, sessões e a outbox de auditoria do Identity). Comparar antes e depois de uma
    /// operação recusada prova que NADA ficou persistido, em vez de confiar só no status HTTP.
    /// </summary>
    private static async Task<string> FotografiaDoTenantAsync(Guid tenant)
    {
        await using var conexao = new NpgsqlConnection(TestDatabase.ConnectionString);
        await conexao.OpenAsync();
        var tabelas = new[] { "users", "user_organization_grants", "user_permission_overrides", "user_structure_links", "password_reset_tokens", "sessions", "audit_outbox" };
        var partes = new List<string>();
        foreach (var tabela in tabelas)
        {
            await using var comando = new NpgsqlCommand($"SELECT count(*) FROM identity.{tabela} WHERE tenant_id = @t", conexao);
            comando.Parameters.AddWithValue("t", tenant);
            partes.Add($"{tabela}={(long)(await comando.ExecuteScalarAsync())!}");
        }

        return string.Join(";", partes);
    }

    private static async Task<long> UsuariosComEmailAsync(Guid tenant, string email)
    {
        await using var conexao = new NpgsqlConnection(TestDatabase.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand("SELECT count(*) FROM identity.users WHERE tenant_id = @t AND email = @e", conexao);
        comando.Parameters.AddWithValue("t", tenant);
        comando.Parameters.AddWithValue("e", email);
        return (long)(await comando.ExecuteScalarAsync())!;
    }

    /// <summary>
    /// TC-18 (07.1 B1): a limitação preventiva do BL-38 provada com CORPO VÁLIDO. O mesmo corpo (e-mail, nome, perfil, idioma) que o administrador da organização inteira consegue enviar (201, controle) é recusado com 403 quando quem envia é
    /// restrito por vínculos; a recusa vem da regra de alcance da concessão (negação auditada sobre o recurso "user", sem recurso informado), não de falta de UserManage (que seria sobre "organization"); e nada é persistido
    /// (nem usuário, nem concessão, nem vínculo, nem token, nem sessão, nem registro na outbox de auditoria, nem evento de sucesso na trilha).
    /// </summary>
    private static async Task ProvarLimitacaoPreventivaDoBl38Async(Cena s, string tokenRestrito, Guid restritoId, Guid organizacao)
    {
        var tenant = s.C.Tenant.TenantId.Value;
        var rota = $"/organizations/{organizacao}/users/admissions";

        // Controle 1: o corpo ANTIGO do teste ({ name, email }, sem role) é inválido para qualquer autoridade: o administrador da organização inteira também recebe 400. Era isso que fazia o teste antigo passar por 400.
        using (var corpoAntigo = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, rota, new { name = "Novo", email = $"antigo-{Sufixo()}@teste.local" }))
        {
            Assert.Equal(HttpStatusCode.BadRequest, corpoAntigo.StatusCode);
        }

        // Controle 2: o corpo VÁLIDO é aceito por quem tem a organização inteira (a recusa abaixo, portanto, não vem do corpo).
        var corpoValido = (string email) => new { email, displayName = "Novo usuário", role = "Attendant", preferredLocale = "pt-BR" };
        using (var controle = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, rota, corpoValido($"controle-{Sufixo()}@teste.local")))
        {
            Assert.Equal(HttpStatusCode.Created, controle.StatusCode);
        }

        var emailRecusado = $"novo-{Sufixo()}@teste.local";
        var antes = await FotografiaDoTenantAsync(tenant);

        using var admissao = await s.Api.EnviarAsync(tokenRestrito, HttpMethod.Post, rota, corpoValido(emailRecusado));
        Assert.Equal(HttpStatusCode.Forbidden, admissao.StatusCode);
        var problema = await admissao.Content.ReadFromJsonAsync<JsonElement>();
        Assert.Equal(403, problema.GetProperty("status").GetInt32());
        Assert.Equal("Acesso negado", problema.GetProperty("title").GetString());

        // Nada persistido.
        Assert.Equal(antes, await FotografiaDoTenantAsync(tenant));
        Assert.Equal(0, await UsuariosComEmailAsync(tenant, emailRecusado));

        // A causa está na trilha: negação do restrito sobre o recurso "user" (regra de alcance), nunca sobre a organização (falta de UserManage), e nenhum sucesso dele.
        var doRestrito = (await s.C.AuditoriaAsync("identity.user.admit")).Where(e => e.ActorUserId == restritoId).ToList();
        var negacao = Assert.Single(doRestrito, e => e.Outcome == AuditOutcome.Denied);
        Assert.Equal("user", negacao.ResourceType);
        Assert.Null(negacao.ResourceId);
        Assert.DoesNotContain(doRestrito, e => e.Outcome == AuditOutcome.Success);
        Assert.DoesNotContain(doRestrito, e => e.ResourceType == "organization");
    }

    [Fact]
    public async Task TC18_limitacao_preventiva_do_BL38_com_corpo_valido_e_403_pela_regra_de_alcance_sem_nada_persistido()
    {
        var s = await MontarAsync("rat03-tc18");
        await using var servidor = s.Api;
        var a = s.C.OrganizacaoId;
        var u1 = await UnidadeAsync(s, a, "Filial 01");
        var restrito = await banco.CriarUsuarioAsync(s.C.Tenant, a, Role.OrganizationAdmin);
        _ = await VincularAsync(s, restrito.Id, a, u1);
        var tokenRestrito = await s.Api.LoginAsync(restrito);

        await ProvarLimitacaoPreventivaDoBl38Async(s, tokenRestrito, restrito.Id, a);
    }

    [Fact]
    public async Task R03_a_ausencia_de_vinculos_e_a_organizacao_inteira_so_para_quem_ja_foi_autorizado_nela()
    {
        var s = await MontarAsync("rat03-aus");
        await using var servidor = s.Api;
        var a = s.C.OrganizacaoId;
        var b = await OrgAsync(s, "B");
        var atendenteDeA = await banco.CriarUsuarioAsync(s.C.Tenant, a, Role.Attendant); // sem vínculos: organização A inteira
        var token = await s.Api.LoginAsync(atendenteDeA);

        // Sem vínculo, enxerga A inteira, mas a ausência de vínculo não abre B.
        using (var emA = await s.Api.EnviarAsync(token, HttpMethod.Get, $"/organizations/{a}")) { Assert.Equal(HttpStatusCode.OK, emA.StatusCode); }
        using (var emB = await s.Api.EnviarAsync(token, HttpMethod.Get, $"/organizations/{b}")) { Assert.NotEqual(HttpStatusCode.OK, emB.StatusCode); }

        // Vincular exige a concessão prévia na organização (o vínculo restringe, nunca concede).
        using (var semConcessao = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/users/{atendenteDeA.Id}/structure-links", new { organizationId = b })) { Assert.Equal(HttpStatusCode.BadRequest, semConcessao.StatusCode); }
    }

    [Fact]
    public async Task R03_dois_administradores_restritos_removendo_ao_mesmo_tempo_os_dois_ultimos_vinculos_nunca_deixam_o_usuario_com_a_organizacao_inteira()
    {
        var s = await MontarAsync("rat03-conc");
        await using var servidor = s.Api;
        var a = s.C.OrganizacaoId;
        var u1 = await UnidadeAsync(s, a, "Filial 01");
        var u2 = await UnidadeAsync(s, a, "Filial 02");
        var alvo = await banco.CriarUsuarioAsync(s.C.Tenant, a, Role.Attendant);
        var l1 = await VincularAsync(s, alvo.Id, a, u1);
        var l2 = await VincularAsync(s, alvo.Id, a, u2);
        var adminU1 = await banco.CriarUsuarioAsync(s.C.Tenant, a, Role.OrganizationAdmin);
        var adminU2 = await banco.CriarUsuarioAsync(s.C.Tenant, a, Role.OrganizationAdmin);
        // E071-06-01: quem remove precisa alcançar TODA a abrangência anterior do alvo (U1 e U2); por isso os dois administradores alcançam as duas unidades e a disputa é só pela última remoção.
        foreach (var admin in new[] { adminU1, adminU2 })
        {
            _ = await VincularAsync(s, admin.Id, a, u1);
            _ = await VincularAsync(s, admin.Id, a, u2);
        }

        var token1 = await s.Api.LoginAsync(adminU1);
        var token2 = await s.Api.LoginAsync(adminU2);

        // Barreira determinística: um "processo" segura a trava de admissão; as DUAS remoções chegam e ficam paradas nela; ao liberar, são decididas em série sobre o estado de agora.
        var dentro = new TaskCompletionSource();
        var presa = new TaskCompletionSource();
        var segurando = s.C.ComoAsync(s.C.ContextoDeSistema, sp => sp.GetRequiredService<IUserAdminStore>().RunExclusiveAsync(s.C.Tenant.TenantId, async ct =>
        {
            dentro.SetResult();
            await presa.Task;
            return true;
        }, default));
        await dentro.Task;

        var r1 = s.Api.EnviarAsync(token1, HttpMethod.Delete, $"/users/{alvo.Id}/structure-links/{l1}");
        var r2 = s.Api.EnviarAsync(token2, HttpMethod.Delete, $"/users/{alvo.Id}/structure-links/{l2}");
        await AguardarEsperasPorTravaAsync(s, 2);
        Assert.False(r1.IsCompleted || r2.IsCompleted, "as duas remoções deveriam estar paradas na trava de admissão");
        presa.SetResult();
        await segurando;
        var respostas = await Task.WhenAll(r1, r2);

        Assert.Equal(1, respostas.Count(r => r.StatusCode == HttpStatusCode.NoContent)); // a primeira, que deixa um vínculo, passa
        Assert.Equal(1, respostas.Count(r => r.StatusCode == HttpStatusCode.Forbidden)); // a segunda devolveria a organização inteira a quem não a tem
        foreach (var r in respostas) { r.Dispose(); }
        Assert.Single((await s.Api.LerAsync<JsonElement>(s.Admin, $"/users/{alvo.Id}/structure-links")).EnumerateArray()); // o usuário continua restrito
    }

    private static async Task<Guid> VincularAsync(Cena s, Guid usuario, Guid org, Guid unidade)
    {
        using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/users/{usuario}/structure-links", new { organizationId = org, businessUnitId = unidade });
        return await IdAsync(r, HttpStatusCode.OK);
    }

    // ---------------------------------------------------------------- R04

    [Fact]
    public async Task R04_so_o_nivel_do_tenant_configura_ou_retira_a_abrangencia_AllTenant_e_organizacao_nova_entra_dinamicamente()
    {
        var s = await MontarAsync("rat04");
        await using var servidor = s.Api;
        var a = s.C.OrganizacaoId;
        var setor = await SetorAsync(s, a, "Central global");
        var adminDeA = await banco.CriarUsuarioAsync(s.C.Tenant, a, Role.OrganizationAdmin); // administrador organizacional, sem autoridade global
        var tokenA = await s.Api.LoginAsync(adminDeA);

        // Administrador organizacional não configura a abrangência global (recusa no backend, pela API direta).
        await DefinirAbrangenciaAsync(s, setor, new { mode = "AllTenant" }, HttpStatusCode.Forbidden, tokenA);
        Assert.Equal("Own", (await s.Api.LerAsync<JsonElement>(s.Admin, $"/departments/{setor}")).GetProperty("coverage").GetString());

        // O administrador do tenant configura (auditado).
        await DefinirAbrangenciaAsync(s, setor, new { mode = "AllTenant" });
        Assert.Contains(await s.C.AuditoriaAsync("tenancy.department.coverage", setor.ToString()), e => e.Outcome == AuditOutcome.Success);

        // Retirar ou reduzir a abrangência global também é decisão do tenant: o administrador organizacional não o faz unilateralmente.
        await DefinirAbrangenciaAsync(s, setor, new { mode = "Own" }, HttpStatusCode.Forbidden, tokenA);
        await DefinirAbrangenciaAsync(s, setor, new { mode = "AllOrganization" }, HttpStatusCode.Forbidden, tokenA);
        Assert.Equal("AllTenant", (await s.Api.LerAsync<JsonElement>(s.Admin, $"/departments/{setor}")).GetProperty("coverage").GetString());

        // Organização cadastrada DEPOIS entra dinamicamente (sem cadastro adicional); inativa, é bloqueada; ativada, opera; inativada de novo, bloqueia só ela.
        var nova = await OrgAsync(s, "Nova");
        Assert.True((await GateAsync(s, nova, null, setor)).IsOperational);
        using (var off = await StatusAsync(s, $"/organizations/{nova}", false)) { Assert.Equal(HttpStatusCode.NoContent, off.StatusCode); }
        Assert.Equal("organization", (await GateAsync(s, nova, null, setor)).BlockedBy);
        Assert.True((await GateAsync(s, a, null, setor)).IsOperational);
        using (var on = await StatusAsync(s, $"/organizations/{nova}", true)) { Assert.Equal(HttpStatusCode.NoContent, on.StatusCode); }
        Assert.True((await GateAsync(s, nova, null, setor)).IsOperational);

        // A responsável inativa não derruba as outras organizações ativas (R01); o setor inativo bloqueia todas.
        using (var aOff = await StatusAsync(s, $"/organizations/{a}", false)) { Assert.Equal(HttpStatusCode.NoContent, aOff.StatusCode); }
        Assert.Equal("organization", (await GateAsync(s, a, null, setor)).BlockedBy);
        Assert.True((await GateAsync(s, nova, null, setor)).IsOperational);
        using (var aOn = await StatusAsync(s, $"/organizations/{a}", true)) { Assert.Equal(HttpStatusCode.NoContent, aOn.StatusCode); }
        using (var sOff = await StatusAsync(s, $"/departments/{setor}", false)) { Assert.Equal(HttpStatusCode.NoContent, sOff.StatusCode); }
        Assert.Equal("department", (await GateAsync(s, nova, null, setor)).BlockedBy);

        // A inclusão dinâmica não amplia permissões: um usuário autorizado só em A continua sem acesso à organização nova.
        var atendenteDeA = await banco.CriarUsuarioAsync(s.C.Tenant, a, Role.Attendant);
        var token = await s.Api.LoginAsync(atendenteDeA);
        using (var emNova = await s.Api.EnviarAsync(token, HttpMethod.Get, $"/organizations/{nova}")) { Assert.NotEqual(HttpStatusCode.OK, emNova.StatusCode); }
    }

    [Fact]
    public async Task R04_nenhum_compartilhamento_cruza_tenants_e_outro_tenant_nao_altera_a_abrangencia()
    {
        var s = await MontarAsync("rat04-iso");
        await using var servidor = s.Api;
        var outro = await MontarAsync("rat04-iso-x");
        await using var servidorOutro = outro.Api;
        var setor = await SetorAsync(s, s.C.OrganizacaoId, "Global");
        await DefinirAbrangenciaAsync(s, setor, new { mode = "AllTenant" });

        // O outro tenant não alcança o setor, nem alvo de outro tenant é aceito como atendido.
        await DefinirAbrangenciaAsync(outro, setor, new { mode = "Own" }, HttpStatusCode.NotFound);
        await DefinirAbrangenciaAsync(s, setor, new { mode = "Selected", targets = new object[] { new { organizationId = outro.C.OrganizacaoId } } }, HttpStatusCode.BadRequest);

        // O gate com a organização do outro tenant: negado (a estrutura não existe no tenant do setor).
        Assert.False((await GateAsync(s, outro.C.OrganizacaoId, null, setor)).IsOperational);
    }
}
