using IaBimeta.SharedKernel;

namespace IaBimeta.Tenancy.Tests;

/// <summary>Etapa 06, decisões 05 e 06: os vínculos com unidade e setor RESTRINGEM (interseção), com herança descendente, sem herança ascendente e sem ampliar permissão.</summary>
public sealed class StructureLinksPolicyTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly Guid OrgA = Guid.NewGuid();
    private static readonly Guid OrgB = Guid.NewGuid();
    private static readonly Guid U1 = Guid.NewGuid();
    private static readonly Guid U2 = Guid.NewGuid();
    private static readonly Guid S1 = Guid.NewGuid();
    private static readonly Guid S2 = Guid.NewGuid();

    private static RequestContext Com(params StructureLink[] vinculos) =>
        new(Tenant, "teste", new ActorPrincipal(Guid.NewGuid(), Guid.NewGuid(), [new PermissionGrant(Permission.ConversationRead, null)], null, vinculos));

    [Fact]
    public void Sem_vinculos_vale_a_organizacao_inteira()
    {
        var c = Com();
        Assert.True(c.IsWithinStructureLinks(OrgA, U1, S1));
        Assert.True(c.IsWithinStructureLinks(OrgA, null, null));
    }

    [Fact]
    public void Contexto_de_sistema_nunca_e_restringido() =>
        Assert.True(new RequestContext(Tenant, "teste").IsWithinStructureLinks(OrgA, U1, S1));

    [Fact]
    public void Vinculo_a_unidade_cobre_os_setores_dela_e_so_ela_na_organizacao()
    {
        var c = Com(new StructureLink(OrgA, U1, null));
        Assert.True(c.IsWithinStructureLinks(OrgA, U1, S1)); // descendente: setor da unidade vinculada
        Assert.True(c.IsWithinStructureLinks(OrgA, U1, null));
        Assert.False(c.IsWithinStructureLinks(OrgA, U2, S2)); // outra unidade da mesma organização
        Assert.False(c.IsWithinStructureLinks(OrgA, null, null)); // sem herança ascendente: o nível da organização não cabe no vínculo
    }

    [Fact]
    public void Vinculo_a_setor_cobre_so_o_setor()
    {
        var c = Com(new StructureLink(OrgA, null, S1));
        Assert.True(c.IsWithinStructureLinks(OrgA, U1, S1));
        Assert.True(c.IsWithinStructureLinks(OrgA, null, S1)); // setor direto na organização
        Assert.False(c.IsWithinStructureLinks(OrgA, U1, S2));
        Assert.False(c.IsWithinStructureLinks(OrgA, U1, null));
    }

    [Fact]
    public void O_vinculo_numa_organizacao_nao_restringe_nem_amplia_outra()
    {
        var c = Com(new StructureLink(OrgA, U1, null));
        Assert.True(c.IsWithinStructureLinks(OrgB, U2, S2)); // sem vínculo em B: a permissão de B vale inteira (a de A nunca é usada em B)
        Assert.False(c.IsWithinStructureLinks(OrgA, U2, null));
    }

    [Fact]
    public void Varios_vinculos_somam_o_alcance_dentro_da_restricao()
    {
        var c = Com(new StructureLink(OrgA, U1, null), new StructureLink(OrgA, null, S2));
        Assert.True(c.IsWithinStructureLinks(OrgA, U1, S1));
        Assert.True(c.IsWithinStructureLinks(OrgA, U2, S2));
        Assert.False(c.IsWithinStructureLinks(OrgA, U2, S1));
    }


    // E06-02: o vinculo com unidade E setor cobre SO aquele setor naquela unidade.

    [Fact]
    public void Vinculo_com_unidade_e_setor_cobre_so_o_setor_nunca_a_unidade_inteira()
    {
        var c = Com(new StructureLink(OrgA, U1, S1));
        Assert.True(c.IsWithinStructureLinks(OrgA, U1, S1));
        Assert.False(c.IsWithinStructureLinks(OrgA, U1, S2)); // outro setor da mesma unidade
        Assert.False(c.IsWithinStructureLinks(OrgA, U1, null)); // registro sem setor, na mesma unidade
        Assert.False(c.IsWithinStructureLinks(OrgA, U2, S1)); // o setor vinculado, mas em outra unidade
        Assert.False(c.IsWithinStructureLinks(OrgA, null, S1)); // o setor sem a unidade do vinculo
        Assert.False(c.IsWithinStructureLinks(OrgA, U2, S2));
    }

    [Fact]
    public void Vinculos_independentes_compoem_a_abrangencia_sem_misturar_unidade_de_um_com_setor_de_outro()
    {
        var c = Com(new StructureLink(OrgA, U1, S1), new StructureLink(OrgA, U2, null));
        Assert.True(c.IsWithinStructureLinks(OrgA, U1, S1));
        Assert.True(c.IsWithinStructureLinks(OrgA, U2, S2)); // a unidade 2 inteira
        Assert.False(c.IsWithinStructureLinks(OrgA, U1, S2)); // a unidade 1 NAO e inteira: so o setor 1
        Assert.False(c.IsWithinStructureLinks(OrgA, U1, null));
    }

    [Fact]
    public void Setor_compartilhado_vinculado_numa_organizacao_nao_amplia_o_acesso_a_outra()
    {
        // O vinculo de setor (sem unidade) na organizacao B cobre so aquele setor em B; em A, sem vinculo, vale a organizacao de A inteira (permissao propria de A).
        var c = Com(new StructureLink(OrgB, null, S1));
        Assert.True(c.IsWithinStructureLinks(OrgB, U2, S1));
        Assert.False(c.IsWithinStructureLinks(OrgB, U2, S2));
        Assert.True(c.IsWithinStructureLinks(OrgA, U1, S2));
    }

    [Fact]
    public void HasWholeOrganization_so_e_verdadeiro_sem_vinculo_na_organizacao()
    {
        Assert.True(Com().HasWholeOrganization(OrgA));
        Assert.True(new RequestContext(Tenant, "teste").HasWholeOrganization(OrgA));
        var c = Com(new StructureLink(OrgA, U1, null));
        Assert.False(c.HasWholeOrganization(OrgA));
        Assert.True(c.HasWholeOrganization(OrgB));
    }

    private sealed record Linha(Guid Org, Guid? Unidade, Guid? Setor);

    [Fact]
    public void O_filtro_de_consulta_e_a_decisao_por_recurso_dao_sempre_a_mesma_resposta()
    {
        var orgs = new[] { OrgA, OrgB };
        var unidades = new Guid?[] { null, U1, U2 };
        var setores = new Guid?[] { null, S1, S2 };
        var linhas = (from o in orgs from u in unidades from s in setores select new Linha(o, u, s)).ToList();
        var casos = new[]
        {
            Array.Empty<StructureLink>(),
            [new StructureLink(OrgA, U1, null)],
            [new StructureLink(OrgA, null, S1)],
            [new StructureLink(OrgA, U1, S1)],
            [new StructureLink(OrgA, U1, S1), new StructureLink(OrgA, U2, null), new StructureLink(OrgB, null, S2)],
        };

        foreach (var vinculos in casos)
        {
            var contexto = Com(vinculos);
            var esperado = linhas.Where(l => contexto.IsWithinStructureLinks(l.Org, l.Unidade, l.Setor)).ToHashSet();
            var escopo = StructureScope.Of(contexto);
            var filtrado = escopo is null
                ? linhas.AsQueryable()
                : escopo.Apply(linhas.AsQueryable(), l => l.Org, l => l.Unidade, l => l.Setor);
            Assert.Equal(esperado, filtrado.ToHashSet());
        }
    }
    [Fact]
    public void O_vinculo_nunca_concede_permissao()
    {
        var c = Com(new StructureLink(OrgA, U1, null));
        // A interseção é uma condição A MAIS: a permissão continua vindo só das concessões.
        Assert.False(c.IsAllowed(Permission.StructureManage, OrgA));
        Assert.False(c.IsAllowed(Permission.QueueManage, OrgA));
        Assert.True(c.IsAllowed(Permission.ConversationRead, OrgA));
    }
}
