namespace IaBimeta.SharedKernel;

/// <summary>
/// O estado da IA do TENANT (Etapa 05), distinto da suspensão da empresa (<see cref="TenantOperationState"/>): <see cref="IsEnabled"/> é falso quando o administrador do tenant desativou a IA (ou a plataforma a bloqueou);
/// <see cref="EnabledSince"/> é o instante da última (re)ativação (nulo se nunca foi desativada). O que nasceu ANTES dele (mensagem, turno, resposta pendente) pertence ao período desativado ou anterior: não é reprocessado
/// nem enviado. Empresa sem configuração de IA vale como habilitada aqui (o AiGateway já trata a falta de configuração como "não configurada").
/// </summary>
public sealed record TenantAiState(bool IsEnabled, DateTimeOffset? EnabledSince);

/// <summary>
/// A porta do atendimento automatizado para saber se a IA do tenant está ativada. Implementada pelo AiGateway e injetada como dependência OPCIONAL (sem ela, a IA vale como ativada, como nos testes de módulo isolado).
/// A suspensão da BImeta continua sendo decidida pelo <see cref="ITenantOperationGate"/> e prevalece sobre este estado.
/// </summary>
public interface ITenantAiGate
{
    Task<TenantAiState> GetAsync(TenantId tenantId, CancellationToken cancellationToken = default);
}
