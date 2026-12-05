namespace IaBimeta.Audit.Contracts;

/// <summary>
/// O que registrar. Tenant, ator e data NÃO fazem parte da entrada: vêm do contexto confiável e do relógio.
/// Não há campo de texto livre: a trilha nunca guarda senha, token nem segredo.
/// </summary>
/// <param name="Operation">Nome estável da operação, em minúsculas (por exemplo, <c>identity.login</c>).</param>
/// <param name="ResourceType">Tipo do recurso afetado (por exemplo, <c>user</c>).</param>
/// <param name="ResourceId">Identificador do recurso, quando há. Apenas letras, números e <c>_ . : -</c>.</param>
/// <param name="IdempotencyKey">
/// Opcional. Quem entrega a mesma entrada mais de uma vez (a entrega pelo menos uma vez de um outbox) informa a mesma chave: a trilha
/// grava UM evento por <c>(tenant, chave)</c> e a repetição é aceita sem duplicar. Sem chave, cada gravação é um evento novo.
/// </param>
/// <param name="Reason">
/// H06-UI-09 (decisão de 05/12/2026, alternativa B): o CÓDIGO do motivo predefinido que a pessoa escolheu ao confirmar uma operação administrativa sensível de usuário (por exemplo, <c>saiu-da-empresa</c>). Não é texto livre: o Identity só aceita códigos da lista fixa
/// da operação. A trilha mantém a validação defensiva de formato (até 300 caracteres, sem caracteres de controle). Todas as demais chamadas o deixam nulo.
/// </param>
public sealed record AuditEntry(string Operation, string ResourceType, string? ResourceId, AuditOutcome Outcome, Guid? IdempotencyKey = null, string? Reason = null);
