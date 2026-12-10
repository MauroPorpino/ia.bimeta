using IaBimeta.Audit.Contracts;
using IaBimeta.IntegrationTests.Channels;
using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// 07.1, B2, terceira auditoria: E071-10-01 (P1), contra PostgreSQL real e os serviços reais. A concessão de TENANT alcança TODAS as organizações: uma operação administrativa GLOBAL sobre quem tem essa concessão exige que quem opera
/// (restrito por vínculos em alguma organização) alcance TODO o acesso do alvo ali, ainda que o alvo não tenha concessão organizacional explícita naquela organização. A decisão não depende de como as concessões foram cadastradas.
/// </summary>
public sealed partial class AdministracaoDescentralizadaB2Tests
{
    /// <summary>Responsável com a concessão do TENANT (administrador) e RESTRITO por vínculos (persistidos de verdade pelo serviço oficial; o contexto leva os mesmos).</summary>
    private async Task<(UsuarioCriado Usuario, RequestContext Contexto)> TenantRestritoAsync(Cena s, params StructureLink[] vinculos)
    {
        var usuario = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.OrganizationAdmin);
        await ConcederDiretoAsync(s, usuario.Id, null, Role.OrganizationAdmin);
        foreach (var v in vinculos)
        {
            await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(usuario.Id, v.OrganizationId, v.BusinessUnitId, v.DepartmentId));
        }

        return (usuario, new RequestContext(s.C.Tenant.TenantId, "teste-integracao", new ActorPrincipal(usuario.Id, Guid.NewGuid(), RolePermissions.Expand(Role.OrganizationAdmin, null).ToArray(), null, vinculos)));
    }

    /// <summary>Alvo SOMENTE com a concessão do tenant (nenhuma concessão organizacional), com os vínculos informados (pelo serviço oficial). Opcionalmente com uma concessão organizacional REDUNDANTE em B (mesmo perfil do tenant).</summary>
    private async Task<UsuarioCriado> AlvoSoDeTenantAsync(Cena s, Role papel, bool concessaoRedundanteEmB = false, params StructureLink[] vinculos)
    {
        var alvo = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, papel);
        await ConcederDiretoAsync(s, alvo.Id, null, papel);
        await RemoverConcessaoDiretoAsync(s, alvo.Id, s.OrgA);
        if (concessaoRedundanteEmB)
        {
            await ConcederDiretoAsync(s, alvo.Id, s.OrgB, papel);
        }

        foreach (var v in vinculos)
        {
            await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(alvo.Id, v.OrganizationId, v.BusinessUnitId, v.DepartmentId));
        }

        return alvo;
    }

    public static TheoryData<string> OperacoesGlobaisDeTenant => new() { "atualizar-dados", "desativar", "reativar", "redefinir-senha", "revogar-sessoes", "ajuste-de-tenant" };

    private static Permission PermissaoDeTenantDoGestor =>
        RolePermissions.Expand(Role.Manager, null).First(p => PermissionCatalog.IsValidInScope(p.Permission, null)).Permission;

    /// <summary>Executa a operação global pela ORGANIZAÇÃO informada (a do cenário original do Codex é B, onde o alvo só chega pela concessão de tenant).</summary>
    private static Task ExecutarGlobalEmAsync(string operacao, Cena s, RequestContext contexto, Guid alvo, Guid organizacao) => operacao switch
    {
        "atualizar-dados" => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().UpdateProfileAsync(alvo, Email(), "Nome novo")),
        "desativar" => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().DeactivateAsync(alvo)),
        "reativar" => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().ReactivateAsync(alvo)),
        "redefinir-senha" => ComoAsync(s, contexto, sp => sp.GetRequiredService<PasswordService>().IssueResetAsync(organizacao, alvo)),
        "revogar-sessoes" => ComoAsync(s, contexto, sp => sp.GetRequiredService<PasswordService>().RevokeUserSessionsAsync(organizacao, alvo)),
        "ajuste-de-tenant" => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(alvo, null, PermissaoDeTenantDoGestor, OverrideEffect.Deny, default, Confirmacao)),
        _ => throw new ArgumentException(operacao),
    };

    /// <summary>Prepara o estado inicial da operação (a reativação só existe para quem está inativo).</summary>
    private static async Task PrepararAsync(string operacao, Cena s, Guid alvo)
    {
        if (operacao == "reativar")
        {
            await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().DeactivateAsync(alvo));
        }
    }

    private static string OperacaoDeAuditoria(string operacao) => operacao switch
    {
        "atualizar-dados" => "identity.user.update",
        "desativar" => "identity.user.deactivate",
        "reativar" => "identity.user.reactivate",
        "redefinir-senha" => "identity.password.reset.issue",
        "revogar-sessoes" => "identity.session.revoke-all",
        "ajuste-de-tenant" => "identity.permission.override.set",
        _ => throw new ArgumentException(operacao),
    };

    private static Task<long> TokensDeRedefinicaoAsync(Guid tenant, Guid usuario) =>
        EscalarAsync("SELECT count(*) FROM identity.password_reset_tokens WHERE tenant_id = @t AND user_id = @u", ("t", tenant), ("u", usuario));

    // ------------------------------------------------------------------ (1) alvo só com concessão de tenant, abrangência integral em B, responsável restrito a U1 de B: RECUSA

    [Theory]
    [MemberData(nameof(OperacoesGlobaisDeTenant))]
    public async Task E071_10_01_o_restrito_a_unidade_de_B_nao_faz_operacao_global_sobre_quem_so_tem_a_concessao_de_tenant_e_nada_e_gravado(string operacao)
    {
        var s = await MontarAsync("b2-e1001a-" + operacao);
        var tenant = s.C.Tenant.TenantId.Value;
        var (responsavel, restrito) = await TenantRestritoAsync(s, new StructureLink(s.OrgB, s.U3, null));
        var alvo = await AlvoSoDeTenantAsync(s, Role.Manager); // concessão de tenant, nenhuma de organização, sem vínculos: a organização B INTEIRA
        var token = await EntrarAsync(s, alvo);
        await PrepararAsync(operacao, s, alvo.Id);
        await EntregarAuditoriaAsync(s);
        var antes = await FotografiaCompletaAsync(tenant);
        var tokensAntes = await TokensDeRedefinicaoAsync(tenant, alvo.Id);
        var situacaoAntes = await SituacaoAsync(tenant, alvo.Id);
        var perfisAntes = await PerfilNaOrganizacaoAsync(tenant, alvo.Id, null);

        await Assert.ThrowsAsync<AccessDeniedException>(() => ExecutarGlobalEmAsync(operacao, s, restrito, alvo.Id, s.OrgB));
        await EntregarAuditoriaAsync(s);

        Assert.Equal(antes, await FotografiaCompletaAsync(tenant)); // estado persistido idêntico: sem token, sem sessão revogada, sem situação alterada, sem evento de sucesso na outbox
        Assert.Equal(tokensAntes, await TokensDeRedefinicaoAsync(tenant, alvo.Id));
        Assert.Equal(situacaoAntes, await SituacaoAsync(tenant, alvo.Id));
        Assert.Equal(perfisAntes, await PerfilNaOrganizacaoAsync(tenant, alvo.Id, null));
        if (operacao != "reativar")
        {
            Assert.NotNull(await AutenticarAsync(token)); // a sessão do alvo segue viva
        }

        var trilha = await s.C.AuditoriaAsync(OperacaoDeAuditoria(operacao), alvo.Id.ToString());
        Assert.DoesNotContain(trilha, e => e.Outcome == AuditOutcome.Success && e.ActorUserId == responsavel.Id);
        Assert.Contains(trilha, e => e.Outcome == AuditOutcome.Denied && e.ActorUserId == responsavel.Id);
    }

    // ------------------------------------------------------------------ (2) responsável restrito a U1; o alvo alcança também U2 por concessão de tenant (vínculos próprios em B): RECUSA

    [Fact]
    public async Task E071_10_01_o_alvo_de_tenant_com_vinculos_proprios_em_B_so_e_alcancado_se_TODOS_cabem_na_abrangencia_do_responsavel()
    {
        var s = await MontarAsync("b2-e1001b");
        var tenant = s.C.Tenant.TenantId.Value;
        var u4 = await s.C.CriarUnidadeAsync(s.OrgB, "Filial B2");
        var (_, restrito) = await TenantRestritoAsync(s, new StructureLink(s.OrgB, s.U3, null));
        var emOutra = await AlvoSoDeTenantAsync(s, Role.Manager, false, new StructureLink(s.OrgB, u4, null)); // só a outra unidade
        var emAmbas = await AlvoSoDeTenantAsync(s, Role.Manager, false, new StructureLink(s.OrgB, s.U3, null), new StructureLink(s.OrgB, u4, null)); // a dele e a de fora
        var dentro = await AlvoSoDeTenantAsync(s, Role.Manager, false, new StructureLink(s.OrgB, s.U3, null)); // inteiro na dele

        foreach (var negado in new[] { emOutra, emAmbas })
        {
            var antes = await FotografiaCompletaAsync(tenant);
            await Assert.ThrowsAsync<AccessDeniedException>(() => ExecutarGlobalEmAsync("redefinir-senha", s, restrito, negado.Id, s.OrgB));
            Assert.Equal(antes, await FotografiaCompletaAsync(tenant));
        }

        // Controle positivo (3): a abrangência efetiva do alvo está integralmente contida na do responsável.
        var emitido = await ComoAsync(s, restrito, sp => sp.GetRequiredService<PasswordService>().IssueResetAsync(s.OrgB, dentro.Id));
        Assert.False(string.IsNullOrEmpty(emitido.Token));
        Assert.Equal(1, await TokensDeRedefinicaoAsync(tenant, dentro.Id));
        await EntregarAuditoriaAsync(s);
        Assert.Contains(await s.C.AuditoriaAsync("identity.password.reset.issue", dentro.Id.ToString()), e => e.Outcome == AuditOutcome.Success);
    }

    [Fact]
    public async Task E071_10_01_vinculos_de_setor_e_de_unidade_o_alvo_de_tenant_amplo_demais_e_recusado_e_o_igual_ou_menor_e_permitido()
    {
        var s = await MontarAsync("b2-e1001c");
        var setor = await s.C.CriarSetorAsync(s.U3, "Setor B1");
        var (_, noSetor) = await TenantRestritoAsync(s, new StructureLink(s.OrgB, null, setor)); // restrito a UM setor
        var naUnidade = await AlvoSoDeTenantAsync(s, Role.Manager, false, new StructureLink(s.OrgB, s.U3, null)); // a unidade inteira: mais que o setor
        var noMesmoSetor = await AlvoSoDeTenantAsync(s, Role.Manager, false, new StructureLink(s.OrgB, null, setor));

        await Assert.ThrowsAsync<AccessDeniedException>(() => ExecutarGlobalEmAsync("desativar", s, noSetor, naUnidade.Id, s.OrgB));
        Assert.Equal("Active", await SituacaoAsync(s.C.Tenant.TenantId.Value, naUnidade.Id));
        await ExecutarGlobalEmAsync("desativar", s, noSetor, noMesmoSetor.Id, s.OrgB);
        Assert.Equal("Inactive", await SituacaoAsync(s.C.Tenant.TenantId.Value, noMesmoSetor.Id));
    }

    // ------------------------------------------------------------------ várias organizações: a restrição do responsável em QUALQUER uma delas conta

    [Fact]
    public async Task E071_10_01_responsavel_restrito_em_varias_organizacoes_e_alvo_com_concessao_de_organizacao_E_de_tenant_sem_duplicar_nem_ignorar()
    {
        var s = await MontarAsync("b2-e1001d");
        var tenant = s.C.Tenant.TenantId.Value;
        var (_, restrito) = await TenantRestritoAsync(s, new StructureLink(s.OrgA, s.U1, null), new StructureLink(s.OrgB, s.U3, null));

        // Concessão organizacional explícita em A (inteira: sem vínculos) E de tenant: A já negaria; a união não duplica nem perde B.
        var alvoNegado = await AlvoSoDeTenantAsync(s, Role.Manager);
        await ConcederDiretoAsync(s, alvoNegado.Id, s.OrgA, Role.Manager);
        await Assert.ThrowsAsync<AccessDeniedException>(() => ExecutarGlobalEmAsync("revogar-sessoes", s, restrito, alvoNegado.Id, s.OrgB));

        // Dentro nas duas organizações restritas: permitido. O alvo alcança A e B só por concessão de tenant, com vínculo próprio nas duas.
        var alvoDentro = await AlvoSoDeTenantAsync(s, Role.Manager, false, new StructureLink(s.OrgA, s.U1, null), new StructureLink(s.OrgB, s.U3, null));
        await ExecutarGlobalEmAsync("revogar-sessoes", s, restrito, alvoDentro.Id, s.OrgB);

        // Dentro em A e fora em B: negado.
        var u4 = await s.C.CriarUnidadeAsync(s.OrgB, "Filial B2");
        var alvoMeio = await AlvoSoDeTenantAsync(s, Role.Manager, false, new StructureLink(s.OrgA, s.U1, null), new StructureLink(s.OrgB, u4, null));
        var antes = await FotografiaCompletaAsync(tenant);
        await Assert.ThrowsAsync<AccessDeniedException>(() => ExecutarGlobalEmAsync("revogar-sessoes", s, restrito, alvoMeio.Id, s.OrgB));
        Assert.Equal(antes, await FotografiaCompletaAsync(tenant));
    }

    // ------------------------------------------------------------------ (4) a concessão organizacional REDUNDANTE não muda a decisão

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task E071_10_01_a_concessao_organizacional_redundante_nao_muda_a_decisao(bool comVinculoDentro)
    {
        var s = await MontarAsync("b2-e1001e-" + comVinculoDentro.ToString().ToLowerInvariant());
        var (_, restrito) = await TenantRestritoAsync(s, new StructureLink(s.OrgB, s.U3, null));
        StructureLink[] vinculos = comVinculoDentro ? [new StructureLink(s.OrgB, s.U3, null)] : [];
        var semRedundante = await AlvoSoDeTenantAsync(s, Role.Manager, false, vinculos);
        var comRedundante = await AlvoSoDeTenantAsync(s, Role.Manager, true, vinculos);

        var decisoes = new List<bool>();
        foreach (var alvo in new[] { semRedundante, comRedundante })
        {
            try
            {
                await ExecutarGlobalEmAsync("redefinir-senha", s, restrito, alvo.Id, s.OrgB);
                decisoes.Add(true);
            }
            catch (AccessDeniedException)
            {
                decisoes.Add(false);
            }
        }

        Assert.Equal(comVinculoDentro, decisoes[0]);
        Assert.Equal(decisoes[0], decisoes[1]); // mesma decisão com e sem a concessão redundante
    }

    // ------------------------------------------------------------------ (5) sem restrição estrutural e plenamente autorizado; (6) administração local legítima preservada

    [Theory]
    [MemberData(nameof(OperacoesGlobaisDeTenant))]
    public async Task E071_10_01_controle_o_administrador_de_tenant_sem_restricao_faz_a_mesma_operacao_sobre_o_alvo_so_de_tenant(string operacao)
    {
        var s = await MontarAsync("b2-e1001f-" + operacao);
        var tenant = s.C.Tenant.TenantId.Value;
        var (responsavel, inteiro) = await TenantRestritoAsync(s); // nenhum vínculo
        var alvo = await AlvoSoDeTenantAsync(s, Role.Manager);
        await PrepararAsync(operacao, s, alvo.Id);

        await ExecutarGlobalEmAsync(operacao, s, inteiro, alvo.Id, s.OrgB);
        await EntregarAuditoriaAsync(s);

        Assert.Contains(await s.C.AuditoriaAsync(OperacaoDeAuditoria(operacao) + (operacao == "ajuste-de-tenant" ? ".deny" : string.Empty), alvo.Id.ToString()), e => e.Outcome == AuditOutcome.Success && e.ActorUserId == responsavel.Id);
        _ = tenant;
    }

    [Fact]
    public async Task E071_10_01_a_administracao_local_continua_valendo_para_o_restrito_em_B_sem_autoridade_sobre_as_demais_organizacoes()
    {
        var s = await MontarAsync("b2-e1001g");
        var (_, restrito) = await TenantRestritoAsync(s, new StructureLink(s.OrgB, s.U3, null)); // restrito em B, organização inteira em A
        var alvoDeA = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant); // só A: nada de B é assunto
        var alvoEmAeB = s.Alvo;
        await ConcederDiretoAsync(s, alvoEmAeB.Id, s.OrgB, Role.Attendant); // B inteira, que o restrito NÃO alcança: não impede operar em A

        await ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(alvoDeA.Id, s.OrgA, Permission.QueueRead, OverrideEffect.Deny, default, Confirmacao));
        await ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(alvoEmAeB.Id, s.OrgA, Permission.QueueRead, OverrideEffect.Deny, default, Confirmacao));
        Assert.Equal("QueueRead:Deny", await AjustesNaOrganizacaoAsync(s.C.Tenant.TenantId.Value, alvoEmAeB.Id, s.OrgA));
        await Assert.ThrowsAsync<AccessDeniedException>(() => ExecutarGlobalEmAsync("desativar", s, restrito, alvoEmAeB.Id, s.OrgA)); // global sobre quem tem B inteira: continua negado
    }

    // ------------------------------------------------------------------ remover e restaurar ajustes de escopo do TENANT (globais): decisão consciente, exigem alcance sobre quem tem a organização inteira

    private static Task<long> AjustesDeTenantAsync(Guid tenant, Guid usuario) =>
        EscalarAsync("SELECT count(*) FROM identity.user_permission_overrides WHERE tenant_id = @t AND user_id = @u AND organization_id IS NULL", ("t", tenant), ("u", usuario));

    private static Task ExecutarAjusteDeTenantAsync(string operacao, Cena s, RequestContext contexto, Guid alvo) => operacao switch
    {
        "remover-ajuste-de-tenant" => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().RemoveOverrideAsync(alvo, null, PermissaoDeTenantDoGestor, default, Confirmacao)),
        "restaurar-ajustes-todos-os-escopos" => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().ResetOverridesAsync(alvo, false, null, default, Confirmacao)),
        _ => throw new ArgumentException(operacao),
    };

    [Theory]
    [InlineData("remover-ajuste-de-tenant", "identity.permission.override.remove")]
    [InlineData("restaurar-ajustes-todos-os-escopos", "identity.permission.override.reset")]
    public async Task E071_10_01_remover_e_restaurar_ajuste_de_tenant_exigem_o_alcance_sobre_quem_tem_a_organizacao_inteira(string operacao, string auditoria)
    {
        var s = await MontarAsync("b2-e1001h-" + operacao[..6]);
        var tenant = s.C.Tenant.TenantId.Value;
        var (responsavel, restrito) = await TenantRestritoAsync(s, new StructureLink(s.OrgB, s.U3, null));
        var alvo = await AlvoSoDeTenantAsync(s, Role.Manager); // concessão de tenant, B inteira
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(alvo.Id, null, PermissaoDeTenantDoGestor, OverrideEffect.Deny, default, Confirmacao));
        Assert.Equal(1, await AjustesDeTenantAsync(tenant, alvo.Id));
        await EntregarAuditoriaAsync(s);
        var antes = await FotografiaCompletaAsync(tenant);

        await Assert.ThrowsAsync<AccessDeniedException>(() => ExecutarAjusteDeTenantAsync(operacao, s, restrito, alvo.Id));
        await EntregarAuditoriaAsync(s);

        Assert.Equal(antes, await FotografiaCompletaAsync(tenant)); // ajuste intacto, nenhum evento de sucesso
        Assert.Equal(1, await AjustesDeTenantAsync(tenant, alvo.Id));
        var trilha = await s.C.AuditoriaAsync(auditoria, alvo.Id.ToString());
        Assert.DoesNotContain(trilha, e => e.Outcome == AuditOutcome.Success && e.ActorUserId == responsavel.Id);
        Assert.Contains(trilha, e => e.Outcome == AuditOutcome.Denied && e.ActorUserId == responsavel.Id);

        // Controle positivo: o administrador de tenant sem restrição faz a mesma operação.
        var (_, inteiro) = await TenantRestritoAsync(s);
        await ExecutarAjusteDeTenantAsync(operacao, s, inteiro, alvo.Id);
        Assert.Equal(0, await AjustesDeTenantAsync(tenant, alvo.Id));
    }
}
