namespace IaBimeta.Tenancy.Contracts.Queries;

/// <summary>Onde um setor está: a organização responsável, a unidade (nula = setor direto na organização) e a situação cadastral.</summary>
public sealed record DepartmentPlacement(Guid OrganizationId, Guid? BusinessUnitId, bool IsActive);

/// <summary>
/// Consulta à estrutura empresarial do tenant do contexto atual (Etapa 06): onde está um setor e se ele atende uma organização/unidade (abrangência, decisão 04). Só leitura de estrutura; não concede permissão
/// alguma: quem usa o resultado continua intersectando com as autorizações efetivas do usuário.
/// </summary>
public interface IStructureDirectory
{
    /// <summary>O posicionamento do setor, ou <c>null</c> se ele não existe no tenant do contexto.</summary>
    /// <exception cref="IaBimeta.SharedKernel.TenantContextRequiredException">Não há contexto de tenant confiável.</exception>
    Task<DepartmentPlacement?> FindDepartmentAsync(Guid departmentId, CancellationToken cancellationToken = default);

    /// <summary>
    /// O setor ATENDE a organização (e, se informada, a unidade)? Exclusivo de unidade: só a unidade dele. Direto na organização sem compartilhamento: só a organização. Centralizado: todas as unidades da organização
    /// responsável. Selecionado: as listadas (organização inteira ou unidade). Todo o tenant: qualquer uma. Setor inexistente ou de outro tenant: falso. Não considera a situação ativa/inativa.
    /// </summary>
    Task<bool> DepartmentServesAsync(Guid departmentId, Guid organizationId, Guid? businessUnitId, CancellationToken cancellationToken = default);
}
