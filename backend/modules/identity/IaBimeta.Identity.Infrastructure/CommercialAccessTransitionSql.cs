namespace IaBimeta.Identity.Infrastructure;

/// <summary>
/// DE-E07-H22 (transição das permissões comerciais). As permissões de H17 entram nos papéis de plataforma e valem por padrão para operadores NOVOS. Os operadores que já existem quando a migration
/// <c>Licensing03CommercialAccessTransition</c> roda recebem uma RESTRIÇÃO individual (Deny, escopo do tenant, <c>created_by_user_id</c> nulo = marca da transição) para cada uma das cinco permissões comerciais: o modelo híbrido
/// existente faz a restrição prevalecer, então nenhum operador existente ganha acesso comercial sem aprovação expressa (comando <c>commercial-access approve</c>). Vale para ativos, pendentes e inativos, e acompanha o operador numa
/// troca de papel. Idempotente. CONGELADO: o texto é o que a migration aplicou; mudá-lo exige nova migration.
/// </summary>
public static class CommercialAccessTransitionSql
{
    public static readonly string[] Permissions =
    {
        "PlatformCommercialRead", "PlatformPriceTableManage", "PlatformContractManage", "PlatformDiscountManage", "PlatformCommercialAuditRead",
    };

    public static readonly string[] PlatformRoles = { "PlatformAdministrator", "PlatformCommercial", "PlatformViewer" };

    /// <summary>O SQL da transição. Com <paramref name="userFilter"/> (só testes: o banco de teste é compartilhado), restringe a operadores de teste informados.</summary>
    public static string Build(IReadOnlyCollection<Guid>? userFilter = null) => $"""
        INSERT INTO identity.user_permission_overrides (tenant_id, id, user_id, organization_id, permission, effect, created_at, created_by_user_id)
        SELECT g.tenant_id, gen_random_uuid(), g.user_id, NULL, p.permission, 'Deny', now(), NULL
        FROM (SELECT DISTINCT tenant_id, user_id FROM identity.user_organization_grants
              WHERE organization_id IS NULL AND role IN ('PlatformAdministrator', 'PlatformCommercial', 'PlatformViewer')
              {UserClause(userFilter)}) g
        CROSS JOIN (VALUES ('PlatformCommercialRead'), ('PlatformPriceTableManage'), ('PlatformContractManage'), ('PlatformDiscountManage'), ('PlatformCommercialAuditRead')) AS p(permission)
        WHERE NOT EXISTS (
            SELECT 1 FROM identity.user_permission_overrides o
            WHERE o.tenant_id = g.tenant_id AND o.user_id = g.user_id AND o.organization_id IS NULL AND o.permission = p.permission);
        """;

    /// <summary>
    /// R2 (Prompt 09, migration <c>Licensing04CommercialApprovalPending</c>): grava a marca explícita de aprovação PENDENTE nas restrições da transição (Deny comercial, escopo do tenant, sem autor), separando a
    /// pendência do autor — assim uma restrição individual legítima pode coexistir com a pendência. Idempotente. Com <paramref name="userFilter"/> (só testes), restringe a operadores de teste. CONGELADO.
    /// </summary>
    public static string MarkPending(IReadOnlyCollection<Guid>? userFilter = null) => $"""
        UPDATE identity.user_permission_overrides
        SET commercial_approval_pending = TRUE
        WHERE effect = 'Deny' AND organization_id IS NULL AND created_by_user_id IS NULL AND NOT commercial_approval_pending
          AND permission IN ('PlatformCommercialRead', 'PlatformPriceTableManage', 'PlatformContractManage', 'PlatformDiscountManage', 'PlatformCommercialAuditRead')
          {UserClause(userFilter)};
        """;

    // Identificadores Guid formatados pelo próprio .NET (sem texto externo): não há injeção possível.
    private static string UserClause(IReadOnlyCollection<Guid>? userFilter) =>
        userFilter is { Count: > 0 } ids ? "AND user_id IN (" + string.Join(", ", ids.Select(id => $"'{id:D}'")) + ")" : string.Empty;
}
