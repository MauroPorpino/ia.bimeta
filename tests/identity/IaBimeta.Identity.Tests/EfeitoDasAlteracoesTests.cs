using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;

namespace IaBimeta.Identity.Tests;

/// <summary>
/// E071-08-02: o que o usuário GANHA entre dois estados efetivos (ambos calculados por <see cref="EffectivePermissions.Compute"/>, o único interpretador). A comparação é por escopo: uma permissão de organização é coberta por uma de tenant da mesma permissão;
/// uma de tenant só por outra de tenant (a de organização nunca a cobre, nem a soma de todas as organizações existentes: cobre as futuras só o tenant).
/// </summary>
public class EfeitoDasAlteracoesTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly Guid Usuario = Guid.NewGuid();
    private static readonly Guid OrgA = Guid.NewGuid();
    private static readonly Guid OrgB = Guid.NewGuid();
    private static readonly DateTimeOffset Agora = new(2026, 12, 7, 12, 0, 0, TimeSpan.Zero);

    private static UserOrganizationGrant Concessao(Guid? organizacao, Role papel) => UserOrganizationGrant.Create(Tenant, Usuario, organizacao, papel, Agora, null);

    private static UserPermissionOverride Ajuste(Guid? organizacao, Permission permissao, OverrideEffect efeito) => UserPermissionOverride.Create(Tenant, Usuario, organizacao, permissao, efeito, Agora, null);

    [Fact]
    public void Remover_a_restricao_de_organizacao_que_suprimia_a_concessao_de_tenant_e_um_ganho_de_escopo_do_tenant()
    {
        var concessoes = new[] { Concessao(OrgA, Role.Attendant), Concessao(null, Role.Attendant) };
        var antes = EffectivePermissions.Compute(concessoes, new[] { Ajuste(OrgA, Permission.ConversationManage, OverrideEffect.Deny) });
        var depois = EffectivePermissions.Compute(concessoes, Array.Empty<UserPermissionOverride>());

        Assert.DoesNotContain(antes, g => g.Permission == Permission.ConversationManage); // suprimida em todo escopo
        var ganhos = EffectivePermissions.Gained(antes, depois);

        Assert.Contains(new PermissionGrant(Permission.ConversationManage, null), ganhos); // o tenant volta a ter (cobre as organizações futuras)
        Assert.Contains(new PermissionGrant(Permission.ConversationManage, OrgA), ganhos);
        Assert.Equal(2, ganhos.Count); // e nada mais
    }

    [Fact]
    public void Uma_permissao_de_organizacao_coberta_pelo_tenant_nao_e_ganho_mas_a_de_tenant_nao_e_coberta_pela_de_organizacao()
    {
        var doTenant = new[] { new PermissionGrant(Permission.QueueRead, null) };
        var daOrganizacao = new[] { new PermissionGrant(Permission.QueueRead, OrgA) };

        Assert.Empty(EffectivePermissions.Gained(doTenant, daOrganizacao)); // já tinha em A pelo tenant
        Assert.Equal(new[] { new PermissionGrant(Permission.QueueRead, null) }, EffectivePermissions.Gained(daOrganizacao, doTenant)); // o tenant é mais do que A
        Assert.Equal(new[] { new PermissionGrant(Permission.QueueRead, OrgB) }, EffectivePermissions.Gained(daOrganizacao, new[] { new PermissionGrant(Permission.QueueRead, OrgB) })); // outra organização
    }

    [Fact]
    public void A_soma_das_organizacoes_existentes_nao_cobre_o_tenant()
    {
        var porOrganizacao = new[] { new PermissionGrant(Permission.QueueRead, OrgA), new PermissionGrant(Permission.QueueRead, OrgB) };

        Assert.Single(EffectivePermissions.Gained(porOrganizacao, new[] { new PermissionGrant(Permission.QueueRead, null) }));
    }

    [Fact]
    public void Sem_mudanca_ou_so_com_perda_nao_ha_ganho()
    {
        var concessoes = new[] { Concessao(OrgA, Role.Manager) };
        var antes = EffectivePermissions.Compute(concessoes, Array.Empty<UserPermissionOverride>());
        var restrito = EffectivePermissions.Compute(concessoes, new[] { Ajuste(OrgA, Permission.QueueRead, OverrideEffect.Deny) });

        Assert.Empty(EffectivePermissions.Gained(antes, antes));
        Assert.Empty(EffectivePermissions.Gained(antes, restrito)); // restringir nunca é ganho
        Assert.Single(EffectivePermissions.Gained(restrito, antes)); // e remover a restrição devolve exatamente a que foi retirada
    }

    [Fact]
    public void Usuario_novo_ganha_tudo_o_que_o_perfil_e_os_ajustes_dao()
    {
        var depois = EffectivePermissions.Compute(new[] { Concessao(OrgA, Role.Attendant) }, new[] { Ajuste(OrgA, Permission.QueueSupervise, OverrideEffect.Grant) });

        Assert.Equal(depois.Count, EffectivePermissions.Gained(Array.Empty<PermissionGrant>(), depois).Count);
    }
}
