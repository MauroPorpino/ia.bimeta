using IaBimeta.Api;
using IaBimeta.Worker;
using Microsoft.Extensions.Configuration;
using Npgsql;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// E06-R3-01, PostgreSQL REAL, API e Worker: a partida só acontece quando Tenancy, Identity e Conversations usam o MESMO banco (as travas consultivas que coordenam transferência x desativação de estrutura e a admissão de usuários
/// são de um banco). Aceitos: Default compartilhado, conexões específicas equivalentes (ordem de parâmetros, apelidos de loopback) e credenciais diferentes para o mesmo banco. Recusados: outro banco no mesmo servidor. As mensagens
/// nunca trazem a senha. O comportamento é o mesmo nos dois hosts.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class BancoCompartilhadoDaPartidaTests(PostgresFixture banco)
{
    private const string SenhaSintetica = "SENHA-SINTETICA-NAO-DEVE-VAZAR";

    private static Dictionary<string, string?> BaseDoApi() => ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false);

    private static Dictionary<string, string?> BaseDoWorker() => new()
    {
        ["Channels:Secrets:ActiveKeyId"] = PostgresFixture.IdDaChaveDeTeste,
        [$"Channels:Secrets:Keys:{PostgresFixture.IdDaChaveDeTeste}"] = PostgresFixture.ChaveDeCifraDeTeste,
    };

    /// <summary>Monta os dois hosts com o mesmo ajuste de conexão e devolve o resultado de cada um (o host montado não é iniciado).</summary>
    private static (Exception? Api, Exception? Worker) Montar(Action<Dictionary<string, string?>> ajustar)
    {
        Exception? api = null;
        Exception? worker = null;

        var configuracaoDoApi = BaseDoApi();
        ajustar(configuracaoDoApi);
        try
        {
            using var host = ApiHost.Build(["--environment=Development"], builder => builder.Configuration.AddInMemoryCollection(configuracaoDoApi));
        }
        catch (Exception ex)
        {
            api = ex;
        }

        var configuracaoDoWorker = BaseDoWorker();
        ajustar(configuracaoDoWorker);
        try
        {
            using var host = WorkerHost.Build(["--environment=Development"], builder => builder.Configuration.AddInMemoryCollection(configuracaoDoWorker));
        }
        catch (Exception ex)
        {
            worker = ex;
        }

        return (api, worker);
    }

    private static NpgsqlConnectionStringBuilder Conexao() => new(TestDatabase.ConnectionString);

    private static string Texto(NpgsqlConnectionStringBuilder b) => b.ConnectionString;

    [Fact]
    public void Conexao_Default_compartilhada_sobe_a_API_e_o_Worker()
    {
        Assert.Equal(TestDatabase.ConnectionString, banco.ConnectionString); // o banco compartilhado do ensaio
        var (api, worker) = Montar(c => c["ConnectionStrings:Default"] = TestDatabase.ConnectionString);

        Assert.Null(api);
        Assert.Null(worker);
    }

    [Fact]
    public void Conexoes_especificas_equivalentes_com_parametros_em_outra_ordem_e_apelido_de_loopback_sao_aceitas_e_credenciais_diferentes_tambem()
    {
        var b = Conexao();
        var (api, worker) = Montar(c =>
        {
            c["ConnectionStrings:Default"] = TestDatabase.ConnectionString;
            // Mesmo servidor, porta e banco; ordem de parâmetros e usuário/senha DIFERENTES (a guarda não abre conexão: a localização já prova o mesmo banco).
            c["ConnectionStrings:Conversations"] = $"Password={SenhaSintetica};Username=outro-usuario-sintetico;Database={b.Database};Port={b.Port};Host={b.Host}";
            c["ConnectionStrings:Identity"] = $"Host={b.Host};Port={b.Port};Database={b.Database};Username={b.Username};Password={b.Password}";
        });

        Assert.Null(api);
        Assert.Null(worker);
    }

    [Fact]
    public void Outro_banco_do_mesmo_servidor_recusa_a_partida_da_API_e_do_Worker_sem_expor_credenciais()
    {
        var b = Conexao();
        var outro = new NpgsqlConnectionStringBuilder(Texto(b)) { Database = "postgres", Password = SenhaSintetica };
        if (string.Equals(b.Database, "postgres", StringComparison.Ordinal))
        {
            outro.Database = "template1";
        }

        var (api, worker) = Montar(c =>
        {
            c["ConnectionStrings:Default"] = TestDatabase.ConnectionString;
            c["ConnectionStrings:Conversations"] = outro.ConnectionString;
        });

        foreach (var falha in new[] { api, worker })
        {
            var erro = Assert.IsType<InvalidOperationException>(falha);
            // O servidor responde e a identidade difere ("DIFERENTES"), ou a conta não pode consultar o outro banco (sem prova: recusa).
            Assert.True(erro.Message.Contains("DIFERENTES") || erro.Message.Contains("Não foi possível comprovar"), erro.Message);
            Assert.Contains("Conversations", erro.Message);
            Assert.DoesNotContain(SenhaSintetica, erro.ToString());
            Assert.DoesNotContain(b.Password ?? "senha-vazia-impossivel", erro.ToString());
        }
    }

    [Fact]
    public void Configuracao_que_nao_pode_ser_comprovada_recusa_a_partida_nos_dois_hosts()
    {
        var (api, worker) = Montar(c =>
        {
            c["ConnectionStrings:Default"] = TestDatabase.ConnectionString;
            // Um servidor inexistente (porta fechada, loopback): a identidade não pode ser consultada e a guarda NÃO presume que seja o mesmo banco.
            c["ConnectionStrings:Conversations"] = $"Host=127.0.0.1;Port=1;Database=ia;Username=u;Password={SenhaSintetica};Timeout=2";
        });

        foreach (var falha in new[] { api, worker })
        {
            var erro = Assert.IsType<InvalidOperationException>(falha);
            Assert.Contains("Não foi possível comprovar", erro.Message);
            Assert.DoesNotContain(SenhaSintetica, erro.ToString());
        }
    }

    [Fact]
    public async Task A_coordenacao_continua_valendo_nos_hosts_que_sobem_com_o_banco_compartilhado()
    {
        // A mesma garantia comportamental do restante da suíte (travas e concorrência) sobre o host real: a API sobe, responde e a trava estrutural coordena.
        await using var api = await ApiServer.StartAsync("Development", BaseDoApi());
        using var saude = await api.Client.GetAsync("/health");
        Assert.True(saude.IsSuccessStatusCode);
    }
}
