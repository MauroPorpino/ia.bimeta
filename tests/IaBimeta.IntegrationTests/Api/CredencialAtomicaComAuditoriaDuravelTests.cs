using System.Reflection;
using System.Runtime.ExceptionServices;
using IaBimeta.Audit.Contracts;
using IaBimeta.Audit.Contracts.Commands;
using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Contracts;
using IaBimeta.Tenancy.Contracts.Queries;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// 07.1, achado E071-06-04 (P2): a troca da PRÓPRIA senha e o resgate de redefinição alteram a credencial e a obrigação durável de auditoria na MESMA transação local (sem a trava de admissão do tenant): ou o hash novo, a revogação das sessões
/// e dos tokens, o zeramento do bloqueio e o evento de sucesso (outbox do Identity) confirmam juntos, ou nada. Antes, a interrupção entre a gravação do hash e o evento direto deixava a credencial alterada sem auditoria (e entre o hash e a
/// revogação, sessões antigas vivas com a senha nova). A falha é injetada DEPOIS dos demais passos, no último (a gravação do evento), por um dublê da porta que entrega à persistência um evento de OUTRO tenant (a persistência o recusa): tudo o que a
/// transação já tinha feito precisa ser desfeito. Contra PostgreSQL real.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class CredencialAtomicaComAuditoriaDuravelTests(PostgresFixture banco)
{
    // ------------------------------------------------------------------ apoio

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

    private static async Task<string> TextoAsync(string sql, params (string Nome, object Valor)[] parametros)
    {
        await using var conexao = new NpgsqlConnection(TestDatabase.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand(sql, conexao);
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        return Convert.ToString(await comando.ExecuteScalarAsync()) ?? string.Empty;
    }

    private sealed record Cena(TenantInfo Tenant, Guid Org, UsuarioCriado Usuario, RequestContext Admin);

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var tenant = await banco.RegistrarTenantAsync(prefixo);
        var org = (await banco.CriarOrganizacaoAsync(tenant, "Organização " + prefixo)).Id;
        var usuario = await banco.CriarUsuarioAsync(tenant, org, Role.Attendant);
        var adm = await banco.CriarUsuarioAsync(tenant, org, Role.OrganizationAdmin);
        return new Cena(tenant, org, usuario, PostgresFixture.ContextoDeUsuario(tenant, adm.Id, RolePermissions.Expand(Role.OrganizationAdmin, org).ToArray()));
    }

    private async Task<List<Guid>> LogarAsync(Cena s, int quantas)
    {
        for (var i = 0; i < quantas; i++)
        {
            await using var escopo = banco.NovoEscopo();
            await escopo.ServiceProvider.GetRequiredService<AuthenticationService>().LoginAsync(s.Usuario.TenantSlug, s.Usuario.Email, s.Usuario.Senha);
        }

        await using var conexao = new NpgsqlConnection(TestDatabase.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand("SELECT id FROM identity.sessions WHERE tenant_id = @t AND user_id = @u ORDER BY created_at, id", conexao);
        comando.Parameters.AddWithValue("t", s.Tenant.TenantId.Value);
        comando.Parameters.AddWithValue("u", s.Usuario.Id);
        var ids = new List<Guid>();
        await using var leitor = await comando.ExecuteReaderAsync();
        while (await leitor.ReadAsync())
        {
            ids.Add(leitor.GetGuid(0));
        }

        return ids;
    }

    private RequestContext ComoUsuario(Cena s, Guid sessaoAtual) =>
        new(s.Tenant.TenantId, "teste-integracao", new ActorPrincipal(s.Usuario.Id, sessaoAtual, RolePermissions.Expand(Role.Attendant, s.Org).ToArray()));

    private Task<long> SessoesAtivasAsync(Cena s) =>
        EscalarAsync("SELECT count(*) FROM identity.sessions WHERE tenant_id = @t AND user_id = @u AND revoked_at IS NULL", ("t", s.Tenant.TenantId.Value), ("u", s.Usuario.Id));

    private Task<string> HashAsync(Cena s) =>
        TextoAsync("SELECT password_hash FROM identity.users WHERE tenant_id = @t AND id = @u", ("t", s.Tenant.TenantId.Value), ("u", s.Usuario.Id));

    private Task<long> OutboxAsync(Cena s, string operacao) =>
        EscalarAsync("SELECT count(*) FROM identity.audit_outbox WHERE tenant_id = @t AND operation = @o", ("t", s.Tenant.TenantId.Value), ("o", operacao));

    private async Task<string> EmitirTokenAsync(Cena s)
    {
        await using var escopo = banco.NovoEscopo(s.Admin);
        return (await escopo.ServiceProvider.GetRequiredService<PasswordService>().IssueResetAsync(s.Org, s.Usuario.Id)).Token;
    }

    private Task<long> TokensVivosAsync(Cena s) =>
        EscalarAsync("SELECT count(*) FROM identity.password_reset_tokens WHERE tenant_id = @t AND user_id = @u AND used_at IS NULL AND revoked_at IS NULL", ("t", s.Tenant.TenantId.Value), ("u", s.Usuario.Id));

    private Task<long> TokensUsadosAsync(Cena s) =>
        EscalarAsync("SELECT count(*) FROM identity.password_reset_tokens WHERE tenant_id = @t AND user_id = @u AND used_at IS NOT NULL", ("t", s.Tenant.TenantId.Value), ("u", s.Usuario.Id));

    // ------------------------------------------------------------------ dublê: a porta entrega um evento de OUTRO tenant (a persistência recusa; a falha vem DEPOIS de todos os outros passos)

    /// <summary>Uma porta de autenticação que, na troca de credencial, substitui o evento de sucesso por um de OUTRO tenant: o último passo da transação (a gravação do evento) falha.</summary>
    public class PortaComEventoAdulterado : DispatchProxy
    {
        public IAuthenticationStore Alvo { get; set; } = null!;

        public PendingAudit Adulterada { get; set; } = null!;

        public static IAuthenticationStore Criar(IAuthenticationStore alvo)
        {
            var proxy = Create<IAuthenticationStore, PortaComEventoAdulterado>();
            var porta = (PortaComEventoAdulterado)(object)proxy;
            porta.Alvo = alvo;
            porta.Adulterada = PendingAudit.Create(
                new TenantId(Guid.NewGuid()), new AuditEntry("identity.password.change", "user", Guid.NewGuid().ToString(), AuditOutcome.Success), null, "teste", DateTimeOffset.UtcNow);
            return proxy;
        }

        protected override object? Invoke(MethodInfo? metodo, object?[]? argumentos)
        {
            if (metodo!.Name == nameof(IAuthenticationStore.ReplaceCredentialAsync))
            {
                argumentos![0] = ((CredentialChange)argumentos[0]!) with { Success = Adulterada };
            }

            try
            {
                return metodo.Invoke(Alvo, argumentos);
            }
            catch (TargetInvocationException ex)
            {
                ExceptionDispatchInfo.Capture(ex.InnerException!).Throw();
                throw;
            }
        }
    }

    private PasswordService SenhaComFalha(IServiceProvider sp)
    {
        var admin = sp.GetRequiredService<UserAdminService>();
        var store = sp.GetRequiredService<IUserAdminStore>();
        return new PasswordService(
            sp.GetRequiredService<ITenantDirectory>(), PortaComEventoAdulterado.Criar(sp.GetRequiredService<IAuthenticationStore>()), sp.GetRequiredService<IGrantRepository>(), sp.GetRequiredService<IOrganizationDirectory>(),
            sp.GetRequiredService<PasswordHasher>(), sp.GetRequiredService<IdentityOptions>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<IAuditWriter>(),
            sp.GetRequiredService<IRequestContextAccessor>(), admin, store, new UserAdmissionGuard(store));
    }

    // ------------------------------------------------------------------ trocar a PRÓPRIA senha

    [Fact]
    public async Task Trocar_a_propria_senha_confirma_hash_revogacao_bloqueio_e_eventos_juntos_e_sem_a_trava_de_admissao_do_tenant()
    {
        var s = await MontarAsync("e0604-troca");
        var sessoes = await LogarAsync(s, 3);
        var hashAntes = await HashAsync(s);

        // Um erro na senha atual deixa uma contagem de bloqueio, que a troca bem-sucedida precisa zerar.
        await using (var escopoErro = banco.NovoEscopo(ComoUsuario(s, sessoes[0])))
        {
            await Assert.ThrowsAsync<IdentityValidationException>(() => escopoErro.ServiceProvider.GetRequiredService<PasswordService>().ChangeOwnPasswordAsync("senha-errada-123", "Nova-Senha-456!"));
        }

        Assert.Equal(1, await EscalarAsync("SELECT count(*) FROM identity.login_throttles WHERE tenant_id = @t AND throttle_key = @k", ("t", s.Tenant.TenantId.Value), ("k", s.Usuario.Email)));

        // A trava de admissão do tenant está retida por outra transação: a troca da própria senha NÃO a toma (não espera nem a disputa).
        await using var segurando = new NpgsqlConnection(TestDatabase.ConnectionString);
        await segurando.OpenAsync();
        await using (var trava = new NpgsqlCommand("SELECT pg_advisory_lock(hashtextextended(@k, 0))", segurando))
        {
            trava.Parameters.AddWithValue("k", UserAdmissionLock.KeyFor(s.Tenant.TenantId));
            await trava.ExecuteNonQueryAsync();
        }

        await using (var escopo = banco.NovoEscopo(ComoUsuario(s, sessoes[0])))
        {
            await escopo.ServiceProvider.GetRequiredService<PasswordService>().ChangeOwnPasswordAsync(s.Usuario.Senha, "Nova-Senha-456!").WaitAsync(TimeSpan.FromSeconds(20));
        }

        Assert.NotEqual(hashAntes, await HashAsync(s));
        Assert.Equal(1, await SessoesAtivasAsync(s)); // só a atual continua
        Assert.Equal(0, await EscalarAsync("SELECT count(*) FROM identity.login_throttles WHERE tenant_id = @t AND throttle_key = @k", ("t", s.Tenant.TenantId.Value), ("k", s.Usuario.Email)));
        Assert.Equal(1, await OutboxAsync(s, "identity.password.change"));
        Assert.Equal(1, await OutboxAsync(s, "identity.session.revoke-others"));

        // O evento: ator o próprio usuário, recurso o usuário; nenhuma coluna da linha contém a senha ou o hash.
        Assert.Equal(s.Usuario.Id.ToString(), await TextoAsync("SELECT resource_id FROM identity.audit_outbox WHERE tenant_id = @t AND operation = 'identity.password.change'", ("t", s.Tenant.TenantId.Value)));
        Assert.Equal(s.Usuario.Id.ToString(), await TextoAsync("SELECT actor_user_id::text FROM identity.audit_outbox WHERE tenant_id = @t AND operation = 'identity.password.change'", ("t", s.Tenant.TenantId.Value)));
        var linha = await TextoAsync("SELECT row_to_json(a)::text FROM identity.audit_outbox a WHERE tenant_id = @t AND operation = 'identity.password.change'", ("t", s.Tenant.TenantId.Value));
        Assert.DoesNotContain("Nova-Senha-456!", linha);
        Assert.DoesNotContain(await HashAsync(s), linha);

        await segurando.CloseAsync();
    }

    [Fact]
    public async Task Falha_na_gravacao_do_evento_desfaz_a_troca_inteira_e_a_nova_tentativa_deixa_um_unico_evento()
    {
        var s = await MontarAsync("e0604-falha");
        var sessoes = await LogarAsync(s, 3);
        var hashAntes = await HashAsync(s);
        await EmitirTokenAsync(s);
        Assert.Equal(1, await TokensVivosAsync(s));

        // Erro na senha atual antes, para haver contagem de bloqueio a preservar.
        await using (var escopoErro = banco.NovoEscopo(ComoUsuario(s, sessoes[0])))
        {
            await Assert.ThrowsAsync<IdentityValidationException>(() => escopoErro.ServiceProvider.GetRequiredService<PasswordService>().ChangeOwnPasswordAsync("senha-errada-123", "Nova-Senha-456!"));
        }

        var outboxAntes = await EscalarAsync("SELECT count(*) FROM identity.audit_outbox WHERE tenant_id = @t", ("t", s.Tenant.TenantId.Value));

        await using (var escopo = banco.NovoEscopo(ComoUsuario(s, sessoes[0])))
        {
            await Assert.ThrowsAnyAsync<Exception>(() => SenhaComFalha(escopo.ServiceProvider).ChangeOwnPasswordAsync(s.Usuario.Senha, "Nova-Senha-456!"));
        }

        // Nada do que a transação já tinha feito (hash, revogação das sessões, revogação dos tokens, zeramento do bloqueio) sobrevive; nenhum evento de sucesso.
        Assert.Equal(hashAntes, await HashAsync(s));
        Assert.Equal(3, await SessoesAtivasAsync(s));
        Assert.Equal(1, await TokensVivosAsync(s));
        Assert.Equal(1, await EscalarAsync("SELECT count(*) FROM identity.login_throttles WHERE tenant_id = @t AND throttle_key = @k", ("t", s.Tenant.TenantId.Value), ("k", s.Usuario.Email)));
        Assert.Equal(outboxAntes, await EscalarAsync("SELECT count(*) FROM identity.audit_outbox WHERE tenant_id = @t", ("t", s.Tenant.TenantId.Value)));
        Assert.Equal(0, await OutboxAsync(s, "identity.password.change"));

        // Recuperação: a nova tentativa (serviço íntegro) funciona e deixa UM só evento de cada tipo.
        await using (var escopo = banco.NovoEscopo(ComoUsuario(s, sessoes[0])))
        {
            await escopo.ServiceProvider.GetRequiredService<PasswordService>().ChangeOwnPasswordAsync(s.Usuario.Senha, "Nova-Senha-456!");
        }

        Assert.NotEqual(hashAntes, await HashAsync(s));
        Assert.Equal(1, await SessoesAtivasAsync(s));
        Assert.Equal(1, await OutboxAsync(s, "identity.password.change"));
        Assert.Equal(1, await OutboxAsync(s, "identity.session.revoke-others"));
    }

    [Fact]
    public async Task O_evento_da_troca_e_entregue_a_trilha_pelo_Worker_uma_unica_vez_com_o_ator_original()
    {
        var s = await MontarAsync("e0604-entrega");
        var sessoes = await LogarAsync(s, 2);
        await using (var escopo = banco.NovoEscopo(ComoUsuario(s, sessoes[0])))
        {
            await escopo.ServiceProvider.GetRequiredService<PasswordService>().ChangeOwnPasswordAsync(s.Usuario.Senha, "Nova-Senha-456!");
        }

        for (var i = 0; i < 2; i++) // a segunda entrega não tem o que entregar e não duplica
        {
            await using var worker = banco.NovoEscopo(new RequestContext(s.Tenant.TenantId, "worker-reconciler"));
            await worker.ServiceProvider.GetRequiredService<IIdentityAuditOutbox>().FlushAsync(100, CancellationToken.None);
        }

        Assert.Equal(0, await OutboxAsync(s, "identity.password.change"));
        Assert.Equal(1, await EscalarAsync("SELECT count(*) FROM audit.audit_events WHERE tenant_id = @t AND operation = 'identity.password.change' AND outcome = 1 AND actor_user_id = @u", ("t", s.Tenant.TenantId.Value), ("u", s.Usuario.Id)));
        Assert.Equal(1, await EscalarAsync("SELECT count(*) FROM audit.audit_events WHERE tenant_id = @t AND operation = 'identity.session.revoke-others' AND outcome = 1", ("t", s.Tenant.TenantId.Value)));
    }

    [Fact]
    public async Task Senha_atual_errada_continua_negada_de_forma_direta_sem_outbox_e_sem_trocar_nada()
    {
        var s = await MontarAsync("e0604-negada");
        var sessoes = await LogarAsync(s, 2);
        var hashAntes = await HashAsync(s);

        await using (var escopo = banco.NovoEscopo(ComoUsuario(s, sessoes[0])))
        {
            await Assert.ThrowsAsync<IdentityValidationException>(() => escopo.ServiceProvider.GetRequiredService<PasswordService>().ChangeOwnPasswordAsync("senha-errada-123", "Nova-Senha-456!"));
        }

        Assert.Equal(hashAntes, await HashAsync(s));
        Assert.Equal(2, await SessoesAtivasAsync(s));
        Assert.Equal(0, await OutboxAsync(s, "identity.password.change"));
        Assert.Equal(1, await EscalarAsync("SELECT count(*) FROM audit.audit_events WHERE tenant_id = @t AND operation = 'identity.password.change' AND outcome = 2 AND actor_user_id = @u", ("t", s.Tenant.TenantId.Value), ("u", s.Usuario.Id)));
    }

    // ------------------------------------------------------------------ resgate de redefinição (usuário ativo)

    [Fact]
    public async Task Resgate_de_usuario_ativo_confirma_consumo_hash_revogacao_e_evento_juntos()
    {
        var s = await MontarAsync("e0604-resgate");
        await LogarAsync(s, 3);
        var token = await EmitirTokenAsync(s);
        var hashAntes = await HashAsync(s);

        await using (var escopo = banco.NovoEscopo(new RequestContext(s.Tenant.TenantId, "anonimo")))
        {
            await escopo.ServiceProvider.GetRequiredService<PasswordService>().RedeemResetAsync(s.Usuario.TenantSlug, s.Usuario.Email, token, "Nova-Senha-456!");
        }

        Assert.NotEqual(hashAntes, await HashAsync(s));
        Assert.Equal(0, await SessoesAtivasAsync(s)); // TODAS as sessões
        Assert.Equal(1, await TokensUsadosAsync(s)); // UsedAt: a evidência durável do resgate (não é garantia de entrega do evento)
        Assert.Equal(0, await TokensVivosAsync(s));
        Assert.Equal(1, await OutboxAsync(s, "identity.password.reset.redeem")); // a garantia de entrega é a linha da outbox, na mesma transação
        Assert.Equal("authentication", await TextoAsync("SELECT actor_origin FROM identity.audit_outbox WHERE tenant_id = @t AND operation = 'identity.password.reset.redeem'", ("t", s.Tenant.TenantId.Value)));
        Assert.Equal(s.Usuario.Id.ToString(), await TextoAsync("SELECT actor_user_id::text FROM identity.audit_outbox WHERE tenant_id = @t AND operation = 'identity.password.reset.redeem'", ("t", s.Tenant.TenantId.Value)));
        var linha = await TextoAsync("SELECT row_to_json(a)::text FROM identity.audit_outbox a WHERE tenant_id = @t AND operation = 'identity.password.reset.redeem'", ("t", s.Tenant.TenantId.Value));
        Assert.DoesNotContain("Nova-Senha-456!", linha);
        Assert.DoesNotContain(token, linha);

        // O token não vale de novo.
        await using var outra = banco.NovoEscopo(new RequestContext(s.Tenant.TenantId, "anonimo"));
        await Assert.ThrowsAsync<InvalidPasswordResetException>(() => outra.ServiceProvider.GetRequiredService<PasswordService>().RedeemResetAsync(s.Usuario.TenantSlug, s.Usuario.Email, token, "Outra-Senha-789!"));
        Assert.Equal(1, await OutboxAsync(s, "identity.password.reset.redeem"));
    }

    [Fact]
    public async Task Falha_na_gravacao_do_evento_do_resgate_nao_consome_o_token_nem_troca_a_senha_e_o_mesmo_token_funciona_depois()
    {
        var s = await MontarAsync("e0604-resgate-falha");
        await LogarAsync(s, 2);
        var token = await EmitirTokenAsync(s);
        var hashAntes = await HashAsync(s);

        await using (var escopo = banco.NovoEscopo(new RequestContext(s.Tenant.TenantId, "anonimo")))
        {
            await Assert.ThrowsAnyAsync<Exception>(() => SenhaComFalha(escopo.ServiceProvider).RedeemResetAsync(s.Usuario.TenantSlug, s.Usuario.Email, token, "Nova-Senha-456!"));
        }

        Assert.Equal(hashAntes, await HashAsync(s));
        Assert.Equal(2, await SessoesAtivasAsync(s));
        Assert.Equal(0, await TokensUsadosAsync(s)); // o consumo do token foi desfeito junto
        Assert.Equal(1, await TokensVivosAsync(s));
        Assert.Equal(0, await OutboxAsync(s, "identity.password.reset.redeem"));

        await using (var escopo = banco.NovoEscopo(new RequestContext(s.Tenant.TenantId, "anonimo")))
        {
            await escopo.ServiceProvider.GetRequiredService<PasswordService>().RedeemResetAsync(s.Usuario.TenantSlug, s.Usuario.Email, token, "Nova-Senha-456!");
        }

        Assert.NotEqual(hashAntes, await HashAsync(s));
        Assert.Equal(1, await OutboxAsync(s, "identity.password.reset.redeem"));
    }

    // ------------------------------------------------------------------ primeiro acesso (admissão pendente, sob a trava de admissão)

    [Fact]
    public async Task Primeiro_acesso_confirma_consumo_hash_ativacao_e_evento_juntos_e_a_falha_desfaz_tudo_inclusive_a_reserva()
    {
        var s = await MontarAsync("e0604-primeiro");
        var email = $"novo{Guid.NewGuid():N}"[..14] + "@teste.local";
        Guid novo;
        string tokenDoNovo;
        await using (var escopo = banco.NovoEscopo(s.Admin))
        {
            var admitido = await escopo.ServiceProvider.GetRequiredService<UserAdminService>().AdmitAsync(s.Org, email, "Novo Usuário", Role.User, null);
            novo = admitido.User.Id;
            tokenDoNovo = admitido.Token;
        }

        var hashPendente = await TextoAsync("SELECT password_hash FROM identity.users WHERE tenant_id = @t AND id = @u", ("t", s.Tenant.TenantId.Value), ("u", novo));

        await using (var escopo = banco.NovoEscopo(new RequestContext(s.Tenant.TenantId, "anonimo")))
        {
            await Assert.ThrowsAnyAsync<Exception>(() => SenhaComFalha(escopo.ServiceProvider).RedeemResetAsync(s.Usuario.TenantSlug, email, tokenDoNovo, "Nova-Senha-456!"));
        }

        // Falha no último passo: o usuário segue pendente, a senha e a reserva (o token) intactos e sem evento.
        Assert.Equal("Pending", await TextoAsync("SELECT status FROM identity.users WHERE tenant_id = @t AND id = @u", ("t", s.Tenant.TenantId.Value), ("u", novo)));
        Assert.Equal(hashPendente, await TextoAsync("SELECT password_hash FROM identity.users WHERE tenant_id = @t AND id = @u", ("t", s.Tenant.TenantId.Value), ("u", novo)));
        Assert.Equal(1, await EscalarAsync("SELECT count(*) FROM identity.password_reset_tokens WHERE tenant_id = @t AND user_id = @u AND used_at IS NULL AND revoked_at IS NULL", ("t", s.Tenant.TenantId.Value), ("u", novo)));
        Assert.Equal(0, await OutboxAsync(s, "identity.password.reset.redeem"));

        await using (var escopo = banco.NovoEscopo(new RequestContext(s.Tenant.TenantId, "anonimo")))
        {
            await escopo.ServiceProvider.GetRequiredService<PasswordService>().RedeemResetAsync(s.Usuario.TenantSlug, email, tokenDoNovo, "Nova-Senha-456!");
        }

        Assert.Equal("Active", await TextoAsync("SELECT status FROM identity.users WHERE tenant_id = @t AND id = @u", ("t", s.Tenant.TenantId.Value), ("u", novo)));
        Assert.NotEqual(hashPendente, await TextoAsync("SELECT password_hash FROM identity.users WHERE tenant_id = @t AND id = @u", ("t", s.Tenant.TenantId.Value), ("u", novo)));
        Assert.Equal(1, await OutboxAsync(s, "identity.password.reset.redeem"));
        Assert.Equal(1, await EscalarAsync("SELECT count(*) FROM identity.password_reset_tokens WHERE tenant_id = @t AND user_id = @u AND used_at IS NOT NULL", ("t", s.Tenant.TenantId.Value), ("u", novo)));
    }

    // ------------------------------------------------------------------ ordem canônica de travas (usuário, sessões, tokens) contra a desativação concorrente

    /// <summary>
    /// 07.1 (P3): a barreira reconhece APENAS a espera de um backend bloqueado pelo backend (PID) que o próprio teste segura. Antes contava qualquer backend do banco em espera de trava com "identity.users" na consulta, e uma espera de
    /// OUTRA conexão (outro teste, outro processo) satisfazia a barreira antes de a troca chegar à linha do usuário. Ver <see cref="BarreirasDeConcorrencia"/> (o banco de teste deve estar exclusivo).
    /// </summary>
    private static async Task EsperarBloqueioNaLinhaDoUsuarioAsync(int pidDaDesativacao) =>
        await BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(pidDaDesativacao, trechoDaConsulta: "identity.users");

    private static async Task ExecAsync(NpgsqlConnection conexao, string sql, params (string Nome, object Valor)[] parametros)
    {
        await using var comando = new NpgsqlCommand(sql, conexao);
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        await comando.ExecuteNonQueryAsync();
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Troca_de_credencial_com_varias_sessoes_nao_forma_ciclo_com_a_desativacao_concorrente(bool resgateDeToken)
    {
        // A desativação (DeactivateAsync) trava users -> sessões -> tokens. A troca de credencial toma a MESMA ordem, com a linha do usuário primeiro. Aqui a "desativação" segura a linha do usuário (como o seu UPDATE), a troca chega e espera,
        // e então a "desativação" faz o passo seguinte (revogar as sessões): se a troca já segurasse linhas de sessão, o ciclo seria detectado pelo PostgreSQL (40P01).
        var s = await MontarAsync(resgateDeToken ? "e0604-ciclo-resg" : "e0604-ciclo-troca");
        var sessoes = await LogarAsync(s, 3);
        var token = resgateDeToken ? await EmitirTokenAsync(s) : null;

        await using var desativacao = new NpgsqlConnection(TestDatabase.ConnectionString);
        await desativacao.OpenAsync();
        await ExecAsync(desativacao, "BEGIN");
        await ExecAsync(desativacao, "UPDATE identity.users SET display_name = display_name WHERE tenant_id = @t AND id = @u", ("t", s.Tenant.TenantId.Value), ("u", s.Usuario.Id));

        Task troca;
        if (resgateDeToken)
        {
            troca = Task.Run(async () =>
            {
                await using var escopo = banco.NovoEscopo(new RequestContext(s.Tenant.TenantId, "anonimo"));
                await escopo.ServiceProvider.GetRequiredService<PasswordService>().RedeemResetAsync(s.Usuario.TenantSlug, s.Usuario.Email, token!, "Nova-Senha-456!");
            });
        }
        else
        {
            troca = Task.Run(async () =>
            {
                await using var escopo = banco.NovoEscopo(ComoUsuario(s, sessoes[0]));
                await escopo.ServiceProvider.GetRequiredService<PasswordService>().ChangeOwnPasswordAsync(s.Usuario.Senha, "Nova-Senha-456!");
            });
        }

        await EsperarBloqueioNaLinhaDoUsuarioAsync(await BarreirasDeConcorrencia.PidDoBackendAsync(desativacao));
        Assert.False(troca.IsCompleted);

        // Passo seguinte da desativação: revoga as sessões e os tokens. Tem de passar de imediato (a troca não segura sessões nem tokens enquanto espera o usuário).
        await ExecAsync(desativacao, "UPDATE identity.sessions SET revoked_at = now() WHERE tenant_id = @t AND user_id = @u AND revoked_at IS NULL", ("t", s.Tenant.TenantId.Value), ("u", s.Usuario.Id));
        await ExecAsync(desativacao, "UPDATE identity.password_reset_tokens SET revoked_at = now() WHERE tenant_id = @t AND user_id = @u AND used_at IS NULL AND revoked_at IS NULL", ("t", s.Tenant.TenantId.Value), ("u", s.Usuario.Id));
        await ExecAsync(desativacao, "COMMIT");

        if (resgateDeToken)
        {
            // O token foi revogado pela desativação antes de a troca poder consumi-lo: o resgate é recusado (sem 5xx, sem deadlock).
            await Assert.ThrowsAsync<InvalidPasswordResetException>(() => troca.WaitAsync(TimeSpan.FromSeconds(30)));
        }
        else
        {
            // E071-08-03: a "desativação" revogou a sessão que autorizou a troca antes de a troca ganhar a linha do usuário: a troca é recusada (a sessão já não vale), sem deadlock e sem 5xx.
            await Assert.ThrowsAsync<AuthenticationRequiredException>(() => troca.WaitAsync(TimeSpan.FromSeconds(30)));
        }
    }

    // ------------------------------------------------------------------ primeiro acesso: a ativação perdida desfaz tudo

    [Fact]
    public async Task Primeiro_acesso_cuja_ativacao_perde_a_corrida_desfaz_token_senha_e_evento_e_responde_como_token_invalido()
    {
        var s = await MontarAsync("e0604-ativacao");
        var email = $"novo{Guid.NewGuid():N}"[..14] + "@teste.local";
        Guid novo;
        string tokenDoNovo;
        await using (var escopo = banco.NovoEscopo(s.Admin))
        {
            var admitido = await escopo.ServiceProvider.GetRequiredService<UserAdminService>().AdmitAsync(s.Org, email, "Novo Usuário", Role.User, null);
            novo = admitido.User.Id;
            tokenDoNovo = admitido.Token;
        }

        var hashAntes = await TextoAsync("SELECT password_hash FROM identity.users WHERE tenant_id = @t AND id = @u", ("t", s.Tenant.TenantId.Value), ("u", novo));

        // O resgate chega e espera a trava de admissão; enquanto espera, o usuário deixa de estar pendente (estado diferente quando a ativação for tentada).
        await using var segurando = new NpgsqlConnection(TestDatabase.ConnectionString);
        await segurando.OpenAsync();
        await ExecAsync(segurando, "SELECT pg_advisory_lock(hashtextextended(@k, 0))", ("k", UserAdmissionLock.KeyFor(s.Tenant.TenantId)));
        var resgate = Task.Run(async () =>
        {
            await using var escopo = banco.NovoEscopo(new RequestContext(s.Tenant.TenantId, "anonimo"));
            await escopo.ServiceProvider.GetRequiredService<PasswordService>().RedeemResetAsync(s.Usuario.TenantSlug, email, tokenDoNovo, "Nova-Senha-456!");
        });
        // 07.1 (P3): o backend DO RESGATE esperando a trava de admissão que ESTA conexão segura (e não qualquer trava advisory ainda não concedida no banco).
        await BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(await BarreirasDeConcorrencia.PidDoBackendAsync(segurando));

        await ExecAsync(segurando, "UPDATE identity.users SET status = 'Inactive' WHERE tenant_id = @t AND id = @u", ("t", s.Tenant.TenantId.Value), ("u", novo));
        await ExecAsync(segurando, "SELECT pg_advisory_unlock(hashtextextended(@k, 0))", ("k", UserAdmissionLock.KeyFor(s.Tenant.TenantId)));

        await Assert.ThrowsAsync<InvalidPasswordResetException>(() => resgate.WaitAsync(TimeSpan.FromSeconds(30)));
        Assert.Equal("Inactive", await TextoAsync("SELECT status FROM identity.users WHERE tenant_id = @t AND id = @u", ("t", s.Tenant.TenantId.Value), ("u", novo)));
        Assert.Equal(hashAntes, await TextoAsync("SELECT password_hash FROM identity.users WHERE tenant_id = @t AND id = @u", ("t", s.Tenant.TenantId.Value), ("u", novo)));
        Assert.Equal(0, await EscalarAsync("SELECT count(*) FROM identity.password_reset_tokens WHERE tenant_id = @t AND user_id = @u AND used_at IS NOT NULL", ("t", s.Tenant.TenantId.Value), ("u", novo)));
        Assert.Equal(0, await OutboxAsync(s, "identity.password.reset.redeem"));
    }
}
