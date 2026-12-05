using IaBimeta.Conversations.Contracts;
using IaBimeta.Conversations.Contracts.Commands;
using IaBimeta.Conversations.Contracts.Events;
using IaBimeta.Conversations.Domain;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Contracts.Queries;

namespace IaBimeta.Conversations.Application;

/// <summary>
/// Entrada do Channels no Conversations: recebe a mensagem do cliente com idempotência, atribui a ordem, e aplica o estado
/// do conteúdo e o status de entrega. Só um contexto de sistema chama (<see cref="Permission.SystemOperation"/>). O tenant
/// vem do contexto confiável, nunca do comando. O texto da mensagem é guardado como veio; o idioma da conversa nova é
/// escolhido por <see cref="LocaleResolution"/> e o idioma do tenant só entra como suposição de último recurso.
/// </summary>
public sealed class InboundMessageService : IConversationIngestion
{
    private readonly IConversationStore _store;
    private readonly IOrganizationDirectory _organizations;
    private readonly IBusinessUnitDirectory _units;
    private readonly IDepartmentDirectory _departments;
    private readonly ITenantSettings _tenantSettings;
    private readonly IRequestContextAccessor _context;
    private readonly TimeProvider _clock;
    private readonly IChannelUnitAuthorization _channelUnits;
    private readonly IStructureOperationGate? _structureGate;

    public InboundMessageService(
        IConversationStore store,
        IOrganizationDirectory organizations,
        IBusinessUnitDirectory units,
        IDepartmentDirectory departments,
        ITenantSettings tenantSettings,
        IRequestContextAccessor context,
        TimeProvider clock,
        IChannelUnitAuthorization channelUnits,
        IStructureOperationGate? structureGate = null)
    {
        _structureGate = structureGate;
        _store = store;
        _organizations = organizations;
        _units = units;
        _departments = departments;
        _tenantSettings = tenantSettings;
        _context = context;
        _clock = clock;
        _channelUnits = channelUnits;
    }

    public async Task<IngestInboundMessageResult> IngestInboundMessageAsync(IngestInboundMessageCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var contexto = _context.GetRequired();
        contexto.Require(Permission.SystemOperation);

        // Valida a forma antes de qualquer consulta ou gravação (as regras de formato moram no domínio).
        if (command.ChannelInstanceId.IsEmpty)
        {
            throw new ConversationsValidationException("A instância de canal é obrigatória.");
        }

        var evento = ConversationLimits.ValidateProviderEventId(command.ProviderEventId);

        var contato = Contact.Create(contexto.TenantId, command.ChannelInstanceId, command.ContactExternalRef, command.ContactDisplayName, DateTimeOffset.UnixEpoch);
        if (!Enum.IsDefined(command.Kind))
        {
            throw new ConversationsValidationException("O tipo da mensagem é inválido.");
        }

        // O modo inicial é o vocabulário único de HandlingMode: AI ou Human. Hybrid (AiSupervised) ainda não foi especificado.
        if (!Enum.IsDefined(command.InitialHandlingMode) || command.InitialHandlingMode == HandlingMode.AiSupervised)
        {
            throw new ConversationsValidationException("O modo inicial deve ser IA autônoma ou atendimento humano; o modo híbrido ainda não está especificado.");
        }

        // O modo de associação: hoje só existe o do contato (chat). Qualquer outro valor é RECUSADO antes de ler ou gravar qualquer coisa, e nunca rebaixado
        // para o contato: rebaixar trataria uma mensagem de outro tipo de associação (a thread de e-mail, de uma fatia posterior) como chat (ADR 0012, seção B).
        if (command.AssociationMode != AssociationMode.Contact)
        {
            throw new ConversationsValidationException("O modo de associação informado ainda não é suportado: só a associação por contato (chat).");
        }

        Message.ValidateText(command.Text, command.Kind, required: command.Kind == MessageKind.Text);
        if (command.ProviderTimestamp == default)
        {
            throw new ConversationsValidationException("O momento da mensagem no provedor é obrigatório.");
        }

        // A mídia (ADR 0028): só áudio, imagem e documento têm arquivo; a forma é conferida ANTES de qualquer acesso ao armazenamento.
        if (command.Attachment is { } midia)
        {
            if (command.Kind is not (MessageKind.Audio or MessageKind.Image or MessageKind.Document))
            {
                throw new ConversationsValidationException("Só áudio, imagem e documento têm arquivo.");
            }

            _ = MessageAttachment.CreatePending(contexto.TenantId, Guid.NewGuid(), Guid.NewGuid(), command.Kind, midia, DateTimeOffset.UnixEpoch);
        }

        // Metadados do canal (A3): validados na forma ANTES de qualquer acesso ao armazenamento, e guardados com a mensagem (versão e pares, sem interpretá-los). Uma duplicata
        // não os regrava: a primeira gravação vale, e a repetição devolve a mensagem que já existe.
        if (command.ChannelData is { } dadosDoCanal)
        {
            ConversationLimits.ValidateChannelData(dadosDoCanal);
        }

        // Caminho rápido da duplicata: o mesmo evento do provedor já gravado devolve o resultado original, sem travar nada.
        var existente = await _store.FindMessageByProviderEventAsync(command.ChannelInstanceId, evento, cancellationToken);
        if (existente is not null)
        {
            return Duplicate(existente);
        }

        // A unidade e o setor responsáveis são identificados e validados (um canal pode representar várias unidades, ARCH §6).
        // Quem escolhe entre as autorizadas do canal é o Channels; aqui se confere o que é do tenant (organização, unidade, setor)
        // e, na sessão nova, que a unidade está autorizada para o número (mais abaixo, sob a trava da sessão).
        if (!await _organizations.ExistsAsync(command.OrganizationId, cancellationToken))
        {
            throw new ConversationsValidationException("A organização informada não existe neste tenant.");
        }

        var unidadeId = command.BusinessUnitId;
        if (command.DepartmentId is { } setorId)
        {
            var unidadeDoSetor = await _departments.FindBusinessUnitIdAsync(setorId, cancellationToken)
                ?? throw new ConversationsValidationException("O setor informado não existe neste tenant.");
            if (unidadeId is not null && unidadeId != unidadeDoSetor)
            {
                throw new ConversationsValidationException("O setor informado não pertence à unidade informada.");
            }

            unidadeId = unidadeDoSetor;
        }

        if (unidadeId is { } unidade
            && await _units.FindOrganizationIdAsync(unidade, cancellationToken) != command.OrganizationId)
        {
            throw new ConversationsValidationException("A unidade informada não existe ou não pertence à organização informada.");
        }

        try
        {
            return await RegistrarAsync(contexto, command, evento, contato.ExternalRef, unidadeId, cancellationToken);
        }
        catch (DuplicateProviderEventException)
        {
            // Outra transação gravou o mesmo evento no mesmo instante: o índice único decidiu, e o resultado é o dela.
            var gravado = await _store.FindMessageByProviderEventAsync(command.ChannelInstanceId, evento, cancellationToken)
                ?? throw new InvalidOperationException("O evento duplicado do provedor não foi encontrado depois do conflito.");
            return Duplicate(gravado);
        }
    }

    // Folga entre o instante da recepção e o da transferência para considerar a localização de origem (só adiciona marcas).
    private static readonly TimeSpan TransferClockMargin = TimeSpan.FromSeconds(5);

    private async Task<IngestInboundMessageResult> RegistrarAsync(
        RequestContext contexto,
        IngestInboundMessageCommand command,
        string evento,
        string referenciaDoContato,
        Guid? unidadeId,
        CancellationToken cancellationToken)
    {
        var agora = _clock.GetUtcNow();

        // Uma sessão fechada entre achar e travar é rara (o encerramento é uma ação administrativa): tenta de novo.
        // R5-03: o estado estrutural é lido ANTES de abrir a transação (nunca numa segunda conexão enquanto a do registro está presa: sob concorrência alta isso esgota o pool). O alvo é a localização da sessão aberta do
        // contato ou, se ele não tem, a do comando; se, sob a trava, a sessão estiver noutra localização (transferida no intervalo), a tentativa se repete com a localização real.
        (Guid Org, Guid? Unit, Guid? Dept)? alvoConhecido = null;
        Guid? sessaoConhecida = null;
        var evidencia = command.ReceivedAt is { } recebida ? new ReceiptEvidence(recebida, command.ReceiptSnapshot) : null;
        for (var tentativa = 0; tentativa < 3; tentativa++)
        {
            var aberta = alvoConhecido is null ? await _store.FindOpenSessionLocationAsync(command.ChannelInstanceId, referenciaDoContato, cancellationToken) : null;
            var alvo = alvoConhecido ?? (aberta is { } a ? (a.OrganizationId, a.BusinessUnitId, a.DepartmentId) : (command.OrganizationId, unidadeId, command.DepartmentId));
            var sessaoPrevia = sessaoConhecida ?? aberta?.SessionId;
            var estrutura = _structureGate is null ? null : await _structureGate.GetAsync(contexto.TenantId, alvo.Org, alvo.Unit, alvo.Dept, cancellationToken, evidencia);

            // R8-01: a localização pode mudar entre a recepção e o processamento. Se a sessão foi transferida DEPOIS da recepção (com folga de relógio, só no sentido conservador), a mensagem chegou numa localização de ORIGEM: ela também é julgada
            // (restauração que a alterou depois da recepção, ou bloqueio ainda vigente). Só consulta o histórico de transferências quando há evidência e a sessão existe; a minoria.
            var origemMarca = false;
            if (evidencia is not null && _structureGate is not null && sessaoPrevia is { } previa)
            {
                foreach (var origem in await _store.ListTransferOriginsSinceAsync(previa, evidencia.Snapshot, evidencia.At - TransferClockMargin, cancellationToken))
                {
                    var estadoDaOrigem = await _structureGate.GetAsync(contexto.TenantId, alvo.Org, origem.BusinessUnitId, origem.DepartmentId, cancellationToken, evidencia);
                    if (!estadoDaOrigem.IsOperational || estadoDaOrigem.ReceivedBeforeRestoration)
                    {
                        origemMarca = true;
                        break;
                    }
                }
            }

            await using var trabalho = await _store.BeginAsync(cancellationToken);

            var contato = await trabalho.GetOrCreateContactAsync(command.ChannelInstanceId, referenciaDoContato, command.ContactDisplayName, agora, cancellationToken);
            var sessaoId = await trabalho.GetOrCreateOpenSessionIdAsync(
                contato, command.OrganizationId, unidadeId, command.DepartmentId, command.InitialHandlingMode, command.AssociationMode, agora, cancellationToken);
            var sessao = await trabalho.LockSessionAsync(sessaoId, cancellationToken);
            if (sessao is null || !sessao.IsOpen)
            {
                continue;
            }

            if (sessao.OrganizationId != alvo.Org || sessao.BusinessUnitId != alvo.Unit || sessao.DepartmentId != alvo.Dept)
            {
                alvoConhecido = (sessao.OrganizationId, sessao.BusinessUnitId, sessao.DepartmentId);
                sessaoConhecida = sessao.Id;
                continue;
            }

            // R5-03: SEM a trava estrutural, de propósito. Quem registra uma mensagem não pode esperar a confirmação de uma restauração em curso: uma mensagem que chega enquanto o contexto ainda é BLOQUEADO (estado confirmado) é do período
            // do bloqueio, e esperar a confirmação a faria parecer posterior a ela. A classificação é pelo estado CONFIRMADO lido imediatamente antes da transação do registro, nunca por relógio: lido bloqueado, a mensagem é marcada; lido operacional
            // depois de a restauração confirmar, o instante da mensagem (tomado ao início do registro, quando ela chegou) é, no pior caso, anterior ao corte e o corte temporal a descarta (lado seguro).
            // Sob a trava da sessão: dois eventos iguais simultâneos se enfileiram aqui, e o segundo vê o primeiro.
            var duplicada = await trabalho.FindMessageByProviderEventAsync(command.ChannelInstanceId, evento, cancellationToken);
            if (duplicada is not null)
            {
                return Duplicate(duplicada);
            }

            // Roteamento inicial: a unidade da sessão NOVA precisa estar entre as autorizadas do número. Só vale para a sessão
            // recém-criada (sem mensagens): uma sessão já aberta, inclusive uma transferida, não é reencaminhada por mensagem
            // nova, e recusar a mensagem do cliente por causa de uma associação revogada depois perderia o que ele disse.
            // Sob a trava da sessão a pergunta é atual, e recusar aqui descarta a transação inteira (nem contato nem sessão ficam).
            if (sessao.LastMessageSeq == 0
                && sessao.BusinessUnitId is { } unidadeDaSessao
                && !await _channelUnits.IsBusinessUnitAuthorizedAsync(command.ChannelInstanceId, unidadeDaSessao, cancellationToken))
            {
                throw new ChannelUnitNotAuthorizedException();
            }

            var conversa = await trabalho.FindSessionConversationAsync(sessao, cancellationToken);
            if (conversa is null)
            {
                // Conversa nova: o idioma sai do que se sabe do cliente e só no fim do idioma do tenant, marcado como suposição.
                var padraoDoTenant = await _tenantSettings.GetDefaultLocaleAsync(cancellationToken);
                var (idioma, origem) = LocaleResolution.ForNewConversation(contato.PreferredLocale, command.ContactLocaleHint, command.ChannelDefaultLocale, padraoDoTenant);
                conversa = await trabalho.GetOrCreateConversationAsync(sessao, agora, idioma, origem, cancellationToken);
            }

            var registro = sessao.RegisterInbound(command.ProviderTimestamp, agora);
            var mensagem = Message.CreateInbound(
                contexto.TenantId, sessao.Id, conversa.Id, command.ChannelInstanceId, registro, evento, command.ProviderTimestamp, command.Kind, command.Text, agora, command.MessageLocale,
                command.ChannelData);
            // R5-03: a ADMISSÃO. O estado estrutural CONFIRMADO do contexto da sessão foi lido logo antes da transação do registro (acima), e a marca vai com a mensagem. Se o contexto não opera agora, a mensagem é preservada mas NUNCA vira entrada de
            // processamento automático, mesmo que a restauração seja confirmada em seguida (a decisão é pela ordem de confirmação no banco, não por relógio). Se opera agora e é inativado logo depois, o consumidor recusa (gate no
            // processamento); se foi inativado e restaurado sem ninguém observar, o corte temporal (OperationalSince) a torna obsoleta. Falha de leitura propaga (a ingestão é refeita), nunca admite por engano.
            var bloqueada = false;
            // R8-01: a mensagem que esperou no Inbox é julgada por EVIDÊNCIA da ordem da recepção, não por contenção de trava nem por relógio sozinho. O Tenancy compara o snapshot que o Receiver tomou ao receber com as transações de
            // restauração que de fato alteraram a cadeia da localização EFETIVA da sessão (alvo): ela chegou antes de uma restauração deste contexto? Contexto continuamente operacional, abrangência que continuou atendendo o contexto,
            // transação desfeita e restauração de OUTRO contexto nunca marcam. Se a sessão foi transferida depois da recepção, a localização de ORIGEM também é julgada (ver acima).
            if ((estrutura is not null && (!estrutura.IsOperational || estrutura.ReceivedBeforeRestoration)) || origemMarca)
            {
                mensagem.MarkReceivedWhileStructureBlocked();
                bloqueada = true;
            }

            trabalho.Add(mensagem);
            if (command.Attachment is { } arquivo)
            {
                // O registro do arquivo nasce Pending na MESMA transação da mensagem: o atendente já vê "processando" e o Channels busca o arquivo depois.
                trabalho.Add(MessageAttachment.CreatePending(contexto.TenantId, mensagem.Id, sessao.Id, mensagem.Kind, arquivo, agora));
            }

            // A saída do cliente (ADR 0041, seção 5; E2.5): a decisão é determinística e o efeito (revogação ou ocorrência de possível saída), a auditoria e o evento entram na MESMA transação da mensagem,
            // sob a trava da sessão. A reentrega do mesmo evento do provedor já saiu acima (duplicada), então a decisão acontece uma única vez por mensagem.
            var eventos = new List<EventEnvelope>();
            var comandoDeSaida = await ApplyOptOutAsync(trabalho, contexto, sessao, contato, mensagem, eventos, agora, cancellationToken);
            eventos.Insert(
                0,
                ConversationEventFactory.Create(
                    contexto.TenantId,
                    sessao.Id,
                    ConversationEventTypes.InboundMessageRegistered,
                    new InboundMessageRegisteredV1(sessao.Id, conversa.Id, mensagem.Id, registro.InboundSeq, mensagem.Kind, mensagem.ContentState, registro.LateArrival, mensagem.ChannelInstanceId, comandoDeSaida, bloqueada),
                    agora));
            await trabalho.CommitAsync(eventos, cancellationToken);

            return new IngestInboundMessageResult(
                IngestOutcome.Registered, sessao.Id, conversa.Id, mensagem.Id, registro.InboundSeq, registro.MessageSeq, registro.LateArrival, mensagem.ContentState);
        }

        throw new InvalidOperationException("Não foi possível obter uma sessão aberta para o contato.");
    }

    /// <summary>
    /// Decide e aplica a saída do cliente para a mensagem recém-criada (ainda não gravada). Devolve <c>true</c> SÓ para o comando confirmado (<c>IsOptOutCommand</c>). Confirmado: revoga, na ORGANIZAÇÃO DA SESSÃO, as finalidades
    /// da política que ainda não estão revogadas (origem <c>CustomerKeyword</c>, evidência = mensagem e palavra, nunca o texto livre) e levanta <c>OptOutRevoked</c>; sem telefone E.164 (contato opaco) não há o que revogar, e a
    /// resposta automática continua suprimida. Ambíguo ou linguagem natural: NÃO revoga, abre a ocorrência (uma por mensagem) e levanta <c>PossibleOptOut</c>. Nenhum modelo de IA participa.
    /// </summary>
    private static async Task<bool> ApplyOptOutAsync(
        IConversationUnitOfWork trabalho, RequestContext contexto, ServiceSession sessao, Contact contato, Message mensagem, List<EventEnvelope> eventos, DateTimeOffset agora, CancellationToken cancellationToken)
    {
        if (mensagem.Kind != MessageKind.Text)
        {
            return false;
        }

        var ultima = await trabalho.LastOutboundAsync(sessao.Id, cancellationToken);
        var sinais = OptOutContext.NoOutbound;
        if (ultima is not null)
        {
            var dados = ultima.ChannelDataValues;
            sinais = new OptOutContext(
                true,
                ultima.Author,
                dados is not null && dados.ContainsKey(ChannelDataKeys.TemplateName),
                dados is not null && dados.TryGetValue(ChannelDataKeys.FlowExpectsFreeText, out var marcador) && marcador == "1",
                await trabalho.HasInboundAfterAsync(sessao.Id, ultima.MessageSeq, cancellationToken));
        }

        var decisao = OptOutDecider.Decide(mensagem.Kind, mensagem.Text, sinais, OptOutPolicy.Default);
        switch (decisao.Kind)
        {
            case OptOutDecisionKind.PossibleOptOut:
                {
                    var ocorrencia = OptOutReview.Open(contexto.TenantId, sessao.OrganizationId, sessao.Id, mensagem.Id, decisao.Reason!.Value, decisao.Keyword, agora);
                    trabalho.Add(ocorrencia);
                    eventos.Add(ConsentAuditEvents.Opened(contexto, ocorrencia, agora));
                    eventos.Add(ConversationEventFactory.Create(
                        contexto.TenantId, sessao.Id, ConversationEventTypes.SessionAttentionRaised, new SessionAttentionRaisedV1(sessao.Id, SessionAttentionReason.PossibleOptOut, 0, 0), agora));
                    return false;
                }

            case OptOutDecisionKind.Confirmed:
                {
                    if (E164PhoneNumber.TryNormalize(contato.ExternalRef, out var telefone))
                    {
                        // A mesma trava do registro de consentimento: a revogação e um registro concorrente do mesmo telefone se serializam. A coleta é o instante da mensagem no provedor (nunca no futuro).
                        await trabalho.LockConsentPhoneAsync(sessao.OrganizationId, telefone, cancellationToken);
                        var coleta = mensagem.ProviderTimestamp is { } instante && instante < agora ? instante : agora;
                        foreach (var finalidade in OptOutPolicy.Default.Purposes)
                        {
                            var atual = await trabalho.GetLatestConsentAsync(sessao.OrganizationId, telefone, finalidade, cancellationToken);
                            if (atual is { Status: ConsentStatus.Revoked })
                            {
                                continue; // já revogada: nada a acrescentar
                            }

                            var linha = ContactConsent.Create(
                                contexto.TenantId, sessao.OrganizationId, telefone, finalidade, ConsentStatus.Revoked, ConsentOrigin.CustomerKeyword, $"message:{mensagem.Id:N}:keyword:{decisao.Keyword}", coleta, ActorKind.System, null, null, sessao.Id, mensagem.Id, agora);
                            trabalho.Add(linha);
                            eventos.Add(ConsentAuditEvents.Record(contexto, ConsentAuditEvents.KeywordRevokeOperation, linha, agora));
                        }
                    }

                    // O marcador vai com a mensagem (mesma transação): nem agora nem depois, quando outra mensagem reabrir o processamento, a IA ou o fluxo a tratam como entrada.
                    mensagem.MarkAsOptOutCommand();
                    eventos.Add(ConversationEventFactory.Create(
                        contexto.TenantId, sessao.Id, ConversationEventTypes.SessionAttentionRaised, new SessionAttentionRaisedV1(sessao.Id, SessionAttentionReason.OptOutRevoked, 0, 0), agora));
                    return true;
                }

            default:
                return false;
        }
    }

    public async Task<ContentChangeResult> SetMessageContentAsync(SetMessageContentCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var contexto = _context.GetRequired();
        contexto.Require(Permission.SystemOperation);
        Message.ValidateText(command.Text, MessageKind.Text, required: true);

        await using var trabalho = await _store.BeginAsync(cancellationToken);
        if (await trabalho.LockMessageAsync(command.MessageId, cancellationToken) is not var (sessao, mensagem))
        {
            return new ContentChangeResult(ContentChangeOutcome.MessageNotFound, null);
        }

        var resultado = mensagem.SetContent(command.Text);
        if (resultado != ContentChangeOutcome.Changed)
        {
            return new ContentChangeResult(resultado, mensagem.ContentState);
        }

        await trabalho.CommitAsync(
            new[]
            {
                ConversationEventFactory.Create(
                    contexto.TenantId,
                    sessao.Id,
                    ConversationEventTypes.MessageContentReady,
                    new MessageContentReadyV1(sessao.Id, mensagem.Id, mensagem.InboundSeq!.Value, mensagem.ReceivedWhileStructureBlocked),
                    _clock.GetUtcNow()),
            },
            cancellationToken);
        return new ContentChangeResult(ContentChangeOutcome.Changed, mensagem.ContentState);
    }

    public async Task<ContentChangeResult> FailMessageContentAsync(FailMessageContentCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var contexto = _context.GetRequired();
        contexto.Require(Permission.SystemOperation);
        var motivo = ConversationLimits.ValidateReason(command.Reason);

        await using var trabalho = await _store.BeginAsync(cancellationToken);
        if (await trabalho.LockMessageAsync(command.MessageId, cancellationToken) is not var (sessao, mensagem))
        {
            return new ContentChangeResult(ContentChangeOutcome.MessageNotFound, null);
        }

        var resultado = mensagem.FailContent();
        if (resultado != ContentChangeOutcome.Changed)
        {
            return new ContentChangeResult(resultado, mensagem.ContentState);
        }

        await trabalho.CommitAsync(
            new[]
            {
                ConversationEventFactory.Create(
                    contexto.TenantId,
                    sessao.Id,
                    ConversationEventTypes.MessageContentFailed,
                    new MessageContentFailedV1(sessao.Id, mensagem.Id, mensagem.InboundSeq!.Value, motivo, mensagem.ReceivedWhileStructureBlocked),
                    _clock.GetUtcNow()),
            },
            cancellationToken);
        return new ContentChangeResult(ContentChangeOutcome.Changed, mensagem.ContentState);
    }

    public async Task<DeliveryStatusResult> RecordDeliveryStatusAsync(RecordDeliveryStatusCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var contexto = _context.GetRequired();
        contexto.Require(Permission.SystemOperation);

        if (!Enum.IsDefined(command.State))
        {
            throw new ConversationsValidationException("O estado de entrega é inválido.");
        }

        if (!Enum.IsDefined(command.Evidence))
        {
            throw new ConversationsValidationException("A origem da evidência do status é inválida.");
        }

        // A declaração humana só CONFIRMA o envio (DP-08; ADR 0011, seção F): nunca produz falha, expiração, entrega nem leitura. A recusa vem antes de ler ou
        // gravar qualquer coisa, e a máquina de estados do envio não muda: a origem padrão do provedor segue exatamente como era.
        if (!IsEvidenceAllowed(command.Evidence, command.State))
        {
            return new DeliveryStatusResult(DeliveryStatusOutcome.EvidenceNotAllowed, null);
        }

        var motivo = DeliveryStateRules.IsDefinitiveFailure(command.State) ? ConversationLimits.ValidateReason(command.FailureReason) : null;

        await using var trabalho = await _store.BeginAsync(cancellationToken);
        if (await trabalho.LockMessageAsync(command.MessageId, cancellationToken) is not var (sessao, mensagem))
        {
            return new DeliveryStatusResult(DeliveryStatusOutcome.MessageNotFound, null);
        }

        if (mensagem.Direction != MessageDirection.Outbound)
        {
            return new DeliveryStatusResult(DeliveryStatusOutcome.NotAnOutboundMessage, null);
        }

        if (!mensagem.TryApplyDelivery(command.State, motivo))
        {
            // O status nunca regride: igual, anterior ou depois de um estado final é ignorado.
            return new DeliveryStatusResult(DeliveryStatusOutcome.Ignored, mensagem.DeliveryState);
        }

        var eventos = new List<EventEnvelope>();
        if (DeliveryStateRules.IsDefinitiveFailure(command.State))
        {
            // COV-3: a falha definitiva NÃO altera AnsweredThroughSeq, NÃO cria turno de IA. Só marca e sinaliza (ao ContactCenter).
            sessao.MarkReplyDeliveryFailed();
            eventos.Add(ConversationEventFactory.Create(
                contexto.TenantId,
                sessao.Id,
                ConversationEventTypes.OutboundMessageFailed,
                new OutboundMessageFailedV1(mensagem.Id, sessao.Id, mensagem.CoveredThroughSeq ?? sessao.AnsweredThroughSeq, motivo!),
                _clock.GetUtcNow()));
        }
        else if (command.State is DeliveryState.Sent or DeliveryState.Delivered or DeliveryState.Read)
        {
            sessao.ClearReplyDeliveryFailed();
        }

        // Os eventos (se houver) entram no outbox na mesma transação da mudança de estado.
        await trabalho.CommitAsync(eventos, cancellationToken);

        return new DeliveryStatusResult(DeliveryStatusOutcome.Applied, mensagem.DeliveryState);
    }

    /// <summary>Só a declaração humana tem restrição: ela confirma <see cref="DeliveryState.Sent"/> e nada mais.</summary>
    private static bool IsEvidenceAllowed(EvidenceSource evidence, DeliveryState state) =>
        evidence != EvidenceSource.Manual || state == DeliveryState.Sent;

    public async Task<RecordTranslationResult> RecordMessageTranslationAsync(RecordMessageTranslationCommand command, CancellationToken cancellationToken = default)
    {
        ArgumentNullException.ThrowIfNull(command);
        var contexto = _context.GetRequired();
        contexto.Require(Permission.SystemOperation);

        if (command.TargetLocale is null)
        {
            throw new ConversationsValidationException("O idioma da tradução é obrigatório.");
        }

        Message.ValidateText(command.Text, MessageKind.Text, required: true);
        ConversationLimits.ValidateProvenance(command.Provenance);

        // A sessão da mensagem é travada: duas traduções simultâneas do mesmo par se enfileiram, e a segunda vê a primeira.
        await using var trabalho = await _store.BeginAsync(cancellationToken);
        if (await trabalho.LockMessageAsync(command.MessageId, cancellationToken) is not var (_, mensagem))
        {
            return new RecordTranslationResult(RecordTranslationOutcome.MessageNotFound, null);
        }

        if (mensagem.ContentState != ContentState.Ready || mensagem.Text is null)
        {
            return new RecordTranslationResult(RecordTranslationOutcome.ContentNotReady, null);
        }

        var existente = await trabalho.FindTranslationAsync(mensagem.Id, command.TargetLocale, cancellationToken);
        if (existente is not null)
        {
            // Nunca sobrescreve: a mesma tradução é idempotente, e uma diferente é conflito.
            return new RecordTranslationResult(
                string.Equals(existente.Text, command.Text, StringComparison.Ordinal) ? RecordTranslationOutcome.AlreadyRecorded : RecordTranslationOutcome.Conflict,
                existente.Id);
        }

        var traducao = MessageTranslation.Create(contexto.TenantId, mensagem, command.TargetLocale, command.Text, command.Provenance, _clock.GetUtcNow());
        trabalho.Add(traducao);
        await trabalho.CommitAsync(cancellationToken);
        return new RecordTranslationResult(RecordTranslationOutcome.Recorded, traducao.Id);
    }

    private static IngestInboundMessageResult Duplicate(Message existente) => new(
        IngestOutcome.Duplicate,
        existente.SessionId,
        existente.ConversationId,
        existente.Id,
        existente.InboundSeq ?? 0,
        existente.MessageSeq,
        existente.LateArrival,
        existente.ContentState);
}
