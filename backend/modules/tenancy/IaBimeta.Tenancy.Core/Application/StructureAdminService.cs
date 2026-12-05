using IaBimeta.Audit.Contracts;
using IaBimeta.Audit.Contracts.Commands;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Domain;

namespace IaBimeta.Tenancy.Application;

public sealed record OrganizationInput(string Name, string? LegalName, string? TradeName, string? TaxId, string? Country, string? TimeZone, string? Phone, string? Email, string? Address);

public sealed record BusinessUnitInput(string Name, BusinessUnitKind Kind, string? TaxId, string? Address, string? Phone, string? Email, string? TimeZone);

public sealed record CoverageTarget(Guid OrganizationId, Guid? BusinessUnitId);

/// <summary>
/// Administração da estrutura empresarial pelo próprio tenant (Etapa 06, decisões 02, 03, 04 e 08): dados cadastrais, setores diretos na organização, abrangência dos setores, ativação e desativação com motivo e
/// histórico. Tenant e permissões vêm do contexto confiável; a permissão é avaliada sobre a organização do recurso carregado (nunca sobre dado do corpo). Sem exclusão física. O CNPJ é só informação cadastral:
/// nunca concede acesso nem identifica ninguém.
/// </summary>
public sealed class StructureAdminService
{
    private readonly IStructureStore _store;
    private readonly IOrganizationRepository _organizations;
    private readonly IBusinessUnitRepository _units;
    private readonly IDepartmentRepository _departments;
    private readonly IRequestContextAccessor _context;
    private readonly TimeProvider _clock;
    private readonly IAuditWriter _audit;

    public StructureAdminService(
        IStructureStore store,
        IOrganizationRepository organizations,
        IBusinessUnitRepository units,
        IDepartmentRepository departments,
        IRequestContextAccessor context,
        TimeProvider clock,
        IAuditWriter audit)
    {
        _store = store;
        _organizations = organizations;
        _units = units;
        _departments = departments;
        _context = context;
        _clock = clock;
        _audit = audit;
    }

    // ---------------------------------------------------------------- Organizações

    public async Task<OrganizationView> CreateOrganizationAsync(OrganizationInput input, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        await AuditedAccess.RequireAsync(_audit, contexto, Permission.OrganizationCreate, null, "tenancy.organization.create", "organization", null, cancellationToken);

        // H06-RN-01: a verificação da unicidade do CNPJ e a gravação acontecem sob a trava estrutural do tenant (a mesma da última organização ativa): dois cadastros simultâneos nunca gravam o mesmo CNPJ.
        return await _store.RunExclusiveAsync(contexto.TenantId, ct => CreateOrganizationExclusiveAsync(contexto, input, ct), cancellationToken);
    }

    private async Task<OrganizationView> CreateOrganizationExclusiveAsync(RequestContext contexto, OrganizationInput input, CancellationToken cancellationToken)
    {
        var agora = _clock.GetUtcNow();
        var organizacao = Organization.Create(contexto.TenantId, input.Name, agora);
        var pais = StructureRules.RequireCountry(input.Country ?? StructureRules.DefaultCountry); // P1 (10ª auditoria): o país normalizado vale para a unicidade E para a gravação
        await RequireTaxIdAvailableAsync(contexto, StructureKind.Organization, organizacao.Id, organizacao.Id, false, StructureRules.NormalizeTaxId(input.TaxId, pais), cancellationToken);
        organizacao.UpdateDetails(input.Name, input.LegalName, input.TradeName, input.TaxId, pais, input.TimeZone ?? StructureRules.DefaultTimeZone, input.Phone, input.Email, input.Address);
        await _organizations.AddAsync(organizacao, cancellationToken);

        _store.AddChange(StructureChange.Record(contexto.TenantId, StructureKind.Organization, organizacao.Id, "create", null, organizacao.Name, null, ActorId(contexto), agora));
        await _store.SaveAsync(cancellationToken);
        await _audit.WriteAsync(new AuditEntry("tenancy.organization.create", "organization", organizacao.Id.ToString(), AuditOutcome.Success), cancellationToken);

        return OrganizationView.From(organizacao);
    }

    public async Task<OrganizationView> UpdateOrganizationAsync(Guid id, OrganizationInput input, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        return await _store.RunExclusiveAsync(contexto.TenantId, ct => UpdateOrganizationExclusiveAsync(contexto, id, input, ct), cancellationToken);
    }

    private async Task<OrganizationView> UpdateOrganizationExclusiveAsync(RequestContext contexto, Guid id, OrganizationInput input, CancellationToken cancellationToken)
    {
        var organizacao = await LoadVisibleOrganizationAsync(contexto, id, cancellationToken);
        await AuditedAccess.RequireAsync(_audit, contexto, Permission.StructureManage, id, "tenancy.organization.update", "organization", id.ToString(), cancellationToken);
        await RequireWholeOrganizationAsync(contexto, id, "tenancy.organization.update", "organization", id, cancellationToken);

        var antes = Describe(organizacao);
        var pais = StructureRules.RequireCountry(input.Country ?? organizacao.Country); // P1 (10ª auditoria): normalizado antes da unicidade; o mesmo valor é gravado
        var novoCnpj = StructureRules.NormalizeTaxId(input.TaxId, pais);

        // Só quando o CNPJ muda: um dado legado conflitante não bloqueia a edição de outros campos nem é alterado em silêncio.
        if (!string.Equals(novoCnpj, organizacao.TaxId, StringComparison.Ordinal))
        {
            await RequireTaxIdAvailableAsync(contexto, StructureKind.Organization, id, id, false, novoCnpj, cancellationToken);
        }

        organizacao.UpdateDetails(input.Name, input.LegalName, input.TradeName, input.TaxId, pais, input.TimeZone ?? organizacao.TimeZone, input.Phone, input.Email, input.Address);
        _store.AddChange(StructureChange.Record(contexto.TenantId, StructureKind.Organization, id, "update", antes, Describe(organizacao), null, ActorId(contexto), _clock.GetUtcNow()));
        await _store.SaveAsync(cancellationToken);
        await _audit.WriteAsync(new AuditEntry("tenancy.organization.update", "organization", id.ToString(), AuditOutcome.Success), cancellationToken);

        return OrganizationView.From(organizacao);
    }

    public async Task<OrganizationView?> GetOrganizationAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        var organizacao = await _store.FindOrganizationAsync(id, cancellationToken);
        return organizacao is null || !contexto.IsAllowed(Permission.OrganizationRead, id) ? null : OrganizationView.From(organizacao);
    }

    public async Task<IReadOnlyList<OrganizationView>> ListOrganizationsAsync(StructureFilter filter, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        var visiveis = contexto.OrganizationsWithPermission(Permission.OrganizationRead);
        var lista = await _store.ListOrganizationsAsync(filter, cancellationToken);
        return lista.Where(o => visiveis is null || visiveis.Contains(o.Id)).Select(OrganizationView.From).ToList();
    }

    // ---------------------------------------------------------------- Unidades

    public async Task<BusinessUnitView> CreateUnitAsync(Guid organizationId, BusinessUnitInput input, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        return await _store.RunExclusiveAsync(contexto.TenantId, ct => CreateUnitExclusiveAsync(contexto, organizationId, input, ct), cancellationToken);
    }

    private async Task<BusinessUnitView> CreateUnitExclusiveAsync(RequestContext contexto, Guid organizationId, BusinessUnitInput input, CancellationToken cancellationToken)
    {
        var organizacao = await LoadVisibleOrganizationAsync(contexto, organizationId, cancellationToken);
        await AuditedAccess.RequireAsync(_audit, contexto, Permission.StructureManage, organizationId, "tenancy.business-unit.create", "organization", organizationId.ToString(), cancellationToken);
        await RequireWholeOrganizationAsync(contexto, organizationId, "tenancy.business-unit.create", "organization", organizationId, cancellationToken);
        RequireActiveParent(organizacao.IsActive, "A organização está inativa: reative-a antes de criar unidades.");

        var agora = _clock.GetUtcNow();
        var unidade = BusinessUnit.Create(contexto.TenantId, organizationId, input.Name, input.Kind, agora);
        await RequireTaxIdAvailableAsync(contexto, StructureKind.BusinessUnit, unidade.Id, organizationId, input.Kind == BusinessUnitKind.Headquarters, StructureRules.NormalizeTaxId(input.TaxId, organizacao.Country), cancellationToken);
        unidade.UpdateDetails(input.Name, input.Kind, input.TaxId, organizacao.Country, input.Address, input.Phone, input.Email, input.TimeZone);
        await _units.AddAsync(unidade, cancellationToken);

        _store.AddChange(StructureChange.Record(contexto.TenantId, StructureKind.BusinessUnit, unidade.Id, "create", null, unidade.Name, null, ActorId(contexto), agora));
        await _store.SaveAsync(cancellationToken);
        await _audit.WriteAsync(new AuditEntry("tenancy.business-unit.create", "business-unit", unidade.Id.ToString(), AuditOutcome.Success), cancellationToken);

        return BusinessUnitView.From(unidade, organizacao);
    }

    public async Task<BusinessUnitView> UpdateUnitAsync(Guid id, BusinessUnitInput input, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        return await _store.RunExclusiveAsync(contexto.TenantId, ct => UpdateUnitExclusiveAsync(contexto, id, input, ct), cancellationToken);
    }

    private async Task<BusinessUnitView> UpdateUnitExclusiveAsync(RequestContext contexto, Guid id, BusinessUnitInput input, CancellationToken cancellationToken)
    {
        var unidade = await LoadVisibleUnitAsync(contexto, id, cancellationToken);
        await AuditedAccess.RequireAsync(_audit, contexto, Permission.StructureManage, unidade.OrganizationId, "tenancy.business-unit.update", "business-unit", id.ToString(), cancellationToken);
        await RequireWithinAsync(contexto, unidade.OrganizationId, unidade.Id, null, "tenancy.business-unit.update", "business-unit", id, cancellationToken);

        var organizacao = await _store.FindOrganizationAsync(unidade.OrganizationId, cancellationToken) ?? throw new TenancyResourceNotFoundException("Organização");
        var antes = Describe(unidade);
        var novoCnpj = StructureRules.NormalizeTaxId(input.TaxId, organizacao.Country);

        // Só quando o CNPJ ou o tipo mudam (matriz deixa de ser matriz, ou passa a ser): um dado legado conflitante não bloqueia a edição de outros campos nem é alterado em silêncio.
        if (!string.Equals(novoCnpj, unidade.TaxId, StringComparison.Ordinal) || input.Kind != unidade.Kind)
        {
            await RequireTaxIdAvailableAsync(contexto, StructureKind.BusinessUnit, id, unidade.OrganizationId, input.Kind == BusinessUnitKind.Headquarters, novoCnpj, cancellationToken);
        }

        unidade.UpdateDetails(input.Name, input.Kind, input.TaxId, organizacao.Country, input.Address, input.Phone, input.Email, input.TimeZone);
        _store.AddChange(StructureChange.Record(contexto.TenantId, StructureKind.BusinessUnit, id, "update", antes, Describe(unidade), null, ActorId(contexto), _clock.GetUtcNow()));
        await _store.SaveAsync(cancellationToken);
        await _audit.WriteAsync(new AuditEntry("tenancy.business-unit.update", "business-unit", id.ToString(), AuditOutcome.Success), cancellationToken);

        return BusinessUnitView.From(unidade, organizacao);
    }

    public async Task<BusinessUnitView?> GetUnitAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        var unidade = await _store.FindUnitAsync(id, cancellationToken);
        if (unidade is null || !contexto.IsAllowed(Permission.StructureRead, unidade.OrganizationId) || !UnitVisible(contexto, unidade))
        {
            return null;
        }

        return BusinessUnitView.From(unidade, await _store.FindOrganizationAsync(unidade.OrganizationId, cancellationToken));
    }

    /// <summary>Unidades visíveis (StructureRead por organização), com a situação operacional efetiva.</summary>
    public async Task<IReadOnlyList<BusinessUnitView>> ListUnitsAsync(Guid? organizationId, StructureFilter filter, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        var visiveis = contexto.OrganizationsWithPermission(Permission.StructureRead);
        if (organizationId is { } org)
        {
            // Sem leitura da organização: 404 (TEN-2). Com leitura mas sem ler a estrutura: 403 auditado.
            await LoadVisibleOrganizationAsync(contexto, org, cancellationToken);
            await AuditedAccess.RequireAsync(_audit, contexto, Permission.StructureRead, org, "tenancy.business-unit.list", "organization", org.ToString(), cancellationToken);
        }

        var organizacoes = (await _store.ListOrganizationsAsync(new StructureFilter(), cancellationToken)).ToDictionary(o => o.Id);
        var unidades = await _store.ListUnitsAsync(organizationId, filter, cancellationToken);
        return unidades
            .Where(u => (visiveis is null || visiveis.Contains(u.OrganizationId)) && UnitVisible(contexto, u))
            .Select(u => BusinessUnitView.From(u, organizacoes.GetValueOrDefault(u.OrganizationId)))
            .ToList();
    }

    // ---------------------------------------------------------------- Setores

    /// <summary>Cria o setor. Com <paramref name="businessUnitId"/>, dentro da unidade (a organização é a dela); sem, direto na organização <paramref name="organizationId"/>.</summary>
    public async Task<DepartmentView> CreateDepartmentAsync(Guid? organizationId, Guid? businessUnitId, string name, string? description, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        Guid orgId;
        bool paiAtivo;
        if (businessUnitId is { } uid)
        {
            var unidade = await LoadVisibleUnitAsync(contexto, uid, cancellationToken);
            if (organizationId is { } informada && informada != unidade.OrganizationId)
            {
                throw new TenancyValidationException("A unidade informada não pertence à organização informada.");
            }

            orgId = unidade.OrganizationId;
            var org = await _store.FindOrganizationAsync(orgId, cancellationToken);
            paiAtivo = unidade.IsActive && org is { IsActive: true };
        }
        else
        {
            if (organizationId is not { } oid)
            {
                throw new TenancyValidationException("Informe a unidade ou a organização do setor.");
            }

            var organizacao = await LoadVisibleOrganizationAsync(contexto, oid, cancellationToken);
            orgId = oid;
            paiAtivo = organizacao.IsActive;
        }

        await AuditedAccess.RequireAsync(_audit, contexto, Permission.StructureManage, orgId, "tenancy.department.create", businessUnitId is null ? "organization" : "business-unit", (businessUnitId ?? orgId).ToString(), cancellationToken);
        if (businessUnitId is { } unidadePai)
        {
            await RequireWithinAsync(contexto, orgId, unidadePai, null, "tenancy.department.create", "business-unit", unidadePai, cancellationToken);
        }
        else
        {
            await RequireWholeOrganizationAsync(contexto, orgId, "tenancy.department.create", "organization", orgId, cancellationToken);
        }
        RequireActiveParent(paiAtivo, "A unidade ou a organização do setor está inativa: reative-a antes de criar setores.");

        var agora = _clock.GetUtcNow();
        var setor = Department.Create(contexto.TenantId, orgId, businessUnitId, name, agora);
        setor.UpdateDetails(name, description);
        await _departments.AddAsync(setor, cancellationToken);

        _store.AddChange(StructureChange.Record(contexto.TenantId, StructureKind.Department, setor.Id, "create", null, setor.Name, null, ActorId(contexto), agora));
        await _store.SaveAsync(cancellationToken);
        await _audit.WriteAsync(new AuditEntry("tenancy.department.create", "department", setor.Id.ToString(), AuditOutcome.Success), cancellationToken);
        return DepartmentView.From(setor);
    }

    public async Task<DepartmentView> UpdateDepartmentAsync(Guid id, string name, string? description, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        return await _store.RunExclusiveAsync(contexto.TenantId, ct => UpdateDepartmentExclusiveAsync(contexto, id, name, description, ct), cancellationToken);
    }

    private async Task<DepartmentView> UpdateDepartmentExclusiveAsync(RequestContext contexto, Guid id, string name, string? description, CancellationToken cancellationToken)
    {
        var setor = await LoadVisibleDepartmentAsync(contexto, id, cancellationToken);
        await AuditedAccess.RequireAsync(_audit, contexto, Permission.StructureManage, setor.OrganizationId, "tenancy.department.update", "department", id.ToString(), cancellationToken);
        await RequireWithinAsync(contexto, setor.OrganizationId, setor.BusinessUnitId, setor.Id, "tenancy.department.update", "department", id, cancellationToken);
        await RequireTenantLevelWhenSharedAndResponsibleInactiveAsync(contexto, setor, "tenancy.department.update", cancellationToken);

        var antes = $"{setor.Name} | {setor.Description}";
        setor.UpdateDetails(name, description);
        _store.AddChange(StructureChange.Record(contexto.TenantId, StructureKind.Department, id, "update", antes, $"{setor.Name} | {setor.Description}", null, ActorId(contexto), _clock.GetUtcNow()));
        await _store.SaveAsync(cancellationToken);
        await _audit.WriteAsync(new AuditEntry("tenancy.department.update", "department", id.ToString(), AuditOutcome.Success), cancellationToken);
        return await ToDepartmentViewAsync(setor, cancellationToken);
    }

    public async Task<DepartmentView?> GetDepartmentAsync(Guid id, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        var setor = await _store.FindDepartmentAsync(id, cancellationToken);
        if (setor is null || !contexto.IsAllowed(Permission.StructureRead, setor.OrganizationId) || !DepartmentVisible(contexto, setor))
        {
            return null;
        }

        return await ToDepartmentViewAsync(setor, cancellationToken);
    }

    /// <summary>Setores visíveis. Filtros: organização, unidade, só os diretos na organização, texto e situação.</summary>
    public async Task<IReadOnlyList<DepartmentView>> ListDepartmentsAsync(Guid? organizationId, Guid? businessUnitId, bool onlyWithoutUnit, StructureFilter filter, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        var visiveis = contexto.OrganizationsWithPermission(Permission.StructureRead);
        if (organizationId is { } org)
        {
            await LoadVisibleOrganizationAsync(contexto, org, cancellationToken);
            await AuditedAccess.RequireAsync(_audit, contexto, Permission.StructureRead, org, "tenancy.department.list", "organization", org.ToString(), cancellationToken);
        }

        if (businessUnitId is { } uid)
        {
            var unidadeLida = await LoadVisibleUnitAsync(contexto, uid, cancellationToken);
            await AuditedAccess.RequireAsync(_audit, contexto, Permission.StructureRead, unidadeLida.OrganizationId, "tenancy.department.list", "business-unit", uid.ToString(), cancellationToken);
        }

        var organizacoes = (await _store.ListOrganizationsAsync(new StructureFilter(), cancellationToken)).ToDictionary(o => o.Id);
        var unidades = (await _store.ListUnitsAsync(null, new StructureFilter(), cancellationToken)).ToDictionary(u => u.Id);
        var setores = await _store.ListDepartmentsAsync(organizationId, businessUnitId, onlyWithoutUnit, filter, cancellationToken);
        var resultado = new List<DepartmentView>();
        foreach (var s in setores.Where(s => (visiveis is null || visiveis.Contains(s.OrganizationId)) && DepartmentVisible(contexto, s)))
        {
            // As estruturas atendidas só existem no modo Selected: a listagem as traz para a tela mostrar o compartilhamento sem uma consulta por setor.
            IReadOnlyList<CoveredStructureView>? cobertas = null;
            if (s.Coverage == DepartmentCoverageMode.Selected)
            {
                cobertas = (await _store.ListCoveragesAsync(s.Id, cancellationToken)).Select(c => new CoveredStructureView(c.OrganizationId, c.BusinessUnitId)).ToList();
            }

            resultado.Add(DepartmentView.From(s, ParentsActive(s, organizacoes, unidades), cobertas));
        }

        return resultado;
    }

    // ---------------------------------------------------------------- Abrangência (decisão 04)

    public async Task<DepartmentView> SetCoverageAsync(Guid departmentId, DepartmentCoverageMode mode, IReadOnlyList<CoverageTarget>? targets, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();

        // DE-E06-018: a decisão (situação da responsável, abrangência atual) e a gravação acontecem sob a mesma trava do tenant que a desativação: sem intercalação entre alterar a abrangência e desativar a organização ou o setor.
        return await _store.RunExclusiveAsync(contexto.TenantId, ct => SetCoverageExclusiveAsync(contexto, departmentId, mode, targets, ct), cancellationToken);
    }

    private async Task<DepartmentView> SetCoverageExclusiveAsync(RequestContext contexto, Guid departmentId, DepartmentCoverageMode mode, IReadOnlyList<CoverageTarget>? targets, CancellationToken cancellationToken)
    {
        var setor = await LoadVisibleDepartmentAsync(contexto, departmentId, cancellationToken);
        await AuditedAccess.RequireAsync(_audit, contexto, Permission.StructureManage, setor.OrganizationId, "tenancy.department.coverage", "department", departmentId.ToString(), cancellationToken);
        await RequireWithinAsync(contexto, setor.OrganizationId, setor.BusinessUnitId, setor.Id, "tenancy.department.coverage", "department", departmentId, cancellationToken);
        await RequireTenantLevelWhenSharedAndResponsibleInactiveAsync(contexto, setor, "tenancy.department.coverage", cancellationToken, mode);

        // Ratificação 04 (30/11/2026): a abrangência global (AllTenant) é decisão do tenant, tanto para CONFIGURAR quanto para RETIRAR ou alterar: administrador de uma organização não a desfaz nem a reduz unilateralmente (isso retiraria o
        // atendimento das outras organizações). Exige a mesma permissão no nível do tenant. Validado aqui, no backend, antes de qualquer outra coisa.
        if (setor.Coverage == DepartmentCoverageMode.AllTenant)
        {
            await AuditedAccess.RequireAsync(_audit, contexto, Permission.StructureManage, null, "tenancy.department.coverage", "department", departmentId.ToString(), cancellationToken);
        }

        if (!Enum.IsDefined(mode))
        {
            throw new TenancyValidationException("A abrangência informada não existe.");
        }

        var lista = (targets ?? []).Distinct().ToList();
        if (lista.Count > 200)
        {
            throw new TenancyValidationException("Informe no máximo 200 estruturas atendidas.");
        }

        if (mode == DepartmentCoverageMode.AllOrganization)
        {
            await RequireWholeOrganizationAsync(contexto, setor.OrganizationId, "tenancy.department.coverage", "department", departmentId, cancellationToken);
        }

        var novas = new List<DepartmentCoverage>();
        switch (mode)
        {
            case DepartmentCoverageMode.Own:
            case DepartmentCoverageMode.AllOrganization:
                if (lista.Count > 0)
                {
                    throw new TenancyValidationException("Esta abrangência não aceita uma lista de estruturas.");
                }

                break;

            case DepartmentCoverageMode.AllTenant:
                if (lista.Count > 0)
                {
                    throw new TenancyValidationException("Esta abrangência não aceita uma lista de estruturas.");
                }

                // Atender TODAS as organizações, atuais e futuras, é decisão do tenant: exige a permissão no nível do tenant.
                await AuditedAccess.RequireAsync(_audit, contexto, Permission.StructureManage, null, "tenancy.department.coverage", "department", departmentId.ToString(), cancellationToken);
                break;

            case DepartmentCoverageMode.Selected:
                if (lista.Count == 0)
                {
                    throw new TenancyValidationException("Informe ao menos uma unidade ou organização atendida.");
                }

                foreach (var alvo in lista)
                {
                    // Cada estrutura atendida precisa existir NO TENANT (nunca entre tenants) e o responsável precisa poder geri-la.
                    var organizacao = await _store.FindOrganizationAsync(alvo.OrganizationId, cancellationToken) ?? throw new TenancyValidationException("Uma das organizações informadas não existe.");
                    await RequireWholeOrganizationAsync(contexto, alvo.OrganizationId, "tenancy.department.coverage", "organization", alvo.OrganizationId, cancellationToken);
                    if (alvo.OrganizationId != setor.OrganizationId)
                    {
                        await AuditedAccess.RequireAsync(_audit, contexto, Permission.StructureManage, alvo.OrganizationId, "tenancy.department.coverage", "organization", alvo.OrganizationId.ToString(), cancellationToken);
                    }

                    if (alvo.BusinessUnitId is { } unidadeId)
                    {
                        var unidade = await _store.FindUnitAsync(unidadeId, cancellationToken);
                        if (unidade is null || unidade.OrganizationId != organizacao.Id)
                        {
                            throw new TenancyValidationException("Uma das unidades informadas não existe ou não pertence à organização informada.");
                        }
                    }

                    novas.Add(DepartmentCoverage.Create(contexto.TenantId, departmentId, alvo.OrganizationId, alvo.BusinessUnitId));
                }

                break;
        }

        var anteriores = await _store.ListCoveragesAsync(departmentId, cancellationToken);
        var antes = DescribeCoverage(setor.Coverage, anteriores.Select(c => new CoverageTarget(c.OrganizationId, c.BusinessUnitId)).ToList());

        // R4-05: os cortes de atendimento por contexto, calculados sob a trava do tenant, comparando o conjunto atendido ANTES e DEPOIS: só o contexto que PASSA a ser atendido ganha corte novo; os que continuam atendidos mantêm o seu; os que
        // deixam de ser atendidos perdem a linha. Nenhum contexto não afetado é tocado.
        var epocasAnteriores = await _store.ListServiceEpochsAsync(departmentId, cancellationToken);
        var organizacoes = await _store.ListOrganizationsAsync(new StructureFilter(), cancellationToken);
        var unidadesDoTenant = await _store.ListUnitsAsync(null, new StructureFilter(), cancellationToken);
        var contextos = organizacoes.Select(o => (Org: o.Id, Unit: (Guid?)null))
            .Concat(unidadesDoTenant.Select(u => (Org: u.OrganizationId, Unit: (Guid?)u.Id))).ToList();
        var servidosAntes = contextos.Where(k => setor.ServesContext(k.Org, k.Unit, anteriores)).ToHashSet();
        setor.SetCoverage(mode);
        var servidosDepois = contextos.Where(k => setor.ServesContext(k.Org, k.Unit, novas)).ToHashSet();
        var agora = _clock.GetUtcNow();
        var epocas = new List<DepartmentServiceEpoch>();
        foreach (var k in servidosDepois)
        {
            var existente = epocasAnteriores.FirstOrDefault(e => e.OrganizationId == k.Org && e.BusinessUnitId == k.Unit);
            if (servidosAntes.Contains(k))
            {
                if (existente is not null)
                {
                    epocas.Add(DepartmentServiceEpoch.Create(contexto.TenantId, departmentId, k.Org, k.Unit, existente.ServedSince));
                }
            }
            else
            {
                epocas.Add(DepartmentServiceEpoch.Create(contexto.TenantId, departmentId, k.Org, k.Unit, agora));
            }
        }

        await _store.ReplaceServiceEpochsAsync(departmentId, epocas, cancellationToken);
        await _store.ReplaceCoveragesAsync(departmentId, novas, cancellationToken);
        _store.AddChange(StructureChange.Record(contexto.TenantId, StructureKind.Department, departmentId, "coverage", antes, DescribeCoverage(mode, lista), null, ActorId(contexto), agora));
        await _store.SaveAsync(cancellationToken);
        await _audit.WriteAsync(new AuditEntry("tenancy.department.coverage", "department", departmentId.ToString(), AuditOutcome.Success), cancellationToken);
        return await ToDepartmentViewAsync(setor, cancellationToken);
    }

    // ---------------------------------------------------------------- Ativação e desativação (decisão 08)

    /// <summary>
    /// Ativa ou desativa uma estrutura. Exige a permissão específica sobre a organização (responsável, no setor), confirmação e motivo. Só muda a situação CADASTRAL da própria estrutura: os subordinados ficam como estão
    /// (e passam a estar bloqueados pela efetiva). Registra situação anterior e posterior, responsável e momento. A última organização ativa não pode ser desativada.
    /// </summary>
    public async Task SetStatusAsync(StructureKind kind, Guid id, bool active, string? reason, bool confirmed, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();

        // E06-06: a leitura, a contagem da última organização ativa e a gravação acontecem sob a trava do tenant (transacional, vale entre instâncias da API): duas desativações concorrentes nunca deixam o tenant sem organização ativa.
        await _store.RunExclusiveAsync(contexto.TenantId, async ct =>
        {
            await SetStatusExclusiveAsync(contexto, kind, id, active, reason, confirmed, ct);
            return true;
        }, cancellationToken);
    }

    private async Task SetStatusExclusiveAsync(RequestContext contexto, StructureKind kind, Guid id, bool active, string? reason, bool confirmed, CancellationToken cancellationToken)
    {
        var motivo = (reason ?? string.Empty).Trim();
        if (!confirmed)
        {
            throw new TenancyValidationException("Confirme a operação para alterar a situação da estrutura.");
        }

        if (motivo.Length == 0 || motivo.Length > StructureRules.ReasonMaxLength)
        {
            throw new TenancyValidationException($"Informe o motivo (de 1 a {StructureRules.ReasonMaxLength} caracteres).");
        }

        Guid organizationId;
        Func<DateTimeOffset, bool> aplicar;
        string nome;
        switch (kind)
        {
            case StructureKind.Organization:
            {
                var organizacao = await LoadVisibleOrganizationAsync(contexto, id, cancellationToken);
                organizationId = organizacao.Id;
                nome = organizacao.Name;
                aplicar = agora => organizacao.SetActive(active, agora);
                await RequireStatusPermissionAsync(contexto, organizationId, kind, id, cancellationToken);
                await RequireWholeOrganizationAsync(contexto, organizationId, "tenancy.structure.status", "organization", id, cancellationToken);
                if (!active && organizacao.IsActive && await _store.CountActiveOrganizationsAsync(cancellationToken) <= 1)
                {
                    throw new StructureRuleException("last-active-organization", "A última organização ativa do tenant não pode ser desativada.");
                }

                break;
            }

            case StructureKind.BusinessUnit:
            {
                var unidade = await LoadVisibleUnitAsync(contexto, id, cancellationToken);
                organizationId = unidade.OrganizationId;
                nome = unidade.Name;
                aplicar = agora => unidade.SetActive(active, agora);
                await RequireStatusPermissionAsync(contexto, organizationId, kind, id, cancellationToken);
                await RequireWithinAsync(contexto, organizationId, unidade.Id, null, "tenancy.structure.status", "business-unit", id, cancellationToken);
                break;
            }

            case StructureKind.Department:
            {
                var setor = await LoadVisibleDepartmentAsync(contexto, id, cancellationToken);
                organizationId = setor.OrganizationId;
                nome = setor.Name;
                aplicar = agora => setor.SetActive(active, agora);
                await RequireStatusPermissionAsync(contexto, organizationId, kind, id, cancellationToken);
                await RequireWithinAsync(contexto, organizationId, setor.BusinessUnitId, setor.Id, "tenancy.structure.status", "department", id, cancellationToken);
                await RequireTenantLevelWhenSharedAndResponsibleInactiveAsync(contexto, setor, "tenancy.structure.status", cancellationToken);
                break;
            }

            default:
                throw new TenancyValidationException("O tipo de estrutura informado não existe.");
        }

        var momento = _clock.GetUtcNow();
        var mudou = aplicar(momento);
        if (!mudou)
        {
            return; // Já estava assim: idempotente, sem registro novo.
        }

        _store.AddChange(StructureChange.Record(contexto.TenantId, kind, id, active ? "reactivate" : "deactivate", active ? "inactive" : "active", active ? "active" : "inactive", motivo, ActorId(contexto), momento));
        await _store.SaveAsync(cancellationToken);
        await _audit.WriteAsync(new AuditEntry(active ? "tenancy.structure.reactivate" : "tenancy.structure.deactivate", ResourceOf(kind), id.ToString(), AuditOutcome.Success), cancellationToken);
        _ = nome;
    }

    public async Task<IReadOnlyList<StructureChangeView>> ListChangesAsync(StructureKind kind, Guid id, int take, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        var organizationId = kind switch
        {
            StructureKind.Organization => (await LoadVisibleOrganizationAsync(contexto, id, cancellationToken)).Id,
            StructureKind.BusinessUnit => VisibleOrNotFound(await LoadVisibleUnitAsync(contexto, id, cancellationToken), u => UnitVisible(contexto, u), "Unidade").OrganizationId,
            StructureKind.Department => VisibleOrNotFound(await LoadVisibleDepartmentAsync(contexto, id, cancellationToken), d => DepartmentVisible(contexto, d), "Setor").OrganizationId,
            _ => throw new TenancyValidationException("O tipo de estrutura informado não existe."),
        };

        await AuditedAccess.RequireAsync(_audit, contexto, Permission.StructureRead, organizationId, "tenancy.structure.history", ResourceOf(kind), id.ToString(), cancellationToken);
        return (await _store.ListChangesAsync(kind, id, take, cancellationToken)).Select(StructureChangeView.From).ToList();
    }

    // ---------------------------------------------------------------- Apoio

    /// <summary>E06-01: quem administra e é RESTRITO por vínculos só altera o que a própria abrangência cobre (a unidade ou o setor em que está vinculado), nunca o restante da organização.</summary>
    private async Task RequireWithinAsync(RequestContext contexto, Guid organizationId, Guid? businessUnitId, Guid? departmentId, string operation, string resource, Guid id, CancellationToken cancellationToken)
    {
        if (contexto.IsWithinStructureLinks(organizationId, businessUnitId, departmentId))
        {
            return;
        }

        await _audit.WriteAsync(new AuditEntry(operation, resource, id.ToString(), AuditOutcome.Denied), cancellationToken);
        throw new AccessDeniedException(Permission.StructureManage);
    }

    /// <summary>Alterar a organização, criar unidade ou setor direto nela, e mudar a abrangência de um setor para a organização toda afetam a organização inteira: só quem não é restrito por vínculos nela pode.</summary>
    private async Task RequireWholeOrganizationAsync(RequestContext contexto, Guid organizationId, string operation, string resource, Guid id, CancellationToken cancellationToken)
    {
        if (contexto.HasWholeOrganization(organizationId))
        {
            return;
        }

        await _audit.WriteAsync(new AuditEntry(operation, resource, id.ToString(), AuditOutcome.Denied), cancellationToken);
        throw new AccessDeniedException(Permission.StructureManage);
    }

    /// <summary>
    /// DE-E06-018 (01/12/2026): enquanto a organização RESPONSÁVEL por um setor compartilhado (abrangência diferente de Own) está inativa, a administração do setor (cadastro, abrangência, situação) é só de quem tem a permissão no nível do
    /// tenant. A propriedade continua na responsável (nada é transferido); o administrador local dela e os das organizações atendidas não administram. É autoridade ADMINISTRATIVA: não reabre operação da responsável (o gate segue bloqueando).
    /// </summary>
    private async Task RequireTenantLevelWhenSharedAndResponsibleInactiveAsync(RequestContext contexto, Department setor, string operation, CancellationToken cancellationToken, DepartmentCoverageMode? resultingMode = null)
    {
        // R4-03: o setor é "compartilhado" se o modo ANTERIOR ou o RESULTANTE não é Own. Assim, com a responsável inativa, nem tornar compartilhado um setor exclusivo (Own → qualquer outro) nem devolver um compartilhado a Own escapa do nível do tenant.
        if (setor.Coverage == DepartmentCoverageMode.Own && (resultingMode is null || resultingMode == DepartmentCoverageMode.Own))
        {
            return;
        }

        var responsavel = await _store.FindOrganizationAsync(setor.OrganizationId, cancellationToken);
        if (responsavel is { IsActive: true })
        {
            return;
        }

        await AuditedAccess.RequireAsync(_audit, contexto, Permission.StructureManage, null, operation, "department", setor.Id.ToString(), cancellationToken);
    }

    /// <summary>E06-01: quem é restrito por vínculos só vê (e só lista) as unidades e os setores que a própria abrangência alcança; a unidade em que tem um vínculo de setor aparece como contexto do setor.</summary>
    private static bool UnitVisible(RequestContext contexto, BusinessUnit unidade) =>
        contexto.IsWithinStructureLinks(unidade.OrganizationId, unidade.Id, null)
        || (contexto.Principal?.StructureLinks.Any(l => l.OrganizationId == unidade.OrganizationId && l.BusinessUnitId == unidade.Id) ?? false);

    private static bool DepartmentVisible(RequestContext contexto, Department setor) =>
        contexto.IsWithinStructureLinks(setor.OrganizationId, setor.BusinessUnitId, setor.Id);

    private static T VisibleOrNotFound<T>(T estrutura, Func<T, bool> visible, string name) =>
        visible(estrutura) ? estrutura : throw new TenancyResourceNotFoundException(name);

    private Task RequireStatusPermissionAsync(RequestContext contexto, Guid organizationId, StructureKind kind, Guid id, CancellationToken cancellationToken) =>
        AuditedAccess.RequireAsync(_audit, contexto, Permission.StructureStatusManage, organizationId, "tenancy.structure.status", ResourceOf(kind), id.ToString(), cancellationToken);

    private static string ResourceOf(StructureKind kind) => kind switch
    {
        StructureKind.Organization => "organization",
        StructureKind.BusinessUnit => "business-unit",
        _ => "department",
    };

    private static Guid? ActorId(RequestContext contexto) => contexto.Principal?.UserId;

    private static void RequireActiveParent(bool active, string message)
    {
        if (!active)
        {
            throw new StructureRuleException("parent-inactive", message);
        }
    }

    private static bool ParentsActive(Department setor, IReadOnlyDictionary<Guid, Organization> organizacoes, IReadOnlyDictionary<Guid, BusinessUnit> unidades)
    {
        if (!organizacoes.TryGetValue(setor.OrganizationId, out var org) || !org.IsActive)
        {
            return false;
        }

        return setor.BusinessUnitId is not { } uid || (unidades.TryGetValue(uid, out var unidade) && unidade.IsActive);
    }

    private async Task<DepartmentView> ToDepartmentViewAsync(Department setor, CancellationToken cancellationToken)
    {
        var org = await _store.FindOrganizationAsync(setor.OrganizationId, cancellationToken);
        var operacional = org is { IsActive: true };
        if (operacional && setor.BusinessUnitId is { } uid)
        {
            operacional = (await _store.FindUnitAsync(uid, cancellationToken)) is { IsActive: true };
        }

        var cobertas = (await _store.ListCoveragesAsync(setor.Id, cancellationToken)).Select(c => new CoveredStructureView(c.OrganizationId, c.BusinessUnitId)).ToList();
        return DepartmentView.From(setor, operacional, cobertas);
    }

    private async Task<Organization> LoadVisibleOrganizationAsync(RequestContext contexto, Guid id, CancellationToken cancellationToken)
    {
        var organizacao = await _store.FindOrganizationAsync(id, cancellationToken);
        if (organizacao is null || !contexto.IsAllowed(Permission.OrganizationRead, id))
        {
            throw new TenancyResourceNotFoundException("Organização");
        }

        return organizacao;
    }

    private async Task<BusinessUnit> LoadVisibleUnitAsync(RequestContext contexto, Guid id, CancellationToken cancellationToken)
    {
        var unidade = await _store.FindUnitAsync(id, cancellationToken);
        if (unidade is null || !contexto.IsAllowed(Permission.OrganizationRead, unidade.OrganizationId))
        {
            throw new TenancyResourceNotFoundException("Unidade");
        }

        return unidade;
    }

    private async Task<Department> LoadVisibleDepartmentAsync(RequestContext contexto, Guid id, CancellationToken cancellationToken)
    {
        var setor = await _store.FindDepartmentAsync(id, cancellationToken);
        if (setor is null || !contexto.IsAllowed(Permission.OrganizationRead, setor.OrganizationId))
        {
            throw new TenancyResourceNotFoundException("Setor");
        }

        return setor;
    }

    /// <summary>Código estável da recusa por CNPJ duplicado (409).</summary>
    public const string TaxIdAlreadyRegisteredCode = "TaxIdAlreadyRegistered";

    /// <summary>
    /// H06-RN-01 (revisão da DE-E06-003, 03/12/2026). Dentro do tenant, o CNPJ informado só pode repetir entre uma organização e a PRÓPRIA unidade matriz; qualquer outra coincidência (duas organizações, duas unidades, organização e unidade de outra organização,
    /// organização e filial ou outra unidade não matriz dela) é recusada, inclusive com estruturas inativas. Setores não têm CNPJ; tenants distintos são independentes (a consulta é do tenant). Só é chamada SOB a trava estrutural do tenant, e
    /// a mesma transação grava: não há intervalo entre verificar e gravar. O nome da estrutura conflitante só aparece para quem pode ler a organização dela.
    /// </summary>
    private async Task RequireTaxIdAvailableAsync(RequestContext contexto, StructureKind kind, Guid id, Guid organizationId, bool isHeadquarters, string? taxId, CancellationToken cancellationToken)
    {
        if (taxId is null)
        {
            return; // opcional
        }

        var iguais = await _store.FindByTaxIdAsync(taxId, kind, id, cancellationToken);
        var conflito = iguais.FirstOrDefault(m => !IsPermittedTaxIdOverlap(kind, organizationId, isHeadquarters, m));
        if (conflito is null)
        {
            return;
        }

        var tipo = conflito.Kind == StructureKind.Organization ? "na organização" : "na unidade";
        var detalhe = contexto.IsAllowed(Permission.OrganizationRead, conflito.OrganizationId)
            ? $"{tipo} \"{conflito.Name}\""
            : "em outra estrutura da empresa";
        throw new StructureRuleException(TaxIdAlreadyRegisteredCode, $"Este CNPJ já está cadastrado {detalhe}. Só uma organização e a própria unidade matriz podem compartilhar o mesmo CNPJ.");
    }

    /// <summary>A única coincidência permitida: a organização e a PRÓPRIA unidade matriz (em qualquer sentido).</summary>
    private static bool IsPermittedTaxIdOverlap(StructureKind kind, Guid organizationId, bool isHeadquarters, TaxIdMatch other) =>
        kind == StructureKind.Organization
            ? other.Kind == StructureKind.BusinessUnit && other.OrganizationId == organizationId && other.IsHeadquarters
            : isHeadquarters && other.Kind == StructureKind.Organization && other.Id == organizationId;

    private static string Describe(Organization o) => $"{o.Name} | {o.LegalName} | {o.TradeName} | {o.TaxId} | {o.Country} | {o.TimeZone}";

    private static string Describe(BusinessUnit u) => $"{u.Name} | {u.Kind} | {u.TaxId} | {u.TimeZone}";

    private static string DescribeCoverage(DepartmentCoverageMode mode, IReadOnlyList<CoverageTarget> targets) =>
        targets.Count == 0
            ? mode.ToString()
            : $"{mode}: " + string.Join(", ", targets.Select(t => t.BusinessUnitId is { } u ? $"unit:{u}" : $"org:{t.OrganizationId}"));
}
