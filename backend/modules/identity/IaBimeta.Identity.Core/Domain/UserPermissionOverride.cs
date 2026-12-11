using IaBimeta.SharedKernel;

namespace IaBimeta.Identity.Domain;

/// <summary>O efeito de um ajuste individual sobre as permissões que o perfil dá.</summary>
public enum OverrideEffect
{
    /// <summary>Acrescenta uma permissão que o perfil não dá.</summary>
    Grant = 1,

    /// <summary>Retira uma permissão que o perfil dá. Prevalece sobre qualquer concessão.</summary>
    Deny = 2,
}

/// <summary>
/// Um ajuste individual sobre o perfil de um usuário (Etapa 01): guarda só a DIFERENÇA em relação às permissões padrão do papel, no mesmo escopo da concessão (organização, ou nulo para o tenant). Mudar o perfil padrão
/// depois propaga para todos, e as restrições individuais continuam valendo. Nunca é um privilégio global: vale só no escopo em que foi criado. Existe no máximo um ajuste por usuário, escopo e permissão.
/// </summary>
public sealed class UserPermissionOverride : ITenantOwned
{
    private UserPermissionOverride(Guid id, TenantId tenantId, Guid userId, Guid? organizationId, Permission permission, OverrideEffect effect, DateTimeOffset createdAt, Guid? createdByUserId)
    {
        Id = id;
        TenantId = tenantId;
        UserId = userId;
        OrganizationId = organizationId;
        Permission = permission;
        Effect = effect;
        CreatedAt = createdAt;
        CreatedByUserId = createdByUserId;
    }

    public Guid Id { get; }

    public TenantId TenantId { get; }

    public Guid UserId { get; }

    /// <summary>A organização do escopo, ou nulo para o escopo do tenant.</summary>
    public Guid? OrganizationId { get; }

    public Permission Permission { get; }

    public OverrideEffect Effect { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedByUserId { get; private set; }

    public static UserPermissionOverride Create(TenantId tenantId, Guid userId, Guid? organizationId, Permission permission, OverrideEffect effect, DateTimeOffset now, Guid? createdByUserId)
    {
        ArgumentNullException.ThrowIfNull(tenantId);
        if (userId == Guid.Empty || organizationId == Guid.Empty)
        {
            throw new IdentityValidationException("O ajuste precisa de um usuário e, se houver escopo de organização, de uma organização válida.");
        }

        if (!Enum.IsDefined(effect) || !PermissionCatalog.IsDelegable(permission))
        {
            throw new IdentityValidationException("A permissão ou o efeito informado não pode ser personalizado.");
        }

        if (!PermissionCatalog.IsValidInScope(permission, organizationId))
        {
            throw new IdentityValidationException("Esta permissão só existe no escopo do tenant.");
        }

        // R2 (DE-E07-H22): a restrição comercial SEM autor só existe como pendência criada pela migration de transição. Pela aplicação, toda restrição comercial tem autor (e nunca nasce pendente).
        if (IsCommercialTransitionShape(permission, organizationId, effect, createdByUserId))
        {
            throw new IdentityValidationException("Uma restrição comercial precisa de um responsável identificado.");
        }

        return new UserPermissionOverride(Guid.CreateVersion7(), tenantId, userId, organizationId, permission, effect, now, createdByUserId);
    }

    /// <summary>
    /// R2 (DE-E07-H22, Prompts 07 e 09): a APROVAÇÃO COMERCIAL PENDENTE desta permissão. Marcada só pelas migrations da transição (<c>Licensing03</c> cria a restrição; <c>Licensing04</c> grava esta marca) e desmarcada só
    /// pela aprovação expressa. Uma linha pendente é sempre uma restrição (Deny, escopo do tenant, permissão comercial — garantido também por CHECK no banco), então a permissão NUNCA fica efetiva enquanto pende.
    /// A marca é independente do AUTOR: sem autor, a linha é só a pendência; com autor, é também uma RESTRIÇÃO INDIVIDUAL legítima, que a aprovação preserva.
    /// </summary>
    public bool CommercialApprovalPending { get; private set; }

    public bool IsCommercialApprovalPending() => CommercialApprovalPending;

    /// <summary>A restrição registrada por um responsável (com autor). Numa linha pendente, é a restrição individual decidida pela administração, que sobrevive à aprovação.</summary>
    public bool IsIndividualRestriction() => Effect == OverrideEffect.Deny && CreatedByUserId is not null;

    /// <summary>R2: registra a restrição INDIVIDUAL sobre uma permissão pendente — a linha continua pendente e negada; só ganha autor. Não exige autoridade comercial (restringir nunca amplia).</summary>
    public void RestrictIndividuallyWhilePending(DateTimeOffset now, Guid by)
    {
        RequirePending();
        if (by == Guid.Empty)
        {
            throw new IdentityValidationException("A restrição individual precisa de um responsável identificado.");
        }

        CreatedAt = now;
        CreatedByUserId = by;
    }

    /// <summary>R2: retira a restrição INDIVIDUAL de uma permissão pendente — a linha volta a ser só a pendência (continua negada); nada fica efetivo.</summary>
    public void ReleaseIndividualRestrictionWhilePending(DateTimeOffset now)
    {
        RequirePending();
        CreatedAt = now;
        CreatedByUserId = null;
    }

    /// <summary>R2: a aprovação expressa de uma permissão pendente que TEM restrição individual: a pendência acaba e a restrição individual permanece (a permissão continua negada). Sem autor, a aprovação remove a linha.</summary>
    public void ApproveKeepingIndividualRestriction()
    {
        RequirePending();
        if (!IsIndividualRestriction())
        {
            throw new InvalidOperationException("Sem restrição individual, a aprovação remove a linha pendente.");
        }

        CommercialApprovalPending = false;
    }

    private void RequirePending()
    {
        if (!CommercialApprovalPending)
        {
            throw new InvalidOperationException("A permissão não está com aprovação comercial pendente.");
        }
    }

    private static bool IsCommercialTransitionShape(Permission permission, Guid? organizationId, OverrideEffect effect, Guid? createdByUserId) =>
        effect == OverrideEffect.Deny && organizationId is null && createdByUserId is null && PlatformPermissions.Commercial.Contains(permission);

    public void Replace(OverrideEffect effect, DateTimeOffset now, Guid? by)
    {
        if (CommercialApprovalPending)
        {
            throw new InvalidOperationException("Uma permissão com aprovação comercial pendente não é substituída: restrinja ou libere a restrição individual, ou aprove pelo comando commercial-access.");
        }

        if (IsCommercialTransitionShape(Permission, OrganizationId, effect, by))
        {
            throw new IdentityValidationException("Uma restrição comercial precisa de um responsável identificado.");
        }

        Effect = effect;
        CreatedAt = now;
        CreatedByUserId = by;
    }
}
