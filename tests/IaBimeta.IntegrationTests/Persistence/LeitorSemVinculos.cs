using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;

namespace IaBimeta.IntegrationTests.Persistence;

/// <summary>R4-04: leitor de vínculos de teste que responde com sucesso e sem vínculos (abrangência integral da organização já autorizada). O <c>SessionAuthenticator</c> exige o leitor.</summary>
internal sealed class LeitorSemVinculos : IStructureLinkReader
{
    public Task<IReadOnlyList<StructureLink>> ListAsync(TenantId tenantId, Guid userId, CancellationToken cancellationToken) =>
        Task.FromResult<IReadOnlyList<StructureLink>>([]);
}
