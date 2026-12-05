using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IaBimeta.Audit.Contracts;
using IaBimeta.Identity.Domain;
using IaBimeta.Identity.Infrastructure;
using IaBimeta.IntegrationTests.Channels;
using IaBimeta.IntegrationTests.Conversations;
using IaBimeta.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// R4-03 (quarta auditoria, 01/12/2026), pela API REAL e PostgreSQL real: com a organização responsável INATIVA, alterar a abrangência de um setor exige StructureManage NO NÍVEL DO TENANT sempre que o estado ANTERIOR ou o RESULTANTE é compartilhado
/// (Own→Own segue com as permissões existentes; Own→compartilhado, compartilhado→Own e compartilhado→compartilhado exigem o tenant). Administradores locais (da responsável e da atendida), o administrador com concessões em duas organizações mas sem
/// o tenant, o usuário sem a permissão e o administrador de outro tenant são recusados: a abrangência NÃO muda e não há auditoria de sucesso indevida. Com a responsável ativa, o administrador local mantém o que já podia.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AutorizacaoDeAbrangenciaApiTests(PostgresFixture banco)
{
    private sealed record Cena(CenarioDeConversas C, ApiServer Api, string Admin, Guid A, Guid B, Guid Setor, string AdminA, string AdminB, string DuasOrganizacoes, string SemPermissao);

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await api.LoginAsync(await banco.CriarAdministradorDoTenantAsync(c.Tenant));
        var a = c.OrganizacaoId;
        using var rb = await api.EnviarAsync(admin, HttpMethod.Post, "/organizations", new { name = "B " + prefixo });
        var b = (await rb.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();
        using var rs = await api.EnviarAsync(admin, HttpMethod.Post, $"/organizations/{a}/departments", new { name = "Setor " + prefixo });
        var setor = (await rs.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("id").GetGuid();

        var adminA = await banco.CriarUsuarioAsync(c.Tenant, a, Role.OrganizationAdmin);
        var adminB = await banco.CriarUsuarioAsync(c.Tenant, b, Role.OrganizationAdmin);
        var duas = await banco.CriarUsuarioAsync(c.Tenant, a, Role.OrganizationAdmin);
        await using (var escopo = banco.NovoEscopo(PostgresFixture.Contexto(c.Tenant)))
        {
            var db = escopo.ServiceProvider.GetRequiredService<IdentityDbContext>();
            db.Set<UserOrganizationGrant>().Add(UserOrganizationGrant.Create(c.Tenant.TenantId, duas.Id, b, Role.OrganizationAdmin, DateTimeOffset.UtcNow, null));
            await db.SaveChangesAsync();
        }

        var semPermissao = await banco.CriarUsuarioAsync(c.Tenant, a, Role.Attendant);
        return new Cena(c, api, admin, a, b, setor, await api.LoginAsync(adminA), await api.LoginAsync(adminB), await api.LoginAsync(duas), await api.LoginAsync(semPermissao));
    }

    private static Task<HttpResponseMessage> CoberturaAsync(Cena s, string token, object corpo, Guid? setor = null) =>
        s.Api.EnviarAsync(token, HttpMethod.Put, $"/departments/{setor ?? s.Setor}/coverage", corpo);

    private static object Selecionada(params Guid[] orgs) => new { mode = "Selected", targets = orgs.Select(o => new { organizationId = o }).ToArray() };

    private async Task<string> ModoAsync(Cena s) => (await s.Api.LerAsync<JsonElement>(s.Admin, $"/departments/{s.Setor}")).GetProperty("coverage").GetString()!;

    private static void Recusado(HttpResponseMessage r, string rotulo) => Assert.True(r.StatusCode is HttpStatusCode.Forbidden or HttpStatusCode.NotFound, $"{rotulo}: esperado 403/404, foi {(int)r.StatusCode}.");

    [Fact]
    public async Task Com_a_responsavel_inativa_so_o_nivel_do_tenant_altera_a_abrangencia_quando_o_estado_anterior_ou_o_resultante_e_compartilhado()
    {
        var s = await MontarAsync("r403");
        await using var servidor = s.Api;
        var atores = new (string Nome, string Token)[] { ("admin da responsável", s.AdminA), ("admin da atendida", s.AdminB), ("duas organizações sem o tenant", s.DuasOrganizacoes), ("sem permissão", s.SemPermissao) };

        // A inativa (a organização B continua ativa, então A não é a última).
        using (var off = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/organizations/{s.A}/status", new { active = false, reason = "R4-03", confirmed = true })) { Assert.Equal(HttpStatusCode.NoContent, off.StatusCode); }

        // Own → compartilhado (R4-03: a guarda antiga só olhava o modo ATUAL): recusado a todos os atores sem o tenant, e a abrangência não muda.
        foreach (var (nome, token) in atores)
        {
            foreach (var (rotulo, corpo) in new (string, object)[]
            {
                ("Own → AllOrganization", new { mode = "AllOrganization" }),
                ("Own → Selected(B)", Selecionada(s.B)),
                ("Own → Selected(A)", Selecionada(s.A)),
                ("Own → AllTenant", new { mode = "AllTenant" }),
            })
            {
                using var r = await CoberturaAsync(s, token, corpo);
                Recusado(r, $"{nome}: {rotulo}");
            }

            Assert.Equal("Own", await ModoAsync(s));
        }

        Assert.DoesNotContain(await s.C.AuditoriaAsync("tenancy.department.coverage", s.Setor.ToString()), e => e.Outcome == AuditOutcome.Success);
        Assert.Contains(await s.C.AuditoriaAsync("tenancy.department.coverage", s.Setor.ToString()), e => e.Outcome == AuditOutcome.Denied);

        // Own → Own (sem mudança de modo): as permissões existentes (o administrador da responsável ainda pode, como antes).
        using (var igual = await CoberturaAsync(s, s.AdminA, new { mode = "Own" })) { Assert.Equal(HttpStatusCode.OK, igual.StatusCode); }

        // O administrador do tenant torna o setor compartilhado (Own → Selected).
        using (var tenant = await CoberturaAsync(s, s.Admin, Selecionada(s.A, s.B))) { Assert.Equal(HttpStatusCode.OK, tenant.StatusCode); }
        Assert.Equal("Selected", await ModoAsync(s));

        // Compartilhado → Own, compartilhado → compartilhado e AllOrganization → outros: recusados aos demais (abrangência intacta); aceitos ao tenant.
        foreach (var (nome, token) in atores)
        {
            foreach (var (rotulo, corpo) in new (string, object)[]
            {
                ("Selected → Own", new { mode = "Own" }),
                ("Selected → AllOrganization", new { mode = "AllOrganization" }),
                ("Selected → Selected(B)", Selecionada(s.B)),
            })
            {
                using var r = await CoberturaAsync(s, token, corpo);
                Recusado(r, $"{nome}: {rotulo}");
            }

            Assert.Equal("Selected", await ModoAsync(s));
        }

        using (var amplia = await CoberturaAsync(s, s.Admin, new { mode = "AllOrganization" })) { Assert.Equal(HttpStatusCode.OK, amplia.StatusCode); }
        foreach (var (nome, token) in atores)
        {
            using var r = await CoberturaAsync(s, token, Selecionada(s.B));
            Recusado(r, $"{nome}: AllOrganization → Selected");
        }

        Assert.Equal("AllOrganization", await ModoAsync(s));
        using (var volta = await CoberturaAsync(s, s.Admin, new { mode = "Own" })) { Assert.Equal(HttpStatusCode.OK, volta.StatusCode); }

        // AllTenant: a regra específica continua valendo (só o tenant configura e retira), com a responsável inativa ou não.
        using (var global = await CoberturaAsync(s, s.Admin, new { mode = "AllTenant" })) { Assert.Equal(HttpStatusCode.OK, global.StatusCode); }
        foreach (var (nome, token) in atores)
        {
            using var r = await CoberturaAsync(s, token, new { mode = "Own" });
            Recusado(r, $"{nome}: AllTenant → Own");
        }

        Assert.Equal("AllTenant", await ModoAsync(s));
    }

    [Fact]
    public async Task Com_a_responsavel_ativa_o_administrador_local_mantem_o_que_ja_podia_e_outro_tenant_nao_alcanca()
    {
        var s = await MontarAsync("r403-ativa");
        await using var servidor = s.Api;
        var outro = await MontarAsync("r403-outro");
        await using var servidorOutro = outro.Api;

        // Controle (A ativa): o administrador local da responsável torna o setor da própria organização AllOrganization e Own de novo (comportamento anterior preservado); o da atendida não.
        using (var ok = await CoberturaAsync(s, s.AdminA, new { mode = "AllOrganization" })) { Assert.Equal(HttpStatusCode.OK, ok.StatusCode); }
        using (var volta = await CoberturaAsync(s, s.AdminA, new { mode = "Own" })) { Assert.Equal(HttpStatusCode.OK, volta.StatusCode); }
        using (var negado = await CoberturaAsync(s, s.AdminB, new { mode = "AllOrganization" })) { Recusado(negado, "admin da atendida com A ativa"); }

        // Outro tenant: nunca consulta nem altera o setor (404/403), qualquer que seja a abrangência pedida.
        foreach (var corpo in new object[] { new { mode = "AllOrganization" }, new { mode = "AllTenant" }, Selecionada(outro.B) })
        {
            using var r = await CoberturaAsync(outro, outro.Admin, corpo, s.Setor);
            Recusado(r, "administrador de outro tenant");
        }

        Assert.Equal("Own", await ModoAsync(s));
    }
}
