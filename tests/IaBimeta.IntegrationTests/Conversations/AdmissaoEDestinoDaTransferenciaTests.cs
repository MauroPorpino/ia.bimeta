using System.Net;
using IaBimeta.Conversations.Contracts;
using IaBimeta.Conversations.Contracts.Commands;
using IaBimeta.IntegrationTests.Api;
using IaBimeta.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace IaBimeta.IntegrationTests.Conversations;

/// <summary>
/// Quinta auditoria (01/12/2026), com PostgreSQL real e a API real para a estrutura.
/// R5-02: uma transferência pendente NÃO é efetivada depois que o DESTINO perde e recupera a abrangência (o corte do destino vale como o da origem), sem alterar localização, versão, histórico de transferências nem fila.
/// R5-03: a ADMISSÃO da mensagem do cliente é decidida pelo estado CONFIRMADO do contexto lido na transação do registro, não por relógio: a mensagem que chega com a restauração ainda SEM commit (ou depois revertida) é preservada e
/// marcada, e nunca entra no snapshot do modelo como pendente; a que chega depois da confirmação entra normalmente; os contextos não afetados não são tocados.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AdmissaoEDestinoDaTransferenciaTests(PostgresFixture banco)
{
    private sealed record Cena(CenarioDeConversas C, ApiServer Api, string Admin, Guid OrgA, Guid OrgB, Guid U1, Guid U2, Guid S1, Guid S2);

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await api.LoginAsync(await banco.CriarAdministradorDoTenantAsync(c.Tenant));
        var orgB = (await banco.CriarOrganizacaoAsync(c.Tenant, "Organização B " + prefixo)).Id;
        var u1 = await c.CriarUnidadeAsync(c.OrganizacaoId, "Matriz " + prefixo, matriz: true);
        var u2 = await c.CriarUnidadeAsync(c.OrganizacaoId, "Filial " + prefixo);
        var s1 = await c.CriarSetorAsync(u1, "Triagem");
        var s2 = await c.CriarSetorAsync(u2, "Exames");
        return new Cena(c, api, admin, c.OrganizacaoId, orgB, u1, u2, s1, s2);
    }

    private NpgsqlConnection Abrir()
    {
        var conexao = new NpgsqlConnection(banco.ConnectionString);
        conexao.Open();
        return conexao;
    }

    private async Task<long> EscalarAsync(string sql, params (string Nome, object Valor)[] parametros)
    {
        await using var conexao = Abrir();
        await using var comando = new NpgsqlCommand(sql, conexao);
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        return Convert.ToInt64(await comando.ExecuteScalarAsync());
    }

    private static async Task StatusAsync(Cena s, string rota, bool ativo)
    {
        using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, rota + "/status", new { active = ativo, reason = "R5", confirmed = true });
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
    }

    private static async Task CoberturaAsync(Cena s, Guid setor, params (Guid Org, Guid? Unidade)[] alvos)
    {
        using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Put, $"/departments/{setor}/coverage", new { mode = "Selected", targets = alvos.Select(a => new { organizationId = a.Org, businessUnitId = a.Unidade }).ToArray() });
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    private static Task<TransferSessionResult> TransferirAsync(Cena s, Guid sessao, Guid unidade, Guid? setor, long versao, DateTimeOffset? intencao) =>
        s.C.ComoAsync(s.C.ContextoDeSistema, sp => sp.GetRequiredService<IHandlingCommands>().TransferSessionAsync(
            new TransferSessionCommand(sessao, unidade, setor, versao, Guid.NewGuid(), "r5-02", IntentStartedAt: intencao)));

    // ------------------------------------------------------------------ R5-02

    [Fact]
    public async Task Transferencia_pendente_nao_e_efetivada_quando_o_destino_perde_e_recupera_a_abrangencia_e_nada_muda_na_localizacao_nem_no_historico()
    {
        var s = await MontarAsync("r502");
        await using var servidor = s.Api;
        var sessao = (await s.C.EntrarAsync("5511999995021", unidade: s.U1, setor: s.S1)).SessionId;
        var antes = (await s.C.SessaoAsync(sessao))!;
        var intencaoAntiga = DateTimeOffset.UtcNow.AddSeconds(-30); // a intenção de transferir para o setor da Filial nasce AGORA, com o destino atendido

        // O destino perde a abrangência e a recupera; nenhum Worker observa o intervalo (a transferência pendente fica parada).
        await CoberturaAsync(s, s.S2, (s.OrgB, null));
        await CoberturaAsync(s, s.S2, (s.OrgA, s.U2));

        var recusada = await TransferirAsync(s, sessao, s.U2, s.S2, antes.StateVersion, intencaoAntiga);
        Assert.Equal(TransferOutcome.StructureNotOperational, recusada.Outcome);

        var depois = (await s.C.SessaoAsync(sessao))!;
        Assert.Equal(antes.BusinessUnitId, depois.BusinessUnitId); // localização intacta
        Assert.Equal(antes.DepartmentId, depois.DepartmentId);
        Assert.Equal(antes.StateVersion, depois.StateVersion);
        Assert.Equal(antes.PlacementEpoch, depois.PlacementEpoch);
        Assert.Empty(await s.C.RastroAsync(sessao) ?? Array.Empty<SessionTransferView>()); // nenhum rastro de transferência

        // Uma intenção NOVA, iniciada depois da recuperação, é efetivada: a continuidade legítima não é afetada.
        var nova = await TransferirAsync(s, sessao, s.U2, s.S2, antes.StateVersion, DateTimeOffset.UtcNow.AddSeconds(1));
        Assert.Equal(TransferOutcome.Applied, nova.Outcome);
        Assert.Equal(s.U2, (await s.C.SessaoAsync(sessao))!.BusinessUnitId);
    }

    [Fact]
    public async Task Transferencia_com_destino_que_nunca_perdeu_a_abrangencia_continua_valendo_mesmo_com_intencao_antiga()
    {
        var s = await MontarAsync("r502-controle");
        await using var servidor = s.Api;
        var sessao = (await s.C.EntrarAsync("5511999995022", unidade: s.U1, setor: s.S1)).SessionId;
        var v = (await s.C.SessaoAsync(sessao))!.StateVersion;

        var r = await TransferirAsync(s, sessao, s.U2, s.S2, v, DateTimeOffset.UtcNow.AddMinutes(-10));
        Assert.Equal(TransferOutcome.Applied, r.Outcome); // sem corte no destino, nada a recusar
    }

    // ------------------------------------------------------------------ R5-03

    private async Task<bool> MarcadaAsync(Guid mensagem) =>
        await EscalarAsync("select count(*) from conversations.messages where id = @m and received_while_structure_blocked", ("m", mensagem)) == 1;

    [Fact]
    public async Task Mensagem_recebida_com_a_restauracao_sem_commit_e_marcada_nao_entra_no_snapshot_e_a_posterior_a_confirmacao_entra_normalmente()
    {
        var s = await MontarAsync("r503");
        await using var servidor = s.Api;
        var primeira = await s.C.EntrarAsync("5511999995031", unidade: s.U1, setor: s.S1);
        var sessao = primeira.SessionId;
        Assert.False(await MarcadaAsync(primeira.MessageId)); // contexto operando: sem marca

        await StatusAsync(s, $"/business-units/{s.U1}", false);

        // A restauração (reativação da unidade) executada mas AINDA SEM COMMIT: o estado confirmado continua bloqueado.
        using var restauracao = Abrir();
        using var tx = restauracao.BeginTransaction();
        using (var cmd = new NpgsqlCommand("UPDATE tenancy.business_units SET is_active = TRUE, reactivated_at = now() WHERE tenant_id = @t AND id = @u", restauracao, tx))
        {
            cmd.Parameters.AddWithValue("t", s.C.Tenant.TenantId.Value);
            cmd.Parameters.AddWithValue("u", s.U1);
            Assert.Equal(1, cmd.ExecuteNonQuery());
        }

        var durante = await s.C.EntrarAsync("5511999995031", unidade: s.U1, setor: s.S1); // chega no intervalo
        Assert.Equal(sessao, durante.SessionId);
        tx.Commit();

        Assert.True(await MarcadaAsync(durante.MessageId)); // preservada e marcada
        var historico = await s.C.HistoricoAsync(sessao);
        Assert.True(historico!.Items.Single(m => m.Id == durante.MessageId).ReceivedWhileStructureBlocked); // visível ao atendente

        // O turno que nasce depois da restauração NÃO a trata como pendente nem a manda ao modelo: nada pendente.
        var turnoId = Guid.NewGuid();
        var turno = await s.C.IniciarTurnoAsync(sessao, turnoId);
        Assert.NotNull(turno.Snapshot);
        Assert.DoesNotContain(turno.Snapshot!.Messages, m => m.MessageId == durante.MessageId);
        Assert.Equal(turno.Snapshot.LastInboundSeq, turno.Snapshot.AnsweredThroughSeq);
        await s.C.EncerrarTurnoAsync(sessao, turnoId, turno.Grant!.Epoch);

        // Uma mensagem NOVA, depois da confirmação, é normal (não marcada) e a do intervalo bloqueado continua fora das pendentes.
        var depois = await s.C.EntrarAsync("5511999995031", unidade: s.U1, setor: s.S1);
        Assert.False(await MarcadaAsync(depois.MessageId));
        var turno2 = await s.C.IniciarTurnoAsync(sessao, Guid.NewGuid(), lease: 2);
        var pendentes = turno2.Snapshot!.Messages.Where(m => m.IsPending).Select(m => m.MessageId).ToList();
        Assert.Contains(depois.MessageId, pendentes);
        Assert.DoesNotContain(durante.MessageId, pendentes); // a do intervalo bloqueado nunca é pendente, nem com uma mensagem legítima depois dela
    }

    [Fact]
    public async Task Mensagem_recebida_com_a_restauracao_revertida_tambem_e_marcada_e_os_contextos_nao_afetados_nao_sao_tocados()
    {
        var s = await MontarAsync("r503-rollback");
        await using var servidor = s.Api;
        var afetada = await s.C.EntrarAsync("5511999995041", unidade: s.U1, setor: s.S1);
        var outra = await s.C.EntrarAsync("5511999995042", unidade: s.U2, setor: s.S2); // contexto que NUNCA é afetado
        await StatusAsync(s, $"/business-units/{s.U1}", false);

        using var restauracao = Abrir();
        using var tx = restauracao.BeginTransaction();
        using (var cmd = new NpgsqlCommand("UPDATE tenancy.business_units SET is_active = TRUE, reactivated_at = now() WHERE tenant_id = @t AND id = @u", restauracao, tx))
        {
            cmd.Parameters.AddWithValue("t", s.C.Tenant.TenantId.Value);
            cmd.Parameters.AddWithValue("u", s.U1);
            cmd.ExecuteNonQuery();
        }

        var durante = await s.C.EntrarAsync("5511999995041", unidade: s.U1, setor: s.S1);
        var doOutro = await s.C.EntrarAsync("5511999995042", unidade: s.U2, setor: s.S2);
        tx.Rollback(); // a restauração foi desfeita: o contexto continua bloqueado

        Assert.Equal(afetada.SessionId, durante.SessionId);
        Assert.True(await MarcadaAsync(durante.MessageId));
        Assert.False(await MarcadaAsync(doOutro.MessageId)); // o contexto não afetado continua normal
        Assert.False(await MarcadaAsync(outra.MessageId));
    }

    [Fact]
    public async Task Retirada_e_restauracao_rapidas_da_abrangencia_marcam_a_mensagem_do_intervalo_bloqueado_e_nao_a_posterior()
    {
        var s = await MontarAsync("r503-abrangencia");
        await using var servidor = s.Api;
        var sessao = (await s.C.EntrarAsync("5511999995051", unidade: s.U2, setor: s.S2)).SessionId;

        await CoberturaAsync(s, s.S2, (s.OrgB, null)); // retirada: o contexto deixa de ser atendido
        var bloqueada = await s.C.EntrarAsync("5511999995051", unidade: s.U2, setor: s.S2);
        await CoberturaAsync(s, s.S2, (s.OrgA, s.U2)); // restauração
        var posterior = await s.C.EntrarAsync("5511999995051", unidade: s.U2, setor: s.S2);

        Assert.Equal(sessao, bloqueada.SessionId);
        Assert.True(await MarcadaAsync(bloqueada.MessageId));
        Assert.False(await MarcadaAsync(posterior.MessageId));
    }
}
