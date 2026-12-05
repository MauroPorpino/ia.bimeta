using IaBimeta.Conversations.Application;
using IaBimeta.Conversations.Contracts;
using IaBimeta.Conversations.Contracts.Queries;
using IaBimeta.Conversations.Domain;
using IaBimeta.SharedKernel;
using Microsoft.EntityFrameworkCore;

namespace IaBimeta.Conversations.Infrastructure;

/// <summary>
/// A leitura de despacho: a mensagem de saída, o contato dela (o destinatário no provedor) e a instância de canal da conversa. Toda consulta passa pelo filtro global por tenant do
/// <see cref="ConversationsDbContext"/>, e o contato é buscado pelo mesmo tenant e pela mesma instância de canal da mensagem. Sem rastreamento.
/// </summary>
internal sealed class OutboundDispatchReader : IOutboundDispatchReader
{
    private readonly ConversationsDbContext _db;

    public OutboundDispatchReader(ConversationsDbContext db)
    {
        _db = db;
    }

    public async Task<IReadOnlyList<UndeliveredOutboundView>> ListUndeliveredAsync(
        IReadOnlyCollection<Guid>? organizationIds, StructureScope? scope, DateTimeOffset createdBefore, int take, CancellationToken cancellationToken)
    {
        var pendentes = new[] { DeliveryState.Requested, DeliveryState.Queued, DeliveryState.Sending };
        var consulta =
            from mensagem in _db.Messages.AsNoTracking()
            where mensagem.Direction == MessageDirection.Outbound
                && mensagem.DeliveryState != null && pendentes.Contains(mensagem.DeliveryState.Value)
                && mensagem.CreatedAt < createdBefore
            join sessao in Escopo(_db.Sessions.AsNoTracking(), scope) on mensagem.SessionId equals sessao.Id
            select new { mensagem, sessao.OrganizationId };

        if (organizationIds is not null)
        {
            consulta = consulta.Where(l => organizationIds.Contains(l.OrganizationId));
        }

        var linhas = await consulta.OrderBy(l => l.mensagem.CreatedAt).ThenBy(l => l.mensagem.Id).Take(take).ToListAsync(cancellationToken);
        return linhas
            .Select(l => new UndeliveredOutboundView(l.mensagem.Id, l.mensagem.SessionId, l.OrganizationId, l.mensagem.ChannelInstanceId, l.mensagem.DeliveryState!.Value, l.mensagem.CreatedAt))
            .ToList();
    }

    private static IQueryable<ServiceSession> Escopo(IQueryable<ServiceSession> sessoes, StructureScope? scope) =>
        scope is null ? sessoes : scope.Apply(sessoes, s => s.OrganizationId, s => s.BusinessUnitId, s => s.DepartmentId);

    public async Task<OutboundDispatchView?> FindAsync(Guid messageId, CancellationToken cancellationToken)
    {
        var linha = await (
            from mensagem in _db.Messages.AsNoTracking()
            where mensagem.Id == messageId && mensagem.Direction == MessageDirection.Outbound
            join sessao in _db.Sessions.AsNoTracking() on mensagem.SessionId equals sessao.Id
            join contato in _db.Contacts.AsNoTracking() on sessao.ContactId equals contato.Id
            select new { mensagem, contato.ExternalRef, sessao.OrganizationId, sessao.BusinessUnitId, sessao.DepartmentId })
            .FirstOrDefaultAsync(cancellationToken);

        if (linha is null)
        {
            return null;
        }

        // O arquivo que o atendente enviou (ADR 0031): só o que ainda está disponível; sem ele, a mensagem de arquivo segue sem Attachment e o Sender não a envia.
        OutboundAttachmentInfo? arquivo = null;
        if (linha.mensagem.Kind != MessageKind.Text)
        {
            var anexo = await _db.Attachments.AsNoTracking()
                .FirstOrDefaultAsync(a => a.MessageId == messageId && a.Direction == MessageDirection.Outbound && a.Status == AttachmentStatus.Available, cancellationToken);
            if (anexo is { MimeType: { } tipo, FileName: { } nome, SizeBytes: { } tamanho })
            {
                arquivo = new OutboundAttachmentInfo(anexo.Kind, tipo, nome, tamanho, anexo.Caption);
            }
        }

        return new OutboundDispatchView(
            linha.mensagem.Id,
            linha.mensagem.SessionId,
            linha.mensagem.ChannelInstanceId,
            linha.ExternalRef,
            linha.mensagem.Author,
            linha.mensagem.Text,
            linha.mensagem.DeliveryState,
            linha.mensagem.ChannelData,
            arquivo,
            linha.mensagem.Kind,
            linha.mensagem.ReplyKind,
            linha.OrganizationId,
            linha.BusinessUnitId,
            linha.DepartmentId);
    }
}
