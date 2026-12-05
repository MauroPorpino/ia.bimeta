using System.Net;
using IaBimeta.Conversations.Contracts;
using IaBimeta.Conversations.Contracts.Commands;
using IaBimeta.Conversations.Contracts.Queries;
using IaBimeta.IntegrationTests.Api;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Contracts.Queries;
using Microsoft.Extensions.DependencyInjection;

namespace IaBimeta.IntegrationTests.Conversations;

/// <summary>
/// R4-02 e R4-05 (quarta auditoria, 01/12/2026), com PostgreSQL real e a API real para a abrangência: a abrangência configurada do setor vale para TODOS os contextos, inclusive o da organização responsável e o das unidades; o diretório e o gate dão
/// a MESMA resposta; retirar a abrangência de um contexto bloqueia as operações reais das conversas dele (resposta, assumir, encerrar, transferir); restaurar a abrangência NÃO libera as operações antigas (corte por contexto: <c>OperationalSince</c>),
/// mesmo que nenhum Worker tenha visto o bloqueio; os contextos que continuam atendidos não são tocados. Inclui o corte da intenção pendente (<c>IntentStartedAt</c>) depois da reativação (R4-01).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AbrangenciaEOperacoesDoSetorTests(PostgresFixture banco)
{
    private sealed record Cena(CenarioDeConversas C, ApiServer Api, string Admin, Guid OrgA, Guid OrgB, Guid U1, Guid U2, Guid UB, Guid Setor);

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await api.LoginAsync(await banco.CriarAdministradorDoTenantAsync(c.Tenant));
        var orgB = (await banco.CriarOrganizacaoAsync(c.Tenant, "Organização B " + prefixo)).Id;
        var u1 = await c.CriarUnidadeAsync(c.OrganizacaoId, "Matriz " + prefixo, matriz: true);
        var u2 = await c.CriarUnidadeAsync(c.OrganizacaoId, "Filial " + prefixo);
        var ub = await c.CriarUnidadeAsync(orgB, "Unidade B " + prefixo, matriz: true);
        var setor = await c.CriarSetorAsync(u1, "Triagem");
        return new Cena(c, api, admin, c.OrganizacaoId, orgB, u1, u2, ub, setor);
    }

    private static async Task CoberturaAsync(Cena s, object corpo)
    {
        using var r = await s.Api.EnviarAsync(s.Admin, HttpMethod.Put, $"/departments/{s.Setor}/coverage", corpo);
        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
    }

    private static object Selecionada(params (Guid Org, Guid? Unidade)[] alvos) =>
        new { mode = "Selected", targets = alvos.Select(a => new { organizationId = a.Org, businessUnitId = a.Unidade }).ToArray() };

    private async Task<StructureOperationState> GateAsync(Cena s, Guid org, Guid? unidade, Guid? setor = null)
    {
        await using var escopo = banco.NovoEscopo();
        return await escopo.ServiceProvider.GetRequiredService<IStructureOperationGate>().GetAsync(s.C.Tenant.TenantId, org, unidade, setor ?? s.Setor);
    }

    private async Task<bool> DiretorioAsync(Cena s, Guid org, Guid? unidade)
    {
        await using var escopo = banco.NovoEscopo(s.C.ContextoDeSistema);
        return await escopo.ServiceProvider.GetRequiredService<IStructureDirectory>().DepartmentServesAsync(s.Setor, org, unidade);
    }

    [Fact]
    public async Task A_abrangencia_vale_para_a_organizacao_responsavel_e_para_as_unidades_e_o_diretorio_concorda_com_o_gate()
    {
        var s = await MontarAsync("r402-matriz");
        await using var servidor = s.Api;

        // Own (padrão): só a unidade do setor; a responsável no nível organizacional (unidade omitida); a outra unidade e a outra organização, não.
        // (organização, unidade, esperado operacional)
        async Task ConferirAsync(string rotulo, params (Guid Org, Guid? Unidade, bool Opera)[] esperado)
        {
            foreach (var (org, unidade, opera) in esperado)
            {
                var gate = await GateAsync(s, org, unidade);
                Assert.True(opera == gate.IsOperational, $"{rotulo}: gate para (org={org}, unidade={unidade}) deveria operar={opera}, BlockedBy={gate.BlockedBy}.");
                Assert.True(opera == await DiretorioAsync(s, org, unidade), $"{rotulo}: o diretório divergiu do gate para (org={org}, unidade={unidade}).");
                if (!opera)
                {
                    Assert.Equal("coverage", gate.BlockedBy);
                }
            }
        }

        await ConferirAsync("Own", (s.OrgA, s.U1, true), (s.OrgA, null, true), (s.OrgA, s.U2, false), (s.OrgB, s.UB, false), (s.OrgB, null, false));

        // Selected sem a responsável (só B): a responsável é excluída da abrangência (propriedade administrativa não é autorização operacional).
        await CoberturaAsync(s, Selecionada((s.OrgB, null)));
        await ConferirAsync("Selected só B", (s.OrgA, s.U1, false), (s.OrgA, null, false), (s.OrgA, s.U2, false), (s.OrgB, s.UB, true), (s.OrgB, null, true));

        // Selected com apenas a Filial (U2) da responsável: a unidade do setor (U1) fica de fora.
        await CoberturaAsync(s, Selecionada((s.OrgA, s.U2)));
        await ConferirAsync("Selected só U2", (s.OrgA, s.U1, false), (s.OrgA, s.U2, true), (s.OrgA, null, true), (s.OrgB, s.UB, false));

        // Selected com a responsável inteira e B.
        await CoberturaAsync(s, Selecionada((s.OrgA, null), (s.OrgB, null)));
        await ConferirAsync("Selected A e B", (s.OrgA, s.U1, true), (s.OrgA, s.U2, true), (s.OrgB, s.UB, true));

        // AllOrganization: a responsável inteira (qualquer unidade dela); B não.
        await CoberturaAsync(s, new { mode = "AllOrganization" });
        await ConferirAsync("AllOrganization", (s.OrgA, s.U1, true), (s.OrgA, s.U2, true), (s.OrgB, s.UB, false));

        // AllTenant: todas, inclusive uma organização cadastrada DEPOIS (dinâmico).
        await CoberturaAsync(s, new { mode = "AllTenant" });
        var orgNova = (await banco.CriarOrganizacaoAsync(s.C.Tenant, "Organização nova")).Id;
        await ConferirAsync("AllTenant", (s.OrgA, s.U1, true), (s.OrgB, s.UB, true), (orgNova, null, true));

        // Contexto estruturalmente incoerente (unidade de outra organização) e outro tenant: nunca operam.
        Assert.False((await GateAsync(s, s.OrgA, s.UB)).IsOperational);
        await using var outro = banco.NovoEscopo();
        Assert.False((await outro.ServiceProvider.GetRequiredService<IStructureOperationGate>().GetAsync(new TenantId(Guid.NewGuid()), s.OrgA, s.U1, s.Setor)).IsOperational);
    }

    [Fact]
    public async Task Retirar_a_unidade_da_abrangencia_bloqueia_as_operacoes_reais_da_conversa_e_restaurar_nao_libera_as_antigas_nem_toca_os_demais_contextos()
    {
        var s = await MontarAsync("r405-corte");
        await using var servidor = s.Api;
        var u1b = await s.C.CriarUnidadeAsync(s.OrgA, "Outra unidade " + Guid.NewGuid().ToString("N")[..4]);
        var setorU2 = await s.C.CriarSetorAsync(s.U2, "Coleta");

        // Setor compartilhado entre as duas unidades da responsável (Selected U1 e U2). Duas conversas no setor (U1): a e b; uma na U2 (via o setor próprio dela).
        await CoberturaAsync(s, Selecionada((s.OrgA, s.U1), (s.OrgA, s.U2)));
        var sessaoU1 = (await s.C.EntrarAsync("5511999990901", unidade: s.U1, setor: s.Setor)).SessionId;
        var autor = Guid.NewGuid();
        var v0 = (await s.C.SessaoAsync(sessaoU1))!.StateVersion;
        Assert.Equal(TransitionOutcome.Applied, (await s.C.TransicionarAsync(sessaoU1, HandlingMode.HumanAssisted, autor, v0)).Outcome);
        var resposta = await ResponderAsync(s, sessaoU1, autor, "Antes da retirada");
        Assert.Equal(RegisterHumanReplyOutcome.Applied, resposta.Outcome);
        var antes = DateTimeOffset.UtcNow;
        var corteDaU2 = (await GateAsync(s, s.OrgA, s.U2)).OperationalSince; // a U2 passou a ser atendida na primeira configuração (Own → Selected): é o corte DELA, e só uma mudança que a afete o altera

        // Retira a U1 da abrangência (a U2 continua). As operações reais da conversa da U1 passam a ser recusadas e o ESTADO persistido não muda.
        await CoberturaAsync(s, Selecionada((s.OrgA, s.U2)));
        var estado = (await s.C.SessaoAsync(sessaoU1))!;
        Assert.Equal("coverage", (await GateAsync(s, s.OrgA, s.U1)).BlockedBy);
        Assert.Equal(RegisterHumanReplyOutcome.StructureNotOperational, (await ResponderAsync(s, sessaoU1, autor, "Depois da retirada")).Outcome);
        var liberar = await Transicionar(s, sessaoU1, HandlingMode.HumanAssisted, null, estado.StateVersion);
        Assert.Equal(TransitionOutcome.StructureNotOperational, liberar.Outcome);
        Assert.Equal(CloseSessionDelegatedOutcome.StructureNotOperational, (await EncerrarAsync(s, sessaoU1, autor, estado)).Outcome);
        Assert.Equal(TransferOutcome.StructureNotOperational, (await s.C.EncaminharAsync(sessaoU1, s.U2, null, estado.StateVersion)).Outcome);
        var apos = (await s.C.SessaoAsync(sessaoU1))!;
        Assert.Equal((estado.HandlingMode, estado.ResponderRef, estado.Status, estado.StateVersion, estado.BusinessUnitId), (apos.HandlingMode, apos.ResponderRef, apos.Status, apos.StateVersion, apos.BusinessUnitId));
        Assert.Equal(1, (await s.C.HistoricoAsync(sessaoU1, 100))!.Items.Count(m => m.Author == MessageAuthor.Human));

        // O contexto que CONTINUA atendido (U2) não foi tocado: operando e com o MESMO corte de antes.
        var u2 = await GateAsync(s, s.OrgA, s.U2);
        Assert.True(u2.IsOperational);
        Assert.Equal(corteDaU2, u2.OperationalSince);

        // Restaura a U1: o gate volta a liberar, mas com CORTE (o que nasceu antes não é executado automaticamente: a intenção anterior ao corte é recusada; a NOVA, depois dele, vale).
        await CoberturaAsync(s, Selecionada((s.OrgA, s.U1), (s.OrgA, s.U2)));
        var restaurado = await GateAsync(s, s.OrgA, s.U1);
        Assert.True(restaurado.IsOperational);
        Assert.True(restaurado.OperationalSince >= antes, "a restauração da abrangência deve criar o corte do contexto da U1");
        Assert.Equal(corteDaU2, (await GateAsync(s, s.OrgA, s.U2)).OperationalSince); // a U2 segue com o mesmo corte (cenário C: contexto não afetado, sem cancelar nem reprocessar as operações dela)

        var versao = (await s.C.SessaoAsync(sessaoU1))!.StateVersion;
        var antiga = await Transicionar(s, sessaoU1, HandlingMode.HumanAssisted, null, versao, intencao: antes);
        Assert.Equal(TransitionOutcome.StructureNotOperational, antiga.Outcome); // intenção velha (cenário B: nenhum Worker viu o bloqueio)
        Assert.Equal(autor, (await s.C.SessaoAsync(sessaoU1))!.ResponderRef);
        var nova = await Transicionar(s, sessaoU1, HandlingMode.HumanAssisted, null, versao, intencao: DateTimeOffset.UtcNow.AddSeconds(1));
        Assert.Equal(TransitionOutcome.Applied, nova.Outcome); // nova operação explicitamente iniciada depois da restauração
        Assert.Null((await s.C.SessaoAsync(sessaoU1))!.ResponderRef);
        _ = u1b;
        _ = setorU2;
    }

    [Fact]
    public async Task Intencao_nascida_antes_da_reativacao_da_unidade_nao_e_efetivada_e_a_idempotencia_de_efeito_ja_aplicado_continua()
    {
        var s = await MontarAsync("r401-intencao");
        await using var servidor = s.Api;
        var sessao = (await s.C.EntrarAsync("5511999990902", unidade: s.U1, setor: s.Setor)).SessionId;
        var autor = Guid.NewGuid();
        var transicao = Guid.NewGuid();
        var v0 = (await s.C.SessaoAsync(sessao))!.StateVersion;
        var criada = DateTimeOffset.UtcNow.AddSeconds(-30); // a intenção nasce ANTES da inativação
        Assert.Equal(TransitionOutcome.Applied, (await s.C.TransicionarAsync(sessao, HandlingMode.HumanAssisted, autor, v0, transicao)).Outcome);

        using (var off = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/business-units/{s.U1}/status", new { active = false, reason = "R4", confirmed = true })) { Assert.Equal(HttpStatusCode.NoContent, off.StatusCode); }

        // Repetição idempotente de um efeito JÁ concluído: reconhecida mesmo com o contexto inativo (reconciliação, não operação nova).
        Assert.Equal(TransitionOutcome.AlreadyApplied, (await s.C.TransicionarAsync(sessao, HandlingMode.HumanAssisted, autor, v0, transicao)).Outcome);

        using (var on = await s.Api.EnviarAsync(s.Admin, HttpMethod.Post, $"/business-units/{s.U1}/status", new { active = true, reason = "R4", confirmed = true })) { Assert.Equal(HttpStatusCode.NoContent, on.StatusCode); }

        // Uma intenção pendente criada antes da inativação e encontrada depois da reativação NÃO é efetivada; a nova, sim.
        var versao = (await s.C.SessaoAsync(sessao))!.StateVersion;
        Assert.Equal(TransitionOutcome.StructureNotOperational, (await Transicionar(s, sessao, HandlingMode.HumanAssisted, null, versao, intencao: criada)).Outcome);
        Assert.Equal(autor, (await s.C.SessaoAsync(sessao))!.ResponderRef);
        Assert.Equal(TransitionOutcome.Applied, (await Transicionar(s, sessao, HandlingMode.HumanAssisted, null, versao)).Outcome);
    }

    private static Task<TransitionResult> Transicionar(Cena s, Guid sessao, HandlingMode para, Guid? responsavel, long versao, DateTimeOffset? intencao = null) =>
        s.C.ComoAsync(s.C.ContextoDeSistema, sp => sp.GetRequiredService<IHandlingCommands>().TransitionHandlingModeAsync(
            new TransitionHandlingModeCommand(sessao, para, responsavel, versao, Guid.NewGuid(), "teste-r4", IntentStartedAt: intencao)));

    private static async Task<RegisterHumanReplyResult> ResponderAsync(Cena s, Guid sessao, Guid autor, string texto)
    {
        var v = (await s.C.SessaoAsync(sessao))!;
        return await s.C.ComoAsync(
            s.C.ContextoDeSistema,
            sp => sp.GetRequiredService<IHandlingCommands>().RegisterHumanReplyAsync(new RegisterHumanReplyCommand(
                sessao, Guid.NewGuid(), autor, new ReplyPrecondition(v.HandlingPeriod, v.PlacementEpoch, ResponderMatch.Exact, autor), v.StateVersion, 0, new ReplyContent(texto))));
    }

    private static async Task<CloseSessionDelegatedResult> EncerrarAsync(Cena s, Guid sessao, Guid autor, SessionView v) =>
        await s.C.ComoAsync(
            s.C.ContextoDeSistema,
            sp => sp.GetRequiredService<IHandlingCommands>().CloseSessionDelegatedAsync(new CloseSessionDelegatedCommand(
                sessao, Guid.NewGuid(), autor, "contact-center", new HandlingPrecondition(autor, v.HandlingPeriod, HandlingMode.HumanAssisted, v.PlacementEpoch), v.StateVersion, 0, "resolved")));
}
