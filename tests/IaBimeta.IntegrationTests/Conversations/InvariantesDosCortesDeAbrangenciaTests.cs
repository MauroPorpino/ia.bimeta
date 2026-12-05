using System.Net;
using IaBimeta.IntegrationTests.Api;
using IaBimeta.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace IaBimeta.IntegrationTests.Conversations;

/// <summary>
/// Quinta rodada (01/12/2026), verificação do mecanismo <c>department_service_epochs</c> (R4-05) com PostgreSQL real e a API real, sobre o ESTADO PERSISTIDO (linhas da tabela) e o gate: quando a ausência de linha é legítima, quando a linha nasce, que ela
/// nunca retrocede, que o contexto não afetado preserva o seu corte, que contexto criado depois não ganha corte espúrio, que a unidade omitida nunca amplia a abrangência e que a sessão persistida com setor SEMPRE tem unidade (restrição do banco).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class InvariantesDosCortesDeAbrangenciaTests(PostgresFixture banco)
{
    private sealed record Cena(CenarioDeConversas C, ApiServer Api, string Admin, Guid OrgA, Guid OrgB, Guid U1, Guid U2, Guid UB, Guid Setor);

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await api.LoginAsync(await banco.CriarAdministradorDoTenantAsync(c.Tenant));
        var orgB = (await banco.CriarOrganizacaoAsync(c.Tenant, "Organização B " + prefixo)).Id;
        var u1 = await c.CriarUnidadeAsync(c.OrganizacaoId, "Matriz " + prefixo, matriz: true);
        var u2 = await c.CriarUnidadeAsync(c.OrganizacaoId, "Filial " + prefixo);
        var ub = await c.CriarUnidadeAsync(orgB, "Unidade B " + prefixo, matriz: true);
        var setor = await c.CriarSetorAsync(u1, "Triagem");
        return new Cena(c, api, admin, c.OrganizacaoId, orgB, u1, u2, ub, setor);
    }

    private static async Task CoberturaAsync(Cena s, object corpo)
    {
        using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Put, $"/departments/{s.Setor}/coverage", corpo);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    private static object Selecionada(params (Guid Org, Guid? Unidade)[] alvos) =>
        new { mode = "Selected", targets = alvos.Select(a => new { organizationId = a.Org, businessUnitId = a.Unidade }).ToArray() };

    private async Task<StructureOperationState> GateAsync(Cena s, Guid org, Guid? unidade)
    {
        await using var escopo = banco.NovoEscopo();
        return await escopo.ServiceProvider.GetRequiredService<IStructureOperationGate>().GetAsync(s.C.Tenant.TenantId, org, unidade, s.Setor);
    }

    /// <summary>Os cortes persistidos do setor, por (organização, unidade); a unidade nula é o nível organizacional.</summary>
    private async Task<Dictionary<(Guid Org, Guid? Unidade), DateTimeOffset>> CortesAsync(Cena s)
    {
        await using var conexao = new NpgsqlConnection(banco.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand("select organization_id, business_unit_id, served_since from tenancy.department_service_epochs where tenant_id = @t and department_id = @d", conexao);
        comando.Parameters.AddWithValue("t", s.C.Tenant.TenantId.Value);
        comando.Parameters.AddWithValue("d", s.Setor);
        var cortes = new Dictionary<(Guid, Guid?), DateTimeOffset>();
        await using var leitor = await comando.ExecuteReaderAsync();
        while (await leitor.ReadAsync())
        {
            cortes[(leitor.GetGuid(0), leitor.IsDBNull(1) ? null : leitor.GetGuid(1))] = leitor.GetFieldValue<DateTimeOffset>(2);
        }

        return cortes;
    }

    [Fact]
    public async Task A_ausencia_de_corte_so_e_legitima_para_o_contexto_atendido_desde_sempre_ou_criado_depois_e_o_corte_nasce_ao_passar_a_ser_atendido_nunca_retrocede_e_nao_toca_os_demais()
    {
        var s = await MontarAsync("r5-cortes");
        await using var servidor = s.Api;

        // 1. Own (padrão, antes de qualquer configuração): sem linhas; a responsável opera, sem corte (atendida desde sempre); a outra organização é bloqueada por abrangência.
        Assert.Empty(await CortesAsync(s));
        var inicial = await GateAsync(s, s.OrgA, s.U1);
        Assert.True(inicial.IsOperational);
        Assert.Null(inicial.OperationalSince);
        Assert.Equal("coverage", (await GateAsync(s, s.OrgB, s.UB)).BlockedBy);

        // 2. Own → Selected{(A,U1),(B inteira)}: só B PASSA a ser atendida e ganha corte (organização e unidade); A/U1 já era atendida e continua SEM linha (ausência legítima); A/U2 não é atendida.
        var antes2 = DateTimeOffset.UtcNow;
        await CoberturaAsync(s, Selecionada((s.OrgA, s.U1), (s.OrgB, null)));
        var depois2 = await CortesAsync(s);
        Assert.Equal(new HashSet<(Guid, Guid?)> { (s.OrgB, null), (s.OrgB, s.UB) }, depois2.Keys.ToHashSet());
        Assert.All(depois2.Values, v => Assert.True(v >= antes2.AddSeconds(-1)));
        Assert.Null((await GateAsync(s, s.OrgA, s.U1)).OperationalSince);
        Assert.Equal(depois2[(s.OrgB, s.UB)], (await GateAsync(s, s.OrgB, s.UB)).OperationalSince);
        Assert.Equal("coverage", (await GateAsync(s, s.OrgA, s.U2)).BlockedBy);

        // 3. Unidade criada DEPOIS numa organização atendida dinamicamente (alvo = organização inteira): sem linha e SEM corte espúrio (não havia conversa nela antes de existir). Em A (não atendida) a nova unidade é bloqueada.
        var un = await s.C.CriarUnidadeAsync(s.OrgB, "Criada depois", matriz: false);
        var nova = await GateAsync(s, s.OrgB, un);
        Assert.True(nova.IsOperational);
        Assert.Null(nova.OperationalSince);
        Assert.DoesNotContain((s.OrgB, (Guid?)un), (await CortesAsync(s)).Keys);
        var unA = await s.C.CriarUnidadeAsync(s.OrgA, "Criada depois em A", matriz: false);
        Assert.Equal("coverage", (await GateAsync(s, s.OrgA, unA)).BlockedBy);

        // 4. Retira B: as linhas de B somem (o contexto não é mais atendido) e o gate bloqueia; A/U1 (não afetada) continua operando sem corte.
        await CoberturaAsync(s, Selecionada((s.OrgA, s.U1)));
        var depois4 = await CortesAsync(s);
        Assert.Empty(depois4);
        Assert.Equal("coverage", (await GateAsync(s, s.OrgB, s.UB)).BlockedBy);
        Assert.Equal("coverage", (await GateAsync(s, s.OrgB, un)).BlockedBy);
        Assert.Null((await GateAsync(s, s.OrgA, s.U1)).OperationalSince);

        // 5. Restaura B: novas linhas, SEMPRE posteriores às anteriores (o corte nunca retrocede), inclusive para a unidade criada depois (que passou a ter linha por ser reatendida).
        await CoberturaAsync(s, Selecionada((s.OrgA, s.U1), (s.OrgB, null)));
        var depois5 = await CortesAsync(s);
        Assert.Equal(new HashSet<(Guid, Guid?)> { (s.OrgB, null), (s.OrgB, s.UB), (s.OrgB, un) }, depois5.Keys.ToHashSet());
        Assert.True(depois5[(s.OrgB, s.UB)] > depois2[(s.OrgB, s.UB)], "o corte restaurado nunca pode ser anterior ao primeiro");
        Assert.True(depois5[(s.OrgB, null)] > depois2[(s.OrgB, null)]);

        // 6. Uma mudança que NÃO afeta B (inclui A/U2): as linhas de B ficam idênticas; só A/U2 ganha a sua.
        await CoberturaAsync(s, Selecionada((s.OrgA, s.U1), (s.OrgB, null), (s.OrgA, s.U2)));
        var depois6 = await CortesAsync(s);
        Assert.Equal(depois5[(s.OrgB, s.UB)], depois6[(s.OrgB, s.UB)]);
        Assert.Equal(depois5[(s.OrgB, null)], depois6[(s.OrgB, null)]);
        Assert.Equal(depois5[(s.OrgB, un)], depois6[(s.OrgB, un)]);
        Assert.True(depois6.ContainsKey((s.OrgA, s.U2)));

        // 7. AllTenant (dinâmico): organização criada DEPOIS opera sem corte espúrio e sem linha; as já cortadas continuam com o corte (não é apagado por ser atendida de outra forma).
        await CoberturaAsync(s, new { mode = "AllTenant" });
        var orgC = (await banco.CriarOrganizacaoAsync(s.C.Tenant, "Organização C r5")).Id;
        var estadoC = await GateAsync(s, orgC, null);
        Assert.True(estadoC.IsOperational);
        Assert.Null(estadoC.OperationalSince);
        var depois7 = await CortesAsync(s);
        Assert.DoesNotContain(depois7.Keys, k => k.Org == orgC);
        Assert.Equal(depois6[(s.OrgB, s.UB)], depois7[(s.OrgB, s.UB)]);
    }

    [Fact]
    public async Task A_unidade_omitida_nunca_amplia_a_abrangencia_e_a_sessao_persistida_com_setor_sempre_tem_unidade()
    {
        var s = await MontarAsync("r5-omitida");
        await using var servidor = s.Api;

        // Selected só com a unidade U2 da responsável: o nível ORGANIZACIONAL de A é alcançado (há alvo dela), mas a unidade U1 do setor continua bloqueada; B continua bloqueada nos dois níveis.
        await CoberturaAsync(s, Selecionada((s.OrgA, s.U2)));
        Assert.True((await GateAsync(s, s.OrgA, null)).IsOperational); // nível organizacional: existe alvo da organização
        Assert.Equal("coverage", (await GateAsync(s, s.OrgA, s.U1)).BlockedBy); // com a unidade informada, a abrangência exata decide
        Assert.Equal("coverage", (await GateAsync(s, s.OrgB, null)).BlockedBy);
        Assert.Equal("coverage", (await GateAsync(s, s.OrgB, s.UB)).BlockedBy);

        // O banco recusa a sessão com setor e SEM unidade: o contexto operacional persistido nunca depende da "unidade omitida" para ser atendido.
        var sessao = (await s.C.EntrarAsync("5511999990950", unidade: s.U1, setor: s.Setor)).SessionId;
        await using var conexao = new NpgsqlConnection(banco.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand("update conversations.service_sessions set business_unit_id = null where tenant_id = @t and id = @s", conexao);
        comando.Parameters.AddWithValue("t", s.C.Tenant.TenantId.Value);
        comando.Parameters.AddWithValue("s", sessao);
        var erro = await Assert.ThrowsAsync<PostgresException>(() => comando.ExecuteNonQueryAsync());
        Assert.Equal("23514", erro.SqlState); // ck_service_sessions_department
    }
}
