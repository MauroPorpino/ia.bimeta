using Npgsql;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// 07.1 (P3): prova que a barreira de concorrência identifica a espera pelo backend (PID) e que a espera de OUTRA conexão não a satisfaz (o predicado antigo, a contagem global de esperas, satisfazia). Contra PostgreSQL real; o banco de
/// teste deve estar exclusivo (ver <see cref="BarreirasDeConcorrencia"/>).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BarreirasDeConcorrenciaTests
{
    private static async Task<long> EscalarAsync(string sql)
    {
        await using var conexao = new NpgsqlConnection(TestDatabase.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand(sql, conexao);
        return Convert.ToInt64(await comando.ExecuteScalarAsync());
    }

    [Fact]
    public async Task Espera_de_outra_conexao_nao_satisfaz_a_barreira_e_a_espera_do_backend_esperado_satisfaz()
    {
        var chaveA = $"barreira-a-{Guid.NewGuid():N}";
        var chaveB = $"barreira-b-{Guid.NewGuid():N}";
        await using var segurandoA = await BackendDeTeste.AbrirAsync();
        await using var segurandoB = await BackendDeTeste.AbrirAsync();
        await segurandoA.ExecAsync("SELECT pg_advisory_lock(hashtextextended(@k, 0))", ("k", chaveA));
        await segurandoB.ExecAsync("SELECT pg_advisory_lock(hashtextextended(@k, 0))", ("k", chaveB));

        // Uma OUTRA conexão (a "isca": outro teste, outro processo) espera a trava A.
        await using var isca = await BackendDeTeste.AbrirAsync();
        var esperaDaIsca = Task.Run(() => isca.ExecAsync("SELECT pg_advisory_lock(hashtextextended(@k, 0))", ("k", chaveA)));
        var pidDaIsca = await BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(segurandoA.Pid);
        Assert.Equal(isca.Pid, pidDaIsca);

        // O predicado ANTIGO (qualquer espera de trava advisory no banco) já estaria satisfeito, sem que ninguém espere o backend B: falso positivo.
        Assert.True(await EscalarAsync("SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND NOT granted") >= 1);

        // A barreira por PID NÃO se satisfaz com a espera da isca: ninguém espera o backend B.
        await Assert.ThrowsAsync<TimeoutException>(() => BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(segurandoB.Pid, TimeSpan.FromMilliseconds(600)));
        Assert.Empty(await BarreirasDeConcorrencia.EsperasBloqueadasPorAsync(segurandoB.Pid));

        // A operação ESPERADA (outro backend) passa a esperar o backend B: a barreira a identifica pelo PID e ignora a isca.
        await using var operacao = await BackendDeTeste.AbrirAsync();
        var esperaDaOperacao = Task.Run(() => operacao.ExecAsync("SELECT pg_advisory_lock(hashtextextended(@k, 0))", ("k", chaveB)));
        var pidDaOperacao = await BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(segurandoB.Pid);
        Assert.Equal(operacao.Pid, pidDaOperacao);
        Assert.NotEqual(pidDaIsca, pidDaOperacao);
        await BarreirasDeConcorrencia.AguardarBackendEsperandoAsync(operacao.Pid, segurandoB.Pid);

        // Esperas já conhecidas podem ser ignoradas (a barreira de uma segunda operação não se satisfaz com a primeira).
        await Assert.ThrowsAsync<TimeoutException>(() => BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(segurandoB.Pid, TimeSpan.FromMilliseconds(600), ignorar: new[] { operacao.Pid }));

        // Libera tudo (sem espera pendurada).
        await segurandoA.ExecAsync("SELECT pg_advisory_unlock(hashtextextended(@k, 0))", ("k", chaveA));
        await segurandoB.ExecAsync("SELECT pg_advisory_unlock(hashtextextended(@k, 0))", ("k", chaveB));
        await esperaDaIsca.WaitAsync(TimeSpan.FromSeconds(20));
        await esperaDaOperacao.WaitAsync(TimeSpan.FromSeconds(20));
    }
}
