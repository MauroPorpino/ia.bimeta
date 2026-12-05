using IaBimeta.Conversations.Application;
using IaBimeta.Conversations.Contracts;
using IaBimeta.Conversations.Domain;
using IaBimeta.Conversations.Infrastructure.Configurations;
using IaBimeta.Messaging;
using IaBimeta.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace IaBimeta.Conversations.Infrastructure;

/// <summary>
/// Leituras do Conversations. Toda consulta passa pelo filtro global do <see cref="ConversationsDbContext"/>: só enxerga o
/// tenant do contexto e, sem contexto, falha fechada (TEN-2 e TEN-3). Quem muda estado usa a unidade de trabalho.
/// </summary>
internal sealed class ConversationStore : IConversationStore
{
    private readonly ConversationsDbContext _db;
    private readonly IEventPublisher? _publisher;
    private readonly IOutboxWriter? _outbox;
    private readonly TimeProvider _clock;

    /// <param name="publisher">
    /// Entrega em memória, DEPOIS da confirmação, dos eventos da unidade (o dublê do desenvolvimento e dos testes). Opcional.
    /// </param>
    /// <param name="outbox">
    /// O escritor do outbox durável: com ele, cada evento é gravado na mesma transação da mudança de estado e o relay o entrega
    /// aos consumidores. Opcional: sem ele (os testes que não exercitam a entrega), os eventos só vão para o publicador.
    /// </param>
    public ConversationStore(ConversationsDbContext db, TimeProvider clock, IEventPublisher? publisher = null, IOutboxWriter? outbox = null)
    {
        _db = db;
        _clock = clock;
        _publisher = publisher;
        _outbox = outbox;
    }

    public async Task<IConversationUnitOfWork> BeginAsync(CancellationToken cancellationToken) =>
        await ConversationUnitOfWork.StartAsync(_db, _clock, _publisher, _outbox, cancellationToken);

    private static readonly System.Text.RegularExpressions.Regex SnapshotTexto = new(@"^[0-9]+:[0-9]+:([0-9]+(,[0-9]+)*)?$", System.Text.RegularExpressions.RegexOptions.CultureInvariant);

    public async Task<IReadOnlyList<TransferOrigin>> ListTransferOriginsSinceAsync(Guid sessionId, string? receiptSnapshot, DateTimeOffset since, CancellationToken cancellationToken)
    {
        // O texto vem de um evento durável (entrada NÃO confiável): forma inválida não chega ao SQL e vale o instante.
        if (receiptSnapshot is null || !SnapshotTexto.IsMatch(receiptSnapshot))
        {
            return await _db.Transfers.AsNoTracking()
                .Where(t => t.SessionId == sessionId && t.TransferredAt >= since)
                .Select(t => new TransferOrigin(t.FromBusinessUnitId, t.FromDepartmentId))
                .ToListAsync(cancellationToken);
        }

        // A transferência é "depois da recepção" se a transação que a gravou NÃO estava confirmada no snapshot. O xid de 32 bits da linha (xmin) vira xid8 pela época do xmax atual (a linha nunca é do futuro). Snapshot de outro cluster
        // (xmax maior que o atual): vale o instante.
        return await _db.Database.SqlQuery<TransferOrigin>($@"
            WITH k AS (
                SELECT pg_snapshot_xmax(pg_current_snapshot())::text::bigint AS cur,
                       (pg_snapshot_xmax({receiptSnapshot}::pg_snapshot) <= pg_snapshot_xmax(pg_current_snapshot())) AS ok)
            SELECT t.from_business_unit_id AS ""BusinessUnitId"", t.from_department_id AS ""DepartmentId""
            FROM conversations.session_transfers t CROSS JOIN k
            WHERE t.session_id = {sessionId}
              AND CASE WHEN k.ok
                       THEN NOT pg_visible_in_snapshot((k.cur - (k.cur % 4294967296) - CASE WHEN t.xmin::text::bigint > k.cur % 4294967296 THEN 4294967296 ELSE 0 END + t.xmin::text::bigint)::text::xid8, {receiptSnapshot}::pg_snapshot)
                       ELSE t.transferred_at >= {since} END").ToListAsync(cancellationToken);
    }

    public async Task<(Guid SessionId, Guid OrganizationId, Guid? BusinessUnitId, Guid? DepartmentId)?> FindOpenSessionLocationAsync(ChannelInstanceId channelInstanceId, string contactReference, CancellationToken cancellationToken)
    {
        var linha = await (
            from s in _db.Sessions.AsNoTracking()
            join c in _db.Contacts.AsNoTracking() on s.ContactId equals c.Id
            where c.ChannelInstanceId == channelInstanceId && c.ExternalRef == contactReference && s.Status == SessionStatus.Open && s.ThreadKey == null
            select new { s.Id, s.OrganizationId, s.BusinessUnitId, s.DepartmentId })
            .FirstOrDefaultAsync(cancellationToken);
        return linha is null ? null : (linha.Id, linha.OrganizationId, linha.BusinessUnitId, linha.DepartmentId);
    }

    public async Task<SessionRow?> FindSessionAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var linha = await (
            from s in _db.Sessions.AsNoTracking()
            join c in _db.Contacts.AsNoTracking() on s.ContactId equals c.Id
            where s.Id == sessionId
            select new { Sessao = s, c.DisplayName, c.PreferredLocale })
            .SingleOrDefaultAsync(cancellationToken);
        if (linha is null)
        {
            return null;
        }

        var conversa = await _db.Conversations.AsNoTracking()
            .Where(x => x.SessionId == sessionId && x.ChannelInstanceId == linha.Sessao.ChannelInstanceId)
            .Select(x => new { x.EffectiveLocale, x.LocaleSource })
            .FirstOrDefaultAsync(cancellationToken);

        // O instante da última mensagem do CLIENTE: o relógio do provedor quando há (é o que a janela de resposta livre do provedor conta), senão o da chegada. Um agregado indexado pela sessão; sem mensagem
        // do cliente, nulo.
        var ultimaEntrada = await _db.Messages.AsNoTracking()
            .Where(m => m.SessionId == sessionId && m.Direction == MessageDirection.Inbound)
            .MaxAsync(m => (DateTimeOffset?)(m.ProviderTimestamp ?? m.OccurredAt), cancellationToken);

        return new SessionRow(linha.Sessao, linha.DisplayName, linha.PreferredLocale, conversa?.EffectiveLocale, conversa?.LocaleSource, ultimaEntrada);
    }

    public async Task<IReadOnlyList<SessionRow>> ListSessionsAsync(SessionListFilter filter, CancellationToken cancellationToken)
    {
        // A comparação de linha (last_message_at, id) < (cursor) é o que dá paginação estável por chave. O filtro global de
        // tenant continua valendo por cima do SQL direto.
        IQueryable<ServiceSession> sessoes = filter.After is { } cursor
            ? _db.Sessions.FromSqlInterpolated(
                $"SELECT * FROM conversations.service_sessions WHERE (last_message_at, id) < ({cursor.LastMessageAt}, {cursor.Id})")
            : _db.Sessions;

        sessoes = sessoes.AsNoTracking();
        if (filter.OrganizationIds is { } organizacoes)
        {
            var ids = organizacoes.ToList();
            sessoes = sessoes.Where(s => ids.Contains(s.OrganizationId));
        }

        if (filter.Scope is { } escopo)
        {
            // A abrangência estrutural entra ANTES da ordenação e do corte da página (E06-01): cursor e página nunca trazem nem escondem linhas por filtro posterior.
            sessoes = escopo.Apply(sessoes, s => s.OrganizationId, s => s.BusinessUnitId, s => s.DepartmentId);
        }

        if (filter.Status is { } estado)
        {
            sessoes = sessoes.Where(s => s.Status == estado);
        }

        var linhas = await (
            from s in sessoes.OrderByDescending(s => s.LastMessageAt).ThenByDescending(s => s.Id).Take(filter.Take)
            join c in _db.Contacts.AsNoTracking() on s.ContactId equals c.Id
            select new { Sessao = s, c.DisplayName, c.PreferredLocale })
            .ToListAsync(cancellationToken);

        // O idioma efetivo vem da conversa de cada sessão (no canal dela), buscado de uma vez para a página inteira.
        var idsDaPagina = linhas.Select(l => l.Sessao.Id).ToList();
        var conversas = await _db.Conversations.AsNoTracking()
            .Where(x => idsDaPagina.Contains(x.SessionId))
            .Select(x => new { x.SessionId, x.ChannelInstanceId, x.EffectiveLocale, x.LocaleSource })
            .ToListAsync(cancellationToken);

        // A junção não garante a ordem: reaplica.
        return linhas
            .OrderByDescending(l => l.Sessao.LastMessageAt).ThenByDescending(l => l.Sessao.Id)
            .Select(l =>
            {
                var conversa = conversas.FirstOrDefault(x => x.SessionId == l.Sessao.Id && x.ChannelInstanceId == l.Sessao.ChannelInstanceId);
                return new SessionRow(l.Sessao, l.DisplayName, l.PreferredLocale, conversa?.EffectiveLocale, conversa?.LocaleSource);
            })
            .ToList();
    }

    public async Task<IReadOnlyList<Message>> ListMessagesAsync(Guid sessionId, MessagePageFilter filter, CancellationToken cancellationToken)
    {
        var mensagens = _db.Messages.AsNoTracking().Where(m => m.SessionId == sessionId);

        if (filter.MessageId is { } soEsta)
        {
            mensagens = mensagens.Where(m => m.Id == soEsta);
        }

        // O limite do período vale na própria consulta, ANTES da paginação: a ordem de exibição (OccurredAt) e a de ingestão (MessageSeq) não
        // são a mesma, então um corte feito depois de paginar omitiria mensagens válidas ou deixaria entrar as de fora.
        if (filter.ThroughMessageSeq is { } ate)
        {
            mensagens = mensagens.Where(m => m.MessageSeq <= ate);
        }

        // O corte de baixo (o que veio DEPOIS de uma mensagem conhecida) vale pelo mesmo motivo: antes da paginação.
        if (filter.AfterMessageSeq is { } depoisDe)
        {
            mensagens = mensagens.Where(m => m.MessageSeq > depoisDe);
        }

        if (filter.Order == HistoryOrder.OldestFirst)
        {
            if (filter.After is { } apos)
            {
                mensagens = mensagens.Where(m => m.OccurredAt > apos.OccurredAt || (m.OccurredAt == apos.OccurredAt && m.MessageSeq > apos.MessageSeq));
            }

            return await mensagens.OrderBy(m => m.OccurredAt).ThenBy(m => m.MessageSeq).Take(filter.Take).ToListAsync(cancellationToken);
        }

        if (filter.After is { } antes)
        {
            mensagens = mensagens.Where(m => m.OccurredAt < antes.OccurredAt || (m.OccurredAt == antes.OccurredAt && m.MessageSeq < antes.MessageSeq));
        }

        return await mensagens.OrderByDescending(m => m.OccurredAt).ThenByDescending(m => m.MessageSeq).Take(filter.Take).ToListAsync(cancellationToken);
    }

    public Task<Message?> FindMessageByProviderEventAsync(ChannelInstanceId channelInstanceId, string providerEventId, CancellationToken cancellationToken) =>
        _db.Messages.AsNoTracking().FirstOrDefaultAsync(m => m.ChannelInstanceId == channelInstanceId && m.ProviderEventId == providerEventId, cancellationToken);

    public Task<Message?> FindMessageAsync(Guid sessionId, Guid messageId, CancellationToken cancellationToken) =>
        _db.Messages.AsNoTracking().FirstOrDefaultAsync(m => m.SessionId == sessionId && m.Id == messageId, cancellationToken);

    public async Task<IReadOnlyDictionary<Guid, MessageAttachment>> ListAttachmentsAsync(IReadOnlyCollection<Guid> messageIds, CancellationToken cancellationToken) =>
        messageIds.Count == 0
            ? new Dictionary<Guid, MessageAttachment>()
            : await _db.Attachments.AsNoTracking().Where(a => messageIds.Contains(a.MessageId)).ToDictionaryAsync(a => a.MessageId, cancellationToken);

    public Task<MessageAttachment?> FindAttachmentAsync(Guid messageId, CancellationToken cancellationToken) =>
        _db.Attachments.AsNoTracking().FirstOrDefaultAsync(a => a.MessageId == messageId, cancellationToken);

    public async Task<IReadOnlyList<MessageTranslation>> ListTranslationsAsync(Guid messageId, CancellationToken cancellationToken) =>
        await _db.Translations.AsNoTracking()
            .Where(t => t.MessageId == messageId)
            .OrderBy(t => t.CreatedAt).ThenBy(t => t.Id)
            .ToListAsync(cancellationToken);

    public async Task<IReadOnlyList<SessionTransfer>> ListTransfersAsync(Guid sessionId, CancellationToken cancellationToken) =>
        await _db.Transfers.AsNoTracking()
            .Where(t => t.SessionId == sessionId)
            .OrderBy(t => t.StateVersionAfter).ThenBy(t => t.TransferredAt)
            .ToListAsync(cancellationToken);

    public Task<HandlingTransition?> FindTransitionReadOnlyAsync(Guid sessionId, Guid transitionId, CancellationToken cancellationToken) =>
        _db.Transitions.AsNoTracking().FirstOrDefaultAsync(t => t.SessionId == sessionId && t.TransitionId == transitionId, cancellationToken);

    public Task<SessionTransfer?> FindTransferReadOnlyAsync(Guid sessionId, Guid transferId, CancellationToken cancellationToken) =>
        _db.Transfers.AsNoTracking().FirstOrDefaultAsync(t => t.SessionId == sessionId && t.TransferId == transferId, cancellationToken);
}

/// <summary>
/// Uma transação sobre a sessão. A linha da sessão é travada com <c>SELECT ... FOR UPDATE</c> ANTES de ser lida, então os
/// comandos sobre a mesma sessão se enfileiram: a ordem das mensagens é total e o comparar-e-trocar das cercas não tem
/// corrida. Criar contato, sessão e conversa usa <c>INSERT ... ON CONFLICT DO NOTHING</c>, que resolve a corrida sem
/// derrubar a transação (uma violação de índice a abortaria no PostgreSQL).
/// </summary>
internal sealed class ConversationUnitOfWork : IConversationUnitOfWork
{
    private readonly ConversationsDbContext _db;
    private readonly Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction _transacao;
    private readonly TimeProvider _clock;
    private readonly IEventPublisher? _publisher;
    private readonly IOutboxWriter? _outbox;
    private bool _confirmada;

    private ConversationUnitOfWork(
        ConversationsDbContext db, Microsoft.EntityFrameworkCore.Storage.IDbContextTransaction transacao, TimeProvider clock, IEventPublisher? publisher, IOutboxWriter? outbox)
    {
        _db = db;
        _transacao = transacao;
        _clock = clock;
        _publisher = publisher;
        _outbox = outbox;
    }

    public static async Task<ConversationUnitOfWork> StartAsync(
        ConversationsDbContext db, TimeProvider clock, IEventPublisher? publisher, IOutboxWriter? outbox, CancellationToken cancellationToken)
    {
        // Cada unidade começa sem entidades rastreadas: nenhum valor lido antes da trava pode sobreviver a ela.
        db.ChangeTracker.Clear();
        var transacao = await db.Database.BeginTransactionAsync(cancellationToken);
        return new ConversationUnitOfWork(db, transacao, clock, publisher, outbox);
    }

    public async Task<Contact> GetOrCreateContactAsync(ChannelInstanceId channelInstanceId, string externalRef, string? displayName, DateTimeOffset now, CancellationToken cancellationToken)
    {
        var tenant = _db.CurrentTenantValue;
        var id = Guid.CreateVersion7();
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $@"INSERT INTO conversations.contacts (tenant_id, id, channel_instance_id, external_ref, display_name, created_at)
               VALUES ({tenant}, {id}, {channelInstanceId.Value}, {externalRef}, {displayName}, {now})
               ON CONFLICT (tenant_id, channel_instance_id, external_ref) DO NOTHING",
            cancellationToken);

        return await _db.Contacts.AsNoTracking().SingleAsync(c => c.ChannelInstanceId == channelInstanceId && c.ExternalRef == externalRef, cancellationToken);
    }

    public async Task<Guid> GetOrCreateOpenSessionIdAsync(
        Contact contact, Guid organizationId, Guid? businessUnitId, Guid? departmentId, HandlingMode initialHandlingMode, AssociationMode associationMode, DateTimeOffset now, CancellationToken cancellationToken)
    {
        // Hoje só existe a associação por contato (chat): a sessão tem thread_key nulo, e o CHECK do banco recusa qualquer outra combinação. Uma fatia futura que
        // criar a associação por thread terá o SEU comando de inserção, com alvo e predicado próprios (ADR 0012, seção A, item 3): este não se generaliza.
        if (associationMode != AssociationMode.Contact)
        {
            throw new ArgumentOutOfRangeException(nameof(associationMode), associationMode, "Só a associação por contato é suportada.");
        }

        var tenant = _db.CurrentTenantValue;
        var id = Guid.CreateVersion7();
        var modo = (short)initialHandlingMode;
        var associacao = (short)associationMode;

        // Sessão que nasce já em atendimento humano começa no período 1 (o primeiro período humano); em IA, no 0.
        var periodo = initialHandlingMode == HandlingMode.HumanAssisted ? 1L : 0L;

        // O alvo e o predicado do ON CONFLICT casam EXATAMENTE com o índice ux_service_sessions_open_chat (tenant_id, contact_id) WHERE status = 1 AND thread_key IS NULL:
        // o PostgreSQL só aceita o predicado se o índice o implicar, e um ON CONFLICT sem alvo engoliria a violação de qualquer outro índice único.
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $@"INSERT INTO conversations.service_sessions
                 (tenant_id, id, organization_id, business_unit_id, department_id, contact_id, channel_instance_id, status, handling_mode, responder_ref, state_version,
                  last_message_seq, last_inbound_seq, answered_through_seq, active_turn_id, turn_epoch, last_lease_token, last_reply_accepted_at,
                  reply_delivery_failed, attention_raised_for_seq, created_at, last_message_at, closed_at, handling_period, association_mode, thread_key)
               VALUES
                 ({tenant}, {id}, {organizationId}, {businessUnitId}, {departmentId}, {contact.Id}, {contact.ChannelInstanceId.Value}, 1, {modo}, NULL, 1,
                  0, 0, 0, NULL, 0, 0, NULL, FALSE, NULL, {now}, {now}, NULL, {periodo}, {associacao}, NULL)
               ON CONFLICT (tenant_id, contact_id) WHERE status = 1 AND thread_key IS NULL DO NOTHING",
            cancellationToken);

        return await _db.Sessions.AsNoTracking()
            .Where(s => s.ContactId == contact.Id && s.Status == SessionStatus.Open && s.ThreadKey == null)
            .Select(s => s.Id)
            .SingleAsync(cancellationToken);
    }

    public async Task LockStructureSharedAsync(CancellationToken cancellationToken)
    {
        var chave = IaBimeta.SharedKernel.StructureLock.KeyFor(_db.CurrentTenantValue);
        await _db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock_shared(hashtextextended({chave}, 0))", cancellationToken);
    }

    public async Task LockSessionLocationExclusiveAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var chave = IaBimeta.SharedKernel.SessionLocationLock.KeyFor(_db.CurrentTenantValue, sessionId);
        await _db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({chave}, 0))", cancellationToken);
    }

    public async Task<ServiceSession?> LockSessionAsync(Guid sessionId, CancellationToken cancellationToken)
    {
        var tenant = _db.CurrentTenantValue;
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $"SELECT 1 FROM conversations.service_sessions WHERE tenant_id = {tenant} AND id = {sessionId} FOR UPDATE",
            cancellationToken);

        // Lida DEPOIS da trava: o que se vê aqui é o estado atual, e ninguém o muda até o fim da transação.
        return await _db.Sessions.SingleOrDefaultAsync(s => s.Id == sessionId, cancellationToken);
    }

    public async Task<(ServiceSession Session, Message Message)?> LockMessageAsync(Guid messageId, CancellationToken cancellationToken)
    {
        var dono = await _db.Messages.AsNoTracking()
            .Where(m => m.Id == messageId)
            .Select(m => new { m.SessionId })
            .SingleOrDefaultAsync(cancellationToken);
        if (dono is null)
        {
            return null;
        }

        var sessao = await LockSessionAsync(dono.SessionId, cancellationToken);
        if (sessao is null)
        {
            return null;
        }

        var mensagem = await _db.Messages.SingleAsync(m => m.Id == messageId, cancellationToken);
        return (sessao, mensagem);
    }

    public Task<Conversation?> FindSessionConversationAsync(ServiceSession session, CancellationToken cancellationToken) =>
        _db.Conversations.FirstOrDefaultAsync(c => c.SessionId == session.Id && c.ChannelInstanceId == session.ChannelInstanceId, cancellationToken);

    public async Task<Conversation> GetOrCreateConversationAsync(ServiceSession session, DateTimeOffset now, Locale effectiveLocale, LocaleSource localeSource, CancellationToken cancellationToken)
    {
        var tenant = _db.CurrentTenantValue;
        var id = Guid.CreateVersion7();
        var idioma = effectiveLocale.ToString();
        var origem = (short)localeSource;
        await _db.Database.ExecuteSqlInterpolatedAsync(
            $@"INSERT INTO conversations.conversations (tenant_id, id, session_id, contact_id, channel_instance_id, created_at, effective_locale, locale_source)
               VALUES ({tenant}, {id}, {session.Id}, {session.ContactId}, {session.ChannelInstanceId.Value}, {now}, {idioma}, {origem})
               ON CONFLICT (tenant_id, session_id, channel_instance_id) DO NOTHING",
            cancellationToken);

        return await _db.Conversations.AsNoTracking().SingleAsync(c => c.SessionId == session.Id && c.ChannelInstanceId == session.ChannelInstanceId, cancellationToken);
    }

    public Task<Conversation?> FindConversationAsync(Guid conversationId, CancellationToken cancellationToken) =>
        _db.Conversations.AsNoTracking().FirstOrDefaultAsync(c => c.Id == conversationId, cancellationToken);

    public Task<Contact?> FindContactAsync(Guid contactId, CancellationToken cancellationToken) =>
        _db.Contacts.FirstOrDefaultAsync(c => c.Id == contactId, cancellationToken);

    public Task<MessageTranslation?> FindTranslationAsync(Guid messageId, Locale targetLocale, CancellationToken cancellationToken) =>
        _db.Translations.AsNoTracking().FirstOrDefaultAsync(t => t.MessageId == messageId && t.TargetLocale == targetLocale, cancellationToken);

    public Task<Message?> FindMessageByProviderEventAsync(ChannelInstanceId channelInstanceId, string providerEventId, CancellationToken cancellationToken) =>
        _db.Messages.AsNoTracking().FirstOrDefaultAsync(m => m.ChannelInstanceId == channelInstanceId && m.ProviderEventId == providerEventId, cancellationToken);

    public Task<Message?> FindReplyByTurnAsync(Guid sessionId, Guid turnId, CancellationToken cancellationToken) =>
        _db.Messages.AsNoTracking().FirstOrDefaultAsync(m => m.SessionId == sessionId && m.TurnId == turnId, cancellationToken);

    public Task<Message?> FindResendByRequestAsync(Guid requestId, CancellationToken cancellationToken) =>
        _db.Messages.AsNoTracking().FirstOrDefaultAsync(m => m.ResendRequestId == requestId, cancellationToken);

    public Task<bool> HasActiveResendAsync(Guid originalMessageId, CancellationToken cancellationToken) =>
        _db.Messages.AsNoTracking().AnyAsync(
            m => m.ResendOfMessageId == originalMessageId
                && (m.DeliveryState == DeliveryState.Requested
                    || m.DeliveryState == DeliveryState.Queued
                    || m.DeliveryState == DeliveryState.Sending
                    || m.DeliveryState == DeliveryState.SendUnknown),
            cancellationToken);

    public async Task<IReadOnlyList<Message>> RecentMessagesAsync(Guid sessionId, int take, CancellationToken cancellationToken)
    {
        var recentes = await _db.Messages.AsNoTracking()
            .Where(m => m.SessionId == sessionId)
            .OrderByDescending(m => m.OccurredAt).ThenByDescending(m => m.MessageSeq)
            .Take(take)
            .ToListAsync(cancellationToken);

        recentes.Reverse();
        return recentes;
    }

    public Task<Message?> LastOutboundAsync(Guid sessionId, CancellationToken cancellationToken) =>
        _db.Messages.AsNoTracking()
            .Where(m => m.SessionId == sessionId && m.Direction == MessageDirection.Outbound)
            .OrderByDescending(m => m.MessageSeq)
            .FirstOrDefaultAsync(cancellationToken);

    public Task<HandlingTransition?> FindTransitionAsync(Guid sessionId, Guid transitionId, CancellationToken cancellationToken) =>
        _db.Transitions.AsNoTracking().FirstOrDefaultAsync(t => t.SessionId == sessionId && t.TransitionId == transitionId, cancellationToken);

    public void Add(Message message) => _db.Messages.Add(message);

    public Task<SessionTransfer?> FindTransferAsync(Guid sessionId, Guid transferId, CancellationToken cancellationToken) =>
        _db.Transfers.AsNoTracking().FirstOrDefaultAsync(t => t.SessionId == sessionId && t.TransferId == transferId, cancellationToken);

    public void Add(HandlingTransition transition) => _db.Transitions.Add(transition);

    public void Add(SessionTransfer transfer) => _db.Transfers.Add(transfer);

    public void Add(MessageTranslation translation) => _db.Translations.Add(translation);

    public void Add(MessageAttachment attachment) => _db.Attachments.Add(attachment);

    public Task<bool> HasInboundAfterAsync(Guid sessionId, long messageSeq, CancellationToken cancellationToken) =>
        _db.Messages.AsNoTracking().AnyAsync(m => m.SessionId == sessionId && m.Direction == MessageDirection.Inbound && m.MessageSeq > messageSeq, cancellationToken);

    public Task<bool> LastInboundIsOptOutCommandAsync(Guid sessionId, long lastInboundSeq, CancellationToken cancellationToken) =>
        _db.Messages.AsNoTracking().AnyAsync(m => m.SessionId == sessionId && m.Direction == MessageDirection.Inbound && m.InboundSeq == lastInboundSeq && (m.IsOptOutCommand || m.ReceivedWhileStructureBlocked), cancellationToken);

    public async Task LockConsentPhoneAsync(Guid organizationId, string phone, CancellationToken cancellationToken)
    {
        var chave = ConsentAuditEvents.PhoneLockKey(_db.CurrentTenantValue, organizationId, phone);
        await _db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({chave}, 0))", cancellationToken);
    }

    public Task<ContactConsent?> GetLatestConsentAsync(Guid organizationId, string phone, IaBimeta.Conversations.Contracts.ConsentPurpose purpose, CancellationToken cancellationToken) =>
        _db.Consents.AsNoTracking().Where(c => c.OrganizationId == organizationId && c.Phone == phone && c.Purpose == purpose).OrderByDescending(c => c.Seq).FirstOrDefaultAsync(cancellationToken);

    public void Add(ContactConsent consent) => _db.Consents.Add(consent);

    public void Add(OptOutReview review) => _db.OptOutReviews.Add(review);

    public Task<MessageAttachment?> FindAttachmentForUpdateAsync(Guid messageId, CancellationToken cancellationToken) =>
        _db.Attachments.FirstOrDefaultAsync(a => a.MessageId == messageId, cancellationToken);

    public async Task<long> LockAttachmentQuotaAsync(CancellationToken cancellationToken)
    {
        // A trava consultiva é da TRANSAÇÃO e da empresa: quem quer ocupar espaço espera o anterior terminar, então a conta abaixo nunca é feita sobre um valor que outra operação está prestes a mudar. Só o armazenamento
        // das EMPRESAS DIFERENTES corre em paralelo.
        var tenant = _db.CurrentTenantValue;
        var chave = $"attachments-quota:{tenant:N}";
        await _db.Database.ExecuteSqlInterpolatedAsync($"SELECT pg_advisory_xact_lock(hashtextextended({chave}, 0))", cancellationToken);
        return await _db.Attachments.AsNoTracking().Where(a => a.Status == AttachmentStatus.Available).SumAsync(a => a.SizeBytes ?? 0, cancellationToken);
    }

    public Task CommitAsync(CancellationToken cancellationToken) => CommitAsync(Array.Empty<EventEnvelope>(), cancellationToken);

    public async Task CommitAsync(IReadOnlyCollection<EventEnvelope> events, CancellationToken cancellationToken)
    {
        ArgumentNullException.ThrowIfNull(events);

        try
        {
            // O outbox entra no MESMO SaveChanges da mudança de estado: ou os dois são confirmados, ou nenhum (BOUNDARIES.md §12.9).
            if (events.Count > 0 && _outbox is not null)
            {
                _outbox.Stage(_db, events, new TenantId(_db.CurrentTenantValue), _clock.GetUtcNow());
            }

            await _db.SaveChangesAsync(cancellationToken);
            await _transacao.CommitAsync(cancellationToken);
            _confirmada = true;
        }
        catch (DbUpdateException ex) when (PostgresErrors.IsUniqueViolation(ex, MessageConfiguration.ProviderEventIndex))
        {
            throw new DuplicateProviderEventException();
        }
        catch
        {
            // Todo caminho de falha desanexa o que foi adicionado (a mensagem, o consentimento e a ocorrência não podem ficar rastreados sem terem sido gravados).
            _db.ChangeTracker.Clear();
            throw;
        }

        // Só depois da confirmação: o publicador em memória nunca vê evento de uma mudança que não aconteceu.
        if (events.Count > 0 && _publisher is not null)
        {
            await _publisher.PublishAsync(events, cancellationToken);
        }
    }

    public async ValueTask DisposeAsync()
    {
        if (!_confirmada)
        {
            // Sem commit, o descarte desfaz a transação e libera a trava da sessão.
            await _transacao.RollbackAsync();
        }

        await _transacao.DisposeAsync();
    }
}
