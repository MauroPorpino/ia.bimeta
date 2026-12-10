using IaBimeta.Audit.Contracts;
using IaBimeta.IntegrationTests.Channels;
using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// 07.1, B2, quarta auditoria: E071-12-01 (P1), contra PostgreSQL real e os serviços oficiais. Nenhum GANHO efetivo de autoridade ultrapassa SIMULTANEAMENTE as permissões efetivas do responsável E a abrangência estrutural dele. O cenário: o alvo tem a
/// permissão por concessão de TENANT, suprimida por um Deny da organização A; o responsável tem a permissão nominalmente no tenant e A inteira, mas é restrito a U1 de B (onde o alvo tem a organização inteira). Remover o Deny (ou revogar o perfil, trocar
/// por concessão, restaurar) é uma operação LOCAL em A com ganho GLOBAL: devolve a permissão ao alvo também em B inteira, que o responsável não alcança.
/// </summary>
public sealed partial class AdministracaoDescentralizadaB2Tests
{
    /// <summary>Responsável com ConversationManage NOMINAL no tenant (perfil de tenant Atendente), administrador de A inteira, RESTRITO por vínculos informados (persistidos pelo serviço oficial; o contexto leva os mesmos).</summary>
    private async Task<(UsuarioCriado Usuario, RequestContext Contexto)> ResponsavelComTenantRestritoAsync(Cena s, params StructureLink[] vinculos)
    {
        var (usuario, contexto) = await ResponsavelDeAsync(s, Role.Attendant, s.OrgA);
        Assert.True(contexto.IsAllowed(PermissaoDoCaso, null)); // a posse nominal existe: o que falta é a abrangência
        foreach (var v in vinculos)
        {
            await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(usuario.Id, v.OrganizationId, v.BusinessUnitId, v.DepartmentId));
        }

        return (usuario, new RequestContext(s.C.Tenant.TenantId, "teste-integracao", new ActorPrincipal(usuario.Id, Guid.NewGuid(), contexto.Principal!.Grants, null, vinculos)));
    }

    private static Task<long> AjustesDoUsuarioAsync(Guid tenant, Guid usuario) =>
        EscalarAsync("SELECT count(*) FROM identity.user_permission_overrides WHERE tenant_id = @t AND user_id = @u", ("t", tenant), ("u", usuario));

    // ------------------------------------------------------------------ cenário principal e caminhos equivalentes: o ganho global por operação local é recusado

    [Theory]
    [MemberData(nameof(OperacoesQueDevolvemAPermissao))]
    public async Task E071_12_01_o_ganho_global_por_operacao_local_exige_a_abrangencia_do_responsavel_e_a_recusa_desfaz_tudo(string operacao)
    {
        var s = await MontarAsync("b2-e1201a-" + operacao);
        var tenant = s.C.Tenant.TenantId.Value;
        var alvo = await AlvoComPermissaoSuprimidaAsync(s); // tenant + A, Deny em A suprimindo o tenant, B inteira por tenant
        var (responsavel, restrito) = await ResponsavelComTenantRestritoAsync(s, new StructureLink(s.OrgB, s.U3, null));
        var token = await EntrarAsync(s, alvo);
        await EntregarAuditoriaAsync(s);
        var antes = await FotografiaCompletaAsync(tenant);
        var ajustesAntes = await AjustesNaOrganizacaoAsync(tenant, alvo.Id, s.OrgA);
        Assert.DoesNotContain(await EfetivasAsync(s, alvo.Id), g => g.Permission == PermissaoDoCaso);

        await Assert.ThrowsAsync<AccessDeniedException>(() => ExecutarEfeitoAsync(operacao, s, restrito, alvo.Id));
        await EntregarAuditoriaAsync(s);

        Assert.Equal(antes, await FotografiaCompletaAsync(tenant)); // rollback integral: perfis, ajustes, vínculos, sessões, outbox
        Assert.Equal(ajustesAntes, await AjustesNaOrganizacaoAsync(tenant, alvo.Id, s.OrgA)); // a restrição segue valendo
        Assert.DoesNotContain(await EfetivasAsync(s, alvo.Id), g => g.Permission == PermissaoDoCaso); // sem restauração da permissão global, em nenhum escopo (nem em U2 de B)
        Assert.NotNull(await AutenticarAsync(token));
        var trilha = await s.C.AuditoriaAsync(operacao == "trocar-por-concessao" ? "identity.permission.override.set" : OperacaoDoEvento(operacao), alvo.Id.ToString()); // a negação é registrada com a operação base (sem o sufixo do efeito)
        Assert.DoesNotContain(trilha, e => e.Outcome == AuditOutcome.Success && e.ActorUserId == responsavel.Id);
        Assert.Contains(trilha, e => e.Outcome == AuditOutcome.Denied && e.ActorUserId == responsavel.Id);
    }

    [Theory]
    [MemberData(nameof(OperacoesQueDevolvemAPermissao))]
    public async Task E071_12_01_controle_positivo_responsavel_com_a_permissao_e_a_abrangencia_do_alvo_faz_a_operacao(string operacao)
    {
        var s = await MontarAsync("b2-e1201b-" + operacao);
        var tenant = s.C.Tenant.TenantId.Value;
        var alvo = await AlvoComPermissaoSuprimidaAsync(s);
        await VincularPeloTenantAsync(s, alvo.Id, s.OrgB, s.U3, null); // a abrangência do alvo em B cabe inteira na do responsável (U1... aqui U3)
        var (_, restrito) = await ResponsavelComTenantRestritoAsync(s, new StructureLink(s.OrgB, s.U3, null));
        var (_, inteiro) = await ResponsavelComTenantRestritoAsync(s); // sem restrição estrutural

        await ExecutarEfeitoAsync(operacao, s, restrito, alvo.Id);
        Assert.True(Tem(await EfetivasAsync(s, alvo.Id), PermissaoDoCaso, null));

        var outro = await AlvoComPermissaoSuprimidaAsync(s); // o irrestrito e autorizado faz sobre quem tem B inteira
        await ExecutarEfeitoAsync(operacao, s, inteiro, outro.Id);
        Assert.True(Tem(await EfetivasAsync(s, outro.Id), PermissaoDoCaso, null));
        await EntregarAuditoriaAsync(s);
        Assert.Contains(await s.C.AuditoriaAsync(OperacaoDoEvento(operacao), alvo.Id.ToString()), e => e.Outcome == AuditOutcome.Success);
        _ = tenant;
    }

    // ------------------------------------------------------------------ as duas dimensões em conjunto, vínculos do alvo, e a administração local preservada

    [Fact]
    public async Task E071_12_01_o_vinculo_do_alvo_em_B_fora_da_abrangencia_do_responsavel_tambem_recusa_e_dentro_permite()
    {
        var s = await MontarAsync("b2-e1201c");
        var tenant = s.C.Tenant.TenantId.Value;
        var u4 = await s.C.CriarUnidadeAsync(s.OrgB, "Filial B2");
        var (_, restrito) = await ResponsavelComTenantRestritoAsync(s, new StructureLink(s.OrgB, s.U3, null));
        var alvoFora = await AlvoComPermissaoSuprimidaAsync(s, comVinculo: false);
        await VincularPeloTenantAsync(s, alvoFora.Id, s.OrgB, s.U3, null);
        await VincularPeloTenantAsync(s, alvoFora.Id, s.OrgB, u4, null); // uma unidade a mais, fora da abrangência

        var antes = await FotografiaCompletaAsync(tenant);
        await Assert.ThrowsAsync<AccessDeniedException>(() => ExecutarEfeitoAsync("remover-restricao", s, restrito, alvoFora.Id));
        Assert.Equal(antes, await FotografiaCompletaAsync(tenant));

        var alvoDentro = await AlvoComPermissaoSuprimidaAsync(s);
        await VincularPeloTenantAsync(s, alvoDentro.Id, s.OrgB, s.U3, null);
        await ExecutarEfeitoAsync("remover-restricao", s, restrito, alvoDentro.Id);
        Assert.True(Tem(await EfetivasAsync(s, alvoDentro.Id), PermissaoDoCaso, null));
    }

    [Fact]
    public async Task E071_12_01_ganho_so_da_organizacao_A_e_outra_restricao_vigente_preservam_a_administracao_local_sem_autoridade_sobre_B()
    {
        var s = await MontarAsync("b2-e1201d");
        var tenant = s.C.Tenant.TenantId.Value;
        var (_, restrito) = await ResponsavelComTenantRestritoAsync(s, new StructureLink(s.OrgB, s.U3, null));

        // (a) Sem concessão de tenant: a remoção só devolve a permissão em A (ganho de organização, onde o responsável tem a organização inteira).
        var soEmA = await AlvoComPermissaoSuprimidaAsync(s, concessaoDeTenant: false);
        await ExecutarEfeitoAsync("remover-restricao", s, restrito, soEmA.Id);
        Assert.True(Tem(await EfetivasAsync(s, soEmA.Id), PermissaoDoCaso, s.OrgA));
        Assert.False(Tem(await EfetivasAsync(s, soEmA.Id), PermissaoDoCaso, null));

        // (b) Com concessão de tenant, mas outro Deny (em B) segue suprimindo a concessão de tenant: nenhum ganho global; só A volta, e B inteira do alvo não impede operar em A.
        var comOutra = await AlvoComPermissaoSuprimidaAsync(s, tambemEmB: true);
        await ExecutarEfeitoAsync("remover-restricao", s, restrito, comOutra.Id);
        var efetivas = await EfetivasAsync(s, comOutra.Id);
        Assert.True(Tem(efetivas, PermissaoDoCaso, s.OrgA));
        Assert.False(Tem(efetivas, PermissaoDoCaso, null));
        Assert.False(Tem(efetivas, PermissaoDoCaso, s.OrgB));
        Assert.Equal("ConversationManage:Deny", await AjustesNaOrganizacaoAsync(tenant, comOutra.Id, s.OrgB));
    }

    [Fact]
    public async Task E071_12_01_operacao_local_sem_ganho_nao_exige_o_alcance_global_e_a_primeira_associacao_legitima_continua()
    {
        var s = await MontarAsync("b2-e1201e");
        var tenant = s.C.Tenant.TenantId.Value;
        var (_, restrito) = await ResponsavelComTenantRestritoAsync(s, new StructureLink(s.OrgB, s.U3, null));
        var alvo = await AlvoComPermissaoSuprimidaAsync(s, concessaoDeTenant: false);

        // Restringir mais (Deny de outra permissão em A) não é ganho: segue permitido, sem alcance sobre B.
        await ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(alvo.Id, s.OrgA, Permission.QueueRead, OverrideEffect.Deny, default, Confirmacao));
        Assert.Equal("ConversationManage:Deny,QueueRead:Deny", await AjustesNaOrganizacaoAsync(tenant, alvo.Id, s.OrgA));

        // Primeira associação legítima de um usuário que só existia em A: a concessão em A, sem nova licença.
        var existente = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgB, Role.Attendant);
        var vagasAntes = await VagasAsync(s);
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgA, existente.Id, Role.User));
        Assert.Equal(vagasAntes, await VagasAsync(s));
        Assert.Equal("User", await PerfilNaOrganizacaoAsync(tenant, existente.Id, s.OrgA));
    }
}
