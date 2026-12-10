using System.Reflection;
using System.Runtime.ExceptionServices;
using IaBimeta.Audit.Contracts;
using IaBimeta.IntegrationTests.Channels;
using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.Identity.Infrastructure;
using IaBimeta.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// 07.1, B2, revisão da Família B (E071-08-02): a negação auditada, a conferência do estado resultante enxergando as pendências do DbContext (SetRole e SetOverride), a execução da conferência na admissão e no cadastro legado,
/// e a concessão de tenant por responsável local.
/// </summary>
public sealed partial class AdministracaoDescentralizadaB2Tests
{
    /// <summary>A operação com que a NEGAÇÃO é registrada (o nome da operação, sem o sufixo de efeito que só o evento de sucesso leva).</summary>
    private static string OperacaoDaNegacao(string operacao) => operacao switch
    {
        "remover-restricao" => "identity.permission.override.remove",
        "revogar-perfil" => "identity.grant.revoke",
        "trocar-por-concessao" => "identity.permission.override.set",
        "restaurar-escopo" or "restaurar-todos" => "identity.permission.override.reset",
        _ => throw new ArgumentException(operacao),
    };

    /// <summary>A recusa ficou no Audit como Denied, com o ator, a operação e o alvo coerentes (UMA negação: a da conferência do estado resultante, não a de uma regra anterior).</summary>
    private async Task ConferirNegacaoAuditadaAsync(Cena s, string operacao, Guid alvo, Guid ator)
    {
        var negacoes = (await s.C.AuditoriaAsync(operacao, alvo.ToString())).Where(e => e.Outcome == AuditOutcome.Denied && e.ActorUserId == ator).ToList();
        var negacao = Assert.Single(negacoes);
        Assert.Equal(operacao, negacao.Operation);
        Assert.Equal("user", negacao.ResourceType);
        Assert.Equal(alvo.ToString(), negacao.ResourceId);
    }

    // ------------------------------------------------------------------ a conferência vê as pendências do DbContext (SetRole e SetOverride gravam por ela)

    /// <summary>Delega ao store real e registra, a cada leitura do detalhe de um usuário, se o DbContext ainda tinha mudanças PENDENTES (rastreadas e não gravadas) naquele instante.</summary>
    public class ObservaPendenciasNaLeitura : DispatchProxy
    {
        private IUserAdminStore _alvo = null!;
        private IdentityDbContext _db = null!;

        public List<(Guid UserId, bool Pendente, bool EmTransacao)> Leituras { get; } = new();

        public static (IUserAdminStore Store, ObservaPendenciasNaLeitura Observador) Criar(IUserAdminStore alvo, IdentityDbContext db)
        {
            var proxy = Create<IUserAdminStore, ObservaPendenciasNaLeitura>();
            var observador = (ObservaPendenciasNaLeitura)(object)proxy;
            observador._alvo = alvo;
            observador._db = db;
            return (proxy, observador);
        }

        protected override object? Invoke(MethodInfo? metodo, object?[]? argumentos)
        {
            if (metodo!.Name == nameof(IUserAdminStore.GetDetailAsync))
            {
                Leituras.Add(((Guid)argumentos![0]!, _db.ChangeTracker.HasChanges(), _db.Database.CurrentTransaction is not null));
            }

            try
            {
                return metodo.Invoke(_alvo, argumentos);
            }
            catch (TargetInvocationException ex)
            {
                ExceptionDispatchInfo.Capture(ex.InnerException!).Throw();
                throw;
            }
        }
    }

    [Fact]
    public async Task E071_08_02_SetRole_e_SetOverride_gravam_a_troca_pela_conferencia_que_enxerga_o_estado_resultante_sem_pendencias()
    {
        var s = await MontarAsync("b2-e0802p");
        var alvo = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant);
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(alvo.Id, s.OrgA, PermissaoDoCaso, OverrideEffect.Deny, default, Confirmacao));

        // SetRole: a troca de perfil (Reassign) fica pendente até a conferência, que a descarrega ANTES de reler o alvo.
        var leiturasDoPerfil = await ComoAsync(s, s.Ator, async sp =>
        {
            var (store, observador) = ObservaPendenciasNaLeitura.Criar(sp.GetRequiredService<IUserAdminStore>(), sp.GetRequiredService<IdentityDbContext>());
            await Admin(sp, Reais(sp) with { Store = store }).SetRoleAsync(s.OrgA, alvo.Id, Role.Manager);
            return observador.Leituras.Where(l => l.UserId == alvo.Id).ToList();
        });
        Assert.Equal(Role.Manager.ToString(), await PerfilNaOrganizacaoAsync(s.C.Tenant.TenantId.Value, alvo.Id, s.OrgA)); // a troca foi gravada
        Assert.False(leiturasDoPerfil[^1].Pendente, "a última leitura do alvo (a conferência do estado resultante) viu mudanças pendentes: ela não enxerga o estado completo que a transação vai confirmar");

        // SetOverride: a troca da restrição por concessão (Replace) também.
        var leiturasDoAjuste = await ComoAsync(s, s.Ator, async sp =>
        {
            var (store, observador) = ObservaPendenciasNaLeitura.Criar(sp.GetRequiredService<IUserAdminStore>(), sp.GetRequiredService<IdentityDbContext>());
            await Admin(sp, Reais(sp) with { Store = store }).SetOverrideAsync(alvo.Id, s.OrgA, PermissaoDoCaso, OverrideEffect.Grant, default, Confirmacao);
            return observador.Leituras.Where(l => l.UserId == alvo.Id).ToList();
        });
        Assert.Equal("ConversationManage:Grant", await AjustesNaOrganizacaoAsync(s.C.Tenant.TenantId.Value, alvo.Id, s.OrgA));
        Assert.False(leiturasDoAjuste[^1].Pendente, "a conferência do SetOverride viu mudanças pendentes");
    }

    // ------------------------------------------------------------------ admissão e cadastro legado: a conferência do estado resultante roda (o usuário novo só nasce com o que o responsável cobre)

    private static AdmissionExtras ComAjuste(Permission permissao) => new(null, new[] { new AdmissionOverrideRequest(permissao, OverrideEffect.Grant, Motivo) }, true);

    [Fact]
    public async Task E071_08_02_admissao_recusa_o_que_o_responsavel_nao_cobre_e_admite_o_que_cobre_e_a_conferencia_do_resultado_roda()
    {
        var s = await MontarAsync("b2-e0802q");
        var tenant = s.C.Tenant.TenantId.Value;
        var (responsavel, _) = await InteiroAsync(s);
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(responsavel.Id, s.OrgA, Permission.QueueManage, OverrideEffect.Deny, default, Confirmacao));
        var contexto = await ContextoEfetivoAsync(s, responsavel.Id); // administrador de A SEM QueueManage
        Assert.False(contexto.IsAllowed(Permission.QueueManage, s.OrgA));
        var antes = await FotografiaCompletaAsync(tenant);
        var email = Email();

        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(s.OrgA, email, "Novo", Role.Attendant, null, default, ComAjuste(Permission.QueueManage))));
        Assert.Equal(antes, await FotografiaCompletaAsync(tenant));
        Assert.Equal(0, await UsuariosComEmailAsync(tenant, email));

        var leituras = await ComoAsync(s, contexto, async sp =>
        {
            var (store, observador) = ObservaPendenciasNaLeitura.Criar(sp.GetRequiredService<IUserAdminStore>(), sp.GetRequiredService<IdentityDbContext>());
            var emitido = await Admin(sp, Reais(sp) with { Store = store }).AdmitAsync(s.OrgA, Email(), "Novo", Role.Attendant, null, default, ComAjuste(Permission.QueueSupervise));
            return (emitido.User.Id, observador.Leituras.ToList());
        });
        Assert.Contains(leituras.Item2, l => l.UserId == leituras.Id && !l.Pendente && l.EmTransacao); // a conferência releu o usuário NOVO, sem pendências
        Assert.Equal("QueueSupervise:Grant", await AjustesNaOrganizacaoAsync(tenant, leituras.Id, s.OrgA));
    }

    [Fact]
    public async Task E071_08_02_cadastro_legado_recusa_perfil_que_o_responsavel_nao_cobre_cria_o_que_cobre_e_a_conferencia_do_resultado_roda()
    {
        var s = await MontarAsync("b2-e0802r");
        var tenant = s.C.Tenant.TenantId.Value;
        var (_, contexto) = await InteiroAsync(s); // administra A inteira
        var antes = await FotografiaCompletaAsync(tenant);
        var email = Email();

        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().CreateWithPasswordAsync(s.OrgA, email, "Novo", "Senha-Forte-123!", Role.PlatformViewer, null))); // papel da plataforma: nunca em empresa
        Assert.Equal(antes, await FotografiaCompletaAsync(tenant));
        Assert.Equal(0, await UsuariosComEmailAsync(tenant, email));

        var leituras = await ComoAsync(s, contexto, async sp =>
        {
            var (store, observador) = ObservaPendenciasNaLeitura.Criar(sp.GetRequiredService<IUserAdminStore>(), sp.GetRequiredService<IdentityDbContext>());
            var criado = await Admin(sp, Reais(sp) with { Store = store }).CreateWithPasswordAsync(s.OrgA, Email(), "Novo", "Senha-Forte-123!", Role.Attendant, null);
            return (criado.Id, observador.Leituras.ToList());
        });
        Assert.Contains(leituras.Item2, l => l.UserId == leituras.Id && !l.Pendente && l.EmTransacao);
        Assert.Equal(Role.Attendant.ToString(), await PerfilNaOrganizacaoAsync(tenant, leituras.Id, s.OrgA));
    }

    // ------------------------------------------------------------------ concessão individual de TENANT por responsável local

    [Fact]
    public async Task E071_08_02_responsavel_local_nao_concede_permissao_de_tenant_e_o_administrador_do_tenant_concede()
    {
        var s = await MontarAsync("b2-e0802s");
        var tenant = s.C.Tenant.TenantId.Value;
        var alvo = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant);
        await ConcederDiretoAsync(s, alvo.Id, null, Role.User); // o alvo tem acesso de tenant (a concessão individual no tenant exige isso)
        var (responsavel, local) = await ResponsavelDeAsync(s, Role.Manager, s.OrgA); // tem ConversationManage em A, não no tenant
        var antes = await FotografiaCompletaAsync(tenant);

        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, local, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(alvo.Id, null, PermissaoDoCaso, OverrideEffect.Grant, default, Confirmacao)));

        Assert.Equal(antes, await FotografiaCompletaAsync(tenant));
        Assert.DoesNotContain(await EfetivasAsync(s, alvo.Id), g => g.Permission == PermissaoDoCaso && g.OrganizationId is null);
        Assert.Contains(await s.C.AuditoriaAsync("identity.permission.override.set", alvo.Id.ToString()), e => e.Outcome == AuditOutcome.Denied && e.ActorUserId == responsavel.Id);

        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(alvo.Id, null, PermissaoDoCaso, OverrideEffect.Grant, default, Confirmacao));
        Assert.True(Tem(await EfetivasAsync(s, alvo.Id), PermissaoDoCaso, null));
    }
}
