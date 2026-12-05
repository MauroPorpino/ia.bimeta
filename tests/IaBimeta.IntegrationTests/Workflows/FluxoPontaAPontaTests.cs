using IaBimeta.Agents.Domain;
using IaBimeta.Api.Operations;
using IaBimeta.Capabilities.Application;
using IaBimeta.Capabilities.Contracts;
using IaBimeta.Capabilities.Domain;
using IaBimeta.Capabilities.Infrastructure;
using IaBimeta.Capabilities.Infrastructure.Outbound;
using IaBimeta.Conversations.Contracts;
using IaBimeta.IntegrationTests.Agents;
using IaBimeta.SharedKernel;
using IaBimeta.Worker;
using IaBimeta.Workflows.Contracts;
using IaBimeta.Workflows.Core.Application;
using IaBimeta.Workflows.Core.Domain;
using IaBimeta.Workflows.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IaBimeta.IntegrationTests.Workflows;

/// <summary>
/// O runtime do chatbot visual PONTA A PONTA (ADR 0037 e 0038): PostgreSQL, Conversations, ContactCenter, Agents, AiGateway e Motor de Integração REAIS; só o provedor de IA e o ERP (transporte de saída) são
/// simulados. Prova: um único dono por sessão (nunca Workflows e Agents juntos), uma mensagem de Bot por passo, nenhuma duplicidade em repetição, recuperação de queda, transferência, tomada por atendente,
/// entrega ao agente, nós de integração pelo Capabilities, variáveis cifradas, isolamento entre tenants, concorrência e limites.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class FluxoPontaAPontaTests(PostgresFixture banco)
{
    // ------------------------------------------------------------ desenho dos fluxos

    private static FlowNode Msg(string id, string text) => new(id, NodeType.Message, new NodeConfig(Text: text));

    private static FlowEdge E(string de, string porta, string para) => new(de, porta, para);

    private static readonly FlowChoice[] Opcoes =
    [
        new("preco", "Preço"), new("horario", "Horário"), new("humano", "Falar com atendente"), new("ia", "Outra dúvida"),
    ];

    /// <summary>Olá → menu (escolha) → horário | atendente | dúvida (conhecimento e, sem resposta, o agente de IA).</summary>
    private static FlowGraph Menu() => new(
        1,
        "ola",
        [
            Msg("ola", "Olá! Sou o assistente."),
            new("menu", NodeType.Question, new NodeConfig(Prompt: "Escolha uma opção:", AnswerType: AnswerType.Choice, Variable: "opcao", Choices: Opcoes, MaxAttempts: 2, InvalidText: "Não entendi. Escolha uma opção:")),
            new("rota", NodeType.Condition, new NodeConfig(Branches:
            [
                new ConditionBranch("horario", [new FlowCondition("opcao", ConditionOperator.Equals, "horario")]),
                new ConditionBranch("humano", [new FlowCondition("opcao", ConditionOperator.Equals, "humano")]),
            ])),
            Msg("horario", "Atendemos de segunda a sexta."),
            new("fim", NodeType.End, new NodeConfig(Text: "Até logo!")),
            new("atendente", NodeType.Handoff, new NodeConfig(Text: "Vou chamar um atendente.", ReasonCode: "pedido_do_cliente")),
            new("faq", NodeType.Knowledge, new NodeConfig()),
            Msg("resposta", "{{knowledge.answer}}"),
            new("ia", NodeType.Ai),
        ],
        [
            E("ola", "next", "menu"), E("menu", "answered", "rota"), E("menu", "invalid", "ia"),
            E("rota", "horario", "horario"), E("rota", "humano", "atendente"), E("rota", "else", "faq"),
            E("horario", "next", "fim"), E("faq", "found", "resposta"), E("faq", "not_found", "ia"), E("resposta", "next", "fim"),
        ],
        [new FlowVariable("opcao", VariableClass.Public)]);

    /// <summary>Pergunta aberta → conhecimento; sem resposta aprovada, entrega ao agente.</summary>
    private static FlowGraph Duvida() => new(
        1,
        "pergunta",
        [
            new("pergunta", NodeType.Question, new NodeConfig(Prompt: "Qual é a sua dúvida?", Variable: "duvida", MaxAttempts: 2)),
            new("faq", NodeType.Knowledge, new NodeConfig(QueryVariable: "duvida")),
            Msg("resposta", "{{knowledge.answer}}"),
            new("fim", NodeType.End),
            new("ia", NodeType.Ai),
        ],
        [E("pergunta", "answered", "faq"), E("pergunta", "invalid", "ia"), E("faq", "found", "resposta"), E("faq", "not_found", "ia"), E("resposta", "next", "fim")],
        [new FlowVariable("duvida", VariableClass.Personal)]);

    /// <summary>Código do exame → consulta pública de preço (Capabilities) → mostra o resultado ou avisa a falha.</summary>
    private static FlowGraph Preco() => new(
        1,
        "codigo",
        [
            new("codigo", NodeType.Question, new NodeConfig(Prompt: "Qual o exame?", Variable: "exame", MaxAttempts: 2)),
            new("consulta", NodeType.Integration, new NodeConfig(OperationKey: "preco.consultar", ResultPrefix: "preco", Parameters: new Dictionary<string, ParamBinding> { ["exame"] = new(Variable: "exame") })),
            Msg("mostra", "O exame {{exame}} custa R$ {{preco.preco}}, pronto em {{preco.prazo}}."),
            Msg("falha", "Não consegui consultar o preço agora."),
            new("fim", NodeType.End),
        ],
        [E("codigo", "answered", "consulta"), E("codigo", "invalid", "falha"), E("consulta", "success", "mostra"), E("consulta", "failure", "falha"), E("mostra", "next", "fim"), E("falha", "next", "fim")],
        [new FlowVariable("exame", VariableClass.Personal)]);

    // ------------------------------------------------------------ cenário

    /// <summary>
    /// O banco de testes é compartilhado e guarda instâncias de execuções anteriores (de outros tenants) que ficaram devidas: o executor do Worker olha um lote de tenants por ciclo e as deixaria à frente do tenant
    /// deste teste. Antes de cada cenário elas são "estacionadas" (sem próximo olhar); as classes de teste da coleção rodam em série, então nada concorre com isto.
    /// </summary>
    private async Task EstacionarSobrasAsync()
    {
        await using var conexao = new Npgsql.NpgsqlConnection(banco.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new Npgsql.NpgsqlCommand("UPDATE workflows.flow_instances SET next_run_at = NULL WHERE next_run_at IS NOT NULL", conexao);
        await comando.ExecuteNonQueryAsync();
    }

    private async Task<CenarioDeAgentes> CenarioAsync(string prefixo, FlowGraph? grafo = null, string chave = "atendimento", OnFailurePolicy politica = OnFailurePolicy.Agent, Guid? canal = null)
    {
        await EstacionarSobrasAsync();
        banco.Erp.Roteiro = ErpSimulado.RoteiroPadrao;
        var a = await CenarioDeAgentes.CriarAsync(banco, prefixo, fluxos: true);
        await a.FilaDeAtendimentoAsync();
        a.Roteiro = _ => a.Sucesso(CenarioDeAgentes.Responder("Resposta do agente de IA."));
        if (grafo is not null)
        {
            await PublicarAsync(a, chave, grafo);
            await AtivarAsync(a, chave, politica, canal);
        }

        return a;
    }

    private static RequestContext Admin(CenarioDeAgentes a) => PostgresFixture.ContextoDeUsuario(
        a.Tenant,
        Guid.NewGuid(),
        new PermissionGrant(Permission.WorkflowRead, a.C.OrganizacaoId),
        new PermissionGrant(Permission.WorkflowManage, a.C.OrganizacaoId),
        new PermissionGrant(Permission.WorkflowPublish, a.C.OrganizacaoId),
        new PermissionGrant(Permission.IntegrationExecute, a.C.OrganizacaoId));

    private static Task PublicarAsync(CenarioDeAgentes a, string chave, FlowGraph grafo) => a.C.ComoAsync(Admin(a), async sp =>
    {
        var servico = sp.GetRequiredService<WorkflowDefinitionService>();
        var salvo = await servico.SaveDraftAsync(new SaveWorkflowRequest(a.C.OrganizacaoId, chave, "Fluxo de teste", null, FlowGraphSerializer.Serialize(grafo), null));
        Assert.Empty(salvo.Problems);
        await servico.PublishAsync(salvo.Workflow.Id);
        return 0;
    });

    private static Task AtivarAsync(CenarioDeAgentes a, string chave, OnFailurePolicy politica, Guid? canal = null) => a.C.ComoAsync(a.C.ContextoDeSistema, async sp =>
    {
        var db = sp.GetRequiredService<WorkflowsDbContext>();
        var agora = DateTimeOffset.UtcNow;
        var ativacao = FlowActivation.Create(a.Tenant.TenantId, a.C.OrganizacaoId, null, canal, chave, 0, 100, politica, null, agora);
        ativacao.SetEnabled(true, agora);
        db.Activations.Add(ativacao);
        await db.SaveChangesAsync();
        return 0;
    });

    private static FlowExecutor NovoExecutor(CenarioDeAgentes a) => ActivatorUtilities.CreateInstance<FlowExecutor>(a.Servicos);

    /// <summary>O ciclo do Worker: o relay entrega os eventos (roteador, consumidores) e o executor roda as instâncias devidas.</summary>
    private static async Task ProcessarAsync(CenarioDeAgentes a, int ciclos = 4)
    {
        var executor = NovoExecutor(a);
        for (var i = 0; i < ciclos; i++)
        {
            await a.RelayAsync();
            await executor.RunOnceAsync(default);
        }
    }

    private static async Task<List<MessageView>> BotAsync(CenarioDeAgentes a, Guid sessao) =>
        (await a.C.HistoricoAsync(sessao))!.Items.Where(m => m.Author == MessageAuthor.Bot).OrderBy(m => m.MessageSeq).ToList();

    private static Task<List<FlowInstance>> InstanciasAsync(CenarioDeAgentes a) =>
        a.C.ComoAsync(a.C.ContextoDeSistema, sp => sp.GetRequiredService<WorkflowsDbContext>().Instances.AsNoTracking().OrderBy(i => i.CreatedAt).ToListAsync());

    private static Task<RoutingDecision?> DecisaoAsync(CenarioDeAgentes a, Guid sessao) =>
        a.C.ComoAsync(a.C.ContextoDeSistema, sp => sp.GetRequiredService<WorkflowsDbContext>().Decisions.AsNoTracking().FirstOrDefaultAsync(d => d.SessionId == sessao));

    private static Task<List<FlowEffectRecord>> EfeitosAsync(CenarioDeAgentes a) =>
        a.C.ComoAsync(a.C.ContextoDeSistema, sp => sp.GetRequiredService<WorkflowsDbContext>().Effects.AsNoTracking().OrderBy(e => e.CreatedAt).ThenBy(e => e.Index).ToListAsync());

    /// <summary>Um resumo (só identificadores, estados e códigos) do que o runtime gravou: a mensagem de uma asserção que falha diz onde o fluxo parou.</summary>
    private static async Task<string> DiagnosticoAsync(CenarioDeAgentes a)
    {
        var instancias = await InstanciasAsync(a);
        var efeitos = await EfeitosAsync(a);
        return string.Join(" | ", instancias.Select(i => $"instancia {i.Status} no={i.NodeId} falha={i.FailureCode} cancel={i.CancelReason} next={i.NextRunAt:HH:mm:ss} visto={i.SeenMessageSeq}"))
            + " || " + string.Join(" | ", efeitos.Select(e => $"{e.Key}:{e.Kind}:{e.State}:{e.ResultCode}"));
    }

    // ------------------------------------------------------------ caminho feliz

    [Fact]
    public async Task O_fluxo_responde_uma_mensagem_de_Bot_por_passo_sem_turno_de_IA_e_repetir_o_ciclo_nao_duplica_nada()
    {
        var a = await CenarioAsync("fluxo-feliz", Menu());
        var r = await a.EntrarAsync("mauro", "oi");
        await ProcessarAsync(a);

        var primeira = Assert.Single(await BotAsync(a, r.SessionId));
        Assert.Equal("Olá! Sou o assistente.\n\nEscolha uma opção:\n1) Preço\n2) Horário\n3) Falar com atendente\n4) Outra dúvida", primeira.Text);
        Assert.Equal(ReplyKind.Informative, primeira.ReplyKind);

        await a.EntrarAsync("mauro", "2");
        await ProcessarAsync(a);
        var bot = await BotAsync(a, r.SessionId);
        Assert.True(bot.Count == 2, await DiagnosticoAsync(a));
        Assert.Equal("Atendemos de segunda a sexta.\n\nAté logo!", bot[1].Text);

        // Repetir o relay e o executor não envia nada de novo (idempotência de efeito e de entrada).
        await ProcessarAsync(a, 3);
        Assert.Equal(2, (await BotAsync(a, r.SessionId)).Count);

        // Nenhum turno de IA e nenhuma chamada ao modelo: Workflows e Agents nunca respondem juntos.
        Assert.Empty(await a.TurnosAsync(r.SessionId));
        Assert.Empty(a.PedidosAoModelo);

        var instancia = Assert.Single(await InstanciasAsync(a));
        Assert.Equal(FlowStatus.Completed, instancia.Status);
        Assert.Equal(AutomationOwner.Agent, (await DecisaoAsync(a, r.SessionId))!.Owner);
        Assert.All(await EfeitosAsync(a), e => Assert.NotEqual(EffectState.Pending, e.State));
    }

    [Fact]
    public async Task Resposta_invalida_repete_a_pergunta_e_a_segunda_invalida_segue_a_porta_de_invalida()
    {
        var a = await CenarioAsync("fluxo-invalida", Menu());
        var r = await a.EntrarAsync("ana", "oi");
        await ProcessarAsync(a);
        await a.EntrarAsync("ana", "talvez");
        await ProcessarAsync(a);
        Assert.Equal("Não entendi. Escolha uma opção:\n1) Preço\n2) Horário\n3) Falar com atendente\n4) Outra dúvida", (await BotAsync(a, r.SessionId))[1].Text);

        await a.EntrarAsync("ana", "sei lá");
        await ProcessarAsync(a);
        // A porta "invalid" leva ao nó de IA: o agente assume e responde (um só turno).
        a.Avancar(TimeSpan.FromSeconds(4));
        await a.RelayAsync();
        await a.ExecutarAsync();
        Assert.Single(await a.RespostasDaIAAsync(r.SessionId));
        Assert.Equal(FlowStatus.Delegated, Assert.Single(await InstanciasAsync(a)).Status);
    }

    // ------------------------------------------------------------ saída do cliente (ADR 0041, E2.5)

    private static Task<int> ConsentimentosDoTenantAsync(CenarioDeAgentes a) =>
        a.C.ComoAsync(a.C.ContextoDeSistema, sp => sp.GetRequiredService<IaBimeta.Conversations.Infrastructure.ConversationsDbContext>().Consents.AsNoTracking().CountAsync());

    private static Task<List<IaBimeta.Conversations.Domain.OptOutReview>> OcorrenciasDoTenantAsync(CenarioDeAgentes a) =>
        a.C.ComoAsync(a.C.ContextoDeSistema, sp => sp.GetRequiredService<IaBimeta.Conversations.Infrastructure.ConversationsDbContext>().OptOutReviews.AsNoTracking().ToListAsync());

    [Fact]
    public async Task Comando_de_saida_confirmado_nao_acorda_o_fluxo_nem_vira_resposta_da_pergunta_de_escolha_mas_fica_registrado()
    {
        var a = await CenarioAsync("fluxo-parar", Menu());
        var r = await a.EntrarAsync("5511999990707", "oi");
        await ProcessarAsync(a);
        Assert.Single(await BotAsync(a, r.SessionId)); // o menu (pergunta de ESCOLHA: não espera texto livre, então PARAR é confirmado)

        var parar = await a.EntrarAsync("5511999990707", "PARAR");
        await ProcessarAsync(a);

        // O consentimento foi revogado na ingestão; o fluxo NÃO consumiu a mensagem (senão seria resposta inválida e o menu seria repetido).
        Assert.Equal(2, await ConsentimentosDoTenantAsync(a));
        Assert.Empty(await OcorrenciasDoTenantAsync(a));
        Assert.Single(await BotAsync(a, r.SessionId));
        Assert.Equal(FlowStatus.WaitingInput, Assert.Single(await InstanciasAsync(a)).Status);
        Assert.Empty(await a.TurnosAsync(r.SessionId));

        // A mensagem continua registrada e visível, e o fluxo ainda responde a uma entrada comum depois.
        Assert.Contains((await a.C.HistoricoAsync(r.SessionId))!.Items, m => m.Id == parar.MessageId && m.Text == "PARAR");
        await a.EntrarAsync("5511999990707", "2");
        await ProcessarAsync(a);
        Assert.Equal(2, (await BotAsync(a, r.SessionId)).Count);
    }

    // P1 da 1.ª auditoria da E2 (Codex), caminho equivalente: efeito de fluxo já PENDENTE quando o PARAR chega não pode enviar a mensagem preparada.
    [Fact]
    public async Task Efeito_de_fluxo_pendente_antes_do_PARAR_nao_envia_a_mensagem_e_o_cliente_volta_a_ser_atendido()
    {
        var a = await CenarioAsync("fluxo-pend-parar", Menu());
        var r = await a.EntrarAsync("5511999990909", "oi");
        await a.RelayAsync(); // o roteador escolhe o fluxo; o executor AINDA não rodou (a mensagem do menu está por enviar)

        var parar = await a.EntrarAsync("5511999990909", "PARAR");
        await ProcessarAsync(a);

        Assert.Empty(await BotAsync(a, r.SessionId)); // nenhuma mensagem de fluxo depois do comando
        Assert.Equal(2, await ConsentimentosDoTenantAsync(a));
        Assert.Contains((await a.C.HistoricoAsync(r.SessionId))!.Items, m => m.Id == parar.MessageId && m.Text == "PARAR");
        Assert.All(await InstanciasAsync(a), i => Assert.NotEqual(FlowStatus.Failed, i.Status)); // cancelado, não falha

        // Sem bloqueio permanente: uma mensagem comum depois é atendida pelo agente (a sessão voltou a ele).
        await a.EntrarAsync("5511999990909", "Qual o horário de atendimento?");
        await ProcessarAsync(a);
        a.Avancar(TimeSpan.FromSeconds(5));
        await a.RelayAsync();
        await a.ExecutarAsync();
        Assert.NotEmpty(await a.RespostasDaIAAsync(r.SessionId));
    }

    [Fact]
    public async Task Pergunta_de_texto_livre_do_fluxo_grava_o_marcador_e_a_palavra_de_saida_e_ambigua_o_fluxo_recebe_e_nada_e_revogado()
    {
        var a = await CenarioAsync("fluxo-livre", Duvida());
        var r = await a.EntrarAsync("5511999990808", "oi");
        await ProcessarAsync(a);

        // O marcador EXPLÍCITO do nó vai com a mensagem do fluxo (só o Conversations o lê).
        var bot = await a.C.ComoAsync(a.C.ContextoDeSistema, sp => sp.GetRequiredService<IaBimeta.Conversations.Infrastructure.ConversationsDbContext>().Messages.AsNoTracking().Where(m => m.SessionId == r.SessionId && m.Author == MessageAuthor.Bot).ToListAsync());
        var pergunta = Assert.Single(bot);
        Assert.Equal("Qual é a sua dúvida?", pergunta.Text);
        Assert.Equal("1", pergunta.ChannelDataValues![ChannelDataKeys.FlowExpectsFreeText]);

        // PARAR é a primeira entrada depois da pergunta de texto livre: pode ser a resposta. Ambíguo: não revoga; o fluxo recebe a mensagem (processamento normal) e a ocorrência fica para a pessoa decidir.
        var parar = await a.EntrarAsync("5511999990808", "PARAR");
        await ProcessarAsync(a);

        Assert.Equal(0, await ConsentimentosDoTenantAsync(a));
        var ocorrencia = Assert.Single(await OcorrenciasDoTenantAsync(a));
        Assert.Equal((parar.MessageId, IaBimeta.Conversations.Contracts.Commands.OptOutReviewReason.FlowFreeText), (ocorrencia.MessageId, ocorrencia.Reason));
        Assert.NotEqual(FlowStatus.WaitingInput, Assert.Single(await InstanciasAsync(a)).Status); // o fluxo consumiu a mensagem como resposta
    }

    // ------------------------------------------------------------ um dono por sessão

    [Fact]
    public async Task Sessao_que_nenhuma_ativacao_casa_fica_com_o_agente_e_nada_do_fluxo_e_gravado()
    {
        var a = await CenarioAsync("fluxo-sem-ativacao", Menu(), canal: Guid.NewGuid());
        var r = await a.EntrarAsync("bia", "oi");
        await ProcessarAsync(a);
        a.Avancar(TimeSpan.FromSeconds(4));
        await a.RelayAsync();
        await a.ExecutarAsync();

        Assert.Single(await a.RespostasDaIAAsync(r.SessionId));
        Assert.Empty(await BotAsync(a, r.SessionId));
        Assert.Empty(await InstanciasAsync(a));
        Assert.Null(await DecisaoAsync(a, r.SessionId));
    }

    [Fact]
    public async Task Com_o_chatbot_desligado_o_roteador_e_o_dubl_do_agente_e_nenhuma_tabela_do_fluxo_e_tocada()
    {
        var a = await CenarioDeAgentes.CriarAsync(banco, "fluxo-desligado"); // a composição dos Agents (sem fluxos)
        a.Roteiro = _ => a.Sucesso(CenarioDeAgentes.Responder("Resposta normal."));
        var r = await a.EntrarAsync("caio", "oi");
        a.Avancar(TimeSpan.FromSeconds(4));
        await a.RelayAsync();
        await a.ExecutarAsync();

        Assert.Single(await a.RespostasDaIAAsync(r.SessionId));
        var router = await a.C.ComoAsync(a.C.ContextoDeSistema, async sp => await sp.GetRequiredService<IAutomationRouter>().ResolveOnInboundAsync(r.SessionId, 1));
        Assert.Equal(AutomationOwner.Agent, router);
        Assert.Empty(await InstanciasAsync(a));
        Assert.Null(await DecisaoAsync(a, r.SessionId));
        Assert.Empty(await a.C.ComoAsync(a.C.ContextoDeSistema, sp => sp.GetRequiredService<WorkflowsDbContext>().Set<IaBimeta.Messaging.InboxMessage>().AsNoTracking().Where(i => i.TenantId == a.Tenant.TenantId.Value).ToListAsync()));
    }

    [Fact]
    public async Task A_ativacao_de_um_tenant_nunca_roteia_a_sessao_de_outro()
    {
        var a = await CenarioAsync("fluxo-iso-a", Menu());
        var b = await CenarioAsync("fluxo-iso-b"); // sem ativação
        var ra = await a.EntrarAsync("mauro", "oi");
        var rb = await b.EntrarAsync("mauro", "oi");
        await ProcessarAsync(a);
        b.Avancar(TimeSpan.FromSeconds(4));
        await b.RelayAsync();
        await b.ExecutarAsync();

        Assert.Single(await BotAsync(a, ra.SessionId));
        Assert.Empty(await BotAsync(b, rb.SessionId));
        Assert.Empty(await InstanciasAsync(b));
        Assert.Single(await b.RespostasDaIAAsync(rb.SessionId));
        Assert.Empty(await a.RespostasDaIAAsync(ra.SessionId));
    }

    // ------------------------------------------------------------ transferências, retomadas e mudança de modo

    [Fact]
    public async Task Transferir_para_o_atendente_avisa_o_cliente_uma_vez_cria_o_item_da_fila_e_encerra_o_fluxo()
    {
        var a = await CenarioAsync("fluxo-transferir", Menu());
        var r = await a.EntrarAsync("duda", "oi");
        await ProcessarAsync(a);
        await a.EntrarAsync("duda", "3");
        await ProcessarAsync(a);

        var bot = await BotAsync(a, r.SessionId);
        Assert.True(bot.Count == 2, await DiagnosticoAsync(a));
        Assert.Equal("Vou chamar um atendente.", bot[1].Text);
        var sessao = (await a.C.SessaoAsync(r.SessionId))!;
        Assert.Equal(HandlingMode.HumanAssisted, sessao.HandlingMode);
        Assert.Single(await a.ItensDaFilaAsync());
        Assert.Equal(FlowStatus.HandedOff, Assert.Single(await InstanciasAsync(a)).Status);

        // Repetir o ciclo não cria outro item nem outro aviso.
        await ProcessarAsync(a, 3);
        Assert.Single(await a.ItensDaFilaAsync());
        Assert.Equal(2, (await BotAsync(a, r.SessionId)).Count);
        Assert.Empty(await a.TurnosAsync(r.SessionId));
    }

    [Fact]
    public async Task Se_nenhuma_fila_aceita_a_transferencia_o_cliente_nao_recebe_o_aviso_e_a_politica_de_falha_devolve_ao_agente()
    {
        await EstacionarSobrasAsync();
        var a = await CenarioDeAgentes.CriarAsync(banco, "fluxo-sem-fila", fluxos: true); // SEM fila de atendimento
        a.Roteiro = _ => a.Sucesso(CenarioDeAgentes.Responder("Resposta do agente."));
        await PublicarAsync(a, "atendimento", Menu());
        await AtivarAsync(a, "atendimento", OnFailurePolicy.Agent);
        var r = await a.EntrarAsync("eva", "oi");
        await ProcessarAsync(a);
        await a.EntrarAsync("eva", "3");
        await ProcessarAsync(a);

        Assert.Single(await BotAsync(a, r.SessionId)); // só o menu: o aviso "vou chamar um atendente" NÃO saiu
        Assert.Equal(FlowStatus.Failed, Assert.Single(await InstanciasAsync(a)).Status);
        Assert.Equal(AutomationOwner.Agent, (await DecisaoAsync(a, r.SessionId))!.Owner);
        Assert.Equal(HandlingMode.AiAutonomous, (await a.C.SessaoAsync(r.SessionId))!.HandlingMode);
    }

    [Fact]
    public async Task Quando_o_atendente_assume_no_meio_do_fluxo_nada_mais_e_enviado_e_a_instancia_e_cancelada()
    {
        var a = await CenarioAsync("fluxo-assumir", Menu());
        var r = await a.EntrarAsync("fabio", "oi");
        await ProcessarAsync(a);
        var sessao = (await a.C.SessaoAsync(r.SessionId))!;
        await a.C.TransicionarAsync(r.SessionId, HandlingMode.HumanAssisted, Guid.NewGuid(), sessao.StateVersion);

        await a.EntrarAsync("fabio", "2");
        await ProcessarAsync(a);

        Assert.Single(await BotAsync(a, r.SessionId));
        var instancia = Assert.Single(await InstanciasAsync(a));
        Assert.Equal(FlowStatus.Cancelled, instancia.Status);
        Assert.Equal("human-takeover", instancia.FailureCode);
        Assert.Equal(AutomationOwner.Agent, (await DecisaoAsync(a, r.SessionId))!.Owner);
        Assert.Empty(await a.TurnosAsync(r.SessionId));
    }

    [Fact]
    public async Task Entregar_ao_agente_faz_o_Agents_responder_a_ultima_pergunta_uma_vez_depois_do_fluxo()
    {
        var a = await CenarioAsync("fluxo-delegar", Duvida());
        var r = await a.EntrarAsync("gabi", "oi");
        await ProcessarAsync(a);
        Assert.Equal("Qual é a sua dúvida?", Assert.Single(await BotAsync(a, r.SessionId)).Text);

        await a.EntrarAsync("gabi", "Como faço para agendar um exame?");
        await ProcessarAsync(a);
        Assert.Single(await a.TurnosAsync(r.SessionId)); // o turno de IA nasceu só DEPOIS da entrega (o evento de liberação o criou)
        Assert.Empty(await a.RespostasDaIAAsync(r.SessionId)); // e ninguém respondeu ainda

        a.Avancar(TimeSpan.FromSeconds(4));
        await a.RelayAsync();
        await a.ExecutarAsync();
        var ia = Assert.Single(await a.RespostasDaIAAsync(r.SessionId));
        Assert.Equal("Resposta do agente de IA.", ia.Text);
        Assert.Single(await BotAsync(a, r.SessionId));
        Assert.Equal(FlowStatus.Delegated, Assert.Single(await InstanciasAsync(a)).Status);
        Assert.Equal(AutomationOwner.Agent, (await DecisaoAsync(a, r.SessionId))!.Owner);

        // A próxima mensagem do cliente já é do agente: nenhum fluxo a toca.
        await a.EntrarAsync("gabi", "obrigada");
        a.Avancar(TimeSpan.FromSeconds(4));
        await ProcessarAsync(a);
        await a.ExecutarAsync();
        Assert.Equal(2, (await a.RespostasDaIAAsync(r.SessionId)).Count);
        Assert.Single(await BotAsync(a, r.SessionId));
    }

    [Fact]
    public async Task O_no_de_conhecimento_responde_com_o_faq_aprovado_sem_chamar_o_modelo()
    {
        var a = await CenarioAsync("fluxo-faq", Duvida());
        await a.PublicarAgenteAsync(new AgentDefinitionContent(
            "Atenda com cortesia.",
            [new FaqEntry("Preciso de jejum para o hemograma?", "Em geral não; confirme com o atendimento.", AutoReply: true)],
            "Só lemos texto.",
            "Vou transferir você."));
        var r = await a.EntrarAsync("hugo", "oi");
        await ProcessarAsync(a);
        await a.EntrarAsync("hugo", "Preciso de jejum para o hemograma?");
        await ProcessarAsync(a);

        var bot = await BotAsync(a, r.SessionId);
        Assert.Equal("Em geral não; confirme com o atendimento.", bot[^1].Text);
        Assert.Empty(a.PedidosAoModelo);
        Assert.Equal(FlowStatus.Completed, Assert.Single(await InstanciasAsync(a)).Status);
    }

    // ------------------------------------------------------------ concorrência e recuperação

    [Fact]
    public async Task Dois_executores_simultaneos_nunca_rodam_a_mesma_instancia_duas_vezes()
    {
        var a = await CenarioAsync("fluxo-paralelo", Menu());
        var r = await a.EntrarAsync("iris", "oi");
        await a.RelayAsync();

        var um = NovoExecutor(a);
        var outro = NovoExecutor(a);
        await Task.WhenAll(um.RunOnceAsync(default), outro.RunOnceAsync(default));
        await Task.WhenAll(um.RunOnceAsync(default), outro.RunOnceAsync(default));

        Assert.Single(await BotAsync(a, r.SessionId));
        Assert.Single(await InstanciasAsync(a));
    }

    [Fact]
    public async Task Queda_depois_do_registro_da_mensagem_e_recuperada_sem_duplicar_a_mensagem()
    {
        var a = await CenarioAsync("fluxo-queda", Menu());
        var r = await a.EntrarAsync("joao", "oi");
        await ProcessarAsync(a);
        Assert.Single(await BotAsync(a, r.SessionId));

        // Simula o processo que caiu DEPOIS de o Conversations aceitar a mensagem e ANTES de marcar o efeito como feito: o efeito volta a "pendente" e a instância a ficar devida.
        await a.C.ComoAsync(a.C.ContextoDeSistema, async sp =>
        {
            var db = sp.GetRequiredService<WorkflowsDbContext>();
            await db.Database.ExecuteSqlRawAsync("UPDATE workflows.flow_effects SET state = 1, completed_at = NULL, result_code = NULL WHERE tenant_id = {0}", a.Tenant.TenantId.Value);
            await db.Database.ExecuteSqlInterpolatedAsync($"UPDATE workflows.flow_instances SET next_run_at = {a.Relogio.GetUtcNow()}, lease_owner = NULL, lease_expires_at = NULL WHERE tenant_id = {a.Tenant.TenantId.Value}");
            return 0;
        });
        await ProcessarAsync(a, 3);

        Assert.Single(await BotAsync(a, r.SessionId)); // a mesma intenção, a mesma chave: o Conversations devolve a mensagem que já existe
        Assert.All(await EfeitosAsync(a), e => Assert.Equal(EffectState.Done, e.State));
        Assert.Contains(await EfeitosAsync(a), e => e.ResultCode == "already");
    }

    [Fact]
    public async Task O_limite_de_instancias_ativas_por_tenant_deixa_a_sessao_nova_com_o_agente()
    {
        var a = await CenarioAsync("fluxo-limite", Menu());
        var opcoes = a.Servicos.GetRequiredService<WorkflowsOptions>();
        var original = opcoes.MaxActiveInstancesPerTenant;
        try
        {
            opcoes.MaxActiveInstancesPerTenant = 1;
            var primeira = await a.EntrarAsync("k1", "oi");
            var segunda = await a.EntrarAsync("k2", "oi");
            await ProcessarAsync(a);

            Assert.Single(await InstanciasAsync(a));
            Assert.Equal(AutomationOwner.Flow, (await DecisaoAsync(a, primeira.SessionId))!.Owner);
            Assert.Null(await DecisaoAsync(a, segunda.SessionId)); // sem decisão: do agente
            Assert.Empty(await BotAsync(a, segunda.SessionId));
        }
        finally
        {
            opcoes.MaxActiveInstancesPerTenant = original;
        }
    }

    // ------------------------------------------------------------ variáveis pessoais

    [Fact]
    public async Task As_variaveis_e_o_conteudo_dos_efeitos_ficam_cifrados_no_banco_e_o_historico_so_tem_identificadores()
    {
        var a = await CenarioAsync("fluxo-cifra", Duvida());
        var r = await a.EntrarAsync("lia", "oi");
        await ProcessarAsync(a);
        await a.EntrarAsync("lia", "Minha senha secreta SEGREDO-DA-LIA para o exame");
        await ProcessarAsync(a);

        var dump = await a.C.ComoAsync(a.C.ContextoDeSistema, async sp =>
        {
            var db = sp.GetRequiredService<WorkflowsDbContext>();
            var textos = new List<string>();
            textos.AddRange(await db.Instances.AsNoTracking().Select(i => i.VariablesCipher + "|" + i.NodeId + "|" + i.FailureCode).ToListAsync());
            textos.AddRange(await db.Effects.AsNoTracking().Select(e => e.PayloadCipher + "|" + e.ResultCode).ToListAsync());
            textos.AddRange(await db.Steps.AsNoTracking().Select(s => s.NodeId + "|" + s.Outcome).ToListAsync());
            return string.Join('\n', textos);
        });
        Assert.DoesNotContain("SEGREDO-DA-LIA", dump);
        Assert.DoesNotContain("senha", dump, StringComparison.OrdinalIgnoreCase);
        Assert.Contains("v1:", dump); // há texto cifrado
        Assert.NotEmpty(await BotAsync(a, r.SessionId));
    }

    // ------------------------------------------------------------ integração (Capabilities)

    private static async Task<string> OperacaoDeLeituraAsync(CenarioDeAgentes a, CapabilityDataClass classe = CapabilityDataClass.Public, CapabilityCaller[]? origens = null)
    {
        var host = $"erp-{Guid.NewGuid().ToString("N")[..10]}.example.com";
        var admin = PostgresFixture.ContextoDeUsuario(a.Tenant, Guid.NewGuid(), new PermissionGrant(Permission.IntegrationManage, null), new PermissionGrant(Permission.IntegrationRead, null));
        await a.C.ComoAsync(admin, async sp =>
        {
            var conexoes = sp.GetRequiredService<ConnectionService>();
            var conexao = await conexoes.CreateAsync(new ConnectionRequest(a.C.OrganizacaoId, "erp-" + Guid.NewGuid().ToString("N")[..8], "ERP de testes", $"https://{host}/api", IaBimeta.Capabilities.Contracts.Ports.ConnectorAuthType.None, null, null, null, null, null, null));
            await conexoes.SetEnabledAsync(conexao.Id, true);
            var definicoes = sp.GetRequiredService<DefinitionService>();
            var molde = new CapabilityOperationSpec(
                "GET",
                "/precos/{exame}",
                [new CapabilityParameterSpec("exame", CapabilityParameterType.String, CapabilityParameterLocation.Path, true, "Nome do exame", MaxLength: 40, Pattern: "^[a-z0-9-]+$")],
                [new CapabilityResponseField("preco", "/preco", CapabilityFieldType.Number), new CapabilityResponseField("prazo", "/prazo", CapabilityFieldType.String)],
                IdempotencySupport.Unspecified,
                MaxAttempts: 1);
            var rascunho = await definicoes.SaveDraftAsync(new DefinitionRequest(conexao.Id, "preco.consultar", "Consultar preço", "Preço e prazo de um exame.", CapabilityEffect.Read, null, origens ?? [CapabilityCaller.Workflow], molde, null, classe));
            await definicoes.PublishAsync(rascunho.Id);
            return 0;
        });
        return host;
    }

    [Fact]
    public async Task O_no_de_integracao_consulta_a_operacao_publica_pelo_Capabilities_e_mostra_o_resultado()
    {
        var a = await CenarioAsync("fluxo-integracao");
        var host = await OperacaoDeLeituraAsync(a);
        banco.Erp.Roteiro = req => ErpSimulado.Json(200, req.Uri.Host == host ? """{"preco":42.5,"prazo":"2 dias","segredo_interno":"NAO-MAPEADO"}""" : "{}");
        await PublicarAsync(a, "preco", Preco());
        await AtivarAsync(a, "preco", OnFailurePolicy.Agent);
        var r = await a.EntrarAsync("mia", "oi");
        await ProcessarAsync(a);
        await a.EntrarAsync("mia", "glicose");
        await ProcessarAsync(a);

        var bot = await BotAsync(a, r.SessionId);
        Assert.Equal("O exame glicose custa R$ 42.5, pronto em 2 dias.", bot[^1].Text);
        Assert.DoesNotContain("NAO-MAPEADO", string.Join('|', bot.Select(m => m.Text)));
        var chamada = Assert.Single(banco.Erp.De(host));
        Assert.EndsWith("/precos/glicose", chamada.Uri.AbsolutePath);

        var execucao = Assert.Single(await a.C.ComoAsync(a.C.ContextoDeSistema, sp => sp.GetRequiredService<CapabilitiesDbContext>().Executions.AsNoTracking().Where(e => e.ServiceSessionId == r.SessionId).ToListAsync()));
        Assert.Equal(CapabilityCaller.Workflow, execucao.Caller);
        Assert.Equal(CapabilityExecutionStatus.Succeeded, execucao.Status);
        Assert.Empty(a.PedidosAoModelo);
    }

    [Fact]
    public async Task Drenagem_recusa_execucao_ativa_e_nao_reenvia_mensagem_ou_consulta_ja_realizada()
    {
        var a = await CenarioAsync("fluxo-drena-em-voo");
        var host = await OperacaoDeLeituraAsync(a);
        var preco = Preco();
        var continua = preco with
        {
            Nodes = [.. preco.Nodes.Where(n => n.Id != "fim"),
                new FlowNode("fim", NodeType.Question, new NodeConfig(Prompt: "Quer consultar outro exame?", Variable: "exame")),
                new FlowNode("encerra", NodeType.End)],
            Edges = [.. preco.Edges, E("fim", "answered", "encerra"), E("fim", "invalid", "encerra")],
        };
        await PublicarAsync(a, "preco", continua);
        await AtivarAsync(a, "preco", OnFailurePolicy.Agent);
        var r = await a.EntrarAsync("cliente", "oi");
        await ProcessarAsync(a);
        var instancia = Assert.Single(await InstanciasAsync(a));
        await a.EntrarAsync("cliente", "glicose");

        var iniciou = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var concluir = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        banco.Erp.Roteiro = req =>
        {
            iniciou.TrySetResult();
            concluir.Task.GetAwaiter().GetResult();
            return ErpSimulado.RoteiroPadrao(req);
        };

        Task<FlowRunOutcome> RodarAsync() => a.C.ComoAsync(a.C.ContextoDeSistema,
            sp => sp.GetRequiredService<FlowRuntime>().RunAsync(instancia.Id));

        var execucao = Task.Run(RodarAsync);
        try
        {
            await iniciou.Task.WaitAsync(TimeSpan.FromSeconds(10));
            Assert.Contains(await EfeitosAsync(a), e => e.Kind == EffectKind.CallCapability && e.State == EffectState.InFlight);
            var saida = new StringWriter();
            Assert.Equal(1, await WorkflowsCommand.ExecuteAsync(a.Servicos, true, a.Tenant.Slug, saida));
            Assert.Contains("execução ativa", saida.ToString());
            Assert.Equal(AutomationOwner.Flow, (await DecisaoAsync(a, r.SessionId))!.Owner);
        }
        finally
        {
            concluir.TrySetResult();
        }

        Assert.Equal(FlowRunOutcome.Waiting, await execucao);
        var realizados = (await EfeitosAsync(a)).Where(e => e.State == EffectState.Done).ToArray();
        Assert.Contains(realizados, e => e.Kind == EffectKind.CallCapability);
        Assert.Contains(realizados, e => e.Kind == EffectKind.SendMessage);
        var antes = await BotAsync(a, r.SessionId);

        Assert.Equal(0, await WorkflowsCommand.ExecuteAsync(a.Servicos, true, a.Tenant.Slug, new StringWriter()));
        Assert.Equal(FlowRunOutcome.Finished, await RodarAsync());
        Assert.Equal(AutomationOwner.Agent, (await DecisaoAsync(a, r.SessionId))!.Owner);
        Assert.Single(banco.Erp.De(host));
        Assert.Equal(antes.Select(m => m.Id), (await BotAsync(a, r.SessionId)).Select(m => m.Id));
        foreach (var realizado in realizados)
        {
            var preservado = Assert.Single(await EfeitosAsync(a), e => e.Id == realizado.Id);
            Assert.Equal((EffectState.Done, realizado.ResultCode, realizado.CompletedAt, ""), (preservado.State, preservado.ResultCode, preservado.CompletedAt, preservado.PayloadCipher));
        }
    }

    [Fact]
    public async Task Falha_do_ERP_segue_a_porta_de_falha_do_fluxo_sem_transferir_nem_chamar_o_modelo()
    {
        var a = await CenarioAsync("fluxo-erp-falha");
        var host = await OperacaoDeLeituraAsync(a);
        banco.Erp.Roteiro = req => req.Uri.Host == host ? ErpSimulado.Json(503, "{}") : ErpSimulado.Json(200, "{}");
        await PublicarAsync(a, "preco", Preco());
        await AtivarAsync(a, "preco", OnFailurePolicy.Handoff);
        var r = await a.EntrarAsync("nina", "oi");
        await ProcessarAsync(a);
        await a.EntrarAsync("nina", "glicose");
        await ProcessarAsync(a);

        Assert.Equal("Não consegui consultar o preço agora.", (await BotAsync(a, r.SessionId))[^1].Text);
        Assert.Equal(FlowStatus.Completed, Assert.Single(await InstanciasAsync(a)).Status);
        Assert.Equal(HandlingMode.AiAutonomous, (await a.C.SessaoAsync(r.SessionId))!.HandlingMode);
        Assert.Empty(a.PedidosAoModelo);
    }

    [Fact]
    public async Task Timeout_depois_da_chamada_ao_ERP_preserva_resultado_incerto()
    {
        var a = await CenarioAsync("fluxo-erp-timeout");
        var host = await OperacaoDeLeituraAsync(a);
        banco.Erp.Roteiro = _ => throw new OutboundTimeoutException();
        await PublicarAsync(a, "preco", Preco());
        await AtivarAsync(a, "preco", OnFailurePolicy.Agent);
        var r = await a.EntrarAsync("cliente", "oi");
        await ProcessarAsync(a);
        await a.EntrarAsync("cliente", "glicose");
        await ProcessarAsync(a);

        var efeito = Assert.Single(await EfeitosAsync(a), e => e.Kind == EffectKind.CallCapability);
        Assert.Equal((EffectState.Unknown, "outcome-unknown"), (efeito.State, efeito.ResultCode));
        Assert.Single(banco.Erp.De(host));
        Assert.Contains("Não consegui consultar o preço agora.", (await BotAsync(a, r.SessionId)).Select(m => m.Text));
    }

    [Fact]
    public async Task Consulta_em_andamento_quando_o_processo_cai_vira_resultado_ambiguo_e_nunca_e_reenviada()
    {
        var a = await CenarioAsync("fluxo-ambiguo");
        var host = await OperacaoDeLeituraAsync(a);
        await PublicarAsync(a, "preco", Preco());
        await AtivarAsync(a, "preco", OnFailurePolicy.Agent);
        var r = await a.EntrarAsync("otto", "oi");
        await ProcessarAsync(a);
        await a.EntrarAsync("otto", "glicose");
        await ProcessarAsync(a);
        var chamadasNormais = banco.Erp.De(host).Count;
        Assert.Equal(1, chamadasNormais); // a consulta saiu UMA vez, na execução normal

        // O processo "morre no meio da chamada": o efeito da consulta volta a "em andamento", a instância a "aguardando o efeito" e devida, e o ERP agora FALHARIA se fosse chamado de novo.
        await a.C.ComoAsync(a.C.ContextoDeSistema, async sp =>
        {
            var db = sp.GetRequiredService<WorkflowsDbContext>();
            await db.Database.ExecuteSqlRawAsync("UPDATE workflows.flow_effects SET state = 2, completed_at = NULL, result_code = NULL WHERE kind = 2 AND tenant_id = {0}", a.Tenant.TenantId.Value);
            await db.Database.ExecuteSqlRawAsync("UPDATE workflows.flow_effects SET state = 6 WHERE kind <> 2 AND tenant_id = {0} AND step > (SELECT step FROM workflows.flow_effects WHERE kind = 2 AND tenant_id = {0} LIMIT 1)", a.Tenant.TenantId.Value);
            await db.Database.ExecuteSqlInterpolatedAsync($"""
                UPDATE workflows.flow_instances SET status = 3, node_id = 'consulta',
                    pending_effect_key = (SELECT key FROM workflows.flow_effects WHERE kind = 2 AND tenant_id = {a.Tenant.TenantId.Value} LIMIT 1),
                    ended_at = NULL, next_run_at = {a.Relogio.GetUtcNow()}, lease_owner = NULL, lease_expires_at = NULL, failure_code = NULL
                WHERE tenant_id = {a.Tenant.TenantId.Value}
                """);
            await db.Database.ExecuteSqlRawAsync("UPDATE workflows.routing_decisions SET owner = 2 WHERE tenant_id = {0}", a.Tenant.TenantId.Value);
            return 0;
        });
        banco.Erp.Roteiro = _ => throw new InvalidOperationException("a consulta NÃO deve ser reenviada");
        await ProcessarAsync(a, 3);

        Assert.Equal(chamadasNormais, banco.Erp.De(host).Count); // nenhuma chamada nova: o resultado ambíguo nunca é reenviado
        Assert.Contains(await EfeitosAsync(a), e => e.Kind == EffectKind.CallCapability && e.State == EffectState.Unknown);
        Assert.Contains("Não consegui consultar o preço agora.", (await BotAsync(a, r.SessionId)).Select(m => m.Text));
    }

    // ------------------------------------------------------------ suspensão da empresa (Etapa 02, ADR 0043; P1-03 da revisão do Codex)

    private static Task MudarSituacaoAsync(CenarioDeAgentes a, bool suspender, string motivo) =>
        a.C.ComoAsync(a.C.ContextoDeSistema, async sp =>
        {
            var repo = sp.GetRequiredService<IaBimeta.Tenancy.Application.ITenantRepository>();
            var tenant = (await repo.FindByIdAsync(a.Tenant.TenantId, default))!;
            var agora = a.Relogio.GetUtcNow();
            await repo.SaveStatusChangeAsync(suspender ? tenant.SuspendWithReason(motivo, null, agora) : tenant.ReactivateWithReason(motivo, null, agora), default);
            return 0;
        });

    private static Task SuspenderAsync(CenarioDeAgentes a) => MudarSituacaoAsync(a, true, "suspensao de teste");

    private static Task ReativarAsync(CenarioDeAgentes a) => MudarSituacaoAsync(a, false, "reativacao de teste");

    private static async Task AssertNadaAutomaticoAsync(CenarioDeAgentes a, Guid sessao)
    {
        Assert.Empty(await InstanciasAsync(a));
        Assert.Null(await DecisaoAsync(a, sessao));
        Assert.Empty(await EfeitosAsync(a));
        Assert.Empty(await BotAsync(a, sessao));
        Assert.Empty(await a.TurnosAsync(sessao));
        Assert.Empty(a.PedidosAoModelo);
    }

    [Fact]
    public async Task Mensagem_recebida_na_suspensao_nao_cria_instancia_e_a_reativacao_sem_nova_mensagem_nao_executa_nada_mas_a_mensagem_fica_preservada()
    {
        var a = await CenarioAsync("fluxo-susp-a", Menu());
        await SuspenderAsync(a);
        var r = await a.EntrarAsync("5511999990301", "oi");
        await ProcessarAsync(a); // o relay entrega o evento DURANTE a suspensão (Agents e Workflows o recebem)

        await AssertNadaAutomaticoAsync(a, r.SessionId);

        // Reativada, sem nenhuma mensagem nova: nada acontece sozinho, nem com ciclos repetidos e com o tempo passando.
        a.Avancar(TimeSpan.FromMinutes(10));
        await ReativarAsync(a);
        a.Avancar(TimeSpan.FromMinutes(1));
        await ProcessarAsync(a, 4);
        a.Avancar(TimeSpan.FromSeconds(30));
        await a.RelayAsync();
        await a.ExecutarAsync();

        await AssertNadaAutomaticoAsync(a, r.SessionId);
        Assert.Contains((await a.C.HistoricoAsync(r.SessionId))!.Items, m => m.Text == "oi"); // a mensagem recebida na suspensão continua preservada
    }

    [Fact]
    public async Task Evento_antigo_entregue_com_atraso_depois_da_reativacao_nao_cria_instancia_nem_aciona_a_IA()
    {
        var a = await CenarioAsync("fluxo-susp-b", Menu());
        await SuspenderAsync(a);
        var r = await a.EntrarAsync("5511999990302", "oi"); // o evento fica no outbox: o relay NÃO o entregou durante a suspensão
        a.Avancar(TimeSpan.FromMinutes(5));
        await ReativarAsync(a);
        a.Avancar(TimeSpan.FromMinutes(1));

        await ProcessarAsync(a, 4); // entrega ATRASADA do evento anterior à reativação
        a.Avancar(TimeSpan.FromSeconds(30));
        await a.RelayAsync();
        await a.ExecutarAsync();

        await AssertNadaAutomaticoAsync(a, r.SessionId);
    }

    [Fact]
    public async Task Instancia_criada_antes_da_suspensao_e_ainda_pendente_na_reativacao_e_cancelada_sem_enviar_nada_e_a_conversa_volta_ao_agente()
    {
        var a = await CenarioAsync("fluxo-susp-c", Menu());
        var r = await a.EntrarAsync("5511999990303", "oi");
        await a.RelayAsync(); // o roteador cria a instância; o executor AINDA não rodou (o menu está por enviar)
        var criada = Assert.Single(await InstanciasAsync(a));
        Assert.Equal(FlowStatus.Created, criada.Status);

        await SuspenderAsync(a);
        await ProcessarAsync(a, 3); // suspensa: o executor não a reivindica
        Assert.Empty(await BotAsync(a, r.SessionId));
        Assert.Equal(FlowStatus.Created, Assert.Single(await InstanciasAsync(a)).Status);

        a.Avancar(TimeSpan.FromMinutes(5));
        await ReativarAsync(a);
        a.Avancar(TimeSpan.FromMinutes(1));
        await ProcessarAsync(a, 4);

        // O gatilho antigo não executa sozinho: a instância é cancelada com segurança (dados preservados), nenhuma mensagem de fluxo sai, e a conversa volta ao agente.
        Assert.Empty(await BotAsync(a, r.SessionId));
        var depois = Assert.Single(await InstanciasAsync(a));
        Assert.Equal((FlowStatus.Cancelled, "tenant-suspended"), (depois.Status, depois.FailureCode));
        Assert.Equal(AutomationOwner.Agent, (await DecisaoAsync(a, r.SessionId))!.Owner);
        Assert.All(await EfeitosAsync(a), e => Assert.NotEqual(EffectState.Pending, e.State));
        Assert.Empty(await a.TurnosAsync(r.SessionId));

        // Uma mensagem NOVA depois da reativação é atendida normalmente, com o histórico anterior como contexto (a IA responde uma vez).
        await a.EntrarAsync("5511999990303", "Qual o horario de atendimento?");
        await ProcessarAsync(a);
        a.Avancar(TimeSpan.FromSeconds(5));
        await a.RelayAsync();
        await a.ExecutarAsync();
        Assert.Single(await a.RespostasDaIAAsync(r.SessionId));
    }

    [Fact]
    public async Task Suspensao_entre_a_reivindicacao_e_o_inicio_da_execucao_nao_roda_a_instancia_e_a_reativacao_a_trata_como_gatilho_antigo()
    {
        var a = await CenarioAsync("fluxo-susp-d", Menu());
        var r = await a.EntrarAsync("5511999990304", "oi");
        await a.RelayAsync();
        var instancia = Assert.Single(await InstanciasAsync(a));

        // A instância é REIVINDICADA (lease) pelo executor; antes de iniciar a execução, a empresa é suspensa.
        var reivindicadas = await a.C.ComoAsync(a.C.ContextoDeSistema, sp => sp.GetRequiredService<IFlowRuntimeStore>().ClaimDueAsync("teste-reivindicacao", TimeSpan.FromMinutes(1), a.Relogio.GetUtcNow(), 5, default));
        Assert.Equal(new[] { instancia.Id }, reivindicadas);
        await SuspenderAsync(a);

        var resultado = await a.C.ComoAsync(a.C.ContextoDeSistema, sp => sp.GetRequiredService<FlowRuntime>().RunAsync(instancia.Id));

        Assert.Equal(FlowRunOutcome.Waiting, resultado);
        Assert.Empty(await EfeitosAsync(a)); // nada foi preparado nem realizado
        Assert.Empty(await BotAsync(a, r.SessionId));
        var devolvida = Assert.Single(await InstanciasAsync(a));
        Assert.Equal(FlowStatus.Created, devolvida.Status);
        Assert.Null(devolvida.LeaseOwner); // o lease foi solto
        Assert.True(devolvida.NextRunAt > a.Relogio.GetUtcNow()); // R5-04: o próximo olhar é ADIADO (não volta ao topo do lote a cada ciclo); a obsolescência continua decidida pela criação da instância

        // Reativada, a instância NÃO roda sozinha.
        a.Avancar(TimeSpan.FromMinutes(3));
        await ReativarAsync(a);
        a.Avancar(TimeSpan.FromMinutes(1));
        await ProcessarAsync(a, 4);
        Assert.Empty(await BotAsync(a, r.SessionId));
        Assert.Equal(FlowStatus.Cancelled, Assert.Single(await InstanciasAsync(a)).Status);
    }

    [Fact]
    public async Task Nova_sessao_depois_da_reativacao_usa_o_fluxo_normalmente()
    {
        var a = await CenarioAsync("fluxo-susp-e", Menu());
        await SuspenderAsync(a);
        var antiga = await a.EntrarAsync("5511999990305", "oi");
        await ProcessarAsync(a);
        a.Avancar(TimeSpan.FromMinutes(5));
        await ReativarAsync(a);
        a.Avancar(TimeSpan.FromMinutes(1));

        var nova = await a.EntrarAsync("5511999990399", "oi"); // sessão NOVA, depois da reativação
        await ProcessarAsync(a);

        var bot = Assert.Single(await BotAsync(a, nova.SessionId));
        Assert.StartsWith("Olá! Sou o assistente.", bot.Text);
        Assert.Equal(AutomationOwner.Flow, (await DecisaoAsync(a, nova.SessionId))!.Owner);
        Assert.Empty(await BotAsync(a, antiga.SessionId)); // a da suspensão continua sem resposta automática
        Assert.Null(await DecisaoAsync(a, antiga.SessionId));
    }

    // ------------------------------------------------------------ 2.ª revisão do Codex (P1-03): a anterioridade é a DATA DE CRIAÇÃO da instância, nunca o próximo olhar

    /// <summary>Pergunta com prazo futuro (10 min): vencido o prazo, o fluxo mandaria "Tempo esgotado." (um efeito de envio).</summary>
    private static FlowGraph Prazo() => new(
        1,
        "pergunta",
        [
            new("pergunta", NodeType.Question, new NodeConfig(Prompt: "Qual o seu nome?", Variable: "nome", TimeoutSeconds: 600, MaxAttempts: 2)),
            Msg("tempo", "Tempo esgotado."),
            new("fim", NodeType.End),
        ],
        [E("pergunta", "answered", "fim"), E("pergunta", "invalid", "fim"), E("pergunta", "timeout", "tempo"), E("tempo", "next", "fim")],
        [new FlowVariable("nome", VariableClass.Personal)]);

    [Fact]
    public async Task Pergunta_com_prazo_futuro_vencido_depois_da_reativacao_nao_envia_nada_e_a_instancia_antiga_e_cancelada()
    {
        var a = await CenarioAsync("fluxo-prazo", Prazo());
        var r = await a.EntrarAsync("5511999990401", "oi");
        await ProcessarAsync(a);
        Assert.Single(await BotAsync(a, r.SessionId)); // a pergunta
        var antes = Assert.Single(await InstanciasAsync(a));
        Assert.Equal(FlowStatus.WaitingInput, antes.Status);
        Assert.True(antes.NextRunAt > a.Relogio.GetUtcNow()); // o próximo olhar é um prazo FUTURO
        var efeitosAntes = (await EfeitosAsync(a)).Count;

        // Suspensa e reativada ANTES do vencimento; nenhuma mensagem nova chega.
        a.Avancar(TimeSpan.FromMinutes(1));
        await SuspenderAsync(a);
        a.Avancar(TimeSpan.FromMinutes(1));
        await ReativarAsync(a);

        // O prazo vence.
        a.Avancar(TimeSpan.FromMinutes(15));
        await ProcessarAsync(a, 4);

        Assert.Single(await BotAsync(a, r.SessionId)); // nenhuma mensagem de "Tempo esgotado."
        var depois = Assert.Single(await InstanciasAsync(a));
        Assert.Equal((FlowStatus.Cancelled, "tenant-suspended"), (depois.Status, depois.FailureCode));
        Assert.Equal(efeitosAntes, (await EfeitosAsync(a)).Count); // nenhum efeito novo (mensagem, transferência ou integração)
        Assert.All(await EfeitosAsync(a), e => Assert.NotEqual(EffectState.Pending, e.State));
        Assert.Empty(await a.TurnosAsync(r.SessionId));
        Assert.Empty(a.PedidosAoModelo);
        Assert.Contains((await a.C.HistoricoAsync(r.SessionId))!.Items, m => m.Text == "oi"); // o histórico continua
    }

    [Fact]
    public async Task Mensagem_nova_em_sessao_antiga_acorda_a_instancia_antiga_para_nada_e_e_atendida_pela_IA_com_o_historico()
    {
        var a = await CenarioAsync("fluxo-wake", Prazo());
        var r = await a.EntrarAsync("5511999990402", "oi");
        await ProcessarAsync(a);
        Assert.Single(await BotAsync(a, r.SessionId));
        var criada = Assert.Single(await InstanciasAsync(a)).CreatedAt;

        a.Avancar(TimeSpan.FromMinutes(1));
        await SuspenderAsync(a);
        a.Avancar(TimeSpan.FromMinutes(1));
        await ReativarAsync(a);
        a.Avancar(TimeSpan.FromMinutes(1));

        // Uma mensagem NOVA na sessão antiga: o Wake renovaria o horário da instância antiga, mas ela é anterior à reativação.
        await a.EntrarAsync("5511999990402", "Qual o horario de atendimento?");
        await ProcessarAsync(a, 4);
        a.Avancar(TimeSpan.FromSeconds(5));
        await a.RelayAsync();
        await a.ExecutarAsync();

        var instancia = Assert.Single(await InstanciasAsync(a));
        Assert.Equal(criada, instancia.CreatedAt);
        Assert.Equal((FlowStatus.Cancelled, "tenant-suspended"), (instancia.Status, instancia.FailureCode));
        Assert.Single(await BotAsync(a, r.SessionId)); // o fluxo antigo não disse mais nada (nem "Tempo esgotado.")
        Assert.Equal(AutomationOwner.Agent, (await DecisaoAsync(a, r.SessionId))!.Owner);
        Assert.Single(await a.RespostasDaIAAsync(r.SessionId)); // a mensagem NOVA é atendida pela IA
        Assert.All(await EfeitosAsync(a), e => Assert.NotEqual(EffectState.Pending, e.State));
    }

    [Fact]
    public async Task Cancelar_o_fluxo_antigo_nao_devolve_a_IA_uma_conversa_que_esta_com_atendente_humano()
    {
        var a = await CenarioAsync("fluxo-humano", Prazo());
        var r = await a.EntrarAsync("5511999990403", "oi");
        await ProcessarAsync(a);
        var botAntes = (await BotAsync(a, r.SessionId)).Count;

        await SuspenderAsync(a);
        var sessao = (await a.C.SessaoAsync(r.SessionId))!;
        await a.C.TransicionarAsync(r.SessionId, HandlingMode.HumanAssisted, Guid.NewGuid(), sessao.StateVersion); // o atendente assume durante a suspensão
        a.Avancar(TimeSpan.FromMinutes(2));
        await ReativarAsync(a);
        a.Avancar(TimeSpan.FromMinutes(1));

        await a.EntrarAsync("5511999990403", "Preciso de ajuda");
        await ProcessarAsync(a, 4);
        a.Avancar(TimeSpan.FromMinutes(15));
        await ProcessarAsync(a, 3);
        await a.ExecutarAsync();

        Assert.Equal(HandlingMode.HumanAssisted, (await a.C.SessaoAsync(r.SessionId))!.HandlingMode); // continua com o humano
        // A IA NÃO responde: qualquer turno que o Agents tenha agendado para a mensagem nova é encerrado sem chamar o modelo ("not-ai-responder": a conversa não é da IA).
        Assert.All(await a.TurnosAsync(r.SessionId), t => Assert.Equal("not-ai-responder", t.EndReason));
        Assert.Empty(await a.RespostasDaIAAsync(r.SessionId));
        Assert.Empty(a.PedidosAoModelo);
        Assert.Equal(botAntes, (await BotAsync(a, r.SessionId)).Count); // nenhuma mensagem automática
        Assert.Equal(FlowStatus.Cancelled, Assert.Single(await InstanciasAsync(a)).Status);
    }

    // ------------------------------------------------------------ IA do tenant desativada (Etapa 05, complementação)

    private static Task DesativarIaAsync(CenarioDeAgentes a) =>
        a.C.ComoAsync(a.Admin, async sp =>
        {
            await sp.GetRequiredService<IaBimeta.AiGateway.Application.AiProviderAdminService>().SetAiEnabledAsync(false);
            return 0;
        });

    [Fact]
    public async Task Com_a_IA_do_tenant_desativada_o_fluxo_que_nao_depende_de_IA_continua_respondendo()
    {
        var a = await CenarioAsync("fluxo-ia-off", Menu());
        await DesativarIaAsync(a);
        var r = await a.EntrarAsync("mauro", "oi");
        await ProcessarAsync(a);
        Assert.Equal("Olá! Sou o assistente.\n\nEscolha uma opção:\n1) Preço\n2) Horário\n3) Falar com atendente\n4) Outra dúvida", Assert.Single(await BotAsync(a, r.SessionId)).Text);

        await a.EntrarAsync("mauro", "2");
        await ProcessarAsync(a);
        var bot = await BotAsync(a, r.SessionId);
        Assert.Equal(2, bot.Count);
        Assert.Equal("Atendemos de segunda a sexta.\n\nAté logo!", bot[1].Text);
        Assert.Empty(a.PedidosAoModelo); // nenhuma chamada de IA, como já era sem a IA desativada
        Assert.Equal(FlowStatus.Completed, Assert.Single(await InstanciasAsync(a)).Status);
    }

    [Fact]
    public async Task Com_a_IA_do_tenant_desativada_o_no_de_IA_do_fluxo_entrega_ao_agente_que_encaminha_ao_atendente_sem_chamar_o_modelo()
    {
        var a = await CenarioAsync("fluxo-ia-off2", Duvida());
        var r = await a.EntrarAsync("gabi", "oi");
        await ProcessarAsync(a);
        Assert.Equal("Qual é a sua dúvida?", Assert.Single(await BotAsync(a, r.SessionId)).Text);

        await DesativarIaAsync(a);
        await a.EntrarAsync("gabi", "Como faço para agendar um exame?");
        await ProcessarAsync(a);
        a.Avancar(TimeSpan.FromSeconds(4));
        await a.RelayAsync();
        await a.ExecutarAsync();

        // O agente recebeu a entrega, mas a IA está desativada: nenhuma chamada nem resposta de IA, a conversa vai ao atendente, e o que o fluxo já disse fica preservado.
        Assert.Empty(a.PedidosAoModelo);
        Assert.DoesNotContain(await a.RespostasDaIAAsync(r.SessionId), m => m.ReplyKind == ReplyKind.Generated);
        Assert.Equal(HandlingMode.HumanAssisted, (await a.C.SessaoAsync(r.SessionId))!.HandlingMode);
        Assert.Single(await BotAsync(a, r.SessionId));
    }

    // ------------------------------------------------------------ estrutura inativa (Etapa 06, E06-04)

    private static Task MudarEstruturaAsync(CenarioDeAgentes a, IaBimeta.Tenancy.Domain.StructureKind tipo, Guid id, bool ativa) =>
        a.C.ComoAsync(a.C.ContextoDeSistema, async sp =>
        {
            await sp.GetRequiredService<IaBimeta.Tenancy.Application.StructureAdminService>().SetStatusAsync(tipo, id, ativa, "teste de fluxo", true);
            return 0;
        });

    private static async Task<(Guid Unidade, Guid Setor, ChannelInstanceId Canal)> UnidadeESetorAsync(CenarioDeAgentes a)
    {
        var unidade = await a.C.CriarUnidadeAsync(a.C.OrganizacaoId, "Unidade do fluxo");
        var setor = await a.C.CriarSetorAsync(unidade, "Setor do fluxo");
        var canal = await a.C.CriarCanalAsync([unidade], unidade);
        return (unidade, setor, canal);
    }

    private static Task<IaBimeta.Conversations.Contracts.Commands.IngestInboundMessageResult> EntrarNaEstruturaAsync(CenarioDeAgentes a, string contato, string texto, Guid unidade, Guid setor, ChannelInstanceId canal) =>
        a.C.EntrarAsync(contato, texto, quando: a.Relogio.GetUtcNow(), unidade: unidade, setor: setor, canal: canal);

    [Theory]
    [InlineData(IaBimeta.Tenancy.Domain.StructureKind.BusinessUnit)]
    [InlineData(IaBimeta.Tenancy.Domain.StructureKind.Department)]
    public async Task Instancia_estacionada_antes_da_desativacao_da_estrutura_nao_roda_durante_nem_ganha_validade_ao_reativar_e_a_nova_instancia_funciona(IaBimeta.Tenancy.Domain.StructureKind alvo)
    {
        var a = await CenarioAsync($"fluxo-estr-{alvo}".ToLowerInvariant(), Menu());
        var (unidade, setor, canal) = await UnidadeESetorAsync(a);
        var estrutura = alvo == IaBimeta.Tenancy.Domain.StructureKind.BusinessUnit ? unidade : setor;
        var r = await EntrarNaEstruturaAsync(a, "5511999990401", "oi", unidade, setor, canal);
        await a.RelayAsync(); // o roteador cria a instância; o executor AINDA não rodou (o menu está por enviar)
        var instancia = Assert.Single(await InstanciasAsync(a));
        Assert.Equal(FlowStatus.Created, instancia.Status);

        // Desativada a estrutura da sessão: a instância é reivindicada mas NÃO roda (nada preparado nem realizado), e o lease é solto.
        await MudarEstruturaAsync(a, alvo, estrutura, false);
        var reivindicadas = await a.C.ComoAsync(a.C.ContextoDeSistema, sp => sp.GetRequiredService<IFlowRuntimeStore>().ClaimDueAsync("teste-estrutura", TimeSpan.FromMinutes(1), a.Relogio.GetUtcNow(), 5, default));
        Assert.Equal(new[] { instancia.Id }, reivindicadas);
        var resultado = await a.C.ComoAsync(a.C.ContextoDeSistema, sp => sp.GetRequiredService<FlowRuntime>().RunAsync(instancia.Id));
        Assert.Equal(FlowRunOutcome.Waiting, resultado);
        Assert.Empty(await EfeitosAsync(a));
        Assert.Empty(await BotAsync(a, r.SessionId));
        Assert.Null(Assert.Single(await InstanciasAsync(a)).LeaseOwner);

        // Retomada DURANTE a inatividade, por vários ciclos: nada acontece.
        a.Avancar(TimeSpan.FromMinutes(1));
        await ProcessarAsync(a, 3);
        Assert.Empty(await BotAsync(a, r.SessionId));
        Assert.Empty(await EfeitosAsync(a));

        // Reativada: o gatilho ANTIGO não executa sozinho (a referência é a criação da instância e o corte da reativação da ESTRUTURA).
        a.Avancar(TimeSpan.FromMinutes(5));
        await MudarEstruturaAsync(a, alvo, estrutura, true);
        a.Avancar(TimeSpan.FromMinutes(1));
        await ProcessarAsync(a, 4);
        Assert.Empty(await BotAsync(a, r.SessionId));
        var depois = Assert.Single(await InstanciasAsync(a));
        Assert.Equal((FlowStatus.Cancelled, "structure-reactivated-stale"), (depois.Status, depois.FailureCode));
        Assert.All(await EfeitosAsync(a), e => Assert.NotEqual(EffectState.Pending, e.State));

        // Uma nova sessão legítima, depois da reativação, usa o fluxo normalmente.
        var nova = await EntrarNaEstruturaAsync(a, "5511999990402", "oi", unidade, setor, canal);
        await ProcessarAsync(a);
        Assert.Contains(await BotAsync(a, nova.SessionId), m => (m.Text ?? string.Empty).StartsWith("Olá! Sou o assistente."));
    }

    [Fact]
    public async Task Efeito_preparado_antes_da_desativacao_da_estrutura_e_substituido_na_reativacao_e_nada_e_enviado()
    {
        var a = await CenarioAsync("fluxo-estr-efeito", Menu());
        var (unidade, setor, canal) = await UnidadeESetorAsync(a);
        var r = await EntrarNaEstruturaAsync(a, "5511999990403", "oi", unidade, setor, canal);
        await a.RelayAsync();
        var instancia = Assert.Single(await InstanciasAsync(a));

        // Roda UMA passada com a estrutura ativa até ter efeitos abertos? O menu prepara a mensagem como efeito: desativa antes de realizá-la.
        await MudarEstruturaAsync(a, IaBimeta.Tenancy.Domain.StructureKind.Department, setor, false);
        await ProcessarAsync(a, 3);
        Assert.Empty(await BotAsync(a, r.SessionId));

        a.Avancar(TimeSpan.FromMinutes(5));
        await MudarEstruturaAsync(a, IaBimeta.Tenancy.Domain.StructureKind.Department, setor, true);
        a.Avancar(TimeSpan.FromMinutes(1));
        await ProcessarAsync(a, 4);

        Assert.Empty(await BotAsync(a, r.SessionId)); // nenhuma saída com horário novo para um efeito antigo
        Assert.DoesNotContain(await EfeitosAsync(a), e => e.State == EffectState.Pending);
        Assert.Equal(FlowStatus.Cancelled, Assert.Single(await InstanciasAsync(a)).Status);
        _ = instancia;
    }

    [Fact]
    public async Task Consulta_externa_com_a_estrutura_da_sessao_inativa_e_recusada_sem_chamar_o_sistema_externo()
    {
        var a = await CenarioAsync("fluxo-estr-capab");
        var host = await OperacaoDeLeituraAsync(a);
        banco.Erp.Roteiro = req => ErpSimulado.Json(200, req.Uri.Host == host ? """{"preco":42.5,"prazo":"2 dias"}""" : "{}");
        await PublicarAsync(a, "preco", Preco());
        await AtivarAsync(a, "preco", OnFailurePolicy.Agent);
        var (unidade, setor, canal) = await UnidadeESetorAsync(a);
        var r = await EntrarNaEstruturaAsync(a, "5511999990404", "oi", unidade, setor, canal);
        await ProcessarAsync(a);
        Assert.Contains(await BotAsync(a, r.SessionId), m => m.Text == "Qual o exame?");
        var chamadasAntes = banco.Erp.De(host).Count;

        // O setor é desativado ENQUANTO o fluxo espera a resposta do cliente: a consulta ao ERP nunca é admitida no contexto bloqueado.
        await MudarEstruturaAsync(a, IaBimeta.Tenancy.Domain.StructureKind.Department, setor, false);
        await a.C.EntrarAsync("5511999990404", "hemograma", quando: a.Relogio.GetUtcNow(), unidade: unidade, setor: setor, canal: canal);
        await ProcessarAsync(a, 4);

        Assert.Equal(chamadasAntes, banco.Erp.De(host).Count); // nenhuma chamada ao sistema externo
        Assert.DoesNotContain(await BotAsync(a, r.SessionId), m => (m.Text ?? string.Empty).Contains("custa R$"));
    }

    // ------------------------------------------------------------ janela da desativação na admissão da consulta externa (intercalação controlada)

    /// <summary>O executor real do escopo (o construtor é interno), com a porta de estrutura trocada pelo interceptador: só este escopo, só este teste.</summary>
    private static CapabilityExecutionService ExecutorComGate(IServiceProvider sp, IStructureOperationGate porta)
    {
        var executor = sp.GetRequiredService<CapabilityExecutionService>();
        typeof(CapabilityExecutionService).GetField("_structureGate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(executor, porta);
        return executor;
    }

    private static async Task<CapabilityResult> InvocarConsultaAsync(CenarioDeAgentes a, Guid sessao, Guid unidade, Guid setor, string correlacao, Func<Task>? depoisDoGate = null, int leitura = 1)
    {
        var parametros = new Dictionary<string, System.Text.Json.JsonElement> { ["exame"] = System.Text.Json.JsonSerializer.SerializeToElement("glicose") };
        return await a.C.ComoAsync(a.C.ContextoDeSistema, sp =>
        {
            var gate = sp.GetRequiredService<IStructureOperationGate>();
            CapabilityExecutionService executor;
            if (depoisDoGate is null)
            {
                executor = sp.GetRequiredService<CapabilityExecutionService>();
            }
            else
            {
                var (porta, controle) = IaBimeta.IntegrationTests.ContactCenter.Interceptador<IStructureOperationGate>.Envolver(gate);
                controle.Depois("GetAsync", depoisDoGate, leitura);
                executor = ExecutorComGate(sp, porta);
            }

            return executor.ExecuteAsync(new CapabilityInvocation("preco.consultar", parametros, CapabilityCaller.Workflow, null, sessao, correlacao, a.C.OrganizacaoId, unidade, setor));
        });
    }

    [Fact]
    public async Task Consulta_externa_admitida_antes_da_desativacao_conclui_a_nova_depois_dela_e_recusada_e_reativada_volta_a_funcionar()
    {
        var a = await CenarioAsync("fluxo-estr-janela");
        var host = await OperacaoDeLeituraAsync(a);
        banco.Erp.Roteiro = req => ErpSimulado.Json(200, req.Uri.Host == host ? """{"preco":42.5,"prazo":"2 dias"}""" : "{}");
        var (unidade, setor, canal) = await UnidadeESetorAsync(a);
        var r = await EntrarNaEstruturaAsync(a, "5511999990405", "oi", unidade, setor, canal);

        // INTERCALAÇÃO CONTROLADA 1 (E06-04): a 1.ª leitura do gate é a conferência PRELIMINAR; desativado o setor logo depois dela, a ADMISSÃO EFETIVA (2.ª leitura, imediatamente antes do conector) já o vê inativo: recusada, sem chamada.
        var preliminar = await InvocarConsultaAsync(a, r.SessionId, unidade, setor, "corr-janela-0", depoisDoGate: () => MudarEstruturaAsync(a, IaBimeta.Tenancy.Domain.StructureKind.Department, setor, false), leitura: 1);
        Assert.Equal("structure-inactive", preliminar.Error?.Code);
        Assert.Empty(banco.Erp.De(host));
        a.Avancar(TimeSpan.FromMinutes(5));
        await MudarEstruturaAsync(a, IaBimeta.Tenancy.Domain.StructureKind.Department, setor, true);

        // INTERCALAÇÃO CONTROLADA 2: a ADMISSÃO EFETIVA (2.ª leitura) vê o setor operacional e, logo em seguida, ANTES da chamada ao sistema externo, o setor é desativado por outro escopo.
        // Regra aprovada: a operação externa admitida antes da desativação pode terminar.
        var admitida = await InvocarConsultaAsync(a, r.SessionId, unidade, setor, "corr-janela-1", depoisDoGate: () => MudarEstruturaAsync(a, IaBimeta.Tenancy.Domain.StructureKind.Department, setor, false), leitura: 2);
        Assert.Equal(CapabilityExecutionStatus.Succeeded, admitida.Status);
        Assert.Single(banco.Erp.De(host));

        // Nenhuma NOVA operação é admitida depois da desativação efetiva: recusada, sem tocar o sistema externo.
        var nova = await InvocarConsultaAsync(a, r.SessionId, unidade, setor, "corr-janela-2");
        Assert.NotEqual(CapabilityExecutionStatus.Succeeded, nova.Status);
        Assert.Equal("structure-inactive", nova.Error?.Code);
        Assert.Single(banco.Erp.De(host)); // continua só a chamada admitida antes

        // Reativada: uma nova operação legítima volta a ser admitida.
        a.Avancar(TimeSpan.FromMinutes(5));
        await MudarEstruturaAsync(a, IaBimeta.Tenancy.Domain.StructureKind.Department, setor, true);
        var depois = await InvocarConsultaAsync(a, r.SessionId, unidade, setor, "corr-janela-3");
        Assert.Equal(CapabilityExecutionStatus.Succeeded, depois.Status);
        Assert.Equal(2, banco.Erp.De(host).Count);
    }

    [Fact]
    public async Task Desativacao_logo_ANTES_da_conferencia_do_gate_impede_a_admissao_da_consulta_externa()
    {
        var a = await CenarioAsync("fluxo-estr-janela2");
        var host = await OperacaoDeLeituraAsync(a);
        banco.Erp.Roteiro = req => ErpSimulado.Json(200, req.Uri.Host == host ? """{"preco":42.5,"prazo":"2 dias"}""" : "{}");
        var (unidade, setor, canal) = await UnidadeESetorAsync(a);
        var r = await EntrarNaEstruturaAsync(a, "5511999990406", "oi", unidade, setor, canal);

        var parametros = new Dictionary<string, System.Text.Json.JsonElement> { ["exame"] = System.Text.Json.JsonSerializer.SerializeToElement("glicose") };
        var resultado = await a.C.ComoAsync(a.C.ContextoDeSistema, sp =>
        {
            var (porta, controle) = IaBimeta.IntegrationTests.ContactCenter.Interceptador<IStructureOperationGate>.Envolver(sp.GetRequiredService<IStructureOperationGate>());
            controle.Antes("GetAsync", () => MudarEstruturaAsync(a, IaBimeta.Tenancy.Domain.StructureKind.BusinessUnit, unidade, false));
            var executor = ExecutorComGate(sp, porta);
            return executor.ExecuteAsync(new CapabilityInvocation("preco.consultar", parametros, CapabilityCaller.Workflow, null, r.SessionId, "corr-antes", a.C.OrganizacaoId, unidade, setor));
        });

        Assert.Equal("structure-inactive", resultado.Error?.Code);
        Assert.Empty(banco.Erp.De(host)); // nada foi admitido nem chamado
    }

    // ------------------------------------------------------------ ativações por unidade e abrangência estrutural (E06-01, segunda rodada)

    private static RequestContext ComVinculos(RequestContext origem, params StructureLink[] vinculos) =>
        new(origem.TenantId, "teste-vinculos", new ActorPrincipal(origem.Principal!.UserId, origem.Principal.SessionId, origem.Principal.Grants, null, vinculos));

    [Fact]
    public async Task Administrador_restrito_a_unidade_nao_consulta_altera_liga_nem_desliga_ativacao_de_outra_unidade_e_o_geral_pode()
    {
        var a = await CenarioAsync("fluxo-ativ-vinculo", Menu());
        var org = a.C.OrganizacaoId;
        var uA = await a.C.CriarUnidadeAsync(org, "Unidade A");
        var uB = await a.C.CriarUnidadeAsync(org, "Unidade B");
        var canal = await a.C.CriarCanalAsync([uA, uB], uA);
        var (ativacaoA, ativacaoB) = await a.C.ComoAsync(a.C.ContextoDeSistema, async sp =>
        {
            var db = sp.GetRequiredService<WorkflowsDbContext>();
            var agora = DateTimeOffset.UtcNow;
            var daA = FlowActivation.Create(a.Tenant.TenantId, org, uA, canal.Value, "atendimento", 0, 100, OnFailurePolicy.Agent, null, agora);
            var daB = FlowActivation.Create(a.Tenant.TenantId, org, uB, canal.Value, "atendimento", 1, 100, OnFailurePolicy.Agent, null, agora);
            db.Activations.AddRange(daA, daB);
            await db.SaveChangesAsync();
            return (daA.Id, daB.Id);
        });

        var geral = Admin(a);
        var restrito = ComVinculos(geral, new StructureLink(org, uA, null));
        Task<T> Como<T>(RequestContext contexto, Func<FlowOperationsService, Task<T>> acao) => a.C.ComoAsync(contexto, sp => acao(sp.GetRequiredService<FlowOperationsService>()));

        // Leitura: o restrito vê só a ativação da própria unidade; o geral vê as duas (a definição reutilizável do fluxo continua da organização).
        Assert.Equal(new[] { ativacaoA }, (await Como(restrito, s => s.ListActivationsAsync())).Where(v => v.Id == ativacaoA || v.Id == ativacaoB).Select(v => v.Id).ToArray());
        Assert.Contains(await Como(geral, s => s.ListActivationsAsync()), v => v.Id == ativacaoB);

        // Desligar e ligar a da outra unidade: negado; o estado continua como estava. A da própria unidade, controle positivo.
        await Assert.ThrowsAsync<AccessDeniedException>(() => Como(restrito, s => s.SetEnabledAsync(ativacaoB, false)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => Como(restrito, s => s.SetEnabledAsync(ativacaoB, true)));
        var intacta = (await Como(geral, s => s.ListActivationsAsync())).Single(v => v.Id == ativacaoB);
        Assert.False(intacta.Enabled);
        Assert.NotNull(await Como(restrito, s => s.SetEnabledAsync(ativacaoA, true)));
        Assert.True((await Como(geral, s => s.ListActivationsAsync())).Single(v => v.Id == ativacaoA).Enabled);

        // Alterar a da outra unidade, e MOVER a da própria para fora da abrangência: negados (a abrangência atual e a resultante).
        var pedidoBaseadoEmA = new FlowActivationRequest(org, uA, canal.Value, "atendimento", 0, 100, OnFailurePolicy.Agent, 1);
        await Assert.ThrowsAsync<AccessDeniedException>(() => Como(restrito, s => s.UpdateActivationAsync(ativacaoB, pedidoBaseadoEmA)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => Como(restrito, s => s.UpdateActivationAsync(ativacaoA, pedidoBaseadoEmA with { BusinessUnitId = uB })));
        await Assert.ThrowsAsync<AccessDeniedException>(() => Como(restrito, s => s.CreateActivationAsync(pedidoBaseadoEmA with { BusinessUnitId = uB })));

        // Controle positivo: o administrador geral liga e desliga a da outra unidade.
        Assert.NotNull(await Como(geral, s => s.SetEnabledAsync(ativacaoB, true)));
        Assert.True((await Como(geral, s => s.ListActivationsAsync())).Single(v => v.Id == ativacaoB).Enabled);
        Assert.NotNull(await Como(geral, s => s.SetEnabledAsync(ativacaoB, false)));
    }

    [Fact]
    public async Task Fluxos_recusados_pela_estrutura_nao_monopolizam_o_lote_e_o_fluxo_legitimo_de_outra_unidade_progride()
    {
        // R5-04: cinco instâncias ANTIGAS de uma unidade inativada (o tamanho do lote por tenant) e uma legítima, mais nova, de outra unidade. Antes da correção as cinco voltavam ao topo do lote em todo ciclo e a legítima nunca era reivindicada.
        var a = await CenarioAsync("fluxo-starv", Menu());
        var ua = await a.C.CriarUnidadeAsync(a.C.OrganizacaoId, "Unidade bloqueada");
        var sa = await a.C.CriarSetorAsync(ua, "Setor bloqueado");
        var ca = await a.C.CriarCanalAsync([ua], ua);
        var ub = await a.C.CriarUnidadeAsync(a.C.OrganizacaoId, "Unidade legitima");
        var sb = await a.C.CriarSetorAsync(ub, "Setor legitimo");
        var cb = await a.C.CriarCanalAsync([ub], ub);

        var bloqueadas = new List<Guid>();
        for (var i = 0; i < 5; i++)
        {
            var r = await EntrarNaEstruturaAsync(a, $"551199999060{i}", "oi", ua, sa, ca);
            bloqueadas.Add(r.SessionId);
            await a.RelayAsync(); // cada instância nasce em um instante, em ordem
            a.Avancar(TimeSpan.FromSeconds(1));
        }

        var legitima = await EntrarNaEstruturaAsync(a, "5511999990609", "oi", ub, sb, cb);
        await a.RelayAsync();
        Assert.Equal(6, (await InstanciasAsync(a)).Count);

        await MudarEstruturaAsync(a, IaBimeta.Tenancy.Domain.StructureKind.BusinessUnit, ua, false);
        await ProcessarAsync(a, 4);

        Assert.NotEmpty(await BotAsync(a, legitima.SessionId)); // a legítima PROGREDIU
        foreach (var sessao in bloqueadas)
        {
            Assert.Empty(await BotAsync(a, sessao)); // as bloqueadas nada enviaram
        }

        var agora = a.Relogio.GetUtcNow();
        var depois = await InstanciasAsync(a);
        Assert.All(depois.Where(i => bloqueadas.Contains(i.SessionId)), i =>
        {
            Assert.False(i.IsTerminal); // o histórico é preservado: nada é encerrado nem transferido pelo bloqueio
            Assert.True(i.NextRunAt > agora); // adiadas: não são mais "devidas" a cada ciclo
        });
    }}
