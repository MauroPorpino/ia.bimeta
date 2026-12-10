using System.Reflection;
using System.Runtime.ExceptionServices;
using IaBimeta.Audit.Contracts;
using IaBimeta.Audit.Contracts.Commands;
using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.IntegrationTests.Channels;
using IaBimeta.IntegrationTests.Conversations;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Application;
using IaBimeta.Tenancy.Contracts.Queries;
using IaBimeta.Tenancy.Domain;
using IaBimeta.Identity.Infrastructure;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// 07.1, bloco B2 (administração descentralizada transacional), contra PostgreSQL real e os serviços reais: TC-01/02 (admissão com vínculos por administrador restrito), TC-03 (estrutura alterada entre a leitura e o commit, com barreira
/// determinística entre as duas partes: Identity e Tenancy), TC-04/05 (a autoridade e o alcance são decididos SOB a trava), TC-06 (vagas), TC-07 (último administrador), TC-09 (atomicidade com falha injetada), TC-11 (revogação local e vínculos
/// órfãos), TC-12 (perfil em outra organização sem vaga), TC-13 (isolamento) e R5 (operação global só por quem alcança TODO o acesso do alvo). As barreiras usam a mesma chave de trava da produção: uma transação auxiliar a segura, a requisição chega e
/// fica parada nela (conferido em <c>pg_locks</c>), o estado é alterado diretamente no banco e só então a trava é solta.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed partial class AdministracaoDescentralizadaB2Tests(PostgresFixture banco)
{
    private const string Motivo = "necessidade-operacional";

    private sealed record Cena(CenarioDeConversas C, Guid OrgA, Guid OrgB, Guid U1, Guid U2, Guid U3, RequestContext Ator, UsuarioCriado Alvo);

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var orgB = (await banco.CriarOrganizacaoAsync(c.Tenant, "Organização B " + prefixo)).Id;
        var u1 = await c.CriarUnidadeAsync(c.OrganizacaoId, "Filial 1");
        var u2 = await c.CriarUnidadeAsync(c.OrganizacaoId, "Filial 2");
        var u3 = await c.CriarUnidadeAsync(orgB, "Filial B1");
        var ator = await banco.CriarGestorExternoAsync(c.Tenant); // administrador do TENANT (persistido; federado: não ocupa vaga nem conta como administrador usável)
        var alvo = await banco.CriarUsuarioAsync(c.Tenant, c.OrganizacaoId, Role.Attendant);
        return new Cena(c, c.OrganizacaoId, orgB, u1, u2, u3, ator, alvo);
    }

    private static string Email() => $"b2-{Guid.NewGuid():N}"[..14] + "@teste.local";

    private static Task<int> ComoAsync(Cena s, RequestContext contexto, Func<IServiceProvider, Task> acao) =>
        s.C.ComoAsync(contexto, async sp => { await acao(sp); return 0; });

    private static Task<T> ComoAsync<T>(Cena s, RequestContext contexto, Func<IServiceProvider, Task<T>> acao) => s.C.ComoAsync(contexto, acao);

    private static AdmissionExtras Vinculos(params (Guid? Unidade, Guid? Setor)[] vinculos) =>
        new(vinculos.Select(v => (StructureLinkRequest?)new StructureLinkRequest(v.Unidade, v.Setor)).ToList());

    /// <summary>Administrador de ORGANIZAÇÃO inteira (sem vínculos), com a autoridade persistida e o contexto correspondente.</summary>
    private async Task<(UsuarioCriado Usuario, RequestContext Contexto)> InteiroAsync(Cena s)
    {
        var usuario = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.OrganizationAdmin);
        return (usuario, PostgresFixture.ContextoDeUsuario(s.C.Tenant, usuario.Id, RolePermissions.Expand(Role.OrganizationAdmin, s.OrgA).ToArray()));
    }

    /// <summary>Administrador de organização RESTRITO pelos vínculos informados (persistidos de verdade; o contexto leva os mesmos).</summary>
    private async Task<(UsuarioCriado Usuario, RequestContext Contexto)> RestritoAsync(Cena s, params StructureLink[] vinculos)
    {
        var usuario = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.OrganizationAdmin);
        foreach (var v in vinculos)
        {
            await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(usuario.Id, v.OrganizationId, v.BusinessUnitId, v.DepartmentId));
        }

        var contexto = new RequestContext(s.C.Tenant.TenantId, "teste-integracao", new ActorPrincipal(usuario.Id, Guid.NewGuid(), RolePermissions.Expand(Role.OrganizationAdmin, s.OrgA).ToArray(), null, vinculos));
        return (usuario, contexto);
    }

    // ------------------------------------------------------------------ apoio: SQL e barreiras

    private static async Task<long> EscalarAsync(string sql, params (string Nome, object Valor)[] parametros)
    {
        await using var conexao = new NpgsqlConnection(TestDatabase.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand(sql, conexao);
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        return Convert.ToInt64(await comando.ExecuteScalarAsync());
    }

    private static async Task<string> TextoAsync(string sql, Guid tenant)
    {
        await using var conexao = new NpgsqlConnection(TestDatabase.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand(sql, conexao);
        comando.Parameters.AddWithValue("t", tenant);
        return Convert.ToString(await comando.ExecuteScalarAsync()) ?? string.Empty;
    }

    /// <summary>Tudo o que a administração toca, numa linha: igual antes e depois = nada foi gravado.</summary>
    private static async Task<string> FotografiaAsync(Guid tenant)
    {
        var partes = new List<string>();
        foreach (var tabela in new[] { "users", "user_organization_grants", "user_permission_overrides", "user_structure_links", "password_reset_tokens", "sessions", "audit_outbox" })
        {
            partes.Add($"{tabela}={await EscalarAsync($"SELECT count(*) FROM identity.{tabela} WHERE tenant_id = @t", ("t", tenant))}");
        }

        partes.Add("situacao=" + await TextoAsync("SELECT coalesce(string_agg(id::text || ':' || status::text, ',' ORDER BY id::text), '') FROM identity.users WHERE tenant_id = @t", tenant));
        partes.Add("perfis=" + await TextoAsync("SELECT coalesce(string_agg(user_id::text || ':' || coalesce(organization_id::text, '') || ':' || role::text, ',' ORDER BY user_id::text, coalesce(organization_id::text, '')), '') FROM identity.user_organization_grants WHERE tenant_id = @t", tenant));
        partes.Add("vinculos=" + await TextoAsync("SELECT coalesce(string_agg(user_id::text || ':' || organization_id::text || ':' || coalesce(business_unit_id::text, '') || ':' || coalesce(department_id::text, ''), ',' ORDER BY id::text), '') FROM identity.user_structure_links WHERE tenant_id = @t", tenant));
        return string.Join(";", partes);
    }

    private static async Task<Dictionary<string, long>> OutboxPorOperacaoAsync(Guid tenant)
    {
        await using var conexao = new NpgsqlConnection(TestDatabase.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand("SELECT operation, count(*) FROM identity.audit_outbox WHERE tenant_id = @t GROUP BY operation", conexao);
        comando.Parameters.AddWithValue("t", tenant);
        var mapa = new Dictionary<string, long>();
        await using var leitor = await comando.ExecuteReaderAsync();
        while (await leitor.ReadAsync())
        {
            mapa[leitor.GetString(0)] = leitor.GetInt64(1);
        }

        return mapa;
    }

    private static Task<long> VinculosDoUsuarioAsync(Guid tenant, Guid usuario) =>
        EscalarAsync("SELECT count(*) FROM identity.user_structure_links WHERE tenant_id = @t AND user_id = @u", ("t", tenant), ("u", usuario));

    private static Task<long> ConcessoesDoUsuarioAsync(Guid tenant, Guid usuario) =>
        EscalarAsync("SELECT count(*) FROM identity.user_organization_grants WHERE tenant_id = @t AND user_id = @u", ("t", tenant), ("u", usuario));

    private static Task<long> UsuariosComEmailAsync(Guid tenant, string email) =>
        EscalarAsync("SELECT count(*) FROM identity.users WHERE tenant_id = @t AND email = @e", ("t", tenant), ("e", email));

    /// <summary>O pid do backend que SEGURA a trava de admissão (definido por <see cref="SegurarTravaAsync"/>; xUnit instancia a classe uma vez por teste).</summary>
    private int _pidQueSegura;

    /// <summary>
    /// P3 (E071-08-05): a barreira é por BACKEND: espera até haver <paramref name="quantas"/> backends em espera bloqueados exatamente pelo backend que segura a trava deste teste (<c>pg_blocking_pids</c>, via <see cref="BarreirasDeConcorrencia"/>).
    /// A espera de qualquer outra conexão, teste ou processo não satisfaz.
    /// </summary>
    private async Task AguardarEsperasPorTravaAsync(int quantas)
    {
        Assert.NotEqual(0, _pidQueSegura); // sem segurar a trava antes, não há de quem esperar
        var limite = DateTime.UtcNow + TimeSpan.FromSeconds(30);
        while ((await BarreirasDeConcorrencia.EsperasBloqueadasPorAsync(_pidQueSegura)).Count < quantas)
        {
            if (DateTime.UtcNow >= limite)
            {
                throw new TimeoutException("A requisição não chegou à espera pela trava de admissão (nenhum backend esperando o backend que a segura).");
            }

            await Task.Delay(25);
        }
    }

    /// <summary>O predicado ANTIGO (contagem global de esperas consultivas no banco), mantido SÓ como contraste explícito: qualquer espera de outra conexão o satisfaz.</summary>
    private async Task AguardarEsperasPorContagemGlobalAsync(int quantas)
    {
        await using var conexao = new NpgsqlConnection(banco.ConnectionString);
        await conexao.OpenAsync();
        var limite = DateTime.UtcNow.AddSeconds(30);
        while (DateTime.UtcNow < limite)
        {
            await using var comando = new NpgsqlCommand("SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND NOT granted AND database = (SELECT oid FROM pg_database WHERE datname = current_database())", conexao);
            if ((long)(await comando.ExecuteScalarAsync())! >= quantas)
            {
                return;
            }

            await Task.Delay(25);
        }

        throw new TimeoutException("A requisição não chegou à espera pela trava de admissão (a verificação não está sob a trava).");
    }

    /// <summary>Quantas sessões do banco seguram (ou esperam) a trava consultiva da CHAVE informada: a mesma conta que o banco faz (<c>hashtextextended</c>), sem supor nada sobre a aplicação.</summary>
    private async Task<(long Concedidas, long Esperando)> TravasDaChaveAsync(string chave)
    {
        await using var conexao = new NpgsqlConnection(banco.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand(
            "SELECT count(*) FILTER (WHERE granted), count(*) FILTER (WHERE NOT granted) FROM pg_locks WHERE locktype = 'advisory' AND database = (SELECT oid FROM pg_database WHERE datname = current_database()) AND ((classid::bigint << 32) | objid::bigint) = hashtextextended(@k, 0)", conexao);
        comando.Parameters.AddWithValue("k", chave);
        await using var leitor = await comando.ExecuteReaderAsync();
        await leitor.ReadAsync();
        return (leitor.GetInt64(0), leitor.GetInt64(1));
    }

    /// <summary>Segura a trava de admissão do tenant (pelo mesmo mecanismo da produção) até <paramref name="liberar"/>; só retorna depois de a trava estar tomada.</summary>
    private async Task<(Task Segurando, TaskCompletionSource Liberar)> SegurarTravaAsync(Cena s)
    {
        var pid = new TaskCompletionSource<int>();
        var dentro = new TaskCompletionSource();
        var liberar = new TaskCompletionSource(TaskCreationOptions.RunContinuationsAsynchronously);
        var segurando = s.C.ComoAsync(s.C.ContextoDeSistema, sp => sp.GetRequiredService<IUserAdminStore>().RunExclusiveAsync(s.C.Tenant.TenantId, async ct =>
        {
            pid.SetResult(await sp.GetRequiredService<IdentityDbContext>().Database.SqlQueryRaw<int>("SELECT pg_backend_pid() AS \"Value\"").SingleAsync(ct)); // o backend DESTA transação (a que tem a trava): a barreira identifica a espera por ele
            dentro.SetResult();
            await liberar.Task;
            return true;
        }, default));
        await dentro.Task;
        _pidQueSegura = await pid.Task;
        return (segurando, liberar);
    }

    private static async Task RemoverConcessaoDiretoAsync(Cena s, Guid usuario, Guid? organizacao)
    {
        await s.C.ComoAsync(s.C.ContextoDeSistema, async sp =>
        {
            var grants = sp.GetRequiredService<IGrantRepository>();
            await grants.RemoveAsync((await grants.FindAsync(usuario, organizacao, default))!, default);
            return 0;
        });
    }

    private static async Task ConcederDiretoAsync(Cena s, Guid usuario, Guid? organizacao, Role papel)
    {
        await s.C.ComoAsync(s.C.ContextoDeSistema, async sp =>
        {
            await sp.GetRequiredService<IGrantRepository>().AddAsync(UserOrganizationGrant.Create(s.C.Tenant.TenantId, usuario, organizacao, papel, DateTimeOffset.UtcNow, null), default);
            return 0;
        });
    }

    private static async Task RemoverVinculosDiretoAsync(Cena s, Guid usuario)
    {
        await s.C.ComoAsync(s.C.ContextoDeSistema, async sp =>
        {
            var links = sp.GetRequiredService<IStructureLinkStore>();
            foreach (var v in await links.ListByUserAsync(usuario, default))
            {
                await links.RemoveAsync((await links.FindAsync(usuario, v.Id, default))!, default);
            }

            return 0;
        });
    }

    private static async Task AdicionarVinculoDiretoAsync(Cena s, Guid usuario, Guid organizacao, Guid? unidade, Guid? setor)
    {
        await s.C.ComoAsync(s.C.ContextoDeSistema, async sp =>
        {
            await sp.GetRequiredService<IStructureLinkStore>().AddAsync(UserStructureLink.Create(s.C.Tenant.TenantId, usuario, organizacao, unidade, setor, DateTimeOffset.UtcNow, null), default);
            return 0;
        });
    }

    private static Task EntregarAuditoriaAsync(Cena s) =>
        s.C.ComoAsync(new RequestContext(s.C.Tenant.TenantId, "worker-reconciler"), sp => sp.GetRequiredService<IIdentityAuditOutbox>().FlushAsync(1000, default));

    private static async Task<IReadOnlyList<UserStructureLink>> VinculosAsync(Cena s, Guid usuario) =>
        await s.C.ComoAsync(s.C.ContextoDeSistema, sp => sp.GetRequiredService<IStructureLinkStore>().ListByUserAsync(usuario, default));

    private static Task MudarSituacaoAsync(Cena s, StructureKind tipo, Guid id, bool ativa) =>
        ComoAsync(s, s.C.ContextoDeSistema, sp => sp.GetRequiredService<StructureAdminService>().SetStatusAsync(tipo, id, ativa, "janela de teste", true));

    private async Task<StructureOperationState> GateAsync(Cena s, Guid org, Guid? unidade, Guid? setor) =>
        await s.C.ComoAsync(s.C.ContextoDeSistema, sp => sp.GetRequiredService<IStructureOperationGate>().GetAsync(s.C.Tenant.TenantId, org, unidade, setor));

    // ------------------------------------------------------------------ apoio: peças reais (para a falha injetada e para as barreiras entre Identity e Tenancy)

    private sealed record Pecas(IUserRepository Users, IGrantRepository Grants, IAuthenticationStore Auth, IUserAdminStore Store, IStructureLinkStore Links, IBusinessUnitDirectory Units, IStructureDirectory Structure);

    private static Pecas Reais(IServiceProvider sp) => new(
        sp.GetRequiredService<IUserRepository>(), sp.GetRequiredService<IGrantRepository>(), sp.GetRequiredService<IAuthenticationStore>(), sp.GetRequiredService<IUserAdminStore>(),
        sp.GetRequiredService<IStructureLinkStore>(), sp.GetRequiredService<IBusinessUnitDirectory>(), sp.GetRequiredService<IStructureDirectory>());

    private static UserAdminService Admin(IServiceProvider sp, Pecas p) => new(
        p.Users, p.Grants, p.Auth, p.Store, sp.GetRequiredService<IOrganizationDirectory>(), new UserAdmissionGuard(p.Store), sp.GetRequiredService<PasswordHasher>(), sp.GetRequiredService<IdentityOptions>(),
        sp.GetRequiredService<IRequestContextAccessor>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<IAuditWriter>(), p.Links, p.Units, p.Structure);

    private static Pecas ComFalhaEm(Pecas p, string ponto)
    {
        var partes = ponto.Split('.');
        return partes[0] switch
        {
            "Users" => p with { Users = FundacaoDeSegurancaB1Tests.FalhaDepoisDoPasso<IUserRepository>.Criar(p.Users, partes[1]) },
            "Grants" => p with { Grants = FundacaoDeSegurancaB1Tests.FalhaDepoisDoPasso<IGrantRepository>.Criar(p.Grants, partes[1]) },
            "Auth" => p with { Auth = FundacaoDeSegurancaB1Tests.FalhaDepoisDoPasso<IAuthenticationStore>.Criar(p.Auth, partes[1]) },
            "Store" => p with { Store = FundacaoDeSegurancaB1Tests.FalhaDepoisDoPasso<IUserAdminStore>.Criar(p.Store, partes[1]) },
            "Links" => p with { Links = FundacaoDeSegurancaB1Tests.FalhaDepoisDoPasso<IStructureLinkStore>.Criar(p.Links, partes[1]) },
            _ => throw new ArgumentException(ponto),
        };
    }

    /// <summary>Uma pausa DEPOIS de um método de um contrato terminar: a chamada devolve o valor, avisa que chegou e só segue quando o teste liberar. Mantém a transação do Identity aberta (e a trava de admissão tomada) entre a leitura da estrutura e o commit.</summary>
    public sealed class Pausa
    {
        public TaskCompletionSource Chegou { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Liberar { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);
    }

    public class PausaDepoisDoPasso<T> : DispatchProxy where T : class
    {
        private T _alvo = null!;
        private string _metodo = string.Empty;
        private Pausa _pausa = null!;

        public static T Criar(T alvo, string metodo, Pausa pausa)
        {
            var proxy = Create<T, PausaDepoisDoPasso<T>>();
            var p = (PausaDepoisDoPasso<T>)(object)proxy;
            p._alvo = alvo;
            p._metodo = metodo;
            p._pausa = pausa;
            return proxy;
        }

        protected override object? Invoke(MethodInfo? metodo, object?[]? argumentos)
        {
            object? resultado;
            try
            {
                resultado = metodo!.Invoke(_alvo, argumentos);
            }
            catch (TargetInvocationException ex)
            {
                ExceptionDispatchInfo.Capture(ex.InnerException!).Throw();
                throw;
            }

            if (metodo.Name != _metodo || resultado is not Task tarefa)
            {
                return resultado;
            }

            if (metodo.ReturnType == typeof(Task))
            {
                return PausarDepois(tarefa);
            }

            var tipo = metodo.ReturnType.GetGenericArguments()[0];
            return typeof(PausaDepoisDoPasso<T>).GetMethod(nameof(PausarComValor), BindingFlags.NonPublic | BindingFlags.Instance)!.MakeGenericMethod(tipo).Invoke(this, new object[] { tarefa });
        }

        private async Task PausarDepois(Task tarefa)
        {
            await tarefa;
            _pausa.Chegou.TrySetResult();
            await _pausa.Liberar.Task;
        }

        private async Task<TResultado> PausarComValor<TResultado>(Task<TResultado> tarefa)
        {
            var valor = await tarefa;
            _pausa.Chegou.TrySetResult();
            await _pausa.Liberar.Task;
            return valor;
        }
    }

    // ------------------------------------------------------------------ TC-01: o restrito cadastra com vínculos dentro da própria abrangência

    [Fact]
    public async Task TC01_administrador_restrito_a_unidade_admite_com_os_vinculos_dentro_da_unidade_numa_unica_transacao()
    {
        var s = await MontarAsync("b2-tc01a");
        var (restrito, contexto) = await RestritoAsync(s, new StructureLink(s.OrgA, s.U1, null));
        var tenant = s.C.Tenant.TenantId.Value;
        var email = Email();
        var antes = await OutboxPorOperacaoAsync(tenant);

        var emitido = await ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(s.OrgA, email, "Novo", Role.Attendant, null, default, Vinculos((s.U1, null))));

        Assert.False(string.IsNullOrEmpty(emitido.Token));
        Assert.Equal("Pending", emitido.User.Status);
        var novo = emitido.User.Id;
        var vinculo = Assert.Single(await VinculosAsync(s, novo));
        Assert.Equal((s.OrgA, (Guid?)s.U1, (Guid?)null), (vinculo.OrganizationId, vinculo.BusinessUnitId, vinculo.DepartmentId));
        Assert.Equal(restrito.Id, vinculo.CreatedByUserId);
        Assert.Equal(1, await ConcessoesDoUsuarioAsync(tenant, novo));
        Assert.Equal(1, await EscalarAsync("SELECT count(*) FROM identity.password_reset_tokens WHERE tenant_id = @t AND user_id = @u AND used_at IS NULL AND revoked_at IS NULL", ("t", tenant), ("u", novo)));

        // Um evento principal da admissão e um de detalhe por vínculo, ambos pela outbox, na mesma transação.
        var depois = await OutboxPorOperacaoAsync(tenant);
        Assert.Equal(1, depois.GetValueOrDefault("identity.user.admit") - antes.GetValueOrDefault("identity.user.admit"));
        Assert.Equal(1, depois.GetValueOrDefault("identity.structure-link.add") - antes.GetValueOrDefault("identity.structure-link.add"));
    }

    [Fact]
    public async Task TC01_administrador_restrito_a_setor_admite_com_o_vinculo_do_proprio_setor_e_nunca_a_organizacao_inteira()
    {
        var s = await MontarAsync("b2-tc01b");
        var setor = await s.C.CriarSetorAsync(s.U1, "Setor 1");
        var (_, contexto) = await RestritoAsync(s, new StructureLink(s.OrgA, null, setor));

        var emitido = await ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(s.OrgA, Email(), "Novo", Role.Attendant, null, default, Vinculos((null, setor))));

        var vinculo = Assert.Single(await VinculosAsync(s, emitido.User.Id));
        Assert.Equal(setor, vinculo.DepartmentId);

        // O mesmo restrito, sem vínculos, continua negado: a abrangência resultante seria a organização inteira (limitação preventiva do BL-38 preservada onde ela protege).
        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(s.OrgA, Email(), "Sem vínculo", Role.Attendant, null)));
    }

    [Fact]
    public async Task TC01_o_novo_usuario_ja_nasce_restrito_sem_nenhuma_janela_de_acesso_ampliado()
    {
        // Sem janela: o outro "processo" só enxerga o commit. Uma conexão auxiliar lê o estado enquanto a admissão está parada DENTRO da transação (depois de gravar) e não vê usuário, concessão nem vínculo; depois do commit vê concessão E vínculo juntos.
        var s = await MontarAsync("b2-tc01c");
        var tenant = s.C.Tenant.TenantId.Value;
        var email = Email();
        var pausa = new Pausa();

        var admissao = ComoAsync(s, s.Ator, sp => Admin(sp, Reais(sp) with { Units = PausaDepoisDoPasso<IBusinessUnitDirectory>.Criar(Reais(sp).Units, "FindOrganizationIdAsync", pausa) })
            .AdmitAsync(s.OrgA, email, "Novo", Role.Attendant, null, default, Vinculos((s.U1, null))));
        await pausa.Chegou.Task; // dentro da trava, depois de ler a unidade, ANTES de gravar qualquer coisa
        Assert.Equal(0, await UsuariosComEmailAsync(tenant, email));
        pausa.Liberar.SetResult();
        var emitido = await admissao;

        Assert.Equal(1, await ConcessoesDoUsuarioAsync(tenant, emitido.User.Id));
        Assert.Equal(1, await VinculosDoUsuarioAsync(tenant, emitido.User.Id));
    }

    // ------------------------------------------------------------------ TC-02: o que o restrito não pode

    public static TheoryData<string> CasosFora => new() { "fora", "sem-vinculos", "misto", "mais-amplo-que-o-proprio", "setor-sem-unidade" };

    [Theory]
    [MemberData(nameof(CasosFora))]
    public async Task TC02_o_restrito_nao_admite_acesso_alem_do_proprio_e_nada_fica_gravado(string caso)
    {
        var s = await MontarAsync("b2-tc02-" + caso[..Math.Min(8, caso.Length)]);
        var setor = await s.C.CriarSetorAsync(s.U1, "Setor 1");
        var (restrito, contexto) = caso == "mais-amplo-que-o-proprio"
            ? await RestritoAsync(s, new StructureLink(s.OrgA, s.U1, setor)) // restrito a UM setor de uma unidade
            : await RestritoAsync(s, new StructureLink(s.OrgA, s.U1, null)); // restrito a uma unidade
        var tenant = s.C.Tenant.TenantId.Value;
        var email = Email();
        var extras = caso switch
        {
            "fora" => Vinculos((s.U2, null)),
            "sem-vinculos" => null,
            "misto" => Vinculos((s.U1, null), (s.U2, null)),
            "mais-amplo-que-o-proprio" => Vinculos((s.U1, null)), // a unidade inteira é mais do que o setor do responsável
            "setor-sem-unidade" => Vinculos((null, setor)), // sem a unidade, o setor não prova pertencer à do responsável (falha fechada)
            _ => throw new ArgumentException(caso),
        };
        var antes = await FotografiaAsync(tenant);

        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(s.OrgA, email, "Novo", Role.Attendant, null, default, extras)));

        Assert.Equal(antes, await FotografiaAsync(tenant));
        Assert.Equal(0, await UsuariosComEmailAsync(tenant, email));
        await EntregarAuditoriaAsync(s);
        var negacao = Assert.Single((await s.C.AuditoriaAsync("identity.user.admit")).Where(e => e.ActorUserId == restrito.Id), e => e.Outcome == AuditOutcome.Denied);
        Assert.Equal("user", negacao.ResourceType); // a regra de alcance, não a falta de UserManage (que seria sobre a organização)
    }

    [Fact]
    public async Task TC02_controle_o_administrador_da_organizacao_inteira_admite_com_ou_sem_vinculos_o_mesmo_corpo_que_o_restrito_nao_pode()
    {
        var s = await MontarAsync("b2-tc02c");
        var (_, inteiro) = await InteiroAsync(s);

        var semVinculos = await ComoAsync(s, inteiro, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(s.OrgA, Email(), "A", Role.Attendant, null));
        var comVinculos = await ComoAsync(s, inteiro, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(s.OrgA, Email(), "B", Role.Attendant, null, default, Vinculos((s.U2, null))));
        var vazio = await ComoAsync(s, inteiro, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(s.OrgA, Email(), "C", Role.Attendant, null, default, new AdmissionExtras(Array.Empty<StructureLinkRequest?>())));

        Assert.Empty(await VinculosAsync(s, semVinculos.User.Id));
        Assert.Single(await VinculosAsync(s, comVinculos.User.Id));
        Assert.Empty(await VinculosAsync(s, vazio.User.Id)); // vazio == omitido == nulo
    }

    // ------------------------------------------------------------------ TC-03: estrutura alterada entre a leitura (Identity) e o commit, com barreira entre as duas partes

    [Fact]
    public async Task TC03_unidade_desativada_depois_da_leitura_e_antes_do_commit_o_vinculo_nasce_e_o_acesso_nunca_se_amplia_e_a_reativacao_so_devolve_a_propria_unidade()
    {
        var s = await MontarAsync("b2-tc03a");
        var tenant = s.C.Tenant.TenantId.Value;
        var pausa = new Pausa();
        var email = Email();

        var admissao = ComoAsync(s, s.Ator, sp => Admin(sp, Reais(sp) with { Units = PausaDepoisDoPasso<IBusinessUnitDirectory>.Criar(Reais(sp).Units, "FindOrganizationIdAsync", pausa) })
            .AdmitAsync(s.OrgA, email, "Novo", Role.Attendant, null, default, Vinculos((s.U2, null))));
        await pausa.Chegou.Task;

        // A admissão está dentro da trava de admissão, com a transação aberta, e NÃO toma a trava estrutural; o Tenancy desativa a unidade agora (toma a SUA trava, em OUTRA transação) sem esperar o Identity.
        var admissaoSegura = await TravasDaChaveAsync(UserAdmissionLock.KeyFor(s.C.Tenant.TenantId));
        var estruturalSegura = await TravasDaChaveAsync(StructureLock.KeyFor(s.C.Tenant.TenantId));
        Assert.Equal(1, admissaoSegura.Concedidas); // controle positivo: a conta de pg_locks enxerga a trava da admissão
        Assert.Equal((0, 0), estruturalSegura); // o Identity não pediu a trava estrutural
        var desativacao = MudarSituacaoAsync(s, StructureKind.BusinessUnit, s.U2, false);
        Assert.Same(desativacao, await Task.WhenAny(desativacao, Task.Delay(TimeSpan.FromSeconds(20)))); // não há espera do Tenancy pelo Identity (nem deadlock)
        await desativacao;

        pausa.Liberar.SetResult();
        var emitido = await admissao; // a janela existe: a admissão confirma com a leitura de antes

        var vinculos = await VinculosAsync(s, emitido.User.Id);
        var vinculo = Assert.Single(vinculos);
        Assert.Equal(s.U2, vinculo.BusinessUnitId); // o vínculo existe (não se perdeu) e é o único: nunca a organização inteira
        var escopo = StructureScope.Of(new RequestContext(s.C.Tenant.TenantId, "t", new ActorPrincipal(emitido.User.Id, Guid.NewGuid(), Array.Empty<PermissionGrant>(), null, vinculos.Select(v => new StructureLink(v.OrganizationId, v.BusinessUnitId, v.DepartmentId)))));
        Assert.NotNull(escopo);
        Assert.False(escopo!.Allows(s.OrgA, s.U1, null)); // nenhuma outra unidade
        Assert.False((await GateAsync(s, s.OrgA, s.U2, null)).IsOperational); // a unidade do vínculo está inativa: a estrutura é julgada de novo no consumo
        Assert.Equal("business-unit", (await GateAsync(s, s.OrgA, s.U2, null)).BlockedBy);
        Assert.Equal(1, await EscalarAsync("SELECT count(*) FROM identity.user_organization_grants WHERE tenant_id = @t AND user_id = @u", ("t", tenant), ("u", emitido.User.Id)));

        // Reativação estrutural: o usuário volta a operar SÓ na unidade do próprio vínculo.
        await MudarSituacaoAsync(s, StructureKind.BusinessUnit, s.U2, true);
        Assert.True((await GateAsync(s, s.OrgA, s.U2, null)).IsOperational);
        Assert.True(escopo.Allows(s.OrgA, s.U2, null));
        Assert.False(escopo.Allows(s.OrgA, s.U1, null));
    }

    [Fact]
    public async Task TC03_organizacao_desativada_depois_da_leitura_e_antes_do_commit_o_vinculo_nasce_e_o_gate_da_organizacao_bloqueia()
    {
        var s = await MontarAsync("b2-tc03b");
        var pausa = new Pausa();

        var admissao = ComoAsync(s, s.Ator, sp => Admin(sp, Reais(sp) with { Units = PausaDepoisDoPasso<IBusinessUnitDirectory>.Criar(Reais(sp).Units, "FindOrganizationIdAsync", pausa) })
            .AdmitAsync(s.OrgB, Email(), "Novo", Role.Attendant, null, default, Vinculos((s.U3, null))));
        await pausa.Chegou.Task;
        await MudarSituacaoAsync(s, StructureKind.Organization, s.OrgB, false); // a organização A segue ativa: não é a última
        pausa.Liberar.SetResult();
        var emitido = await admissao;

        var vinculo = Assert.Single(await VinculosAsync(s, emitido.User.Id));
        Assert.Equal((s.OrgB, (Guid?)s.U3), (vinculo.OrganizationId, vinculo.BusinessUnitId));
        var estado = await GateAsync(s, s.OrgB, s.U3, null);
        Assert.False(estado.IsOperational);
        Assert.Equal("organization", estado.BlockedBy);

        await MudarSituacaoAsync(s, StructureKind.Organization, s.OrgB, true);
        Assert.True((await GateAsync(s, s.OrgB, s.U3, null)).IsOperational);
    }

    [Fact]
    public async Task TC03_a_trava_estrutural_do_Tenancy_segura_por_outro_nao_bloqueia_a_admissao_com_vinculos_o_Identity_nao_espera_pelo_Tenancy()
    {
        // A outra metade da prova de que não há aresta de espera entre os dois módulos: com a trava ESTRUTURAL tomada (exclusiva) por outra transação, a admissão com vínculos, que lê a estrutura por contrato, conclui sem esperar.
        var s = await MontarAsync("b2-tc03e");
        await using var conexao = new NpgsqlConnection(banco.ConnectionString);
        await conexao.OpenAsync();
        await using var transacao = await conexao.BeginTransactionAsync();
        await using (var tomar = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@k, 0))", conexao, transacao))
        {
            tomar.Parameters.AddWithValue("k", StructureLock.KeyFor(s.C.Tenant.TenantId));
            await tomar.ExecuteNonQueryAsync();
        }

        Assert.Equal(1, (await TravasDaChaveAsync(StructureLock.KeyFor(s.C.Tenant.TenantId))).Concedidas); // a trava estrutural está tomada de verdade

        var admissao = ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(s.OrgA, Email(), "Novo", Role.Attendant, null, default, Vinculos((s.U1, null))));
        Assert.Same(admissao, await Task.WhenAny(admissao, Task.Delay(TimeSpan.FromSeconds(20)))); // concluiu SEM esperar pela trava estrutural
        var emitido = await admissao;

        Assert.Single(await VinculosAsync(s, emitido.User.Id));
        Assert.Equal(0, (await TravasDaChaveAsync(StructureLock.KeyFor(s.C.Tenant.TenantId))).Esperando); // ninguém ficou na fila dela
        await transacao.RollbackAsync();
    }

    [Fact]
    public async Task TC03_setor_compartilhado_que_deixou_de_atender_a_organizacao_depois_da_leitura_o_vinculo_nasce_e_o_gate_bloqueia_pela_abrangencia()
    {
        var s = await MontarAsync("b2-tc03c");
        var compartilhado = await s.C.ComoAsync(s.C.ContextoDeSistema, async sp =>
        {
            var admin = sp.GetRequiredService<StructureAdminService>();
            var criado = await admin.CreateDepartmentAsync(s.OrgA, null, "Compartilhado", null);
            await admin.SetCoverageAsync(criado.Id, DepartmentCoverageMode.Selected, new[] { new CoverageTarget(s.OrgA, null), new CoverageTarget(s.OrgB, null) });
            return criado.Id;
        });
        Assert.True((await GateAsync(s, s.OrgB, null, compartilhado)).IsOperational);
        var pausa = new Pausa();

        var admissao = ComoAsync(s, s.Ator, sp => Admin(sp, Reais(sp) with { Structure = PausaDepoisDoPasso<IStructureDirectory>.Criar(Reais(sp).Structure, "DepartmentServesAsync", pausa) })
            .AdmitAsync(s.OrgB, Email(), "Novo", Role.Attendant, null, default, Vinculos((null, compartilhado))));
        await pausa.Chegou.Task;
        await ComoAsync(s, s.C.ContextoDeSistema, sp => sp.GetRequiredService<StructureAdminService>().SetCoverageAsync(compartilhado, DepartmentCoverageMode.Selected, new[] { new CoverageTarget(s.OrgA, null) })); // deixa de atender B
        pausa.Liberar.SetResult();
        var emitido = await admissao;

        var vinculo = Assert.Single(await VinculosAsync(s, emitido.User.Id));
        Assert.Equal(compartilhado, vinculo.DepartmentId);
        var estado = await GateAsync(s, s.OrgB, null, compartilhado);
        Assert.False(estado.IsOperational);
        Assert.Equal("coverage", estado.BlockedBy);
    }

    [Fact]
    public async Task TC03_desativacao_da_estrutura_e_a_admissao_na_ordem_inversa_a_admissao_confirma_o_vinculo_para_a_estrutura_ja_inativa_sem_ampliar()
    {
        // A trava de admissão está tomada por outro; a unidade é desativada ENQUANTE a admissão espera (o Tenancy não espera o Identity); ao liberar, a admissão lê a unidade já inativa. A regra atual não recusa o vínculo para estrutura inativa (a do vínculo avulso também não): o vínculo nasce e o gate bloqueia.
        var s = await MontarAsync("b2-tc03d");
        var (segurando, liberar) = await SegurarTravaAsync(s);
        var admissao = ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(s.OrgA, Email(), "Novo", Role.Attendant, null, default, Vinculos((s.U2, null))));
        await AguardarEsperasPorTravaAsync(1);
        Assert.False(admissao.IsCompleted);

        await MudarSituacaoAsync(s, StructureKind.BusinessUnit, s.U2, false); // não é bloqueada pela espera do Identity pela trava de admissão
        liberar.SetResult();
        await segurando;
        var emitido = await admissao;

        Assert.Equal(s.U2, Assert.Single(await VinculosAsync(s, emitido.User.Id)).BusinessUnitId);
        Assert.False((await GateAsync(s, s.OrgA, s.U2, null)).IsOperational);
    }

    // ------------------------------------------------------------------ TC-04: autoridade perdida entre a requisição e a trava

    [Fact]
    public async Task TC04_admissao_com_vinculos_com_a_autoridade_perdida_antes_da_trava_nao_grava_nada_e_a_negacao_e_auditada()
    {
        var s = await MontarAsync("b2-tc04a");
        var (responsavel, contexto) = await InteiroAsync(s);
        var tenant = s.C.Tenant.TenantId.Value;
        var email = Email();

        var (segurando, liberar) = await SegurarTravaAsync(s);
        var requisicao = ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(s.OrgA, email, "Novo", Role.Attendant, null, default, Vinculos((s.U1, null))));
        await AguardarEsperasPorTravaAsync(1);
        Assert.False(requisicao.IsCompleted, "a admissão deveria estar parada na trava de admissão");

        await RemoverConcessaoDiretoAsync(s, responsavel.Id, s.OrgA); // a autoridade cai ENQUANTO a requisição espera
        var depoisDaMudanca = await FotografiaAsync(tenant);
        liberar.SetResult();
        await segurando;

        await Assert.ThrowsAsync<AccessDeniedException>(() => requisicao);
        Assert.Equal(depoisDaMudanca, await FotografiaAsync(tenant)); // a admissão não gravou NADA: usuário, concessão, vínculo, token, evento
        Assert.Equal(0, await UsuariosComEmailAsync(tenant, email));
        await EntregarAuditoriaAsync(s);
        Assert.Contains(await s.C.AuditoriaAsync("identity.user.admit"), e => e.Outcome == AuditOutcome.Denied && e.ActorUserId == responsavel.Id);
        Assert.DoesNotContain(await s.C.AuditoriaAsync("identity.user.admit"), e => e.Outcome == AuditOutcome.Success);
    }

    [Fact]
    public async Task TC04_a_abrangencia_do_restrito_trocada_antes_da_trava_nega_o_vinculo_que_antes_estava_dentro()
    {
        var s = await MontarAsync("b2-tc04b");
        var (restrito, contexto) = await RestritoAsync(s, new StructureLink(s.OrgA, s.U1, null)); // a requisição chega com U1
        var tenant = s.C.Tenant.TenantId.Value;
        var email = Email();

        var (segurando, liberar) = await SegurarTravaAsync(s);
        var requisicao = ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(s.OrgA, email, "Novo", Role.Attendant, null, default, Vinculos((s.U1, null))));
        await AguardarEsperasPorTravaAsync(1);

        await RemoverVinculosDiretoAsync(s, restrito.Id);
        await AdicionarVinculoDiretoAsync(s, restrito.Id, s.OrgA, s.U2, null); // agora só alcança U2
        liberar.SetResult();
        await segurando;

        await Assert.ThrowsAsync<AccessDeniedException>(() => requisicao);
        Assert.Equal(0, await UsuariosComEmailAsync(tenant, email));
    }

    [Fact]
    public async Task TC04_concessao_de_perfil_com_vinculos_com_a_autoridade_perdida_antes_da_trava_nao_grava_nada()
    {
        var s = await MontarAsync("b2-tc04c");
        var (responsavel, contexto) = await InteiroAsync(s);
        var tenant = s.C.Tenant.TenantId.Value;

        var (segurando, liberar) = await SegurarTravaAsync(s);
        var requisicao = ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgA, s.Alvo.Id, Role.User, default, null, Vinculos((s.U1, null)).StructureLinks));
        await AguardarEsperasPorTravaAsync(1);
        await RemoverConcessaoDiretoAsync(s, responsavel.Id, s.OrgA);
        var depoisDaMudanca = await FotografiaAsync(tenant);
        liberar.SetResult();
        await segurando;

        await AssertNegadoAsync(requisicao); // sem a concessão o responsável nem enxerga o alvo: 404 (ou 403), nunca sucesso
        Assert.Equal(depoisDaMudanca, await FotografiaAsync(tenant));
        Assert.Equal(0, await VinculosDoUsuarioAsync(tenant, s.Alvo.Id));
        Assert.Equal(Role.Attendant.ToString(), await TextoAsync($"SELECT role::text FROM identity.user_organization_grants WHERE tenant_id = @t AND organization_id = '{s.OrgA}' AND user_id = '{s.Alvo.Id}'", tenant)); // o perfil do alvo não mudou
    }

    // ------------------------------------------------------------------ TC-05: o alcance é decidido SOB a trava, no estado de agora

    [Fact]
    public async Task TC05_o_restrito_concede_perfil_se_apoiando_no_vinculo_que_o_alvo_tinha_mas_o_vinculo_e_removido_antes_da_trava_e_o_resultado_seria_a_organizacao_inteira()
    {
        var s = await MontarAsync("b2-tc05");
        var (_, restrito) = await RestritoAsync(s, new StructureLink(s.OrgA, s.U1, null));
        var tenant = s.C.Tenant.TenantId.Value;
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(s.Alvo.Id, s.OrgA, s.U1, null)); // dentro da abrangência do restrito: ele pode reatribuir o perfil sem enviar vínculos
        var perfilAntes = await TextoAsync("SELECT string_agg(role::text, ',') FROM identity.user_organization_grants WHERE tenant_id = @t AND organization_id IS NOT NULL AND user_id = '" + s.Alvo.Id + "'", tenant);

        var (segurando, liberar) = await SegurarTravaAsync(s);
        var requisicao = ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgA, s.Alvo.Id, Role.User));
        await AguardarEsperasPorTravaAsync(1);

        await RemoverVinculosDiretoAsync(s, s.Alvo.Id); // "outro administrador" já confirmou a remoção do último vínculo: o alvo voltou à organização inteira
        liberar.SetResult();
        await segurando;

        await Assert.ThrowsAsync<AccessDeniedException>(() => requisicao); // decidido sobre o estado de agora: o resultado seria a organização inteira, que um restrito não concede
        Assert.Equal(perfilAntes, await TextoAsync("SELECT string_agg(role::text, ',') FROM identity.user_organization_grants WHERE tenant_id = @t AND organization_id IS NOT NULL AND user_id = '" + s.Alvo.Id + "'", tenant));
        Assert.Equal(0, await VinculosDoUsuarioAsync(tenant, s.Alvo.Id));
    }

    [Fact]
    public async Task TC05_remocao_e_adicao_concorrentes_de_vinculos_sao_serializadas_e_o_resultado_final_e_sempre_um_dos_dois_estados_validos()
    {
        var s = await MontarAsync("b2-tc05b");
        var (_, restrito) = await RestritoAsync(s, new StructureLink(s.OrgA, s.U1, null));
        var tenant = s.C.Tenant.TenantId.Value;
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(s.Alvo.Id, s.OrgA, s.U1, null));
        var vinculo = (await VinculosAsync(s, s.Alvo.Id)).Single();

        // Duas requisições presas na mesma trava: o administrador da organização inteira remove o último vínculo; o restrito reatribui o perfil com o vínculo da própria unidade.
        var (segurando, liberar) = await SegurarTravaAsync(s);
        var remocao = ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserStructureLinkService>().RemoveAsync(s.Alvo.Id, vinculo.Id, default, new SensitiveInput(true, "reorganizacao")));
        var concessao = ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgA, s.Alvo.Id, Role.User, default, null, Vinculos((s.U1, null)).StructureLinks));
        await AguardarEsperasPorTravaAsync(2);
        liberar.SetResult();
        await segurando;
        var resultado = await Record.ExceptionAsync(() => concessao);
        await remocao; // sempre tem sucesso: quem a faz tem a organização inteira

        // E071-06-01: o resultado depende da ordem (as duas são serializadas e a abrangência ANTERIOR do alvo é a de agora). Concessão antes da remoção: o alvo estava inteiro na unidade do restrito, a concessão vale e a remoção a seguir
        // (decisão de quem tem a organização inteira) devolve a organização inteira. Remoção antes da concessão: o alvo voltou à organização inteira, que o restrito não alcança (nem transforma ao reenviar o vínculo): negado, o perfil não muda.
        Assert.Equal(0, await VinculosDoUsuarioAsync(tenant, s.Alvo.Id));
        var perfil = await TextoAsync("SELECT role::text FROM identity.user_organization_grants WHERE tenant_id = @t AND user_id = '" + s.Alvo.Id + "' AND organization_id = '" + s.OrgA + "'", tenant);
        if (resultado is null)
        {
            Assert.Equal(Role.User.ToString(), perfil);
        }
        else
        {
            Assert.IsType<AccessDeniedException>(resultado);
            Assert.Equal(Role.Attendant.ToString(), perfil);
        }
    }

    // ------------------------------------------------------------------ TC-06: vagas

    [Fact]
    public async Task TC06_duas_admissoes_com_vinculos_disputando_a_ultima_vaga_exatamente_uma_sucede_e_nao_sobra_vinculo_da_outra()
    {
        var s = await MontarAsync("b2-tc06");
        var tenant = s.C.Tenant.TenantId.Value;
        await s.C.ComoAsync(s.C.ContextoDeSistema, sp => sp.GetRequiredService<IUserAdminStore>().SetPolicyAsync(s.C.Tenant.TenantId, 2, true, DateTimeOffset.UtcNow, default)); // o Alvo ocupa uma; sobra uma
        var emailA = Email();
        var emailB = Email();

        var (segurando, liberar) = await SegurarTravaAsync(s);
        var a = ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(s.OrgA, emailA, "A", Role.Attendant, null, default, Vinculos((s.U1, null))));
        var b = ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(s.OrgA, emailB, "B", Role.Attendant, null, default, Vinculos((s.U2, null))));
        await AguardarEsperasPorTravaAsync(2);
        liberar.SetResult();
        await segurando;
        var resultados = await Task.WhenAll(Tentar(a), Tentar(b));

        Assert.Equal(1, resultados.Count(r => r is null));
        Assert.Equal(1, resultados.Count(r => r is UserLimitReachedException));
        var vencedor = resultados[0] is null ? emailA : emailB;
        var perdedor = resultados[0] is null ? emailB : emailA;
        Assert.Equal(1, await UsuariosComEmailAsync(tenant, vencedor));
        Assert.Equal(0, await UsuariosComEmailAsync(tenant, perdedor));
        Assert.Equal(1, await EscalarAsync("SELECT count(*) FROM identity.user_structure_links WHERE tenant_id = @t AND user_id <> @alvo", ("t", tenant), ("alvo", s.Alvo.Id))); // só o do vencedor
    }

    private static async Task AssertNegadoAsync(Task tarefa)
    {
        var ex = await Record.ExceptionAsync(() => tarefa);
        Assert.True(ex is AccessDeniedException or IdentityResourceNotFoundException, $"esperado negação (403 ou 404), veio {ex?.GetType().Name ?? "sucesso"}");
    }

    private static async Task<Exception?> Tentar<T>(Task<T> tarefa)
    {
        try
        {
            await tarefa;
            return null;
        }
        catch (Exception ex)
        {
            return ex;
        }
    }

    // ------------------------------------------------------------------ TC-07: último administrador, inclusive o caminho local

    [Fact]
    public async Task TC07_duas_desativacoes_simultaneas_dos_dois_ultimos_administradores_uma_sucede_e_a_outra_e_desfeita()
    {
        var s = await MontarAsync("b2-tc07");
        var tenant = s.C.Tenant;
        var admin1 = await banco.CriarAdministradorDoTenantAsync(tenant);
        var admin2 = await banco.CriarAdministradorDoTenantAsync(tenant);

        var (segurando, liberar) = await SegurarTravaAsync(s);
        var d1 = ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().DeactivateAsync(admin1.Id));
        var d2 = ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().DeactivateAsync(admin2.Id));
        await AguardarEsperasPorTravaAsync(2);
        liberar.SetResult();
        await segurando;
        var resultados = await Task.WhenAll(Tentar(d1), Tentar(d2));

        Assert.Equal(1, resultados.Count(r => r is null));
        Assert.Equal(1, resultados.Count(r => r is LastAdministratorException));
        Assert.Equal(1, await EscalarAsync("SELECT count(*) FROM identity.users WHERE tenant_id = @t AND status = 'Active' AND id IN (@a, @b)", ("t", tenant.TenantId.Value), ("a", admin1.Id), ("b", admin2.Id)));
    }

    [Fact]
    public async Task TC07_o_caminho_local_nao_alcanca_o_escopo_do_tenant_revogar_a_concessao_da_organizacao_de_um_administrador_do_tenant_nao_o_remove_nem_o_deixa_sem_administrador()
    {
        var s = await MontarAsync("b2-tc07b");
        var admin = await banco.CriarAdministradorDoTenantAsync(s.C.Tenant); // o ÚNICO administrador utilizável do tenant
        await ConcederDiretoAsync(s, admin.Id, s.OrgA, Role.Attendant);

        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().RevokeRoleAsync(s.OrgA, admin.Id));

        Assert.Equal(1, await EscalarAsync("SELECT count(*) FROM identity.user_organization_grants WHERE tenant_id = @t AND user_id = @u AND organization_id IS NULL AND role = 'OrganizationAdmin'", ("t", s.C.Tenant.TenantId.Value), ("u", admin.Id)));
        Assert.Equal(0, await EscalarAsync("SELECT count(*) FROM identity.user_organization_grants WHERE tenant_id = @t AND user_id = @u AND organization_id IS NOT NULL", ("t", s.C.Tenant.TenantId.Value), ("u", admin.Id)));
        await Assert.ThrowsAsync<LastAdministratorException>(() => ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().DeactivateAsync(admin.Id))); // e o único continua protegido pelo caminho global
    }

    // ------------------------------------------------------------------ TC-09: atomicidade da admissão com vínculos e ajustes (falha injetada depois de cada passo)

    private static AdmissionExtras VinculosEAjustes(Cena s) => new(
        new List<StructureLinkRequest?> { new(s.U1, null), new(s.U2, null) },
        new List<AdmissionOverrideRequest?> { new(Permission.QueueSupervise, OverrideEffect.Grant, Motivo), new(Permission.ChannelRead, OverrideEffect.Deny, Motivo) },
        Confirmed: true);

    [Theory]
    [InlineData("Users.AddAsync")]
    [InlineData("Links.AddAsync")]
    [InlineData("Store.AddOverrideAsync")]
    [InlineData("Auth.AddPasswordResetTokenAsync")]
    [InlineData("Store.AddPendingAuditAsync")]
    public async Task TC09_admissao_com_vinculos_e_ajustes_com_falha_depois_de_cada_passo_nao_deixa_usuario_concessao_vinculo_ajuste_token_nem_evento(string ponto)
    {
        var s = await MontarAsync("b2-tc09a");
        var tenant = s.C.Tenant.TenantId.Value;
        var email = Email();
        var antes = await FotografiaAsync(tenant);

        await Assert.ThrowsAsync<FundacaoDeSegurancaB1Tests.FalhaInjetadaException>(() => ComoAsync(s, s.Ator, sp =>
            Admin(sp, ComFalhaEm(Reais(sp), ponto)).AdmitAsync(s.OrgA, email, "Novo", Role.Attendant, null, default, VinculosEAjustes(s))));

        Assert.Equal(antes, await FotografiaAsync(tenant));
        Assert.Equal(0, await UsuariosComEmailAsync(tenant, email));
    }

    [Theory]
    [InlineData("Grants.AddAsync")]
    [InlineData("Links.AddAsync")]
    [InlineData("Store.AddPendingAuditAsync")]
    public async Task TC09_concessao_de_perfil_com_vinculos_com_falha_depois_de_cada_passo_nao_deixa_perfil_vinculo_nem_evento(string ponto)
    {
        var s = await MontarAsync("b2-tc09b");
        var tenant = s.C.Tenant.TenantId.Value;
        var antes = await FotografiaAsync(tenant);

        await Assert.ThrowsAsync<FundacaoDeSegurancaB1Tests.FalhaInjetadaException>(() => ComoAsync(s, s.Ator, sp =>
            Admin(sp, ComFalhaEm(Reais(sp), ponto)).SetRoleAsync(s.OrgB, s.Alvo.Id, Role.User, default, new SensitiveAudit("identity.user.role.change.confirmed", "mudanca-de-funcao"), Vinculos((s.U3, null)).StructureLinks)));

        Assert.Equal(antes, await FotografiaAsync(tenant));
    }

    [Fact]
    public async Task TC09_a_admissao_com_vinculos_e_ajustes_com_sucesso_deixa_os_eventos_de_detalhe_pela_outbox_com_os_nomes_dos_avulsos()
    {
        var s = await MontarAsync("b2-tc09c");
        var tenant = s.C.Tenant.TenantId.Value;
        var antes = await OutboxPorOperacaoAsync(tenant);

        var emitido = await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(s.OrgA, Email(), "Novo", Role.Attendant, null, default, VinculosEAjustes(s)));

        var depois = await OutboxPorOperacaoAsync(tenant);
        long Delta(string operacao) => depois.GetValueOrDefault(operacao) - antes.GetValueOrDefault(operacao);
        Assert.Equal(1, Delta("identity.user.admit"));
        Assert.Equal(2, Delta("identity.structure-link.add"));
        Assert.Equal(1, Delta("identity.permission.override.set.grant"));
        Assert.Equal(1, Delta("identity.permission.override.set.deny"));
        Assert.Equal(2, Delta("identity.user.permission.set.confirmed")); // um por ajuste, com o código do motivo
        Assert.Equal(2, await VinculosDoUsuarioAsync(tenant, emitido.User.Id));
        Assert.Equal(2, await EscalarAsync("SELECT count(*) FROM identity.user_permission_overrides WHERE tenant_id = @t AND user_id = @u", ("t", tenant), ("u", emitido.User.Id)));

        // Entregue à trilha: a mesma obrigação, com o ator ORIGINAL.
        await EntregarAuditoriaAsync(s);
        var admissao = Assert.Single(await s.C.AuditoriaAsync("identity.user.admit", emitido.User.Id.ToString()), e => e.Outcome == AuditOutcome.Success);
        Assert.Equal(s.Ator.Principal!.UserId, admissao.ActorUserId);
    }

    // ------------------------------------------------------------------ Ajustes na admissão: autoridade

    [Fact]
    public async Task Ajustes_na_admissao_exigem_UserPermissionManage_e_so_concedem_o_que_o_responsavel_tem_e_nada_fica_gravado_na_recusa()
    {
        var s = await MontarAsync("b2-ajustes");
        var tenant = s.C.Tenant.TenantId.Value;

        // Um responsável com cadastro de usuários mas SEM UserPermissionManage (delegação individual a um Supervisor).
        var supervisor = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Manager);
        foreach (var p in new[] { Permission.UserManage, Permission.UserRead })
        {
            await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(supervisor.Id, s.OrgA, p, OverrideEffect.Grant, default, new SensitiveAudit("identity.user.permission.set.confirmed", Motivo)));
        }

        var perfis = RolePermissions.Expand(Role.Manager, s.OrgA).Select(g => g).Concat(new[] { new PermissionGrant(Permission.UserManage, s.OrgA), new PermissionGrant(Permission.UserRead, s.OrgA) }).ToArray();
        var contexto = PostgresFixture.ContextoDeUsuario(s.C.Tenant, supervisor.Id, perfis);
        var extras = new AdmissionExtras(null, new List<AdmissionOverrideRequest?> { new(Permission.QueueRead, OverrideEffect.Deny, Motivo) }, true);
        var antes = await FotografiaAsync(tenant);

        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(s.OrgA, Email(), "Novo", Role.User, null, default, extras)));

        Assert.Equal(antes, await FotografiaAsync(tenant));

        // E quem TEM UserPermissionManage não concede o que não tem: o administrador de organização não tem as permissões só do tenant (e elas não são personalizáveis na organização).
        var (_, inteiro) = await InteiroAsync(s);
        var antes2 = await FotografiaAsync(tenant);
        await Assert.ThrowsAsync<IdentityValidationException>(() => ComoAsync(s, inteiro, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(s.OrgA, Email(), "Novo", Role.User, null, default,
            new AdmissionExtras(null, new List<AdmissionOverrideRequest?> { new(Permission.AuditRead, OverrideEffect.Grant, Motivo) }, true))));
        Assert.Equal(antes2, await FotografiaAsync(tenant));
    }

    // ------------------------------------------------------------------ TC-11: revogação local, vínculos órfãos

    [Fact]
    public async Task TC11_revogar_a_organizacao_preserva_as_demais_a_situacao_cadastral_e_as_sessoes_e_remove_os_vinculos_orfaos_com_auditoria()
    {
        var s = await MontarAsync("b2-tc11");
        var tenant = s.C.Tenant.TenantId.Value;
        await ConcederDiretoAsync(s, s.Alvo.Id, s.OrgB, Role.Attendant);
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(s.Alvo.Id, s.OrgA, s.U1, null));
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(s.Alvo.Id, s.OrgA, s.U2, null));
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(s.Alvo.Id, s.OrgB, s.U3, null));
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(s.Alvo.Id, s.OrgA, Permission.QueueRead, OverrideEffect.Deny));
        await s.C.ComoAsync(null, sp => sp.GetRequiredService<AuthenticationService>().LoginAsync(s.Alvo.TenantSlug, s.Alvo.Email, s.Alvo.Senha));
        var antes = await OutboxPorOperacaoAsync(tenant);

        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().RevokeRoleAsync(s.OrgA, s.Alvo.Id));

        Assert.Equal(1, await EscalarAsync("SELECT count(*) FROM identity.user_organization_grants WHERE tenant_id = @t AND user_id = @u", ("t", tenant), ("u", s.Alvo.Id))); // só a de B
        Assert.Equal(1, await EscalarAsync("SELECT count(*) FROM identity.user_organization_grants WHERE tenant_id = @t AND user_id = @u AND organization_id = @o", ("t", tenant), ("u", s.Alvo.Id), ("o", s.OrgB)));
        Assert.Equal(0, await EscalarAsync("SELECT count(*) FROM identity.user_permission_overrides WHERE tenant_id = @t AND user_id = @u", ("t", tenant), ("u", s.Alvo.Id)));
        var restantes = await VinculosAsync(s, s.Alvo.Id);
        Assert.Equal(s.OrgB, Assert.Single(restantes).OrganizationId); // os de A saíram junto; o de B, não
        Assert.Equal("Active", await TextoAsync("SELECT status::text FROM identity.users WHERE id = '" + s.Alvo.Id + "' AND tenant_id = @t", tenant)); // a situação cadastral global não muda
        Assert.Equal(1, await EscalarAsync("SELECT count(*) FROM identity.sessions WHERE tenant_id = @t AND user_id = @u AND revoked_at IS NULL", ("t", tenant), ("u", s.Alvo.Id))); // revogação LOCAL não derruba sessões

        var depois = await OutboxPorOperacaoAsync(tenant);
        Assert.Equal(1, depois.GetValueOrDefault("identity.grant.revoke") - antes.GetValueOrDefault("identity.grant.revoke"));
        Assert.Equal(2, depois.GetValueOrDefault("identity.structure-link.remove") - antes.GetValueOrDefault("identity.structure-link.remove")); // um por vínculo órfão
    }

    [Fact]
    public async Task TC11_quem_ainda_tem_acesso_de_escopo_do_tenant_mantem_os_vinculos_da_organizacao_revogada_porque_eles_ainda_o_restringem_la()
    {
        var s = await MontarAsync("b2-tc11b");
        var tenant = s.C.Tenant.TenantId.Value;
        await ConcederDiretoAsync(s, s.Alvo.Id, null, Role.User); // o alvo também tem uma concessão de escopo do tenant
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(s.Alvo.Id, s.OrgA, s.U1, null));

        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().RevokeRoleAsync(s.OrgA, s.Alvo.Id));

        Assert.Equal(1, await VinculosDoUsuarioAsync(tenant, s.Alvo.Id)); // remover o vínculo AMPLIARIA o acesso dele em A pela concessão do tenant
    }

    [Fact]
    public async Task TC11_o_restrito_so_revoga_quem_esta_inteiro_dentro_da_propria_abrangencia()
    {
        var s = await MontarAsync("b2-tc11c");
        var (_, restrito) = await RestritoAsync(s, new StructureLink(s.OrgA, s.U1, null));
        var dentro = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant);
        var fora = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant);
        var inteira = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant); // sem vínculos: organização inteira
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(dentro.Id, s.OrgA, s.U1, null));
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(fora.Id, s.OrgA, s.U2, null));
        var tenant = s.C.Tenant.TenantId.Value;

        foreach (var negado in new[] { fora, inteira })
        {
            var antes = await FotografiaAsync(tenant);
            await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().RevokeRoleAsync(s.OrgA, negado.Id)));
            Assert.Equal(antes, await FotografiaAsync(tenant));
        }

        await ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().RevokeRoleAsync(s.OrgA, dentro.Id));
        Assert.Equal(0, await ConcessoesDoUsuarioAsync(tenant, dentro.Id));
        Assert.Equal(0, await VinculosDoUsuarioAsync(tenant, dentro.Id));
    }

    // ------------------------------------------------------------------ TC-12: perfil em outra organização sem consumir vaga

    [Fact]
    public async Task TC12_usuario_existente_recebe_perfil_e_vinculos_em_outra_organizacao_sem_consumir_vaga_nem_com_o_limite_esgotado()
    {
        var s = await MontarAsync("b2-tc12");
        var tenant = s.C.Tenant.TenantId.Value;
        await s.C.ComoAsync(s.C.ContextoDeSistema, sp => sp.GetRequiredService<IUserAdminStore>().SetPolicyAsync(s.C.Tenant.TenantId, 1, true, DateTimeOffset.UtcNow, default)); // o limite é 1 e o Alvo já ocupa
        var antes = await s.C.ComoAsync(s.Ator, sp => sp.GetRequiredService<UserAdminService>().GetUsageAsync());
        Assert.Equal(1, antes.SeatsUsed);
        Assert.Equal(0, antes.Available);

        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgB, s.Alvo.Id, Role.User, default, new SensitiveAudit("identity.user.role.change.confirmed", "mudanca-de-funcao"), Vinculos((s.U3, null)).StructureLinks));

        var depois = await s.C.ComoAsync(s.Ator, sp => sp.GetRequiredService<UserAdminService>().GetUsageAsync());
        Assert.Equal(1, depois.SeatsUsed); // nenhuma vaga nova
        Assert.Equal(2, await ConcessoesDoUsuarioAsync(tenant, s.Alvo.Id));
        Assert.Equal(s.OrgB, Assert.Single(await VinculosAsync(s, s.Alvo.Id)).OrganizationId);

        // Controle: um INGRESSO (admissão) com o limite esgotado é recusado (409), e nada fica gravado.
        await Assert.ThrowsAsync<UserLimitReachedException>(() => ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(s.OrgA, Email(), "Novo", Role.Attendant, null, default, Vinculos((s.U1, null)))));
    }

    [Fact]
    public async Task TC12_o_restrito_da_organizacao_B_concede_perfil_a_quem_ja_e_do_tenant_enviando_vinculos_dentro_da_propria_abrangencia()
    {
        var s = await MontarAsync("b2-tc12b");
        var restritoB = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgB, Role.OrganizationAdmin);
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(restritoB.Id, s.OrgB, s.U3, null));
        var contexto = new RequestContext(s.C.Tenant.TenantId, "teste-integracao", new ActorPrincipal(restritoB.Id, Guid.NewGuid(), RolePermissions.Expand(Role.OrganizationAdmin, s.OrgB).ToArray(), null, new[] { new StructureLink(s.OrgB, s.U3, null) }));
        var usuarioDeB = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgB, Role.Attendant);
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(usuarioDeB.Id, s.OrgB, s.U3, null));

        // O alvo (de B, dentro da unidade do restrito) recebe um perfil na organização B de novo? Sem vínculos novos o resultado continua dentro (o alvo já está em U3).
        await ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgB, usuarioDeB.Id, Role.User));
        Assert.Equal(Role.User.ToString(), await TextoAsync("SELECT role::text FROM identity.user_organization_grants WHERE tenant_id = @t AND organization_id = '" + s.OrgB + "' AND user_id = '" + usuarioDeB.Id + "'", s.C.Tenant.TenantId.Value));
    }

    // ------------------------------------------------------------------ TC-13: isolamento entre tenants

    [Fact]
    public async Task TC13_o_administrador_de_outro_tenant_nao_alcanca_organizacao_usuario_nem_unidade_de_outro_tenant_pelas_rotas_novas()
    {
        var a = await MontarAsync("b2-tc13a");
        var b = await MontarAsync("b2-tc13b");
        var tenantA = a.C.Tenant.TenantId.Value;
        var antesA = await FotografiaAsync(tenantA);
        var antesB = await FotografiaAsync(b.C.Tenant.TenantId.Value);

        // O ator de B, nas coisas de A: a organização de A não existe para ele.
        await Assert.ThrowsAsync<IdentityResourceNotFoundException>(() => ComoAsync(b, b.Ator, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(a.OrgA, Email(), "X", Role.Attendant, null, default, Vinculos((a.U1, null)))));
        // O usuário de A não existe para ele (404), com ou sem vínculos.
        await Assert.ThrowsAsync<IdentityResourceNotFoundException>(() => ComoAsync(b, b.Ator, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(b.OrgA, a.Alvo.Id, Role.User, default, null, Vinculos((b.U1, null)).StructureLinks)));
        // A unidade de A, na própria organização de B: não existe para o tenant B (validação, sem vazar nada sobre A).
        await Assert.ThrowsAsync<IdentityValidationException>(() => ComoAsync(b, b.Ator, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(b.OrgA, Email(), "X", Role.Attendant, null, default, Vinculos((a.U1, null)))));
        // A unidade de OUTRA organização do mesmo tenant: recusada também.
        await Assert.ThrowsAsync<IdentityValidationException>(() => ComoAsync(b, b.Ator, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(b.OrgA, Email(), "X", Role.Attendant, null, default, Vinculos((b.U3, null)))));

        Assert.Equal(antesA, await FotografiaAsync(tenantA));
        Assert.Equal(antesB, await FotografiaAsync(b.C.Tenant.TenantId.Value));
    }

    // ------------------------------------------------------------------ R5: operação global só por quem alcança TODO o acesso do alvo na organização

    public static TheoryData<string> OperacoesGlobais => new() { "atualizar-dados", "desativar", "redefinir-senha", "revogar-sessoes", "revogar-perfil" };

    private static Task ExecutarGlobalAsync(string operacao, Cena s, RequestContext contexto, Guid alvo) => operacao switch
    {
        "atualizar-dados" => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().UpdateProfileAsync(alvo, Email(), "Nome novo")),
        "desativar" => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().DeactivateAsync(alvo)),
        "redefinir-senha" => ComoAsync(s, contexto, sp => sp.GetRequiredService<PasswordService>().IssueResetAsync(s.OrgA, alvo)),
        "revogar-sessoes" => ComoAsync(s, contexto, sp => sp.GetRequiredService<PasswordService>().RevokeUserSessionsAsync(s.OrgA, alvo)),
        "revogar-perfil" => ComoAsync(s, contexto, sp => sp.GetRequiredService<UserAdminService>().RevokeRoleAsync(s.OrgA, alvo)),
        _ => throw new ArgumentException(operacao),
    };

    [Theory]
    [MemberData(nameof(OperacoesGlobais))]
    public async Task R5_o_restrito_a_unidade_so_faz_operacao_global_sobre_quem_esta_inteiro_na_unidade_dele_e_nada_vaza_nos_negados(string operacao)
    {
        var s = await MontarAsync("b2-r5-" + operacao);
        var tenant = s.C.Tenant.TenantId.Value;
        var (_, restrito) = await RestritoAsync(s, new StructureLink(s.OrgA, s.U1, null));
        var naUnidade = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant);
        var emOutra = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant);
        var emAmbas = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant);
        var inteira = s.Alvo; // sem vínculos: a organização inteira
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(naUnidade.Id, s.OrgA, s.U1, null));
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(emOutra.Id, s.OrgA, s.U2, null));
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(emAmbas.Id, s.OrgA, s.U1, null));
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(emAmbas.Id, s.OrgA, s.U2, null));

        foreach (var negado in new[] { emOutra, emAmbas, inteira })
        {
            var antes = await FotografiaAsync(tenant);
            await Assert.ThrowsAsync<AccessDeniedException>(() => ExecutarGlobalAsync(operacao, s, restrito, negado.Id));
            Assert.Equal(antes, await FotografiaAsync(tenant));
        }

        await ExecutarGlobalAsync(operacao, s, restrito, naUnidade.Id); // a única que cabe inteira na abrangência dele
    }

    [Theory]
    [MemberData(nameof(OperacoesGlobais))]
    public async Task R5_controle_o_administrador_da_organizacao_inteira_faz_a_mesma_operacao_sobre_qualquer_um(string operacao)
    {
        var s = await MontarAsync("b2-r5c-" + operacao);
        var (_, inteiro) = await InteiroAsync(s);
        var emOutra = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant);
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(emOutra.Id, s.OrgA, s.U2, null));

        await ExecutarGlobalAsync(operacao, s, inteiro, emOutra.Id);
    }

    [Fact]
    public async Task R5_o_restrito_nao_emite_nem_cancela_o_primeiro_acesso_de_um_pendente_fora_da_abrangencia()
    {
        var s = await MontarAsync("b2-r5p");
        var (_, restrito) = await RestritoAsync(s, new StructureLink(s.OrgA, s.U1, null));
        var (_, inteiro) = await InteiroAsync(s);
        var pendenteFora = (await ComoAsync(s, inteiro, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(s.OrgA, Email(), "Fora", Role.Attendant, null, default, Vinculos((s.U2, null))))).User.Id;
        var pendenteDentro = (await ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().AdmitAsync(s.OrgA, Email(), "Dentro", Role.Attendant, null, default, Vinculos((s.U1, null))))).User.Id;

        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().IssueFirstAccessAsync(pendenteFora)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().CancelTokenAsync(pendenteFora)));
        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().CancelAdmissionAsync(pendenteFora)));

        var novoToken = await ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().IssueFirstAccessAsync(pendenteDentro)); // o que ele mesmo admitiu, dentro da unidade
        Assert.False(string.IsNullOrEmpty(novoToken.Token));
        await ComoAsync(s, restrito, sp => sp.GetRequiredService<UserAdminService>().CancelAdmissionAsync(pendenteDentro));
    }

    // ------------------------------------------------------------------ D07.1-1: o Supervisor supervisiona e não opera atendimento por padrão (cenários com os serviços reais)

    /// <summary>As permissões EFETIVAS que a sessão do usuário carregaria (perfil + ajustes persistidos), como o SessionAuthenticator calcula.</summary>
    private async Task<RequestContext> ContextoEfetivoAsync(Cena s, Guid usuario)
    {
        var detalhe = await s.C.ComoAsync(s.C.ContextoDeSistema, sp => sp.GetRequiredService<IUserAdminStore>().GetDetailAsync(usuario, DateTimeOffset.UtcNow, default));
        return PostgresFixture.ContextoDeUsuario(s.C.Tenant, usuario, EffectivePermissions.Compute(detalhe!.Grants, detalhe.Overrides).ToArray());
    }

    [Fact]
    public async Task D07_1_1_cenarios_do_Supervisor_le_e_supervisiona_nao_opera_sem_concessao_opera_com_ela_e_ninguem_ganhou_permissao()
    {
        var s = await MontarAsync("b2-d0711");
        var tenant = s.C.Tenant.TenantId.Value;
        var supervisor = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Manager);
        var atendente = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.Attendant);
        var admin = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.OrganizationAdmin);
        var conversa1 = (await s.C.EntrarAsync("cliente-d0711-1", "preciso de ajuda")).SessionId;
        var conversa2 = (await s.C.EntrarAsync("cliente-d0711-2", "outra dúvida")).SessionId;
        var ctxSupervisor = await ContextoEfetivoAsync(s, supervisor.Id);

        // Cenário 1 (leitura): o Supervisor enxerga a conversa e lista as sessões (ConversationRead).
        Assert.NotNull(await s.C.SessaoAsync(conversa1, ctxSupervisor));
        Assert.Contains((await s.C.ListarSessoesAsync(ctxSupervisor)).Items, x => x.Id == conversa1);

        // Cenário 2 (operar sem a concessão): encerrar/assumir exige ConversationManage: negado, e a conversa segue aberta.
        await Assert.ThrowsAsync<AccessDeniedException>(() => s.C.EncerrarSessaoAsync(conversa1, ctxSupervisor));
        Assert.NotEqual("Closed", (await s.C.SessaoAsync(conversa1, s.C.ContextoDeSistema))!.Status.ToString());

        // Cenário 3 (controles): o Atendente e o Administrador seguem operando (nada mudou para eles).
        await s.C.EncerrarSessaoAsync(conversa1, await ContextoEfetivoAsync(s, atendente.Id));
        await s.C.EncerrarSessaoAsync(conversa2, await ContextoEfetivoAsync(s, admin.Id));

        // Cenário 4 (concessão individual expressa): o MESMO usuário, sem outro perfil nem licença, passa a operar. As vagas não mudam.
        var conversa3 = (await s.C.EntrarAsync("cliente-d0711-3", "mais uma")).SessionId;
        var vagasAntes = (await s.C.ComoAsync(s.Ator, sp => sp.GetRequiredService<UserAdminService>().GetUsageAsync())).SeatsUsed;
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(supervisor.Id, s.OrgA, Permission.ConversationManage, OverrideEffect.Grant, default, new SensitiveAudit("identity.user.permission.set.confirmed", Motivo)));
        var ctxComConcessao = await ContextoEfetivoAsync(s, supervisor.Id);
        Assert.Contains(ctxComConcessao.Principal!.Grants, g => g.Permission == Permission.ConversationManage && g.OrganizationId == s.OrgA);
        await s.C.EncerrarSessaoAsync(conversa3, ctxComConcessao);
        Assert.Equal(vagasAntes, (await s.C.ComoAsync(s.Ator, sp => sp.GetRequiredService<UserAdminService>().GetUsageAsync())).SeatsUsed);

        // Cenário 5 (restrição individual preservada): uma restrição vence o perfil e vale para o Atendente; e o Supervisor, ao voltar ao padrão, volta a não operar.
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().ResetOverridesAsync(supervisor.Id, false, null, default, new SensitiveAudit("identity.user.permission.reset.confirmed", Motivo)));
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(atendente.Id, s.OrgA, Permission.ConversationManage, OverrideEffect.Deny, default, new SensitiveAudit("identity.user.permission.set.confirmed", Motivo)));
        var conversa4 = (await s.C.EntrarAsync("cliente-d0711-4", "e mais outra")).SessionId;
        await Assert.ThrowsAsync<AccessDeniedException>(() => s.C.EncerrarSessaoAsync(conversa4, ContextoEfetivoAsync(s, atendente.Id).Result)); // a restrição individual do Atendente continua valendo
        await Assert.ThrowsAsync<AccessDeniedException>(() => s.C.EncerrarSessaoAsync(conversa4, ContextoEfetivoAsync(s, supervisor.Id).Result)); // e o Supervisor voltou ao padrão (sem a concessão)

        // Cenário 6 (nenhuma concessão às escondidas): nada na base concede ConversationManage ao Supervisor depois de restaurado o padrão.
        Assert.Equal(0, await EscalarAsync("SELECT count(*) FROM identity.user_permission_overrides WHERE tenant_id = @t AND user_id = @u AND permission = 'ConversationManage' AND effect = 'Grant'", ("t", tenant), ("u", supervisor.Id)));
    }
}
