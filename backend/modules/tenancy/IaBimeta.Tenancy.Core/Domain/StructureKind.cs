namespace IaBimeta.Tenancy.Domain;

/// <summary>Tipo de estrutura nos registros de mudança (situação, abrangência, edição).</summary>
public enum StructureKind
{
    Organization = 1,
    BusinessUnit = 2,
    Department = 3,
}

/// <summary>
/// Abrangência de um setor (decisão 04). <c>Own</c>: só a própria unidade (ou, se o setor não tem unidade, só a organização responsável). <c>Selected</c>: as unidades/organizações listadas.
/// <c>AllOrganization</c>: todas as unidades, atuais e futuras, da organização responsável. <c>AllTenant</c>: todas as organizações e unidades do tenant, atuais e futuras. Nunca atravessa tenants.
/// </summary>
public enum DepartmentCoverageMode
{
    Own = 1,
    Selected = 2,
    AllOrganization = 3,
    AllTenant = 4,
}
