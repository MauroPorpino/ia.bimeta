using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IaBimeta.Audit.Contracts;
using IaBimeta.Identity.Domain;
using IaBimeta.IntegrationTests.Channels;
using IaBimeta.IntegrationTests.Conversations;
using IaBimeta.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// DE-E06-018 (01/12/2026), pela API REAL e PostgreSQL real: enquanto a organização RESPONSÁVEL por um setor compartilhado está inativa, só quem tem StructureManage no nível do tenant o administra (cadastro, abrangência, situação);
/// a propriedade continua na responsável; administradores locais (da responsável e das atendidas) e usuários sem a permissão são recusados pela API direta; tudo é auditado; e a autorização administrativa NÃO reabre operação
/// da organização inativa nem concede acesso a dados dela (o gate continua bloqueando; o setor segue operando para as demais organizações autorizadas).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AdministracaoDeSetorCompartilhadoApiTests(PostgresFixture banco)
{
    private sealed record Cena(CenarioDeConversas C, ApiServer Api, string Admin);

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        return new Cena(c, api, await api.LoginAsync(await banco.CriarAdministradorDoTenantAsync(c.Tenant)));
    }

    private static string Sufixo() => Guid.NewGuid().ToString("N")[..6];

    private static async Task<Guid> IdAsync(HttpResponseMessage r)
    {
        Assert.Equal(HttpStatusCode.Created, r.StatusCode);
        return (await r.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
    }

    private static async Task<Guid> OrgAsync(Cena s, string nome)
    {
        using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, "/organizations", new { name = nome + " " + Sufixo() });
        return await IdAsync(r);
    }

    private static async Task<Guid> SetorAsync(Cena s, Guid org, string nome)
    {
        using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/organizations/{org}/departments", new { name = nome });
        return await IdAsync(r);
    }

    private static Task<HttpResponseMessage> StatusAsync(Cena s, string token, string rota, bool ativo) =>
        s.Api.EnviarAsync(token, HttpMethod.Post, rota + "/status", new { active = ativo, reason = "Teste da DE-E06-018", confirmed = true });

    private static Task<HttpResponseMessage> CoberturaAsync(Cena s, string token, Guid setor, object corpo) =>
        s.Api.EnviarAsync(token, HttpMethod.Put, $"/departments/{setor}/coverage", corpo);

    private static Task<HttpResponseMessage> CadastroAsync(Cena s, string token, Guid setor, string nome) =>
        s.Api.EnviarAsync(token, HttpMethod.Put, $"/departments/{setor}", new { name = nome, description = "alterado em teste" });

    private async Task<StructureOperationState> GateAsync(Cena s, Guid org, Guid? setor)
    {
        await using var escopo = banco.NovoEscopo();
        return await escopo.ServiceProvider.GetRequiredService<IStructureOperationGate>().GetAsync(s.C.Tenant.TenantId, org, null, setor);
    }

    private static void RecusadoOuOculto(HttpResponseMessage r) => Assert.Contains((int)r.StatusCode, new[] { 403, 404 });

    [Fact]
    public async Task Responsavel_inativa_so_o_nivel_do_tenant_administra_o_setor_compartilhado_e_nada_e_reaberto()
    {
        var s = await MontarAsync("de018");
        await using var servidor = s.Api;
        var a = s.C.OrganizacaoId;
        var b = await OrgAsync(s, "B");
        var c = await OrgAsync(s, "C");
        var setor = await SetorAsync(s, a, "Compartilhado " + Sufixo());
        using (var sel = await CoberturaAsync(s, s.Admin, setor, new { mode = "Selected", targets = new object[] { new { organizationId = a }, new { organizationId = b } } })) { Assert.Equal(HttpStatusCode.OK, sel.StatusCode); }

        var adminDeA = await s.Api.LoginAsync(await banco.CriarUsuarioAsync(s.C.Tenant, a, Role.OrganizationAdmin));
        var adminDeB = await s.Api.LoginAsync(await banco.CriarUsuarioAsync(s.C.Tenant, b, Role.OrganizationAdmin));
        var atendenteDeB = await s.Api.LoginAsync(await banco.CriarUsuarioAsync(s.C.Tenant, b, Role.Attendant));

        // Com A ativa, o administrador da responsável administra normalmente (comportamento anterior preservado).
        using (var antes = await CadastroAsync(s, adminDeA, setor, "Compartilhado ajustado pela responsável")) { Assert.Equal(HttpStatusCode.OK, antes.StatusCode); }

        // A inativa. A propriedade administrativa não muda; B continua operando; A fica bloqueada.
        using (var off = await StatusAsync(s, s.Admin, $"/organizations/{a}", false)) { Assert.Equal(HttpStatusCode.NoContent, off.StatusCode); }
        Assert.Equal("organization", (await GateAsync(s, a, setor)).BlockedBy);
        Assert.True((await GateAsync(s, b, setor)).IsOperational);

        // Recusas pela API direta: administrador local da RESPONSÁVEL inativa, administrador local da ATENDIDA e usuário sem a permissão.
        foreach (var token in new[] { adminDeA, adminDeB, atendenteDeB })
        {
            using var cadastro = await CadastroAsync(s, token, setor, "Tentativa indevida");
            RecusadoOuOculto(cadastro);
            using var cobertura = await CoberturaAsync(s, token, setor, new { mode = "Selected", targets = new object[] { new { organizationId = c } } });
            RecusadoOuOculto(cobertura);
            using var inativar = await StatusAsync(s, token, $"/departments/{setor}", false);
            RecusadoOuOculto(inativar);
        }

        // Nada foi alterado pelas tentativas; a negativa da responsável foi auditada como Denied.
        var lido = await s.Api.LerAsync<JsonElement>(s.Admin, $"/departments/{setor}");
        Assert.Equal("Compartilhado ajustado pela responsável", lido.GetProperty("name").GetString());
        Assert.Equal("Selected", lido.GetProperty("coverage").GetString());
        Assert.True(lido.GetProperty("isActive").GetBoolean());
        Assert.Equal(a, lido.GetProperty("organizationId").GetGuid());
        Assert.Contains(await s.C.AuditoriaAsync("tenancy.department.update", setor.ToString()), e => e.Outcome == AuditOutcome.Denied);
        Assert.Contains(await s.C.AuditoriaAsync("tenancy.department.coverage", setor.ToString()), e => e.Outcome == AuditOutcome.Denied);

        // O administrador do tenant consulta, altera o cadastro e a abrangência (adiciona C) e a propriedade continua em A. Tudo auditado.
        using (var altera = await CadastroAsync(s, s.Admin, setor, "Compartilhado pelo tenant")) { Assert.Equal(HttpStatusCode.OK, altera.StatusCode); }
        using (var amplia = await CoberturaAsync(s, s.Admin, setor, new { mode = "Selected", targets = new object[] { new { organizationId = b }, new { organizationId = c } } })) { Assert.Equal(HttpStatusCode.OK, amplia.StatusCode); }
        var depois = await s.Api.LerAsync<JsonElement>(s.Admin, $"/departments/{setor}");
        Assert.Equal(a, depois.GetProperty("organizationId").GetGuid());
        Assert.Contains(await s.C.AuditoriaAsync("tenancy.department.update", setor.ToString()), e => e.Outcome == AuditOutcome.Success);
        Assert.Contains(await s.C.AuditoriaAsync("tenancy.department.coverage", setor.ToString()), e => e.Outcome == AuditOutcome.Success);

        // A autorização administrativa não reabre A (o gate segue bloqueando) e não bloqueia B nem a nova atendida C.
        Assert.Equal("organization", (await GateAsync(s, a, setor)).BlockedBy);
        Assert.True((await GateAsync(s, b, setor)).IsOperational);
        Assert.True((await GateAsync(s, c, setor)).IsOperational);

        // O administrador do tenant retira B; a operação de B passa a ser recusada por abrangência (e não por a organização estar inativa).
        using (var retira = await CoberturaAsync(s, s.Admin, setor, new { mode = "Selected", targets = new object[] { new { organizationId = c } } })) { Assert.Equal(HttpStatusCode.OK, retira.StatusCode); }
        Assert.Equal("coverage", (await GateAsync(s, b, setor)).BlockedBy);

        // Inativar o próprio setor bloqueia todos os contextos dependentes. A propriedade continua na responsável.
        using (var inativa = await StatusAsync(s, s.Admin, $"/departments/{setor}", false)) { Assert.Equal(HttpStatusCode.NoContent, inativa.StatusCode); }
        Assert.False((await GateAsync(s, a, setor)).IsOperational); // A segue inativa
        Assert.Equal("department", (await GateAsync(s, c, setor)).BlockedBy);
        Assert.Equal(a, (await s.Api.LerAsync<JsonElement>(s.Admin, $"/departments/{setor}")).GetProperty("organizationId").GetGuid());
        Assert.Contains(await s.C.AuditoriaAsync("tenancy.structure.deactivate", setor.ToString()), e => e.Outcome == AuditOutcome.Success);
    }

    /// <summary>
    /// DE-E06-021 (01/12/2026): o administrador com StructureManage NO NÍVEL DO TENANT reativa um setor compartilhado mesmo com a organização responsável (A) inativa; A continua bloqueada, a propriedade não muda, só as atendidas
    /// ativas e abrangidas (B) voltam a operar (C, não abrangida, e D, de outro tenant, não), com confirmação, justificativa e auditoria; administradores locais não reativam; e nenhuma sequência de mudanças de abrangência contorna a regra.
    /// </summary>
    [Fact]
    public async Task Administrador_do_tenant_reativa_o_setor_compartilhado_com_a_responsavel_inativa_sem_reabrir_A_e_sem_reprocessar()
    {
        var s = await MontarAsync("de021");
        await using var servidor = s.Api;
        var outro = await MontarAsync("de021-d"); // D: outro tenant
        await using var servidorOutro = outro.Api;
        var a = s.C.OrganizacaoId;
        var b = await OrgAsync(s, "B");
        var c = await OrgAsync(s, "C");
        var d = outro.C.OrganizacaoId;
        var setor = await SetorAsync(s, a, "Compartilhado " + Sufixo());
        using (var sel = await CoberturaAsync(s, s.Admin, setor, new { mode = "Selected", targets = new object[] { new { organizationId = a }, new { organizationId = b } } })) { Assert.Equal(HttpStatusCode.OK, sel.StatusCode); }
        var adminDeA = await s.Api.LoginAsync(await banco.CriarUsuarioAsync(s.C.Tenant, a, Role.OrganizationAdmin));
        var adminDeB = await s.Api.LoginAsync(await banco.CriarUsuarioAsync(s.C.Tenant, b, Role.OrganizationAdmin));

        // A inativa e o setor inativado pelo administrador do tenant: ninguém opera por ele.
        using (var offA = await StatusAsync(s, s.Admin, $"/organizations/{a}", false)) { Assert.Equal(HttpStatusCode.NoContent, offA.StatusCode); }
        using (var offSetor = await StatusAsync(s, s.Admin, $"/departments/{setor}", false)) { Assert.Equal(HttpStatusCode.NoContent, offSetor.StatusCode); }
        Assert.Equal("department", (await GateAsync(s, b, setor)).BlockedBy);

        // 2 e 11. Administradores locais (da responsável inativa e da atendida) não reativam, nem por mudanças sucessivas de abrangência.
        foreach (var token in new[] { adminDeA, adminDeB })
        {
            using var reativa = await s.Api.EnviarAsync(token, HttpMethod.Post, $"/departments/{setor}/status", new { active = true, reason = "Tentativa local", confirmed = true });
            RecusadoOuOculto(reativa);
            foreach (var corpo in new object[] { new { mode = "Own" }, new { mode = "AllTenant" }, new { mode = "AllOrganization" }, new { mode = "Selected", targets = new object[] { new { organizationId = c } } } })
            {
                using var muda = await CoberturaAsync(s, token, setor, corpo);
                RecusadoOuOculto(muda);
            }
        }

        var intacto = await s.Api.LerAsync<JsonElement>(s.Admin, $"/departments/{setor}");
        Assert.False(intacto.GetProperty("isActive").GetBoolean());
        Assert.Equal("Selected", intacto.GetProperty("coverage").GetString());
        Assert.Contains(await s.C.AuditoriaAsync("tenancy.structure.status", setor.ToString()), e => e.Outcome == AuditOutcome.Denied);

        // Sem confirmação ou sem justificativa a reativação é recusada, mesmo para o administrador do tenant.
        using (var semConfirmar = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/departments/{setor}/status", new { active = true, reason = "Sem confirmar", confirmed = false })) { Assert.Equal(HttpStatusCode.BadRequest, semConfirmar.StatusCode); }
        using (var semMotivo = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/departments/{setor}/status", new { active = true, reason = "  ", confirmed = true })) { Assert.Equal(HttpStatusCode.BadRequest, semMotivo.StatusCode); }
        Assert.False((await s.Api.LerAsync<JsonElement>(s.Admin, $"/departments/{setor}")).GetProperty("isActive").GetBoolean());

        // 1, 3 a 10. O administrador do tenant reativa o setor com justificativa; A permanece bloqueada; B volta; C e D continuam sem acesso; a propriedade não muda.
        var antes = DateTimeOffset.UtcNow;
        using (var reativa = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/departments/{setor}/status", new { active = true, reason = "Retomada do setor compartilhado (DE-E06-021)", confirmed = true })) { Assert.Equal(HttpStatusCode.NoContent, reativa.StatusCode); }
        Assert.Equal("organization", (await GateAsync(s, a, setor)).BlockedBy); // 3. A segue bloqueada
        var estadoB = await GateAsync(s, b, setor);
        Assert.True(estadoB.IsOperational); // 4. B volta a usar o setor
        Assert.True(estadoB.OperationalSince >= antes, "o corte de B deve ser o instante da reativação (o que nasceu antes dele não é processado)"); // 9 e 10
        Assert.Equal("coverage", (await GateAsync(s, c, setor)).BlockedBy); // 5. C segue sem acesso
        await using (var escopoD = banco.NovoEscopo())
        {
            Assert.False((await escopoD.ServiceProvider.GetRequiredService<IStructureOperationGate>().GetAsync(outro.C.Tenant.TenantId, d, null, setor)).IsOperational); // 6. D (outro tenant) não alcança o setor
        }

        using (var leituraD = await outro.Api.EnviarAsync(outro.Admin, HttpMethod.Get, $"/departments/{setor}")) { Assert.Equal(HttpStatusCode.NotFound, leituraD.StatusCode); }
        using (var statusD = await StatusAsync(outro, outro.Admin, $"/departments/{setor}", false)) { RecusadoOuOculto(statusD); }

        // 7 e 8. A propriedade administrativa é a mesma; a reativação está auditada, com a justificativa no histórico estrutural.
        var depois = await s.Api.LerAsync<JsonElement>(s.Admin, $"/departments/{setor}");
        Assert.Equal(a, depois.GetProperty("organizationId").GetGuid());
        Assert.True(depois.GetProperty("isActive").GetBoolean());
        Assert.Contains(await s.C.AuditoriaAsync("tenancy.structure.reactivate", setor.ToString()), e => e.Outcome == AuditOutcome.Success);
        var historico = await s.Api.LerAsync<JsonElement>(s.Admin, $"/departments/{setor}/changes");
        Assert.Contains(historico.EnumerateArray(), e => e.GetProperty("action").GetString() == "reactivate" && e.GetProperty("reason").GetString()!.Contains("DE-E06-021"));
    }

    [Fact]
    public async Task Setor_exclusivo_da_organizacao_inativa_e_a_abrangencia_AllTenant_nao_regridem_e_outro_tenant_nao_alcanca()
    {
        var s = await MontarAsync("de018-reg");
        await using var servidor = s.Api;
        var outro = await MontarAsync("de018-reg-x");
        await using var servidorOutro = outro.Api;
        var a = s.C.OrganizacaoId;
        var b = await OrgAsync(s, "B");
        var exclusivo = await SetorAsync(s, a, "Exclusivo " + Sufixo());
        var global = await SetorAsync(s, a, "Global " + Sufixo());
        using (var g = await CoberturaAsync(s, s.Admin, global, new { mode = "AllTenant" })) { Assert.Equal(HttpStatusCode.OK, g.StatusCode); }
        var adminDeA = await s.Api.LoginAsync(await banco.CriarUsuarioAsync(s.C.Tenant, a, Role.OrganizationAdmin));

        using (var off = await StatusAsync(s, s.Admin, $"/organizations/{a}", false)) { Assert.Equal(HttpStatusCode.NoContent, off.StatusCode); }

        // Setor exclusivo (Own): a regra anterior continua (a nova exigência vale só para setor compartilhado).
        using (var exclusivoOk = await CadastroAsync(s, adminDeA, exclusivo, "Exclusivo ajustado")) { Assert.Equal(HttpStatusCode.OK, exclusivoOk.StatusCode); }

        // AllTenant: o administrador organizacional continua sem poder retirar ou alterar a abrangência global; o do tenant pode.
        using (var negado = await CoberturaAsync(s, adminDeA, global, new { mode = "Own" })) { RecusadoOuOculto(negado); }
        Assert.Equal("AllTenant", (await s.Api.LerAsync<JsonElement>(s.Admin, $"/departments/{global}")).GetProperty("coverage").GetString());
        Assert.True((await GateAsync(s, b, global)).IsOperational);

        // Outro tenant: não consulta nem administra o setor (404) e o gate dele não enxerga o setor.
        using (var leitura = await outro.Api.EnviarAsync(outro.Admin, HttpMethod.Get, $"/departments/{global}")) { Assert.Equal(HttpStatusCode.NotFound, leitura.StatusCode); }
        using (var altera = await CadastroAsync(outro, outro.Admin, global, "Invasão")) { RecusadoOuOculto(altera); }
        using (var cobre = await CoberturaAsync(outro, outro.Admin, global, new { mode = "Own" })) { RecusadoOuOculto(cobre); }
    }
}
