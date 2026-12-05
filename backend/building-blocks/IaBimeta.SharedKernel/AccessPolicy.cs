namespace IaBimeta.SharedKernel;

/// <summary>
/// Avaliação de permissão sobre o <see cref="RequestContext"/> (TEN-2). Nega por padrão para usuário autenticado:
/// sem concessão que cubra a permissão e a organização, a resposta é negativa.
/// Um contexto sem usuário (<see cref="RequestContext.IsSystem"/>) é de sistema: desenvolvimento, seed, webhook ou
/// job criados por código confiável do host. Ele não passa por permissão de usuário.
/// </summary>
public static class AccessPolicy
{
    /// <param name="organizationId">A organização do recurso, derivada do recurso carregado e nunca da requisição.
    /// Nulo pergunta por permissão de escopo do tenant, que só uma concessão de tenant cobre.</param>
    public static bool IsAllowed(this RequestContext context, Permission permission, Guid? organizationId = null)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Principal is null)
        {
            return true;
        }

        foreach (var grant in context.Principal.Grants)
        {
            if (grant.Permission == permission && (grant.OrganizationId is null || grant.OrganizationId == organizationId))
            {
                return true;
            }
        }

        return false;
    }

    /// <exception cref="AccessDeniedException">O contexto não tem a permissão sobre a organização.</exception>
    public static void Require(this RequestContext context, Permission permission, Guid? organizationId = null)
    {
        if (!context.IsAllowed(permission, organizationId))
        {
            throw new AccessDeniedException(permission);
        }
    }

    /// <summary>
    /// As organizações sobre as quais o contexto tem a permissão, para filtrar listas (TEN-2.5).
    /// <c>null</c> significa sem restrição (contexto de sistema ou concessão de tenant).
    /// </summary>
    public static IReadOnlySet<Guid>? OrganizationsWithPermission(this RequestContext context, Permission permission)
    {
        ArgumentNullException.ThrowIfNull(context);

        if (context.Principal is null)
        {
            return null;
        }

        var organizacoes = new HashSet<Guid>();
        foreach (var grant in context.Principal.Grants)
        {
            if (grant.Permission != permission)
            {
                continue;
            }

            if (grant.OrganizationId is null)
            {
                return null;
            }

            organizacoes.Add(grant.OrganizationId.Value);
        }

        return organizacoes;
    }

    /// <summary>
    /// A sessão embutida só alcança recursos da organização da conexão, e a de modo <c>CustomerOnly</c> não alcança a fila geral nem atendimento algum até existir a autorização por cliente (E2): para ela, TUDO está fora do
    /// limite. Contexto de sistema e sessão interativa nunca estão fora (a regra deles é a das concessões). Aplique em toda decisão de acesso que NÃO passe por <see cref="IsAllowed"/>
    /// (participação em fila, responsável, recibo de operação).
    /// </summary>
    public static bool IsOutsideEmbeddedScope(this RequestContext context, Guid? organizationId)
    {
        ArgumentNullException.ThrowIfNull(context);

        return context.Principal?.Embedded is { } escopo && (escopo.CustomerOnly || organizationId != escopo.OrganizationId);
    }

    /// <summary>
    /// Os vínculos com unidade e setor RESTRINGEM (Etapa 06, decisão 06): se o usuário tem vínculos na organização do recurso, o recurso só está ao alcance se cai numa unidade vinculada (qualquer setor dela) ou num setor
    /// vinculado; sem vínculo na organização, vale a organização inteira. Recurso sem unidade e sem setor não cabe num vínculo. Participar de um setor compartilhado nunca amplia o acesso às organizações atendidas.
    /// Contexto de sistema nunca é restringido. Aplique junto com <see cref="IsAllowed"/> (a permissão continua sendo necessária).
    /// </summary>
    public static bool IsWithinStructureLinks(this RequestContext context, Guid organizationId, Guid? businessUnitId, Guid? departmentId)
    {
        ArgumentNullException.ThrowIfNull(context);
        return StructureScope.Of(context)?.Allows(organizationId, businessUnitId, departmentId) ?? true;
    }

    /// <summary>O usuário NÃO tem vínculo algum na organização: sua abrangência nela é a organização inteira (ou é contexto de sistema). É a condição para conceder, ou deixar como resultado, a organização inteira (E06-03).</summary>
    public static bool HasWholeOrganization(this RequestContext context, Guid organizationId)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Principal is null || !context.Principal.StructureLinks.Any(l => l.OrganizationId == organizationId);
    }

    /// <summary>Permissão sobre a organização E abrangência estrutural do recurso (unidade e setor dele): a pergunta de todo acesso a um recurso que mora numa unidade ou num setor (E06-01).</summary>
    public static bool IsAllowed(this RequestContext context, Permission permission, Guid organizationId, Guid? businessUnitId, Guid? departmentId) =>
        context.IsAllowed(permission, organizationId) && context.IsWithinStructureLinks(organizationId, businessUnitId, departmentId);

    /// <exception cref="AccessDeniedException">Sem a permissão sobre a organização, ou o recurso está fora da abrangência estrutural do usuário.</exception>
    public static void Require(this RequestContext context, Permission permission, Guid organizationId, Guid? businessUnitId, Guid? departmentId)
    {
        if (!context.IsAllowed(permission, organizationId, businessUnitId, departmentId))
        {
            throw new AccessDeniedException(permission);
        }
    }

    /// <exception cref="AuthenticationRequiredException">O contexto não tem usuário autenticado.</exception>
    public static ActorPrincipal RequirePrincipal(this RequestContext context)
    {
        ArgumentNullException.ThrowIfNull(context);
        return context.Principal ?? throw new AuthenticationRequiredException();
    }
}
