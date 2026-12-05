namespace IaBimeta.SharedKernel;

/// <summary>
/// A chave da trava consultiva (<c>pg_advisory_xact_lock</c>) que ORDENA, por tenant, a alteração da situação de uma estrutura (Tenancy, modo exclusivo) e toda operação que PÕE um atendimento numa estrutura de destino
/// (Conversations, modo compartilhado, na transferência). Quem confirma uma transferência segura o modo compartilhado até o fim da própria transação e lê o gate DENTRO dela; quem desativa uma estrutura toma o modo exclusivo e só
/// grava depois que as transferências em curso terminaram, e as seguintes já leem a estrutura inativa. É por tenant (tenants diferentes nunca se esperam) e vale entre instâncias da API e do Worker, porque a trava é do banco.
/// Premissa documentada: os módulos que a usam compartilham o mesmo banco PostgreSQL (esquemas distintos), como em todas as implantações atuais.
/// </summary>
public static class StructureLock
{
    public static string KeyFor(Guid tenantId) => $"tenancy.structure|{tenantId:N}";

    public static string KeyFor(TenantId tenantId)
    {
        ArgumentNullException.ThrowIfNull(tenantId);
        return KeyFor(tenantId.Value);
    }
}
