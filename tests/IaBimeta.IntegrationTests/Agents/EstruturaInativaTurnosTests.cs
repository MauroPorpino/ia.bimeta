using IaBimeta.Agents.Application;
using IaBimeta.Agents.Domain;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Application;
using IaBimeta.Tenancy.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace IaBimeta.IntegrationTests.Agents;

/// <summary>
/// E06-04 e E06-07 (correções da auditoria da Etapa 06), PostgreSQL real, Agents e Conversations reais, modelo simulado: com a estrutura da sessão (organização, unidade ou setor) INATIVA nenhum turno de IA nasce nem responde; depois da
/// reativação, a entrada ANTIGA não gera turno (nem um que seria cancelado e recriado a cada ciclo do reconciliador, nem resposta retroativa), a mensagem fica preservada e uma mensagem NOVA é atendida normalmente.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class EstruturaInativaTurnosTests(PostgresFixture banco)
{
    private static Task MudarSituacaoAsync(CenarioDeAgentes a, StructureKind tipo, Guid id, bool ativa) =>
        a.C.ComoAsync(a.C.ContextoDeSistema, async sp =>
        {
            await sp.GetRequiredService<StructureAdminService>().SetStatusAsync(tipo, id, ativa, "teste de turnos", true);
            return 0;
        });

    private async Task<(CenarioDeAgentes A, Guid Unidade, Guid Setor, ChannelInstanceId Canal)> MontarAsync(string prefixo)
    {
        var a = await CenarioDeAgentes.CriarAsync(banco, prefixo);
        a.Roteiro = _ => a.Sucesso(CenarioDeAgentes.Responder("Resposta da IA."));
        var unidade = await a.C.CriarUnidadeAsync(a.C.OrganizacaoId, "Unidade dos turnos");
        var setor = await a.C.CriarSetorAsync(unidade, "Setor dos turnos");
        var canal = await a.C.CriarCanalAsync([unidade], unidade);
        return (a, unidade, setor, canal);
    }

    private static Task<IaBimeta.Conversations.Contracts.Commands.IngestInboundMessageResult> EntrarAsync(CenarioDeAgentes a, string contato, string texto, Guid unidade, Guid setor, ChannelInstanceId canal) =>
        a.C.EntrarAsync(contato, texto, quando: a.Relogio.GetUtcNow(), unidade: unidade, setor: setor, canal: canal);

    [Theory]
    [InlineData(StructureKind.BusinessUnit)]
    [InlineData(StructureKind.Department)]
    public async Task Entrada_antiga_da_desativacao_nao_gera_turno_em_nenhum_ciclo_nem_resposta_retroativa_e_a_mensagem_nova_e_atendida(StructureKind alvo)
    {
        var (a, unidade, setor, canal) = await MontarAsync($"estr-turno-{alvo}".ToLowerInvariant());
        var estrutura = alvo == StructureKind.BusinessUnit ? unidade : setor;

        // A entrada chega e a estrutura é desativada ANTES de o evento ser entregue ao Agents (o evento fica no outbox).
        var antiga = await EntrarAsync(a, "cliente-antigo", "mensagem da desativação", unidade, setor, canal);
        a.Avancar(TimeSpan.FromSeconds(1));
        await MudarSituacaoAsync(a, alvo, estrutura, false);
        a.Avancar(TimeSpan.FromMinutes(1));
        await a.RelayAsync(); // entrega durante a desativação
        a.Avancar(TimeSpan.FromSeconds(30));
        Assert.Empty(await a.ExecutarAsync());
        await a.ReconciliadorDoWorker().RunOnceAsync(default);
        Assert.Empty(await a.TurnosAsync(antiga.SessionId)); // inativa: nenhum turno nasce, nem pelo reconciliador

        // Reativada: a entrada é ANTERIOR à reativação e não vira turno, por mais ciclos que passem (E06-07: nada de recriar turno a cancelar).
        a.Avancar(TimeSpan.FromMinutes(5));
        await MudarSituacaoAsync(a, alvo, estrutura, true);
        for (var ciclo = 0; ciclo < 4; ciclo++)
        {
            a.Avancar(TimeSpan.FromMinutes(2));
            await a.RelayAsync();
            await a.ReconciliadorDoWorker().RunOnceAsync(default);
            Assert.Empty(await a.ExecutarAsync());
        }

        Assert.Empty(await a.TurnosAsync(antiga.SessionId)); // nenhum turno (nem terminal) para a entrada antiga
        Assert.Empty(await a.RespostasDaIAAsync(antiga.SessionId)); // nenhuma resposta retroativa
        Assert.Equal(0, a.ChamadasAoModelo);
        Assert.Contains((await a.C.HistoricoAsync(antiga.SessionId))!.Items, m => m.Text == "mensagem da desativação"); // a mensagem fica preservada

        // Uma mensagem NOVA, depois da reativação, é atendida normalmente (uma resposta).
        await EntrarAsync(a, "cliente-antigo", "mensagem depois da reativacao", unidade, setor, canal);
        await a.RelayAsync();
        a.Avancar(TimeSpan.FromSeconds(5));
        Assert.Equal(TurnRunOutcome.Replied, Assert.Single(await a.ExecutarAsync()).Outcome);
        Assert.Single(await a.RespostasDaIAAsync(antiga.SessionId));
    }

    [Fact]
    public async Task Mensagem_nova_durante_a_desativacao_nao_gera_turno_nem_resposta()
    {
        var (a, unidade, setor, canal) = await MontarAsync("estr-turno-durante");
        await MudarSituacaoAsync(a, StructureKind.BusinessUnit, unidade, false);
        a.Avancar(TimeSpan.FromSeconds(10));

        var entrada = await EntrarAsync(a, "cliente-durante", "ola durante a desativacao", unidade, setor, canal);
        await a.RelayAsync();
        a.Avancar(TimeSpan.FromSeconds(30));

        Assert.Empty(await a.ExecutarAsync());
        await a.ReconciliadorDoWorker().RunOnceAsync(default);
        Assert.Empty(await a.TurnosAsync(entrada.SessionId));
        Assert.Empty(await a.RespostasDaIAAsync(entrada.SessionId));
        Assert.Equal(0, a.ChamadasAoModelo);
    }

    [Fact]
    public async Task Turno_admitido_antes_da_desativacao_nao_responde_durante_ela_e_e_cancelado_na_reativacao_sem_resposta()
    {
        var (a, unidade, setor, canal) = await MontarAsync("estr-turno-admitido");
        var entrada = await EntrarAsync(a, "cliente-admitido", "pergunta com turno agendado", unidade, setor, canal);
        await a.RelayAsync(); // o turno nasce (agendado) com a estrutura ativa
        Assert.Single(await a.TurnosAsync(entrada.SessionId));

        await MudarSituacaoAsync(a, StructureKind.BusinessUnit, unidade, false);
        a.Avancar(TimeSpan.FromSeconds(10)); // o turno está devido, mas a estrutura está inativa
        await a.ExecutarAsync();
        Assert.Empty(await a.RespostasDaIAAsync(entrada.SessionId));
        Assert.Equal(0, a.ChamadasAoModelo);

        a.Avancar(TimeSpan.FromMinutes(5));
        await MudarSituacaoAsync(a, StructureKind.BusinessUnit, unidade, true);
        for (var ciclo = 0; ciclo < 3; ciclo++)
        {
            a.Avancar(TimeSpan.FromMinutes(2));
            await a.ExecutarAsync();
            await a.ReconciliadorDoWorker().RunOnceAsync(default);
        }

        Assert.Empty(await a.RespostasDaIAAsync(entrada.SessionId)); // sem resposta retroativa
        Assert.Equal(0, a.ChamadasAoModelo);
        var turnos = await a.TurnosAsync(entrada.SessionId);
        Assert.Single(turnos); // o turno antigo foi cancelado uma vez; nenhum turno novo foi recriado
        Assert.Equal(AiTurnState.Cancelled, turnos[0].State);
    }
}
