using IaBimeta.ContactCenter.Application;
using IaBimeta.ContactCenter.Domain;
using IaBimeta.Conversations.Application;
using IaBimeta.Conversations.Contracts;
using IaBimeta.Conversations.Contracts.Commands;
using IaBimeta.IntegrationTests.Conversations;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Application;
using IaBimeta.Tenancy.Contracts.Queries;
using IaBimeta.Tenancy.Domain;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace IaBimeta.IntegrationTests.ContactCenter;

/// <summary>
/// Etapa 06 (E06-05, BL-39 reclassificado como P1), PostgreSQL real e INTERCALAÇÕES DETERMINÍSTICAS (interceptadores e esperas por evidência do banco, nunca por atraso arbitrário). O ponto de linearização da transferência é a trava
/// estrutural do tenant: a confirmação toma o modo COMPARTILHADO, depois da trava da sessão, e lê o gate DENTRO dela; a desativação toma o modo EXCLUSIVO. Por isso: desativação confirmada antes = transferência recusada; transferência que
/// tomou a trava primeiro = admitida, e a desativação espera o commit; tenants diferentes nunca se esperam. Substitui a prova anterior, que aceitava a transferência depois da leitura do gate como "janela residual".
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class JanelaDaDesativacaoNaTransferenciaTests(PostgresFixture banco)
{
    private sealed record Cena(CenarioDeConversas C, Guid Origem, Guid Destino, Guid SessaoId);

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var origem = await c.CriarUnidadeAsync(c.OrganizacaoId, "Origem");
        var destino = await c.CriarUnidadeAsync(c.OrganizacaoId, "Destino");
        var sessao = (await c.EntrarAsync("cliente-janela", "preciso de ajuda", unidade: origem)).SessionId;
        return new Cena(c, origem, destino, sessao);
    }

    private static Task MudarSituacaoAsync(CenarioDeConversas c, Guid unidade, bool ativa) =>
        c.ComoAsync(c.ContextoDeSistema, async sp =>
        {
            await sp.GetRequiredService<StructureAdminService>().SetStatusAsync(StructureKind.BusinessUnit, unidade, ativa, "janela de teste", true);
            return 0;
        });

    private static Task<bool> OperacionalAsync(CenarioDeConversas c, Guid unidade) =>
        c.ComoAsync(c.ContextoDeSistema, async sp => (await sp.GetRequiredService<IStructureOperationGate>().GetAsync(c.Tenant.TenantId, c.OrganizacaoId, unidade, null)).IsOperational);

    /// <summary>Espera, olhando o PRÓPRIO banco, até haver uma sessão aguardando uma trava consultiva: a evidência de que a desativação está bloqueada pela transferência em curso (sem atraso arbitrário).</summary>
    private async Task AguardarEsperaPorTravaConsultivaAsync()
    {
        await using var conexao = new NpgsqlConnection(banco.ConnectionString);
        await conexao.OpenAsync();
        var limite = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < limite)
        {
            await using var comando = new NpgsqlCommand("SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND NOT granted AND database = (SELECT oid FROM pg_database WHERE datname = current_database())", conexao);
            if ((long)(await comando.ExecuteScalarAsync())! > 0)
            {
                return;
            }

            await Task.Delay(25);
        }

        throw new TimeoutException("Nenhuma sessão apareceu aguardando a trava consultiva.");
    }

    private async Task<TransferSessionResult> EncaminharAsync(Cena s, Func<Interceptador<IBusinessUnitDirectory>, Task>? aoValidarDestino = null, Func<Interceptador<IStructureOperationGate>, Task>? aoLerGate = null)
    {
        var versao = (await s.C.SessaoAsync(s.SessaoId))!.StateVersion;
        return await s.C.ComoAsync(s.C.ContextoDeSistema, async sp =>
        {
            var argumentos = new List<object>();
            if (aoValidarDestino is not null)
            {
                var (diretorio, controle) = Interceptador<IBusinessUnitDirectory>.Envolver(sp.GetRequiredService<IBusinessUnitDirectory>());
                await aoValidarDestino(controle);
                argumentos.Add(diretorio);
            }

            if (aoLerGate is not null)
            {
                var (porta, controle) = Interceptador<IStructureOperationGate>.Envolver(sp.GetRequiredService<IStructureOperationGate>());
                await aoLerGate(controle);
                argumentos.Add(porta);
            }

            var tratamento = ActivatorUtilities.CreateInstance<HandlingService>(sp, [.. argumentos]);
            return await tratamento.TransferSessionAsync(new TransferSessionCommand(s.SessaoId, s.Destino, null, versao, Guid.NewGuid(), "janela-de-teste"));
        });
    }

    // Cenário A

    [Fact]
    public async Task A_desativacao_confirmada_depois_da_validacao_do_destino_e_antes_da_confirmacao_recusa_a_transferencia_e_preserva_o_estado()
    {
        var s = await MontarAsync("janela-a");
        var antes = (await s.C.SessaoAsync(s.SessaoId))!;

        // O destino é validado como existente e ATIVO (a "seleção"); logo em seguida, ANTES de a confirmação tomar a trava estrutural, a desativação confirma (em outro escopo, com o próprio Tenancy).
        var resultado = await EncaminharAsync(s, aoValidarDestino: controle =>
        {
            controle.Depois("FindOrganizationIdAsync", () => MudarSituacaoAsync(s.C, s.Destino, false));
            return Task.CompletedTask;
        });

        Assert.Equal(TransferOutcome.TargetNotAllowed, resultado.Outcome);
        var depois = (await s.C.SessaoAsync(s.SessaoId))!;
        Assert.Equal(s.Origem, depois.BusinessUnitId); // continua onde estava
        Assert.Equal(antes.StateVersion, depois.StateVersion);
        Assert.Equal(antes.PlacementEpoch, depois.PlacementEpoch);
        Assert.Equal(antes.ResponderRef, depois.ResponderRef); // a responsabilidade original
        Assert.Empty((await s.C.RastroAsync(s.SessaoId))!); // nenhum efeito parcial: sem rastro de transferência
        Assert.Contains((await s.C.HistoricoAsync(s.SessaoId))!.Items, m => m.Text == "preciso de ajuda"); // o histórico e a mensagem pendente continuam
        Assert.False(await OperacionalAsync(s.C, s.Destino));
    }

    // Cenário B

    [Fact]
    public async Task B_transferencia_que_tomou_a_trava_primeiro_e_admitida_e_a_desativacao_espera_o_commit_sem_janela()
    {
        var s = await MontarAsync("janela-b");
        Task? desativacao = null;
        var bloqueouNaTrava = false;

        // A leitura do gate acontece DENTRO da trava compartilhada. Logo depois, outra operação tenta desativar o destino: ela PRECISA ficar bloqueada (evidência no banco) até a transferência confirmar.
        var resultado = await EncaminharAsync(s, aoLerGate: controle =>
        {
            controle.Depois("GetAsync", async () =>
            {
                desativacao = Task.Run(() => MudarSituacaoAsync(s.C, s.Destino, false));
                await AguardarEsperaPorTravaConsultivaAsync();
                bloqueouNaTrava = !desativacao.IsCompleted;
            });
            return Task.CompletedTask;
        });

        Assert.True(bloqueouNaTrava, "a desativação deveria esperar a transferência em curso");
        Assert.Equal(TransferOutcome.Applied, resultado.Outcome); // admitida antes da desativação
        await desativacao!;
        Assert.Equal(s.Destino, (await s.C.SessaoAsync(s.SessaoId))!.BusinessUnitId);
        Assert.False(await OperacionalAsync(s.C, s.Destino)); // e a desativação prosseguiu depois

        // Regras existentes para o atendimento já posicionado numa estrutura desativada: ele permanece (histórico preservado), e NENHUMA nova transferência para ela é admitida.
        var outra = (await s.C.EntrarAsync("cliente-janela-2", "outra", unidade: s.Origem)).SessionId;
        var seguinte = await s.C.EncaminharAsync(outra, s.Destino, null, (await s.C.SessaoAsync(outra))!.StateVersion);
        Assert.Equal(TransferOutcome.TargetNotAllowed, seguinte.Outcome);
        Assert.Single((await s.C.RastroAsync(s.SessaoId))!);
    }

    [Fact]
    public async Task Transferencia_para_destino_ativo_continua_funcionando_com_a_idempotencia_do_identificador()
    {
        var s = await MontarAsync("janela-pos");
        var versao = (await s.C.SessaoAsync(s.SessaoId))!.StateVersion;
        var transferId = Guid.NewGuid();

        var primeira = await s.C.EncaminharAsync(s.SessaoId, s.Destino, null, versao, transferId);
        var repetida = await s.C.EncaminharAsync(s.SessaoId, s.Destino, null, versao, transferId);

        Assert.Equal(TransferOutcome.Applied, primeira.Outcome);
        Assert.Equal(TransferOutcome.AlreadyApplied, repetida.Outcome);
        Assert.Single((await s.C.RastroAsync(s.SessaoId))!);
    }

    // Cenário C

    [Fact]
    public async Task C_o_roteamento_usa_so_a_contingencia_ativa_e_valida_sem_ciclos()
    {
        var s = await MontarAsync("janela-c");
        var alternativa = await s.C.CriarUnidadeAsync(s.C.OrganizacaoId, "Unidade da contingência");
        var principal = await s.C.CriarFilaAsync("Fila principal"); // da organização inteira, fechada hoje
        var contingencia = await s.C.CriarFilaAsync("Fila de contingência", unidade: alternativa);
        await s.C.ConfigurarFilaAsync(principal.Id, contingencia.Id, OutOfHoursBehavior.Fallback);
        await s.C.DefinirHorarioAsync(principal.Id, "UTC", HandoffTestSupport.FechadoHoje());
        await s.C.ConfigurarFilaAsync(contingencia.Id, principal.Id, OutOfHoursBehavior.Fallback); // ciclo principal -> contingência -> principal
        await s.C.CriarRegraAsync(principal.Id);

        var sessao = (await s.C.SessaoAsync(s.SessaoId))!;
        Task<RoutingDecision> Resolver() => s.C.ComoAsync(s.C.ContextoDeSistema, sp => sp.GetRequiredService<QueueRouter>().ResolveByRulesAsync(sessao, DateTimeOffset.UtcNow, default));

        // Contingência em unidade ATIVA: é a escolhida (uma vez), apesar do ciclo.
        var ativa = await Resolver();
        Assert.Equal(contingencia.Id, Assert.Single(ativa.Candidates).Queue.Id);

        // Contingência em unidade INATIVA: não é usada, e nada vai para a fila fechada nem para outro lugar.
        await MudarSituacaoAsync(s.C, alternativa, false);
        var inativa = await Resolver();
        Assert.Empty(inativa.Candidates);
        Assert.NotEmpty(inativa.Refusals);

        // Reativada, volta a ser a contingência válida.
        await MudarSituacaoAsync(s.C, alternativa, true);
        Assert.Equal(contingencia.Id, Assert.Single((await Resolver()).Candidates).Queue.Id);
    }

    // Cenário D

    [Fact]
    public async Task D_a_trava_estrutural_e_por_tenant_a_desativacao_de_um_tenant_nao_bloqueia_a_transferencia_de_outro()
    {
        var x = await MontarAsync("janela-d-x");
        var y = await MontarAsync("janela-d-y");
        var dentro = new TaskCompletionSource();
        var liberar = new TaskCompletionSource();

        // O tenant X está no meio de uma alteração de estrutura (segura a trava EXCLUSIVA dele).
        var segurando = x.C.ComoAsync(x.C.ContextoDeSistema, sp => sp.GetRequiredService<IStructureStore>().RunExclusiveAsync(x.C.Tenant.TenantId, async _ =>
        {
            dentro.SetResult();
            await liberar.Task;
            return true;
        }, default));
        await dentro.Task;

        // A transferência do tenant Y conclui sem esperar; a do tenant X fica bloqueada até a liberação.
        var transferenciaDeX = EncaminharAsync(x);
        await AguardarEsperaPorTravaConsultivaAsync();
        var versaoY = (await y.C.SessaoAsync(y.SessaoId))!.StateVersion;
        var deY = await y.C.EncaminharAsync(y.SessaoId, y.Destino, null, versaoY);
        Assert.Equal(TransferOutcome.Applied, deY.Outcome);
        Assert.False(transferenciaDeX.IsCompleted, "a transferência do tenant X deveria esperar a trava estrutural do próprio tenant");

        liberar.SetResult();
        await segurando;
        Assert.Equal(TransferOutcome.Applied, (await transferenciaDeX).Outcome);
    }
}
