using System.Reflection;
using System.Runtime.ExceptionServices;
using IaBimeta.Audit.Contracts;
using IaBimeta.Audit.Contracts.Commands;
using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.IntegrationTests.Channels;
using IaBimeta.IntegrationTests.Conversations;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Contracts.Queries;
using IaBimeta.Worker;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// 07.1, bloco B1 (fundação de segurança), contra PostgreSQL real e os serviços reais: TC-08 (BL-58: a revogação de sessões decide SOB a trava), a emissão de token sob a trava (achado do item 3), TC-09 (atomicidade: falha injetada
/// depois de cada passo não deixa NADA gravado) e TC-14 (cada operação de sucesso produz exatamente um evento principal na outbox, a operação desfeita nenhum, a negação segue direta). As barreiras são determinísticas: uma transação
/// auxiliar segura a trava de admissão do tenant (a mesma chave), a requisição chega e fica parada nela, a autoridade é alterada diretamente no banco e só então a trava é solta.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class FundacaoDeSegurancaB1Tests(PostgresFixture banco)
{
    private const string Motivo = "motivo-do-teste";

    private sealed record Cena(CenarioDeConversas C, Guid OrgA, Guid OrgB, RequestContext Ator, UsuarioCriado Alvo);

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var orgB = (await banco.CriarOrganizacaoAsync(c.Tenant, "Organização B " + prefixo)).Id;
        var ator = await banco.CriarGestorExternoAsync(c.Tenant); // autoridade PERSISTIDA de administrador do tenant (federado: não conta como administrador usável nem ocupa vaga)
        var alvo = await banco.CriarUsuarioAsync(c.Tenant, c.OrganizacaoId, Role.Attendant);
        return new Cena(c, c.OrganizacaoId, orgB, ator, alvo);
    }

    private static string Email() => $"b1-{Guid.NewGuid():N}"[..14] + "@teste.local";

    /// <summary>Um responsável de ORGANIZAÇÃO (administrador da organização A), com a autoridade persistida e o contexto correspondente.</summary>
    private async Task<(UsuarioCriado Usuario, RequestContext Contexto)> ResponsavelDaOrganizacaoAsync(Cena s)
    {
        var usuario = await banco.CriarUsuarioAsync(s.C.Tenant, s.OrgA, Role.OrganizationAdmin);
        var contexto = PostgresFixture.ContextoDeUsuario(s.C.Tenant, usuario.Id, RolePermissions.Expand(Role.OrganizationAdmin, s.OrgA).ToArray());
        return (usuario, contexto);
    }

    // ------------------------------------------------------------------ apoio: SQL e barreira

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

    /// <summary>
    /// Tudo o que as operações migradas tocam, numa linha: contagens das tabelas, a situação de cada usuário, o perfil de cada concessão, as sessões ainda ativas e o conteúdo da outbox. Igual antes e depois = nada foi gravado.
    /// </summary>
    private static async Task<string> FotografiaAsync(Guid tenant)
    {
        var partes = new List<string>();
        foreach (var tabela in new[] { "users", "user_organization_grants", "user_permission_overrides", "user_structure_links", "password_reset_tokens", "sessions", "audit_outbox" })
        {
            partes.Add($"{tabela}={await EscalarAsync($"SELECT count(*) FROM identity.{tabela} WHERE tenant_id = @t", ("t", tenant))}");
        }

        partes.Add("ativas=" + await EscalarAsync("SELECT count(*) FROM identity.sessions WHERE tenant_id = @t AND revoked_at IS NULL", ("t", tenant)));
        partes.Add("tokensVivos=" + await EscalarAsync("SELECT count(*) FROM identity.password_reset_tokens WHERE tenant_id = @t AND used_at IS NULL AND revoked_at IS NULL", ("t", tenant)));
        partes.Add("situacao=" + await TextoAsync("SELECT coalesce(string_agg(id::text || ':' || status::text, ',' ORDER BY id::text), '') FROM identity.users WHERE tenant_id = @t", tenant));
        partes.Add("perfis=" + await TextoAsync("SELECT coalesce(string_agg(user_id::text || ':' || coalesce(organization_id::text, '') || ':' || role::text, ',' ORDER BY user_id::text, coalesce(organization_id::text, '')), '') FROM identity.user_organization_grants WHERE tenant_id = @t", tenant));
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

    private Task AguardarEsperasPorTravaAsync(Cena s, int quantas) => BarreiraDaAdmissaoPorPid.AguardarEsperasAsync(s.C.Tenant.TenantId, quantas);

    /// <summary>Segura a trava de admissão do tenant (pelo mesmo mecanismo da produção) até <paramref name="liberar"/>; o retorno só vem depois de a trava estar tomada.</summary>
    private static async Task<(Task Segurando, TaskCompletionSource Liberar)> SegurarTravaAsync(Cena s)
    {
        var dentro = new TaskCompletionSource();
        var liberar = new TaskCompletionSource();
        var segurando = s.C.ComoAsync(s.C.ContextoDeSistema, sp => sp.GetRequiredService<IUserAdminStore>().RunExclusiveAsync(s.C.Tenant.TenantId, async ct =>
        {
            dentro.SetResult();
            await liberar.Task;
            return true;
        }, default));
        await dentro.Task;
        return (segurando, liberar);
    }

    private static Task<int> ComoAsync(Cena s, RequestContext contexto, Func<IServiceProvider, Task> acao) =>
        s.C.ComoAsync(contexto, async sp => { await acao(sp); return 0; });

    private async Task CriarSessoesAsync(Cena s, UsuarioCriado alvo, int quantas)
    {
        for (var i = 0; i < quantas; i++)
        {
            await s.C.ComoAsync(null, sp => sp.GetRequiredService<AuthenticationService>().LoginAsync(alvo.TenantSlug, alvo.Email, alvo.Senha));
        }
    }

    private static Task<long> SessoesAtivasAsync(Guid tenant, Guid usuario) =>
        EscalarAsync("SELECT count(*) FROM identity.sessions WHERE tenant_id = @t AND user_id = @u AND revoked_at IS NULL", ("t", tenant), ("u", usuario));

    private static Task<long> TokensVivosAsync(Guid tenant, Guid usuario) =>
        EscalarAsync("SELECT count(*) FROM identity.password_reset_tokens WHERE tenant_id = @t AND user_id = @u AND used_at IS NULL AND revoked_at IS NULL", ("t", tenant), ("u", usuario));

    private static Task<long> OutboxDaOperacaoAsync(Guid tenant, string operacaoComecaCom) =>
        EscalarAsync("SELECT count(*) FROM identity.audit_outbox WHERE tenant_id = @t AND operation LIKE @o", ("t", tenant), ("o", operacaoComecaCom + "%"));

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

    // ------------------------------------------------------------------ TC-08: BL-58

    [Fact]
    public async Task TC08_revogar_sessoes_com_a_autoridade_perdida_antes_da_trava_nao_revoga_nada_e_a_negacao_e_auditada()
    {
        var s = await MontarAsync("b1-tc08");
        var (responsavel, contexto) = await ResponsavelDaOrganizacaoAsync(s);
        await CriarSessoesAsync(s, s.Alvo, 2);
        Assert.Equal(2, await SessoesAtivasAsync(s.C.Tenant.TenantId.Value, s.Alvo.Id));

        var (segurando, liberar) = await SegurarTravaAsync(s);
        var requisicao = ComoAsync(s, contexto, sp => sp.GetRequiredService<PasswordService>().RevokeUserSessionsAsync(s.OrgA, s.Alvo.Id, default, new SensitiveAudit("identity.user.sessions.revoke.confirmed", null)));
        await AguardarEsperasPorTravaAsync(s, 1);
        Assert.False(requisicao.IsCompleted, "a revogação deveria estar parada na trava de admissão");

        // A autoridade do responsável cai ENQUANTO a requisição espera (a do principal capturada na autenticação continua "válida").
        await RemoverConcessaoDiretoAsync(s, responsavel.Id, s.OrgA);
        liberar.SetResult();
        await segurando;

        await Assert.ThrowsAsync<AccessDeniedException>(() => requisicao);
        Assert.Equal(2, await SessoesAtivasAsync(s.C.Tenant.TenantId.Value, s.Alvo.Id)); // nada foi revogado
        Assert.Equal(0, await OutboxDaOperacaoAsync(s.C.Tenant.TenantId.Value, "identity.session.revoke-all"));
        Assert.Equal(0, await OutboxDaOperacaoAsync(s.C.Tenant.TenantId.Value, "identity.user.sessions.revoke.confirmed"));

        // A negação é auditada, direta, com o responsável como ator e o alvo como recurso; e não há sucesso na trilha.
        var trilha = await s.C.AuditoriaAsync("identity.session.revoke-all", s.Alvo.Id.ToString());
        var negacao = Assert.Single(trilha, e => e.Outcome == AuditOutcome.Denied);
        Assert.Equal(responsavel.Id, negacao.ActorUserId);
        Assert.DoesNotContain(trilha, e => e.Outcome == AuditOutcome.Success);
    }

    [Fact]
    public async Task TC08_revogar_sessoes_com_o_alvo_promovido_acima_do_responsavel_antes_da_trava_nao_revoga_nada()
    {
        var s = await MontarAsync("b1-tc08b");
        var (responsavel, contexto) = await ResponsavelDaOrganizacaoAsync(s);
        await CriarSessoesAsync(s, s.Alvo, 1);

        var (segurando, liberar) = await SegurarTravaAsync(s);
        var requisicao = ComoAsync(s, contexto, sp => sp.GetRequiredService<PasswordService>().RevokeUserSessionsAsync(s.OrgA, s.Alvo.Id));
        await AguardarEsperasPorTravaAsync(s, 1);

        // O alvo passa a ter o tenant inteiro (a organização da rota deixou de ser todo o contexto dele): quem só administra a organização não o alcança.
        await ConcederDiretoAsync(s, s.Alvo.Id, null, Role.OrganizationAdmin);
        liberar.SetResult();
        await segurando;

        await Assert.ThrowsAsync<AccessDeniedException>(() => requisicao);
        Assert.Equal(1, await SessoesAtivasAsync(s.C.Tenant.TenantId.Value, s.Alvo.Id));
        Assert.Equal(0, await OutboxDaOperacaoAsync(s.C.Tenant.TenantId.Value, "identity.session.revoke-all"));
        Assert.Contains(await s.C.AuditoriaAsync("identity.session.revoke-all", s.Alvo.Id.ToString()), e => e.Outcome == AuditOutcome.Denied && e.ActorUserId == responsavel.Id);
    }

    [Fact]
    public async Task TC08_com_a_autoridade_intacta_a_revogacao_sob_a_trava_revoga_todas_as_sessoes_e_deixa_o_evento_na_outbox()
    {
        var s = await MontarAsync("b1-tc08c");
        var (_, contexto) = await ResponsavelDaOrganizacaoAsync(s);
        await CriarSessoesAsync(s, s.Alvo, 2);

        var revogadas = await s.C.ComoAsync(contexto, sp => sp.GetRequiredService<PasswordService>().RevokeUserSessionsAsync(s.OrgA, s.Alvo.Id));

        Assert.Equal(2, revogadas);
        Assert.Equal(0, await SessoesAtivasAsync(s.C.Tenant.TenantId.Value, s.Alvo.Id));
        Assert.Equal(1, await OutboxDaOperacaoAsync(s.C.Tenant.TenantId.Value, "identity.session.revoke-all"));
    }

    [Fact]
    public async Task A_revogacao_e_GLOBAL_por_usuario_e_a_organizacao_da_rota_sozinha_nao_autoriza_quem_o_alvo_tambem_tem_acesso_em_outra_organizacao()
    {
        var s = await MontarAsync("b1-global");
        var (_, contexto) = await ResponsavelDaOrganizacaoAsync(s); // administra só a organização A
        await ConcederDiretoAsync(s, s.Alvo.Id, s.OrgB, Role.Attendant); // o alvo também tem acesso à organização B, onde o responsável nada pode
        await CriarSessoesAsync(s, s.Alvo, 1);

        await Assert.ThrowsAsync<AccessDeniedException>(() => s.C.ComoAsync(contexto, sp => sp.GetRequiredService<PasswordService>().RevokeUserSessionsAsync(s.OrgA, s.Alvo.Id)));

        Assert.Equal(1, await SessoesAtivasAsync(s.C.Tenant.TenantId.Value, s.Alvo.Id));
        Assert.Equal(0, await OutboxDaOperacaoAsync(s.C.Tenant.TenantId.Value, "identity.session.revoke-all"));
    }

    // ------------------------------------------------------------------ Item 3: emissão de token sob a trava

    [Fact]
    public async Task Emitir_redefinicao_com_a_autoridade_perdida_antes_da_trava_nao_emite_token()
    {
        var s = await MontarAsync("b1-emissao");
        var (responsavel, contexto) = await ResponsavelDaOrganizacaoAsync(s);
        var tokensAntes = await TokensVivosAsync(s.C.Tenant.TenantId.Value, s.Alvo.Id);

        var (segurando, liberar) = await SegurarTravaAsync(s);
        var requisicao = ComoAsync(s, contexto, sp => sp.GetRequiredService<PasswordService>().IssueResetAsync(s.OrgA, s.Alvo.Id));
        await AguardarEsperasPorTravaAsync(s, 1);
        await RemoverConcessaoDiretoAsync(s, responsavel.Id, s.OrgA);
        liberar.SetResult();
        await segurando;

        await Assert.ThrowsAsync<AccessDeniedException>(() => requisicao);
        Assert.Equal(tokensAntes, await TokensVivosAsync(s.C.Tenant.TenantId.Value, s.Alvo.Id));
        Assert.Equal(0, await OutboxDaOperacaoAsync(s.C.Tenant.TenantId.Value, "identity.password.reset.issue"));
        Assert.Contains(await s.C.AuditoriaAsync("identity.password.reset.issue", s.Alvo.Id.ToString()), e => e.Outcome == AuditOutcome.Denied && e.ActorUserId == responsavel.Id);
    }

    [Fact]
    public async Task Emitir_redefinicao_para_um_alvo_promovido_acima_do_responsavel_antes_da_trava_nao_emite_token()
    {
        var s = await MontarAsync("b1-emissao2");
        var (_, contexto) = await ResponsavelDaOrganizacaoAsync(s);
        var tokensAntes = await TokensVivosAsync(s.C.Tenant.TenantId.Value, s.Alvo.Id);

        var (segurando, liberar) = await SegurarTravaAsync(s);
        var requisicao = ComoAsync(s, contexto, sp => sp.GetRequiredService<PasswordService>().IssueResetAsync(s.OrgA, s.Alvo.Id));
        await AguardarEsperasPorTravaAsync(s, 1);
        await ConcederDiretoAsync(s, s.Alvo.Id, null, Role.OrganizationAdmin); // a escalada que a verificação sem trava deixaria passar: o responsável levaria a conta de quem passou a ter mais que ele
        liberar.SetResult();
        await segurando;

        await Assert.ThrowsAsync<AccessDeniedException>(() => requisicao);
        Assert.Equal(tokensAntes, await TokensVivosAsync(s.C.Tenant.TenantId.Value, s.Alvo.Id));
        Assert.Equal(0, await OutboxDaOperacaoAsync(s.C.Tenant.TenantId.Value, "identity.password.reset.issue"));
    }

    // ------------------------------------------------------------------ TC-09: atomicidade com falha injetada

    /// <summary>Delega tudo ao alvo real e, DEPOIS de o método escolhido terminar com sucesso, falha: simula a queda do processo entre aquele passo e o commit.</summary>
    public class FalhaDepoisDoPasso<T> : DispatchProxy where T : class
    {
        private T _alvo = null!;
        private string _metodo = string.Empty;

        public static T Criar(T alvo, string metodo)
        {
            var proxy = Create<T, FalhaDepoisDoPasso<T>>();
            var falha = (FalhaDepoisDoPasso<T>)(object)proxy;
            falha._alvo = alvo;
            falha._metodo = metodo;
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

            if (metodo.Name != _metodo)
            {
                return resultado;
            }

            if (resultado is Task tarefa)
            {
                if (metodo.ReturnType == typeof(Task))
                {
                    return FalharDepois(tarefa);
                }

                var tipo = metodo.ReturnType.GetGenericArguments()[0];
                return typeof(FalhaDepoisDoPasso<T>).GetMethod(nameof(FalharDepoisComValor), BindingFlags.NonPublic | BindingFlags.Static)!.MakeGenericMethod(tipo).Invoke(null, new object[] { tarefa });
            }

            throw new FalhaInjetadaException(_metodo);
        }

        private static async Task FalharDepois(Task tarefa)
        {
            await tarefa;
            throw new FalhaInjetadaException("passo");
        }

        private static async Task<TResultado> FalharDepoisComValor<TResultado>(Task<TResultado> tarefa)
        {
            await tarefa;
            throw new FalhaInjetadaException("passo");
        }
    }

    public sealed class FalhaInjetadaException(string passo) : Exception("Falha injetada depois do passo " + passo);

    private sealed record Pecas(IUserRepository Users, IGrantRepository Grants, IAuthenticationStore Auth, IUserAdminStore Store, IStructureLinkStore Links);

    private static Pecas PecasReais(IServiceProvider sp) => new(
        sp.GetRequiredService<IUserRepository>(), sp.GetRequiredService<IGrantRepository>(), sp.GetRequiredService<IAuthenticationStore>(), sp.GetRequiredService<IUserAdminStore>(), sp.GetRequiredService<IStructureLinkStore>());

    private static UserAdminService Admin(IServiceProvider sp, Pecas p) => new(
        p.Users, p.Grants, p.Auth, p.Store, sp.GetRequiredService<IOrganizationDirectory>(), new UserAdmissionGuard(p.Store), sp.GetRequiredService<PasswordHasher>(), sp.GetRequiredService<IdentityOptions>(),
        sp.GetRequiredService<IRequestContextAccessor>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<IAuditWriter>(), p.Links);

    private static PasswordService Senha(IServiceProvider sp, Pecas p, UserAdminService admin) => new(
        sp.GetRequiredService<ITenantDirectory>(), p.Auth, p.Grants, sp.GetRequiredService<IOrganizationDirectory>(), sp.GetRequiredService<PasswordHasher>(), sp.GetRequiredService<IdentityOptions>(),
        sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<IAuditWriter>(), sp.GetRequiredService<IRequestContextAccessor>(), admin, p.Store, new UserAdmissionGuard(p.Store));

    private static UserStructureLinkService Vinculos(IServiceProvider sp, Pecas p, UserAdminService admin) => new(
        p.Links, p.Store, p.Grants, admin, sp.GetRequiredService<IOrganizationDirectory>(), sp.GetRequiredService<IBusinessUnitDirectory>(), sp.GetRequiredService<IStructureDirectory>(),
        sp.GetRequiredService<IRequestContextAccessor>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<IAuditWriter>());

    /// <summary>Qual porta falha e depois de qual método dela: <c>Users.AddAsync</c>, <c>Auth.RevokeSessionsAsync</c>, <c>Store.AddPendingAuditAsync</c>...</summary>
    private static Pecas ComFalhaEm(Pecas p, string ponto)
    {
        var partes = ponto.Split('.');
        return partes[0] switch
        {
            "Users" => p with { Users = FalhaDepoisDoPasso<IUserRepository>.Criar(p.Users, partes[1]) },
            "Grants" => p with { Grants = FalhaDepoisDoPasso<IGrantRepository>.Criar(p.Grants, partes[1]) },
            "Auth" => p with { Auth = FalhaDepoisDoPasso<IAuthenticationStore>.Criar(p.Auth, partes[1]) },
            "Store" => p with { Store = FalhaDepoisDoPasso<IUserAdminStore>.Criar(p.Store, partes[1]) },
            "Links" => p with { Links = FalhaDepoisDoPasso<IStructureLinkStore>.Criar(p.Links, partes[1]) },
            _ => throw new ArgumentException(ponto),
        };
    }

    private async Task ProvarAtomicidadeAsync(Cena s, RequestContext contexto, string ponto, Func<IServiceProvider, Pecas, UserAdminService, Task> operacao, Func<Task>? verificacaoExtra = null)
    {
        var tenant = s.C.Tenant.TenantId.Value;
        var antes = await FotografiaAsync(tenant);

        await Assert.ThrowsAsync<FalhaInjetadaException>(() => ComoAsync(s, contexto, sp =>
        {
            var pecas = ComFalhaEm(PecasReais(sp), ponto);
            return operacao(sp, pecas, Admin(sp, pecas));
        }));

        Assert.Equal(antes, await FotografiaAsync(tenant)); // usuário, concessão, ajuste, vínculo, token, sessão e outbox: tudo como estava
        if (verificacaoExtra is not null)
        {
            await verificacaoExtra();
        }
    }

    [Theory]
    [InlineData("Users.AddAsync")]
    [InlineData("Auth.AddPasswordResetTokenAsync")]
    [InlineData("Store.AddPendingAuditAsync")]
    public async Task TC09_admissao_com_falha_depois_de_cada_passo_nao_deixa_usuario_concessao_token_nem_evento(string ponto)
    {
        var s = await MontarAsync("b1-tc09a");
        var email = Email();

        await ProvarAtomicidadeAsync(s, s.Ator, ponto, (sp, pecas, admin) => admin.AdmitAsync(s.OrgA, email, "Novo", Role.Attendant, null),
            async () => Assert.Equal(0, await EscalarAsync("SELECT count(*) FROM identity.users WHERE tenant_id = @t AND email = @e", ("t", s.C.Tenant.TenantId.Value), ("e", email))));
    }

    [Theory]
    [InlineData("Grants.AddAsync")]
    [InlineData("Store.AddPendingAuditAsync")]
    public async Task TC09_concessao_de_perfil_com_falha_depois_de_cada_passo_nao_deixa_nada(string ponto)
    {
        var s = await MontarAsync("b1-tc09b");

        await ProvarAtomicidadeAsync(s, s.Ator, ponto, (sp, pecas, admin) => admin.SetRoleAsync(s.OrgB, s.Alvo.Id, Role.User, default, new SensitiveAudit("identity.user.role.change.confirmed", Motivo)));
    }

    [Theory]
    [InlineData("Users.SaveChangesAsync")]
    [InlineData("Auth.RevokeSessionsAsync")]
    [InlineData("Store.AddPendingAuditAsync")]
    public async Task TC09_desativacao_com_falha_depois_de_cada_passo_mantem_o_usuario_ativo_e_as_sessoes(string ponto)
    {
        var s = await MontarAsync("b1-tc09c");
        await CriarSessoesAsync(s, s.Alvo, 2);

        await ProvarAtomicidadeAsync(s, s.Ator, ponto, (sp, pecas, admin) => admin.DeactivateAsync(s.Alvo.Id, default, new SensitiveAudit("identity.user.deactivate.confirmed", Motivo)));
        Assert.Equal(2, await SessoesAtivasAsync(s.C.Tenant.TenantId.Value, s.Alvo.Id));
    }

    [Theory]
    [InlineData("Links.AddAsync")]
    [InlineData("Store.AddPendingAuditAsync")]
    public async Task TC09_vinculo_de_estrutura_com_falha_depois_de_cada_passo_nao_deixa_vinculo_nem_evento(string ponto)
    {
        var s = await MontarAsync("b1-tc09d");
        var unidade = await s.C.CriarUnidadeAsync(s.OrgA, "Filial TC09");

        await ProvarAtomicidadeAsync(s, s.Ator, ponto, (sp, pecas, admin) => Vinculos(sp, pecas, admin).AddAsync(s.Alvo.Id, s.OrgA, unidade, null));
    }

    [Theory]
    [InlineData("Links.RemoveAsync")]
    [InlineData("Store.AddPendingAuditAsync")]
    public async Task TC09_remocao_de_vinculo_com_falha_depois_de_cada_passo_mantem_o_vinculo_e_nao_deixa_evento(string ponto)
    {
        var s = await MontarAsync("b1-tc09e");
        var unidade = await s.C.CriarUnidadeAsync(s.OrgA, "Filial TC09e");
        var vinculo = await s.C.ComoAsync(s.Ator, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(s.Alvo.Id, s.OrgA, unidade, null));

        await ProvarAtomicidadeAsync(s, s.Ator, ponto, (sp, pecas, admin) => Vinculos(sp, pecas, admin).RemoveAsync(s.Alvo.Id, vinculo.Id, default, new SensitiveInput(true, "reorganizacao")));
    }

    [Theory]
    [InlineData("Auth.RevokeSessionsAsync")]
    [InlineData("Store.AddPendingAuditAsync")]
    public async Task TC09_revogacao_de_sessoes_com_falha_depois_de_cada_passo_mantem_as_sessoes_e_nao_deixa_evento(string ponto)
    {
        var s = await MontarAsync("b1-tc09f");
        await CriarSessoesAsync(s, s.Alvo, 2);

        await ProvarAtomicidadeAsync(s, s.Ator, ponto, (sp, pecas, admin) => Senha(sp, pecas, admin).RevokeUserSessionsAsync(s.OrgA, s.Alvo.Id, default, new SensitiveAudit("identity.user.sessions.revoke.confirmed", null)));
        Assert.Equal(2, await SessoesAtivasAsync(s.C.Tenant.TenantId.Value, s.Alvo.Id));
    }

    [Theory]
    [InlineData("Auth.AddPasswordResetTokenAsync")]
    [InlineData("Store.AddPendingAuditAsync")]
    public async Task TC09_emissao_de_redefinicao_com_falha_depois_de_cada_passo_nao_deixa_token_nem_evento(string ponto)
    {
        var s = await MontarAsync("b1-tc09g");

        await ProvarAtomicidadeAsync(s, s.Ator, ponto, (sp, pecas, admin) => Senha(sp, pecas, admin).IssueResetAsync(s.OrgA, s.Alvo.Id));
        Assert.Equal(0, await TokensVivosAsync(s.C.Tenant.TenantId.Value, s.Alvo.Id));
    }

    // ------------------------------------------------------------------ TC-14: exatamente um evento principal por operação de sucesso

    private async Task PassoAsync(Cena s, Func<IServiceProvider, Task> acao, params string[] esperados)
    {
        var tenant = s.C.Tenant.TenantId.Value;
        var antes = await OutboxPorOperacaoAsync(tenant);
        await ComoAsync(s, s.Ator, acao);
        var depois = await OutboxPorOperacaoAsync(tenant);
        var delta = depois.Keys.Union(antes.Keys)
            .Select(k => (Operacao: k, N: depois.GetValueOrDefault(k) - antes.GetValueOrDefault(k)))
            .Where(x => x.N != 0)
            .OrderBy(x => x.Operacao, StringComparer.Ordinal)
            .Select(x => $"{x.Operacao}={x.N}");
        Assert.Equal(string.Join(";", esperados.OrderBy(e => e.Split('=')[0], StringComparer.Ordinal)), string.Join(";", delta));
    }

    [Fact]
    public async Task TC14_cada_operacao_de_sucesso_deixa_exatamente_um_evento_principal_na_outbox_e_a_entrega_e_idempotente()
    {
        var s = await MontarAsync("b1-tc14");
        var tenant = s.C.Tenant.TenantId.Value;
        var y = s.Alvo; // ativo, Atendente na organização A
        Guid x = default;
        var unidade1 = await s.C.CriarUnidadeAsync(s.OrgA, "Filial 1");
        var unidade2 = await s.C.CriarUnidadeAsync(s.OrgA, "Filial 2");
        var vinculos = new List<Guid>();

        // Admissão, primeiro acesso, token, cancelamento, readmissão.
        await PassoAsync(s, async sp => x = (await sp.GetRequiredService<UserAdminService>().AdmitAsync(s.OrgA, Email(), "X", Role.Attendant, null)).User.Id, "identity.user.admit=1");
        await PassoAsync(s, sp => sp.GetRequiredService<UserAdminService>().IssueFirstAccessAsync(x), "identity.first-access.issue=1");
        await PassoAsync(s, sp => sp.GetRequiredService<UserAdminService>().CancelTokenAsync(x), "identity.token.cancel=1");
        await PassoAsync(s, sp => sp.GetRequiredService<UserAdminService>().IssueFirstAccessAsync(x), "identity.first-access.issue=1");
        await PassoAsync(s, sp => sp.GetRequiredService<UserAdminService>().CancelAdmissionAsync(x), "identity.user.admission.cancel=1");
        await PassoAsync(s, sp => sp.GetRequiredService<UserAdminService>().ReadmitAsync(x), "identity.user.readmit=1");

        // Edição e ajustes individuais (com e sem confirmação: a confirmação é um evento DISTINTO e legítimo, além do principal).
        await PassoAsync(s, sp => sp.GetRequiredService<UserAdminService>().UpdateProfileAsync(y.Id, Email(), "Novo nome"), "identity.user.update=1");
        await PassoAsync(s, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(y.Id, s.OrgA, Permission.QueueRead, OverrideEffect.Deny, default, new SensitiveAudit("identity.user.permission.set.confirmed", Motivo)),
            "identity.permission.override.set.deny=1", "identity.user.permission.set.confirmed=1");
        await PassoAsync(s, sp => sp.GetRequiredService<UserAdminService>().RemoveOverrideAsync(y.Id, s.OrgA, Permission.QueueRead, default, new SensitiveAudit("identity.user.permission.remove.confirmed", Motivo)),
            "identity.permission.override.remove=1", "identity.user.permission.remove.confirmed=1");
        await PassoAsync(s, sp => sp.GetRequiredService<UserAdminService>().SetOverrideAsync(y.Id, s.OrgA, Permission.QueueRead, OverrideEffect.Deny), "identity.permission.override.set.deny=1");
        await PassoAsync(s, sp => sp.GetRequiredService<UserAdminService>().ResetOverridesAsync(y.Id, false, null, default, new SensitiveAudit("identity.user.permission.reset.confirmed", Motivo)),
            "identity.permission.override.reset=1", "identity.user.permission.reset.confirmed=1");

        // Perfis em outra organização.
        await PassoAsync(s, sp => sp.GetRequiredService<UserAdminService>().SetRoleAsync(s.OrgB, y.Id, Role.User, default, new SensitiveAudit("identity.user.role.change.confirmed", Motivo)),
            "identity.grant.set=1", "identity.user.role.change.confirmed=1");
        await PassoAsync(s, sp => sp.GetRequiredService<UserAdminService>().RevokeRoleAsync(s.OrgB, y.Id, default, new SensitiveAudit("identity.user.role.revoke.confirmed", Motivo)),
            "identity.grant.revoke=1", "identity.user.role.revoke.confirmed=1");

        // Senha e sessões.
        await PassoAsync(s, sp => sp.GetRequiredService<PasswordService>().IssueResetAsync(s.OrgA, y.Id), "identity.password.reset.issue=1");
        await PassoAsync(s, sp => sp.GetRequiredService<PasswordService>().RevokeUserSessionsAsync(s.OrgA, y.Id, default, new SensitiveAudit("identity.user.sessions.revoke.confirmed", null)),
            "identity.session.revoke-all=1", "identity.user.sessions.revoke.confirmed=1");

        // Vínculos: adicionar (e repetir, idempotente: nenhum evento novo), remover um que não é o último, remover o último.
        await PassoAsync(s, async sp => vinculos.Add((await sp.GetRequiredService<UserStructureLinkService>().AddAsync(y.Id, s.OrgA, unidade1, null)).Id), "identity.structure-link.add=1");
        await PassoAsync(s, sp => sp.GetRequiredService<UserStructureLinkService>().AddAsync(y.Id, s.OrgA, unidade1, null));
        await PassoAsync(s, async sp => vinculos.Add((await sp.GetRequiredService<UserStructureLinkService>().AddAsync(y.Id, s.OrgA, unidade2, null)).Id), "identity.structure-link.add=1");
        await PassoAsync(s, sp => sp.GetRequiredService<UserStructureLinkService>().RemoveAsync(y.Id, vinculos[0], default, new SensitiveInput(true, null)),
            "identity.structure-link.remove=1", "identity.structure-link.remove.confirmed=1");
        await PassoAsync(s, sp => sp.GetRequiredService<UserStructureLinkService>().RemoveAsync(y.Id, vinculos[1], default, new SensitiveInput(true, "reorganizacao")),
            "identity.structure-link.remove-last=1", "identity.structure-link.remove-last.confirmed=1");

        // Situação e cadastro legado.
        await PassoAsync(s, sp => sp.GetRequiredService<UserAdminService>().DeactivateAsync(y.Id, default, new SensitiveAudit("identity.user.deactivate.confirmed", Motivo)),
            "identity.user.deactivate=1", "identity.user.deactivate.confirmed=1");
        await PassoAsync(s, sp => sp.GetRequiredService<UserAdminService>().ReactivateAsync(y.Id), "identity.user.reactivate=1");
        await PassoAsync(s, sp => sp.GetRequiredService<UserAdminService>().CreateWithPasswordAsync(s.OrgA, Email(), "Legado", "Senha-Longa-123!", Role.Attendant, null), "identity.user.create=1");

        // Operação NEGADA (ninguém administra a si mesmo): nenhum evento de sucesso na outbox; a negação é direta, na trilha.
        await Assert.ThrowsAsync<AccessDeniedException>(() => PassoAsync(s, sp => sp.GetRequiredService<UserAdminService>().DeactivateAsync(s.Ator.Principal!.UserId, default, new SensitiveAudit("identity.user.deactivate.confirmed", Motivo))));
        Assert.Contains(await s.C.AuditoriaAsync("identity.user.deactivate", s.Ator.Principal!.UserId.ToString()), e => e.Outcome == AuditOutcome.Denied);

        // Entrega: tudo o que está na outbox chega à trilha UMA vez (a repetição da entrega não duplica), com o ator da operação.
        var total = (await OutboxPorOperacaoAsync(tenant)).Values.Sum();
        var entregues = await s.C.ComoAsync(new RequestContext(s.C.Tenant.TenantId, "worker-reconciler"), sp => sp.GetRequiredService<IIdentityAuditOutbox>().FlushAsync(1000, default));
        Assert.Equal(total, entregues);
        Assert.Empty(await OutboxPorOperacaoAsync(tenant));
        Assert.Equal(0, await s.C.ComoAsync(new RequestContext(s.C.Tenant.TenantId, "worker-reconciler"), sp => sp.GetRequiredService<IIdentityAuditOutbox>().FlushAsync(1000, default)));

        var emY = await s.C.AuditoriaAsync("identity.grant.set", y.Id.ToString());
        var evento = Assert.Single(emY, e => e.Outcome == AuditOutcome.Success);
        Assert.Equal(s.Ator.Principal!.UserId, evento.ActorUserId);
        Assert.Single(await s.C.AuditoriaAsync("identity.user.reactivate", y.Id.ToString()), e => e.Outcome == AuditOutcome.Success);
        Assert.Single(await s.C.AuditoriaAsync("identity.structure-link.remove-last", y.Id.ToString()), e => e.Outcome == AuditOutcome.Success);
    }

    [Fact]
    public async Task TC14_o_resgate_do_evento_de_uma_operacao_confirmada_nao_se_perde_se_o_processo_cai_antes_da_entrega()
    {
        // A obrigação vive na tabela, não na memória: a operação confirmada deixa a linha mesmo sem nenhuma entrega, e a entrega posterior (outro "processo") a encontra.
        var s = await MontarAsync("b1-tc14b");
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().UpdateProfileAsync(s.Alvo.Id, Email(), "Outro nome"));

        Assert.Equal(1, await OutboxDaOperacaoAsync(s.C.Tenant.TenantId.Value, "identity.user.update"));
        Assert.DoesNotContain(await s.C.AuditoriaAsync("identity.user.update", s.Alvo.Id.ToString()), e => e.Outcome == AuditOutcome.Success);
    }

    // ------------------------------------------------------------------ O Worker de verdade entrega a obrigação (não só o relay/handler isolado)

    private Dictionary<string, string?> ConfiguracaoDoWorker() => new()
    {
        ["ConnectionStrings:Default"] = banco.ConnectionString,
        ["Messaging:PollInterval"] = "00:00:00.200",
        ["Agents:Options:QuietWindow"] = "01:00:00",
        ["Agents:Options:MaxWait"] = "01:00:00",
        ["Worker:ReconcileInterval"] = "00:00:00.300",
        ["Worker:ReconcileMinimumAge"] = "00:00:00",
        ["Channels:Secrets:ActiveKeyId"] = PostgresFixture.IdDaChaveDeTeste,
        [$"Channels:Secrets:Keys:{PostgresFixture.IdDaChaveDeTeste}"] = PostgresFixture.ChaveDeCifraDeTeste,
    };

    private async Task AguardarTrilhaAsync(Cena s, string operacao, Guid recurso, Func<string> diagnostico)
    {
        var limite = DateTimeOffset.UtcNow.AddSeconds(45);
        while (DateTimeOffset.UtcNow < limite)
        {
            if ((await s.C.AuditoriaAsync(operacao, recurso.ToString())).Any(e => e.Outcome == AuditOutcome.Success))
            {
                return;
            }

            await Task.Delay(200);
        }

        Assert.Fail($"O Worker não entregou {operacao} à trilha em 45 s. {diagnostico()}");
    }

    [Fact]
    public async Task O_hospedeiro_real_do_Worker_entrega_a_auditoria_de_uma_operacao_de_usuario_sem_nenhuma_entrega_manual()
    {
        var s = await MontarAsync("b1-wkr");
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().UpdateProfileAsync(s.Alvo.Id, Email(), "Entregue pelo Worker"));
        Assert.Equal(1, await OutboxDaOperacaoAsync(s.C.Tenant.TenantId.Value, "identity.user.update"));
        Assert.DoesNotContain(await s.C.AuditoriaAsync("identity.user.update", s.Alvo.Id.ToString()), e => e.Outcome == AuditOutcome.Success);

        // O mesmo hospedeiro de produção (WorkerHost.Build), com o laço IdentityAuditDeliveryService dele; ninguém chama FlushAsync aqui.
        using var worker = WorkerHost.Build(new[] { "--environment=Development" }, builder => builder.Configuration.AddInMemoryCollection(ConfiguracaoDoWorker()));
        await worker.StartAsync();
        try
        {
            await AguardarTrilhaAsync(s, "identity.user.update", s.Alvo.Id, () => string.Empty);
        }
        finally
        {
            await worker.StopAsync();
        }

        var evento = Assert.Single(await s.C.AuditoriaAsync("identity.user.update", s.Alvo.Id.ToString()), e => e.Outcome == AuditOutcome.Success);
        Assert.Equal(s.Ator.Principal!.UserId, evento.ActorUserId); // o ator ORIGINAL, não o do Worker
        Assert.Equal(0, await OutboxDaOperacaoAsync(s.C.Tenant.TenantId.Value, "identity.user.update"));
    }

    [Fact]
    public async Task O_Worker_como_processo_do_sistema_operacional_entrega_a_auditoria_de_uma_operacao_de_usuario()
    {
        var s = await MontarAsync("b1-wkp");
        await ComoAsync(s, s.Ator, sp => sp.GetRequiredService<UserAdminService>().DeactivateAsync(s.Alvo.Id, default, new SensitiveAudit("identity.user.deactivate.confirmed", Motivo)));
        Assert.Equal(2, await OutboxDaOperacaoAsync(s.C.Tenant.TenantId.Value, "identity.user.deactivate")); // o evento principal e a confirmação (prefixo)

        // O binário da implantação (dotnet IaBimeta.Worker.dll), configurado por variáveis de ambiente.
        var processo = ProcessoDoWorker.Iniciar(ConfiguracaoDoWorker());
        try
        {
            await AguardarTrilhaAsync(s, "identity.user.deactivate", s.Alvo.Id, () => processo.Saida);
            await AguardarTrilhaAsync(s, "identity.user.deactivate.confirmed", s.Alvo.Id, () => processo.Saida);
        }
        finally
        {
            processo.Matar();
        }

        Assert.Equal(s.Ator.Principal!.UserId, Assert.Single(await s.C.AuditoriaAsync("identity.user.deactivate", s.Alvo.Id.ToString()), e => e.Outcome == AuditOutcome.Success).ActorUserId);
        Assert.Equal(0, await OutboxDaOperacaoAsync(s.C.Tenant.TenantId.Value, "identity.user.deactivate"));
    }
}
