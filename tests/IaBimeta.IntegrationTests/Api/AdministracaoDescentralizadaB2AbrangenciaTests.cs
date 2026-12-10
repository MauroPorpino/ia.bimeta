using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Application;
using IaBimeta.Tenancy.Domain;
using Microsoft.Extensions.DependencyInjection;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// 07.1, B2, correções da auditoria B1/B2: E071-06-01 (P1) e E071-06-03 (P2), contra PostgreSQL real e os serviços reais.
/// <list type="bullet">
/// <item><b>E071-06-01:</b> toda operação administrativa sobre um usuário EXISTENTE avalia a abrangência ANTERIOR do alvo (sob a trava, com a autoridade relida) e também a RESULTANTE: quem é restrito a uma unidade não acrescenta o primeiro vínculo a quem tem a
/// organização inteira (nem altera quem tem unidades de fora), por nenhuma rota nem sequência de rotas; a recusa não deixa nada gravado (fotografia SQL), nem token, nem sessão revogada, nem evento de sucesso.</item>
/// <item><b>E071-06-03:</b> a autorização é LOCAL (só o contexto efetivamente alterado) nas operações que mudam o acesso a UMA organização, e GLOBAL (todos os contextos do alvo) nas que mudam dados, situação, credenciais ou sessões.</item>
/// </list>
/// </summary>
public sealed partial class AdministracaoDescentralizadaB2Tests
{
    private static readonly SensitiveAudit Confirmacao = new("identity.user.permission.set.confirmed", Motivo);

    // ------------------------------------------------------------------ apoio

    /// <summary>A fotografia de sempre, mais o detalhe dos ajustes individuais e as sessões ainda vivas: igual antes e depois = a recusa não gravou nada, nem revogou sessão.</summary>
    private static async Task<string> FotografiaCompletaAsync(Guid tenant) =>
        await FotografiaAsync(tenant)
        + ";ajustes=" + await TextoAsync("SELECT coalesce(string_agg(user_id::text || ':' || coalesce(organization_id::text, '') || ':' || permission::text || ':' || effect::text, ',' ORDER BY user_id::text, coalesce(organization_id::text, ''), permission::text), '') FROM identity.user_permission_overrides WHERE tenant_id = @t", tenant)
        + ";sessoes-vivas=" + await EscalarAsync("SELECT count(*) FROM identity.sessions WHERE tenant_id = @t AND revoked_at IS NULL", ("t", tenant));

    private async Task<string> EntrarAsync(Cena s, UsuarioCriado usuario) =>
        (await s.C.ComoAsync(null, sp => sp.GetRequiredService<AuthenticationService>().LoginAsync(usuario.TenantSlug, usuario.Email, usuario.Senha))).Token;

    private async Task<AuthenticatedPrincipal?> AutenticarAsync(string token)
    {
        await using var escopo = banco.NovoEscopo();
        return await escopo.ServiceProvider.GetRequiredService<SessionAuthenticator>().AuthenticateAsync(token);
    }

    private static Task<string> PerfilNaOrganizacaoAsync(Guid tenant, Guid usuario, Guid? organizacao) =>
        TextoAsync($"SELECT coalesce(string_agg(role::text, ','), '') FROM identity.user_organization_grants WHERE tenant_id = @t AND user_id = '{usuario}' AND {(organizacao is null ? "organization_id IS NULL" : $"organization_id = '{organizacao}'")}", tenant);

    private static Task<string> AjustesNaOrganizacaoAsync(Guid tenant, Guid usuario, Guid organizacao) =>
        TextoAsync($"SELECT coalesce(string_agg(permission::text || ':' || effect::text, ',' ORDER BY permission::text), '') FROM identity.user_permission_overrides WHERE tenant_id = @t AND user_id = '{usuario}' AND organization_id = '{organizacao}'", tenant);

    private static Task<string> VinculosNaOrganizacaoAsync(Guid tenant, Guid usuario, Guid organizacao) =>
        TextoAsync($"SELECT coalesce(string_agg(coalesce(business_unit_id::text, '') || '/' || coalesce(department_id::text, ''), ',' ORDER BY id::text), '') FROM identity.user_structure_links WHERE tenant_id = @t AND user_id = '{usuario}' AND organization_id = '{organizacao}'", tenant);

    private static Task<string> SituacaoAsync(Guid tenant, Guid usuario) =>
        TextoAsync($"SELECT status::text FROM identity.users WHERE tenant_id = @t AND id = '{usuario}'", tenant);

    private Task<int> VagasAsync(Cena s) => s.C.ComoAsync(s.Ator, async sp => (await sp.GetRequiredService<UserAdminService>().GetUsageAsync()).SeatsUsed);

    private static Task VincularPeloTenantAsync(Cena s, Guid usuario, Guid organizacao, Guid? unidade, Guid? setor) =>
        ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(usuario, organizacao, unidade, setor));

    /// <summary>Administrador de UMA OU MAIS organizações inteiras (sem vínculos), com a autoridade persistida e o contexto correspondente.</summary>
    private async Task<(UsuarioCriado Usuario, RequestContext Contexto)> AdminDasAsync(Cena s, params Guid[] organizacoes)
    {
        var usuario = await banco.CriarUsuarioAsync(s.C.Tenant, organizacoes[0], Role.OrganizationAdmin);
        foreach (var extra in organizacoes.Skip(1))
        {
            await ConcederDiretoAsync(s, usuario.Id, extra, Role.OrganizationAdmin);
        }

        var permissoes = organizacoes.SelectMany(o => RolePermissions.Expand(Role.OrganizationAdmin, o)).ToArray();
        return (usuario, PostgresFixture.ContextoDeUsuario(s.C.Tenant, usuario.Id, permissoes));
    }

    /// <summary>O alvo com acesso nas organizações A e B (cada uma com um vínculo próprio e um ajuste individual em B), uma sessão aberta e uma situação ativa: o que uma operação LOCAL em A não pode tocar em B.</summary>
    private async Task<(UsuarioCriado Alvo, string Token)> AlvoEmAeBAsync(Cena s)
    {
        var alvo = s.Alvo;
        await ConcederDiretoAsync(s, alvo.Id, s.OrgB, Role.Attendant);
        await VincularPeloTenantAsync(s, alvo.Id, s.OrgA, s.U1, null);
        await VincularPeloTenantAsync(s, alvo.Id, s.OrgB, s.U3, null);
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(alvo.Id, s.OrgB, Permission.ChannelRead, OverrideEffect.Deny, default, Confirmacao));
        return (alvo, await EntrarAsync(s, alvo));
    }

    private static readonly string[] OperacoesLocaisSobreOAlvo =
    {
        "acrescentar-vinculo", "perfil-com-vinculos", "perfil-sem-vinculos", "ajuste-restricao", "ajuste-concessao", "remover-ajuste", "restaurar-ajustes", "revogar-acesso",
    };

    private static Task ExecutarLocalAsync(string operacao, Cena s, RequestContext contexto, Guid alvo) => operacao switch
    {
        "acrescentar-vinculo" => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(alvo, s.OrgA, s.U1, null)),
        "perfil-com-vinculos" => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgA, alvo, Role.Attendant, default, null, Vinculos((s.U1, null)).StructureLinks)),
        "perfil-sem-vinculos" => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgA, alvo, Role.User)),
        "ajuste-restricao" => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(alvo, s.OrgA, Permission.QueueRead, OverrideEffect.Deny, default, Confirmacao)),
        "ajuste-concessao" => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(alvo, s.OrgA, Permission.QueueSupervise, OverrideEffect.Grant, default, Confirmacao)),
        "remover-ajuste" => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().RemoveOverrideAsync(alvo, s.OrgA, Permission.QueueRead, default, Confirmacao)),
        "restaurar-ajustes" => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().ResetOverridesAsync(alvo, true, s.OrgA, default, Confirmacao)),
        "revogar-acesso" => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().RevokeRoleAsync(s.OrgA, alvo)),
        _ => throw new ArgumentException(operacao),
    };

    private static readonly string[] OperacoesGlobaisSobreOAlvo = { "atualizar-dados", "desativar", "redefinir-senha", "revogar-sessoes" };

    // ------------------------------------------------------------------ E071-06-01: a abrangência ANTERIOR do alvo também conta

    [Fact]
    public async Task E071_06_01_o_restrito_a_unidade_nao_acrescenta_o_primeiro_vinculo_a_quem_tem_a_organizacao_inteira_e_nenhuma_operacao_global_se_segue()
    {
        var s = await MontarAsync("b2-e0601a");
        var tenant = s.C.Tenant.TenantId.Value;
        var (_, restrito) = await RestritoAsync(s, new StructureLink(s.OrgA, s.U1, null));
        var token = await EntrarAsync(s, s.Alvo); // o alvo (organização inteira) tem uma sessão viva
        var antes = await FotografiaCompletaAsync(tenant);

        // Etapa 1 do contorno: o vínculo transformaria o alvo, de "organização inteira" (fora do alcance do restrito), em "só U1" (dentro).
        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, restrito, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(s.Alvo.Id, s.OrgA, s.U1, null)));

        // Etapa 2: as operações globais que só passariam depois do vínculo seguem negadas (a abrangência do alvo nunca foi transformada).
        foreach (var operacao in OperacoesGlobaisSobreOAlvo.Append("revogar-perfil"))
        {
            await Assert.ThrowsAsync<AccessDeniedException>(() => ExecutarGlobalAsync(operacao, s, restrito, s.Alvo.Id));
        }

        Assert.Equal(antes, await FotografiaCompletaAsync(tenant)); // nada gravado: nem vínculo, nem situação, nem token de redefinição, nem sessão revogada, nem evento de sucesso
        Assert.Equal(0, await VinculosDoUsuarioAsync(tenant, s.Alvo.Id));
        Assert.NotNull(await AutenticarAsync(token));
        Assert.Equal("Active", await SituacaoAsync(tenant, s.Alvo.Id));
    }

    [Fact]
    public async Task E071_06_01_o_PUT_de_perfil_com_vinculos_nao_contorna_a_regra_e_nada_e_gravado()
    {
        var s = await MontarAsync("b2-e0601b");
        var tenant = s.C.Tenant.TenantId.Value;
        var (_, restrito) = await RestritoAsync(s, new StructureLink(s.OrgA, s.U1, null));
        var token = await EntrarAsync(s, s.Alvo);
        var antes = await FotografiaCompletaAsync(tenant);

        await Assert.ThrowsAsync<AccessDeniedException>(() => ExecutarLocalAsync("perfil-com-vinculos", s, restrito, s.Alvo.Id));
        foreach (var operacao in OperacoesGlobaisSobreOAlvo)
        {
            await Assert.ThrowsAsync<AccessDeniedException>(() => ExecutarGlobalAsync(operacao, s, restrito, s.Alvo.Id));
        }

        Assert.Equal(antes, await FotografiaCompletaAsync(tenant));
        Assert.Equal(0, await VinculosDoUsuarioAsync(tenant, s.Alvo.Id));
        Assert.Equal(Role.Attendant.ToString(), await PerfilNaOrganizacaoAsync(tenant, s.Alvo.Id, s.OrgA));
        Assert.NotNull(await AutenticarAsync(token));
    }

    [Theory]
    [InlineData("inteira")]
    [InlineData("fora")]
    [InlineData("dentro-e-fora")]
    [InlineData("tenant-sem-vinculo")]
    public async Task E071_06_01_a_sequencia_de_operacoes_locais_do_restrito_sobre_quem_nao_esta_inteiro_na_unidade_dele_nao_transforma_a_autoridade_nem_grava_nada(string caso)
    {
        var s = await MontarAsync("b2-e0601c-" + caso);
        var tenant = s.C.Tenant.TenantId.Value;
        var (_, restrito) = await RestritoAsync(s, new StructureLink(s.OrgA, s.U1, null));
        var alvo = s.Alvo;
        switch (caso)
        {
            case "fora": // só U2 (fora da abrangência dele)
                await VincularPeloTenantAsync(s, alvo.Id, s.OrgA, s.U2, null);
                break;
            case "dentro-e-fora": // U1 (dentro) e U2 (fora): a parte de dentro não basta, o alvo não cabe INTEIRO
                await VincularPeloTenantAsync(s, alvo.Id, s.OrgA, s.U1, null);
                await VincularPeloTenantAsync(s, alvo.Id, s.OrgA, s.U2, null);
                break;
            case "tenant-sem-vinculo": // também tem acesso de escopo do tenant: em A seu acesso é a organização inteira
                await ConcederDiretoAsync(s, alvo.Id, null, Role.User);
                break;
        }

        var token = await EntrarAsync(s, alvo);
        var antes = await FotografiaCompletaAsync(tenant);

        foreach (var operacao in OperacoesLocaisSobreOAlvo)
        {
            await Assert.ThrowsAsync<AccessDeniedException>(() => ExecutarLocalAsync(operacao, s, restrito, alvo.Id));
            Assert.Equal(antes, await FotografiaCompletaAsync(tenant));
        }

        // Remover cada vínculo do alvo (P3-1): no caso "dentro-e-fora" o vínculo de U1 cabe na abrangência do restrito e sobra o de U2 (não é a última remoção); só a abrangência ANTERIOR do alvo (U1 e U2) nega. Nos casos sem vínculo não há o que remover.
        foreach (var vinculo in await VinculosAsync(s, alvo.Id))
        {
            await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, restrito, sp => sp.GetRequiredService<UserStructureLinkService>().RemoveAsync(alvo.Id, vinculo.Id, default, new SensitiveInput(true, "reorganizacao"))));
            Assert.Equal(antes, await FotografiaCompletaAsync(tenant));
        }

        foreach (var operacao in OperacoesGlobaisSobreOAlvo)
        {
            await Assert.ThrowsAsync<AccessDeniedException>(() => ExecutarGlobalAsync(operacao, s, restrito, alvo.Id));
        }

        Assert.Equal(antes, await FotografiaCompletaAsync(tenant));
        Assert.NotNull(await AutenticarAsync(token));
    }

    [Fact]
    public async Task E071_06_01_o_acesso_anterior_por_escopo_do_tenant_e_a_organizacao_inteira_e_so_a_abrangencia_anterior_nega_a_quem_cobre_as_permissoes()
    {
        // P3-2: isola a cláusula "concessão de escopo do tenant" do estado anterior. O responsável é administrador do TENANT (cobre as permissões do alvo) restrito a U1 em A; o alvo só tem concessão de escopo do tenant
        // (nenhuma concessão de A, nenhum vínculo): em A o acesso dele é a organização inteira. A cobertura passa; o resultado pedido (U1) caberia; só a abrangência ANTERIOR recusa.
        var s = await MontarAsync("b2-e0601k");
        var tenant = s.C.Tenant.TenantId.Value;
        var responsavel = await banco.CriarAdministradorDoTenantAsync(s.C.Tenant);
        await VincularPeloTenantAsync(s, responsavel.Id, s.OrgA, s.U1, null);
        var contexto = new RequestContext(s.C.Tenant.TenantId, "teste-integracao", new ActorPrincipal(responsavel.Id, Guid.NewGuid(), RolePermissions.Expand(Role.OrganizationAdmin, null).ToArray(), null, new[] { new StructureLink(s.OrgA, s.U1, null) }));
        var alvo = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant);
        await RemoverConcessaoDiretoAsync(s, alvo.Id, s.OrgA);
        await ConcederDiretoAsync(s, alvo.Id, null, Role.Attendant);
        var antes = await FotografiaCompletaAsync(tenant);

        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgA, alvo.Id, Role.Attendant, default, null, Vinculos((s.U1, null)).StructureLinks)));

        Assert.Equal(antes, await FotografiaCompletaAsync(tenant));
        Assert.Equal(0, await VinculosDoUsuarioAsync(tenant, alvo.Id));
    }

    [Fact]
    public async Task E071_06_01_remover_o_vinculo_de_quem_tem_unidades_de_fora_e_negado_mesmo_quando_o_vinculo_removido_cabe_e_sobra_outro()
    {
        var s = await MontarAsync("b2-e0601l");
        var tenant = s.C.Tenant.TenantId.Value;
        var (_, restrito) = await RestritoAsync(s, new StructureLink(s.OrgA, s.U1, null));
        var alvo = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant);
        await VincularPeloTenantAsync(s, alvo.Id, s.OrgA, s.U1, null);
        await VincularPeloTenantAsync(s, alvo.Id, s.OrgA, s.U2, null);
        var vinculoU1 = (await VinculosAsync(s, alvo.Id)).Single(v => v.BusinessUnitId == s.U1);
        var antes = await FotografiaCompletaAsync(tenant);

        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, restrito, sp => sp.GetRequiredService<UserStructureLinkService>().RemoveAsync(alvo.Id, vinculoU1.Id, default, new SensitiveInput(true, "reorganizacao"))));

        Assert.Equal(antes, await FotografiaCompletaAsync(tenant));
        Assert.Equal(2, await VinculosDoUsuarioAsync(tenant, alvo.Id));
    }

    [Fact]
    public async Task E071_06_01_caminhos_legitimos_do_restrito_continuam_com_varias_unidades_e_o_alvo_ja_inteiro_na_abrangencia()
    {
        var s = await MontarAsync("b2-e0601d");
        var tenant = s.C.Tenant.TenantId.Value;
        var (_, restrito) = await RestritoAsync(s, new StructureLink(s.OrgA, s.U1, null), new StructureLink(s.OrgA, s.U2, null)); // duas unidades
        var alvo = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant);
        await VincularPeloTenantAsync(s, alvo.Id, s.OrgA, s.U2, null); // já está inteiro na abrangência (só U2)

        await ComoAsync(s, restrito, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(alvo.Id, s.OrgA, s.U1, null)); // anterior {U2} e resultante {U1,U2}: ambos dentro
        Assert.Equal(2, await VinculosDoUsuarioAsync(tenant, alvo.Id));

        await ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgA, alvo.Id, Role.User, default, null, Vinculos((s.U1, null)).StructureLinks));
        await ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(alvo.Id, s.OrgA, Permission.QueueRead, OverrideEffect.Deny, default, Confirmacao));
        await ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().RemoveOverrideAsync(alvo.Id, s.OrgA, Permission.QueueRead, default, Confirmacao));
        var vinculoU1 = (await VinculosAsync(s, alvo.Id)).Single(v => v.BusinessUnitId == s.U1);
        await ComoAsync(s, restrito, sp => sp.GetRequiredService<UserStructureLinkService>().RemoveAsync(alvo.Id, vinculoU1.Id, default, new SensitiveInput(true, "reorganizacao"))); // sobra U2: ainda dentro
        await ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().DeactivateAsync(alvo.Id)); // global, sobre quem cabe inteiro
        await ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().ReactivateAsync(alvo.Id));
        await ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().RevokeRoleAsync(s.OrgA, alvo.Id));
        Assert.Equal(0, await ConcessoesDoUsuarioAsync(tenant, alvo.Id));
    }

    [Fact]
    public async Task E071_06_01_o_estado_resultante_tambem_conta_o_restrito_nao_leva_quem_esta_dentro_da_unidade_dele_para_fora_dela()
    {
        var s = await MontarAsync("b2-e0601j");
        var tenant = s.C.Tenant.TenantId.Value;
        var (_, restrito) = await RestritoAsync(s, new StructureLink(s.OrgA, s.U1, null));
        var dentro = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant);
        await VincularPeloTenantAsync(s, dentro.Id, s.OrgA, s.U1, null); // o ANTERIOR cabe na abrangência do restrito
        var antes = await FotografiaCompletaAsync(tenant);

        // O RESULTANTE (U1 + U2) não cabe: nem pelo vínculo avulso, nem pelo perfil com vínculos.
        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, restrito, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(dentro.Id, s.OrgA, s.U2, null)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgA, dentro.Id, Role.User, default, null, Vinculos((s.U2, null)).StructureLinks)));

        Assert.Equal(antes, await FotografiaCompletaAsync(tenant));
        Assert.Equal(s.U1, Assert.Single(await VinculosAsync(s, dentro.Id)).BusinessUnitId);
    }

    [Fact]
    public async Task E071_06_01_a_admissao_inicial_na_propria_abrangencia_e_a_primeira_concessao_a_usuario_existente_continuam_e_a_restauracao_legitima_difere_da_concessao_indevida()
    {
        var s = await MontarAsync("b2-e0601e");
        var tenant = s.C.Tenant.TenantId.Value;
        // O responsável é restrito a U1 em A e administra B inteira (por isso enxerga quem só está em B).
        var responsavel = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.OrganizationAdmin);
        await ConcederDiretoAsync(s, responsavel.Id, s.OrgB, Role.OrganizationAdmin);
        await VincularPeloTenantAsync(s, responsavel.Id, s.OrgA, s.U1, null);
        var contexto = new RequestContext(s.C.Tenant.TenantId, "teste-integracao", new ActorPrincipal(responsavel.Id, Guid.NewGuid(),
            RolePermissions.Expand(Role.OrganizationAdmin, s.OrgA).Concat(RolePermissions.Expand(Role.OrganizationAdmin, s.OrgB)).ToArray(), null, new[] { new StructureLink(s.OrgA, s.U1, null) }));
        var soEmB = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgB, Role.Attendant);

        // Admissão inicial legítima, dentro da própria abrangência.
        var admitido = await ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(s.OrgA, Email(), "Novo", Role.Attendant, null, default, Vinculos((s.U1, null))));
        Assert.Equal(s.U1, Assert.Single(await VinculosAsync(s, admitido.User.Id)).BusinessUnitId);

        // Primeira concessão em A a um usuário que ainda não tinha acesso a A: o estado anterior em A é "nenhum", o resultante é U1.
        await ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgA, soEmB.Id, Role.Attendant, default, null, Vinculos((s.U1, null)).StructureLinks));
        Assert.Equal(Role.Attendant.ToString(), await PerfilNaOrganizacaoAsync(tenant, soEmB.Id, s.OrgA));

        // Revogar o acesso a A (estava inteiro em U1) e RESTAURÁ-LO: restauração legítima de acesso anteriormente autorizado, de novo dentro da abrangência dele.
        await ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().RevokeRoleAsync(s.OrgA, soEmB.Id));
        Assert.Equal(string.Empty, await PerfilNaOrganizacaoAsync(tenant, soEmB.Id, s.OrgA));
        await ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgA, soEmB.Id, Role.Attendant, default, null, Vinculos((s.U1, null)).StructureLinks));
        Assert.Equal(Role.Attendant.ToString(), await PerfilNaOrganizacaoAsync(tenant, soEmB.Id, s.OrgA));

        // O contraste (concessão indevida): quem já tem A INTEIRA não é "restaurado" nem transformado por ele.
        var antes = await FotografiaCompletaAsync(tenant);
        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgA, s.Alvo.Id, Role.Attendant, default, null, Vinculos((s.U1, null)).StructureLinks)));
        Assert.Equal(antes, await FotografiaCompletaAsync(tenant));
    }

    [Fact]
    public async Task E071_06_01_com_setor_compartilhado_o_restrito_ao_setor_so_altera_quem_ja_esta_inteiro_nele()
    {
        var s = await MontarAsync("b2-e0601f");
        var tenant = s.C.Tenant.TenantId.Value;
        var compartilhado = await s.C.ComoAsync(s.C.ContextoDeSistema, async sp =>
        {
            var admin = sp.GetRequiredService<StructureAdminService>();
            var criado = await admin.CreateDepartmentAsync(s.OrgA, null, "Compartilhado", null);
            await admin.SetCoverageAsync(criado.Id, DepartmentCoverageMode.Selected, new[] { new CoverageTarget(s.OrgA, null), new CoverageTarget(s.OrgB, null) });
            return criado.Id;
        });
        var (_, restrito) = await RestritoAsync(s, new StructureLink(s.OrgA, null, compartilhado)); // restrito ao setor compartilhado, em A
        var noSetor = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant);
        await VincularPeloTenantAsync(s, noSetor.Id, s.OrgA, null, compartilhado);

        // A unidade U1 está fora do que o restrito alcança, qualquer que seja o alvo; e o alvo da organização inteira também.
        var antes = await FotografiaCompletaAsync(tenant);
        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, restrito, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(noSetor.Id, s.OrgA, s.U1, null)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, restrito, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(s.Alvo.Id, s.OrgA, null, compartilhado)));
        Assert.Equal(antes, await FotografiaCompletaAsync(tenant));

        // Dentro: o vínculo do próprio setor para quem já está nele (idempotente), o perfil e a revogação.
        await ComoAsync(s, restrito, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(noSetor.Id, s.OrgA, null, compartilhado));
        await ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgA, noSetor.Id, Role.User));
        await ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().RevokeRoleAsync(s.OrgA, noSetor.Id));
        Assert.Equal(0, await ConcessoesDoUsuarioAsync(tenant, noSetor.Id));
    }

    // ------------------------------------------------------------------ E071-06-01: concorrência (a abrangência anterior é a de AGORA, sob a trava)

    [Fact]
    public async Task E071_06_01_concorrencia_o_alvo_que_estava_dentro_volta_a_organizacao_inteira_antes_da_trava_e_o_restrito_e_negado()
    {
        var s = await MontarAsync("b2-e0601g");
        var tenant = s.C.Tenant.TenantId.Value;
        var (_, restrito) = await RestritoAsync(s, new StructureLink(s.OrgA, s.U1, null));
        await VincularPeloTenantAsync(s, s.Alvo.Id, s.OrgA, s.U1, null); // quando o restrito decide (fora da trava), o alvo está dentro
        var (segurando, liberar) = await SegurarTravaAsync(s);

        var requisicao = ComoAsync(s, restrito, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(s.Alvo.Id, s.OrgA, s.U1, null));
        await AguardarEsperasPorTravaAsync(1);
        await RemoverVinculosDiretoAsync(s, s.Alvo.Id); // outro administrador removeu o último vínculo: o alvo voltou à organização inteira
        var depois = await FotografiaCompletaAsync(tenant);
        liberar.SetResult();
        await segurando;

        await Assert.ThrowsAsync<AccessDeniedException>(() => requisicao);
        Assert.Equal(depois, await FotografiaCompletaAsync(tenant)); // o vínculo removido pelo outro administrador NÃO foi recriado pelo restrito
        Assert.Equal(0, await VinculosDoUsuarioAsync(tenant, s.Alvo.Id));
    }

    [Fact]
    public async Task E071_06_01_concorrencia_a_abrangencia_do_restrito_e_trocada_antes_da_trava_e_o_alvo_deixa_de_caber_nela()
    {
        var s = await MontarAsync("b2-e0601h");
        var tenant = s.C.Tenant.TenantId.Value;
        var (restritoUsuario, restrito) = await RestritoAsync(s, new StructureLink(s.OrgA, s.U1, null));
        await VincularPeloTenantAsync(s, s.Alvo.Id, s.OrgA, s.U1, null);
        var (segurando, liberar) = await SegurarTravaAsync(s);

        var requisicao = ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgA, s.Alvo.Id, Role.User));
        await AguardarEsperasPorTravaAsync(1);
        await RemoverVinculosDiretoAsync(s, restritoUsuario.Id);
        await AdicionarVinculoDiretoAsync(s, restritoUsuario.Id, s.OrgA, s.U2, null); // agora o restrito alcança só U2; o alvo está em U1
        liberar.SetResult();
        await segurando;

        await Assert.ThrowsAsync<AccessDeniedException>(() => requisicao);
        Assert.Equal(Role.Attendant.ToString(), await PerfilNaOrganizacaoAsync(tenant, s.Alvo.Id, s.OrgA));
    }

    [Fact]
    public async Task E071_06_01_concorrencia_unidade_desativada_e_reativada_em_torno_da_operacao_local_o_vinculo_nasce_o_gate_bloqueia_e_a_reativacao_devolve_so_o_vinculado()
    {
        var s = await MontarAsync("b2-e0601i");
        var tenant = s.C.Tenant.TenantId.Value;
        var (_, restrito) = await RestritoAsync(s, new StructureLink(s.OrgA, s.U1, null), new StructureLink(s.OrgA, s.U2, null));
        await VincularPeloTenantAsync(s, s.Alvo.Id, s.OrgA, s.U1, null);
        var (segurando, liberar) = await SegurarTravaAsync(s);

        var requisicao = ComoAsync(s, restrito, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(s.Alvo.Id, s.OrgA, s.U2, null));
        await AguardarEsperasPorTravaAsync(1);
        await MudarSituacaoAsync(s, StructureKind.BusinessUnit, s.U2, false); // o Tenancy não espera pelo Identity
        liberar.SetResult();
        await segurando;
        await requisicao; // a regra atual não proíbe vínculo em estrutura inativa

        Assert.Equal(2, await VinculosDoUsuarioAsync(tenant, s.Alvo.Id));
        Assert.False((await GateAsync(s, s.OrgA, s.U2, null)).IsOperational); // inativa: bloqueada pelo gate
        Assert.True((await GateAsync(s, s.OrgA, s.U1, null)).IsOperational); // a outra segue operacional
        await MudarSituacaoAsync(s, StructureKind.BusinessUnit, s.U2, true);
        Assert.True((await GateAsync(s, s.OrgA, s.U2, null)).IsOperational);
        Assert.Equal(2, await VinculosDoUsuarioAsync(tenant, s.Alvo.Id)); // a reativação devolve só o que estava vinculado: nada foi ampliado
    }

    // ------------------------------------------------------------------ E071-06-03: local x global

    [Fact]
    public async Task E071_06_03_responsavel_so_de_A_altera_o_perfil_de_A_do_alvo_que_tambem_esta_em_B_e_preserva_B_a_situacao_as_vagas_e_a_sessao()
    {
        var s = await MontarAsync("b2-e0603a");
        var tenant = s.C.Tenant.TenantId.Value;
        var (alvo, token) = await AlvoEmAeBAsync(s);
        var (_, responsavel) = await InteiroAsync(s); // administra só A
        var vagas = await VagasAsync(s);
        var perfilB = await PerfilNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB);
        var ajustesB = await AjustesNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB);
        var vinculosB = await VinculosNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB);
        var antes = await OutboxPorOperacaoAsync(tenant);

        await ComoAsync(s, responsavel, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgA, alvo.Id, Role.User, default, new SensitiveAudit("identity.user.role.change.confirmed", "mudanca-de-funcao")));

        Assert.Equal(Role.User.ToString(), await PerfilNaOrganizacaoAsync(tenant, alvo.Id, s.OrgA));
        Assert.Equal(perfilB, await PerfilNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB)); // as concessões e restrições de B ficam como estavam
        Assert.Equal(ajustesB, await AjustesNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB));
        Assert.Equal(vinculosB, await VinculosNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB));
        Assert.Equal("Active", await SituacaoAsync(tenant, alvo.Id)); // situação cadastral global preservada
        Assert.Equal(vagas, await VagasAsync(s)); // licença e vagas preservadas
        var principal = await AutenticarAsync(token); // a sessão existente continua, com o acesso autorizado
        Assert.NotNull(principal);
        Assert.Contains(principal!.Permissions, p => p.OrganizationId == s.OrgB);
        var depois = await OutboxPorOperacaoAsync(tenant);
        Assert.Equal(1, depois.GetValueOrDefault("identity.grant.set") - antes.GetValueOrDefault("identity.grant.set"));
    }

    [Fact]
    public async Task E071_06_03_responsavel_so_de_A_faz_os_ajustes_individuais_de_A_do_alvo_que_tambem_esta_em_B_e_preserva_os_de_B()
    {
        var s = await MontarAsync("b2-e0603b");
        var tenant = s.C.Tenant.TenantId.Value;
        var (alvo, token) = await AlvoEmAeBAsync(s);
        var (_, responsavel) = await InteiroAsync(s);
        var ajustesB = await AjustesNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB);
        Assert.NotEqual(string.Empty, ajustesB);

        await ExecutarLocalAsync("ajuste-restricao", s, responsavel, alvo.Id);
        await ExecutarLocalAsync("ajuste-concessao", s, responsavel, alvo.Id);
        Assert.Equal("QueueRead:Deny,QueueSupervise:Grant", await AjustesNaOrganizacaoAsync(tenant, alvo.Id, s.OrgA));
        await ExecutarLocalAsync("remover-ajuste", s, responsavel, alvo.Id);
        await ExecutarLocalAsync("restaurar-ajustes", s, responsavel, alvo.Id); // só o escopo de A
        Assert.Equal(string.Empty, await AjustesNaOrganizacaoAsync(tenant, alvo.Id, s.OrgA));

        Assert.Equal(ajustesB, await AjustesNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB)); // os de B ficam
        Assert.Equal("Active", await SituacaoAsync(tenant, alvo.Id));
        Assert.NotNull(await AutenticarAsync(token));
    }

    [Fact]
    public async Task E071_06_03_responsavel_so_de_A_revoga_o_acesso_a_A_preserva_B_e_a_sessao_existente_perde_A_e_mantem_B()
    {
        var s = await MontarAsync("b2-e0603c");
        var tenant = s.C.Tenant.TenantId.Value;
        var (alvo, token) = await AlvoEmAeBAsync(s);
        var (_, responsavel) = await InteiroAsync(s);
        var vagas = await VagasAsync(s);
        var perfilB = await PerfilNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB);
        var ajustesB = await AjustesNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB);
        var vinculosB = await VinculosNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB);
        var antes = await AutenticarAsync(token);
        Assert.Contains(antes!.Permissions, p => p.OrganizationId == s.OrgA); // a sessão existente tinha A e B
        Assert.Contains(antes.Permissions, p => p.OrganizationId == s.OrgB);

        await ComoAsync(s, responsavel, sp => sp.GetRequiredService<UserAdminService>().RevokeRoleAsync(s.OrgA, alvo.Id, default, new SensitiveAudit("identity.user.access.revoke.confirmed", "desligamento")));

        Assert.Equal(string.Empty, await PerfilNaOrganizacaoAsync(tenant, alvo.Id, s.OrgA));
        Assert.Equal(string.Empty, await VinculosNaOrganizacaoAsync(tenant, alvo.Id, s.OrgA)); // os órfãos de A saíram junto
        Assert.Equal(perfilB, await PerfilNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB));
        Assert.Equal(ajustesB, await AjustesNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB));
        Assert.Equal(vinculosB, await VinculosNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB));
        Assert.Equal("Active", await SituacaoAsync(tenant, alvo.Id));
        Assert.Equal(vagas, await VagasAsync(s));
        Assert.Equal(1, await EscalarAsync("SELECT count(*) FROM identity.sessions WHERE tenant_id = @t AND user_id = @u AND revoked_at IS NULL", ("t", tenant), ("u", alvo.Id))); // revogação local não derruba sessão

        var depois = await AutenticarAsync(token); // o acesso revogado é bloqueado também na sessão que já existia
        Assert.NotNull(depois);
        Assert.DoesNotContain(depois!.Permissions, p => p.OrganizationId == s.OrgA);
        Assert.Contains(depois.Permissions, p => p.OrganizationId == s.OrgB);
    }

    [Fact]
    public async Task E071_06_03_primeira_associacao_de_usuario_existente_a_outra_organizacao_nao_exige_autoridade_sobre_as_organizacoes_nao_afetadas()
    {
        var s = await MontarAsync("b2-e0603d");
        var tenant = s.C.Tenant.TenantId.Value;
        var orgC = (await banco.CriarOrganizacaoAsync(s.C.Tenant, "Organização C b2-e0603d")).Id;
        var alvo = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant); // está em A e em C; ainda NÃO tem concessão em B
        await ConcederDiretoAsync(s, alvo.Id, orgC, Role.Attendant);
        var token = await EntrarAsync(s, alvo);
        var (_, responsavel) = await AdminDasAsync(s, s.OrgA, s.OrgB); // administra A (por onde enxerga o alvo) e B (o destino), nunca C
        var vagas = await VagasAsync(s);
        Assert.Equal(string.Empty, await PerfilNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB));

        await ComoAsync(s, responsavel, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgB, alvo.Id, Role.User, default, null, Vinculos((s.U3, null)).StructureLinks));

        Assert.Equal(Role.User.ToString(), await PerfilNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB)); // a PRIMEIRA associação a B
        Assert.Equal(s.U3, Assert.Single(await VinculosAsync(s, alvo.Id)).BusinessUnitId);
        Assert.Equal(Role.Attendant.ToString(), await PerfilNaOrganizacaoAsync(tenant, alvo.Id, s.OrgA)); // A e C intactas
        Assert.Equal(Role.Attendant.ToString(), await PerfilNaOrganizacaoAsync(tenant, alvo.Id, orgC));
        Assert.Equal("Active", await SituacaoAsync(tenant, alvo.Id));
        Assert.Equal(vagas, await VagasAsync(s)); // não é ingresso: nenhuma vaga
        var principal = await AutenticarAsync(token);
        Assert.Contains(principal!.Permissions, p => p.OrganizationId == s.OrgB); // a sessão existente passa a ter o acesso concedido
        Assert.Contains(principal.Permissions, p => p.OrganizationId == orgC);

        // O usuário que só existe em C é invisível a quem não administra C (404): a visibilidade do alvo continua sendo exigida.
        var soEmC = await banco.CriarUsuarioAsync(s.C.Tenant, orgC, Role.Attendant);
        await Assert.ThrowsAsync<IdentityResourceNotFoundException>(() => ComoAsync(s, responsavel, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgB, soEmC.Id, Role.User)));
    }

    [Theory]
    [InlineData("atualizar-dados")]
    [InlineData("desativar")]
    [InlineData("redefinir-senha")]
    [InlineData("revogar-sessoes")]
    [InlineData("ajuste-do-tenant")]
    [InlineData("restaurar-todos")]
    public async Task E071_06_03_operacoes_globais_e_de_escopo_do_tenant_exigem_autoridade_sobre_todos_os_contextos_do_alvo_e_nada_e_gravado(string operacao)
    {
        var s = await MontarAsync("b2-e0603e-" + operacao);
        var tenant = s.C.Tenant.TenantId.Value;
        var (alvo, token) = await AlvoEmAeBAsync(s);
        var (_, responsavel) = await InteiroAsync(s); // só A
        var antes = await FotografiaCompletaAsync(tenant);

        var pedido = operacao switch
        {
            "ajuste-do-tenant" => ComoAsync(s, responsavel, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(alvo.Id, null, Permission.QueueRead, OverrideEffect.Deny, default, Confirmacao)),
            "restaurar-todos" => ComoAsync(s, responsavel, sp => sp.GetRequiredService<UserAdminService>().ResetOverridesAsync(alvo.Id, false, null, default, Confirmacao)),
            _ => ExecutarGlobalAsync(operacao, s, responsavel, alvo.Id),
        };
        await Assert.ThrowsAsync<AccessDeniedException>(() => pedido);

        Assert.Equal(antes, await FotografiaCompletaAsync(tenant));
        Assert.NotNull(await AutenticarAsync(token));
        Assert.Equal("Active", await SituacaoAsync(tenant, alvo.Id));
    }

    [Fact]
    public async Task E071_06_03_quem_tem_acesso_de_escopo_do_tenant_nao_e_alcancado_por_operacao_local_de_quem_administra_so_a_organizacao()
    {
        var s = await MontarAsync("b2-e0603f");
        var tenant = s.C.Tenant.TenantId.Value;
        var alvo = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant);
        await ConcederDiretoAsync(s, alvo.Id, null, Role.OrganizationAdmin); // as permissões do tenant também alcançam A
        var (_, responsavel) = await InteiroAsync(s);
        var antes = await FotografiaCompletaAsync(tenant);

        foreach (var operacao in new[] { "perfil-sem-vinculos", "ajuste-restricao", "revogar-acesso", "acrescentar-vinculo" })
        {
            await Assert.ThrowsAsync<AccessDeniedException>(() => ExecutarLocalAsync(operacao, s, responsavel, alvo.Id));
        }

        Assert.Equal(antes, await FotografiaCompletaAsync(tenant));

        // Controle: o administrador do TENANT faz a mesma operação local sobre quem tem acesso de tenant.
        await ExecutarLocalAsync("perfil-sem-vinculos", s, s.Ator, alvo.Id);
    }

    [Fact]
    public async Task E071_06_03_concorrencia_revogacao_local_de_A_e_desativacao_global_sao_serializadas_e_o_resultado_e_o_mesmo_em_qualquer_ordem()
    {
        var s = await MontarAsync("b2-e0603g");
        var tenant = s.C.Tenant.TenantId.Value;
        var (alvo, _) = await AlvoEmAeBAsync(s);
        var (_, responsavel) = await InteiroAsync(s);
        var perfilB = await PerfilNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB);

        var (segurando, liberar) = await SegurarTravaAsync(s);
        var local = ComoAsync(s, responsavel, sp => sp.GetRequiredService<UserAdminService>().RevokeRoleAsync(s.OrgA, alvo.Id));
        var global = ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().DeactivateAsync(alvo.Id));
        await AguardarEsperasPorTravaAsync(2);
        liberar.SetResult();
        await segurando;
        await Task.WhenAll(local, global);

        Assert.Equal("Inactive", await SituacaoAsync(tenant, alvo.Id));
        Assert.Equal(string.Empty, await PerfilNaOrganizacaoAsync(tenant, alvo.Id, s.OrgA));
        Assert.Equal(perfilB, await PerfilNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB));
        Assert.Equal(0, await EscalarAsync("SELECT count(*) FROM identity.sessions WHERE tenant_id = @t AND user_id = @u AND revoked_at IS NULL", ("t", tenant), ("u", alvo.Id))); // a desativação derrubou as sessões
    }

    [Fact]
    public async Task E071_06_03_concorrencia_o_responsavel_de_A_perde_A_antes_da_trava_e_a_operacao_local_e_negada_sem_gravar()
    {
        var s = await MontarAsync("b2-e0603h");
        var tenant = s.C.Tenant.TenantId.Value;
        var (alvo, _) = await AlvoEmAeBAsync(s);
        var (responsavelUsuario, responsavel) = await InteiroAsync(s);
        var (segurando, liberar) = await SegurarTravaAsync(s);

        var requisicao = ComoAsync(s, responsavel, sp => sp.GetRequiredService<UserAdminService>().RevokeRoleAsync(s.OrgA, alvo.Id));
        await AguardarEsperasPorTravaAsync(1);
        await RemoverConcessaoDiretoAsync(s, responsavelUsuario.Id, s.OrgA);
        var depoisDaMudanca = await FotografiaCompletaAsync(tenant);
        liberar.SetResult();
        await segurando;

        await AssertNegadoAsync(requisicao);
        Assert.Equal(depoisDaMudanca, await FotografiaCompletaAsync(tenant));
    }
}
