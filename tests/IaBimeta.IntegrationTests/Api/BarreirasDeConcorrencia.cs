using Npgsql;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// Barreiras de concorrência REUTILIZÁVEIS dos testes contra PostgreSQL real (07.1, P3 da Família C).
///
/// CONDIÇÕES DE EXECUÇÃO: o banco de teste deve estar EXCLUSIVO durante a execução (nenhum outro processo, agente ou
/// suíte usando o mesmo banco ao mesmo tempo). Mesmo assim a barreira NÃO depende dessa exclusividade para a correção
/// da identificação: ela só reconhece a espera de um backend que esteja BLOQUEADO PELO BACKEND (PID) que o próprio teste
/// segura, por <c>pg_blocking_pids</c>. A contagem global de esperas (<c>pg_locks WHERE NOT granted</c>,
/// <c>pg_stat_activity WHERE wait_event_type = 'Lock'</c>) é um falso positivo: qualquer espera de OUTRA conexão, de outro
/// teste ou de outro processo a satisfazia, e o teste seguia adiante antes de a operação sob teste ter chegado à trava.
///
/// Uso típico:
/// <code>
/// await using var segurando = await BackendDeTeste.AbrirAsync();
/// await segurando.ExecAsync("BEGIN");
/// await segurando.ExecAsync("UPDATE ... ");                                    // segura a trava
/// var operacao = Task.Run(() =&gt; ...);                                          // a operação sob teste
/// await BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(segurando.Pid); // o backend DA OPERAÇÃO está esperando o NOSSO backend
/// await segurando.ExecAsync("COMMIT");
/// </code>
/// </summary>
internal static class BarreirasDeConcorrencia
{
    public static readonly TimeSpan LimitePadrao = TimeSpan.FromSeconds(20);

    /// <summary>Os PIDs dos backends hoje em espera de trava bloqueados por <paramref name="pidBloqueador"/> (use antes de iniciar a operação para ignorar esperas já existentes).</summary>
    public static async Task<IReadOnlyList<int>> EsperasBloqueadasPorAsync(int pidBloqueador, string? trechoDaConsulta = null)
    {
        await using var conexao = new NpgsqlConnection(TestDatabase.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand(
            @"SELECT a.pid FROM pg_stat_activity a
              WHERE a.datname = current_database() AND a.pid <> pg_backend_pid() AND a.wait_event_type = 'Lock'
                AND @bloqueador = ANY (pg_blocking_pids(a.pid))
                AND (@trecho::text IS NULL OR a.query ILIKE @trecho::text)
              ORDER BY a.pid",
            conexao);
        comando.Parameters.AddWithValue("bloqueador", pidBloqueador);
        comando.Parameters.AddWithValue("trecho", (object?)(trechoDaConsulta is null ? null : "%" + trechoDaConsulta + "%") ?? DBNull.Value);
        var pids = new List<int>();
        await using var leitor = await comando.ExecuteReaderAsync();
        while (await leitor.ReadAsync())
        {
            pids.Add(leitor.GetInt32(0));
        }

        return pids;
    }

    /// <summary>
    /// Espera até existir um backend em espera de trava bloqueado por <paramref name="pidBloqueador"/> (e fora de <paramref name="ignorar"/>), e devolve o PID dele. Uma espera de qualquer OUTRO backend não satisfaz.
    /// <see cref="TimeoutException"/> se não chegar no limite.
    /// </summary>
    public static async Task<int> AguardarEsperaBloqueadaPorAsync(int pidBloqueador, TimeSpan? limite = null, string? trechoDaConsulta = null, IReadOnlyCollection<int>? ignorar = null)
    {
        var fim = DateTime.UtcNow + (limite ?? LimitePadrao);
        while (true)
        {
            var esperas = await EsperasBloqueadasPorAsync(pidBloqueador, trechoDaConsulta);
            var elegivel = esperas.Where(p => ignorar is null || !ignorar.Contains(p)).ToList();
            if (elegivel.Count > 0)
            {
                return elegivel[0];
            }

            if (DateTime.UtcNow >= fim)
            {
                throw new TimeoutException($"nenhum backend chegou a esperar o backend {pidBloqueador} (esperas de outras conexões não contam).");
            }

            await Task.Delay(25);
        }
    }

    /// <summary>Espera o backend <paramref name="pidEsperando"/> (conhecido) ficar em espera de trava bloqueado exatamente por <paramref name="pidBloqueador"/>.</summary>
    public static async Task AguardarBackendEsperandoAsync(int pidEsperando, int pidBloqueador, TimeSpan? limite = null)
    {
        var fim = DateTime.UtcNow + (limite ?? LimitePadrao);
        while (!(await EsperasBloqueadasPorAsync(pidBloqueador)).Contains(pidEsperando))
        {
            if (DateTime.UtcNow >= fim)
            {
                throw new TimeoutException($"o backend {pidEsperando} não chegou a esperar o backend {pidBloqueador}.");
            }

            await Task.Delay(25);
        }
    }

    public static async Task<int> PidDoBackendAsync(NpgsqlConnection conexao)
    {
        await using var comando = new NpgsqlCommand("SELECT pg_backend_pid()", conexao);
        return Convert.ToInt32(await comando.ExecuteScalarAsync());
    }
}

/// <summary>Uma conexão dedicada do teste (um backend com PID conhecido) para segurar travas, transações e comandos em nome de uma "operação concorrente".</summary>
internal sealed class BackendDeTeste : IAsyncDisposable
{
    private readonly NpgsqlConnection _conexao;

    private BackendDeTeste(NpgsqlConnection conexao, int pid)
    {
        _conexao = conexao;
        Pid = pid;
    }

    public int Pid { get; }

    public static async Task<BackendDeTeste> AbrirAsync()
    {
        var conexao = new NpgsqlConnection(TestDatabase.ConnectionString);
        await conexao.OpenAsync();
        return new BackendDeTeste(conexao, await BarreirasDeConcorrencia.PidDoBackendAsync(conexao));
    }

    public async Task ExecAsync(string sql, params (string Nome, object Valor)[] parametros)
    {
        await using var comando = new NpgsqlCommand(sql, _conexao);
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        await comando.ExecuteNonQueryAsync();
    }

    public async ValueTask DisposeAsync()
    {
        try
        {
            if (_conexao.State == System.Data.ConnectionState.Open)
            {
                await using var desfazer = new NpgsqlCommand("ROLLBACK", _conexao);
                await desfazer.ExecuteNonQueryAsync();
            }
        }
        catch (PostgresException)
        {
            // sem transação aberta: o ROLLBACK só avisa
        }

        await _conexao.DisposeAsync();
    }
}
