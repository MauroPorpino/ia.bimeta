using IaBimeta.Conversations.Contracts;
using IaBimeta.Conversations.Contracts.Queries;
using IaBimeta.SharedKernel;

namespace IaBimeta.Agents.Tests;

/// <summary>
/// O Conversations visto pelo agendador de turnos nos testes unitários: UMA sessão com a IA no comando e, opcionalmente, uma entrada pendente do cliente com o <c>ReceivedAt</c> escolhido pelo teste, mais saídas
/// intermediárias (que atualizam <c>LastMessageAt</c> sem cobrir a entrada). Só serve ao que o agendador lê (sessão e histórico).
/// </summary>
internal sealed class ConversasComPendenteFalsas(Func<DateTimeOffset?> recebidaEm, Func<DateTimeOffset>? ultimaSaidaEm = null) : IConversationQueries
{
    public HandlingMode Modo { get; set; } = HandlingMode.AiAutonomous;

    /// <summary>A sequência até a qual a sessão já está coberta (<c>AnsweredThroughSeq</c>); a entrada falsa tem a sequência 1.</summary>
    public long Coberta { get; set; }

    public Task<SessionView?> GetSessionAsync(Guid sessionId, CancellationToken cancellationToken = default)
    {
        var recebida = recebidaEm();
        var ultima = ultimaSaidaEm?.Invoke() ?? recebida ?? DateTimeOffset.UnixEpoch;
        return Task.FromResult<SessionView?>(new SessionView(
            sessionId, Guid.NewGuid(), null, Guid.NewGuid(), null, ChannelInstanceId.New(), SessionStatus.Open, Modo, null, 1, recebida is null ? 0 : 1, Coberta, false, false, DateTimeOffset.UnixEpoch, ultima));
    }

    public Task<Page<MessageView>?> GetHistoryAsync(GetHistoryQuery query, CancellationToken cancellationToken = default)
    {
        var itens = new List<MessageView>();
        if (recebidaEm() is { } recebida)
        {
            itens.Add(new MessageView(
                Guid.NewGuid(), query.SessionId, Guid.NewGuid(), MessageDirection.Inbound, MessageAuthor.Customer, null, 1, 1, MessageKind.Text, ContentState.Ready, "Oi", false, recebida, null, recebida,
                null, null, null, null, ChannelInstanceId.New()));
        }

        if (ultimaSaidaEm is not null)
        {
            var saida = ultimaSaidaEm();
            itens.Add(new MessageView(
                Guid.NewGuid(), query.SessionId, Guid.NewGuid(), MessageDirection.Outbound, MessageAuthor.Bot, null, 2, null, MessageKind.Text, ContentState.Ready, "Texto determinístico", false, saida, null, saida,
                null, null, null, null, ChannelInstanceId.New()));
        }

        return Task.FromResult<Page<MessageView>?>(new Page<MessageView>(itens, null));
    }

    public Task<Page<SessionView>> ListSessionsAsync(ListSessionsQuery query, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<IReadOnlyList<MessageTranslationView>?> GetMessageTranslationsAsync(Guid sessionId, Guid messageId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<IReadOnlyList<SessionTransferView>?> GetTransfersAsync(Guid sessionId, CancellationToken cancellationToken = default) => throw new NotSupportedException();

    public Task<EffectView> GetEffectAsync(GetEffectQuery query, CancellationToken cancellationToken = default) => throw new NotSupportedException();
}
