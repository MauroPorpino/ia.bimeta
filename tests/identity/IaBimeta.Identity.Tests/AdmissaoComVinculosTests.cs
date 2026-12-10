using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;

namespace IaBimeta.Identity.Tests;

/// <summary>
/// 07.1 B2: a SEMÂNTICA dos campos opcionais da admissão (vínculos e ajustes), no nível do serviço e sem banco: omitido, nulo e vazio equivalem a "nada"; elemento nulo, vínculo sem unidade e sem setor, identificador vazio, teto de itens,
/// ajuste sem confirmação ou com motivo inválido, permissão ou efeito inexistentes e ajustes opostos da mesma permissão são recusados (400) ANTES de qualquer efeito; duplicados idênticos viram um só. A parte transacional (atomicidade, trava,
/// concorrência com a estrutura) é provada com PostgreSQL real em <c>IaBimeta.IntegrationTests</c>.
/// </summary>
public class AdmissaoComVinculosTests
{
    private sealed class Cena
    {
        public RelogioManual Relogio { get; } = new(new DateTimeOffset(2026, 12, 6, 12, 0, 0, TimeSpan.Zero));
        public IdentidadeEmMemoria Dados { get; } = new();
        public TenantsEmMemoria Tenants { get; } = new();
        public OrganizacoesEmMemoria Organizacoes { get; } = new();
        public AuditoriaEmMemoria Auditoria { get; } = new();
        public IdentityOptions Opcoes { get; } = Senhas.Rapidas();
        public RequestContextHolder Holder { get; } = new();
        public Guid Org { get; }

        public Cena()
        {
            var tenant = Tenants.Adicionar(new TenantId(Guid.NewGuid()), "lab-b2");
            Org = Organizacoes.Adicionar();
            var hasher = new PasswordHasher(Opcoes);
            var admin = User.Create(tenant.TenantId, "admin@b2.com", "Administrador", hasher.Hash(Senhas.Valida), Relogio.GetUtcNow());
            var concessao = UserOrganizationGrant.Create(tenant.TenantId, admin.Id, null, Role.OrganizationAdmin, Relogio.GetUtcNow(), null);
            Dados.Usuarios.Add(admin);
            Dados.Concessoes.Add(concessao);
            Holder.Set(new RequestContext(tenant.TenantId, "session", new ActorPrincipal(admin.Id, Guid.NewGuid(), EffectivePermissions.Compute(new[] { concessao }, Array.Empty<UserPermissionOverride>()))));
            Admin = AdminFabrica.Admin(Dados, Tenants, Organizacoes, hasher, Opcoes, Holder, Relogio, Auditoria);
        }

        public UserAdminService Admin { get; }

        public int Usuarios => Dados.Usuarios.Count;

        public Task<AdmissionIssued> AdmitirAsync(AdmissionExtras? extras, string email = "novo@b2.com") =>
            Admin.AdmitAsync(Org, email, "Novo", Role.Attendant, null, default, extras);
    }

    private static StructureLinkRequest?[] Vinculos(params StructureLinkRequest?[] itens) => itens;

    private static AdmissionOverrideRequest Ajuste(Permission permissao, OverrideEffect efeito, string? motivo = "necessidade-operacional") => new(permissao, efeito, motivo);

    [Fact]
    public async Task Omitido_nulo_e_vazio_equivalem_a_nada_e_a_admissao_segue_como_antes()
    {
        var c = new Cena();

        await c.AdmitirAsync(null, "a@b2.com");
        await c.AdmitirAsync(new AdmissionExtras(), "b@b2.com");
        await c.AdmitirAsync(new AdmissionExtras(null, null), "c@b2.com");
        await c.AdmitirAsync(new AdmissionExtras(Vinculos(), Array.Empty<AdmissionOverrideRequest?>()), "d@b2.com");

        Assert.Equal(1 + 4, c.Usuarios); // o administrador e os quatro admitidos
    }

    public static TheoryData<string> Invalidos => new()
    {
        "elemento-nulo", "sem-unidade-nem-setor", "unidade-vazia", "setor-vazio", "acima-do-teto-de-vinculos",
        "ajuste-sem-confirmacao", "ajuste-sem-motivo", "ajuste-motivo-fora-da-lista", "ajuste-nulo", "ajuste-permissao-inexistente", "ajuste-efeito-inexistente", "ajustes-opostos",
    };

    private static AdmissionExtras Corpo(string caso) => caso switch
    {
        "elemento-nulo" => new AdmissionExtras(new StructureLinkRequest?[] { null }),
        "sem-unidade-nem-setor" => new AdmissionExtras(Vinculos(new StructureLinkRequest(null, null))),
        "unidade-vazia" => new AdmissionExtras(Vinculos(new StructureLinkRequest(Guid.Empty, null))),
        "setor-vazio" => new AdmissionExtras(Vinculos(new StructureLinkRequest(null, Guid.Empty))),
        "acima-do-teto-de-vinculos" => new AdmissionExtras(Enumerable.Range(0, AdmissionExtras.MaxItems + 1).Select(_ => (StructureLinkRequest?)new StructureLinkRequest(Guid.NewGuid(), null)).ToList()),
        "ajuste-sem-confirmacao" => new AdmissionExtras(null, new AdmissionOverrideRequest?[] { Ajuste(Permission.QueueRead, OverrideEffect.Deny) }, Confirmed: false),
        "ajuste-sem-motivo" => new AdmissionExtras(null, new AdmissionOverrideRequest?[] { Ajuste(Permission.QueueRead, OverrideEffect.Deny, null) }, Confirmed: true),
        "ajuste-motivo-fora-da-lista" => new AdmissionExtras(null, new AdmissionOverrideRequest?[] { Ajuste(Permission.QueueRead, OverrideEffect.Deny, "porque sim") }, Confirmed: true),
        "ajuste-nulo" => new AdmissionExtras(null, new AdmissionOverrideRequest?[] { null }, Confirmed: true),
        "ajuste-permissao-inexistente" => new AdmissionExtras(null, new AdmissionOverrideRequest?[] { Ajuste((Permission)9999, OverrideEffect.Deny) }, Confirmed: true),
        "ajuste-efeito-inexistente" => new AdmissionExtras(null, new AdmissionOverrideRequest?[] { Ajuste(Permission.QueueRead, (OverrideEffect)99) }, Confirmed: true),
        "ajustes-opostos" => new AdmissionExtras(null, new AdmissionOverrideRequest?[] { Ajuste(Permission.QueueSupervise, OverrideEffect.Grant), Ajuste(Permission.QueueSupervise, OverrideEffect.Deny) }, Confirmed: true),
        _ => throw new ArgumentException(caso),
    };

    [Theory]
    [MemberData(nameof(Invalidos))]
    public async Task Pedido_invalido_e_recusado_com_400_antes_de_qualquer_efeito(string caso)
    {
        var c = new Cena();
        var antes = c.Usuarios;

        await Assert.ThrowsAsync<IdentityValidationException>(() => c.AdmitirAsync(Corpo(caso)));

        Assert.Equal(antes, c.Usuarios);
        Assert.Empty(c.Dados.Ajustes);
    }

    [Fact]
    public async Task Vinculos_pedidos_sem_o_diretorio_de_estrutura_falham_fechado_e_nada_e_gravado()
    {
        var c = new Cena(); // o serviço do teste não tem os diretórios de estrutura: com vínculos pedidos, falha fechado (nunca grava sem validar a estrutura)
        var antes = c.Usuarios;

        await Assert.ThrowsAsync<InvalidOperationException>(() => c.AdmitirAsync(new AdmissionExtras(Vinculos(new StructureLinkRequest(Guid.NewGuid(), null)))));

        Assert.Equal(antes, c.Usuarios);
    }

    [Fact]
    public async Task Duplicados_identicos_de_vinculos_e_de_ajustes_sao_aceitos_e_viram_um_so()
    {
        var c = new Cena();

        // Sem diretório de estrutura os vínculos falham fechado; aqui só o ajuste duplicado (idêntico) é aceito e vira um só.
        var emitido = await c.AdmitirAsync(new AdmissionExtras(null, new AdmissionOverrideRequest?[] { Ajuste(Permission.QueueRead, OverrideEffect.Deny), Ajuste(Permission.QueueRead, OverrideEffect.Deny) }, Confirmed: true));

        Assert.Single(c.Dados.Ajustes, a => a.UserId == emitido.User.Id && a.Permission == Permission.QueueRead && a.Effect == OverrideEffect.Deny);
    }
}
