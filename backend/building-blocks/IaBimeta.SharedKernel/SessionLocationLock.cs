namespace IaBimeta.SharedKernel;

/// <summary>
/// R5-01 (quinta auditoria): a chave da trava consultiva que ESTABILIZA a localização (organização, unidade, setor) de UMA sessão de atendimento. A transferência (Conversations) a toma em modo EXCLUSIVO até o commit; toda operação
/// que autoriza ou verifica o contexto estrutural a partir dessa localização (prioridade do atendimento, vínculo manual do cliente) a toma em modo COMPARTILHADO e RELÊ a localização depois de obtê-la. Assim a localização lida é a
/// válida no momento da efetivação: uma transferência concorrente ou espera a operação confirmar, ou já confirmou e a releitura vê o destino. A trava estrutural do tenant (<see cref="StructureLock"/>) é compartilhada entre
/// transferências e essas operações e, sozinha, NÃO as ordena entre si. Ordem fixa das travas: estrutural do tenant (compartilhada) → localização da sessão. Premissa: os módulos compartilham o mesmo banco PostgreSQL.
/// </summary>
public static class SessionLocationLock
{
    public static string KeyFor(Guid tenantId, Guid sessionId) => $"conversations.session-location|{tenantId:N}|{sessionId:N}";

    public static string KeyFor(TenantId tenantId, Guid sessionId)
    {
        ArgumentNullException.ThrowIfNull(tenantId);
        return KeyFor(tenantId.Value, sessionId);
    }
}
