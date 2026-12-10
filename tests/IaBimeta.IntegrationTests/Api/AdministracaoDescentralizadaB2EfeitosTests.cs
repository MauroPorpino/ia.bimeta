using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.Identity.Infrastructure;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Application;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// 07.1, B2, reauditoria: E071-08-02 (P1), contra PostgreSQL real e os serviços oficiais. Toda alteração administrativa considera os EFEITOS EFETIVOS (permissões anteriores x resultantes, por escopo), não só o tipo, a rota e a organização.
/// O cenário: o alvo tem a permissão por concessão de TENANT, mas uma restrição de ORGANIZAÇÃO a suprime (o cálculo oficial descarta a concessão de tenant inteira). Remover a restrição, revogar o perfil que a carregava, trocá-la por concessão ou restaurar o
/// padrão RESTAURAM a permissão no escopo do tenant: quem só a tem numa organização não pode causar isso. A recusa desfaz tudo (fotografia SQL igual) e não deixa evento de sucesso.
/// </summary>
public sealed partial class AdministracaoDescentralizadaB2Tests
{
    private const Permission PermissaoDoCaso = Permission.ConversationManage;

    public static TheoryData<string> OperacoesQueDevolvemAPermissao => new() { "remover-restricao", "revogar-perfil", "trocar-por-concessao", "restaurar-escopo", "restaurar-todos" };

    private static Task ExecutarEfeitoAsync(string operacao, Cena s, RequestContext contexto, Guid alvo) => operacao switch
    {
        "remover-restricao" => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().RemoveOverrideAsync(alvo, s.OrgA, PermissaoDoCaso, default, Confirmacao)),
        "revogar-perfil" => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().RevokeRoleAsync(s.OrgA, alvo)),
        "trocar-por-concessao" => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(alvo, s.OrgA, PermissaoDoCaso, OverrideEffect.Grant, default, Confirmacao)),
        "restaurar-escopo" => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().ResetOverridesAsync(alvo, true, s.OrgA, default, Confirmacao)),
        "restaurar-todos" => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().ResetOverridesAsync(alvo, false, null, default, Confirmacao)),
        _ => throw new ArgumentException(operacao),
    };

    private static string OperacaoDoEvento(string operacao) => operacao switch
    {
        "remover-restricao" => "identity.permission.override.remove",
        "revogar-perfil" => "identity.grant.revoke",
        "trocar-por-concessao" => "identity.permission.override.set.grant",
        "restaurar-escopo" or "restaurar-todos" => "identity.permission.override.reset",
        _ => throw new ArgumentException(operacao),
    };

    /// <summary>
    /// Alvo com perfil de Atendente na organização A (e em B, se pedido), restrição de ConversationManage nelas (posta pelo administrador do tenant, ANTES da concessão de tenant: a escrita recusa a combinação inversa) e DEPOIS a concessão de Atendente do TENANT
    /// (a que a plataforma ou o provisionamento dão). O resultado oficial: ConversationManage suprimida em todos os escopos.
    /// </summary>
    private async Task<UsuarioCriado> AlvoComPermissaoSuprimidaAsync(Cena s, bool tambemEmB = false, bool comVinculo = false, bool concessaoDeTenant = true)
    {
        var alvo = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant);
        if (tambemEmB)
        {
            await ConcederDiretoAsync(s, alvo.Id, s.OrgB, Role.Attendant);
        }

        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(alvo.Id, s.OrgA, PermissaoDoCaso, OverrideEffect.Deny, default, Confirmacao));
        if (tambemEmB)
        {
            await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(alvo.Id, s.OrgB, PermissaoDoCaso, OverrideEffect.Deny, default, Confirmacao));
        }

        if (concessaoDeTenant)
        {
            await ConcederDiretoAsync(s, alvo.Id, null, Role.Attendant);
        }

        if (comVinculo)
        {
            await VincularPeloTenantAsync(s, alvo.Id, s.OrgA, s.U1, null);
        }

        return alvo;
    }

    /// <summary>
    /// Responsável de organização(ões) inteira(s) (administrador delas) que TAMBÉM pode administrar permissões no tenant (ajuste de tenant), com o perfil de tenant dado: Gestor (sem ConversationManage no tenant) ou Atendente (com). Cobre as permissões de tenant do alvo
    /// (as de leitura), e é sem ConversationManage no tenant quando o perfil é o Gestor: o "responsável local sem a permissão global".
    /// </summary>
    private async Task<(UsuarioCriado Usuario, RequestContext Contexto)> ResponsavelDeAsync(Cena s, Role perfilDeTenant, params Guid[] organizacoes)
    {
        var usuario = await banco.CriarUsuarioAsync(s.C.Tenant, organizacoes[0], Role.OrganizationAdmin);
        foreach (var extra in organizacoes.Skip(1))
        {
            await ConcederDiretoAsync(s, usuario.Id, extra, Role.OrganizationAdmin);
        }

        await ConcederDiretoAsync(s, usuario.Id, null, perfilDeTenant);
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(usuario.Id, null, Permission.UserPermissionManage, OverrideEffect.Grant, default, Confirmacao));
        return (usuario, await ContextoEfetivoAsync(s, usuario.Id));
    }

    private async Task<IReadOnlyList<PermissionGrant>> EfetivasAsync(Cena s, Guid usuario) => (await ContextoEfetivoAsync(s, usuario)).Principal!.Grants;

    private static bool Tem(IEnumerable<PermissionGrant> grants, Permission permissao, Guid? organizacao) => grants.Any(g => g.Permission == permissao && g.OrganizationId == organizacao);

    // ------------------------------------------------------------------ o cenário base: a restrição de organização suprime a concessão de tenant

    [Fact]
    public async Task E071_08_02_o_cenario_base_o_calculo_oficial_suprime_a_permissao_de_tenant_pela_restricao_de_organizacao_e_o_responsavel_local_nao_a_tem()
    {
        var s = await MontarAsync("b2-e0802base");
        var alvo = await AlvoComPermissaoSuprimidaAsync(s);
        var (_, local) = await ResponsavelDeAsync(s, Role.Manager, s.OrgA);

        var efetivas = await EfetivasAsync(s, alvo.Id);
        Assert.DoesNotContain(efetivas, g => g.Permission == PermissaoDoCaso); // suprimida em todos os escopos
        Assert.True(Tem(efetivas, Permission.ConversationRead, null)); // o resto da concessão de tenant vale

        Assert.True(local.IsAllowed(PermissaoDoCaso, s.OrgA)); // o responsável a tem em A...
        Assert.False(local.IsAllowed(PermissaoDoCaso, null)); // ...mas não a tem no tenant
        Assert.True(local.IsAllowed(Permission.UserPermissionManage, s.OrgA));
    }

    // ------------------------------------------------------------------ FASE 2 e 4: o responsável local não restaura a permissão global, por nenhum caminho

    [Theory]
    [MemberData(nameof(OperacoesQueDevolvemAPermissao))]
    public async Task E071_08_02_o_responsavel_local_sem_a_permissao_global_nao_a_restaura_e_nada_e_gravado(string operacao)
    {
        var s = await MontarAsync("b2-e0802a-" + operacao);
        var tenant = s.C.Tenant.TenantId.Value;
        var alvo = await AlvoComPermissaoSuprimidaAsync(s, comVinculo: true);
        var (_, local) = await ResponsavelDeAsync(s, Role.Manager, s.OrgA);
        var token = await EntrarAsync(s, alvo);
        var antes = await FotografiaCompletaAsync(tenant);
        var eventosAntes = await OutboxPorOperacaoAsync(tenant);

        await Assert.ThrowsAsync<AccessDeniedException>(() => ExecutarEfeitoAsync(operacao, s, local, alvo.Id));

        Assert.Equal(antes, await FotografiaCompletaAsync(tenant)); // perfis, ajustes, vínculos, sessões, tokens e eventos: tudo igual
        Assert.Equal(eventosAntes.GetValueOrDefault(OperacaoDoEvento(operacao)), (await OutboxPorOperacaoAsync(tenant)).GetValueOrDefault(OperacaoDoEvento(operacao))); // nenhum evento de sucesso
        Assert.DoesNotContain(await EfetivasAsync(s, alvo.Id), g => g.Permission == PermissaoDoCaso); // a permissão global segue suprimida
        Assert.Equal("ConversationManage:Deny", await AjustesNaOrganizacaoAsync(tenant, alvo.Id, s.OrgA));
        Assert.Equal(Role.Attendant.ToString(), await PerfilNaOrganizacaoAsync(tenant, alvo.Id, s.OrgA));
        Assert.NotEqual(string.Empty, await VinculosNaOrganizacaoAsync(tenant, alvo.Id, s.OrgA)); // o vínculo de unidade do alvo foi preservado
        Assert.NotNull(await AutenticarAsync(token));
        await ConferirNegacaoAuditadaAsync(s, OperacaoDaNegacao(operacao), alvo.Id, local.Principal!.UserId);
    }

    [Theory]
    [MemberData(nameof(OperacoesQueDevolvemAPermissao))]
    public async Task E071_08_02_controle_positivo_o_administrador_do_tenant_faz_a_mesma_operacao_e_a_permissao_volta(string operacao)
    {
        var s = await MontarAsync("b2-e0802b-" + operacao);
        var tenant = s.C.Tenant.TenantId.Value;
        var alvo = await AlvoComPermissaoSuprimidaAsync(s);
        var eventosAntes = await OutboxPorOperacaoAsync(tenant);

        await ExecutarEfeitoAsync(operacao, s, s.Ator, alvo.Id);

        Assert.True(Tem(await EfetivasAsync(s, alvo.Id), PermissaoDoCaso, null)); // restaurada no escopo do tenant, por quem a tem no tenant
        Assert.Equal(1, (await OutboxPorOperacaoAsync(tenant)).GetValueOrDefault(OperacaoDoEvento(operacao)) - eventosAntes.GetValueOrDefault(OperacaoDoEvento(operacao)));
    }

    [Theory]
    [MemberData(nameof(OperacoesQueDevolvemAPermissao))]
    public async Task E071_08_02_controle_positivo_o_responsavel_local_que_TEM_a_permissao_global_tambem_faz_a_operacao(string operacao)
    {
        var s = await MontarAsync("b2-e0802c-" + operacao);
        var tenant = s.C.Tenant.TenantId.Value;
        var alvo = await AlvoComPermissaoSuprimidaAsync(s);
        var (_, comGlobal) = await ResponsavelDeAsync(s, Role.Attendant, s.OrgA); // o Atendente de tenant tem ConversationManage no tenant
        Assert.True(comGlobal.IsAllowed(PermissaoDoCaso, null));
        var eventosAntes = await OutboxPorOperacaoAsync(tenant);

        await ExecutarEfeitoAsync(operacao, s, comGlobal, alvo.Id);

        Assert.True(Tem(await EfetivasAsync(s, alvo.Id), PermissaoDoCaso, null));
        Assert.Equal(1, (await OutboxPorOperacaoAsync(tenant)).GetValueOrDefault(OperacaoDoEvento(operacao)) - eventosAntes.GetValueOrDefault(OperacaoDoEvento(operacao)));
        await EntregarAuditoriaAsync(s); // o evento de sucesso sai pela outbox e é entregue à trilha
    }

    // ------------------------------------------------------------------ várias restrições, tenant e organização combinados, concessões explícitas

    [Fact]
    public async Task E071_08_02_com_restricoes_da_mesma_permissao_em_duas_organizacoes_so_a_ultima_remocao_tem_efeito_global_e_so_ela_e_recusada()
    {
        var s = await MontarAsync("b2-e0802d");
        var tenant = s.C.Tenant.TenantId.Value;
        var alvo = await AlvoComPermissaoSuprimidaAsync(s, tambemEmB: true);
        var (_, local) = await ResponsavelDeAsync(s, Role.Manager, s.OrgA, s.OrgB);

        // A primeira remoção não restaura nada no tenant (a restrição de B ainda suprime a concessão de tenant): é uma alteração local legítima.
        await ComoAsync(s, local, sp => sp.GetRequiredService<UserAdminService>().RemoveOverrideAsync(alvo.Id, s.OrgA, PermissaoDoCaso, default, Confirmacao));
        var efetivas = await EfetivasAsync(s, alvo.Id);
        Assert.True(Tem(efetivas, PermissaoDoCaso, s.OrgA)); // em A ela voltou, pelo perfil da própria organização (que o responsável tem em A)
        Assert.False(Tem(efetivas, PermissaoDoCaso, null)); // no tenant continua suprimida

        // A segunda remoção restauraria a concessão de TENANT: o responsável só a tem em A e em B, não no tenant (e não vale enumerar as organizações existentes).
        var antes = await FotografiaCompletaAsync(tenant);
        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, local, sp => sp.GetRequiredService<UserAdminService>().RemoveOverrideAsync(alvo.Id, s.OrgB, PermissaoDoCaso, default, Confirmacao)));
        Assert.Equal(antes, await FotografiaCompletaAsync(tenant));
        Assert.Equal("ConversationManage:Deny", await AjustesNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB));

        // O administrador do tenant conclui.
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().RemoveOverrideAsync(alvo.Id, s.OrgB, PermissaoDoCaso, default, Confirmacao));
        Assert.True(Tem(await EfetivasAsync(s, alvo.Id), PermissaoDoCaso, null));
    }

    [Fact]
    public async Task E071_08_02_restricao_de_tenant_e_de_organizacao_combinadas_remover_a_de_organizacao_nao_devolve_o_tenant_e_e_permitido()
    {
        var s = await MontarAsync("b2-e0802e");
        var tenant = s.C.Tenant.TenantId.Value;
        var alvo = await AlvoComPermissaoSuprimidaAsync(s);
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(alvo.Id, null, PermissaoDoCaso, OverrideEffect.Deny, default, Confirmacao)); // restrição de TENANT também
        var (_, local) = await ResponsavelDeAsync(s, Role.Manager, s.OrgA);

        // A restrição de tenant segue suprimindo a permissão em todo escopo: remover a da organização não restaura a de tenant; devolve só o que o responsável tem em A? Não: a de tenant ainda retira de A também.
        await ComoAsync(s, local, sp => sp.GetRequiredService<UserAdminService>().RemoveOverrideAsync(alvo.Id, s.OrgA, PermissaoDoCaso, default, Confirmacao));
        Assert.DoesNotContain(await EfetivasAsync(s, alvo.Id), g => g.Permission == PermissaoDoCaso);
        Assert.Equal(string.Empty, await AjustesNaOrganizacaoAsync(tenant, alvo.Id, s.OrgA));

        // Remover a de TENANT é global e exige a autoridade do tenant: o responsável local é recusado; o administrador do tenant faz.
        var antes = await FotografiaCompletaAsync(tenant);
        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, local, sp => sp.GetRequiredService<UserAdminService>().RemoveOverrideAsync(alvo.Id, null, PermissaoDoCaso, default, Confirmacao)));
        Assert.Equal(antes, await FotografiaCompletaAsync(tenant));
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().RemoveOverrideAsync(alvo.Id, null, PermissaoDoCaso, default, Confirmacao));
        Assert.True(Tem(await EfetivasAsync(s, alvo.Id), PermissaoDoCaso, null));
    }

    [Fact]
    public async Task E071_08_02_concessao_explicita_de_tenant_tambem_e_restaurada_so_por_quem_a_tem_no_tenant()
    {
        var s = await MontarAsync("b2-e0802f");
        var tenant = s.C.Tenant.TenantId.Value;
        var alvo = await AlvoComPermissaoSuprimidaAsync(s, concessaoDeTenant: false);
        await ConcederDiretoAsync(s, alvo.Id, null, Role.User); // o perfil de tenant NÃO inclui ConversationManage...
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(alvo.Id, null, PermissaoDoCaso, OverrideEffect.Grant, default, Confirmacao)); // ...a concessão individual, no tenant, é explícita
        Assert.DoesNotContain(await EfetivasAsync(s, alvo.Id), g => g.Permission == PermissaoDoCaso); // suprimida pela restrição de organização
        var (_, local) = await ResponsavelDeAsync(s, Role.Manager, s.OrgA);
        var antes = await FotografiaCompletaAsync(tenant);

        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, local, sp => sp.GetRequiredService<UserAdminService>().RemoveOverrideAsync(alvo.Id, s.OrgA, PermissaoDoCaso, default, Confirmacao)));

        Assert.Equal(antes, await FotografiaCompletaAsync(tenant));
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().RemoveOverrideAsync(alvo.Id, s.OrgA, PermissaoDoCaso, default, Confirmacao));
        Assert.True(Tem(await EfetivasAsync(s, alvo.Id), PermissaoDoCaso, null));
    }

    // ------------------------------------------------------------------ administração local legítima (sem efeito externo) segue permitida

    [Fact]
    public async Task E071_08_02_administracao_local_legitima_A_remove_a_restricao_de_A_do_alvo_sem_concessao_de_tenant_e_preserva_B()
    {
        var s = await MontarAsync("b2-e0802g");
        var tenant = s.C.Tenant.TenantId.Value;
        var alvo = await AlvoComPermissaoSuprimidaAsync(s, tambemEmB: true, concessaoDeTenant: false); // não há concessão de tenant a restaurar
        var (_, soA) = await InteiroAsync(s); // administra só A, sem nenhuma permissão de tenant... e o alvo não tem nada de tenant
        var perfilB = await PerfilNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB);
        var ajustesB = await AjustesNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB);

        await ComoAsync(s, soA, sp => sp.GetRequiredService<UserAdminService>().RemoveOverrideAsync(alvo.Id, s.OrgA, PermissaoDoCaso, default, Confirmacao));

        Assert.Equal(string.Empty, await AjustesNaOrganizacaoAsync(tenant, alvo.Id, s.OrgA));
        Assert.Equal(perfilB, await PerfilNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB)); // B preservada
        Assert.Equal(ajustesB, await AjustesNaOrganizacaoAsync(tenant, alvo.Id, s.OrgB));
        var efetivas = await EfetivasAsync(s, alvo.Id);
        Assert.True(Tem(efetivas, PermissaoDoCaso, s.OrgA));
        Assert.False(Tem(efetivas, PermissaoDoCaso, s.OrgB));
        Assert.False(Tem(efetivas, PermissaoDoCaso, null));
    }

    [Fact]
    public async Task E071_08_02_a_troca_de_perfil_local_sem_efeito_externo_segue_permitida_e_preserva_a_restricao()
    {
        var s = await MontarAsync("b2-e0802h");
        var tenant = s.C.Tenant.TenantId.Value;
        var alvo = await AlvoComPermissaoSuprimidaAsync(s);
        var (_, local) = await ResponsavelDeAsync(s, Role.Manager, s.OrgA);

        await ComoAsync(s, local, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgA, alvo.Id, Role.User)); // perde permissões; nada é ganho

        Assert.Equal(Role.User.ToString(), await PerfilNaOrganizacaoAsync(tenant, alvo.Id, s.OrgA));
        Assert.Equal("ConversationManage:Deny", await AjustesNaOrganizacaoAsync(tenant, alvo.Id, s.OrgA)); // a troca de perfil preserva os ajustes
        Assert.DoesNotContain(await EfetivasAsync(s, alvo.Id), g => g.Permission == PermissaoDoCaso);
    }

    // ------------------------------------------------------------------ organização futura: a cobertura é do TENANT, não a enumeração das organizações existentes

    [Fact]
    public async Task E071_08_02_cobertura_de_tenant_vale_para_organizacao_futura_e_a_de_todas_as_existentes_nao_basta()
    {
        var s = await MontarAsync("b2-e0802i");
        var tenant = s.C.Tenant.TenantId.Value;
        var alvo = await AlvoComPermissaoSuprimidaAsync(s);
        var (_, todasAsExistentes) = await ResponsavelDeAsync(s, Role.Manager, s.OrgA, s.OrgB); // tem ConversationManage em A e em B (as duas organizações que existem), não no tenant
        Assert.True(todasAsExistentes.IsAllowed(PermissaoDoCaso, s.OrgA) && todasAsExistentes.IsAllowed(PermissaoDoCaso, s.OrgB));
        var antes = await FotografiaCompletaAsync(tenant);

        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, todasAsExistentes, sp => sp.GetRequiredService<UserAdminService>().RemoveOverrideAsync(alvo.Id, s.OrgA, PermissaoDoCaso, default, Confirmacao)));
        Assert.Equal(antes, await FotografiaCompletaAsync(tenant)); // enumerar as organizações existentes NÃO substitui a cobertura do tenant
        await ConferirNegacaoAuditadaAsync(s, "identity.permission.override.remove", alvo.Id, todasAsExistentes.Principal!.UserId);

        var (_, comTenant) = await ResponsavelDeAsync(s, Role.Attendant, s.OrgA);
        await ComoAsync(s, comTenant, sp => sp.GetRequiredService<UserAdminService>().RemoveOverrideAsync(alvo.Id, s.OrgA, PermissaoDoCaso, default, Confirmacao));

        var futura = (await banco.CriarOrganizacaoAsync(s.C.Tenant, "Organização futura b2-e0802i")).Id; // criada DEPOIS
        var contextoDoAlvo = await ContextoEfetivoAsync(s, alvo.Id);
        Assert.True(contextoDoAlvo.IsAllowed(PermissaoDoCaso, futura)); // a concessão de tenant restaurada cobre a organização futura
        Assert.True(comTenant.IsAllowed(PermissaoDoCaso, futura)); // e o responsável que a restaurou a tinha no mesmo escopo
    }

    // ------------------------------------------------------------------ sequências, autopromoção, primeira concessão

    [Fact]
    public async Task E071_08_02_sequencia_de_operacoes_do_responsavel_local_nunca_chega_a_restaurar_a_permissao_global()
    {
        var s = await MontarAsync("b2-e0802j");
        var tenant = s.C.Tenant.TenantId.Value;
        var alvo = await AlvoComPermissaoSuprimidaAsync(s);
        var (_, local) = await ResponsavelDeAsync(s, Role.Manager, s.OrgA);

        // A sequência: trocar o perfil (permitido), pôr outra restrição (permitido), depois tentar cada caminho que devolveria a de tenant.
        await ComoAsync(s, local, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgA, alvo.Id, Role.Attendant));
        await ComoAsync(s, local, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(alvo.Id, s.OrgA, Permission.QueueSupervise, OverrideEffect.Deny, default, Confirmacao));
        var antes = await FotografiaCompletaAsync(tenant);
        foreach (var operacao in OperacoesQueDevolvemAPermissao)
        {
            await Assert.ThrowsAsync<AccessDeniedException>(() => ExecutarEfeitoAsync(operacao, s, local, alvo.Id));
            Assert.Equal(antes, await FotografiaCompletaAsync(tenant));
        }

        Assert.DoesNotContain(await EfetivasAsync(s, alvo.Id), g => g.Permission == PermissaoDoCaso);
    }

    [Fact]
    public async Task E071_08_02_ninguem_remove_a_propria_restricao_nem_a_de_organizacao_e_nada_e_gravado()
    {
        var s = await MontarAsync("b2-e0802k");
        var tenant = s.C.Tenant.TenantId.Value;
        var (usuario, contexto) = await ResponsavelDeAsync(s, Role.Manager, s.OrgA);
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(usuario.Id, s.OrgA, Permission.ChannelManage, OverrideEffect.Deny, default, Confirmacao));
        contexto = await ContextoEfetivoAsync(s, usuario.Id);
        var antes = await FotografiaCompletaAsync(tenant);

        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().RemoveOverrideAsync(usuario.Id, s.OrgA, Permission.ChannelManage, default, Confirmacao)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().ResetOverridesAsync(usuario.Id, true, s.OrgA, default, Confirmacao)));

        Assert.Equal(antes, await FotografiaCompletaAsync(tenant));
    }

    [Fact]
    public async Task E071_08_02_primeira_associacao_do_alvo_em_outra_organizacao_nao_consome_vaga_e_o_ganho_em_A_cabe_no_responsavel()
    {
        var s = await MontarAsync("b2-e0802l");
        var tenant = s.C.Tenant.TenantId.Value;
        var (_, deAeB) = await AdminDasAsync(s, s.OrgA, s.OrgB); // administra A e B (o alvo só em B, invisível a quem só administra A)
        var alvo = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgB, Role.Attendant); // só em B
        var vagas = await VagasAsync(s);

        await ComoAsync(s, deAeB, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgA, alvo.Id, Role.Attendant)); // primeira concessão em A: o ganho é (perm, A) e o responsável o cobre

        Assert.Equal(Role.Attendant.ToString(), await PerfilNaOrganizacaoAsync(tenant, alvo.Id, s.OrgA));
        Assert.Equal(vagas, await VagasAsync(s));
    }

    [Fact]
    public async Task E071_08_02_ultimo_administrador_continua_protegido_pela_conferencia_do_estado_resultante()
    {
        var s = await MontarAsync("b2-e0802m");
        var tenant = s.C.Tenant.TenantId.Value;
        var unico = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant);
        await ConcederDiretoAsync(s, unico.Id, null, Role.OrganizationAdmin); // um administrador de tenant utilizável (o gestor externo é federado e não conta)
        var outro = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant);
        await ConcederDiretoAsync(s, outro.Id, null, Role.OrganizationAdmin); // outro
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(unico.Id, null, Permission.UserManage, OverrideEffect.Deny, default, Confirmacao)); // o primeiro deixa de ser utilizável; o outro continua: permitido
        var antes = await FotografiaCompletaAsync(tenant);

        await Assert.ThrowsAsync<LastAdministratorException>(() => ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(outro.Id, null, Permission.UserStatusManage, OverrideEffect.Deny, default, Confirmacao)));

        Assert.Equal(antes, await FotografiaCompletaAsync(tenant));
    }

    // ------------------------------------------------------------------ concorrência: a autoridade é a de AGORA, sob a trava, e a espera é a da OPERAÇÃO (P3)

    /// <summary>Roda a ação numa conexão FIXA do Identity (aberta antes) e devolve o <c>pid</c> do backend do PostgreSQL que a atende: a espera por trava dessa operação é identificada por esse pid, nunca por "alguma espera no banco".</summary>
    private static async Task<(Task Requisicao, int Pid)> IniciarComConexaoFixaAsync(Cena s, RequestContext contexto, Func<IServiceProvider, Task> acao)
    {
        var pid = new TaskCompletionSource<int>(TaskCreationOptions.RunContinuationsAsynchronously);
        var requisicao = ComoAsync(s, contexto, async sp =>
        {
            var db = sp.GetRequiredService<IdentityDbContext>();
            await db.Database.OpenConnectionAsync();
            pid.SetResult(await db.Database.SqlQueryRaw<int>("SELECT pg_backend_pid() AS \"Value\"").SingleAsync());
            await acao(sp);
        });
        return (requisicao, await pid.Task);
    }

    /// <summary>Espera até o limite que o backend <paramref name="pid"/> esteja em ESPERA (não concedida) pela trava consultiva de admissão do tenant. Só a espera desse backend conta.</summary>
    private async Task<bool> AguardarEsperaDoBackendAsync(Cena s, int pid, TimeSpan limite)
    {
        await using var conexao = new NpgsqlConnection(banco.ConnectionString);
        await conexao.OpenAsync();
        var fim = DateTime.UtcNow + limite;
        while (DateTime.UtcNow < fim)
        {
            await using var comando = new NpgsqlCommand(
                "SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND NOT granted AND pid = @p AND database = (SELECT oid FROM pg_database WHERE datname = current_database()) AND ((classid::bigint << 32) | objid::bigint) = hashtextextended(@k, 0)", conexao);
            comando.Parameters.AddWithValue("p", pid);
            comando.Parameters.AddWithValue("k", UserAdmissionLock.KeyFor(s.C.Tenant.TenantId));
            if ((long)(await comando.ExecuteScalarAsync())! >= 1)
            {
                return true;
            }

            await Task.Delay(25);
        }

        return false;
    }

    [Fact]
    public async Task E071_08_02_concorrencia_a_permissao_global_do_responsavel_e_retirada_enquanto_espera_a_trava_e_a_restauracao_e_recusada()
    {
        var s = await MontarAsync("b2-e0802n");
        var tenant = s.C.Tenant.TenantId.Value;
        var alvo = await AlvoComPermissaoSuprimidaAsync(s);
        var (usuario, _) = await ResponsavelDeAsync(s, Role.Manager, s.OrgA);
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(usuario.Id, null, PermissaoDoCaso, OverrideEffect.Grant, default, Confirmacao)); // ConversationManage no TENANT, por concessão individual
        var contextoComAGlobal = await ContextoEfetivoAsync(s, usuario.Id); // o que a requisição leva: ainda com a permissão global
        Assert.True(contextoComAGlobal.IsAllowed(PermissaoDoCaso, null));
        var (segurando, liberar) = await SegurarTravaAsync(s);

        var (requisicao, pid) = await IniciarComConexaoFixaAsync(s, contextoComAGlobal, sp => sp.GetRequiredService<UserAdminService>().RemoveOverrideAsync(alvo.Id, s.OrgA, PermissaoDoCaso, default, Confirmacao));
        Assert.True(await AguardarEsperaDoBackendAsync(s, pid, TimeSpan.FromSeconds(30)), "a requisição (pelo pid do backend dela) não chegou à espera pela trava de admissão");
        await ComoAsync(s, s.C.ContextoDeSistema, async sp => // outro administrador retira, no banco, a concessão de tenant do responsável
        {
            var store = sp.GetRequiredService<IUserAdminStore>();
            await store.RemoveOverrideAsync((await store.FindOverrideAsync(usuario.Id, null, PermissaoDoCaso, default))!, default);
            return 0;
        });
        var depois = await FotografiaCompletaAsync(tenant);
        liberar.SetResult();
        await segurando;

        await Assert.ThrowsAsync<AccessDeniedException>(() => requisicao); // a autoridade relida sob a trava já não cobre o que o alvo ganharia
        await ConferirNegacaoAuditadaAsync(s, "identity.permission.override.remove", alvo.Id, usuario.Id);
        Assert.Equal(depois, await FotografiaCompletaAsync(tenant));
        Assert.DoesNotContain(await EfetivasAsync(s, alvo.Id), g => g.Permission == PermissaoDoCaso);
    }

    [Fact]
    public async Task P3_a_espera_de_outra_conexao_nao_satisfaz_a_barreira_por_pid_e_a_barreira_antiga_se_satisfazia()
    {
        var s = await MontarAsync("b2-p3");
        var (segurando, liberar) = await SegurarTravaAsync(s);

        // A operação A espera a trava (pid dela). Uma conexão qualquer B, que NÃO espera, tem outro pid.
        var (requisicao, pidDaOperacao) = await IniciarComConexaoFixaAsync(s, s.Ator, sp => sp.GetRequiredService<IUserAdminStore>().RunExclusiveAsync(ct => Task.FromResult(true), default));
        Assert.True(await AguardarEsperaDoBackendAsync(s, pidDaOperacao, TimeSpan.FromSeconds(30)));

        await using var outra = new NpgsqlConnection(banco.ConnectionString);
        await outra.OpenAsync();
        await using var cmdPid = new NpgsqlCommand("SELECT pg_backend_pid()", outra);
        var pidDeOutraConexao = Convert.ToInt32(await cmdPid.ExecuteScalarAsync());
        Assert.NotEqual(pidDaOperacao, pidDeOutraConexao);

        // A barreira por pid NÃO é satisfeita pela espera de outra conexão (a da operação, que existe, é de OUTRO pid)...
        Assert.False(await AguardarEsperaDoBackendAsync(s, pidDeOutraConexao, TimeSpan.FromMilliseconds(500)));
        // ...enquanto a barreira antiga (qualquer espera por trava consultiva no banco) seria satisfeita por ela: não distingue de quem é a espera.
        await AguardarEsperasPorContagemGlobalAsync(1); // o único uso do predicado antigo: contraste explícito
        Assert.Empty(await BarreirasDeConcorrencia.EsperasBloqueadasPorAsync(pidDeOutraConexao)); // e a barreira nova (por backend bloqueador) não vê espera alguma bloqueada por essa outra conexão
        Assert.Contains(pidDaOperacao, await BarreirasDeConcorrencia.EsperasBloqueadasPorAsync(_pidQueSegura)); // mas vê a da operação, bloqueada pelo backend que segura a trava

        liberar.SetResult();
        await segurando;
        await requisicao;
    }
}
