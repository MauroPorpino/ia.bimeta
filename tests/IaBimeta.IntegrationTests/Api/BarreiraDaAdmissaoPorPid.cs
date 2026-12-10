using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;
using Npgsql;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// 07.1 (E071-08-05): barreira por PID para as esperas pela trava de admissão do tenant quando quem a segura é uma operação em processo (sem conexão própria do teste). O PID do dono é achado em <c>pg_locks</c> pela
/// CHAVE da trava (a mesma da produção) e só conta a espera de backend BLOQUEADO por esse PID (<see cref="BarreirasDeConcorrencia"/>): a espera de outra conexão, de outro tenant ou de outro teste não satisfaz.
/// </summary>
internal static class BarreiraDaAdmissaoPorPid
{
    public static async Task<int> PidDoDonoAsync(TenantId tenant, TimeSpan? limite = null)
    {
        var fim = DateTime.UtcNow + (limite ?? BarreirasDeConcorrencia.LimitePadrao);
        await using var conexao = new NpgsqlConnection(TestDatabase.ConnectionString);
        await conexao.OpenAsync();
        while (true)
        {
            await using var comando = new NpgsqlCommand(
                "SELECT l.pid FROM pg_locks l WHERE l.locktype = 'advisory' AND l.granted AND ((l.classid::bigint << 32) | l.objid::bigint) = hashtextextended(@k, 0)",
                conexao);
            comando.Parameters.AddWithValue("k", UserAdmissionLock.KeyFor(tenant));
            if (await comando.ExecuteScalarAsync() is int pid)
            {
                return pid;
            }

            if (DateTime.UtcNow >= fim)
            {
                throw new TimeoutException("ninguém segura a trava de admissão do tenant.");
            }

            await Task.Delay(25);
        }
    }

    /// <summary>Espera até haver <paramref name="quantas"/> backends em espera de trava BLOQUEADOS pelo dono atual da trava de admissão do tenant (as requisições estão paradas na admissão).</summary>
    public static async Task AguardarEsperasAsync(TenantId tenant, int quantas, TimeSpan? limite = null)
    {
        var pidDoDono = await PidDoDonoAsync(tenant, limite);
        var fim = DateTime.UtcNow + (limite ?? BarreirasDeConcorrencia.LimitePadrao);
        while ((await BarreirasDeConcorrencia.EsperasBloqueadasPorAsync(pidDoDono, "pg_advisory_xact_lock")).Count < quantas)
        {
            if (DateTime.UtcNow >= fim)
            {
                throw new TimeoutException($"menos de {quantas} requisição(ões) chegaram à espera pelo backend {pidDoDono}, dono da trava de admissão (esperas de outras conexões não contam).");
            }

            await Task.Delay(25);
        }
    }
}
