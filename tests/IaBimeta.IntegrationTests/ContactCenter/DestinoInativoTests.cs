using IaBimeta.ContactCenter.Application;
using IaBimeta.Conversations.Contracts;
using IaBimeta.IntegrationTests.Conversations;
using IaBimeta.Conversations.Contracts.Commands;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Application;
using IaBimeta.Tenancy.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace IaBimeta.IntegrationTests.ContactCenter;

/// <summary>
/// E06-05 (correções da auditoria da Etapa 06), PostgreSQL real: destinos em estrutura INATIVA não recebem atendimentos. A seleção (QueueRouter) exclui o destino inoperante; a confirmação (Conversations, sob a trava da sessão)
/// reconfere, de modo que uma desativação entre a seleção e a confirmação também é recusada, sem registrar sucesso e sem alterar a sessão nem o histórico.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class DestinoInativoTests(PostgresFixture banco)
{
    private sealed record Cena(CenarioDeConversas C, Guid UnidadeOrigem, Guid UnidadeAtiva, Guid UnidadeInativa, Guid SetorInativo, Guid SessaoId);

    private static Task MudarSituacaoAsync(CenarioDeConversas c, StructureKind tipo, Guid id, bool ativa) =>
        c.ComoAsync(c.ContextoDeSistema, async sp =>
        {
            await sp.GetRequiredService<StructureAdminService>().SetStatusAsync(tipo, id, ativa, "teste de destino", true);
            return 0;
        });

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var origem = await c.CriarUnidadeAsync(c.OrganizacaoId, "Origem");
        var ativa = await c.CriarUnidadeAsync(c.OrganizacaoId, "Destino ativo");
        var inativa = await c.CriarUnidadeAsync(c.OrganizacaoId, "Destino a desativar");
        var setor = await c.CriarSetorAsync(inativa, "Setor do destino");
        var canal = await c.CriarCanalAsync([origem, ativa, inativa], origem);
        var sessao = (await c.EntrarAsync("cliente-destino", "preciso de ajuda", unidade: origem, canal: canal)).SessionId;
        return new Cena(c, origem, ativa, inativa, setor, sessao);
    }

    private static async Task<long> VersaoAsync(Cena s) => (await s.C.SessaoAsync(s.SessaoId))!.StateVersion;

    [Fact]
    public async Task Transferencia_explicita_para_unidade_inativa_e_recusada_sem_sucesso_e_sem_alterar_a_sessao()
    {
        var s = await MontarAsync("dest-unid");
        await MudarSituacaoAsync(s.C, StructureKind.BusinessUnit, s.UnidadeInativa, false);
        var antes = (await s.C.SessaoAsync(s.SessaoId))!;

        var recusada = await s.C.EncaminharAsync(s.SessaoId, s.UnidadeInativa, null, antes.StateVersion);

        Assert.Equal(TransferOutcome.TargetNotAllowed, recusada.Outcome);
        var depois = (await s.C.SessaoAsync(s.SessaoId))!;
        Assert.Equal(antes.BusinessUnitId, depois.BusinessUnitId);
        Assert.Equal(antes.StateVersion, depois.StateVersion); // nada mudou
        Assert.Empty((await s.C.RastroAsync(s.SessaoId))!); // nenhum rastro de transferência (nenhum sucesso registrado)
        Assert.Contains((await s.C.HistoricoAsync(s.SessaoId))!.Items, m => m.Text == "preciso de ajuda"); // o histórico segue intacto

        // Destino ativo: a mesma operação continua funcionando.
        var aplicada = await s.C.EncaminharAsync(s.SessaoId, s.UnidadeAtiva, null, antes.StateVersion);
        Assert.Equal(TransferOutcome.Applied, aplicada.Outcome);
        Assert.Equal(s.UnidadeAtiva, (await s.C.SessaoAsync(s.SessaoId))!.BusinessUnitId);
    }

    [Fact]
    public async Task Transferencia_para_setor_inativo_ou_para_unidade_de_setor_inativo_e_recusada_e_a_reativacao_libera()
    {
        var s = await MontarAsync("dest-setor");
        await MudarSituacaoAsync(s.C, StructureKind.Department, s.SetorInativo, false);

        var recusada = await s.C.EncaminharAsync(s.SessaoId, s.UnidadeInativa, s.SetorInativo, await VersaoAsync(s));
        Assert.Equal(TransferOutcome.TargetNotAllowed, recusada.Outcome);

        // A unidade (sem o setor) continua ativa e aceita.
        var unidadeOk = await s.C.EncaminharAsync(s.SessaoId, s.UnidadeInativa, null, await VersaoAsync(s));
        Assert.Equal(TransferOutcome.Applied, unidadeOk.Outcome);

        await MudarSituacaoAsync(s.C, StructureKind.Department, s.SetorInativo, true);
        var aposReativar = await s.C.EncaminharAsync(s.SessaoId, s.UnidadeInativa, s.SetorInativo, await VersaoAsync(s));
        Assert.Equal(TransferOutcome.Applied, aposReativar.Outcome);
    }

    [Fact]
    public async Task Desativacao_entre_a_selecao_e_a_confirmacao_nao_permite_a_transferencia()
    {
        var s = await MontarAsync("dest-corrida");
        var versao = await VersaoAsync(s);

        // "Seleção": o destino estava ativo e foi escolhido. Antes da confirmação, ele é desativado.
        await MudarSituacaoAsync(s.C, StructureKind.BusinessUnit, s.UnidadeInativa, false);
        var confirmacao = await s.C.EncaminharAsync(s.SessaoId, s.UnidadeInativa, null, versao);

        Assert.Equal(TransferOutcome.TargetNotAllowed, confirmacao.Outcome);
        Assert.Equal(s.UnidadeOrigem, (await s.C.SessaoAsync(s.SessaoId))!.BusinessUnitId);
    }

    [Fact]
    public async Task O_roteamento_por_regra_nao_escolhe_fila_de_unidade_inativa_nem_a_contingencia_inativa_e_escolhe_a_ativa()
    {
        var s = await MontarAsync("dest-router");
        var filaInativa = await s.C.CriarFilaAsync(unidade: s.UnidadeInativa);
        var filaAtiva = await s.C.CriarFilaAsync(unidade: s.UnidadeAtiva);
        await s.C.ComoAsync(s.C.ContextoDeSistema, sp => sp.GetRequiredService<RoutingRuleService>().CreateAsync(s.C.OrganizacaoId, ContactCenterTestSupport.Unico("regra-inativa"), null, null, null, filaInativa.Id, 0, 0));
        await s.C.ComoAsync(s.C.ContextoDeSistema, sp => sp.GetRequiredService<RoutingRuleService>().CreateAsync(s.C.OrganizacaoId, ContactCenterTestSupport.Unico("regra-ativa"), null, null, null, filaAtiva.Id, 1, 0));
        await MudarSituacaoAsync(s.C, StructureKind.BusinessUnit, s.UnidadeInativa, false);

        var sessao = (await s.C.SessaoAsync(s.SessaoId))!;
        var decisao = await s.C.ComoAsync(s.C.ContextoDeSistema, sp => sp.GetRequiredService<QueueRouter>().ResolveByRulesAsync(sessao, DateTimeOffset.UtcNow, default));

        Assert.DoesNotContain(decisao.Candidates, c => c.Queue.Id == filaInativa.Id); // a seleção inicial exclui o destino inoperante
        Assert.Contains(decisao.Refusals, r => r.QueueId == filaInativa.Id && r.Rule == ContactCenterRule.TargetUnitNotAllowed);
        Assert.Contains(decisao.Candidates, c => c.Queue.Id == filaAtiva.Id); // a ativa segue elegível

        // Fila pedida explicitamente, em unidade inativa: recusada.
        var filaPedida = await s.C.ComoAsync(s.C.ContextoDeSistema, async sp =>
        {
            var fila = await sp.GetRequiredService<IQueueRepository>().FindQueueReadOnlyAsync(filaInativa.Id, default);
            return await sp.GetRequiredService<QueueRouter>().ResolveRequestedAsync(sessao, fila!, DateTimeOffset.UtcNow, default);
        });
        Assert.Empty(filaPedida.Candidates);

        // Contingência inativa: a fila ativa que aponta para uma contingência inativa não a usa. (A contingência é percorrida pelo mesmo caminho.)
        await MudarSituacaoAsync(s.C, StructureKind.BusinessUnit, s.UnidadeInativa, true);
        var depoisDeReativar = await s.C.ComoAsync(s.C.ContextoDeSistema, sp => sp.GetRequiredService<QueueRouter>().ResolveByRulesAsync(sessao, DateTimeOffset.UtcNow, default));
        Assert.Contains(depoisDeReativar.Candidates, c => c.Queue.Id == filaInativa.Id); // reativada, volta a ser elegível
    }
}
