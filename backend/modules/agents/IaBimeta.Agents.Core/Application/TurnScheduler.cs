using IaBimeta.Agents.Domain;
using IaBimeta.Conversations.Contracts;
using IaBimeta.Conversations.Contracts.Queries;
using IaBimeta.SharedKernel;

namespace IaBimeta.Agents.Application;

/// <summary>
/// Aplica os eventos do Conversations à máquina do turno (T1, T2, T6, T8, T12): só GRAVA o <see cref="AiTurn"/> no banco do módulo. Nunca chama o modelo nem o ContactCenter, e do Conversations só LÊ (a entrada pendente efetiva, para o corte temporal), e
/// nada aqui espera o provedor: o handler do relay não pode segurar a entrega dos outros tenants (ADR 0017, seção G.1). Quem executa o turno é o executor do Worker. O tenant vem do contexto
/// confiável do escopo da entrega, nunca do payload. Toda operação é idempotente por estado (a idempotência por <c>EventId</c> é do inbox do módulo, na mesma transação).
/// </summary>
public sealed class TurnScheduler
{
    private readonly IAiTurnStore _store;
    private readonly IRequestContextAccessor _context;
    private readonly AgentsOptions _options;
    private readonly TimeProvider _clock;
    private readonly ITenantOperationGate? _gate;
    private readonly ITenantAiGate? _aiGate;
    private readonly IConversationQueries _conversations;
    private readonly IStructureOperationGate? _structureGate;

    /// <summary>Quantas mensagens recentes o Agents lê para achar a entrada pendente (o máximo da consulta de histórico). Se a pendente não estiver nelas, o estímulo original não é determinável e nenhum turno nasce.</summary>
    private const int PendingInboundWindow = 100;

    public TurnScheduler(IAiTurnStore store, IRequestContextAccessor context, AgentsOptions options, TimeProvider clock, IConversationQueries conversations, ITenantOperationGate? operationGate = null, ITenantAiGate? aiGate = null, IStructureOperationGate? structureGate = null)
    {
        _structureGate = structureGate;
        _conversations = conversations;
        _gate = operationGate;
        _aiGate = aiGate;
        _store = store;
        _context = context;
        _options = options;
        _clock = clock;
    }

    /// <summary>
    /// <c>InboundMessageRegisteredV1</c>. Sem turno aberto: T1 (cria o agendado). Agendado: T2 (recalcula o disparo). Pronto: nada (o snapshot do T4 já pega a mensagem, TRN-2). Em andamento: T6 (troca
    /// pelo sucessor, na mesma transação) se ainda cabe interromper, senão T12 (marca a entrada pendente: a resposta vai ser recusada e o sucessor cobre as pendentes).
    /// </summary>
    /// <param name="receivedAt">Quando o Conversations registrou a mensagem (relógio do servidor, GRP-2).</param>
    public async Task OnInboundMessageAsync(Guid sessionId, DateTimeOffset receivedAt, CancellationToken cancellationToken)
    {
        var tenant = _context.GetRequired().TenantId;
        var agora = _clock.GetUtcNow();
        var recebida = receivedAt > agora ? agora : receivedAt;

        // Empresa suspensa: a mensagem do cliente já está preservada no Conversations; nenhum turno de IA nasce (e a reativação não a reprocessa: ela é anterior à reativação). P1-03: e o estímulo ANTERIOR à última
        // reativação (a entrega atrasada de um evento da suspensão) também não abre turno. Etapa 05: o mesmo vale para a última reativação da IA (DESATIVADA, a mensagem ainda abre o turno, que o executor
        // encaminha ao atendente sem chamar o modelo). Só uma mensagem NOVA, recebida depois do corte, aciona a IA.
        if (await IsBlockedByCutoffAsync(tenant, receivedAt, cancellationToken) || await IsBlockedByStructureAsync(tenant, sessionId, receivedAt, cancellationToken))
        {
            return;
        }

        var aberto = await _store.FindOpenBySessionAsync(sessionId, cancellationToken);
        if (aberto is null)
        {
            _store.Add(AiTurn.Schedule(tenant, sessionId, recebida, recebida, _options, agora));
        }
        else
        {
            switch (aberto.State)
            {
                case AiTurnState.Scheduled:
                    aberto.Extend(recebida, _options, agora);
                    break;

                case AiTurnState.Running:
                    if (aberto.HandoffReason is null && aberto.SupersedeCount < _options.MaxSupersedesPerBurst)
                    {
                        _store.Add(aberto.Supersede(recebida, _options, agora));
                    }
                    else
                    {
                        aberto.MarkInputPending(agora);
                    }

                    break;
            }
        }

        await _store.SaveAsync(cancellationToken);
    }

    /// <summary><c>HandlingModeChangedV1</c> com a IA de volta ao comando (CON-7): se há pendentes, o turno dispara já. Sem pendentes o executor descobre no snapshot e encerra sem resposta.</summary>
    public async Task OnReturnedToAiAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var tenant = _context.GetRequired().TenantId;
        var agora = _clock.GetUtcNow();
        var aberto = await _store.FindOpenBySessionAsync(sessionId, cancellationToken);
        if (aberto is null)
        {
            // P1-01 remanescente: a devolução ao agente NÃO é um estímulo novo. O turno nasce só se há entrada pendente EFETIVA do cliente e ela é elegível (recebida depois dos cortes), e carrega o instante ORIGINAL
            // dela (ReceivedAt persistido), nunca o da devolução. Sem pendente elegível (ou sem como determinar), nenhum turno de IA: a mensagem fica preservada para o atendimento humano.
            var pendente = await FindPendingInboundAsync(sessionId, cancellationToken);
            if (pendente is not { } recebida || await IsBlockedByCutoffAsync(tenant, recebida, cancellationToken) || await IsBlockedByStructureAsync(tenant, sessionId, recebida, cancellationToken))
            {
                return;
            }

            var recebidaLimitada = recebida < agora ? recebida : agora;
            _store.Add(AiTurn.Schedule(tenant, sessionId, recebidaLimitada, recebidaLimitada, _options, agora, immediate: true));
        }
        else if (!aberto.Wake(agora))
        {
            return;
        }

        await _store.SaveAsync(cancellationToken);
    }

    /// <summary>
    /// T8: o responsável deixou de ser a IA, ou a sessão acabou. O turno aberto é cancelado, qualquer que seja o estado. Se ele estava em andamento, o executor perde a corrida ao gravar o fim, e a
    /// resposta em voo é recusada pelo Conversations (<c>TurnNotActive</c>, <c>StaleState</c>, <c>NotAiResponder</c>): nenhuma resposta sai depois de o humano assumir.
    /// </summary>
    public async Task OnLeftAiControlAsync(Guid sessionId, string reason, CancellationToken cancellationToken)
    {
        var aberto = await _store.FindOpenBySessionAsync(sessionId, cancellationToken);
        if (aberto is null)
        {
            return;
        }

        aberto.Cancel(_clock.GetUtcNow(), reason);
        await _store.SaveAsync(cancellationToken);
    }

    /// <summary><c>MessageContentReadyV1</c> e <c>MessageContentFailedV1</c>: o turno que espera conteúdo pendente fica devido já, para reavaliar o grupo sem esperar o recuo.</summary>
    public async Task OnContentChangedAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var aberto = await _store.FindOpenBySessionAsync(sessionId, cancellationToken);
        if (aberto is null || !aberto.Wake(_clock.GetUtcNow()))
        {
            return;
        }

        await _store.SaveAsync(cancellationToken);
    }

    /// <summary>
    /// <c>SessionTransferredV1</c> e <c>ConversationLocaleChangedV1</c>: o estado em que o turno foi montado mudou (unidade, idioma). O turno em andamento é trocado por um sucessor que dispara já (a
    /// resposta em voo seria recusada por <c>StaleState</c>); o agendado ou pronto lê o estado novo no snapshot. Não é rajada do cliente: não conta como interrupção.
    /// </summary>
    public async Task OnSessionStateChangedAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var aberto = await _store.FindOpenBySessionAsync(sessionId, cancellationToken);
        if (aberto is not { State: AiTurnState.Running, HandoffReason: null })
        {
            return;
        }

        var agora = _clock.GetUtcNow();
        _store.Add(aberto.Supersede(agora, _options, agora, countsAsInterruption: false, immediate: true));
        await _store.SaveAsync(cancellationToken);
    }

    /// <summary>
    /// O reconciliador (CON-15): a sessão tem a IA no comando e mensagens pendentes, mas nenhum turno aberto (evento perdido ou morto). Cria o turno devido já. Devolve se criou. Idempotente: com turno
    /// aberto, não faz nada. O estímulo é a ENTRADA PENDENTE EFETIVA do cliente (sequência acima do <c>AnsweredThroughSeq</c> da sessão), com o <c>ReceivedAt</c> persistido dela: nunca o último movimento da
    /// sessão (<c>LastMessageAt</c>, que as saídas também atualizam), nem o horário da reconciliação. Sem entrada pendente elegível (anterior ao corte da suspensão ou da última reativação da IA) ou sem como
    /// determiná-la, nenhum turno de IA nasce (a mensagem fica preservada para o atendimento humano).
    /// </summary>
    public async Task<bool> EnsureTurnForPendingAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var tenant = _context.GetRequired().TenantId;
        var aberto = await _store.FindOpenBySessionAsync(sessionId, cancellationToken);
        if (aberto is not null)
        {
            return false;
        }

        var pendente = await FindPendingInboundAsync(sessionId, cancellationToken);
        // E06-07: a estrutura da sessão também decide AQUI, antes de criar o turno: estrutura inativa, ou entrada anterior à última reativação dela, não gera turno algum (nem um turno que o executor cancelaria em seguida e o
        // reconciliador recriaria a cada ciclo). A mensagem NÃO é marcada como respondida: fica preservada para o atendimento humano e só uma mensagem NOVA aciona a IA.
        if (pendente is not { } recebida || await IsBlockedByCutoffAsync(tenant, recebida, cancellationToken) || await IsBlockedByStructureAsync(tenant, sessionId, recebida, cancellationToken))
        {
            return false;
        }

        var agora = _clock.GetUtcNow();
        var referencia = recebida < agora ? recebida : agora;
        _store.Add(AiTurn.Schedule(tenant, sessionId, referencia, referencia, _options, agora, immediate: true));
        await _store.SaveAsync(cancellationToken);
        return true;
    }

    /// <summary>
    /// O <c>ReceivedAt</c> persistido da entrada do cliente que efetivamente está pendente na sessão: a mais recente (maior sequência de entrada) cuja sequência está acima do <c>AnsweredThroughSeq</c>. Nulo se a
    /// sessão não está com a IA no comando, se nada está pendente, ou se a pendente não aparece nas mensagens recentes (não determinável: nunca se usa o horário atual no lugar). Só lê, pelo contrato do Conversations.
    /// </summary>
    private async Task<DateTimeOffset?> FindPendingInboundAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var sessao = await _conversations.GetSessionAsync(sessionId, cancellationToken);
        if (sessao is null || sessao.HandlingMode != HandlingMode.AiAutonomous || sessao.LastInboundSeq <= sessao.AnsweredThroughSeq)
        {
            return null;
        }

        var recentes = await _conversations.GetHistoryAsync(new GetHistoryQuery(sessionId, PendingInboundWindow, null, HistoryOrder.NewestFirst), cancellationToken);
        var pendente = recentes?.Items
            .Where(m => m.Direction == MessageDirection.Inbound && !m.ReceivedWhileStructureBlocked && m.InboundSeq is { } seq && seq > sessao.AnsweredThroughSeq) // R5-03: a mensagem registrada com o contexto bloqueado nunca é a pendente efetiva
            .MaxBy(m => m.InboundSeq);
        return pendente?.ReceivedAt;
    }

    /// <summary>
    /// A estrutura da sessão (organização, unidade, setor) bloqueia o estímulo? Inativa/bloqueada: sim. Ativa: só se o estímulo é anterior à última reativação dela (pertence ao período do bloqueio). Falha fechada: sessão
    /// não encontrada ou porta indisponível bloqueiam. Sem a porta (módulo isolado), não bloqueia.
    /// </summary>
    private async Task<bool> IsBlockedByStructureAsync(TenantId tenant, Guid sessionId, DateTimeOffset receivedAt, CancellationToken cancellationToken)
    {
        if (_structureGate is null)
        {
            return false;
        }

        var sessao = await _conversations.GetSessionAsync(sessionId, cancellationToken);
        if (sessao is null)
        {
            return true;
        }

        var estado = await _structureGate.GetAsync(tenant, sessao.OrganizationId, sessao.BusinessUnitId, sessao.DepartmentId, cancellationToken);
        return !estado.IsOperational || (estado.OperationalSince is { } corte && receivedAt < corte);
    }

    /// <summary>
    /// O corte temporal, num lugar só: o estímulo é bloqueado se a empresa está suspensa, ou se é anterior à última reativação da empresa ou da IA (a IA DESATIVADA não bloqueia aqui: o turno nasce e o executor
    /// encaminha ao atendente, sem modelo). A suspensão prevalece.
    /// </summary>
    private async Task<bool> IsBlockedByCutoffAsync(TenantId tenant, DateTimeOffset receivedAt, CancellationToken cancellationToken)
    {
        if (_gate is not null)
        {
            var estado = await _gate.GetAsync(tenant, cancellationToken);
            if (!estado.IsOperational || (estado.OperationalSince is { } corte && receivedAt < corte))
            {
                return true;
            }
        }

        if (_aiGate is not null)
        {
            var ia = await _aiGate.GetAsync(tenant, cancellationToken);
            if (ia.IsEnabled && ia.EnabledSince is { } corteDaIa && receivedAt < corteDaIa)
            {
                return true;
            }
        }

        return false;
    }
}
