using IaBimeta.Audit.Contracts;
using IaBimeta.Audit.Contracts.Commands;
using IaBimeta.Conversations.Contracts;
using IaBimeta.Conversations.Contracts.Commands;
using IaBimeta.Conversations.Contracts.Events;
using IaBimeta.Conversations.Domain;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Contracts.Queries;

namespace IaBimeta.Conversations.Application;

/// <summary>
/// Estado de atendimento e recuperação de falha de envio. Quem decide se e para quem transferir é o ContactCenter; aqui o
/// Conversations só impõe a máquina de estados e a <c>StateVersion</c>. Contexto de sistema (o ContactCenter em processo)
/// passa; usuário autenticado precisa da permissão sobre a organização da sessão, e sem leitura a sessão responde como
/// inexistente (TEN-2).
/// </summary>
public sealed class HandlingService : IHandlingCommands
{
    private readonly IConversationStore _store;
    private readonly IRequestContextAccessor _context;
    private readonly TimeProvider _clock;
    private readonly IAuditWriter _audit;
    private readonly IBusinessUnitDirectory _units;
    private readonly IDepartmentDirectory _departments;
    private readonly IChannelUnitAuthorization _channelUnits;
    private readonly OutboundAttachmentWriter _outboundFiles;
    private readonly IStructureOperationGate? _structureGate;

    public HandlingService(
        IConversationStore store,
        IRequestContextAccessor context,
        TimeProvider clock,
        IAuditWriter audit,
        IBusinessUnitDirectory units,
        IDepartmentDirectory departments,
        IChannelUnitAuthorization channelUnits,
        OutboundAttachmentWriter outboundFiles,
        IStructureOperationGate? structureGate = null)
    {
        _store = store;
        _context = context;
        _clock = clock;
        _audit = audit;
        _units = units;
        _departments = departments;
        _channelUnits = channelUnits;
        _outboundFiles = outboundFiles;
        _structureGate = structureGate;
    }

    public async Task<TransitionResult> TransitionHandlingModeAsync(TransitionHandlingModeCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var contexto = _context.GetRequired();
        ConversationLimits.ValidateReason(command.Reason);
        if (command.TransitionId == Guid.Empty)
        {
            throw new ConversationsValidationException("A transição precisa de um identificador (chave de idempotência).");
        }

        await using var trabalho = await _store.BeginAsync(cancellationToken);
        var sessao = await trabalho.LockSessionAsync(command.SessionId, cancellationToken);
        if (sessao is null || !contexto.IsAllowed(Permission.ConversationRead, sessao.OrganizationId, sessao.BusinessUnitId, sessao.DepartmentId))
        {
            return new TransitionResult(TransitionOutcome.SessionNotFound, null);
        }

        contexto.Require(Permission.ConversationManage, sessao.OrganizationId, sessao.BusinessUnitId, sessao.DepartmentId);

        // A cerca de quem executa vale ANTES de qualquer outra regra, dentro da trava da sessão: quem perdeu a exclusividade (outro
        // executor, com token maior, assumiu) não aplica nem repete nada, mesmo lendo o estado atual da sessão.
        if (command.FenceToken is { } cerca && (cerca <= 0 || sessao.IsFencedOut(cerca)))
        {
            return new TransitionResult(TransitionOutcome.FencedOut, sessao.StateVersion);
        }

        // Idempotência por TransitionId: repetir uma transição já tratada (aplicada, ou avaliada sem mudar nada) devolve o mesmo
        // resultado, sem mudar nada.
        var anterior = await trabalho.FindTransitionAsync(sessao.Id, command.TransitionId, cancellationToken);
        if (anterior is not null)
        {
            return new TransitionResult(TransitionOutcome.AlreadyApplied, anterior.StateVersionAfter, anterior.MessageSeqAt, anterior.HandlingPeriodAfter);
        }

        // A autorização de quem comanda foi dada sobre um estado (responsável e período): ela só vale para alterar ESTE estado, conferido aqui,
        // na mesma trava e transação da gravação. Renovar a versão esperada não a renova: se o responsável já é outro, nada é gravado. Um
        // comando que já encontra a sessão no estado pedido não altera nada e dispensa a condição (a repetição de um comando já aplicado foi
        // reconhecida acima, antes dela).
        if (command.Precondition is { } condicao
            && sessao.IsOpen
            && !(sessao.HandlingMode == command.To && sessao.ResponderRef == command.ResponderRef)
            && !sessao.IsInHandlingState(condicao.Mode, condicao.ResponderRef, condicao.HandlingPeriod, condicao.PlacementEpoch))
        {
            return new TransitionResult(TransitionOutcome.HandlingChanged, sessao.StateVersion);
        }

        // R4-01: PONTO DE EFETIVAÇÃO de toda mudança de modo ou responsável (entrar na fila, assumir, atribuir, liberar, devolver à IA, transferir sem mudar de unidade). Depois da idempotência, da cerca e da condição, sob a trava da sessão: a trava
        // estrutural compartilhada e o gate (R4-02: abrangência incluída) DEPOIS dela, na mesma transação da gravação; a operação nova num contexto inativo ou fora da abrangência é recusada, e a que NASCEU antes da última reativação do contexto
        // (IntentStartedAt) nunca é efetivada automaticamente. Isenta: o comando que já encontra a sessão no estado pedido (reconhecimento do efeito já efetivado) e a sessão encerrada.
        if (sessao.IsOpen
            && !(sessao.HandlingMode == command.To && sessao.ResponderRef == command.ResponderRef)
            && !await StructureAllowsAsync(trabalho, contexto, sessao, command.IntentStartedAt, cancellationToken))
        {
            return new TransitionResult(TransitionOutcome.StructureNotOperational, sessao.StateVersion);
        }

        var de = sessao.HandlingMode;
        var resultado = sessao.Transition(command.To, command.ResponderRef, command.ExpectedStateVersion);
        if (resultado != TransitionOutcome.Applied)
        {
            // A sessão JÁ estava no estado pedido (mesma versão esperada, mesmo modo e responsável): a operação não muda nada, mas o
            // identificador fica registrado, para que uma repetição tardia (de um executor atrasado) não seja reavaliada contra o estado
            // que a sessão tiver depois.
            if (resultado == TransitionOutcome.InvalidTransition && sessao.IsOpen && sessao.HandlingMode == command.To && sessao.ResponderRef == command.ResponderRef
                && command.ExpectedStateVersion == sessao.StateVersion)
            {
                // A fronteira fica DESCONHECIDA (nula), na primeira resposta e em toda repetição: quem mudou o estado antes foi outra
                // operação, em outro instante, e a sequência de agora não é a dessa mudança.
                AdvanceFence(sessao, command.FenceToken);
                trabalho.Add(HandlingTransition.Create(contexto.TenantId, sessao.Id, command.TransitionId, sessao.StateVersion, null, null, _clock.GetUtcNow()));
                await trabalho.CommitAsync(cancellationToken);
                return new TransitionResult(resultado, sessao.StateVersion);
            }

            return new TransitionResult(resultado, sessao.StateVersion);
        }

        var agora = _clock.GetUtcNow();
        AdvanceFence(sessao, command.FenceToken);
        trabalho.Add(HandlingTransition.Create(contexto.TenantId, sessao.Id, command.TransitionId, sessao.StateVersion, sessao.LastMessageSeq, sessao.HandlingPeriod, agora));
        await trabalho.CommitAsync(
            new[]
            {
                ConversationEventFactory.Create(
                    contexto.TenantId,
                    sessao.Id,
                    ConversationEventTypes.HandlingModeChanged,
                    new HandlingModeChangedV1(
                        sessao.Id, de, sessao.HandlingMode, sessao.ResponderRef, sessao.StateVersion, command.TransitionId, sessao.LastMessageSeq,
                        sessao.HandlingPeriod, sessao.PlacementEpoch),
                    agora),
            },
            cancellationToken);
        return new TransitionResult(TransitionOutcome.Applied, sessao.StateVersion, sessao.LastMessageSeq, sessao.HandlingPeriod);
    }

    /// <summary>
    /// R4-01: a decisão estrutural de uma operação NOVA de atendimento sobre a sessão travada. Toma a trava estrutural compartilhada (a desativação a toma em modo exclusivo) e lê o gate DEPOIS dela, na mesma transação da gravação: sem janela entre
    /// a leitura e o commit. Falso se o contexto (organização, unidade, setor, abrangência) não opera, ou se a operação nasceu antes do corte de operação do contexto (<paramref name="intentStartedAt"/> &lt; <c>OperationalSince</c>). Sem gate
    /// (módulo isolado), permite. A ordem de aquisição é a existente: sessão → estrutura.
    /// </summary>
    private async Task<bool> StructureAllowsAsync(IConversationUnitOfWork trabalho, RequestContext contexto, ServiceSession sessao, DateTimeOffset? intentStartedAt, CancellationToken cancellationToken)
    {
        if (_structureGate is null)
        {
            return true;
        }

        await trabalho.LockStructureSharedAsync(cancellationToken);
        var estado = await _structureGate.GetAsync(contexto.TenantId, sessao.OrganizationId, sessao.BusinessUnitId, sessao.DepartmentId, cancellationToken);
        return estado.IsOperational && !(intentStartedAt is { } nascida && estado.OperationalSince is { } corte && nascida < corte);
    }

    // A cerca só é guardada junto de uma gravação que será confirmada.
    private static void AdvanceFence(ServiceSession sessao, long? token)
    {
        if (token is { } cerca)
        {
            sessao.AdvanceFence(cerca);
        }
    }

    public async Task<FenceHandlingResult> FenceHandlingAsync(FenceHandlingCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var contexto = _context.GetRequired();
        if (command.FenceToken <= 0)
        {
            throw new ConversationsValidationException("A cerca do executor precisa de um token positivo.");
        }

        await using (var trabalho = await _store.BeginAsync(cancellationToken))
        {
            var sessao = await trabalho.LockSessionAsync(command.SessionId, cancellationToken);
            if (sessao is null || !contexto.IsAllowed(Permission.ConversationRead, sessao.OrganizationId, sessao.BusinessUnitId, sessao.DepartmentId))
            {
                return new FenceHandlingResult(FenceOutcome.SessionNotFound, null);
            }

            contexto.Require(Permission.ConversationManage, sessao.OrganizationId, sessao.BusinessUnitId, sessao.DepartmentId);

            if (!sessao.TryAdvanceFence(command.FenceToken))
            {
                return new FenceHandlingResult(FenceOutcome.FencedOut, null);
            }

            await trabalho.CommitAsync(cancellationToken);
        }

        // A cerca já vale (confirmada): o que um executor mais antigo conseguiu gravar veio antes dela, então esta leitura o inclui.
        var linha = await _store.FindSessionAsync(command.SessionId, cancellationToken);
        return linha is null ? new FenceHandlingResult(FenceOutcome.SessionNotFound, null) : new FenceHandlingResult(FenceOutcome.Fenced, linha.ToView());
    }

    public async Task<SetLocaleResult> SetConversationLocaleAsync(SetConversationLocaleCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var contexto = _context.GetRequired();
        if (command.Locale is null)
        {
            throw new ConversationsValidationException("O idioma da conversa é obrigatório.");
        }

        await using var trabalho = await _store.BeginAsync(cancellationToken);
        var sessao = await trabalho.LockSessionAsync(command.SessionId, cancellationToken);
        if (sessao is null || !contexto.IsAllowed(Permission.ConversationRead, sessao.OrganizationId, sessao.BusinessUnitId, sessao.DepartmentId))
        {
            return new SetLocaleResult(SetLocaleOutcome.SessionNotFound, null, null, null);
        }

        contexto.Require(Permission.ConversationManage, sessao.OrganizationId, sessao.BusinessUnitId, sessao.DepartmentId);

        var conversa = await trabalho.FindSessionConversationAsync(sessao, cancellationToken)
            ?? throw new InvalidOperationException("A sessão não tem conversa.");
        if (!sessao.IsOpen)
        {
            return new SetLocaleResult(SetLocaleOutcome.SessionClosed, sessao.StateVersion, conversa.EffectiveLocale, conversa.LocaleSource);
        }

        if (command.ExpectedStateVersion != sessao.StateVersion)
        {
            return new SetLocaleResult(SetLocaleOutcome.StaleState, sessao.StateVersion, conversa.EffectiveLocale, conversa.LocaleSource);
        }

        // Quem escolhe vem do contexto, nunca do comando: um usuário autenticado é o atendente; o contexto de sistema relata
        // a escolha do próprio cliente (por exemplo, o idioma pedido em um menu).
        var origem = contexto.IsSystem ? LocaleSource.CustomerChoice : LocaleSource.OperatorChoice;
        var de = conversa.EffectiveLocale;
        if (!conversa.ChangeLocale(command.Locale, origem))
        {
            return new SetLocaleResult(SetLocaleOutcome.Unchanged, sessao.StateVersion, conversa.EffectiveLocale, conversa.LocaleSource);
        }

        // O idioma entra no estado versionado: a resposta de um turno em andamento, escrita no idioma anterior, é recusada.
        sessao.AdvanceStateVersion();
        var agora = _clock.GetUtcNow();
        await trabalho.CommitAsync(
            new[]
            {
                ConversationEventFactory.Create(
                    contexto.TenantId,
                    sessao.Id,
                    ConversationEventTypes.ConversationLocaleChanged,
                    new ConversationLocaleChangedV1(sessao.Id, conversa.Id, de, conversa.EffectiveLocale, origem, sessao.StateVersion),
                    agora),
            },
            cancellationToken);

        if (contexto.Principal is not null)
        {
            await _audit.WriteAsync(new AuditEntry("conversations.locale.change", "session", sessao.Id.ToString(), AuditOutcome.Success), cancellationToken);
        }

        return new SetLocaleResult(SetLocaleOutcome.Applied, sessao.StateVersion, conversa.EffectiveLocale, conversa.LocaleSource);
    }

    public async Task<SetContactLocaleResult> SetContactPreferredLocaleAsync(SetContactPreferredLocaleCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var contexto = _context.GetRequired();

        // O contato é alcançado pela sessão, e a organização da sessão decide a permissão: não há acesso a contato por id.
        await using var trabalho = await _store.BeginAsync(cancellationToken);
        var sessao = await trabalho.LockSessionAsync(command.SessionId, cancellationToken);
        if (sessao is null || !contexto.IsAllowed(Permission.ConversationRead, sessao.OrganizationId, sessao.BusinessUnitId, sessao.DepartmentId))
        {
            return new SetContactLocaleResult(SetContactLocaleOutcome.SessionNotFound);
        }

        contexto.Require(Permission.ConversationManage, sessao.OrganizationId, sessao.BusinessUnitId, sessao.DepartmentId);

        var contato = await trabalho.FindContactAsync(sessao.ContactId, cancellationToken)
            ?? throw new InvalidOperationException("A sessão não tem contato.");
        if (!contato.SetPreferredLocale(command.PreferredLocale))
        {
            return new SetContactLocaleResult(SetContactLocaleOutcome.Unchanged);
        }

        await trabalho.CommitAsync(cancellationToken);
        if (contexto.Principal is not null)
        {
            await _audit.WriteAsync(new AuditEntry("conversations.contact.locale.set", "session", sessao.Id.ToString(), AuditOutcome.Success), cancellationToken);
        }

        return new SetContactLocaleResult(SetContactLocaleOutcome.Applied);
    }

    public async Task<TransferSessionResult> TransferSessionAsync(TransferSessionCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var contexto = _context.GetRequired();
        var motivo = ConversationLimits.ValidateReason(command.Reason);
        if (command.TransferId == Guid.Empty || command.TargetBusinessUnitId == Guid.Empty || command.TargetDepartmentId == Guid.Empty)
        {
            throw new ConversationsValidationException("O encaminhamento precisa de identificador (chave de idempotência) e de unidade de destino.");
        }

        await using var trabalho = await _store.BeginAsync(cancellationToken);
        var sessao = await trabalho.LockSessionAsync(command.SessionId, cancellationToken);
        if (sessao is null || !contexto.IsAllowed(Permission.ConversationRead, sessao.OrganizationId, sessao.BusinessUnitId, sessao.DepartmentId))
        {
            return new TransferSessionResult(TransferOutcome.SessionNotFound, null);
        }

        // Autorização explícita: encaminhar a conversa é gerir a conversa na organização dela.
        contexto.Require(Permission.ConversationManage, sessao.OrganizationId, sessao.BusinessUnitId, sessao.DepartmentId);

        // A cerca de quem executa vale antes de qualquer outra regra (ver TransitionHandlingModeAsync).
        if (command.FenceToken is { } cerca && (cerca <= 0 || sessao.IsFencedOut(cerca)))
        {
            return new TransferSessionResult(TransferOutcome.FencedOut, sessao.StateVersion);
        }

        // Idempotência por TransferId: repetir um encaminhamento já aplicado devolve o mesmo resultado, sem mudar nada. O que foi
        // avaliado e não mudou nada (a sessão já estava na unidade pedida) também fica registrado, junto das transições, e vale igual.
        var anterior = await trabalho.FindTransferAsync(sessao.Id, command.TransferId, cancellationToken);
        if (anterior is not null)
        {
            return new TransferSessionResult(TransferOutcome.AlreadyApplied, anterior.StateVersionAfter);
        }

        if (await trabalho.FindTransitionAsync(sessao.Id, command.TransferId, cancellationToken) is { } semMudanca)
        {
            return new TransferSessionResult(TransferOutcome.AlreadyApplied, semMudanca.StateVersionAfter);
        }

        if (!sessao.IsOpen)
        {
            return new TransferSessionResult(TransferOutcome.SessionClosed, sessao.StateVersion);
        }

        // A autorização foi dada sobre um responsável e um período: vale só para alterar esse estado (ver TransitionHandlingModeAsync). Quem já
        // encontra a sessão na unidade e no setor pedidos não altera nada e dispensa a condição.
        if (command.Precondition is { } condicao
            && !(sessao.BusinessUnitId == command.TargetBusinessUnitId && sessao.DepartmentId == command.TargetDepartmentId)
            && !sessao.IsInHandlingState(condicao.Mode, condicao.ResponderRef, condicao.HandlingPeriod, condicao.PlacementEpoch))
        {
            return new TransferSessionResult(TransferOutcome.HandlingChanged, sessao.StateVersion);
        }

        if (command.ExpectedStateVersion != sessao.StateVersion)
        {
            return new TransferSessionResult(TransferOutcome.StaleState, sessao.StateVersion);
        }

        // O destino é validado no tenant do contexto: a unidade precisa ser da organização da sessão (o encaminhamento
        // entre organizações exige revalidação própria e não é suportado aqui), e o setor, da unidade de destino.
        if (await _units.FindOrganizationIdAsync(command.TargetBusinessUnitId, cancellationToken) != sessao.OrganizationId
            || (command.TargetDepartmentId is { } setor
                && await _departments.FindBusinessUnitIdAsync(setor, cancellationToken) != command.TargetBusinessUnitId))
        {
            return new TransferSessionResult(TransferOutcome.TargetNotAllowed, sessao.StateVersion);
        }

        // Etapa 06 (E06-05, BL-39). PONTO DE LINEARIZAÇÃO da transferência: a trava estrutural do tenant em modo COMPARTILHADO, tomada AQUI (depois da trava da sessão, nesta ordem fixa) e mantida até o commit desta transação, e a leitura
        // do gate DEPOIS dela. A desativação de estrutura toma a mesma trava em modo exclusivo: se ela confirmou antes, esta leitura já vê o destino inativo e a transferência é recusada; se esta transferência tomou a trava primeiro, a
        // desativação espera o commit (a transferência foi admitida antes da desativação). Não há janela entre a leitura e o commit. Nada muda na sessão nem no histórico quando recusa. Falha fechada (estrutura inexistente ou incoerente).
        if (_structureGate is not null)
        {
            await trabalho.LockStructureSharedAsync(cancellationToken);

            // R5-01: a localização desta sessão só muda sob a trava de localização EXCLUSIVA (depois da estrutural compartilhada, ordem fixa): prioridade e vínculo manual, que a leem sob a mesma trava compartilhada, não veem localização
            // intermediária nem autorizam por uma que a transferência já mudou.
            await trabalho.LockSessionLocationExclusiveAsync(sessao.Id, cancellationToken);

            // R4-01: o contexto de ORIGEM também precisa operar (e a operação não pode ter nascido antes do último corte dele): transferir não é um modo de contornar a inativação (ou a perda de abrangência) de onde a conversa está.
            var origem = await _structureGate.GetAsync(contexto.TenantId, sessao.OrganizationId, sessao.BusinessUnitId, sessao.DepartmentId, cancellationToken);
            if (!origem.IsOperational || (command.IntentStartedAt is { } nascida && origem.OperationalSince is { } corteOrigem && nascida < corteOrigem))
            {
                return new TransferSessionResult(TransferOutcome.StructureNotOperational, sessao.StateVersion);
            }

            var destino =await _structureGate.GetAsync(contexto.TenantId, sessao.OrganizationId, command.TargetBusinessUnitId, command.TargetDepartmentId, cancellationToken);
            if (!destino.IsOperational)
            {
                return new TransferSessionResult(TransferOutcome.TargetNotAllowed, sessao.StateVersion);
            }

            // R5-02: o corte do DESTINO vale como o da origem. Uma intenção nascida antes da última reativação ou do último retorno da abrangência do destino pertence ao período em que o destino não atendia (mesmo que nenhum Worker tenha
            // observado o intervalo) e NÃO é efetivada: recusa sem tocar na localização, na fila ou no histórico. O reconhecimento de efeito já concluído (sessão já no destino, transferência já registrada) saiu mais acima, sem passar por aqui.
            if (command.IntentStartedAt is { } nascidaNoDestino && destino.OperationalSince is { } corteDestino && nascidaNoDestino < corteDestino)
            {
                return new TransferSessionResult(TransferOutcome.StructureNotOperational, sessao.StateVersion);
            }
        }

        // A lista de unidades autorizadas do número é do Channels e vale também aqui, nas transferências posteriores ao roteamento
        // inicial: consultada a cada pedido (sem cópia que fique velha) e com falha fechada. Não se escolhe outra unidade no lugar.
        if (!await _channelUnits.IsBusinessUnitAuthorizedAsync(sessao.ChannelInstanceId, command.TargetBusinessUnitId, cancellationToken))
        {
            return new TransferSessionResult(TransferOutcome.TargetNotAuthorizedForChannel, sessao.StateVersion);
        }

        var deUnidade = sessao.BusinessUnitId;
        var deSetor = sessao.DepartmentId;
        var deGeracao = sessao.PlacementEpoch; // capturada ANTES de a colocação mudar: a geração da qual a sessão sai
        if (!sessao.TransferTo(command.TargetBusinessUnitId, command.TargetDepartmentId))
        {
            // Nada mudou e nenhum rastro de encaminhamento é criado, mas o identificador fica registrado (e a cerca, confirmada).
            AdvanceFence(sessao, command.FenceToken);
            trabalho.Add(HandlingTransition.Create(contexto.TenantId, sessao.Id, command.TransferId, sessao.StateVersion, null, null, _clock.GetUtcNow()));
            await trabalho.CommitAsync(cancellationToken);
            return new TransferSessionResult(TransferOutcome.Unchanged, sessao.StateVersion);
        }

        var agora = _clock.GetUtcNow();
        AdvanceFence(sessao, command.FenceToken);
        trabalho.Add(SessionTransfer.Create(
            contexto.TenantId, sessao.Id, command.TransferId, deUnidade, deSetor,
            command.TargetBusinessUnitId, command.TargetDepartmentId, contexto.Principal?.UserId, motivo, sessao.StateVersion, agora));
        await trabalho.CommitAsync(
            new[]
            {
                ConversationEventFactory.Create(
                    contexto.TenantId,
                    sessao.Id,
                    ConversationEventTypes.SessionTransferred,
                    new SessionTransferredV1(
                        sessao.Id, command.TransferId, deUnidade, deSetor, command.TargetBusinessUnitId, command.TargetDepartmentId, sessao.StateVersion, sessao.LastMessageSeq,
                        deGeracao, sessao.PlacementEpoch),
                    agora),
            },
            cancellationToken);

        // Rastreabilidade: além da linha do encaminhamento, a trilha de auditoria registra quem (ou qual contexto) o fez.
        await _audit.WriteAsync(new AuditEntry("conversations.session.transfer", "session", sessao.Id.ToString(), AuditOutcome.Success), cancellationToken);
        return new TransferSessionResult(TransferOutcome.Applied, sessao.StateVersion);
    }

    public async Task<CloseSessionResult> CloseSessionAsync(CloseSessionCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var contexto = _context.GetRequired();
        var motivo = ConversationLimits.ValidateReason(command.Reason);

        await using var trabalho = await _store.BeginAsync(cancellationToken);
        var sessao = await trabalho.LockSessionAsync(command.SessionId, cancellationToken);
        if (sessao is null || !contexto.IsAllowed(Permission.ConversationRead, sessao.OrganizationId, sessao.BusinessUnitId, sessao.DepartmentId))
        {
            return new CloseSessionResult(false, false, null);
        }

        contexto.Require(Permission.ConversationManage, sessao.OrganizationId, sessao.BusinessUnitId, sessao.DepartmentId);

        var agora = _clock.GetUtcNow();
        if (!sessao.Close(agora))
        {
            return new CloseSessionResult(true, false, sessao.StateVersion);
        }

        await trabalho.CommitAsync(
            new[]
            {
                ConversationEventFactory.Create(
                    contexto.TenantId, sessao.Id, ConversationEventTypes.SessionClosed, new SessionClosedV1(sessao.Id, motivo, sessao.LastMessageSeq), agora),
            },
            cancellationToken);
        return new CloseSessionResult(true, true, sessao.StateVersion);
    }

    public async Task<RegisterHumanReplyResult> RegisterHumanReplyAsync(RegisterHumanReplyCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var contexto = _context.GetRequired();
        contexto.Require(Permission.SystemOperation);

        // A forma do pedido antes de qualquer acesso ao armazenamento. Destinatários (DP-05) e a citação ainda não existem: a citação é recusada, nunca ignorada. O bloco de canal (por exemplo, o
        // modelo de mensagem aprovado) segue as mesmas regras de forma da mensagem do cliente. O arquivo (ADR 0031) tem a forma própria: sem texto (a legenda vai nele) e sem bloco de canal.
        var conteudo = command.Content;
        if (conteudo is null
            || !IsValidChannelData(conteudo.ChannelData)
            || conteudo.InReplyToMessageId is not null
            || command.OperationId == Guid.Empty
            || command.AuthorUserId == Guid.Empty
            || command.Precondition is null)
        {
            return new RegisterHumanReplyResult(RegisterHumanReplyOutcome.ContentRejected);
        }

        OutboundAttachmentVerdict? veredito = null;
        if (conteudo.Attachment is { } arquivo)
        {
            if (arquivo.Content is null || !string.IsNullOrWhiteSpace(conteudo.Text) || conteudo.ChannelData is not null)
            {
                return new RegisterHumanReplyResult(RegisterHumanReplyOutcome.ContentRejected, RejectionCode: "invalid-shape");
            }

            // R4-06: VERIFICAÇÃO PRÉVIA (sem trava, só para não gastar a inspeção): contexto estrutural já inativo ou sem abrangência recusa ANTES de o conteúdo chegar ao verificador (ClamAV). A verificação FINAL e vinculante continua sendo a da
            // transação, sob a trava estrutural compartilhada, depois da triagem (a inativação durante a inspeção é recusada ali). A trava NÃO é mantida durante a inspeção, que pode demorar.
            if (_structureGate is not null && await _store.FindSessionAsync(command.SessionId, cancellationToken) is { } previa
                && !(await _structureGate.GetAsync(contexto.TenantId, previa.Session.OrganizationId, previa.Session.BusinessUnitId, previa.Session.DepartmentId, cancellationToken)).IsOperational)
            {
                return new RegisterHumanReplyResult(RegisterHumanReplyOutcome.StructureNotOperational);
            }

            // O tipo real, o tamanho, o nome, a legenda e a varredura, ANTES de abrir a transação e de guardar qualquer coisa: o arquivo que não passa nunca chega ao armazenamento.
            veredito = await _outboundFiles.ScreenAsync(arquivo, cancellationToken);
            if (!veredito.Accepted)
            {
                return new RegisterHumanReplyResult(RegisterHumanReplyOutcome.ContentRejected, RejectionCode: veredito.FailureCode);
            }
        }
        else if (string.IsNullOrWhiteSpace(conteudo.Text) || conteudo.Text.Length > ConversationLimits.TextMaxLength)
        {
            return new RegisterHumanReplyResult(RegisterHumanReplyOutcome.ContentRejected);
        }

        await using var trabalho = await _store.BeginAsync(cancellationToken);
        var sessao = await trabalho.LockSessionAsync(command.SessionId, cancellationToken);
        if (sessao is null)
        {
            return new RegisterHumanReplyResult(RegisterHumanReplyOutcome.SessionNotFound);
        }

        // 1. Idempotência ANTES das condições: o mesmo OperationId com o mesmo efeito devolve o resultado original; com outro efeito é recusado sem expor o original.
        var existente = await trabalho.FindResendByRequestAsync(command.OperationId, cancellationToken);
        if (existente is not null)
        {
            var mesmoEfeito = existente.SessionId == sessao.Id && existente.Author == MessageAuthor.Human && existente.AuthorRef == command.AuthorUserId
                && (existente.Text ?? string.Empty) == (conteudo.Text ?? string.Empty)
                && SameChannelData(existente.ChannelData, conteudo.ChannelData)
                && await SameAttachmentAsync(trabalho, existente, veredito, cancellationToken);
            return mesmoEfeito
                ? new RegisterHumanReplyResult(
                    RegisterHumanReplyOutcome.AlreadyApplied, existente.Id, existente.MessageSeq, sessao.StateVersion, existente.CreatedAt,
                    command.FenceToken > 0 && sessao.IsFencedOut(command.FenceToken) ? FenceObservation.Overtaken : FenceObservation.Current, existente.DeliveryState)
                : new RegisterHumanReplyResult(RegisterHumanReplyOutcome.OperationIdReused);
        }

        if (!sessao.IsOpen)
        {
            return new RegisterHumanReplyResult(RegisterHumanReplyOutcome.SessionClosed);
        }

        // 2. Cerca do executor, pré-condição de atendimento (modo, período, colocação e responsável) e versão do estado, tudo com a linha travada.
        if (command.FenceToken < 0 || (command.FenceToken > 0 && sessao.IsFencedOut(command.FenceToken)))
        {
            return new RegisterHumanReplyResult(RegisterHumanReplyOutcome.FencedOut);
        }

        var base_ = command.Precondition;
        var responsavelConfere = base_.ResponderMatch == ResponderMatch.Any || sessao.ResponderRef == base_.ResponderRef;
        if (base_.Mode != HandlingMode.HumanAssisted
            || sessao.HandlingMode != HandlingMode.HumanAssisted
            || sessao.HandlingPeriod != base_.HandlingPeriod
            || sessao.PlacementEpoch != base_.PlacementEpoch
            || !responsavelConfere)
        {
            return new RegisterHumanReplyResult(RegisterHumanReplyOutcome.HandlingChanged);
        }

        if (sessao.StateVersion != command.ExpectedStateVersion)
        {
            return new RegisterHumanReplyResult(RegisterHumanReplyOutcome.StaleState);
        }

        // DE-E06-020. PONTO DE LINEARIZAÇÃO da resposta oficial do atendente (mesmo padrão da transferência): a trava estrutural do tenant em modo COMPARTILHADO, tomada AQUI (depois da trava da sessão, nesta ordem fixa) e mantida até o
        // commit, e o gate lido DEPOIS dela. A desativação toma a mesma trava em modo exclusivo: se ela confirmou antes, a leitura vê o contexto inativo e nada é gravado (nem a mensagem, nem a solicitação de envio); se a resposta
        // tomou a trava primeiro, a desativação espera o commit (a resposta foi admitida antes). Sem janela entre a leitura e o commit. Falha fechada. Mensagens do cliente e histórico não são tocados.
        if (_structureGate is not null)
        {
            await trabalho.LockStructureSharedAsync(cancellationToken);
            var estado = await _structureGate.GetAsync(contexto.TenantId, sessao.OrganizationId, sessao.BusinessUnitId, sessao.DepartmentId, cancellationToken);
            if (!estado.IsOperational)
            {
                return new RegisterHumanReplyResult(RegisterHumanReplyOutcome.StructureNotOperational);
            }
        }

        var conversa = await trabalho.FindSessionConversationAsync(sessao, cancellationToken);
        if (conversa is null)
        {
            return new RegisterHumanReplyResult(RegisterHumanReplyOutcome.ContentRejected);
        }

        // 3. Commit atômico: a mensagem de saída e o evento de envio juntos (o evento existe se, e somente se, a mensagem existe). O OperationId é também a chave de idempotência do efeito externo.
        var agora = _clock.GetUtcNow();
        var sequencia = sessao.NextOutboundSeq(agora);
        var mensagem = Message.CreateHumanReply(
            contexto.TenantId, sessao.Id, conversa.Id, conversa.ChannelInstanceId, sequencia, command.AuthorUserId, command.OperationId, veredito is null ? conteudo.Text : null, agora, conversa.EffectiveLocale,
            conteudo.ChannelData, veredito?.Kind ?? MessageKind.Text);
        sessao.AdvanceFence(command.FenceToken);
        trabalho.Add(mensagem);

        // O arquivo (ADR 0031): o objeto é guardado AGORA (todas as condições já valeram, com a sessão travada) e a linha do arquivo entra na MESMA transação da mensagem e do evento de envio. Se a transação
        // não se completa, o objeto é descartado; se o processo cair no meio, a limpeza de objetos órfãos o recolhe.
        string? chave = null;
        if (veredito is not null)
        {
            // A cota da empresa (ADR 0032), sob a trava dela e ANTES de gravar o objeto: o arquivo que não cabe é recusado sem deixar nada.
            if (!_outboundFiles.FitsInQuota(await trabalho.LockAttachmentQuotaAsync(cancellationToken), conteudo.Attachment!.Content.Length))
            {
                return new RegisterHumanReplyResult(RegisterHumanReplyOutcome.ContentRejected, RejectionCode: "quota-exceeded");
            }

            var arquivoId = Guid.CreateVersion7();
            chave = await _outboundFiles.StoreAsync(contexto.TenantId, arquivoId, conteudo.Attachment.Content, cancellationToken);
            trabalho.Add(MessageAttachment.CreateOutbound(
                contexto.TenantId, arquivoId, mensagem.Id, sessao.Id, veredito, conteudo.Attachment.Content.Length, chave, agora, veredito.ScanClean ? AttachmentScanStatus.Clean : AttachmentScanStatus.NotScanned));
        }

        try
        {
            await trabalho.CommitAsync(
                new[]
                {
                    ConversationEventFactory.Create(
                        contexto.TenantId,
                        sessao.Id,
                        ConversationEventTypes.OutboundMessageRequested,
                        new OutboundMessageRequestedV1(sessao.Id, conversa.Id, mensagem.Id, command.OperationId, null, mensagem.ChannelInstanceId),
                        agora),
                },
                cancellationToken);
        }
        catch
        {
            if (chave is not null)
            {
                await _outboundFiles.DiscardAsync(contexto.TenantId, chave);
            }

            throw;
        }

        // A trilha registra QUEM respondeu e a qual sessão: nunca o texto (dado do cliente e do atendimento).
        await _audit.WriteAsync(new AuditEntry("conversations.message.human-reply", "message", mensagem.Id.ToString(), AuditOutcome.Success), cancellationToken);
        return new RegisterHumanReplyResult(
            RegisterHumanReplyOutcome.Applied, mensagem.Id, mensagem.MessageSeq, sessao.StateVersion, agora, FenceObservation.Current);
    }

    /// <summary>
    /// O mesmo arquivo na repetição do pedido: a mensagem existente é do mesmo tipo e, se é de arquivo, o arquivo tem o mesmo conteúdo (resumo), tipo, nome e legenda. O arquivo cujo prazo de guarda venceu já não tem
    /// resumo nem tipo: o nome e a legenda bastam para reconhecer a repetição.
    /// </summary>
    private static async Task<bool> SameAttachmentAsync(IConversationUnitOfWork trabalho, Message existente, OutboundAttachmentVerdict? veredito, CancellationToken cancellationToken)
    {
        if (existente.Kind != (veredito?.Kind ?? MessageKind.Text))
        {
            return false;
        }

        if (veredito is null)
        {
            return true;
        }

        var anexo = await trabalho.FindAttachmentForUpdateAsync(existente.Id, cancellationToken);
        return anexo is { Direction: MessageDirection.Outbound }
            && (anexo.Sha256 is null || anexo.Sha256 == veredito.Sha256)
            && (anexo.MimeType is null || anexo.MimeType == veredito.MimeType)
            && anexo.FileName == veredito.FileName
            && anexo.Caption == veredito.Caption;
    }

    /// <summary>Sem bloco, vale; com bloco, só se ele cabe nos limites estruturais do Conversations.</summary>
    private static bool IsValidChannelData(ChannelData? dados)
    {
        if (dados is null)
        {
            return true;
        }

        try
        {
            ConversationLimits.ValidateChannelData(dados);
            return true;
        }
        catch (ConversationsValidationException)
        {
            return false;
        }
    }

    /// <summary>O mesmo bloco (versão e pares, na comparação ordinal), ou os dois ausentes.</summary>
    private static bool SameChannelData(ChannelData? a, ChannelData? b)
    {
        if (a is null || b is null)
        {
            return a is null && b is null;
        }

        return a.Version == b.Version
            && a.Values.Count == b.Values.Count
            && a.Values.All(par => b.Values.TryGetValue(par.Key, out var outro) && string.Equals(par.Value, outro, StringComparison.Ordinal));
    }

    public async Task<CloseSessionDelegatedResult> CloseSessionDelegatedAsync(CloseSessionDelegatedCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var contexto = _context.GetRequired();
        contexto.Require(Permission.SystemOperation);
        var motivo = ConversationLimits.ValidateReason(command.ReasonCode);

        await using var trabalho = await _store.BeginAsync(cancellationToken);
        var sessao = await trabalho.LockSessionAsync(command.SessionId, cancellationToken);
        if (sessao is null)
        {
            return new CloseSessionDelegatedResult(CloseSessionDelegatedOutcome.SessionNotFound);
        }

        // Já encerrada (por esta mesma operação repetida, ou por outra via): converge, sem evento novo. Avaliado ANTES das condições, que já não valem para uma sessão fechada.
        if (!sessao.IsOpen)
        {
            return new CloseSessionDelegatedResult(CloseSessionDelegatedOutcome.AlreadyClosed, LastMessageSeq: sessao.LastMessageSeq, Reason: "closed");
        }

        if (command.FenceToken < 0 || (command.FenceToken > 0 && sessao.IsFencedOut(command.FenceToken)))
        {
            return new CloseSessionDelegatedResult(CloseSessionDelegatedOutcome.FencedOut);
        }

        var base_ = command.Precondition;
        if (base_ is null || base_.Mode != HandlingMode.HumanAssisted || !sessao.IsInHandlingState(base_.Mode, base_.ResponderRef, base_.HandlingPeriod, base_.PlacementEpoch))
        {
            return new CloseSessionDelegatedResult(CloseSessionDelegatedOutcome.HandlingChanged);
        }

        if (sessao.StateVersion != command.ExpectedStateVersion)
        {
            return new CloseSessionDelegatedResult(CloseSessionDelegatedOutcome.StaleState);
        }

        // R4-01: encerrar por atendente é operação NOVA de atendimento (DE-E06-019: nenhum encerramento automático, nenhuma operação humana nova em contexto inativo). Depois da idempotência e das condições, sob a trava da sessão.
        if (!await StructureAllowsAsync(trabalho, contexto, sessao, null, cancellationToken))
        {
            return new CloseSessionDelegatedResult(CloseSessionDelegatedOutcome.StructureNotOperational);
        }

        var agora = _clock.GetUtcNow();
        sessao.AdvanceFence(command.FenceToken);
        sessao.Close(agora);
        await trabalho.CommitAsync(
            new[]
            {
                ConversationEventFactory.Create(
                    contexto.TenantId, sessao.Id, ConversationEventTypes.SessionClosed, new SessionClosedV1(sessao.Id, motivo, sessao.LastMessageSeq), agora),
            },
            cancellationToken);

        await _audit.WriteAsync(new AuditEntry("conversations.session.close", "session", sessao.Id.ToString(), AuditOutcome.Success), cancellationToken);
        return new CloseSessionDelegatedResult(CloseSessionDelegatedOutcome.Applied, sessao.StateVersion, sessao.LastMessageSeq);
    }

    public async Task<RequestResendResult> RequestResendAsync(RequestResendCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var contexto = _context.GetRequired();

        if (command.RequestId == Guid.Empty)
        {
            throw new ConversationsValidationException("O reenvio precisa de um identificador de pedido (chave de idempotência).");
        }

        // COV-7.1: só nasce de uma ação humana explícita. O autor é o usuário autenticado do contexto, nunca um parâmetro, e
        // nenhum componente automático (contexto de sistema) chama isto.
        if (contexto.Principal is not { } autor)
        {
            return new RequestResendResult(ResendOutcome.NotAuthorized, null);
        }

        await using var trabalho = await _store.BeginAsync(cancellationToken);
        if (await trabalho.LockMessageAsync(command.MessageId, cancellationToken) is not var (sessao, original)
            || !contexto.IsAllowed(Permission.ConversationRead, sessao.OrganizationId, sessao.BusinessUnitId, sessao.DepartmentId))
        {
            return new RequestResendResult(ResendOutcome.MessageNotFound, null);
        }

        if (!contexto.IsAllowed(Permission.ConversationManage, sessao.OrganizationId, sessao.BusinessUnitId, sessao.DepartmentId))
        {
            return new RequestResendResult(ResendOutcome.NotAuthorized, null);
        }

        // COV-7.3: o mesmo requestId devolve a mesma solicitação.
        var anterior = await trabalho.FindResendByRequestAsync(command.RequestId, cancellationToken);
        if (anterior is not null)
        {
            return anterior.ResendOfMessageId == original.Id
                ? new RequestResendResult(ResendOutcome.AlreadyRequested, anterior.Id)
                : throw new ConversationsValidationException("O identificador do pedido já foi usado para outra mensagem.");
        }

        if (!sessao.IsOpen)
        {
            return new RequestResendResult(ResendOutcome.SessionClosed, null);
        }

        // DE-E06-020: o reenvio é um novo pedido de envio e segue a mesma regra da resposta (trava estrutural compartilhada e gate, na transação da gravação). A retomada manual vale depois da reativação.
        if (_structureGate is not null)
        {
            await trabalho.LockStructureSharedAsync(cancellationToken);
            var contextoOperacional = await _structureGate.GetAsync(contexto.TenantId, sessao.OrganizationId, sessao.BusinessUnitId, sessao.DepartmentId, cancellationToken);
            if (!contextoOperacional.IsOperational)
            {
                return new RequestResendResult(ResendOutcome.StructureNotOperational, null);
            }
        }

        // COV-7.4 e 7.5: só falha definitiva. SendUnknown NÃO é falha definitiva e nunca é reenviado sem confirmação segura.
        if (original.Direction != MessageDirection.Outbound
            || original.DeliveryState is not { } estado
            || !DeliveryStateRules.IsDefinitiveFailure(estado))
        {
            return new RequestResendResult(ResendOutcome.NotDefinitiveFailure, null);
        }

        // ADR 0031: a mensagem de ARQUIVO não é reenviada por aqui (o reenvio copiaria uma mensagem sem o arquivo): o atendente envia o arquivo de novo, por uma nova resposta.
        if (original.Kind != MessageKind.Text)
        {
            return new RequestResendResult(ResendOutcome.MediaNotSupported, null);
        }

        // COV-7.3: no máximo um reenvio ativo por mensagem original, mesmo com requestId diferente.
        if (await trabalho.HasActiveResendAsync(original.Id, cancellationToken))
        {
            return new RequestResendResult(ResendOutcome.ResendInProgress, null);
        }

        var agora = _clock.GetUtcNow();
        var novo = Message.CreateResend(original, sessao.NextOutboundSeq(agora), command.RequestId, autor.UserId, agora);
        trabalho.Add(novo);

        // O reenvio só publica a solicitação de saída (consumida pelo Channels): não cria turno de IA e não altera a
        // cobertura. O operation_id do envio deriva do requestId (EFX).
        await trabalho.CommitAsync(
            new[]
            {
                ConversationEventFactory.Create(
                    contexto.TenantId,
                    sessao.Id,
                    ConversationEventTypes.OutboundMessageRequested,
                    new OutboundMessageRequestedV1(sessao.Id, novo.ConversationId, novo.Id, command.RequestId, original.Id, novo.ChannelInstanceId),
                    agora),
            },
            cancellationToken);

        // COV-7.2: vínculo auditável. A linha guarda a mensagem original, o autor e o horário; a trilha, quem pediu.
        await _audit.WriteAsync(new AuditEntry("conversations.message.resend", "message", novo.Id.ToString(), AuditOutcome.Success), cancellationToken);
        return new RequestResendResult(ResendOutcome.Requested, novo.Id);
    }
}
