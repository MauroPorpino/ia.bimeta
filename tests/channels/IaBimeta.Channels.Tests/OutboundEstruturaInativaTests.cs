using System.Reflection;
using IaBimeta.Audit.Contracts.Commands;
using IaBimeta.Channels.Application;
using IaBimeta.Channels.Contracts;
using IaBimeta.Channels.Contracts.Providers;
using IaBimeta.Channels.Domain;
using IaBimeta.Conversations.Contracts;
using IaBimeta.Conversations.Contracts.Commands;
using IaBimeta.Conversations.Contracts.Events;
using IaBimeta.Conversations.Contracts.Queries;
using IaBimeta.SharedKernel;

namespace IaBimeta.Channels.Tests;

/// <summary>
/// Etapa 06, decisão 08: organização, unidade ou setor da sessão INATIVO (ou bloqueado por uma superior) no Sender. A entrega é ADIADA sem gastar tentativa e sem tocar no provedor; o pedido anterior à última
/// reativação da estrutura falha de forma definitiva e visível, sem envio automático. Falha fechada se o gate não consegue ler o estado.
/// </summary>
public class OutboundEstruturaInativaTests
{
    private static readonly TenantId Tenant = new(Guid.Parse("a0000000-0000-0000-0000-000000000006"));
    private static readonly DateTimeOffset Agora = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid Org = Guid.Parse("b0000000-0000-0000-0000-000000000001");
    private static readonly Guid Unidade = Guid.Parse("b0000000-0000-0000-0000-000000000002");

    private class ProxyQueFalha : DispatchProxy
    {
        public List<string> Chamadas { get; } = new();

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Chamadas.Add(targetMethod!.Name);
            throw new InvalidOperationException($"Chamada inesperada: {targetMethod.Name}");
        }
    }

    private class ProxyQueGrava : DispatchProxy
    {
        public List<(string Metodo, object? Argumento)> Chamadas { get; } = new();

        protected override object? Invoke(MethodInfo? targetMethod, object?[]? args)
        {
            Chamadas.Add((targetMethod!.Name, args is { Length: > 0 } ? args[0] : null));
            var retorno = targetMethod.ReturnType;
            if (retorno == typeof(Task))
            {
                return Task.CompletedTask;
            }

            if (retorno.IsGenericType && retorno.GetGenericTypeDefinition() == typeof(Task<>))
            {
                var tipo = retorno.GetGenericArguments()[0];
                var padrao = tipo.IsValueType ? Activator.CreateInstance(tipo) : null;
                return typeof(Task).GetMethod(nameof(Task.FromResult))!.MakeGenericMethod(tipo).Invoke(null, new[] { padrao });
            }

            return retorno.IsValueType && retorno != typeof(void) ? Activator.CreateInstance(retorno) : null;
        }
    }

    private sealed class PortaDeEstrutura : IStructureOperationGate
    {
        public StructureOperationState Estado { get; set; } = StructureOperationState.Operational;

        public bool Falha { get; set; }

        public List<(Guid Org, Guid? Unidade, Guid? Setor)> Consultas { get; } = new();

        public Task<StructureOperationState> GetAsync(TenantId tenantId, Guid organizationId, Guid? businessUnitId, Guid? departmentId, CancellationToken cancellationToken = default, ReceiptEvidence? receipt = null)
        {
            Consultas.Add((organizationId, businessUnitId, departmentId));
            return Falha ? throw new InvalidOperationException("sem leitura") : Task.FromResult(Estado);
        }
    }

    private sealed class DespachoEmMemoria : IOutboundMessageStore
    {
        public List<OutboundMessage> Itens { get; } = new();

        public Task<OutboundMessage?> FindByOperationAsync(Guid operationId, CancellationToken cancellationToken) => Task.FromResult(Itens.FirstOrDefault(m => m.OperationId == operationId));

        public Task<OutboundMessage?> FindByProviderMessageIdAsync(string providerMessageId, CancellationToken cancellationToken) => Task.FromResult(Itens.FirstOrDefault(m => m.ProviderMessageId == providerMessageId));

        public Task<bool> TryAddAsync(OutboundMessage message, CancellationToken cancellationToken)
        {
            Itens.Add(message);
            return Task.FromResult(true);
        }

        public Task SaveAsync(CancellationToken cancellationToken) => Task.CompletedTask;
    }

    private sealed class ConsultaComEstrutura : IOutboundDispatchQueries
    {
        public Task<OutboundDispatchView?> GetAsync(Guid messageId, CancellationToken cancellationToken = default) =>
            Task.FromResult<OutboundDispatchView?>(new OutboundDispatchView(
                messageId, Guid.NewGuid(), new ChannelInstanceId(Guid.NewGuid()), "5511999990000", MessageAuthor.Human, "Olá", DeliveryState.Requested, null, null, MessageKind.Text, null, Org, Unidade, null));
    }

    private sealed class RelogioFixo(DateTimeOffset agora) : TimeProvider
    {
        public override DateTimeOffset GetUtcNow() => agora;
    }

    private sealed class Cenario
    {
        public Cenario(PortaDeEstrutura porta)
        {
            Porta = porta;
            Despacho = new DespachoEmMemoria();
            Ingestao = DispatchProxy.Create<IConversationIngestion, ProxyQueGrava>();
            Provedor = DispatchProxy.Create<IChannelProviderAdapter, ProxyQueFalha>();
            Handler = new OutboundMessageRequestedHandler(
                new ConsultaComEstrutura(),
                DispatchProxy.Create<IOutboundAttachmentReader, ProxyQueFalha>(),
                Ingestao,
                DispatchProxy.Create<IChannelRepository, ProxyQueFalha>(),
                DispatchProxy.Create<ISecretProtector, ProxyQueFalha>(),
                new ChannelProviderAdapters(Array.Empty<IChannelProviderAdapter>()),
                Despacho,
                DispatchProxy.Create<IAccountSendStateStore, ProxyQueFalha>(),
                new ChannelSendingOptions(),
                DispatchProxy.Create<IAuditWriter, ProxyQueFalha>(),
                new RelogioFixo(Agora),
                null,
                null,
                porta);
        }

        public PortaDeEstrutura Porta { get; }

        public DespachoEmMemoria Despacho { get; }

        public IConversationIngestion Ingestao { get; }

        public IChannelProviderAdapter Provedor { get; }

        public OutboundMessageRequestedHandler Handler { get; }

        public IEnumerable<(string Metodo, object? Argumento)> StatusGravados => ((ProxyQueGrava)(object)Ingestao).Chamadas;

        public (EventEnvelope Envelope, OutboundMessageRequestedV1 Payload) Pedido(DateTimeOffset ocorridoEm)
        {
            var payload = new OutboundMessageRequestedV1(Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), Guid.NewGuid(), null, new ChannelInstanceId(Guid.NewGuid()));
            return (new EventEnvelope(Guid.NewGuid(), Handler.EventType, 1, Tenant, Guid.NewGuid(), null, payload.SessionId.ToString(), ocorridoEm, payload), payload);
        }
    }

    [Fact]
    public async Task Estrutura_inativa_adia_a_entrega_sem_gastar_tentativa_e_sem_chamar_o_provedor()
    {
        var porta = new PortaDeEstrutura { Estado = StructureOperationState.Blocked("organization") };
        var c = new Cenario(porta);
        var (envelope, _) = c.Pedido(Agora);

        var resultado = await c.Handler.HandleAsync(envelope, default);

        Assert.Equal(HandlerOutcome.Defer, resultado.Outcome);
        Assert.Equal("structure-inactive", resultado.Reason);
        Assert.Equal((Org, (Guid?)Unidade, (Guid?)null), Assert.Single(porta.Consultas));
        Assert.All(c.Despacho.Itens, i => Assert.Equal(0, i.Attempts));
        Assert.Empty(((ProxyQueFalha)(object)c.Provedor).Chamadas);
        Assert.Empty(c.StatusGravados); // a mensagem segue pendente (guardada), nunca marcada como falha só por estar adiada
    }

    [Fact]
    public async Task Pedido_anterior_a_reativacao_da_estrutura_falha_de_forma_definitiva_e_visivel_sem_chamar_o_provedor()
    {
        var c = new Cenario(new PortaDeEstrutura { Estado = new StructureOperationState(true, null, Agora) });
        var (envelope, payload) = c.Pedido(Agora.AddHours(-2));

        var resultado = await c.Handler.HandleAsync(envelope, default);

        Assert.Equal(HandlerOutcome.Success, resultado.Outcome);
        var despacho = Assert.Single(c.Despacho.Itens);
        Assert.Equal(OutboundState.Failed, despacho.State);
        Assert.Equal("structure-reactivated", despacho.ErrorCode);
        Assert.Equal(0, despacho.Attempts);
        Assert.Empty(((ProxyQueFalha)(object)c.Provedor).Chamadas);

        var comando = Assert.IsType<RecordDeliveryStatusCommand>(Assert.Single(c.StatusGravados).Argumento);
        Assert.Equal(payload.MessageId, comando.MessageId);
        Assert.Equal(DeliveryState.Failed, comando.State);
    }

    [Fact]
    public async Task Sem_leitura_do_estado_da_estrutura_o_envio_nao_acontece_falha_fechada()
    {
        var c = new Cenario(new PortaDeEstrutura { Falha = true });
        var (envelope, _) = c.Pedido(Agora);

        var resultado = await c.Handler.HandleAsync(envelope, default);

        Assert.Equal(HandlerOutcome.Defer, resultado.Outcome);
        Assert.Equal("structure-inactive", resultado.Reason);
        Assert.Empty(((ProxyQueFalha)(object)c.Provedor).Chamadas);
    }
}
