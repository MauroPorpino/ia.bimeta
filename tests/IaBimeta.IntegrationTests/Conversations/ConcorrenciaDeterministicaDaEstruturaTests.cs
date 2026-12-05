using System.Net;
using IaBimeta.Conversations.Application;
using IaBimeta.Conversations.Contracts;
using IaBimeta.Conversations.Contracts.Commands;
using IaBimeta.IntegrationTests.Api;
using IaBimeta.SharedKernel;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace IaBimeta.IntegrationTests.Conversations;

/// <summary>
/// R4-07 (quarta auditoria, 01/12/2026): a concorrência entre a resposta humana e a inativação (ou a alteração de abrangência) da estrutura, DETERMINÍSTICA: as barreiras são as próprias travas consultivas do PostgreSQL, mantidas por uma conexão do teste, e o
/// estado de cada trava (concedida ou em espera) é OBSERVADO em <c>pg_locks</c>; nenhum <c>Task.Delay</c> decide a ordem e o instante de <c>RegisteredAt</c> não é usado como prova. A cena é a mesma da resposta com arquivo (a trava da cota é o ponto de espera
/// entre a leitura do gate e o commit). Cenários: (A) a inativação obtém a trava primeiro; (B/C) a resposta obtém a trava primeiro e espera ENTRE as fases, com a inativação ou a retirada de abrangência concorrente; (D) rollback libera as travas sem efeito parcial.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ConcorrenciaDeterministicaDaEstruturaTests(PostgresFixture banco)
{
    private sealed record Cena(CenarioDeConversas C, ApiServer Api, string Admin, Guid Sessao, Guid Autor, Guid Setor);

    private sealed class VerificadorLimpo : IAttachmentScanner
    {
        public Task<ScanVerdict> ScanAsync(MessageKind kind, string mimeType, ReadOnlyMemory<byte> content, CancellationToken cancellationToken) => Task.FromResult(ScanVerdict.Clean);
    }

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        _ = await banco.CriarOrganizacaoAsync(c.Tenant, "Organização B " + prefixo);
        var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await api.LoginAsync(await banco.CriarAdministradorDoTenantAsync(c.Tenant));
        var unidade = await c.CriarUnidadeAsync(c.OrganizacaoId, "Matriz " + prefixo, matriz: true);
        var setor = await c.CriarSetorAsync(unidade, "Triagem");
        var sessao = (await c.EntrarAsync("5511999991001", unidade: unidade, setor: setor)).SessionId;
        var autor = Guid.NewGuid();
        var v = (await c.SessaoAsync(sessao))!.StateVersion;
        Assert.Equal(TransitionOutcome.Applied, (await c.TransicionarAsync(sessao, HandlingMode.HumanAssisted, autor, v)).Outcome);
        return new Cena(c, api, admin, sessao, autor, setor);
    }

    // ---- As barreiras: travas consultivas reais mantidas por uma conexão do teste, e o que se vê em pg_locks ----

    private NpgsqlConnection Abrir()
    {
        var conexao = new NpgsqlConnection(banco.ConnectionString);
        conexao.Open();
        return conexao;
    }

    private static string ChaveEstrutura(Cena s) => StructureLock.KeyFor(s.C.Tenant.TenantId);

    private static string ChaveCota(Cena s) => $"attachments-quota:{s.C.Tenant.TenantId.Value:N}";

    private static void Comando(NpgsqlConnection conexao, NpgsqlTransaction? tx, string sql, params (string Nome, object Valor)[] parametros)
    {
        using var comando = new NpgsqlCommand(sql, conexao, tx);
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        comando.ExecuteNonQuery();
    }

    /// <summary>Quantas travas consultivas com esta chave estão no estado (concedida ou em espera), no modo informado. A chave é a do texto (<c>hashtextextended</c>), como as travas do produto a calculam.</summary>
    private int Travas(string chave, bool concedida, string modo)
    {
        using var conexao = Abrir();
        using var comando = new NpgsqlCommand(
            "SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND objsubid = 1 AND granted = @g AND mode = @m AND ((classid::bigint << 32) | objid::bigint) = hashtextextended(@k, 0)", conexao);
        comando.Parameters.AddWithValue("g", concedida);
        comando.Parameters.AddWithValue("m", modo);
        comando.Parameters.AddWithValue("k", chave);
        return Convert.ToInt32(comando.ExecuteScalar());
    }

    private static async Task EsperarAsync(Func<bool> condicao, string descricao)
    {
        var limite = DateTime.UtcNow.AddSeconds(30);
        while (!condicao())
        {
            Assert.True(DateTime.UtcNow < limite, $"Condição nunca observada em pg_locks: {descricao}");
            await Task.Yield();
            Thread.Sleep(20); // só a cadência da OBSERVAÇÃO do estado das travas; a ordem dos eventos não depende dele
        }
    }

    private async Task<RegisterHumanReplyResult> ResponderComArquivoAsync(AnexosDeTeste anexos, ComposicaoDeAnexos k, Cena s, CancellationToken ct = default)
    {
        var v = (await s.C.SessaoAsync(s.Sessao))!;
        return await anexos.ComoAsync(k, s.C, sp => sp.GetRequiredService<IHandlingCommands>().RegisterHumanReplyAsync(
            new RegisterHumanReplyCommand(
                s.Sessao, Guid.NewGuid(), s.Autor, new ReplyPrecondition(v.HandlingPeriod, v.PlacementEpoch, ResponderMatch.Exact, s.Autor), v.StateVersion, 0,
                new ReplyContent(string.Empty, Attachment: new OutboundAttachment("foto.png", "image/png", AnexosDeTeste.Png, "Segue")))));
    }

    private async Task<int> HumanasAsync(Cena s) => (await s.C.HistoricoAsync(s.Sessao, 100))!.Items.Count(m => m.Author == MessageAuthor.Human);

    private static Task<HttpResponseMessage> InativarAsync(Cena s) =>
        s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/organizations/{s.C.OrganizacaoId}/status", new { active = false, reason = "R4-07", confirmed = true });

    // ---- (A) a inativação obtém a trava primeiro ----

    [Fact]
    public async Task A_inativacao_obtem_a_trava_primeiro_a_resposta_espera_o_commit_depois_recusa_e_nada_e_gravado()
    {
        var s = await MontarAsync("r407-a");
        await using var servidor = s.Api;
        await using var anexos = new AnexosDeTeste(banco);
        var k = anexos.Criar(verificador: new VerificadorLimpo());
        var eventosAntes = s.C.TotalDeEventosDoTenant;

        using var inativacao = Abrir();
        using var tx = inativacao.BeginTransaction();
        Comando(inativacao, tx, "SELECT pg_advisory_xact_lock(hashtextextended(@k, 0))", ("k", ChaveEstrutura(s))); // a inativação (exclusiva) tomou a trava e ainda não confirmou

        var resposta = ResponderComArquivoAsync(anexos, k, s);
        await EsperarAsync(() => Travas(ChaveEstrutura(s), concedida: false, modo: "ShareLock") == 1, "a resposta aguarda a trava estrutural compartilhada");
        Assert.False(resposta.IsCompleted); // enquanto a inativação não confirma, a resposta NÃO decide nem grava

        // A inativação confirma (a estrutura passa a inativa) e libera a trava: só agora a resposta é avaliada, e vê o contexto inativo.
        Comando(inativacao, tx, "UPDATE tenancy.organizations SET is_active = FALSE, status_changed_at = now() WHERE tenant_id = @t AND id = @o", ("t", s.C.Tenant.TenantId.Value), ("o", s.C.OrganizacaoId));
        tx.Commit();

        Assert.Equal(RegisterHumanReplyOutcome.StructureNotOperational, (await resposta).Outcome);
        Assert.Equal(0, await HumanasAsync(s)); // nenhuma alteração persistida
        Assert.Equal(eventosAntes, s.C.TotalDeEventosDoTenant);
        Assert.Equal(0, AnexosDeTeste.Objetos(k, s.C));
    }

    // ---- (B) a resposta obtém a trava primeiro, (C) e espera ENTRE as fases enquanto a estrutura é alterada ----

    [Theory]
    [InlineData("inativacao")]
    [InlineData("abrangencia")]
    public async Task A_resposta_obtem_a_trava_primeiro_e_espera_entre_as_fases_a_alteracao_concorrente_so_prossegue_depois_do_commit_dela(string alteracao)
    {
        var s = await MontarAsync("r407-bc-" + alteracao);
        await using var servidor = s.Api;
        await using var anexos = new AnexosDeTeste(banco);
        var k = anexos.Criar(verificador: new VerificadorLimpo());

        // A barreira ENTRE AS FASES: a trava da cota é a última da cadeia (sessão → estrutura → cota); com ela retida pelo teste, a resposta já passou pelo gate e espera.
        using var barreira = Abrir();
        using var tx = barreira.BeginTransaction();
        Comando(barreira, tx, "SELECT pg_advisory_xact_lock(hashtextextended(@k, 0))", ("k", ChaveCota(s)));

        var resposta = ResponderComArquivoAsync(anexos, k, s);
        await EsperarAsync(() => Travas(ChaveEstrutura(s), concedida: true, modo: "ShareLock") == 1, "a resposta detém a trava estrutural compartilhada (gate já lido, ainda sem commit)");
        await EsperarAsync(() => Travas(ChaveCota(s), concedida: false, modo: "ExclusiveLock") == 1, "a resposta espera a trava da cota entre as fases");

        // A alteração concorrente (a API real) pede a trava estrutural EXCLUSIVA e fica em espera: a resposta foi admitida antes.
        var concorrente = alteracao == "inativacao"
            ? InativarAsync(s)
            : s.Api.EnviarAsync(s.Admin, HttpMethod.Put, $"/departments/{s.Setor}/coverage", new { mode = "AllTenant" });
        await EsperarAsync(() => Travas(ChaveEstrutura(s), concedida: false, modo: "ExclusiveLock") == 1, "a alteração aguarda a trava estrutural exclusiva");
        Assert.False(concorrente.IsCompleted);
        Assert.False(resposta.IsCompleted);

        // A barreira cai: a resposta confirma PRIMEIRO (efeito anterior preservado) e só então a alteração prossegue.
        tx.Commit();
        Assert.Equal(RegisterHumanReplyOutcome.Applied, (await resposta).Outcome);
        using var resultado = await concorrente;
        Assert.Contains(resultado.StatusCode, new[] { HttpStatusCode.NoContent, HttpStatusCode.OK });
        Assert.Equal(1, await HumanasAsync(s)); // o efeito anterior à alteração está preservado e persistido

        if (alteracao == "inativacao")
        {
            // Depois da inativação efetiva, a resposta seguinte é recusada e nada novo é gravado.
            Assert.Equal(RegisterHumanReplyOutcome.StructureNotOperational, (await ResponderComArquivoAsync(anexos, k, s)).Outcome);
            Assert.Equal(1, await HumanasAsync(s));
        }
    }

    // ---- (D) rollback: libera as travas, sem efeito parcial e sem evento ----

    [Fact]
    public async Task O_rollback_da_resposta_cancelada_entre_as_fases_libera_as_travas_sem_persistencia_parcial_nem_evento()
    {
        var s = await MontarAsync("r407-d");
        await using var servidor = s.Api;
        await using var anexos = new AnexosDeTeste(banco);
        var k = anexos.Criar(verificador: new VerificadorLimpo());
        var eventosAntes = s.C.TotalDeEventosDoTenant;

        using var barreira = Abrir();
        using var tx = barreira.BeginTransaction();
        Comando(barreira, tx, "SELECT pg_advisory_xact_lock(hashtextextended(@k, 0))", ("k", ChaveCota(s)));

        using var cancelamento = new CancellationTokenSource();
        var v = (await s.C.SessaoAsync(s.Sessao))!;
        var resposta = anexos.ComoAsync(k, s.C, sp => sp.GetRequiredService<IHandlingCommands>().RegisterHumanReplyAsync(
            new RegisterHumanReplyCommand(
                s.Sessao, Guid.NewGuid(), s.Autor, new ReplyPrecondition(v.HandlingPeriod, v.PlacementEpoch, ResponderMatch.Exact, s.Autor), v.StateVersion, 0,
                new ReplyContent(string.Empty, Attachment: new OutboundAttachment("foto.png", "image/png", AnexosDeTeste.Png, "Segue"))), cancelamento.Token));
        await EsperarAsync(() => Travas(ChaveEstrutura(s), concedida: true, modo: "ShareLock") == 1, "a resposta detém a trava estrutural compartilhada");
        await EsperarAsync(() => Travas(ChaveCota(s), concedida: false, modo: "ExclusiveLock") == 1, "a resposta espera a cota");

        cancelamento.Cancel();
        await Assert.ThrowsAnyAsync<Exception>(() => resposta);

        // As travas da resposta foram liberadas (a compartilhada saiu; a espera pela cota também), nada ficou persistido e nenhum evento foi publicado.
        await EsperarAsync(() => Travas(ChaveEstrutura(s), concedida: true, modo: "ShareLock") == 0 && Travas(ChaveCota(s), concedida: false, modo: "ExclusiveLock") == 0, "o rollback liberou as travas da resposta");
        Assert.Equal(0, await HumanasAsync(s));
        Assert.Equal(eventosAntes, s.C.TotalDeEventosDoTenant);
        Assert.Equal(0, AnexosDeTeste.Objetos(k, s.C));

        // E a alteração estrutural prossegue SEM esperar a barreira (a trava exclusiva ficou livre): a inativação completa mesmo com a cota ainda retida pelo teste.
        using var inativacao = await InativarAsync(s);
        Assert.Equal(HttpStatusCode.NoContent, inativacao.StatusCode);
        tx.Rollback();
    }
}
