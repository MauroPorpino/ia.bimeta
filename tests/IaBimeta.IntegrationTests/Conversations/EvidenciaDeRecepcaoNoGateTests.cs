using System.Net;
using IaBimeta.IntegrationTests.Api;
using IaBimeta.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.EntityFrameworkCore;
using Npgsql;

namespace IaBimeta.IntegrationTests.Conversations;

/// <summary>
/// Oitava auditoria (02/12/2026), R8-01, com PostgreSQL real e o CÓDIGO REAL do Tenancy: o julgamento da evidência da recepção (snapshot transacional do banco) sobre as restaurações que ALTERARAM a cadeia do contexto. Cada teste monta
/// as duas ordens (a mensagem chegou antes ou depois da restauração) sem relógio: a ordem é a do commit.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class EvidenciaDeRecepcaoNoGateTests(PostgresFixture banco)
{
    private sealed record Cena(CenarioDeConversas C, ApiServer Api, string Admin, Guid Unidade1, Guid Unidade2, Guid Setor);

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await api.LoginAsync(await banco.CriarAdministradorDoTenantAsync(c.Tenant));
        var u1 = await c.CriarUnidadeAsync(c.OrganizacaoId, "Matriz " + prefixo, matriz: true);
        var u2 = await c.CriarUnidadeAsync(c.OrganizacaoId, "Filial " + prefixo);
        var setor = await c.CriarSetorAsync(u1, "Triagem");
        return new Cena(c, api, admin, u1, u2, setor);
    }

    private NpgsqlConnection Abrir()
    {
        var conexao = new NpgsqlConnection(banco.ConnectionString);
        conexao.Open();
        return conexao;
    }

    private async Task<string> SnapshotAsync()
    {
        await using var conexao = Abrir();
        await using var comando = new NpgsqlCommand("SELECT pg_current_snapshot()::text", conexao);
        return (string)(await comando.ExecuteScalarAsync())!;
    }

    private static async Task StatusAsync(Cena s, string rota, bool ativo)
    {
        using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, rota + "/status", new { active = ativo, reason = "R8-01", confirmed = true });
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
    }

    private Task<StructureOperationState> JulgarAsync(Cena s, Guid unidade, Guid? setor, string? snapshot, DateTimeOffset? quando = null) =>
        s.C.ComoAsync(s.C.ContextoDeSistema, sp => sp.GetRequiredService<IStructureOperationGate>().GetAsync(
            s.C.Tenant.TenantId, s.C.OrganizacaoId, unidade, setor, default, new ReceiptEvidence(quando ?? DateTimeOffset.UtcNow, snapshot)));

    [Fact]
    public async Task A_reativacao_real_carimba_a_transacao_e_o_julgamento_separa_a_mensagem_de_antes_da_de_depois_sem_relogio()
    {
        var s = await MontarAsync("g1");
        await using var servidor = s.Api;

        await StatusAsync(s, $"/business-units/{s.Unidade1}", false);
        var antes = await SnapshotAsync(); // a mensagem chega com a unidade bloqueada
        await StatusAsync(s, $"/business-units/{s.Unidade1}", true);
        var depois = await SnapshotAsync(); // a mensagem chega depois da restauração

        Assert.NotNull(await EscalarAsync("SELECT reactivated_txid FROM tenancy.business_units WHERE id = @u", ("u", s.Unidade1)));

        // O relógio da recepção é de PROPÓSITO posterior ao corte nos dois casos: só a evidência transacional decide.
        var futuro = DateTimeOffset.UtcNow.AddHours(1);
        Assert.True((await JulgarAsync(s, s.Unidade1, null, antes, futuro)).ReceivedBeforeRestoration);
        Assert.False((await JulgarAsync(s, s.Unidade1, null, depois, futuro)).ReceivedBeforeRestoration);

        // Outro contexto da mesma organização nunca é afetado por esta restauração.
        Assert.False((await JulgarAsync(s, s.Unidade2, null, antes, futuro)).ReceivedBeforeRestoration);
    }

    [Fact]
    public async Task Restauracao_real_ainda_sem_commit_e_a_desfeita_por_rollback_julgam_so_o_contexto_alterado()
    {
        var s = await MontarAsync("g2");
        await using var servidor = s.Api;
        await StatusAsync(s, $"/business-units/{s.Unidade1}", false);

        // Restauração em curso (a transação só confirma depois): o gatilho carimba a transação.
        await using (var conexao = Abrir())
        {
            await using var tx = await conexao.BeginTransactionAsync();
            await using (var restaura = new NpgsqlCommand("UPDATE tenancy.business_units SET is_active = TRUE, reactivated_at = now() WHERE tenant_id = @t AND id = @u", conexao, tx))
            {
                restaura.Parameters.AddWithValue("t", s.C.Tenant.TenantId.Value);
                restaura.Parameters.AddWithValue("u", s.Unidade1);
                await restaura.ExecuteNonQueryAsync();
            }

            var durante = await SnapshotAsync();
            await tx.CommitAsync();
            Assert.True((await JulgarAsync(s, s.Unidade1, null, durante, DateTimeOffset.UtcNow.AddHours(1))).ReceivedBeforeRestoration);
            Assert.False((await JulgarAsync(s, s.Unidade2, null, durante, DateTimeOffset.UtcNow.AddHours(1))).ReceivedBeforeRestoration);
        }

        // Rollback: nada é gravado, e o contexto (ativo) nunca marca.
        await StatusAsync(s, $"/business-units/{s.Unidade2}", false);
        await StatusAsync(s, $"/business-units/{s.Unidade2}", true);
        var base2 = await SnapshotAsync();
        await StatusAsync(s, $"/business-units/{s.Unidade2}", false);
        await using (var conexao = Abrir())
        {
            await using var tx = await conexao.BeginTransactionAsync();
            await using (var restaura = new NpgsqlCommand("UPDATE tenancy.business_units SET is_active = TRUE, reactivated_at = now() WHERE tenant_id = @t AND id = @u", conexao, tx))
            {
                restaura.Parameters.AddWithValue("t", s.C.Tenant.TenantId.Value);
                restaura.Parameters.AddWithValue("u", s.Unidade2);
                await restaura.ExecuteNonQueryAsync();
            }

            var durante = await SnapshotAsync();
            await tx.RollbackAsync();
            var estado = await JulgarAsync(s, s.Unidade2, null, durante, DateTimeOffset.UtcNow.AddHours(1));
            Assert.False(estado.IsOperational); // continua bloqueada (o rollback não restaurou nada)
            _ = base2;
        }
    }

    [Fact]
    public async Task Alteracao_real_de_abrangencia_marca_so_o_contexto_que_passou_a_ser_atendido_e_nao_o_que_continuou_atendido()
    {
        var s = await MontarAsync("g3");
        await using var servidor = s.Api;
        var setor = await s.C.ComoAsync(s.C.ContextoDeSistema, async sp => (await sp.GetRequiredService<IaBimeta.Tenancy.Application.StructureAdminService>().CreateDepartmentAsync(s.C.OrganizacaoId, null, "Triagem g3", null)).Id);

        async Task AbrangenciaAsync(params Guid[] unidades)
        {
            using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Put, $"/departments/{setor}/coverage", new
            {
                mode = "Selected",
                targets = unidades.Select(u => new { organizationId = s.C.OrganizacaoId, businessUnitId = (Guid?)u }).ToArray(),
            });
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        }

        await AbrangenciaAsync(s.Unidade1);
        var antes = await SnapshotAsync(); // a mensagem chega: só a matriz é atendida
        await AbrangenciaAsync(s.Unidade1, s.Unidade2); // a filial passa a ser atendida; a matriz CONTINUA atendida
        var depois = await SnapshotAsync();
        var futuro = DateTimeOffset.UtcNow.AddHours(1);

        var continuo = await JulgarAsync(s, s.Unidade1, setor, antes, futuro);
        Assert.True(continuo.IsOperational);
        Assert.False(continuo.ReceivedBeforeRestoration); // continuamente atendido: nunca marca

        var novo = await JulgarAsync(s, s.Unidade2, setor, antes, futuro);
        Assert.True(novo.IsOperational);
        Assert.True(novo.ReceivedBeforeRestoration); // passou a ser atendido depois da recepção

        Assert.False((await JulgarAsync(s, s.Unidade2, setor, depois, futuro)).ReceivedBeforeRestoration); // recebida depois da alteração: normal
    }

    private async Task<object?> EscalarAsync(string sql, params (string Nome, object Valor)[] parametros)
    {
        await using var conexao = Abrir();
        await using var comando = new NpgsqlCommand(sql, conexao);
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        var r = await comando.ExecuteScalarAsync();
        return r is DBNull ? null : r;
    }
}
