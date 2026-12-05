using IaBimeta.SharedKernel;

namespace IaBimeta.Tenancy.Domain;

/// <summary>
/// Setor. Sempre tem uma organização responsável; a unidade é opcional (setor direto na organização, decisão 01). A abrangência (<see cref="Coverage"/>) define o que o setor atende (decisão 04); as estruturas
/// listadas ficam em <see cref="DepartmentCoverage"/>. Sem exclusão física.
/// </summary>
public sealed class Department : ITenantOwned
{
    public const int NameMaxLength = 120;

    // Usado pela fábrica e pelo EF Core (que liga os parâmetros às propriedades pelo nome).
    private Department(Guid id, TenantId tenantId, Guid organizationId, Guid? businessUnitId, string name, DateTimeOffset createdAt)
    {
        Id = id;
        TenantId = tenantId;
        OrganizationId = organizationId;
        BusinessUnitId = businessUnitId;
        Name = name;
        CreatedAt = createdAt;
        Coverage = DepartmentCoverageMode.Own;
        IsActive = true;
        StatusChangedAt = createdAt;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    /// <summary>A organização responsável (dona) do setor.</summary>
    public Guid OrganizationId { get; }

    /// <summary>A unidade do setor; nulo = setor direto na organização.</summary>
    public Guid? BusinessUnitId { get; }

    public string Name { get; private set; }

    public string? Description { get; private set; }

    public DepartmentCoverageMode Coverage { get; private set; }

    public bool IsActive { get; private set; }

    public DateTimeOffset StatusChangedAt { get; private set; }

    public DateTimeOffset? ReactivatedAt { get; private set; }

    public DateTimeOffset CreatedAt { get; }

    /// <summary>Setor da unidade <paramref name="businessUnitId"/> (que pertence à organização <paramref name="organizationId"/>) ou, com unidade nula, direto na organização.</summary>
    public static Department Create(TenantId tenantId, Guid organizationId, Guid? businessUnitId, string name, DateTimeOffset now)
    {
        ArgumentNullException.ThrowIfNull(tenantId);

        if (organizationId == Guid.Empty)
        {
            throw new TenancyValidationException("O setor precisa de uma organização responsável.");
        }

        if (businessUnitId == Guid.Empty)
        {
            throw new TenancyValidationException("A unidade informada para o setor é inválida.");
        }

        var nomeValido = (name ?? string.Empty).Trim();
        if (nomeValido.Length == 0 || nomeValido.Length > NameMaxLength)
        {
            throw new TenancyValidationException($"O nome do setor deve ter de 1 a {NameMaxLength} caracteres.");
        }

        return new Department(Guid.CreateVersion7(), tenantId, organizationId, businessUnitId, nomeValido, now);
    }

    public void UpdateDetails(string name, string? description)
    {
        Name = StructureRules.RequireName(name, "do setor");
        Description = StructureRules.OptionalText(description, StructureRules.DescriptionMaxLength, "A descrição");
    }

    public void SetCoverage(DepartmentCoverageMode coverage)
    {
        if (!Enum.IsDefined(coverage))
        {
            throw new TenancyValidationException("A abrangência informada não existe.");
        }

        Coverage = coverage;
    }

    /// <summary>
    /// A abrangência configurada deste setor atende a organização (e unidade) informada? Regra única, usada pela consulta pública e pelo gate operacional (Ratificação 01, 30/11/2026). <c>AllTenant</c> é dinâmico: toda
    /// organização do MESMO tenant (o chamador carrega a estrutura com o tenant explícito) entra sem cadastro adicional; isso não concede nenhuma permissão a usuário algum. <paramref name="coverages"/> só
    /// importa no modo <see cref="DepartmentCoverageMode.Selected"/>.
    /// </summary>
    public bool Serves(Guid organizationId, Guid? businessUnitId, IReadOnlyCollection<DepartmentCoverage>? coverages) =>
        Coverage switch
        {
            DepartmentCoverageMode.Own => OrganizationId == organizationId && BusinessUnitId == businessUnitId,
            DepartmentCoverageMode.AllOrganization => OrganizationId == organizationId,
            DepartmentCoverageMode.AllTenant => true,
            DepartmentCoverageMode.Selected => coverages is not null && coverages.Any(c => c.OrganizationId == organizationId && (c.BusinessUnitId is null || c.BusinessUnitId == businessUnitId)),
            _ => false,
        };

    /// <summary>
    /// R4-02 (quarta auditoria, 01/12/2026): a regra CENTRAL de abrangência para um contexto operacional (organização, unidade), usada pelo gate e pelo diretório, para TODOS os contextos, inclusive o da organização responsável
    /// (propriedade administrativa e abrangência operacional são conceitos independentes: ser proprietária não dá autorização operacional). Com a unidade informada vale <see cref="Serves"/>. Com a unidade OMITIDA (consulta de nível
    /// organizacional, por exemplo um mapeamento ou um vínculo no nível da organização) o contexto é atendido se a abrangência alcança a ORGANIZAÇÃO de algum modo: <c>Own</c> e <c>AllOrganization</c> só para a organização responsável;
    /// <c>AllTenant</c> para todas; <c>Selected</c> se existe ao menos um alvo dela (organização inteira ou alguma unidade). A ausência de unidade nunca amplia o que a abrangência não alcança.
    /// </summary>
    public bool ServesContext(Guid organizationId, Guid? businessUnitId, IReadOnlyCollection<DepartmentCoverage>? coverages) =>
        businessUnitId is not null
            ? Serves(organizationId, businessUnitId, coverages)
            : Coverage switch
            {
                DepartmentCoverageMode.Own or DepartmentCoverageMode.AllOrganization => OrganizationId == organizationId,
                DepartmentCoverageMode.AllTenant => true,
                DepartmentCoverageMode.Selected => coverages is not null && coverages.Any(c => c.OrganizationId == organizationId),
                _ => false,
            };

    public bool SetActive(bool active, DateTimeOffset now)
    {
        if (IsActive == active)
        {
            return false;
        }

        IsActive = active;
        StatusChangedAt = now;
        if (active)
        {
            ReactivatedAt = now;
        }

        return true;
    }
}
