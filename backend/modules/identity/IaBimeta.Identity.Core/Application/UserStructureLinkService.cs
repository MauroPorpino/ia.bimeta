using IaBimeta.Audit.Contracts;
using IaBimeta.Audit.Contracts.Commands;
using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Contracts.Queries;

namespace IaBimeta.Identity.Application;

public sealed record UserStructureLinkView(Guid Id, Guid UserId, Guid OrganizationId, Guid? BusinessUnitId, Guid? DepartmentId, DateTimeOffset CreatedAt)
{
    internal static UserStructureLinkView From(UserStructureLink l) => new(l.Id, l.UserId, l.OrganizationId, l.BusinessUnitId, l.DepartmentId, l.CreatedAt);
}

/// <summary>
/// Vínculos do usuário com unidades e setores (Etapa 06, decisões 05 e 06). O cadastro de usuários continua único por tenant e UMA licença por usuário, qualquer que seja o número de vínculos. O vínculo RESTRINGE o
/// acesso operacional (interseção com as permissões; nunca amplia). Quem administra precisa administrar o usuário (sem autopromoção, sem alcançar quem tem mais permissões) e, se ele próprio é restrito
/// por vínculos na organização, só vincula dentro dos seus. Remover o vínculo não exclui o usuário nem o histórico. Nada concede permissão por participar de um setor compartilhado.
/// </summary>
public sealed class UserStructureLinkService
{
    private readonly IStructureLinkStore _links;
    private readonly IUserAdminStore _store;
    private readonly IGrantRepository _grants;
    private readonly UserAdminService _admin;
    private readonly IOrganizationDirectory _organizations;
    private readonly IBusinessUnitDirectory _units;
    private readonly IStructureDirectory _structure;
    private readonly IRequestContextAccessor _context;
    private readonly TimeProvider _clock;
    private readonly IAuditWriter _audit;

    public UserStructureLinkService(
        IStructureLinkStore links,
        IUserAdminStore store,
        IGrantRepository grants,
        UserAdminService admin,
        IOrganizationDirectory organizations,
        IBusinessUnitDirectory units,
        IStructureDirectory structure,
        IRequestContextAccessor context,
        TimeProvider clock,
        IAuditWriter audit)
    {
        _links = links;
        _store = store;
        _grants = grants;
        _admin = admin;
        _organizations = organizations;
        _units = units;
        _structure = structure;
        _context = context;
        _clock = clock;
        _audit = audit;
    }

    public async Task<IReadOnlyList<UserStructureLinkView>> ListAsync(Guid userId, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        await _admin.LoadVisibleForReadAsync(contexto, userId, cancellationToken);
        var visiveis = contexto.OrganizationsWithPermission(Permission.UserRead);
        var lista = await _links.ListByUserAsync(userId, cancellationToken);
        return lista.Where(l => visiveis is null || visiveis.Contains(l.OrganizationId)).Select(UserStructureLinkView.From).ToList();
    }

    public async Task<UserStructureLinkView> AddAsync(Guid userId, Guid organizationId, Guid? businessUnitId, Guid? departmentId, CancellationToken cancellationToken = default)
    {
        var contexto = _context.GetRequired();
        const string operacao = "identity.structure-link.add";
        await RequireVisibleOrganizationAsync(contexto, organizationId, cancellationToken);
        await AuditedAccess.RequireAsync(_audit, contexto, Permission.UserManage, organizationId, operacao, "user", userId.ToString(), cancellationToken);

        // E06-03: a avaliação e a gravação ficam sob a trava de admissão do tenant (a mesma das concessões e do último administrador): duas alterações concorrentes dos vínculos do mesmo usuário nunca decidem sobre um estado velho.
        return await _store.RunExclusiveAsync(async ct =>
        {
            contexto = await _admin.RefreshAuthorityAsync(contexto, ct); // E06-03: a autoridade PERSISTIDA agora, dentro da trava (a da requisição pode ter sido revogada ou restringida enquanto esperava)
            await RequireManageNowAsync(contexto, organizationId, operacao, userId, ct);
            _ = await _admin.RequireAdministrableAsync(contexto, userId, Permission.UserManage, operacao, ct);
            await RequireWithinOwnStructureAsync(contexto, organizationId, businessUnitId, departmentId, operacao, userId, ct);

            // O vínculo restringe uma concessão que já existe: sem concessão na organização (nem no tenant) não há o que restringir.
            if (await _grants.FindAsync(userId, organizationId, ct) is null && await _grants.FindAsync(userId, null, ct) is null)
            {
                throw new IdentityValidationException("O usuário não tem acesso a esta organização: conceda o perfil na organização antes de vinculá-lo a unidades ou setores.");
            }

            await ValidateTargetAsync(organizationId, businessUnitId, departmentId, ct);

            var existente = await _links.FindExactAsync(userId, organizationId, businessUnitId, departmentId, ct);
            if (existente is not null)
            {
                return UserStructureLinkView.From(existente); // idempotente
            }

            var vinculo = UserStructureLink.Create(contexto.TenantId, userId, organizationId, businessUnitId, departmentId, _clock.GetUtcNow(), contexto.Principal?.UserId);
            await _links.AddAsync(vinculo, ct);
            await _audit.WriteAsync(new AuditEntry(operacao, "user", userId.ToString(), AuditOutcome.Success), ct);
            return UserStructureLinkView.From(vinculo);
        }, cancellationToken);
    }

    /// <param name="sensitive">
    /// H06-UI-09: a confirmação (sempre obrigatória) e o motivo (obrigatório só se a remoção AMPLIA o acesso, isto é, é o ÚLTIMO vínculo da organização). Quem decide se amplia é o estado transacional lido SOB a trava, nunca a classificação da interface. Nulo = chamada
    /// interna sem interface (preserva o comportamento anterior); as rotas HTTP sempre informam.
    /// </param>
    public async Task RemoveAsync(Guid userId, Guid linkId, CancellationToken cancellationToken = default, SensitiveInput? sensitive = null)
    {
        var contexto = _context.GetRequired();
        const string operacao = "identity.structure-link.remove";
        var inicial = await _links.FindAsync(userId, linkId, cancellationToken) ?? throw new IdentityResourceNotFoundException("Vínculo");
        await RequireVisibleOrganizationAsync(contexto, inicial.OrganizationId, cancellationToken);
        await AuditedAccess.RequireAsync(_audit, contexto, Permission.UserManage, inicial.OrganizationId, operacao, "user", userId.ToString(), cancellationToken);

        await _store.RunExclusiveAsync(async ct =>
        {
            // Relido SOB a trava: o que decide é o estado de agora (E06-03), não o que a leitura de antes viu.
            var vinculo = await _links.FindAsync(userId, linkId, ct) ?? throw new IdentityResourceNotFoundException("Vínculo");
            contexto = await _admin.RefreshAuthorityAsync(contexto, ct); // E06-03: a autoridade PERSISTIDA agora, dentro da trava (a da requisição pode ter sido revogada ou restringida enquanto esperava)
            await RequireManageNowAsync(contexto, inicial.OrganizationId, operacao, userId, ct);
            _ = await _admin.RequireAdministrableAsync(contexto, userId, Permission.UserManage, operacao, ct);
            await RequireWithinOwnStructureAsync(contexto, vinculo.OrganizationId, vinculo.BusinessUnitId, vinculo.DepartmentId, operacao, userId, ct);

            // Remover o ÚLTIMO vínculo da organização devolve ao usuário a organização inteira: só quem tem a organização inteira pode conceder isso (E06-03). O resultado efetivo é o que conta, não o ato de remover.
            var restantes = (await _links.ListByUserAsync(userId, ct)).Count(l => l.OrganizationId == vinculo.OrganizationId && l.Id != vinculo.Id);
            if (restantes == 0 && !contexto.HasWholeOrganization(vinculo.OrganizationId))
            {
                await _audit.WriteAsync(new AuditEntry(operacao, "user", userId.ToString(), AuditOutcome.Denied), ct);
                throw new AccessDeniedException(Permission.UserManage);
            }

            // H06-UI-09: confirmação sempre; motivo só quando AMPLIA (último vínculo da organização, medido agora, sob a trava). Falhar aqui não grava nada.
            var motivo = sensitive is null ? null : SensitiveOperation.Require(sensitive.Confirmed, sensitive.Reason, SensitiveKind.LinkRemoval, reasonRequired: restantes == 0);

            await _links.RemoveAsync(vinculo, ct);
            // H06-UI-09: o registro da confirmação (com o motivo, quando há) entra na MESMA transação da remoção, pela outbox: ou os dois, ou nenhum. O evento direto abaixo não leva texto livre.
            if (sensitive is not null)
            {
                await _admin.StoreConfirmationAsync(contexto, new SensitiveAudit(restantes == 0 ? "identity.structure-link.remove-last.confirmed" : "identity.structure-link.remove.confirmed", motivo), userId, ct);
            }

            // Ratificação 03: remover o ÚLTIMO vínculo restritivo AMPLIA o acesso (a organização inteira): fica distinguido na auditoria.
            await _audit.WriteAsync(new AuditEntry(restantes == 0 ? "identity.structure-link.remove-last" : operacao, "user", userId.ToString(), AuditOutcome.Success), ct);
            return true;
        }, cancellationToken);
    }

    /// <summary>E06-03: com a autoridade já relida, quem muda vínculos ainda precisa de UserManage sobre a organização do vínculo.</summary>
    private async Task RequireManageNowAsync(RequestContext contexto, Guid organizationId, string operacao, Guid userId, CancellationToken cancellationToken)
    {
        if (contexto.IsAllowed(Permission.UserManage, organizationId))
        {
            return;
        }

        await _audit.WriteAsync(new AuditEntry(operacao, "user", userId.ToString(), AuditOutcome.Denied), cancellationToken);
        throw new AccessDeniedException(Permission.UserManage);
    }

    /// <summary>Quem é restrito a certas unidades e setores da organização só mexe nelas (nunca estende nem retira o que não alcança).</summary>
    private async Task RequireWithinOwnStructureAsync(RequestContext contexto, Guid organizationId, Guid? businessUnitId, Guid? departmentId, string operacao, Guid userId, CancellationToken cancellationToken)
    {
        if (contexto.IsWithinStructureLinks(organizationId, businessUnitId, departmentId))
        {
            return;
        }

        await _audit.WriteAsync(new AuditEntry(operacao, "user", userId.ToString(), AuditOutcome.Denied), cancellationToken);
        throw new AccessDeniedException(Permission.UserManage);
    }

    private async Task ValidateTargetAsync(Guid organizationId, Guid? businessUnitId, Guid? departmentId, CancellationToken cancellationToken)
    {
        if (businessUnitId is { } unidade && await _units.FindOrganizationIdAsync(unidade, cancellationToken) != organizationId)
        {
            throw new IdentityValidationException("A unidade informada não existe ou não pertence à organização.");
        }

        if (departmentId is { } setor)
        {
            var posicao = await _structure.FindDepartmentAsync(setor, cancellationToken) ?? throw new IdentityValidationException("O setor informado não existe.");
            var valido = posicao.OrganizationId == organizationId
                ? businessUnitId is null || posicao.BusinessUnitId == businessUnitId
                : await _structure.DepartmentServesAsync(setor, organizationId, businessUnitId, cancellationToken); // setor compartilhado: só se ele de fato atende esta organização
            if (!valido)
            {
                throw new IdentityValidationException("O setor informado não pertence à organização (nem a atende).");
            }
        }
    }

    private async Task RequireVisibleOrganizationAsync(RequestContext contexto, Guid organizationId, CancellationToken cancellationToken)
    {
        if (!contexto.IsAllowed(Permission.OrganizationRead, organizationId) || !await _organizations.ExistsAsync(organizationId, cancellationToken))
        {
            throw new IdentityResourceNotFoundException("Organização");
        }
    }
}
