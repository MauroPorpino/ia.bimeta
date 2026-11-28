using System.Net;
using IaBimeta.Agents.Application;
using IaBimeta.AiGateway.Application;
using IaBimeta.AiGateway.Contracts;
using IaBimeta.AiGateway.Domain;
using IaBimeta.AiGateway.Infrastructure;
using IaBimeta.Conversations.Contracts;
using IaBimeta.IntegrationTests.Agents;
using IaBimeta.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IaBimeta.IntegrationTests.AiGateway;

/// <summary>
/// O controle geral de ativação e desativação da IA do tenant (complementação da Etapa 05), com PostgreSQL real, Agents, AiGateway e Channels reais e provedores simulados. Desativar a IA NÃO é suspender a empresa:
/// as mensagens continuam chegando e ficam preservadas, o atendimento humano segue, nenhuma chamada de IA nem resposta automática é gerada, as credenciais e o padrão são preservados, e a reativação não reprocessa o período desativado.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class IaDesativadaTests(PostgresFixture banco)
{
    private static Task<AiEnabledView> Alterar(CenarioDeAgentes a, bool ativar, RequestContext? contexto = null) =>
        a.C.ComoAsync(contexto ?? a.Admin, sp => sp.GetRequiredService<AiProviderAdminService>().SetAiEnabledAsync(ativar));

    private static Task<AiSettingsView> Consultar(CenarioDeAgentes a, RequestContext? contexto = null) =>
        a.C.ComoAsync(contexto ?? a.Admin, sp => sp.GetRequiredService<AiProviderAdminService>().GetSettingsAsync());

    private static Task<List<AiRequest>> Ledger(CenarioDeAgentes a) =>
        a.C.ComoAsync(a.C.ContextoDeSistema, sp => sp.GetRequiredService<AiGatewayDbContext>().Requests.AsNoTracking().OrderBy(r => r.StartedAt).ToListAsync());

    private static Task<List<string>> Auditoria(CenarioDeAgentes a) =>
        a.C.ComoAsync(a.C.ContextoDeSistema, sp => sp.GetRequiredService<AiGatewayDbContext>().Database
            .SqlQueryRaw<string>("select operation as \"Value\" from audit.audit_events where tenant_id = {0} and operation like 'ai-gateway.status.%' order by occurred_at", a.Tenant.TenantId.Value).ToListAsync());

    private static Task<List<string>> RecursosDaAuditoria(CenarioDeAgentes a, string operacao) =>
        a.C.ComoAsync(a.C.ContextoDeSistema, sp => sp.GetRequiredService<AiGatewayDbContext>().Database
            .SqlQueryRaw<string>("select resource_id as \"Value\" from audit.audit_events where tenant_id = {0} and operation = {1}", a.Tenant.TenantId.Value, operacao).ToListAsync());

    private static Task MudarSituacaoAsync(CenarioDeAgentes a, bool suspender) =>
        a.C.ComoAsync(a.C.ContextoDeSistema, async sp =>
        {
            var repo = sp.GetRequiredService<IaBimeta.Tenancy.Application.ITenantRepository>();
            var tenant = (await repo.FindByIdAsync(a.Tenant.TenantId, default))!;
            var agora = a.Relogio.GetUtcNow();
            await repo.SaveStatusChangeAsync(suspender ? tenant.SuspendWithReason("suspensao de teste", null, agora) : tenant.ReactivateWithReason("reativacao de teste", null, agora), default);
            return 0;
        });

    private static async Task<List<MessageView>> RespostasAsync(CenarioDeAgentes a, Guid sessao) =>
        (await a.C.HistoricoAsync(sessao))!.Items.Where(m => m.Direction == MessageDirection.Outbound && m.Author == MessageAuthor.Ai).ToList();

    private static RequestContext Como(CenarioDeAgentes a, params Permission[] permissoes) =>
        PostgresFixture.ContextoDeUsuario(a.Tenant, Guid.NewGuid(), permissoes.Select(p => new PermissionGrant(p, null)).ToArray());

    // 1, 2, 10 e 19: ativar, desativar, preservar e auditar

    [Fact]
    public async Task O_administrador_desativa_e_reativa_a_IA_preservando_credencial_e_padrao_e_a_auditoria_registra_o_estado_anterior_e_o_novo()
    {
        var a = await CenarioDeAgentes.CriarAsync(banco, "iadis1");
        var inicial = await Consultar(a);
        Assert.True(inicial.AiEnabled);
        Assert.Null(inicial.EnabledSince);

        var desativada = await Alterar(a, ativar: false);
        Assert.False(desativada.AiEnabled);
        Assert.Equal(("Disabled", true), (desativada.Status, desativada.Changed));

        var estado = await Consultar(a);
        Assert.False(estado.AiEnabled);
        Assert.Equal(("provider-a", "model-a1", "Disabled"), (estado.DefaultProviderId, estado.DefaultModelId, estado.Status));
        var provedor = estado.Providers.Single(p => p.ProviderId == "provider-a");
        Assert.True(provedor.Credential.Present && provedor.IsDefault); // credencial e padrão preservados
        Assert.Null(estado.EnabledSince);

        // Repetir o mesmo estado não muda nada nem grava de novo.
        Assert.False((await Alterar(a, ativar: false)).Changed);

        a.Avancar(TimeSpan.FromSeconds(2));
        var reativada = await Alterar(a, ativar: true);
        Assert.True(reativada.AiEnabled);
        Assert.True(reativada.Changed);
        Assert.NotNull(reativada.EnabledSince);
        var depois = await Consultar(a);
        Assert.True(depois.AiEnabled && depois.Providers.Single(p => p.ProviderId == "provider-a").Credential.Present);

        Assert.Equal(["ai-gateway.status.disable", "ai-gateway.status.enable"], await Auditoria(a));
        Assert.Equal(["Enabled:Disabled"], await RecursosDaAuditoria(a, "ai-gateway.status.disable"));
        Assert.Equal(["Disabled:Enabled"], await RecursosDaAuditoria(a, "ai-gateway.status.enable"));
    }

    // 3, 20: permissões

    [Fact]
    public async Task Sem_a_permissao_especifica_nao_altera_o_estado_e_a_recusa_e_auditada_e_a_generica_nao_substitui_uma_restricao_individual()
    {
        var a = await CenarioDeAgentes.CriarAsync(banco, "iadis2");
        var soLeitura = Como(a, Permission.AiSettingsRead);
        var atendente = Como(a, Permission.ConversationRead, Permission.ConversationManage);
        // Quem tem TUDO de IA menos a de gerir o estado (restrição individual explícita) e ainda a genérica de configurar o tenant.
        var comRestricao = Como(a, Permission.TenantSettingsManage, Permission.AiSettingsRead, Permission.AiCredentialManage, Permission.AiConnectivityTest, Permission.AiGenerationTest);

        foreach (var contexto in new[] { soLeitura, atendente, comRestricao })
        {
            await Assert.ThrowsAsync<AccessDeniedException>(() => Alterar(a, ativar: false, contexto));
        }

        Assert.True((await Consultar(a, soLeitura)).AiEnabled); // a consulta respeita AiSettingsRead e nada mudou
        Assert.True((await Consultar(a)).AiEnabled);
        Assert.Contains("ai-gateway.status.set", await RecursosDeNegacao(a));
    }

    private static Task<List<string>> RecursosDeNegacao(CenarioDeAgentes a) =>
        a.C.ComoAsync(a.C.ContextoDeSistema, sp => sp.GetRequiredService<AiGatewayDbContext>().Database
            .SqlQueryRaw<string>("select operation as \"Value\" from audit.audit_events where tenant_id = {0} and operation = 'ai-gateway.status.set'", a.Tenant.TenantId.Value).ToListAsync());

    // 4: isolamento

    [Fact]
    public async Task Desativar_a_IA_de_uma_empresa_nao_afeta_a_outra()
    {
        var a = await CenarioDeAgentes.CriarAsync(banco, "iadis3a");
        var b = await CenarioDeAgentes.CriarAsync(banco, "iadis3b");
        await a.FilaDeAtendimentoAsync();
        await Alterar(a, ativar: false);
        Assert.True((await Consultar(b)).AiEnabled);

        await a.EntrarAsync("mauro", "Pergunta A");
        var eb = await b.EntrarAsync("pedro", "Pergunta B");
        foreach (var c in new[] { a, b })
        {
            await c.RelayAsync();
            c.Avancar(TimeSpan.FromSeconds(4));
            await c.ExecutarAsync();
        }

        Assert.Equal(0, a.ChamadasAoModelo);
        Assert.Equal(1, b.ChamadasAoModelo);
        Assert.Single(await RespostasAsync(b, eb.SessionId));
    }

    // 5, 6, 7, 13: mensagens recebidas, atendimento humano, nenhuma chamada

    [Fact]
    public async Task Com_a_IA_desativada_a_mensagem_e_preservada_o_cliente_vai_ao_atendente_e_nenhuma_resposta_automatica_nem_chamada_de_IA_acontece()
    {
        var a = await CenarioDeAgentes.CriarAsync(banco, "iadis4");
        await a.FilaDeAtendimentoAsync();
        await Alterar(a, ativar: false);

        var entrada = await a.EntrarAsync("mauro", "Preciso de jejum para o hemograma?");
        await a.RelayAsync();
        a.Avancar(TimeSpan.FromSeconds(4));
        var resultado = Assert.Single(await a.ExecutarAsync());

        Assert.Equal(TurnRunOutcome.HandedOff, resultado.Outcome);
        Assert.Equal(0, a.ChamadasAoModelo);
        Assert.Empty(await Ledger(a));
        Assert.Equal(HandlingMode.HumanAssisted, (await a.C.SessaoAsync(entrada.SessionId))!.HandlingMode); // atendimento humano
        Assert.Contains((await a.C.HistoricoAsync(entrada.SessionId))!.Items, m => m.Text == "Preciso de jejum para o hemograma?"); // mensagem preservada

        // Só o aviso de transferência (texto aprovado do tenant, determinístico): nenhuma resposta GERADA.
        var respostas = await RespostasAsync(a, entrada.SessionId);
        Assert.All(respostas, m => Assert.Equal(ReplyKind.Informative, m.ReplyKind));
        Assert.DoesNotContain(respostas, m => m.ReplyKind == ReplyKind.Generated);
    }

    [Fact]
    public async Task Turno_ja_agendado_antes_da_desativacao_vai_ao_atendente_sem_chamar_o_modelo()
    {
        var a = await CenarioDeAgentes.CriarAsync(banco, "iadis5");
        await a.FilaDeAtendimentoAsync();
        var entrada = await a.EntrarAsync("mauro", "Oi");
        await a.RelayAsync(); // o turno nasce com a IA ativada
        await Alterar(a, ativar: false);
        a.Avancar(TimeSpan.FromSeconds(4));

        var resultado = Assert.Single(await a.ExecutarAsync());

        Assert.Equal(TurnRunOutcome.HandedOff, resultado.Outcome);
        Assert.Equal(0, a.ChamadasAoModelo);
        Assert.Equal(HandlingMode.HumanAssisted, (await a.C.SessaoAsync(entrada.SessionId))!.HandlingMode);
    }

    [Fact]
    public async Task Atendimento_ja_assumido_por_humano_e_preservado_com_a_IA_desativada_ou_reativada()
    {
        var a = await CenarioDeAgentes.CriarAsync(banco, "iadis6");
        await Alterar(a, ativar: false);
        var entrada = await a.EntrarAsync("mauro", "Oi", modoInicial: HandlingMode.HumanAssisted);
        await a.RelayAsync();
        a.Avancar(TimeSpan.FromSeconds(4));
        await a.ExecutarAsync();
        a.Avancar(TimeSpan.FromSeconds(1));
        await Alterar(a, ativar: true);

        Assert.Equal(0, a.ChamadasAoModelo);
        Assert.Equal(HandlingMode.HumanAssisted, (await a.C.SessaoAsync(entrada.SessionId))!.HandlingMode);
        Assert.Empty(await RespostasAsync(a, entrada.SessionId)); // nem aviso nem resposta: o humano já atende
    }

    // 8, 9: testes

    [Fact]
    public async Task Com_a_IA_desativada_o_teste_de_geracao_e_recusado_sem_chamar_o_provedor_e_o_de_conectividade_continua_permitido()
    {
        var a = await CenarioDeAgentes.CriarAsync(banco, "iadis7", usarOllama: true);
        banco.ServidorOllama.Padrao = (c, _) => Task.FromResult(new Uri(c.Url).AbsolutePath switch
        {
            "/api/version" => ServidorOllamaSimulado.Json(HttpStatusCode.OK, "{\"version\":\"0.0.0-teste\"}"),
            "/api/tags" => ServidorOllamaSimulado.Json(HttpStatusCode.OK, "{\"models\":[{\"name\":\"qwen3:4b\"}]}"),
            "/api/show" => ServidorOllamaSimulado.Json(HttpStatusCode.OK, "{\"capabilities\":[\"completion\"],\"model_info\":{}}"),
            "/api/chat" => ServidorOllamaSimulado.Sucesso("OK", entrada: 40, saida: 2),
            _ => ServidorOllamaSimulado.Json(HttpStatusCode.NotFound, "{}"),
        });
        await Alterar(a, ativar: false);
        var antes = banco.ServidorOllama.Capturas.Count(c => c.Url.EndsWith("/api/chat", StringComparison.Ordinal));

        var recusa = await Assert.ThrowsAsync<AiAdminRefusedException>(() =>
            a.C.ComoAsync(a.Admin, sp => sp.GetRequiredService<AiProviderAdminService>().TestGenerationAsync("ollama", "qwen3:4b", true)));
        Assert.Equal("ai-disabled", recusa.Code);
        Assert.Equal(antes, banco.ServidorOllama.Capturas.Count(c => c.Url.EndsWith("/api/chat", StringComparison.Ordinal)));
        Assert.Empty(await Ledger(a));

        var conectividade = await a.C.ComoAsync(a.Admin, sp => sp.GetRequiredService<AiProviderAdminService>().TestConnectivityAsync("ollama", "qwen3:4b"));
        Assert.Equal("Verified", conectividade.Result!.State);

        // A configuração dos provedores também segue disponível: o padrão e as credenciais podem ser administrados.
        await a.C.ComoAsync(a.Admin, async sp =>
        {
            await sp.GetRequiredService<AiProviderAdminService>().SetCredentialAsync(PostgresFixture.ProvedorOpenAiDeTeste, "sk-CANARIO-" + Guid.NewGuid().ToString("N"));
            return 0;
        });
        Assert.True((await Consultar(a)).Providers.Single(p => p.ProviderId == PostgresFixture.ProvedorOpenAiDeTeste).Credential.Present);
        banco.ServidorOllama.Padrao = null;
    }

    // 13, 14: operações em voo e respostas pendentes

    [Fact]
    public async Task Resposta_gerada_depois_da_desativacao_e_suprimida_o_consumo_fica_no_ledger_e_o_cliente_vai_ao_atendente()
    {
        var a = await CenarioDeAgentes.CriarAsync(banco, "iadis8");
        await a.FilaDeAtendimentoAsync();
        // A IA é desativada DURANTE a chamada ao modelo (determinístico: o roteiro do provedor a desativa e responde).
        a.RoteiroAssincrono = async pedido =>
        {
            await Alterar(a, ativar: false);
            return a.Sucesso(CenarioDeAgentes.Responder("Esta resposta não pode chegar ao cliente."));
        };
        var entrada = await a.EntrarAsync("mauro", "Preciso de jejum?");
        await a.RelayAsync();
        a.Avancar(TimeSpan.FromSeconds(4));

        var resultado = Assert.Single(await a.ExecutarAsync());

        Assert.Equal(TurnRunOutcome.HandedOff, resultado.Outcome);
        Assert.Equal(1, a.ChamadasAoModelo); // a chamada já iniciada não é cancelada
        var linha = Assert.Single(await Ledger(a));
        Assert.Equal((AiRequestState.Confirmed, AiUsageCertainty.Reported), (linha.State, linha.UsageCertainty)); // o consumo efetivo fica registrado
        var respostas = await RespostasAsync(a, entrada.SessionId);
        Assert.DoesNotContain(respostas, m => (m.Text ?? string.Empty).Contains("não pode chegar", StringComparison.Ordinal));
        Assert.DoesNotContain(respostas, m => m.ReplyKind == ReplyKind.Generated);
        Assert.Equal(HandlingMode.HumanAssisted, (await a.C.SessaoAsync(entrada.SessionId))!.HandlingMode);
    }

    [Fact]
    public async Task Resposta_gerada_antes_da_desativacao_e_ainda_nao_enviada_e_suprimida_pelo_Sender_e_a_reativacao_nao_a_envia()
    {
        var a = await CenarioDeAgentes.CriarAsync(banco, "iadis9");
        a.Roteiro = _ => a.Sucesso(CenarioDeAgentes.Responder("Resposta gerada ainda não enviada."));
        var entrada = await a.EntrarAsync("mauro", "Oi");
        await a.RelayAsync();
        a.Avancar(TimeSpan.FromSeconds(4));
        await a.ExecutarAsync(); // a resposta foi aceita (Requested), mas o relay do envio ainda não rodou
        var gerada = Assert.Single(await RespostasAsync(a, entrada.SessionId), m => m.ReplyKind == ReplyKind.Generated);
        Assert.Equal(DeliveryState.Requested, gerada.DeliveryState);

        await Alterar(a, ativar: false);
        await a.RelayAsync(); // o envio é tentado com a IA desativada

        var depois = Assert.Single(await RespostasAsync(a, entrada.SessionId), m => m.ReplyKind == ReplyKind.Generated);
        Assert.Equal(DeliveryState.Failed, depois.DeliveryState);

        // A reativação não revive a resposta suprimida.
        a.Avancar(TimeSpan.FromSeconds(2));
        await Alterar(a, ativar: true);
        await a.RelayAsync();
        Assert.Equal(DeliveryState.Failed, Assert.Single(await RespostasAsync(a, entrada.SessionId), m => m.ReplyKind == ReplyKind.Generated).DeliveryState);
    }

    // 15, 16: reativação

    [Fact]
    public async Task A_reativacao_nao_reprocessa_a_mensagem_do_periodo_desativado_e_a_mensagem_nova_e_atendida_pela_IA()
    {
        var a = await CenarioDeAgentes.CriarAsync(banco, "iadis10");
        await a.FilaDeAtendimentoAsync();
        await Alterar(a, ativar: false);
        var antiga = await a.EntrarAsync("mauro", "Mensagem do período desativado");
        await a.RelayAsync(); // o turno nasce, mas o executor ainda não rodou

        a.Avancar(TimeSpan.FromSeconds(2));
        await Alterar(a, ativar: true);
        a.Avancar(TimeSpan.FromSeconds(4));
        var primeiro = await a.ExecutarAsync();

        // A mensagem antiga nunca chega ao modelo: vai ao atendente.
        Assert.Equal(0, a.ChamadasAoModelo);
        Assert.All(primeiro, r => Assert.Equal(TurnRunOutcome.HandedOff, r.Outcome));
        Assert.Equal(HandlingMode.HumanAssisted, (await a.C.SessaoAsync(antiga.SessionId))!.HandlingMode);

        // Uma mensagem NOVA de outro cliente, depois da reativação, é atendida pela IA.
        a.Avancar(TimeSpan.FromSeconds(2));
        var nova = await a.EntrarAsync("pedro", "Mensagem nova depois da reativação");
        await a.RelayAsync();
        a.Avancar(TimeSpan.FromSeconds(4));
        var segundo = await a.ExecutarAsync();

        Assert.Contains(segundo, r => r.Outcome == TurnRunOutcome.Replied);
        Assert.Equal(1, a.ChamadasAoModelo);
        Assert.Single(await RespostasAsync(a, nova.SessionId), m => m.ReplyKind == ReplyKind.Generated);
        Assert.DoesNotContain(await RespostasAsync(a, antiga.SessionId), m => m.ReplyKind == ReplyKind.Generated);
    }

    // P1-01 (revisão do Codex): o corte da reativação vale também no caminho do RECONCILIADOR

    [Fact]
    public async Task O_reconciliador_nao_cria_turno_de_IA_para_mensagem_do_periodo_desativado_cujo_evento_chegou_atrasado_e_a_mensagem_nova_elegivel_e_reconciliada()
    {
        var a = await CenarioDeAgentes.CriarAsync(banco, "iadis-rec1");
        await a.FilaDeAtendimentoAsync();
        a.Roteiro = _ => a.Sucesso(CenarioDeAgentes.Responder("Resposta legítima."));

        // 1) O tenant tem histórico de turnos (uma conversa respondida pela IA).
        var historico = await a.EntrarAsync("ana", "Primeira conversa");
        await a.RelayAsync();
        a.Avancar(TimeSpan.FromSeconds(4));
        Assert.Equal(TurnRunOutcome.Replied, Assert.Single(await a.ExecutarAsync()).Outcome);
        var chamadasAntes = a.ChamadasAoModelo;

        // 2) A IA é desativada e chega uma mensagem; o evento dela NÃO é entregue (o relay não roda): a sessão fica AiAutonomous, com mensagem não respondida e sem turno aberto.
        a.Avancar(TimeSpan.FromSeconds(1));
        await Alterar(a, ativar: false);
        a.Avancar(TimeSpan.FromSeconds(1));
        var antiga = await a.EntrarAsync("mauro", "Mensagem recebida com a IA desativada");
        var comHumano = await a.EntrarAsync("pedro", "Oi", modoInicial: HandlingMode.HumanAssisted);

        // 3) A IA é reativada; o evento de entrada só é entregue depois (atraso), e o reconciliador roda.
        a.Avancar(TimeSpan.FromSeconds(2));
        await Alterar(a, ativar: true);
        await a.RelayAsync(); // entrega atrasada do evento da mensagem antiga: o agendador não cria o turno (estímulo anterior ao corte)
        Assert.Empty(await a.TurnosAsync(antiga.SessionId));
        a.Avancar(TimeSpan.FromSeconds(60));
        await a.ReconciliadorDoWorker().RunOnceAsync(default); // o caminho REAL de reconciliação

        // Nenhum turno de IA nasce para a mensagem antiga: nada de modelo, nada de resposta automática.
        Assert.Empty(await a.TurnosAsync(antiga.SessionId));
        Assert.Empty(await a.TurnosAsync(comHumano.SessionId));
        Assert.Empty(await a.ExecutarAsync());
        Assert.Equal(chamadasAntes, a.ChamadasAoModelo);
        Assert.Empty(await RespostasAsync(a, antiga.SessionId));

        // A mensagem antiga continua preservada e disponível para o atendimento humano; a sessão com humano segue como estava.
        var mensagens = (await a.C.HistoricoAsync(antiga.SessionId))!.Items;
        Assert.Contains(mensagens, m => m.Direction == MessageDirection.Inbound && m.Text == "Mensagem recebida com a IA desativada");
        Assert.Equal(HandlingMode.HumanAssisted, (await a.C.SessaoAsync(comHumano.SessionId))!.HandlingMode);

        // 4) Reconciliação legítima: uma mensagem NOVA, recebida depois da reativação, com o evento perdido, é reconciliada e respondida pela IA.
        a.Avancar(TimeSpan.FromSeconds(2));
        var nova = await a.EntrarAsync("ana", "Mensagem nova depois da reativação");
        a.Avancar(TimeSpan.FromSeconds(60));
        var criados = await a.ReconciliadorDoWorker().RunOnceAsync(default);

        Assert.True(criados >= 1);
        Assert.Equal(nova.SessionId, historico.SessionId);
        var turnoNovo = (await a.TurnosAsync(nova.SessionId)).Last();
        Assert.True(turnoNovo.LastReceivedAt > (await Consultar(a)).EnabledSince); // a referência é a da mensagem, não a da reconciliação
        Assert.Equal(TurnRunOutcome.Replied, Assert.Single(await a.ExecutarAsync()).Outcome);
        Assert.Equal(chamadasAntes + 1, a.ChamadasAoModelo);
        Assert.Empty(await RespostasAsync(a, antiga.SessionId)); // a mensagem antiga segue sem resposta de IA
    }

    // P1-01 remanescente (2.ª confirmação do Codex): o estímulo é o ReceivedAt da ENTRADA PENDENTE EFETIVA, nunca LastMessageAt (que as saídas também atualizam) nem o horário da devolução ao agente

    /// <summary>
    /// O que um fluxo com DelegateToAgent faz: registra um texto determinístico SEM cobrir a entrada (CoversInbound = false) e a sessão continua AiAutonomous com a entrada pendente, mas LastMessageAt passa a ser o da saída.
    /// </summary>
    private static Task RegistrarTextoDeFluxoSemCobrirAsync(CenarioDeAgentes a, Guid sessao) =>
        a.C.ComoAsync(a.C.ContextoDeSistema, async sp =>
        {
            var turnos = sp.GetRequiredService<IaBimeta.Conversations.Contracts.Commands.ITurnCommands>();
            var fluxo = sp.GetRequiredService<IaBimeta.Conversations.Contracts.Commands.IFlowCommands>();
            var turnId = Guid.NewGuid();
            var inicio = await turnos.BeginTurnAsync(new IaBimeta.Conversations.Contracts.Commands.BeginTurnCommand(sessao, turnId, 1));
            Assert.Equal(IaBimeta.Conversations.Contracts.Commands.BeginTurnOutcome.Granted, inicio.Outcome);
            var registro = await fluxo.RegisterFlowMessageAsync(new IaBimeta.Conversations.Contracts.Commands.RegisterFlowMessageCommand(
                sessao, turnId, inicio.Grant!.Epoch, inicio.Grant.StateVersion, inicio.Grant.BasedOnInboundSeq, inicio.Snapshot!.ConversationId, "Texto determinístico do fluxo", CoversInbound: false));
            Assert.Equal(IaBimeta.Conversations.Contracts.Commands.RegisterReplyOutcome.Accepted, registro.Outcome);
            return 0;
        });

    private static Task DevolverAoAgenteAsync(CenarioDeAgentes a, Guid sessao) =>
        a.C.ComoAsync(a.C.ContextoDeSistema, async sp =>
        {
            Assert.True((await sp.GetRequiredService<IaBimeta.Conversations.Contracts.Commands.IFlowCommands>().ReleaseSessionToAgentAsync(new IaBimeta.Conversations.Contracts.Commands.ReleaseFlowCommand(sessao, "delegated"))).SessionFound);
            return 0;
        });

    /// <summary>Histórico de turnos, IA desativada, entrada recebida na desativação (evento não entregue), reativação, fluxo registra texto sem cobrir a entrada. Devolve a sessão da entrada antiga e a da conversa de histórico.</summary>
    private static async Task<(Guid Antiga, Guid Historico, DateTimeOffset Corte, int ChamadasAntes)> PrepararSaidaIntermediariaAsync(CenarioDeAgentes a)
    {
        await a.FilaDeAtendimentoAsync();
        a.Roteiro = _ => a.Sucesso(CenarioDeAgentes.Responder("Resposta legítima."));
        var historico = await a.EntrarAsync("ana", "Primeira conversa");
        await a.RelayAsync();
        a.Avancar(TimeSpan.FromSeconds(4));
        Assert.Equal(TurnRunOutcome.Replied, Assert.Single(await a.ExecutarAsync()).Outcome);
        var chamadasAntes = a.ChamadasAoModelo;

        a.Avancar(TimeSpan.FromSeconds(1));
        await Alterar(a, ativar: false);
        a.Avancar(TimeSpan.FromSeconds(1));
        var antiga = await a.EntrarAsync("mauro", "Mensagem recebida com a IA desativada"); // o evento NÃO é entregue (o relay não roda)
        a.Avancar(TimeSpan.FromSeconds(2));
        await Alterar(a, ativar: true);
        var corte = (await Consultar(a)).EnabledSince!.Value;
        a.Avancar(TimeSpan.FromSeconds(1));
        await RegistrarTextoDeFluxoSemCobrirAsync(a, antiga.SessionId);

        // As quatro condições do defeito: LastMessageAt posterior ao corte, ReceivedAt da entrada anterior a ele, sessão AiAutonomous e entrada pendente.
        var sessao = (await a.C.SessaoAsync(antiga.SessionId))!;
        Assert.True(sessao.LastMessageAt > corte);
        var entrada = Assert.Single((await a.C.HistoricoAsync(antiga.SessionId))!.Items, m => m.Direction == MessageDirection.Inbound);
        Assert.True(entrada.ReceivedAt < corte);
        Assert.Equal(HandlingMode.AiAutonomous, sessao.HandlingMode);
        Assert.True(sessao.LastInboundSeq > sessao.AnsweredThroughSeq);
        return (antiga.SessionId, historico.SessionId, corte, chamadasAntes);
    }

    private static async Task AssertNenhumAtendimentoAutomaticoAsync(CenarioDeAgentes a, Guid antiga, int chamadasAntes)
    {
        Assert.Empty(await a.TurnosAsync(antiga));
        Assert.Empty(await a.ExecutarAsync());
        Assert.Equal(chamadasAntes, a.ChamadasAoModelo);
        Assert.DoesNotContain(await RespostasAsync(a, antiga), m => m.ReplyKind == ReplyKind.Generated);
        var mensagens = (await a.C.HistoricoAsync(antiga))!.Items; // a entrada e a saída determinística seguem preservadas
        Assert.Contains(mensagens, m => m.Direction == MessageDirection.Inbound && m.Text == "Mensagem recebida com a IA desativada");
        Assert.Contains(mensagens, m => m.Direction == MessageDirection.Outbound && m.Text == "Texto determinístico do fluxo");
    }

    [Fact]
    public async Task Cenario1_o_reconciliador_nao_cria_turno_de_IA_para_entrada_anterior_ao_corte_mesmo_com_saida_intermediaria_posterior_a_reativacao()
    {
        var a = await CenarioDeAgentes.CriarAsync(banco, "iadis-rec2");
        var (antiga, _, _, chamadasAntes) = await PrepararSaidaIntermediariaAsync(a);

        a.Avancar(TimeSpan.FromSeconds(60));
        await a.ReconciliadorDoWorker().RunOnceAsync(default); // o caminho REAL de reconciliação

        await AssertNenhumAtendimentoAutomaticoAsync(a, antiga, chamadasAntes);
    }

    [Fact]
    public async Task Cenario2_a_devolucao_ao_agente_depois_da_reativacao_nao_transforma_a_entrada_antiga_em_estimulo_novo()
    {
        var a = await CenarioDeAgentes.CriarAsync(banco, "iadis-rec3");
        var (antiga, _, _, chamadasAntes) = await PrepararSaidaIntermediariaAsync(a);

        // A entrega REAL do FlowReleasedToAgent (e do evento de entrada que estava pendente) pelo relay, até o OnReturnedToAiAsync do Agents.
        a.Avancar(TimeSpan.FromSeconds(1));
        await DevolverAoAgenteAsync(a, antiga);
        await a.RelayAsync();
        a.Avancar(TimeSpan.FromSeconds(60));
        await a.RelayAsync();

        await AssertNenhumAtendimentoAutomaticoAsync(a, antiga, chamadasAntes);
    }

    [Fact]
    public async Task Cenario3_controle_positivo_entrada_nova_depois_da_reativacao_e_reconciliada_e_devolvida_ao_agente_e_o_historico_e_preservado()
    {
        var a = await CenarioDeAgentes.CriarAsync(banco, "iadis-rec4");
        var (antiga, _, corte, chamadasAntes) = await PrepararSaidaIntermediariaAsync(a);

        // Entrada NOVA na mesma sessão, depois da reativação, com o evento perdido: a reconciliação legítima cria o turno com o ReceivedAt DELA (não o do reconciliador) e a IA responde, com o histórico permitido.
        a.Avancar(TimeSpan.FromSeconds(2));
        await a.EntrarAsync("mauro", "Mensagem nova depois da reativação");
        var recebidaNova = (await a.C.HistoricoAsync(antiga))!.Items.Where(m => m.Direction == MessageDirection.Inbound).Max(m => m.ReceivedAt);
        a.Avancar(TimeSpan.FromSeconds(60));
        Assert.True(await a.ReconciliadorDoWorker().RunOnceAsync(default) >= 1);
        var turno = Assert.Single(await a.TurnosAsync(antiga));
        Assert.Equal(recebidaNova, turno.LastReceivedAt);
        Assert.True(turno.LastReceivedAt > corte);
        Assert.Equal(TurnRunOutcome.Replied, Assert.Single(await a.ExecutarAsync()).Outcome);
        Assert.Equal(chamadasAntes + 1, a.ChamadasAoModelo);
        Assert.Single(await RespostasAsync(a, antiga), m => m.ReplyKind == ReplyKind.Generated);
        Assert.Contains((await a.C.HistoricoAsync(antiga))!.Items, m => m.Text == "Mensagem recebida com a IA desativada"); // o histórico segue preservado

        // Devolução legítima: outro cliente, entrada depois da reativação, fluxo registra texto sem cobrir e devolve ao agente.
        a.Avancar(TimeSpan.FromSeconds(2));
        var pedro = await a.EntrarAsync("pedro", "Pergunta nova de outro cliente");
        await a.RelayAsync(); // o turno nasce da entrada (agendador) e é executado pelo agente
        a.Avancar(TimeSpan.FromSeconds(4));
        var execucoes = await a.ExecutarAsync();
        Assert.Contains(execucoes, r => r.Outcome == TurnRunOutcome.Replied);
        Assert.Equal(chamadasAntes + 2, a.ChamadasAoModelo);
        Assert.Single(await RespostasAsync(a, pedro.SessionId), m => m.ReplyKind == ReplyKind.Generated);
    }

    [Fact]
    public async Task Cenario3b_devolucao_ao_agente_legitima_de_entrada_posterior_ao_corte_cria_o_turno_com_o_ReceivedAt_original()
    {
        var a = await CenarioDeAgentes.CriarAsync(banco, "iadis-rec5");
        await a.FilaDeAtendimentoAsync();
        a.Roteiro = _ => a.Sucesso(CenarioDeAgentes.Responder("Resposta legítima."));
        await Alterar(a, ativar: false);
        a.Avancar(TimeSpan.FromSeconds(2));
        await Alterar(a, ativar: true);
        a.Avancar(TimeSpan.FromSeconds(2));
        var entrada = await a.EntrarAsync("pedro", "Pergunta depois da reativação"); // o evento de entrada não é entregue
        await RegistrarTextoDeFluxoSemCobrirAsync(a, entrada.SessionId);
        var recebida = (await a.C.HistoricoAsync(entrada.SessionId))!.Items.Single(m => m.Direction == MessageDirection.Inbound).ReceivedAt;

        a.Avancar(TimeSpan.FromSeconds(30)); // a devolução acontece bem depois da entrada
        await DevolverAoAgenteAsync(a, entrada.SessionId);
        await a.RelayAsync();

        var turno = Assert.Single(await a.TurnosAsync(entrada.SessionId));
        Assert.Equal(recebida, turno.LastReceivedAt); // o instante da ENTRADA, não o da devolução
        Assert.Equal(TurnRunOutcome.Replied, Assert.Single(await a.ExecutarAsync()).Outcome);
        Assert.Single(await RespostasAsync(a, entrada.SessionId), m => m.ReplyKind == ReplyKind.Generated);
    }

    [Fact]
    public async Task Cenario4_cobertura_humano_multiplas_pendentes_e_corte_de_suspensao()
    {
        var a = await CenarioDeAgentes.CriarAsync(banco, "iadis-rec6");
        await a.FilaDeAtendimentoAsync();
        a.Roteiro = _ => a.Sucesso(CenarioDeAgentes.Responder("Resposta legítima."));

        // Entrada já coberta (respondida) e sessão sem entrada pendente: nenhum turno novo.
        var coberta = await a.EntrarAsync("ana", "Já respondida");
        await a.RelayAsync();
        a.Avancar(TimeSpan.FromSeconds(4));
        Assert.Equal(TurnRunOutcome.Replied, Assert.Single(await a.ExecutarAsync()).Outcome);
        var chamadas = a.ChamadasAoModelo;
        a.Avancar(TimeSpan.FromSeconds(60));
        await a.ReconciliadorDoWorker().RunOnceAsync(default);
        Assert.Single(await a.TurnosAsync(coberta.SessionId));
        Assert.Equal(chamadas, a.ChamadasAoModelo);

        // Atendimento assumido por humano com entrada pendente: preservado, sem turno.
        var humano = await a.EntrarAsync("rita", "Com o atendente", modoInicial: HandlingMode.HumanAssisted);

        // Múltiplas pendentes: uma ANTES do corte (IA desativada) e uma DEPOIS da reativação; o turno nasce pela mais recente e elegível, e a IA responde (o histórico antigo continua permitido).
        a.Avancar(TimeSpan.FromSeconds(1));
        await Alterar(a, ativar: false);
        a.Avancar(TimeSpan.FromSeconds(1));
        var multi = await a.EntrarAsync("mauro", "Antiga, do período desativado");
        a.Avancar(TimeSpan.FromSeconds(2));
        await Alterar(a, ativar: true);
        a.Avancar(TimeSpan.FromSeconds(2));
        await a.EntrarAsync("mauro", "Nova, depois da reativação");
        a.Avancar(TimeSpan.FromSeconds(60));
        await a.ReconciliadorDoWorker().RunOnceAsync(default);
        Assert.Empty(await a.TurnosAsync(humano.SessionId));
        Assert.Equal(HandlingMode.HumanAssisted, (await a.C.SessaoAsync(humano.SessionId))!.HandlingMode);
        Assert.Single(await a.TurnosAsync(multi.SessionId));
        Assert.Contains(await a.ExecutarAsync(), r => r.Outcome == TurnRunOutcome.Replied);

        // Corte da suspensão: entrada anterior à reativação da EMPRESA não é reprocessada pelo reconciliador (mesmo com saída intermediária depois).
        var cliente = await a.EntrarAsync("beto", "Recebida antes da suspensão");
        a.Avancar(TimeSpan.FromSeconds(1));
        await MudarSituacaoAsync(a, suspender: true);
        a.Avancar(TimeSpan.FromSeconds(2));
        await MudarSituacaoAsync(a, suspender: false);
        a.Avancar(TimeSpan.FromSeconds(1));
        await RegistrarTextoDeFluxoSemCobrirAsync(a, cliente.SessionId);
        a.Avancar(TimeSpan.FromSeconds(60));
        var chamadasAntes = a.ChamadasAoModelo;
        await a.ReconciliadorDoWorker().RunOnceAsync(default);
        Assert.Empty(await a.TurnosAsync(cliente.SessionId));
        Assert.Equal(chamadasAntes, a.ChamadasAoModelo);
    }

    // 18: a suspensão prevalece

    [Fact]
    public async Task A_suspensao_da_empresa_prevalece_ativar_a_IA_nao_a_reativa_e_reativar_a_empresa_nao_reativa_a_IA()
    {
        var a = await CenarioDeAgentes.CriarAsync(banco, "iadis11");
        await a.FilaDeAtendimentoAsync();

        // Empresa suspensa com a IA ativada: nada responde.
        await MudarSituacaoAsync(a, true);
        await Alterar(a, ativar: false);
        a.Avancar(TimeSpan.FromSeconds(1));
        await Alterar(a, ativar: true); // o tenant ativa a IA, mas isso não reativa a empresa
        await a.EntrarAsync("mauro", "Durante a suspensão");
        await a.RelayAsync();
        a.Avancar(TimeSpan.FromSeconds(4));
        await a.ExecutarAsync();
        Assert.Equal(0, a.ChamadasAoModelo);

        // Reativar a empresa com a IA desativada não liga a IA: a mensagem nova vai ao atendente.
        a.Avancar(TimeSpan.FromMinutes(5));
        await Alterar(a, ativar: false);
        await MudarSituacaoAsync(a, false);
        a.Avancar(TimeSpan.FromMinutes(1));
        var nova = await a.EntrarAsync("pedro", "Depois da reativação da empresa");
        await a.RelayAsync();
        a.Avancar(TimeSpan.FromSeconds(4));
        await a.ExecutarAsync();
        Assert.Equal(0, a.ChamadasAoModelo);
        Assert.Equal(HandlingMode.HumanAssisted, (await a.C.SessaoAsync(nova.SessionId))!.HandlingMode);
    }

    // A plataforma que bloqueou a IA não é revertida pelo tenant

    [Fact]
    public async Task O_tenant_nao_reativa_uma_IA_bloqueada_pela_plataforma()
    {
        var a = await CenarioDeAgentes.CriarAsync(banco, "iadis12");
        await a.C.ComoAsync(a.C.ContextoDeSistema, async sp =>
        {
            await sp.GetRequiredService<AiTenantConfigurationService>().SetBlockedAsync(true);
            return 0;
        });

        var recusa = await Assert.ThrowsAsync<AiAdminRefusedException>(() => Alterar(a, ativar: true));
        Assert.Equal("ai-blocked", recusa.Code);
        Assert.False((await Consultar(a)).AiEnabled);
        Assert.Equal("Blocked", (await Consultar(a)).Status);
    }

    // Conhecimento: a resposta direta do FAQ é atendimento automático e fica bloqueada; a indexação e as sugestões administrativas não são atendimento

    [Fact]
    public async Task A_resposta_direta_do_FAQ_tambem_fica_bloqueada_com_a_IA_desativada_e_volta_depois_da_reativacao()
    {
        var a = await CenarioDeAgentes.CriarAsync(banco, "iadis13", publicarAgente: false);
        await a.FilaDeAtendimentoAsync();
        await a.PublicarAgenteAsync(new IaBimeta.Agents.Domain.AgentDefinitionContent(
            "Atenda com cortesia.",
            [new IaBimeta.Agents.Domain.FaqEntry("Qual o horário de atendimento?", "De segunda a sexta, das 7h às 17h.", null, true)],
            "Só lemos texto.",
            "Vou transferir você para um atendente."));

        await Alterar(a, ativar: false);
        var bloqueada = await a.EntrarAsync("mauro", "Qual o horário de atendimento?");
        await a.RelayAsync();
        a.Avancar(TimeSpan.FromSeconds(4));
        var r1 = Assert.Single(await a.ExecutarAsync());
        Assert.Equal(TurnRunOutcome.HandedOff, r1.Outcome); // não responde pelo FAQ: vai ao atendente
        Assert.DoesNotContain(await RespostasAsync(a, bloqueada.SessionId), m => (m.Text ?? string.Empty).Contains("7h às 17h", StringComparison.Ordinal));

        a.Avancar(TimeSpan.FromSeconds(2));
        await Alterar(a, ativar: true);
        a.Avancar(TimeSpan.FromSeconds(2));
        var liberada = await a.EntrarAsync("pedro", "Qual o horário de atendimento?");
        await a.RelayAsync();
        a.Avancar(TimeSpan.FromSeconds(4));
        var r2 = await a.ExecutarAsync();
        Assert.Contains(r2, r => r.Outcome == TurnRunOutcome.FaqReply);
        Assert.Contains(await RespostasAsync(a, liberada.SessionId), m => (m.Text ?? string.Empty).Contains("7h às 17h", StringComparison.Ordinal));
        Assert.Equal(0, a.ChamadasAoModelo);
    }

    [Fact]
    public void A_indexacao_e_as_sugestoes_administrativas_do_conhecimento_nao_dependem_do_estado_da_IA_do_tenant()
    {
        // Decisão aprovada (27/11/2026): atividades de conhecimento que não respondem a clientes (indexação, sugestões da IA local ao administrador) continuam disponíveis com a IA do tenant desativada.
        // Garantia estrutural: nenhum código do Knowledge nem dos serviços administrativos do Agents consulta o estado da IA do tenant (só o turno de atendimento o faz).
        var raiz = AppContext.BaseDirectory;
        while (raiz is not null && !Directory.Exists(Path.Combine(raiz, "backend")))
        {
            raiz = Path.GetDirectoryName(raiz);
        }

        Assert.NotNull(raiz);
        string[] pastas = [Path.Combine(raiz!, "backend", "modules", "knowledge")];
        string[] arquivosAdministrativos = ["FaqSuggestionService.cs", "SuggestionGeneration.cs", "KnowledgeGapService.cs", "SemanticAnswerPorts.cs"];
        foreach (var arquivo in pastas.SelectMany(p => Directory.EnumerateFiles(p, "*.cs", SearchOption.AllDirectories)).Where(f => !f.Contains("obj", StringComparison.Ordinal)))
        {
            Assert.DoesNotContain("ITenantAiGate", File.ReadAllText(arquivo));
        }

        var agents = Path.Combine(raiz!, "backend", "modules", "agents", "IaBimeta.Agents.Core", "Application");
        foreach (var nome in arquivosAdministrativos)
        {
            Assert.DoesNotContain("ITenantAiGate", File.ReadAllText(Directory.EnumerateFiles(agents, nome, SearchOption.AllDirectories).Single()));
        }

        // E o que responde ao cliente (o turno e o agendador) consulta.
        Assert.Contains("ITenantAiGate", File.ReadAllText(Path.Combine(agents, "TurnRunner.cs")));
        Assert.Contains("ITenantAiGate", File.ReadAllText(Path.Combine(agents, "TurnScheduler.cs")));
    }
}
