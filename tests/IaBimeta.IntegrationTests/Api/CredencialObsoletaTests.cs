using System.Reflection;
using System.Security.Cryptography;
using IaBimeta.Audit.Contracts.Commands;
using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Contracts;
using IaBimeta.Tenancy.Contracts.Queries;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// 07.1, achado E071-08-03 (P1): a senha era validada ANTES da trava que protege a alteração da credencial ou a criação da sessão, e a persistência posterior não conferia se a credencial validada continuava vigente. Uma redefinição
/// concorrente confirmava (e invalidava a senha anterior), mas a troca da própria senha, o login e a regravação técnica do hash (rehash) ainda produziam efeito baseado na senha antiga. A garantia agora: a validação é VINCULADA à efetivação
/// (comparação condicional do hash validado, sob a trava de linha do usuário); uma validação obsoleta não sobrescreve a credencial redefinida, não cria sessão utilizável e não regrava hash substituído.
///
/// Dois tipos de barreira, contra PostgreSQL real: (1) a PORTA de autenticação é decorada para PARAR a operação no instante entre a validação e a efetivação (determinístico, sem sono); (2) uma conexão do teste segura a linha do usuário
/// e a operação é observada ESPERANDO esse backend (<see cref="BarreirasDeConcorrencia"/>, por PID). CONDIÇÃO: o banco de teste deve estar exclusivo.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class CredencialObsoletaTests(PostgresFixture banco)
{
    private const string SenhaRedefinida = "Redefinida-222-Segura!";
    private const string SenhaDaTroca = "Troca-Obsoleta-111!";

    // ------------------------------------------------------------------ dublê: para a operação ANTES de efetivar (a primeira chamada ao método) e a libera quando o teste mandar

    public class PortaComPausa : DispatchProxy
    {
        private int _chamadas;

        public IAuthenticationStore Alvo { get; set; } = null!;

        public string Metodo { get; set; } = string.Empty;

        public TaskCompletionSource Chegou { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public TaskCompletionSource Liberar { get; } = new(TaskCreationOptions.RunContinuationsAsynchronously);

        public static (IAuthenticationStore Porta, PortaComPausa Controle) Criar(IAuthenticationStore alvo, string metodo)
        {
            var proxy = Create<IAuthenticationStore, PortaComPausa>();
            var controle = (PortaComPausa)(object)proxy;
            controle.Alvo = alvo;
            controle.Metodo = metodo;
            return (proxy, controle);
        }

        protected override object? Invoke(MethodInfo? metodo, object?[]? argumentos)
        {
            if (metodo!.Name != Metodo || Interlocked.Increment(ref _chamadas) != 1)
            {
                return Encaminhar(metodo, argumentos);
            }

            if (metodo.ReturnType == typeof(Task))
            {
                return PausarAsync(metodo, argumentos);
            }

            return typeof(PortaComPausa).GetMethod(nameof(PausarComRetornoAsync), BindingFlags.NonPublic | BindingFlags.Instance)!
                .MakeGenericMethod(metodo.ReturnType.GetGenericArguments()[0]).Invoke(this, new object?[] { metodo, argumentos });
        }

        private object? Encaminhar(MethodInfo metodo, object?[]? argumentos)
        {
            try
            {
                return metodo.Invoke(Alvo, argumentos);
            }
            catch (TargetInvocationException ex)
            {
                System.Runtime.ExceptionServices.ExceptionDispatchInfo.Capture(ex.InnerException!).Throw();
                throw;
            }
        }

        private async Task PausarAsync(MethodInfo metodo, object?[]? argumentos)
        {
            Chegou.TrySetResult();
            await Liberar.Task;
            await (Task)Encaminhar(metodo, argumentos)!;
        }

        private async Task<T> PausarComRetornoAsync<T>(MethodInfo metodo, object?[]? argumentos)
        {
            Chegou.TrySetResult();
            await Liberar.Task;
            return await (Task<T>)Encaminhar(metodo, argumentos)!;
        }
    }

    // ------------------------------------------------------------------ apoio

    private sealed record Cena(TenantInfo Tenant, Guid Org, UsuarioCriado Usuario, RequestContext Admin);

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var tenant = await banco.RegistrarTenantAsync(prefixo);
        var org = (await banco.CriarOrganizacaoAsync(tenant, "Organização " + prefixo)).Id;
        var usuario = await banco.CriarUsuarioAsync(tenant, org, Role.Attendant);
        var adm = await banco.CriarUsuarioAsync(tenant, org, Role.OrganizationAdmin);
        return new Cena(tenant, org, usuario, PostgresFixture.ContextoDeUsuario(tenant, adm.Id, RolePermissions.Expand(Role.OrganizationAdmin, org).ToArray()));
    }

    private static async Task<T> ConsultarAsync<T>(string sql, params (string Nome, object Valor)[] parametros)
    {
        await using var conexao = new NpgsqlConnection(TestDatabase.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand(sql, conexao);
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        return (T)Convert.ChangeType((await comando.ExecuteScalarAsync())!, typeof(T));
    }

    private static async Task ExecutarAsync(string sql, params (string Nome, object Valor)[] parametros)
    {
        await using var conexao = new NpgsqlConnection(TestDatabase.ConnectionString);
        await conexao.OpenAsync();
        await using var comando = new NpgsqlCommand(sql, conexao);
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        await comando.ExecuteNonQueryAsync();
    }

    private Task<string> HashAsync(Cena s) =>
        ConsultarAsync<string>("SELECT password_hash FROM identity.users WHERE tenant_id = @t AND id = @u", ("t", s.Tenant.TenantId.Value), ("u", s.Usuario.Id));

    private Task<long> SessoesAtivasAsync(Cena s) =>
        ConsultarAsync<long>("SELECT count(*) FROM identity.sessions WHERE tenant_id = @t AND user_id = @u AND revoked_at IS NULL", ("t", s.Tenant.TenantId.Value), ("u", s.Usuario.Id));

    private Task<long> SessoesTotalAsync(Cena s) =>
        ConsultarAsync<long>("SELECT count(*) FROM identity.sessions WHERE tenant_id = @t AND user_id = @u", ("t", s.Tenant.TenantId.Value), ("u", s.Usuario.Id));

    private Task<long> OutboxAsync(Cena s, string operacao) =>
        ConsultarAsync<long>("SELECT count(*) FROM identity.audit_outbox WHERE tenant_id = @t AND operation = @o", ("t", s.Tenant.TenantId.Value), ("o", operacao));

    private RequestContext ComoUsuario(Cena s, Guid sessaoAtual) =>
        new(s.Tenant.TenantId, "teste-integracao", new ActorPrincipal(s.Usuario.Id, sessaoAtual, RolePermissions.Expand(Role.Attendant, s.Org).ToArray()));

    private async Task<string> LogarAsync(Cena s, string? senha = null)
    {
        await using var escopo = banco.NovoEscopo();
        return (await escopo.ServiceProvider.GetRequiredService<AuthenticationService>().LoginAsync(s.Usuario.TenantSlug, s.Usuario.Email, senha ?? s.Usuario.Senha)).Token;
    }

    private async Task<Guid> SessaoMaisAntigaAsync(Cena s) =>
        ConsultarGuid(await ConsultarAsync<string>("SELECT id::text FROM identity.sessions WHERE tenant_id = @t AND user_id = @u AND revoked_at IS NULL ORDER BY created_at, id LIMIT 1", ("t", s.Tenant.TenantId.Value), ("u", s.Usuario.Id)));

    private static Guid ConsultarGuid(string texto) => Guid.Parse(texto);

    /// <summary>A redefinição COMPLETA (emissão pelo administrador + resgate do token): confirma, troca o hash e revoga todas as sessões.</summary>
    private async Task RedefinirAsync(Cena s, string novaSenha)
    {
        string token;
        await using (var escopo = banco.NovoEscopo(s.Admin))
        {
            token = (await escopo.ServiceProvider.GetRequiredService<PasswordService>().IssueResetAsync(s.Org, s.Usuario.Id)).Token;
        }

        await using var anonimo = banco.NovoEscopo(new RequestContext(s.Tenant.TenantId, "anonimo"));
        await anonimo.ServiceProvider.GetRequiredService<PasswordService>().RedeemResetAsync(s.Usuario.TenantSlug, s.Usuario.Email, token, novaSenha);
    }

    private static PasswordService SenhaCom(IServiceProvider sp, IAuthenticationStore porta)
    {
        var admin = sp.GetRequiredService<UserAdminService>();
        var store = sp.GetRequiredService<IUserAdminStore>();
        return new PasswordService(
            sp.GetRequiredService<ITenantDirectory>(), porta, sp.GetRequiredService<IGrantRepository>(), sp.GetRequiredService<IOrganizationDirectory>(),
            sp.GetRequiredService<PasswordHasher>(), sp.GetRequiredService<IdentityOptions>(), sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<IAuditWriter>(),
            sp.GetRequiredService<IRequestContextAccessor>(), admin, store, new UserAdmissionGuard(store));
    }

    private static AuthenticationService LoginCom(IServiceProvider sp, IAuthenticationStore porta) =>
        new(sp.GetRequiredService<ITenantDirectory>(), porta, sp.GetRequiredService<ISessionRepository>(), sp.GetRequiredService<PasswordHasher>(), sp.GetRequiredService<IdentityOptions>(),
            sp.GetRequiredService<TimeProvider>(), sp.GetRequiredService<IAuditWriter>(), sp.GetRequiredService<IRequestContextAccessor>(), sp.GetService<ITenantOperationGate>());

    /// <summary>O USO efetivo do token: o mesmo critério da autenticação por requisição (a sessão existe, não foi revogada nem expirou e o usuário continua ativo).</summary>
    private async Task<bool> TokenUtilizavelAsync(Cena s, string token)
    {
        await using var escopo = banco.NovoEscopo();
        var store = escopo.ServiceProvider.GetRequiredService<IAuthenticationStore>();
        if (!SessionTokens.TryHash(token, out var hash, out _))
        {
            return false;
        }

        var sessao = await store.FindSessionByTokenHashAsync(hash, default);
        var usuario = await store.FindUserByIdAsync(s.Tenant.TenantId, s.Usuario.Id, default);
        return sessao is not null && sessao.IsActiveAt(DateTimeOffset.UtcNow) && usuario is { Status: UserStatus.Active };
    }

    /// <summary>Hash PBKDF2 com menos iterações que as do serviço: o login o valida e pede a regravação técnica (rehash).</summary>
    private static string HashLegado(string senha)
    {
        var sal = RandomNumberGenerator.GetBytes(PasswordHasher.SaltSize);
        var derivado = Rfc2898DeriveBytes.Pbkdf2(senha, sal, 1_000, HashAlgorithmName.SHA256, PasswordHasher.HashSize);
        return $"{PasswordHasher.Algorithm}$1000${Convert.ToBase64String(sal)}${Convert.ToBase64String(derivado)}";
    }

    private Task DefinirHashAsync(Cena s, string hash) =>
        ExecutarAsync("UPDATE identity.users SET password_hash = @h WHERE tenant_id = @t AND id = @u", ("h", hash), ("t", s.Tenant.TenantId.Value), ("u", s.Usuario.Id));

    private async Task AssertSemSegredosNaOutboxAsync(Cena s, params string[] segredos)
    {
        var linhas = await ConsultarAsync<string>("SELECT coalesce(string_agg(row_to_json(a)::text, ' '), '') FROM identity.audit_outbox a WHERE tenant_id = @t", ("t", s.Tenant.TenantId.Value));
        foreach (var segredo in segredos)
        {
            Assert.DoesNotContain(segredo, linhas);
        }
    }

    // ------------------------------------------------------------------ 1. troca da própria senha x redefinição

    [Fact]
    public async Task Troca_da_propria_senha_validada_antes_da_redefinicao_nao_sobrescreve_a_credencial_redefinida()
    {
        var s = await MontarAsync("e0803-troca");
        await LogarAsync(s);
        await LogarAsync(s);
        var sessaoAtual = await SessaoMaisAntigaAsync(s);
        var hashAntes = await HashAsync(s);

        await using var escopoTroca = banco.NovoEscopo(ComoUsuario(s, sessaoAtual));
        var (porta, pausa) = PortaComPausa.Criar(escopoTroca.ServiceProvider.GetRequiredService<IAuthenticationStore>(), nameof(IAuthenticationStore.ReplaceCredentialAsync));
        var troca = Task.Run(() => SenhaCom(escopoTroca.ServiceProvider, porta).ChangeOwnPasswordAsync(s.Usuario.Senha, SenhaDaTroca));

        await pausa.Chegou.Task.WaitAsync(TimeSpan.FromSeconds(30)); // a senha atual JÁ foi validada; a persistência ainda não aconteceu
        await RedefinirAsync(s, SenhaRedefinida); // a redefinição confirma: troca o hash e revoga todas as sessões
        var hashRedefinido = await HashAsync(s);
        Assert.NotEqual(hashAntes, hashRedefinido);
        Assert.Equal(0, await SessoesAtivasAsync(s));

        pausa.Liberar.SetResult();
        await Assert.ThrowsAsync<AuthenticationRequiredException>(() => troca.WaitAsync(TimeSpan.FromSeconds(30))); // a redefinição revogou a sessão que autorizou a troca: a troca nem tem mais autoridade (equivale a chegar depois: 401)

        // A credencial redefinida NÃO foi sobrescrita: continua a da redefinição, a nova senha funciona, a anterior e a da troca obsoleta não.
        Assert.Equal(hashRedefinido, await HashAsync(s));
        Assert.Equal(0, await OutboxAsync(s, "identity.password.change")); // nenhum evento de sucesso para uma troca que não aconteceu
        Assert.Equal(1, await OutboxAsync(s, "identity.password.reset.redeem"));
        await Assert.ThrowsAsync<InvalidCredentialsException>(() => LogarAsync(s, s.Usuario.Senha));
        await Assert.ThrowsAsync<InvalidCredentialsException>(() => LogarAsync(s, SenhaDaTroca));
        Assert.True(await TokenUtilizavelAsync(s, await LogarAsync(s, SenhaRedefinida)));
        await AssertSemSegredosNaOutboxAsync(s, s.Usuario.Senha, SenhaDaTroca, SenhaRedefinida, hashAntes, hashRedefinido);
    }

    [Fact]
    public async Task Troca_da_propria_senha_validada_antes_de_outra_troca_nao_a_sobrescreve_e_o_resultado_e_o_da_serializacao()
    {
        var s = await MontarAsync("e0803-troca2");
        await LogarAsync(s);
        var sessaoAtual = await SessaoMaisAntigaAsync(s);

        await using var escopoA = banco.NovoEscopo(ComoUsuario(s, sessaoAtual));
        var (porta, pausa) = PortaComPausa.Criar(escopoA.ServiceProvider.GetRequiredService<IAuthenticationStore>(), nameof(IAuthenticationStore.ReplaceCredentialAsync));
        var trocaA = Task.Run(() => SenhaCom(escopoA.ServiceProvider, porta).ChangeOwnPasswordAsync(s.Usuario.Senha, SenhaDaTroca));
        await pausa.Chegou.Task.WaitAsync(TimeSpan.FromSeconds(30));

        await using (var escopoB = banco.NovoEscopo(ComoUsuario(s, sessaoAtual)))
        {
            await escopoB.ServiceProvider.GetRequiredService<PasswordService>().ChangeOwnPasswordAsync(s.Usuario.Senha, SenhaRedefinida);
        }

        var hashDeB = await HashAsync(s);
        pausa.Liberar.SetResult();
        await Assert.ThrowsAsync<IdentityValidationException>(() => trocaA.WaitAsync(TimeSpan.FromSeconds(30))); // a senha "atual" de A já não é a atual
        Assert.Equal(hashDeB, await HashAsync(s));
        Assert.Equal(1, await OutboxAsync(s, "identity.password.change"));
    }

    [Fact]
    public async Task Troca_da_propria_senha_com_a_credencial_alterada_enquanto_espera_a_linha_do_usuario_revalida_sob_a_trava()
    {
        // Barreira de PID: a outra "operação" segura a linha do usuário e já gravou o hash novo (não confirmado); a troca valida a senha antiga (lê o hash antigo), chega à trava e ESPERA esse backend.
        var s = await MontarAsync("e0803-troca-trava");
        await LogarAsync(s);
        var sessaoAtual = await SessaoMaisAntigaAsync(s);
        string hashDoOutro;
        await using (var escopoHash = banco.NovoEscopo())
        {
            hashDoOutro = escopoHash.ServiceProvider.GetRequiredService<PasswordHasher>().Hash(SenhaRedefinida);
        }

        await using var outro = await BackendDeTeste.AbrirAsync();
        await outro.ExecAsync("BEGIN");
        await outro.ExecAsync("UPDATE identity.users SET password_hash = @h WHERE tenant_id = @t AND id = @u", ("h", hashDoOutro), ("t", s.Tenant.TenantId.Value), ("u", s.Usuario.Id));

        var troca = Task.Run(async () =>
        {
            await using var escopo = banco.NovoEscopo(ComoUsuario(s, sessaoAtual));
            await escopo.ServiceProvider.GetRequiredService<PasswordService>().ChangeOwnPasswordAsync(s.Usuario.Senha, SenhaDaTroca);
        });
        await BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(outro.Pid, trechoDaConsulta: "identity.users");
        Assert.False(troca.IsCompleted);
        await outro.ExecAsync("COMMIT");

        await Assert.ThrowsAsync<IdentityValidationException>(() => troca.WaitAsync(TimeSpan.FromSeconds(30)));
        Assert.Equal(hashDoOutro, await HashAsync(s));
        Assert.Equal(0, await OutboxAsync(s, "identity.password.change"));
    }

    [Fact]
    public async Task Troca_da_propria_senha_cuja_sessao_foi_revogada_ou_cujo_usuario_foi_desativado_depois_da_validacao_nao_altera_a_credencial()
    {
        foreach (var desativar in new[] { false, true })
        {
            var s = await MontarAsync(desativar ? "e0803-troca-inativo" : "e0803-troca-sessao");
            await LogarAsync(s);
            var sessaoAtual = await SessaoMaisAntigaAsync(s);
            var hashAntes = await HashAsync(s);

            await using var escopo = banco.NovoEscopo(ComoUsuario(s, sessaoAtual));
            var (porta, pausa) = PortaComPausa.Criar(escopo.ServiceProvider.GetRequiredService<IAuthenticationStore>(), nameof(IAuthenticationStore.ReplaceCredentialAsync));
            var troca = Task.Run(() => SenhaCom(escopo.ServiceProvider, porta).ChangeOwnPasswordAsync(s.Usuario.Senha, SenhaDaTroca));
            await pausa.Chegou.Task.WaitAsync(TimeSpan.FromSeconds(30));

            // A sessão que autorizou a operação foi revogada (e, no segundo caso, o usuário foi desativado) DEPOIS da validação da senha.
            if (desativar)
            {
                await ExecutarAsync("UPDATE identity.users SET status = 'Inactive', status_changed_at = now() WHERE tenant_id = @t AND id = @u", ("t", s.Tenant.TenantId.Value), ("u", s.Usuario.Id));
            }

            await ExecutarAsync("UPDATE identity.sessions SET revoked_at = now() WHERE tenant_id = @t AND user_id = @u AND revoked_at IS NULL", ("t", s.Tenant.TenantId.Value), ("u", s.Usuario.Id));
            pausa.Liberar.SetResult();

            await Assert.ThrowsAsync<AuthenticationRequiredException>(() => troca.WaitAsync(TimeSpan.FromSeconds(30)));
            Assert.Equal(hashAntes, await HashAsync(s));
            Assert.Equal(0, await OutboxAsync(s, "identity.password.change"));
        }
    }

    // ------------------------------------------------------------------ 2. login x redefinição

    [Fact]
    public async Task Login_validado_antes_da_redefinicao_nao_cria_sessao_utilizavel_baseada_na_senha_anterior()
    {
        var s = await MontarAsync("e0803-login");
        await LogarAsync(s); // uma sessão legítima anterior (a redefinição a revoga)

        await using var escopo = banco.NovoEscopo();
        var (porta, pausa) = PortaComPausa.Criar(escopo.ServiceProvider.GetRequiredService<IAuthenticationStore>(), nameof(IAuthenticationStore.AddSessionAsync));
        var login = Task.Run(() => LoginCom(escopo.ServiceProvider, porta).LoginAsync(s.Usuario.TenantSlug, s.Usuario.Email, s.Usuario.Senha));
        await pausa.Chegou.Task.WaitAsync(TimeSpan.FromSeconds(30)); // a senha JÁ foi validada; a sessão ainda não existe

        await RedefinirAsync(s, SenhaRedefinida); // confirma e revoga todas as sessões
        Assert.Equal(0, await SessoesAtivasAsync(s));
        var sessoesAntes = await SessoesTotalAsync(s);
        pausa.Liberar.SetResult();

        LoginResult? resultado = null;
        try
        {
            resultado = await login.WaitAsync(TimeSpan.FromSeconds(30));
        }
        catch (InvalidCredentialsException)
        {
            // o esperado: a validação era obsoleta
        }

        // Nenhuma sessão utilizável nasceu da senha anterior (nem como linha: a obsoleta não chega a ser gravada), e o token, se algum foi devolvido, não vale.
        Assert.Null(resultado);
        Assert.Equal(0, await SessoesAtivasAsync(s));
        Assert.Equal(sessoesAntes, await SessoesTotalAsync(s));
        await Assert.ThrowsAsync<InvalidCredentialsException>(() => LogarAsync(s, s.Usuario.Senha));
        Assert.True(await TokenUtilizavelAsync(s, await LogarAsync(s, SenhaRedefinida)));
    }

    [Fact]
    public async Task Login_com_a_credencial_alterada_enquanto_espera_a_linha_do_usuario_revalida_e_recusa()
    {
        var s = await MontarAsync("e0803-login-trava");
        string hashDoOutro;
        await using (var escopoHash = banco.NovoEscopo())
        {
            hashDoOutro = escopoHash.ServiceProvider.GetRequiredService<PasswordHasher>().Hash(SenhaRedefinida);
        }

        await using var outro = await BackendDeTeste.AbrirAsync();
        await outro.ExecAsync("BEGIN");
        await outro.ExecAsync("UPDATE identity.users SET password_hash = @h WHERE tenant_id = @t AND id = @u", ("h", hashDoOutro), ("t", s.Tenant.TenantId.Value), ("u", s.Usuario.Id));

        var login = Task.Run(async () =>
        {
            await using var escopo = banco.NovoEscopo();
            return await escopo.ServiceProvider.GetRequiredService<AuthenticationService>().LoginAsync(s.Usuario.TenantSlug, s.Usuario.Email, s.Usuario.Senha);
        });
        await BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(outro.Pid, trechoDaConsulta: "identity.users");
        Assert.False(login.IsCompleted);
        await outro.ExecAsync("COMMIT");

        await Assert.ThrowsAsync<InvalidCredentialsException>(() => login.WaitAsync(TimeSpan.FromSeconds(30)));
        Assert.Equal(0, await SessoesTotalAsync(s));
    }

    [Fact]
    public async Task Login_validado_antes_de_outro_login_que_regrava_o_hash_revalida_e_entra_com_a_senha_vigente()
    {
        // Liveness: a regravação técnica de OUTRO login legítimo troca o hash (sal novo); o login obsoleto não pode falhar à toa nem ficar sem sessão.
        var s = await MontarAsync("e0803-login-rehash");
        await DefinirHashAsync(s, HashLegado(s.Usuario.Senha));

        await using var escopoA = banco.NovoEscopo();
        var (porta, pausa) = PortaComPausa.Criar(escopoA.ServiceProvider.GetRequiredService<IAuthenticationStore>(), nameof(IAuthenticationStore.AddSessionAsync));
        var loginA = Task.Run(() => LoginCom(escopoA.ServiceProvider, porta).LoginAsync(s.Usuario.TenantSlug, s.Usuario.Email, s.Usuario.Senha));
        await pausa.Chegou.Task.WaitAsync(TimeSpan.FromSeconds(30));

        await LogarAsync(s); // B: entra e regrava o hash com os parâmetros atuais
        var hashDeB = await HashAsync(s);
        Assert.StartsWith($"{PasswordHasher.Algorithm}${PostgresFixture.PasswordIterations}$", hashDeB);

        pausa.Liberar.SetResult();
        var resultado = await loginA.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(await TokenUtilizavelAsync(s, resultado.Token));
        Assert.Equal(2, await SessoesAtivasAsync(s));
        Assert.Equal(hashDeB, await HashAsync(s)); // o rehash obsoleto de A não desfez nem trocou o de B
    }

    // ------------------------------------------------------------------ 3. rehash x redefinição

    [Fact]
    public async Task Rehash_de_login_validado_antes_da_redefinicao_nao_restaura_a_credencial_substituida()
    {
        var s = await MontarAsync("e0803-rehash");
        await DefinirHashAsync(s, HashLegado(s.Usuario.Senha));

        await using var escopo = banco.NovoEscopo();
        var (porta, pausa) = PortaComPausa.Criar(escopo.ServiceProvider.GetRequiredService<IAuthenticationStore>(), nameof(IAuthenticationStore.UpdatePasswordHashAsync));
        var login = Task.Run(() => LoginCom(escopo.ServiceProvider, porta).LoginAsync(s.Usuario.TenantSlug, s.Usuario.Email, s.Usuario.Senha));
        await pausa.Chegou.Task.WaitAsync(TimeSpan.FromSeconds(30)); // a sessão JÁ foi criada; a regravação técnica ainda não

        await RedefinirAsync(s, SenhaRedefinida);
        var hashRedefinido = await HashAsync(s);
        pausa.Liberar.SetResult();
        var resultado = await login.WaitAsync(TimeSpan.FromSeconds(30)); // o login concluiu ANTES da redefinição (serialização válida); a sessão foi revogada por ela

        Assert.Equal(hashRedefinido, await HashAsync(s)); // o hash substituído não foi regravado por cima
        Assert.False(await TokenUtilizavelAsync(s, resultado.Token));
        await Assert.ThrowsAsync<InvalidCredentialsException>(() => LogarAsync(s, s.Usuario.Senha));
        Assert.True(await TokenUtilizavelAsync(s, await LogarAsync(s, SenhaRedefinida)));
    }

    [Fact]
    public async Task Rehash_legitimo_sem_concorrencia_continua_regravando_o_hash_com_os_parametros_atuais()
    {
        var s = await MontarAsync("e0803-rehash-ok");
        var legado = HashLegado(s.Usuario.Senha);
        await DefinirHashAsync(s, legado);

        Assert.True(await TokenUtilizavelAsync(s, await LogarAsync(s)));

        var hash = await HashAsync(s);
        Assert.NotEqual(legado, hash);
        Assert.StartsWith($"{PasswordHasher.Algorithm}${PostgresFixture.PasswordIterations}$", hash);
    }

    // ------------------------------------------------------------------ 4. ordem inversa: a operação confirma primeiro, a redefinição depois

    [Fact]
    public async Task Operacao_que_confirma_primeiro_e_depois_redefinida_vale_e_a_redefinicao_revoga_as_sessoes()
    {
        var s = await MontarAsync("e0803-inversa");
        await LogarAsync(s);
        var sessaoAtual = await SessaoMaisAntigaAsync(s);

        // (a) troca da própria senha confirma; a redefinição seguinte vence e revoga tudo.
        await using (var escopo = banco.NovoEscopo(ComoUsuario(s, sessaoAtual)))
        {
            await escopo.ServiceProvider.GetRequiredService<PasswordService>().ChangeOwnPasswordAsync(s.Usuario.Senha, SenhaDaTroca);
        }

        var tokenDoLogin = await LogarAsync(s, SenhaDaTroca); // (b) login com a credencial vigente: a sessão é legítima
        Assert.True(await TokenUtilizavelAsync(s, tokenDoLogin));
        Assert.Equal(2, await SessoesAtivasAsync(s)); // a atual da troca e a do login

        await RedefinirAsync(s, SenhaRedefinida);

        Assert.False(await TokenUtilizavelAsync(s, tokenDoLogin));
        Assert.Equal(0, await SessoesAtivasAsync(s));
        await Assert.ThrowsAsync<InvalidCredentialsException>(() => LogarAsync(s, SenhaDaTroca));
        Assert.True(await TokenUtilizavelAsync(s, await LogarAsync(s, SenhaRedefinida)));
        Assert.Equal(1, await OutboxAsync(s, "identity.password.change"));
    }

    // ------------------------------------------------------------------ 5. resgate x mudança de situação cadastral

    [Fact]
    public async Task Resgate_validado_antes_de_o_usuario_ser_desativado_nao_troca_a_senha_nem_consome_o_token()
    {
        var s = await MontarAsync("e0803-resgate-inativo");
        string token;
        await using (var escopo = banco.NovoEscopo(s.Admin))
        {
            token = (await escopo.ServiceProvider.GetRequiredService<PasswordService>().IssueResetAsync(s.Org, s.Usuario.Id)).Token;
        }

        var hashAntes = await HashAsync(s);
        await using var anonimo = banco.NovoEscopo(new RequestContext(s.Tenant.TenantId, "anonimo"));
        var (porta, pausa) = PortaComPausa.Criar(anonimo.ServiceProvider.GetRequiredService<IAuthenticationStore>(), nameof(IAuthenticationStore.ReplaceCredentialAsync));
        var resgate = Task.Run(() => SenhaCom(anonimo.ServiceProvider, porta).RedeemResetAsync(s.Usuario.TenantSlug, s.Usuario.Email, token, SenhaRedefinida));
        await pausa.Chegou.Task.WaitAsync(TimeSpan.FromSeconds(30)); // o usuário foi lido como ATIVO

        await ExecutarAsync("UPDATE identity.users SET status = 'Inactive', status_changed_at = now() WHERE tenant_id = @t AND id = @u", ("t", s.Tenant.TenantId.Value), ("u", s.Usuario.Id));
        pausa.Liberar.SetResult();

        await Assert.ThrowsAsync<InvalidPasswordResetException>(() => resgate.WaitAsync(TimeSpan.FromSeconds(30)));
        Assert.Equal(hashAntes, await HashAsync(s));
        Assert.Equal(0, await ConsultarAsync<long>("SELECT count(*) FROM identity.password_reset_tokens WHERE tenant_id = @t AND user_id = @u AND used_at IS NOT NULL", ("t", s.Tenant.TenantId.Value), ("u", s.Usuario.Id)));
        Assert.Equal(0, await OutboxAsync(s, "identity.password.reset.redeem"));
    }

    [Fact]
    public async Task Dois_resgates_simultaneos_do_mesmo_token_tem_um_unico_vencedor_e_a_credencial_do_vencedor_permanece()
    {
        var s = await MontarAsync("e0803-resgate-duplo");
        string token;
        await using (var escopo = banco.NovoEscopo(s.Admin))
        {
            token = (await escopo.ServiceProvider.GetRequiredService<PasswordService>().IssueResetAsync(s.Org, s.Usuario.Id)).Token;
        }

        async Task<bool> ResgatarAsync(string senha)
        {
            await using var anonimo = banco.NovoEscopo(new RequestContext(s.Tenant.TenantId, "anonimo"));
            try
            {
                await anonimo.ServiceProvider.GetRequiredService<PasswordService>().RedeemResetAsync(s.Usuario.TenantSlug, s.Usuario.Email, token, senha);
                return true;
            }
            catch (InvalidPasswordResetException)
            {
                return false;
            }
        }

        var resultados = await Task.WhenAll(ResgatarAsync(SenhaRedefinida), ResgatarAsync(SenhaDaTroca));
        Assert.Equal(1, resultados.Count(r => r));
        var vencedora = resultados[0] ? SenhaRedefinida : SenhaDaTroca;
        Assert.True(await TokenUtilizavelAsync(s, await LogarAsync(s, vencedora)));
        Assert.Equal(1, await OutboxAsync(s, "identity.password.reset.redeem"));
    }

    // ------------------------------------------------------------------ revisão: ExpectedStatus isolado e ordem inversa com barreira por PID

    [Fact]
    public async Task Troca_de_usuario_desativado_SEM_revogar_as_sessoes_e_recusada_pelo_status_esperado()
    {
        var s = await MontarAsync("e0803-status-isolado");
        await LogarAsync(s);
        var sessaoAtual = await SessaoMaisAntigaAsync(s);
        var hashAntes = await HashAsync(s);

        await using var escopo = banco.NovoEscopo(ComoUsuario(s, sessaoAtual));
        var (porta, pausa) = PortaComPausa.Criar(escopo.ServiceProvider.GetRequiredService<IAuthenticationStore>(), nameof(IAuthenticationStore.ReplaceCredentialAsync));
        var troca = Task.Run(() => SenhaCom(escopo.ServiceProvider, porta).ChangeOwnPasswordAsync(s.Usuario.Senha, SenhaDaTroca));
        await pausa.Chegou.Task.WaitAsync(TimeSpan.FromSeconds(30));

        // Só a situação cadastral muda: as sessões (inclusive a que autorizou a troca) continuam vivas e o hash é o mesmo, então só o status esperado pode recusar.
        await ExecutarAsync("UPDATE identity.users SET status = 'Inactive', status_changed_at = now() WHERE tenant_id = @t AND id = @u", ("t", s.Tenant.TenantId.Value), ("u", s.Usuario.Id));
        Assert.Equal(1, await SessoesAtivasAsync(s));
        pausa.Liberar.SetResult();

        await Assert.ThrowsAsync<AuthenticationRequiredException>(() => troca.WaitAsync(TimeSpan.FromSeconds(30)));
        Assert.Equal(hashAntes, await HashAsync(s));
        Assert.Equal(0, await OutboxAsync(s, "identity.password.change"));
    }

    [Fact]
    public async Task Login_que_ja_segura_a_linha_do_usuario_e_depois_redefinido_tem_a_sessao_nova_revogada()
    {
        // Ordem inversa com barreira por PID: o login (o AddSessionAsync REAL, dentro de uma transação que o teste mantém aberta) já tem o FOR SHARE da linha e a sessão ainda não confirmada; a redefinição chega, ESPERA esse backend,
        // e só depois do commit do login ganha a linha e revoga a sessão nova (as sessões são lidas depois da trava do usuário).
        var s = await MontarAsync("e0803-inversa-pid");
        var hashAntes = await HashAsync(s);

        await using var escopo = banco.NovoEscopo();
        var db = escopo.ServiceProvider.GetRequiredService<IaBimeta.Identity.Infrastructure.IdentityDbContext>();
        await using var transacao = await db.Database.BeginTransactionAsync();
        var pidDoLogin = ((NpgsqlConnection)db.Database.GetDbConnection()).ProcessID;
        var resultado = await escopo.ServiceProvider.GetRequiredService<AuthenticationService>().LoginAsync(s.Usuario.TenantSlug, s.Usuario.Email, s.Usuario.Senha);

        var redefinicao = Task.Run(() => RedefinirAsync(s, SenhaRedefinida));
        await BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(pidDoLogin, trechoDaConsulta: "identity.users");
        Assert.False(redefinicao.IsCompleted);
        await transacao.CommitAsync();
        await redefinicao.WaitAsync(TimeSpan.FromSeconds(30));

        Assert.False(await TokenUtilizavelAsync(s, resultado.Token));
        Assert.Equal(0, await SessoesAtivasAsync(s));
        Assert.NotEqual(hashAntes, await HashAsync(s));
        Assert.True(await TokenUtilizavelAsync(s, await LogarAsync(s, SenhaRedefinida)));
    }
}
