using System.Net;
using IaBimeta.AiGateway.Application;
using IaBimeta.Channels.Application;
using IaBimeta.Channels.Domain;
using IaBimeta.Channels.Infrastructure;
using IaBimeta.IntegrationTests.Agents;
using IaBimeta.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// P1-02 (revisão do Codex, Etapa 05): a admissão FINAL do Sender também vale para a resposta GERADA pela IA. A verificação inicial pode ser atravessada por uma desativação (ou por uma desativação seguida de reativação) durante
/// a espera de vazão ou as gravações preparatórias; a reconsulta do estado persistido, imediatamente antes do adaptador, impede o envio. Api e Worker reais, PostgreSQL real, Graph API simulada; as intercalações são
/// reproduzidas de forma DETERMINÍSTICA (decorador do balde de vazão e trava de linha no despacho), sem atrasos arbitrários.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SenderIaDesativadaDuranteOEnvioTests(PostgresFixture banco)
{
    private const string Cliente = "5511999990081";

    private sealed class ControleDeVazao
    {
        private int _armado;

        public TaskCompletionSource Chegou { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Liberar { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public void Armar() => Interlocked.Exchange(ref _armado, 1);

        public bool TentarSegurar() => Interlocked.CompareExchange(ref _armado, 0, 1) == 1;
    }

    private sealed class BaldeQueEspera(IAccountSendStateStore interno, ControleDeVazao controle) : IAccountSendStateStore
    {
        public async Task<SendAcquireResult> TryAcquireAsync(Guid accountId, CancellationToken cancellationToken)
        {
            if (controle.TentarSegurar())
            {
                controle.Chegou.TrySetResult();
                await controle.Liberar.Task.WaitAsync(cancellationToken);
            }

            return await interno.TryAcquireAsync(accountId, cancellationToken);
        }

        public Task ApplyCooldownAsync(Guid accountId, TimeSpan duration, CancellationToken cancellationToken) => interno.ApplyCooldownAsync(accountId, duration, cancellationToken);

        public Task<bool> PauseAsync(Guid accountId, string reason, CancellationToken cancellationToken) => interno.PauseAsync(accountId, reason, cancellationToken);

        public Task<bool> ResumeAsync(Guid accountId, CancellationToken cancellationToken) => interno.ResumeAsync(accountId, cancellationToken);

        public Task SetThroughputAsync(Guid accountId, int? perSecond, CancellationToken cancellationToken) => interno.SetThroughputAsync(accountId, perSecond, cancellationToken);

        public Task<AccountSendState?> FindAsync(Guid accountId, CancellationToken cancellationToken) => interno.FindAsync(accountId, cancellationToken);
    }

    private static Action<IServiceCollection> Decorar(ControleDeVazao controle) => servicos =>
    {
        var original = servicos.Last(d => d.ServiceType == typeof(IAccountSendStateStore));
        servicos.Remove(original);
        servicos.Add(new ServiceDescriptor(
            typeof(IAccountSendStateStore),
            sp => new BaldeQueEspera(
                (IAccountSendStateStore)(original.ImplementationFactory is { } fabrica ? fabrica(sp) : ActivatorUtilities.CreateInstance(sp, original.ImplementationType!)),
                controle),
            original.Lifetime));
    };

    private async Task<EnsaioDeWhatsApp> IniciarAsync(ControleDeVazao controle, string prefixo)
    {
        var e = await EnsaioDeWhatsApp.IniciarAsync(banco, prefixo, servicosDoWorker: Decorar(controle));
        await e.Ia.CadastrarChaveAsync();
        e.Ia.OpenAi.Roteiros.Definir(EnsaioDeIa.ChaveCanario, (_, _) => Task.FromResult(ServidorOpenAiSimulado.Sucesso(CenarioDeAgentes.Responder("Ola, tudo bem?"), 150, 0, 25, "req_ia_desativada")));
        return e;
    }

    private static Task AlterarIaAsync(EnsaioDeWhatsApp e, bool ativar) =>
        e.Ia.ComoSistemaAsync(async sp =>
        {
            await sp.GetRequiredService<AiProviderAdminService>().SetAiEnabledAsync(ativar);
            return true;
        });

    private static Task<List<IaBimeta.Channels.Domain.OutboundMessage>> DespachosAsync(EnsaioDeWhatsApp e) =>
        e.Ia.ComoSistemaAsync(sp => sp.GetRequiredService<ChannelsDbContext>().OutboundMessages.AsNoTracking().ToListAsync());

    private static Task<Guid> TenantDoEnsaioAsync(EnsaioDeWhatsApp e) =>
        e.Ia.ComoSistemaAsync(sp => Task.FromResult(sp.GetRequiredService<IRequestContextAccessor>().GetRequired().TenantId.Value));

    private static async Task AguardarAsync(Task tarefa, string descricao)
    {
        try
        {
            await tarefa.WaitAsync(TimeSpan.FromSeconds(40));
        }
        catch (TimeoutException)
        {
            Assert.Fail($"Tempo esgotado: {descricao}");
        }
    }

    /// <summary>Leva o Sender até a gravação da tentativa e a SEGURA ali (vazão liberada, trava de linha tomada pelo teste); devolve a transação que segura a trava.</summary>
    private async Task<(Npgsql.NpgsqlConnection Conexao, Npgsql.NpgsqlTransaction Transacao)> SegurarNaGravacaoDaTentativaAsync(EnsaioDeWhatsApp e, ControleDeVazao controle, string wamid, string nome)
    {
        controle.Armar();
        Assert.Equal(HttpStatusCode.OK, await e.EnviarWebhookAsync(e.PayloadDeTexto(wamid, Cliente, nome, "Oi")));
        await AguardarAsync(controle.Chegou.Task, "o Sender deveria chegar ao controle de vazão (IA ativada)");

        var tenant = await TenantDoEnsaioAsync(e);
        var conexao = new Npgsql.NpgsqlConnection(banco.ConnectionString);
        await conexao.OpenAsync();
        var transacao = await conexao.BeginTransactionAsync();
        await using (var trava = new Npgsql.NpgsqlCommand("SELECT 1 FROM channels.outbound_messages WHERE tenant_id = @t FOR UPDATE", conexao, transacao))
        {
            trava.Parameters.AddWithValue("t", tenant);
            Assert.NotNull(await trava.ExecuteScalarAsync());
        }

        controle.Liberar.SetResult();
        await using var observador = new Npgsql.NpgsqlConnection(banco.ConnectionString);
        await observador.OpenAsync();
        var esperando = false;
        for (var i = 0; i < 400 && !esperando; i++)
        {
            await using var consulta = new Npgsql.NpgsqlCommand("SELECT count(*) FROM pg_stat_activity WHERE wait_event_type = 'Lock' AND query ILIKE '%outbound_messages%'", observador);
            esperando = Convert.ToInt32(await consulta.ExecuteScalarAsync()) > 0;
            if (!esperando)
            {
                await Task.Delay(50);
            }
        }

        Assert.True(esperando, "o Sender deveria ficar esperando a gravação da tentativa");
        return (conexao, transacao);
    }

    private static void AssertSuprimida(IaBimeta.Channels.Domain.OutboundMessage despacho)
    {
        // Registro visível e definitivo; a tentativa que não houve não conta; nada marcado como enviado nem incerto.
        Assert.Equal((IaBimeta.Channels.Domain.OutboundState.Failed, 0, "ai-disabled"), (despacho.State, despacho.Attempts, despacho.ErrorCode));
        Assert.False(despacho.MayHaveReachedProvider);
        Assert.Null(despacho.ProviderMessageId);
    }

    [Fact]
    public async Task IA_desativada_durante_a_espera_da_vazao_nao_chama_o_provedor_e_a_resposta_gerada_falha_de_forma_visivel_sem_tentativa()
    {
        var controle = new ControleDeVazao();
        await using var e = await IniciarAsync(controle, "sndia1");
        controle.Armar();

        Assert.Equal(HttpStatusCode.OK, await e.EnviarWebhookAsync(e.PayloadDeTexto("wamid.IADIS001", Cliente, "IaDis", "Oi")));
        await AguardarAsync(controle.Chegou.Task, "o Sender deveria chegar ao controle de vazão (IA ativada)");
        var sessao = await e.EsperarSessaoAsync("IaDis");

        await AlterarIaAsync(e, ativar: false);
        controle.Liberar.SetResult();

        await e.EsperarEntregaAsync(sessao, "Failed");
        Assert.Empty(e.Graph.Capturas);
        AssertSuprimida(Assert.Single(await DespachosAsync(e)));
    }

    [Fact]
    public async Task IA_desativada_durante_a_gravacao_da_tentativa_e_barrada_pela_admissao_final_e_nenhuma_tentativa_inexistente_e_contabilizada()
    {
        var controle = new ControleDeVazao();
        await using var e = await IniciarAsync(controle, "sndia2");
        var (conexao, transacao) = await SegurarNaGravacaoDaTentativaAsync(e, controle, "wamid.IADIS002", "IaDisDois");
        await using var _ = conexao;
        await using var __ = transacao;
        var sessao = await e.EsperarSessaoAsync("IaDisDois");

        await AlterarIaAsync(e, ativar: false);
        await transacao.RollbackAsync();

        await e.EsperarEntregaAsync(sessao, "Failed");
        Assert.Empty(e.Graph.Capturas);
        AssertSuprimida(Assert.Single(await DespachosAsync(e)));
    }

    [Fact]
    public async Task Desativacao_seguida_de_reativacao_durante_a_espera_nao_envia_a_resposta_antiga_e_a_reativacao_nao_a_reenvia()
    {
        var controle = new ControleDeVazao();
        await using var e = await IniciarAsync(controle, "sndia3");
        controle.Armar();

        Assert.Equal(HttpStatusCode.OK, await e.EnviarWebhookAsync(e.PayloadDeTexto("wamid.IADIS003", Cliente, "IaDisTres", "Oi")));
        await AguardarAsync(controle.Chegou.Task, "o Sender deveria chegar ao controle de vazão (IA ativada)");
        var sessao = await e.EsperarSessaoAsync("IaDisTres");

        await AlterarIaAsync(e, ativar: false);
        await AlterarIaAsync(e, ativar: true);
        controle.Liberar.SetResult();

        // A resposta nasceu ANTES da reativação: não volta a ser elegível. Falha definitiva e visível; nenhuma chamada ao provedor.
        await e.EsperarEntregaAsync(sessao, "Failed");
        Assert.Empty(e.Graph.Capturas);
        AssertSuprimida(Assert.Single(await DespachosAsync(e)));

        // Nenhum reenvio automático depois: o despacho segue como estava e o provedor segue sem chamadas.
        await Task.Delay(TimeSpan.FromSeconds(3));
        Assert.Empty(e.Graph.Capturas);
        AssertSuprimida(Assert.Single(await DespachosAsync(e)));
    }

    [Fact]
    public async Task Desativacao_seguida_de_reativacao_durante_a_gravacao_da_tentativa_nao_envia_a_resposta_antiga_e_nao_contabiliza_tentativa()
    {
        var controle = new ControleDeVazao();
        await using var e = await IniciarAsync(controle, "sndia4");
        var (conexao, transacao) = await SegurarNaGravacaoDaTentativaAsync(e, controle, "wamid.IADIS004", "IaDisQuatro");
        await using var _ = conexao;
        await using var __ = transacao;
        var sessao = await e.EsperarSessaoAsync("IaDisQuatro");

        await AlterarIaAsync(e, ativar: false);
        await AlterarIaAsync(e, ativar: true);
        await transacao.RollbackAsync();

        await e.EsperarEntregaAsync(sessao, "Failed");
        Assert.Empty(e.Graph.Capturas);
        AssertSuprimida(Assert.Single(await DespachosAsync(e)));
    }

    [Fact]
    public async Task Com_a_IA_ativada_a_resposta_gerada_continua_sendo_enviada_normalmente()
    {
        var controle = new ControleDeVazao();
        await using var e = await IniciarAsync(controle, "sndia5");

        Assert.Equal(HttpStatusCode.OK, await e.EnviarWebhookAsync(e.PayloadDeTexto("wamid.IADIS005", Cliente, "IaAtiva", "Oi")));
        await e.EsperarSessaoAsync("IaAtiva");

        await e.EsperarAsync(async () => (await DespachosAsync(e)).Any(d => d.State == IaBimeta.Channels.Domain.OutboundState.Sent), "a resposta gerada deveria ser enviada com a IA ativada");
        Assert.NotEmpty(e.Graph.Capturas);
        Assert.Equal(1, Assert.Single(await DespachosAsync(e)).Attempts);
    }
}
