using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;

namespace IaBimeta.Identity.Tests;

/// <summary>R4-04: leitor de vínculos de teste que responde COM SUCESSO e sem vínculos (a abrangência integral da organização já autorizada, DE-E06-015).</summary>
public sealed class LeitorDeVinculosVazio : IStructureLinkReader
{
    public Task<IReadOnlyList<StructureLink>> ListAsync(TenantId tenantId, Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<StructureLink>>([]);
}

/// <summary>R4-04: leitor de teste que devolve os vínculos informados (leitura bem-sucedida com vínculos).</summary>
public sealed class LeitorDeVinculosFixo(params StructureLink[] vinculos) : IStructureLinkReader
{
    public Task<IReadOnlyList<StructureLink>> ListAsync(TenantId tenantId, Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<StructureLink>>(vinculos);
}

/// <summary>R4-04: leitor de teste cuja leitura FALHA (a autenticação nunca pode seguir com abrangência ampliada).</summary>
public sealed class LeitorDeVinculosQueFalha : IStructureLinkReader
{
    public Task<IReadOnlyList<StructureLink>> ListAsync(TenantId tenantId, Guid userId, CancellationToken cancellationToken) =>
        throw new InvalidOperationException("Falha simulada na leitura dos vínculos.");
}
