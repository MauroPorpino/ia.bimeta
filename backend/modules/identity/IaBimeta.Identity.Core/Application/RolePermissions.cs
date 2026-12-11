using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;

namespace IaBimeta.Identity.Application;

/// <summary>
/// Permissões explícitas de cada papel. Nada é herdado implicitamente: o que um papel pode está escrito aqui.
/// Com escopo de organização, as permissões valem só para aquela organização. As permissões que não têm
/// organização (criar organização e ler a auditoria do tenant) só existem na concessão de escopo do tenant.
/// </summary>
public static class RolePermissions
{
    private static readonly Permission[] UserPermissions =
    {
        Permission.OrganizationRead,
        Permission.StructureRead,
    };

    // O usuário comum ainda não lê atendimentos: o acesso do atendente vem por fila e equipe, no ContactCenter (etapa 4).
    // D07.1-1 (emenda ao ADR 0042, 06/12/2026): o Supervisor SUPERVISIONA (lê atendimentos, supervisiona filas), mas NÃO opera atendimento por padrão: sem ConversationManage. Atuar também como atendente é uma
    // concessão individual expressa dessa permissão (ajuste individual), sem outro usuário, perfil ou licença.
    private static readonly Permission[] ManagerPermissions =
    {
        Permission.OrganizationRead,
        Permission.StructureRead,
        Permission.StructureManage,
        Permission.UserRead,
        Permission.ConversationRead,
        Permission.ChannelRead,
        Permission.QueueRead,
        Permission.QueueSupervise,
        Permission.IntegrationRead,
        Permission.WorkflowRead,
        Permission.WorkflowTest,
        Permission.ConsentManage,
    };

    // O atendente (papel da federação, ADR 0039): lê a organização, atende e transfere dentro das filas de que participa. Nada de estrutura, usuários, canais, integrações, fluxos nem auditoria.
    private static readonly Permission[] AttendantPermissions =
    {
        Permission.OrganizationRead,
        Permission.StructureRead,
        Permission.ConversationRead,
        Permission.ConversationManage,
        Permission.ChannelRead,
        Permission.QueueRead,
    };

    // Quem gere a organização gere os canais dela: o cadastro dos números e das unidades autorizadas muda quem pode atender.
    // E gere as filas: quem entra em cada fila muda quem atende quem.
    private static readonly Permission[] AdminPermissions =
    {
        Permission.OrganizationRead,
        Permission.StructureRead,
        Permission.StructureManage,
        Permission.StructureStatusManage,
        Permission.UserRead,
        Permission.UserManage,
        Permission.UserStatusManage,
        Permission.UserPermissionManage,
        Permission.ConversationRead,
        Permission.ConversationManage,
        Permission.ChannelRead,
        Permission.ChannelManage,
        Permission.QueueRead,
        Permission.QueueSupervise,
        Permission.QueueManage,
        Permission.IntegrationRead,
        Permission.IntegrationManage,
        Permission.IntegrationTest,
        Permission.IntegrationExecute,
        Permission.IntegrationExecuteWrite,
        Permission.WorkflowRead,
        Permission.WorkflowManage,
        Permission.WorkflowPublish,
        Permission.WorkflowTest,
        Permission.ConsentManage,
    };

    private static readonly Permission[] TenantAdminExtraPermissions =
    {
        Permission.OrganizationCreate,
        Permission.AuditRead,
        Permission.TenantSettingsManage,
        Permission.EmbedManage,
        Permission.AiSettingsRead,
        Permission.AiSettingsManage,
        Permission.AiCredentialManage,
        Permission.AiConnectivityTest,
        Permission.AiGenerationTest,
    };

    // Papéis da plataforma BImeta (ADR 0043): só existem no escopo do tenant técnico e só dão permissões de plataforma. Nenhum dá acesso a dado privado de cliente.
    private static readonly Permission[] PlatformAdministratorPermissions =
    {
        Permission.PlatformTenantRead,
        Permission.PlatformTenantCreate,
        Permission.PlatformTenantUpdate,
        Permission.PlatformTenantQuotaManage,
        Permission.PlatformFirstAdminManage,
        Permission.PlatformTenantSuspend,
        Permission.PlatformOperatorManage,
        Permission.PlatformPermissionManage,
        Permission.PlatformAuditRead,
        Permission.PlatformOverviewRead,
        // Etapa 07.2A (DE-E07-H17): gestão comercial completa. Operadores EXISTENTES na migração de transição recebem restrição individual destas (DE-E07-H22).
        Permission.PlatformCommercialRead,
        Permission.PlatformPriceTableManage,
        Permission.PlatformContractManage,
        Permission.PlatformDiscountManage,
        Permission.PlatformCommercialAuditRead,
    };

    private static readonly Permission[] PlatformCommercialPermissions =
    {
        Permission.PlatformTenantRead,
        Permission.PlatformTenantCreate,
        Permission.PlatformTenantUpdate,
        Permission.PlatformTenantQuotaManage,
        Permission.PlatformFirstAdminManage,
        Permission.PlatformOverviewRead,
        // Etapa 07.2A (DE-E07-H17): gestão comercial completa (preparatória, sem efeito operacional).
        Permission.PlatformCommercialRead,
        Permission.PlatformPriceTableManage,
        Permission.PlatformContractManage,
        Permission.PlatformDiscountManage,
        Permission.PlatformCommercialAuditRead,
    };

    private static readonly Permission[] PlatformViewerPermissions =
    {
        Permission.PlatformTenantRead,
        Permission.PlatformOverviewRead,
        // Etapa 07.2A (DE-E07-H17): só a consulta comercial.
        Permission.PlatformCommercialRead,
    };

    /// <param name="organizationId">A organização da concessão, ou nulo para a concessão de escopo do tenant.</param>
    public static IReadOnlyList<PermissionGrant> Expand(Role role, Guid? organizationId)
    {
        var permissoes = role switch
        {
            Role.User => UserPermissions,
            Role.Manager => ManagerPermissions,
            Role.Attendant => AttendantPermissions,
            Role.OrganizationAdmin => AdminPermissions,
            Role.PlatformAdministrator when organizationId is null => PlatformAdministratorPermissions,
            Role.PlatformCommercial when organizationId is null => PlatformCommercialPermissions,
            Role.PlatformViewer when organizationId is null => PlatformViewerPermissions,
            _ => Array.Empty<Permission>(),
        };

        var concedidas = permissoes.Select(p => new PermissionGrant(p, organizationId)).ToList();

        if (organizationId is null && role == Role.OrganizationAdmin)
        {
            concedidas.AddRange(TenantAdminExtraPermissions.Select(p => new PermissionGrant(p, null)));
        }

        return concedidas;
    }
}
