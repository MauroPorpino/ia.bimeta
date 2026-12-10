using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;

namespace IaBimeta.Identity.Tests;

/// <summary>
/// 07.1 B1, TC-15: CONGELA a matriz padrão de permissões por perfil (<see cref="RolePermissions"/>), nos dois escopos (organização e tenant). Uma mudança involuntária de padrão falha aqui; uma mudança INTENCIONAL (por exemplo, a decisão D07.1-1,
/// alternativa B: o Supervisor, papel <see cref="Role.Manager"/>, deixa de ter <see cref="Permission.ConversationManage"/>, com emenda ao ADR 0042) edita a lista do perfil correspondente em <see cref="Esperadas"/> no mesmo commit da alteração.
/// Os conjuntos são escritos por extenso (nada é derivado do código testado) e nenhum é vazio.
/// </summary>
public class MatrizDePermissoesPadraoTests
{
    private static readonly Guid Organizacao = Guid.Parse("00000000-0000-0000-0000-0000000000a1");

    /// <summary>As permissões padrão de cada perfil na concessão de ORGANIZAÇÃO. O Supervisor (Manager) NÃO tem ConversationManage (D07.1-1, alternativa B, emenda ao ADR 0042).</summary>
    private static readonly IReadOnlyDictionary<Role, string[]> Esperadas = new Dictionary<Role, string[]>
    {
        [Role.User] = new[] { "OrganizationRead", "StructureRead" },
        [Role.Attendant] = new[] { "OrganizationRead", "StructureRead", "ConversationRead", "ConversationManage", "ChannelRead", "QueueRead" },
        [Role.Manager] = new[]
        {
            "OrganizationRead", "StructureRead", "StructureManage", "UserRead", "ConversationRead", "ChannelRead", "QueueRead", "QueueSupervise",
            "IntegrationRead", "WorkflowRead", "WorkflowTest", "ConsentManage", // D07.1-1 B: o Supervisor supervisiona e NÃO opera atendimento por padrão (sem ConversationManage)
        },
        [Role.OrganizationAdmin] = new[]
        {
            "OrganizationRead", "StructureRead", "StructureManage", "StructureStatusManage", "UserRead", "UserManage", "UserStatusManage", "UserPermissionManage",
            "ConversationRead", "ConversationManage", "ChannelRead", "ChannelManage", "QueueRead", "QueueSupervise", "QueueManage",
            "IntegrationRead", "IntegrationManage", "IntegrationTest", "IntegrationExecute", "IntegrationExecuteWrite",
            "WorkflowRead", "WorkflowManage", "WorkflowPublish", "WorkflowTest", "ConsentManage",
        },
    };

    /// <summary>Só a concessão de escopo do tenant do Administrador soma estas (as demais concessões de tenant são iguais às de organização).</summary>
    private static readonly string[] SoDoTenantDoAdministrador =
    {
        "OrganizationCreate", "AuditRead", "TenantSettingsManage", "EmbedManage",
        "AiSettingsRead", "AiSettingsManage", "AiCredentialManage", "AiConnectivityTest", "AiGenerationTest",
    };

    private static string[] Nomes(Role papel, Guid? organizacao) =>
        RolePermissions.Expand(papel, organizacao).Select(g => g.Permission.ToString()).OrderBy(n => n, StringComparer.Ordinal).ToArray();

    private static string[] Ordenado(IEnumerable<string> nomes) => nomes.OrderBy(n => n, StringComparer.Ordinal).ToArray();

    public static TheoryData<Role> Perfis => new() { Role.User, Role.Attendant, Role.Manager, Role.OrganizationAdmin };

    [Fact]
    public void A_matriz_congelada_nao_e_vazia_e_cobre_os_quatro_perfis_funcionais()
    {
        Assert.Equal(4, Esperadas.Count);
        Assert.All(Esperadas.Values, conjunto => Assert.NotEmpty(conjunto));
        Assert.All(Esperadas.Values, conjunto => Assert.Equal(conjunto.Length, conjunto.Distinct().Count())); // sem repetição
    }

    [Theory]
    [MemberData(nameof(Perfis))]
    public void As_permissoes_padrao_do_perfil_na_organizacao_sao_exatamente_as_congeladas(Role papel)
    {
        var atuais = Nomes(papel, Organizacao);

        Assert.NotEmpty(atuais);
        Assert.Equal(Ordenado(Esperadas[papel]), atuais);
        Assert.All(RolePermissions.Expand(papel, Organizacao), g => Assert.Equal(Organizacao, g.OrganizationId)); // escopo de organização: nada vaza para o tenant
    }

    [Theory]
    [MemberData(nameof(Perfis))]
    public void As_permissoes_padrao_do_perfil_no_tenant_sao_as_congeladas_mais_as_exclusivas_do_administrador(Role papel)
    {
        var esperadas = papel == Role.OrganizationAdmin ? Esperadas[papel].Concat(SoDoTenantDoAdministrador) : Esperadas[papel];
        var atuais = Nomes(papel, null);

        Assert.NotEmpty(atuais);
        Assert.Equal(Ordenado(esperadas), atuais);
        Assert.All(RolePermissions.Expand(papel, null), g => Assert.Null(g.OrganizationId));
    }

    /// <summary>
    /// D07.1-1 (alternativa B): o Supervisor supervisiona (lê atendimentos e supervisiona filas) mas não opera atendimento por padrão, nos dois escopos; ninguém ganhou permissão com a mudança: o Atendente e o Administrador continuam
    /// com ConversationManage e nenhum perfil tem permissão que não tinha. O teste é redundante com a matriz congelada de propósito: nomeia a decisão.
    /// </summary>
    [Fact]
    public void D07_1_1_o_Supervisor_supervisiona_mas_nao_opera_atendimento_por_padrao_e_ninguem_ganhou_permissao()
    {
        foreach (var escopo in new Guid?[] { Organizacao, null })
        {
            var supervisor = Nomes(Role.Manager, escopo);
            Assert.DoesNotContain("ConversationManage", supervisor);
            Assert.Contains("ConversationRead", supervisor);
            Assert.Contains("QueueSupervise", supervisor);
            Assert.Contains("QueueRead", supervisor);
        }

        Assert.Contains("ConversationManage", Nomes(Role.Attendant, Organizacao));
        Assert.Contains("ConversationManage", Nomes(Role.OrganizationAdmin, Organizacao));

        // O padrão anterior do Supervisor era este mais ConversationManage: o novo é subconjunto estrito do antigo (ninguém recebe nada).
        var anterior = Esperadas[Role.Manager].Append("ConversationManage").ToArray();
        Assert.True(Nomes(Role.Manager, Organizacao).All(anterior.Contains));
        Assert.Equal(anterior.Length - 1, Nomes(Role.Manager, Organizacao).Length);
    }

    [Fact]
    public void As_permissoes_exclusivas_do_tenant_nunca_aparecem_na_concessao_de_organizacao()
    {
        var naOrganizacao = Nomes(Role.OrganizationAdmin, Organizacao);

        Assert.NotEmpty(SoDoTenantDoAdministrador);
        Assert.Empty(naOrganizacao.Intersect(SoDoTenantDoAdministrador));
    }

    [Fact]
    public void Os_perfis_de_plataforma_nao_dao_nada_em_concessao_de_organizacao()
    {
        foreach (var papel in new[] { Role.PlatformAdministrator, Role.PlatformCommercial, Role.PlatformViewer })
        {
            Assert.Empty(RolePermissions.Expand(papel, Organizacao));
            Assert.NotEmpty(RolePermissions.Expand(papel, null)); // só no tenant técnico
        }
    }
}
