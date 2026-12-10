using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;

namespace IaBimeta.Identity.Application;

/// <summary>Persistência dos vínculos do usuário com unidades e setores, no tenant do contexto da operação.</summary>
public interface IStructureLinkStore
{
    Task<IReadOnlyList<UserStructureLink>> ListByUserAsync(Guid userId, CancellationToken cancellationToken);

    Task<UserStructureLink?> FindAsync(Guid userId, Guid linkId, CancellationToken cancellationToken);

    Task<UserStructureLink?> FindExactAsync(Guid userId, Guid organizationId, Guid? businessUnitId, Guid? departmentId, CancellationToken cancellationToken);

    Task AddAsync(UserStructureLink link, CancellationToken cancellationToken);

    Task RemoveAsync(UserStructureLink link, CancellationToken cancellationToken);
}

/// <summary>Leitura dos vínculos para montar o principal a cada requisição (tenant explícito, sem depender do contexto ambiente).</summary>
public interface IStructureLinkReader
{
    Task<IReadOnlyList<StructureLink>> ListAsync(TenantId tenantId, Guid userId, CancellationToken cancellationToken);
}

/// <summary>Persistência dos mapeamentos de identificadores externos, no tenant do contexto da operação.</summary>
public interface IStructureMappingStore
{
    Task<IReadOnlyList<StructureMapping>> ListAsync(Guid connectionId, MappedStructureKind? kind, string? search, CancellationToken cancellationToken);

    Task<StructureMapping?> FindAsync(Guid connectionId, Guid mappingId, CancellationToken cancellationToken);

    Task<StructureMapping?> FindByCodeAsync(Guid connectionId, MappedStructureKind kind, string externalCode, CancellationToken cancellationToken);

    /// <summary>
    /// Grava; código repetido na conexão e tipo, ou estrutura já mapeada na conexão, vira <see cref="StructureMappingConflictException"/>. E071-08-04: a gravação roda numa transação que toma PRIMEIRO a trava de admissão do tenant (a mesma de toda
    /// alteração de autoridade) e chama <paramref name="authorize"/> antes de escrever; se negar, nada é gravado. Só código do Identity: nenhuma trava do Tenancy é tomada aqui.
    /// </summary>
    Task AddAsync(StructureMapping mapping, Func<CancellationToken, Task> authorize, CancellationToken cancellationToken);

    /// <summary>Grava as alterações rastreadas do mapeamento sob a trava de admissão do tenant, com <paramref name="authorize"/> antes da escrita (E071-08-04).</summary>
    Task SaveChangesAsync(TenantId tenantId, Func<CancellationToken, Task> authorize, CancellationToken cancellationToken);
}

/// <summary>O mapeamento é ambíguo na conexão: o código já aponta para outra estrutura do mesmo tipo, ou a estrutura já tem outro código nesta conexão.</summary>
public sealed class StructureMappingConflictException : Exception
{
    public StructureMappingConflictException(string message)
        : base(message)
    {
    }
}
