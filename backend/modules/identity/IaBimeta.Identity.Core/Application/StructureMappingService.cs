using IaBimeta.Audit.Contracts;
using IaBimeta.Audit.Contracts.Commands;
using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Contracts.Queries;

namespace IaBimeta.Identity.Application;

public sealed record StructureMappingView(Guid Id, Guid ConnectionId, MappedStructureKind Kind, string ExternalCode, Guid OrganizationId, Guid? BusinessUnitId, Guid? DepartmentId, bool IsActive, DateTimeOffset CreatedAt, DateTimeOffset UpdatedAt)
{
    internal static StructureMappingView From(StructureMapping m) =>
        new(m.Id, m.ConnectionId, m.Kind, m.ExternalCode, m.OrganizationId, m.BusinessUnitId, m.DepartmentId, m.IsActive, m.CreatedAt, m.UpdatedAt);
}

/// <summary>O resultado da resolução de um código externo: a estrutura interna e se ela pode operar agora. Nunca concede permissão, nunca cria estrutura.</summary>
public sealed record StructureMappingResolution(bool Found, StructureMappingView? Mapping, bool Operational, string? BlockedBy);

/// <summary>
/// Administração manual, pelo tenant, dos mapeamentos de identificadores externos de uma conexão (Etapa 06, decisão 09). Exige <see cref="Permission.EmbedManage"/> (escopo do tenant). O código externo é TEXTO opaco;
/// cada conexão tem o seu espaço de identificação; não há mapeamento ambíguo na mesma conexão e tipo; a estrutura alvo precisa existir no tenant e ser coerente (organização/unidade/setor). O mapeamento não concede
/// permissão, não cria estrutura e não identifica pessoa; uma conexão desativada não aceita novas operações e uma estrutura inativa não é resolvida como operacional.
/// </summary>
public sealed class StructureMappingService
{
    private readonly IStructureMappingStore _mappings;
    private readonly IEmbeddedStore _embedded;
    private readonly IOrganizationDirectory _organizations;
    private readonly IBusinessUnitDirectory _units;
    private readonly IStructureDirectory _structure;
    private readonly IStructureOperationGate? _gate;
    private readonly IRequestContextAccessor _context;
    private readonly TimeProvider _clock;
    private readonly IAuditWriter _audit;
    private readonly UserAdminService _admin;

    public StructureMappingService(
        IStructureMappingStore mappings,
        IEmbeddedStore embedded,
        IOrganizationDirectory organizations,
        IBusinessUnitDirectory units,
        IStructureDirectory structure,
        IRequestContextAccessor context,
        TimeProvider clock,
        IAuditWriter audit,
        UserAdminService admin,
        IStructureOperationGate? gate = null)
    {
        _mappings = mappings;
        _embedded = embedded;
        _organizations = organizations;
        _units = units;
        _structure = structure;
        _gate = gate;
        _context = context;
        _clock = clock;
        _audit = audit;
        _admin = admin;
    }

    public async Task<IReadOnlyList<StructureMappingView>> ListAsync(Guid connectionId, MappedStructureKind? kind, string? search, CancellationToken cancellationToken = default)
    {
        var contexto = await RequireAdminAsync("identity.structure-mapping.list", connectionId, cancellationToken);
        _ = await LoadConnectionAsync(contexto.TenantId, connectionId, cancellationToken);
        return (await _mappings.ListAsync(connectionId, kind, search, cancellationToken)).Select(StructureMappingView.From).ToList();
    }

    public async Task<StructureMappingView> CreateAsync(Guid connectionId, MappedStructureKind kind, string? externalCode, Guid? organizationId, Guid? businessUnitId, Guid? departmentId, CancellationToken cancellationToken = default)
    {
        const string operacao = "identity.structure-mapping.create";
        var contexto = await RequireAdminAsync(operacao, connectionId, cancellationToken);
        var conexao = await LoadConnectionAsync(contexto.TenantId, connectionId, cancellationToken);
        RequireActiveConnection(conexao);
        var codigo = StructureMapping.RequireExternalCode(externalCode);

        var (org, unidade, setor) = await ResolveTargetAsync(kind, organizationId, businessUnitId, departmentId, cancellationToken);
        var mapeamento = StructureMapping.Create(contexto.TenantId, connectionId, kind, codigo, org, unidade, setor, _clock.GetUtcNow(), contexto.Principal?.UserId);
        await _mappings.AddAsync(mapeamento, AutorizarNaAdmissao(contexto, operacao, connectionId), cancellationToken);
        await _audit.WriteAsync(new AuditEntry(operacao, "structure_mapping", mapeamento.Id.ToString(), AuditOutcome.Success), cancellationToken);
        return StructureMappingView.From(mapeamento);
    }

    /// <summary>Troca o código externo mantendo a estrutura (a unicidade impede a ambiguidade). Auditado.</summary>
    public async Task<StructureMappingView> ChangeCodeAsync(Guid connectionId, Guid mappingId, string? externalCode, CancellationToken cancellationToken = default)
    {
        const string operacao = "identity.structure-mapping.update";
        var contexto = await RequireAdminAsync(operacao, connectionId, cancellationToken);
        var conexao = await LoadConnectionAsync(contexto.TenantId, connectionId, cancellationToken);
        RequireActiveConnection(conexao);
        var mapeamento = await _mappings.FindAsync(connectionId, mappingId, cancellationToken) ?? throw new IdentityResourceNotFoundException("Mapeamento");

        mapeamento.ChangeCode(externalCode ?? string.Empty, _clock.GetUtcNow());
        await _mappings.SaveChangesAsync(contexto.TenantId, AutorizarNaAdmissao(contexto, operacao, connectionId), cancellationToken);
        await _audit.WriteAsync(new AuditEntry(operacao, "structure_mapping", mappingId.ToString(), AuditOutcome.Success), cancellationToken);
        return StructureMappingView.From(mapeamento);
    }

    public async Task<StructureMappingView> SetActiveAsync(Guid connectionId, Guid mappingId, bool active, CancellationToken cancellationToken = default)
    {
        var operacao = active ? "identity.structure-mapping.enable" : "identity.structure-mapping.disable";
        var contexto = await RequireAdminAsync(operacao, connectionId, cancellationToken);
        _ = await LoadConnectionAsync(contexto.TenantId, connectionId, cancellationToken);
        var mapeamento = await _mappings.FindAsync(connectionId, mappingId, cancellationToken) ?? throw new IdentityResourceNotFoundException("Mapeamento");

        if (mapeamento.SetActive(active, _clock.GetUtcNow()))
        {
            await _mappings.SaveChangesAsync(contexto.TenantId, AutorizarNaAdmissao(contexto, operacao, connectionId), cancellationToken);
            await _audit.WriteAsync(new AuditEntry(operacao, "structure_mapping", mappingId.ToString(), AuditOutcome.Success), cancellationToken);
        }

        return StructureMappingView.From(mapeamento);
    }

    /// <summary>
    /// Resolve um código externo da conexão para a estrutura interna. Conexão desativada: recusa (nenhuma operação nova). Mapeamento inativo: não encontrado. Estrutura inativa (ou bloqueada por uma superior): encontrada,
    /// porém NÃO operacional. Só leitura: não cria estrutura, não concede permissão.
    /// </summary>
    public async Task<StructureMappingResolution> ResolveAsync(Guid connectionId, MappedStructureKind kind, string? externalCode, CancellationToken cancellationToken = default)
    {
        var contexto = await RequireAdminAsync("identity.structure-mapping.resolve", connectionId, cancellationToken);
        var conexao = await LoadConnectionAsync(contexto.TenantId, connectionId, cancellationToken);
        RequireActiveConnection(conexao);

        var mapeamento = await _mappings.FindByCodeAsync(connectionId, kind, StructureMapping.RequireExternalCode(externalCode), cancellationToken);
        if (mapeamento is not { IsActive: true })
        {
            return new StructureMappingResolution(false, null, false, null);
        }

        var estado = _gate is null
            ? StructureOperationState.Operational
            : await _gate.GetAsync(contexto.TenantId, mapeamento.OrganizationId, mapeamento.BusinessUnitId, mapeamento.DepartmentId, cancellationToken);
        return new StructureMappingResolution(true, StructureMappingView.From(mapeamento), estado.IsOperational, estado.BlockedBy);
    }

    // ---------------------------------------------------------------- Apoio

    private async Task<(Guid Organization, Guid? Unit, Guid? Department)> ResolveTargetAsync(MappedStructureKind kind, Guid? organizationId, Guid? businessUnitId, Guid? departmentId, CancellationToken cancellationToken)
    {
        switch (kind)
        {
            case MappedStructureKind.Organization:
            {
                var org = organizationId ?? throw new IdentityValidationException("Informe a organização do mapeamento.");
                if (businessUnitId is not null || departmentId is not null || !await _organizations.ExistsAsync(org, cancellationToken))
                {
                    throw new IdentityValidationException("A organização informada não existe ou o alvo não corresponde ao tipo.");
                }

                return (org, null, null);
            }

            case MappedStructureKind.BusinessUnit:
            {
                var unidade = businessUnitId ?? throw new IdentityValidationException("Informe a unidade do mapeamento.");
                var dona = await _units.FindOrganizationIdAsync(unidade, cancellationToken) ?? throw new IdentityValidationException("A unidade informada não existe.");
                if (departmentId is not null || (organizationId is { } informada && informada != dona))
                {
                    throw new IdentityValidationException("A unidade não pertence à organização informada ou o alvo não corresponde ao tipo.");
                }

                return (dona, unidade, null);
            }

            case MappedStructureKind.Department:
            {
                var setor = departmentId ?? throw new IdentityValidationException("Informe o setor do mapeamento.");
                var posicao = await _structure.FindDepartmentAsync(setor, cancellationToken) ?? throw new IdentityValidationException("O setor informado não existe.");
                if ((organizationId is { } org && org != posicao.OrganizationId) || (businessUnitId is { } uni && uni != posicao.BusinessUnitId))
                {
                    throw new IdentityValidationException("O setor não pertence à organização ou à unidade informada.");
                }

                // O alvo é o setor (organização responsável e, se houver, a unidade dele vêm do cadastro; nunca do corpo).
                return (posicao.OrganizationId, null, setor);
            }

            default:
                throw new IdentityValidationException("O tipo de estrutura informado não existe.");
        }
    }

    private static void RequireActiveConnection(IntegrationConnection conexao)
    {
        if (!conexao.IsActive)
        {
            throw new StructureMappingConflictException("A conexão está desativada: não aceita novas operações de mapeamento.");
        }
    }

    private async Task<IntegrationConnection> LoadConnectionAsync(TenantId tenantId, Guid connectionId, CancellationToken cancellationToken) =>
        await _embedded.FindConnectionAsync(tenantId, connectionId, forUpdate: false, cancellationToken) ?? throw new IdentityResourceNotFoundException("Conexão");

    /// <summary>
    /// E071-08-04: chamado pelo store SOB a trava de admissão do tenant, antes de qualquer escrita: relê a autoridade persistida do responsável (cruzada com a da requisição: a interseção) e exige EmbedManage de novo. A verificação de
    /// cima é só recusa rápida; esta é a que vale (mesmo mecanismo do <c>IntegrationAdminService</c>). Se negar, a negação é auditada e nada é gravado.
    /// </summary>
    private Func<CancellationToken, Task> AutorizarNaAdmissao(RequestContext contexto, string operacao, Guid connectionId) =>
        async ct =>
        {
            var atual = await _admin.RefreshAuthorityAsync(contexto, ct);
            await AuditedAccess.RequireAsync(_audit, atual, Permission.EmbedManage, null, operacao, "integration_connection", connectionId.ToString(), ct);
        };

    private async Task<RequestContext> RequireAdminAsync(string operation, Guid connectionId, CancellationToken cancellationToken)
    {
        var contexto = _context.GetRequired();
        await AuditedAccess.RequireAsync(_audit, contexto, Permission.EmbedManage, null, operation, "integration_connection", connectionId.ToString(), cancellationToken);
        return contexto;
    }
}
