using IaBimeta.Conversations.Contracts;
using IaBimeta.Conversations.Contracts.Commands;
using IaBimeta.SharedKernel;

namespace IaBimeta.Conversations.Domain;

/// <summary>
/// Mensagem de uma sessão, do cliente (<see cref="MessageDirection.Inbound"/>) ou de saída (resposta da IA, de atendente ou
/// reenvio). A chave é <c>(tenant_id, id)</c> (TEN-2 e TEN-3). A ordem do histórico é <c>(OccurredAt, MessageSeq)</c>, com
/// <c>MessageSeq</c> único por sessão. Cada mensagem do cliente tem ainda o <c>InboundSeq</c> e a chave de idempotência do
/// provedor, única por canal.
/// </summary>
public sealed class Message : ITenantOwned
{
    private Message()
    {
        TenantId = null!;
    }

    public Guid Id { get; private set; }

    public TenantId TenantId { get; private set; }

    public Guid SessionId { get; private set; }

    public Guid ConversationId { get; private set; }

    public ChannelInstanceId ChannelInstanceId { get; private set; }

    public MessageDirection Direction { get; private set; }

    public long MessageSeq { get; private set; }

    public long? InboundSeq { get; private set; }

    public MessageAuthor Author { get; private set; }

    public Guid? AuthorRef { get; private set; }

    public MessageKind Kind { get; private set; }

    public ContentState ContentState { get; private set; }

    public string? Text { get; private set; }

    public string? ProviderEventId { get; private set; }

    public DateTimeOffset? ProviderTimestamp { get; private set; }

    public DateTimeOffset ReceivedAt { get; private set; }

    /// <summary>Posição cronológica: o momento no provedor para o cliente, e o do servidor para a saída.</summary>
    public DateTimeOffset OccurredAt { get; private set; }

    public bool LateArrival { get; private set; }

    public Guid? TurnId { get; private set; }

    public ReplyKind? ReplyKind { get; private set; }

    public long? CoveredThroughSeq { get; private set; }

    public DeliveryState? DeliveryState { get; private set; }

    public string? DeliveryFailureReason { get; private set; }

    public Guid? ResendOfMessageId { get; private set; }

    public Guid? ResendRequestId { get; private set; }

    public Guid? RequestedBy { get; private set; }

    public Guid[]? AiRequestIds { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    /// <summary>
    /// O idioma desta mensagem (BCP 47), ou <c>null</c> se não se sabe: nunca se presume o idioma do tenant nem o da
    /// conversa para uma mensagem do cliente. Não altera o <see cref="Text"/>, que é sempre o original.
    /// </summary>
    public Locale? Locale { get; private set; }

    /// <summary>De onde veio <see cref="Locale"/>; é nulo exatamente quando o idioma é desconhecido.</summary>
    public MessageLocaleOrigin? LocaleOrigin { get; private set; }

    /// <summary>
    /// A versão do bloco opaco de metadados do canal (<see cref="IaBimeta.Conversations.Contracts.ChannelData"/>), ou <c>null</c> se a mensagem não trouxe nenhum. Anda sempre
    /// junto de <see cref="ChannelDataValues"/>: os dois são nulos ou os dois são preenchidos (o banco recusa o contrário).
    /// </summary>
    /// <summary>
    /// Verdadeiro SÓ para a mensagem do cliente que foi um comando de saída CONFIRMADO (PARAR, SAIR ou CANCELAR; ADR 0041, seção 5). Gravado com a mensagem, na mesma transação da revogação, e nunca muda. Quem responde
    /// automaticamente (Agents e Workflows) não a trata como entrada: nem agora, nem depois, quando outra mensagem do cliente reabrir o processamento.
    /// </summary>
    public bool IsOptOutCommand { get; private set; }

    /// <summary>Marca a mensagem de entrada ainda NÃO gravada como comando de saída confirmado. Só vale antes de a mensagem ser gravada (a decisão é da ingestão, sob a trava da sessão).</summary>
    public void MarkAsOptOutCommand()
    {
        if (Direction != MessageDirection.Inbound || Kind != MessageKind.Text)
        {
            throw new ConversationsValidationException("Só uma mensagem de texto do cliente pode ser um comando de saída.");
        }

        IsOptOutCommand = true;
    }

    /// <summary>
    /// R5-03 (quinta auditoria): verdadeiro SÓ para a mensagem do cliente que foi registrada enquanto o contexto estrutural do atendimento (organização, unidade, setor e abrangência) NÃO operava, segundo o estado CONFIRMADO lido na
    /// transação do registro. Marca de ADMISSÃO, determinística (não depende de relógio): a restauração do contexto, mesmo que confirmada logo depois, NÃO torna a mensagem entrada de processamento automático. A mensagem fica preservada
    /// e visível ao atendente; a IA e os fluxos não a tratam como entrada (nem pelo evento de registro nem pelo de conteúdo pronto). Nunca muda depois de gravada.
    /// </summary>
    public bool ReceivedWhileStructureBlocked { get; private set; }

    /// <summary>Marca a mensagem de entrada ainda NÃO gravada como recebida com a estrutura bloqueada. Só vale antes de gravar (a decisão é da ingestão).</summary>
    public void MarkReceivedWhileStructureBlocked()
    {
        if (Direction != MessageDirection.Inbound)
        {
            throw new ConversationsValidationException("Só uma mensagem do cliente pode ser marcada como recebida com a estrutura bloqueada.");
        }

        ReceivedWhileStructureBlocked = true;
    }

    public int? ChannelDataVersion { get; private set; }

    /// <summary>
    /// Os pares chave/valor do bloco de metadados do canal, exatamente como o adaptador os entregou (o Conversations não os interpreta), ou <c>null</c> se a mensagem não trouxe
    /// nenhum. É uma CÓPIA imutável: o dicionário do chamador, que pode mudar depois, não é guardado. Nasce com a mensagem e nunca muda.
    /// </summary>
    public IReadOnlyDictionary<string, string>? ChannelDataValues { get; private set; }

    /// <summary>O bloco de metadados do canal reconstruído a partir da versão e dos pares guardados, ou <c>null</c> se a mensagem não trouxe nenhum. Não é uma coluna.</summary>
    public IaBimeta.Conversations.Contracts.ChannelData? ChannelData =>
        ChannelDataVersion is { } versao && ChannelDataValues is { } valores ? new IaBimeta.Conversations.Contracts.ChannelData(versao, valores) : null;

    public static void ValidateText(string? text, MessageKind kind, bool required)
    {
        if (required && string.IsNullOrWhiteSpace(text))
        {
            throw new ConversationsValidationException("O texto da mensagem é obrigatório.");
        }

        if (text is { Length: > ConversationLimits.TextMaxLength })
        {
            throw new ConversationsValidationException($"O texto da mensagem deve ter até {ConversationLimits.TextMaxLength} caracteres.");
        }
    }

    /// <summary>
    /// Mensagem do cliente. Texto nasce pronto (<see cref="ContentState.Ready"/>); mídia nasce pendente e sem texto, e só vira
    /// pronta ou falha pelos comandos de conteúdo. Conteúdo que não está pronto nunca é entrada do modelo (I9). O texto é
    /// guardado EXATAMENTE como veio (sem cortar espaços, sem normalizar): é o original, e traduções ficam à parte.
    /// </summary>
    public static Message CreateInbound(
        TenantId tenantId,
        Guid sessionId,
        Guid conversationId,
        ChannelInstanceId channelInstanceId,
        InboundRegistration registration,
        string providerEventId,
        DateTimeOffset providerTimestamp,
        MessageKind kind,
        string? text,
        DateTimeOffset receivedAt,
        Locale? declaredLocale = null,
        IaBimeta.Conversations.Contracts.ChannelData? channelData = null)
    {
        ArgumentNullException.ThrowIfNull(tenantId);

        var evento = ConversationLimits.ValidateProviderEventId(providerEventId);

        // Defesa em profundidade: o serviço já valida o bloco antes de qualquer acesso ao armazenamento, mas a mensagem não nasce com um que fuja dos limites.
        if (channelData is not null)
        {
            ConversationLimits.ValidateChannelData(channelData);
        }

        if (!Enum.IsDefined(kind))
        {
            throw new ConversationsValidationException("O tipo da mensagem é inválido.");
        }

        if (providerTimestamp == default)
        {
            throw new ConversationsValidationException("O momento da mensagem no provedor é obrigatório.");
        }

        ValidateText(text, kind, required: kind == MessageKind.Text);

        var texto = kind == MessageKind.Text ? text : null;
        return new Message
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            SessionId = sessionId,
            ConversationId = conversationId,
            ChannelInstanceId = channelInstanceId,
            Direction = MessageDirection.Inbound,
            MessageSeq = registration.MessageSeq,
            InboundSeq = registration.InboundSeq,
            Author = MessageAuthor.Customer,
            Kind = kind,
            ContentState = kind == MessageKind.Text ? ContentState.Ready : ContentState.Pending,
            Text = texto,
            ProviderEventId = evento,
            ProviderTimestamp = providerTimestamp,
            ReceivedAt = receivedAt,
            OccurredAt = providerTimestamp,
            LateArrival = registration.LateArrival,
            CreatedAt = receivedAt,
            Locale = declaredLocale,
            LocaleOrigin = declaredLocale is null ? null : MessageLocaleOrigin.ProviderDeclared,
            ChannelDataVersion = channelData?.Version,
            ChannelDataValues = channelData is null ? null : SnapshotOf(channelData.Values),
        };
    }

    /// <summary>Uma cópia imutável dos pares: o dicionário do chamador pode mudar depois, e o que a mensagem guarda não pode.</summary>
    private static IReadOnlyDictionary<string, string> SnapshotOf(IReadOnlyDictionary<string, string> valores) =>
        new System.Collections.ObjectModel.ReadOnlyDictionary<string, string>(new Dictionary<string, string>(valores, StringComparer.Ordinal));

    /// <summary>Resposta da IA aceita: já nasce liberada para envio (<see cref="DeliveryState.Requested"/>) e cobre logicamente até <paramref name="coveredThroughSeq"/>.</summary>
    public static Message CreateAiReply(
        TenantId tenantId,
        Guid sessionId,
        Guid conversationId,
        ChannelInstanceId channelInstanceId,
        long messageSeq,
        Guid turnId,
        ReplyKind replyKind,
        long coveredThroughSeq,
        string text,
        IReadOnlyList<Guid> aiRequestIds,
        DateTimeOffset now,
        Locale conversationLocale)
    {
        ArgumentNullException.ThrowIfNull(tenantId);
        ArgumentNullException.ThrowIfNull(conversationLocale);

        ValidateText(text, MessageKind.Text, required: true);

        return new Message
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            SessionId = sessionId,
            ConversationId = conversationId,
            ChannelInstanceId = channelInstanceId,
            Direction = MessageDirection.Outbound,
            MessageSeq = messageSeq,
            Author = MessageAuthor.Ai,
            Kind = MessageKind.Text,
            ContentState = ContentState.Ready,
            Text = text,
            ReceivedAt = now,
            OccurredAt = now,
            TurnId = turnId,
            ReplyKind = replyKind,
            CoveredThroughSeq = coveredThroughSeq,
            DeliveryState = Contracts.DeliveryState.Requested,
            AiRequestIds = aiRequestIds.ToArray(),
            CreatedAt = now,
            Locale = conversationLocale,
            LocaleOrigin = MessageLocaleOrigin.ConversationLocale,
        };
    }

    /// <summary>
    /// Mensagem de um fluxo do chatbot visual (ADR 0038): autor <see cref="MessageAuthor.Bot"/>, resposta determinística (<see cref="Contracts.ReplyKind.Informative"/>), sem chamada de modelo. Nasce liberada para
    /// envio, como a da IA. <paramref name="coveredThroughSeq"/> é a entrada que ela cobre logicamente (a própria entrada base, mesmo quando o passo não avança a cobertura da sessão).
    /// </summary>
    public static Message CreateFlowMessage(
        TenantId tenantId,
        Guid sessionId,
        Guid conversationId,
        ChannelInstanceId channelInstanceId,
        long messageSeq,
        Guid turnId,
        long coveredThroughSeq,
        string text,
        DateTimeOffset now,
        Locale conversationLocale,
        bool expectsFreeText = false)
    {
        ArgumentNullException.ThrowIfNull(tenantId);
        ArgumentNullException.ThrowIfNull(conversationLocale);

        ValidateText(text, MessageKind.Text, required: true);

        // O marcador EXPLÍCITO do nó de pergunta de texto livre (ADR 0041, regra 3): só o Conversations o lê; o Sender o ignora (reconhece só as chaves do modelo).
        var dados = expectsFreeText ? new IaBimeta.Conversations.Contracts.ChannelData(1, new Dictionary<string, string> { [ChannelDataKeys.FlowExpectsFreeText] = "1" }) : null;

        return new Message
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            SessionId = sessionId,
            ConversationId = conversationId,
            ChannelInstanceId = channelInstanceId,
            Direction = MessageDirection.Outbound,
            MessageSeq = messageSeq,
            Author = MessageAuthor.Bot,
            Kind = MessageKind.Text,
            ContentState = ContentState.Ready,
            Text = text,
            ReceivedAt = now,
            OccurredAt = now,
            TurnId = turnId,
            ReplyKind = Contracts.ReplyKind.Informative,
            CoveredThroughSeq = coveredThroughSeq,
            DeliveryState = Contracts.DeliveryState.Requested,
            AiRequestIds = [],
            CreatedAt = now,
            Locale = conversationLocale,
            LocaleOrigin = MessageLocaleOrigin.ConversationLocale,
            ChannelDataVersion = dados?.Version,
            ChannelDataValues = dados is null ? null : SnapshotOf(dados.Values),
        };
    }

    /// <summary>
    /// Reenvio pedido por um atendente (COV-7): copia o conteúdo e o destino da mensagem que falhou, guarda o vínculo com ela
    /// e o autor, e nasce liberado para envio. Não cobre nada de novo (a cobertura já existia) e não vem de turno de IA.
    /// </summary>
    public static Message CreateResend(Message original, long messageSeq, Guid requestId, Guid requestedBy, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(original);

        return new Message
        {
            Id = Guid.CreateVersion7(),
            TenantId = original.TenantId,
            SessionId = original.SessionId,
            ConversationId = original.ConversationId,
            ChannelInstanceId = original.ChannelInstanceId,
            Direction = MessageDirection.Outbound,
            MessageSeq = messageSeq,
            Author = MessageAuthor.Human,
            AuthorRef = requestedBy,
            Kind = original.Kind,
            ContentState = ContentState.Ready,
            Text = original.Text,
            ReceivedAt = now,
            OccurredAt = now,
            ReplyKind = original.ReplyKind,
            CoveredThroughSeq = original.CoveredThroughSeq,
            DeliveryState = Contracts.DeliveryState.Requested,
            ResendOfMessageId = original.Id,
            ResendRequestId = requestId,
            RequestedBy = requestedBy,
            CreatedAt = now,
            Locale = original.Locale,
            LocaleOrigin = original.LocaleOrigin,

            // O reenvio de uma mensagem por modelo continua sendo por modelo: perder o bloco o transformaria em texto livre, que fora da janela o provedor recusa.
            ChannelDataVersion = original.ChannelDataVersion,
            ChannelDataValues = original.ChannelDataValues is null ? null : SnapshotOf(original.ChannelDataValues),
        };
    }

    /// <summary>
    /// A resposta de um atendente humano (7ª operação, ADR 0014, seção A): texto livre, autor humano, nasce liberada para envio. A chave de idempotência da ação (o <c>OperationId</c>, também a chave
    /// do efeito externo) fica em <see cref="ResendRequestId"/>, a mesma coluna que guarda a do reenvio: uma só pesquisa responde "esta ação do atendente já gerou mensagem?". Não cobre
    /// mensagem do cliente (a cobertura é da IA) e não vem de turno.
    /// </summary>
    /// <param name="kind">O tipo da mensagem. Imagem, áudio e documento são o arquivo que o atendente enviou (ADR 0031): o texto é nulo (a legenda mora no arquivo, nunca no texto que a IA lê) e o arquivo é gravado junto.</param>
    public static Message CreateHumanReply(
        TenantId tenantId, Guid sessionId, Guid conversationId, ChannelInstanceId channelInstanceId, long messageSeq, Guid authorUserId, Guid operationId, string? text, DateTimeOffset now,
        Locale conversationLocale, IaBimeta.Conversations.Contracts.ChannelData? channelData = null, MessageKind kind = MessageKind.Text)
    {
        ArgumentNullException.ThrowIfNull(tenantId);
        ArgumentNullException.ThrowIfNull(conversationLocale);

        if (kind is not (MessageKind.Text or MessageKind.Image or MessageKind.Audio or MessageKind.Document))
        {
            throw new ConversationsValidationException("O tipo da resposta do atendente é inválido.");
        }

        ValidateText(text, MessageKind.Text, required: kind == MessageKind.Text);
        if (kind != MessageKind.Text && (!string.IsNullOrEmpty(text) || channelData is not null))
        {
            throw new ConversationsValidationException("A mensagem de arquivo não tem texto nem bloco de canal: a legenda mora no arquivo.");
        }

        // Defesa em profundidade, como na mensagem do cliente: o serviço já valida o bloco antes de tocar o armazenamento.
        if (channelData is not null)
        {
            ConversationLimits.ValidateChannelData(channelData);
        }

        return new Message
        {
            Id = Guid.CreateVersion7(),
            TenantId = tenantId,
            SessionId = sessionId,
            ConversationId = conversationId,
            ChannelInstanceId = channelInstanceId,
            Direction = MessageDirection.Outbound,
            MessageSeq = messageSeq,
            Author = MessageAuthor.Human,
            AuthorRef = authorUserId,
            ChannelDataVersion = channelData?.Version,
            ChannelDataValues = channelData is null ? null : SnapshotOf(channelData.Values),
            Kind = kind,
            ContentState = ContentState.Ready,
            Text = kind == MessageKind.Text ? text : null,
            ReceivedAt = now,
            OccurredAt = now,
            DeliveryState = Contracts.DeliveryState.Requested,
            ResendRequestId = operationId,
            RequestedBy = authorUserId,
            CreatedAt = now,
            Locale = conversationLocale,
            LocaleOrigin = MessageLocaleOrigin.ConversationLocale,
        };
    }

    /// <summary>O conteúdo da mídia ficou pronto. Só vale para mensagem do cliente ainda pendente.</summary>
    public ContentChangeOutcome SetContent(string text)
    {
        if (Direction != MessageDirection.Inbound)
        {
            return ContentChangeOutcome.NotAllowed;
        }

        if (ContentState == ContentState.Ready)
        {
            return ContentChangeOutcome.Unchanged;
        }

        if (ContentState == ContentState.Failed)
        {
            // MED-5: conteúdo pronto depois de a política ter sido aplicada não reabre o turno nem muda o estado final.
            return ContentChangeOutcome.NotAllowed;
        }

        ValidateText(text, Kind, required: true);
        Text = text.Trim();
        ContentState = ContentState.Ready;
        return ContentChangeOutcome.Changed;
    }

    /// <summary>O conteúdo falhou ou o prazo da política se esgotou. O estado é final e a mensagem segue visível ao atendente.</summary>
    public ContentChangeOutcome FailContent()
    {
        if (Direction != MessageDirection.Inbound)
        {
            return ContentChangeOutcome.NotAllowed;
        }

        if (ContentState == ContentState.Failed)
        {
            return ContentChangeOutcome.Unchanged;
        }

        if (ContentState == ContentState.Ready)
        {
            return ContentChangeOutcome.NotAllowed;
        }

        ContentState = ContentState.Failed;
        return ContentChangeOutcome.Changed;
    }

    /// <summary>Aplica um status de envio, se a máquina monotônica o permite. Devolve se aplicou.</summary>
    public bool TryApplyDelivery(DeliveryState state, string? failureReason)
    {
        if (Direction != MessageDirection.Outbound || DeliveryState is not { } atual || !DeliveryStateRules.CanAdvance(atual, state))
        {
            return false;
        }

        DeliveryState = state;
        if (DeliveryStateRules.IsDefinitiveFailure(state))
        {
            DeliveryFailureReason = failureReason;
        }

        return true;
    }
}
