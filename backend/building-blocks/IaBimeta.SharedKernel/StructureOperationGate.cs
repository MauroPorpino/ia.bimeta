namespace IaBimeta.SharedKernel;

/// <summary>
/// A situação OPERACIONAL EFETIVA de um contexto da estrutura empresarial (Etapa 06, decisão 08). Distinta da situação cadastral: uma unidade cadastrada como ativa está bloqueada se a organização está inativa.
/// <see cref="BlockedBy"/> diz qual estrutura bloqueia (<c>organization</c>, <c>business-unit</c>, <c>department</c>, <c>coverage</c> — setor de outra organização que não atende o contexto — ou <c>not-found</c>), sem expor dados. O conjunto pode crescer: consumidores usam só <see cref="IsOperational"/> e nunca tratam um motivo desconhecido como operacional. <see cref="OperationalSince"/> é a MAIOR reativação
/// entre as estruturas do contexto: o que nasceu antes dele (mensagem, turno, envio pendente) pertence ao período do bloqueio e NÃO é processado automaticamente depois da reativação.
/// </summary>
public sealed record StructureOperationState(bool IsOperational, string? BlockedBy, DateTimeOffset? OperationalSince)
{
    /// <summary>
    /// R4-05: o contexto NÃO é atendido pela abrangência configurada do setor (nem o próprio, nem o da organização responsável). Diferente de uma inativação (suspensão que termina quando a estrutura é reativada), a retirada da abrangência é uma
    /// recusa que vale para a operação já criada: se a abrangência voltar, o corte de atendimento (<see cref="OperationalSince"/>) torna a operação antiga obsoleta. Por isso o consumidor encerra a operação (cancela ou falha de modo visível e
    /// definitivo) em vez de reenfileirá-la indefinidamente.
    /// </summary>
    public bool IsCoverageBlocked => !IsOperational && BlockedBy == "coverage";

    /// <summary>
    /// R8-01: só preenchido quando o chamador informou a evidência da recepção (<see cref="ReceiptEvidence"/>): a mensagem chegou ANTES de uma restauração que alterou a cadeia deste contexto (uma reativação ou um atendimento por abrangência que
    /// não estava confirmado no instante da recepção). Contexto continuamente operacional, ou restauração que não alterou o contexto (outra localização, outra abrangência, transação desfeita), nunca marca.
    /// </summary>
    public bool ReceivedBeforeRestoration { get; init; }

    public static StructureOperationState Operational { get; } = new(true, null, null);

    public static StructureOperationState Blocked(string by) => new(false, by, null);
}

/// <summary>
/// Porta do processamento automático e das operações administrativas para saber se um contexto (organização, unidade, setor) pode operar. Implementada pelo Tenancy; os módulos a recebem como dependência
/// OPCIONAL (sem ela, o contexto é operacional, como nos testes de módulo isolado). FALHA FECHADA: estrutura inexistente, de outro tenant ou incoerente (unidade fora da organização) NÃO é operacional.
/// A suspensão do tenant continua sendo do <see cref="ITenantOperationGate"/>.
/// </summary>
public interface IStructureOperationGate
{
    /// <param name="receipt">R8-01: a evidência da recepção de uma mensagem (opcional). Com ela, o estado devolve <see cref="StructureOperationState.ReceivedBeforeRestoration"/>, julgado pelo Tenancy sobre as restaurações que alteraram ESTE contexto.</param>
    Task<StructureOperationState> GetAsync(TenantId tenantId, Guid organizationId, Guid? businessUnitId, Guid? departmentId, CancellationToken cancellationToken = default, ReceiptEvidence? receipt = null);
}

/// <summary>
/// R8-01: a evidência durável da ORDEM da recepção de uma mensagem do cliente: o instante (relógio da aplicação, só como reserva) e o snapshot transacional do PostgreSQL tomado pelo Receiver (<c>pg_current_snapshot()</c>). O snapshot prova,
/// sem depender de relógio, se uma transação (por exemplo, uma restauração de estrutura) estava CONFIRMADA no instante da recepção. Sem snapshot (evento antigo, origem sem Inbox), vale o instante.
/// </summary>
public sealed record ReceiptEvidence(DateTimeOffset At, string? Snapshot);

/// <summary>
/// DE-E06-022 e DE-E06-023: a operação humana ORDINÁRIA que efetiva uma alteração (prioridade do atendimento, vínculo manual do cliente) foi recusada porque o contexto estrutural do atendimento (organização, unidade, setor ou
/// abrangência) não opera. A verificação ocorre sob a trava estrutural COMPARTILHADA, dentro da transação do efeito; nada foi alterado nem gravado (o estado anterior e o histórico ficam intactos). A apresentação a traduz em 409 com
/// <c>code = StructureNotOperational</c>. Não é um desfecho de segurança: a revogação de acesso, o consentimento e a recepção de mensagens não passam por aqui.
/// </summary>
public sealed class StructureNotOperationalException : Exception
{
    public StructureNotOperationalException(string message)
        : base(message)
    {
    }
}
