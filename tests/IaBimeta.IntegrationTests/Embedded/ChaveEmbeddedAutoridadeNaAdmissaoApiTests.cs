using System.Net;
using System.Net.Http.Json;
using IaBimeta.Identity.Domain;
using IaBimeta.IntegrationTests.Api;
using IaBimeta.SharedKernel;
using Npgsql;

namespace IaBimeta.IntegrationTests.Embedded;

/// <summary>
/// 07.1, achado E071-06-02 (P1): emitir ou rotacionar uma chave de integração é emitir uma CREDENCIAL, então a autoridade (EmbedManage) de quem a pede é decidida no ponto efetivo da admissão da operação, sob a trava de admissão do tenant
/// (a mesma que serializa toda alteração de autoridade), e não só antes de esperar a trava da conexão. Contra PostgreSQL real e o host real, com barreiras determinísticas (uma conexão auxiliar segura a trava; a requisição chega e fica
/// parada nela; só então a autoridade muda). A ordem de travas da emissão é: (1) admissão do tenant, (2) linha da conexão, (3) linhas das chaves; os testes registram a ordem observada em <c>pg_locks</c> por conexão.
/// Semântica do mecanismo: uma alteração de autoridade confirmada ANTES da admissão efetiva da emissão a impede; uma operação já admitida (que já detém a trava de admissão) termina e a alteração, que a espera, vem depois; chaves já
/// emitidas NUNCA são revogadas automaticamente e a validade das anteriores não muda.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class ChaveEmbeddedAutoridadeNaAdmissaoApiTests(PostgresFixture banco)
{
    private static void Configurar(Dictionary<string, string?> k) => k["Identity:EmbeddedLockTimeout"] = "00:00:30";

    // ------------------------------------------------------------------ apoio: SQL e barreiras

    private static async Task<NpgsqlConnection> AbrirAsync()
    {
        var conexao = new NpgsqlConnection(TestDatabase.ConnectionString);
        await conexao.OpenAsync();
        return conexao;
    }

    private static async Task ExecutarAsync(NpgsqlConnection conexao, string sql, params (string Nome, object Valor)[] parametros)
    {
        await using var comando = new NpgsqlCommand(sql, conexao);
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        await comando.ExecuteNonQueryAsync();
    }

    private static async Task<long> EscalarAsync(string sql, params (string Nome, object Valor)[] parametros)
    {
        await using var conexao = await AbrirAsync();
        await using var comando = new NpgsqlCommand(sql, conexao);
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        return Convert.ToInt64(await comando.ExecuteScalarAsync());
    }

    private static Task<long> ChavesAsync(EmbeddedCenario c) =>
        EscalarAsync("SELECT count(*) FROM identity.integration_keys WHERE tenant_id = @t AND connection_id = @c", ("t", c.Tenant.TenantId.Value), ("c", c.Conexao.Id));

    private static Task<long> ChavesComValidadeAsync(EmbeddedCenario c) =>
        EscalarAsync("SELECT count(*) FROM identity.integration_keys WHERE tenant_id = @t AND connection_id = @c AND expires_at IS NOT NULL", ("t", c.Tenant.TenantId.Value), ("c", c.Conexao.Id));

    private static Task<long> OutboxDeChaveAsync(EmbeddedCenario c) =>
        EscalarAsync("SELECT count(*) FROM identity.audit_outbox WHERE tenant_id = @t AND operation LIKE 'identity.embed.key.%'", ("t", c.Tenant.TenantId.Value));

    private static async Task EsperarAsync(Func<Task<bool>> condicao, string mensagem, int segundos = 20)
    {
        var limite = DateTime.UtcNow.AddSeconds(segundos);
        while (DateTime.UtcNow < limite)
        {
            if (await condicao())
            {
                return;
            }

            await Task.Delay(25);
        }

        throw new TimeoutException(mensagem);
    }

    /// <summary>
    /// A barreira de espera por PID: devolve o PID do backend que está em espera de trava BLOQUEADO PELO backend de <paramref name="holder"/>. Uma espera de OUTRA conexão (outro teste, outro processo) não satisfaz
    /// (a contagem global de <c>pg_locks WHERE NOT granted</c> que existia aqui era um falso positivo).
    /// </summary>
    private static async Task<int> EsperarBloqueadoPorAsync(NpgsqlConnection holder, string trecho) =>
        await BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(await BarreirasDeConcorrencia.PidDoBackendAsync(holder), trechoDaConsulta: trecho);


    /// <summary>Segura a trava de admissão do tenant (a MESMA chave da produção) numa conexão auxiliar até <see cref="LiberarAdmissaoAsync"/>.</summary>
    private static async Task<NpgsqlConnection> SegurarAdmissaoAsync(EmbeddedCenario c)
    {
        var conexao = await AbrirAsync();
        await ExecutarAsync(conexao, "SELECT pg_advisory_lock(hashtextextended(@k, 0))", ("k", UserAdmissionLock.KeyFor(c.Tenant.TenantId)));
        return conexao;
    }

    private static async Task LiberarAdmissaoAsync(NpgsqlConnection conexao, EmbeddedCenario c)
    {
        await ExecutarAsync(conexao, "SELECT pg_advisory_unlock(hashtextextended(@k, 0))", ("k", UserAdmissionLock.KeyFor(c.Tenant.TenantId)));
        await conexao.DisposeAsync();
    }

    /// <summary>Segura a linha da conexão Embedded (FOR UPDATE, a mesma que a emissão de chave toma) numa transação auxiliar.</summary>
    private static async Task<NpgsqlConnection> SegurarConexaoAsync(EmbeddedCenario c)
    {
        var conexao = await AbrirAsync();
        await ExecutarAsync(conexao, "BEGIN");
        await ExecutarAsync(conexao, "SELECT 1 FROM identity.integration_connections WHERE tenant_id = @t AND id = @c FOR UPDATE", ("t", c.Tenant.TenantId.Value), ("c", c.Conexao.Id));
        return conexao;
    }

    /// <summary>Um segundo administrador do tenant (o "outro administrador" que retira a autorização do primeiro).</summary>
    private async Task<string> OutroAdministradorAsync(EmbeddedCenario c)
    {
        var outro = await banco.CriarAdministradorDoTenantAsync(c.Tenant);
        return await c.Api.LoginAsync(outro);
    }

    private static Task<HttpResponseMessage> RetirarEmbedManageAsync(EmbeddedCenario c, string tokenDoOutro) =>
        c.Api.EnviarAsync(tokenDoOutro, HttpMethod.Put, $"/users/{c.Admin.Id}/permissions", new { organizationId = (Guid?)null, permission = "EmbedManage", effect = "Deny" });

    private static Task<HttpResponseMessage> EmitirAsync(EmbeddedCenario c, bool rotacionar) =>
        c.Api.EnviarAsync(c.TokenDoAdmin, HttpMethod.Post, rotacionar ? $"/embedded/connections/{c.Conexao.Id}/keys/rotate" : $"/embedded/connections/{c.Conexao.Id}/keys", new { });

    // ------------------------------------------------------------------ revogação confirmada ANTES da admissão efetiva

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Autorizacao_retirada_antes_da_admissao_efetiva_impede_a_emissao_e_a_rotacao_e_nada_e_gravado(bool rotacionar)
    {
        var c = await EmbeddedCenario.CriarAsync(banco, rotacionar ? "e0602-rot" : "e0602-cri", configurar: Configurar);
        await using var servidor = c.Api;
        var tokenDoOutro = await OutroAdministradorAsync(c);
        await EmbeddedTestSupport.EntregarTodaAuditoriaAsync(c.Api); // o preparo deixou eventos; só o que a operação deixar importa
        var chavesAntes = await ChavesAsync(c);
        var validadesAntes = await ChavesComValidadeAsync(c);
        var operacaoDoPedido = rotacionar ? "identity.embed.key.rotate" : "identity.embed.key.create";
        var sucessosNaTrilhaAntes = await EscalarAsync("SELECT count(*) FROM audit.audit_events WHERE tenant_id = @t AND operation = @o AND outcome = 1", ("t", c.Tenant.TenantId.Value), ("o", operacaoDoPedido));
        var outboxAntes = await OutboxDeChaveAsync(c);

        // Alguém segura a trava de admissão do tenant; a requisição do administrador chega e fica parada nela.
        var segurando = await SegurarAdmissaoAsync(c);
        var requisicao = EmitirAsync(c, rotacionar);
        _ = await EsperarBloqueadoPorAsync(segurando, "pg_advisory_xact_lock"); // a espera é a do backend DA EMISSÃO, bloqueado pelo NOSSO backend (espera de outra conexão não conta)
        Assert.False(requisicao.IsCompleted, "a emissão deveria estar parada na trava de admissão");

        // Ordem de travas: enquanto espera a admissão a requisição NÃO detém a linha da conexão (a admissão vem primeiro): quem a pede sem esperar a obtém.
        await using (var sonda = await AbrirAsync())
        {
            await ExecutarAsync(sonda, "BEGIN");
            await ExecutarAsync(sonda, "SELECT 1 FROM identity.integration_connections WHERE tenant_id = @t AND id = @c FOR UPDATE NOWAIT", ("t", c.Tenant.TenantId.Value), ("c", c.Conexao.Id));
            await ExecutarAsync(sonda, "ROLLBACK");
        }

        // A autorização do administrador é retirada (confirmada) ENQUANTO a emissão espera; a sessão e o principal da requisição continuam "válidos".
        await using (var direto = await AbrirAsync())
        {
            await ExecutarAsync(direto, "DELETE FROM identity.user_organization_grants WHERE tenant_id = @t AND user_id = @u", ("t", c.Tenant.TenantId.Value), ("u", c.Admin.Id));
        }

        await LiberarAdmissaoAsync(segurando, c);
        using var resposta = await requisicao.WaitAsync(TimeSpan.FromSeconds(30));
        var corpo = await resposta.Content.ReadAsStringAsync();

        Assert.Equal(HttpStatusCode.Forbidden, resposta.StatusCode);
        Assert.DoesNotContain("ibsk_", corpo); // nenhum segredo retornado
        Assert.DoesNotContain("ibk_", corpo);
        Assert.Equal(chavesAntes, await ChavesAsync(c)); // nenhuma chave nova na recusada
        Assert.Equal(validadesAntes, await ChavesComValidadeAsync(c)); // a validade das anteriores não mudou (a rotação não chegou a programar o fim delas)
        Assert.Equal(outboxAntes, await OutboxDeChaveAsync(c)); // nenhum evento de SUCESSO

        // A negação é auditada (direta), com o administrador como ator; e não há sucesso na trilha.
        await EmbeddedTestSupport.EntregarTodaAuditoriaAsync(c.Api); // entrega o que houver na outbox: se um sucesso tivesse sido guardado, apareceria na trilha
        Assert.Equal(1, await EscalarAsync("SELECT count(*) FROM audit.audit_events WHERE tenant_id = @t AND operation = @o AND outcome = 2 AND actor_user_id = @u", ("t", c.Tenant.TenantId.Value), ("o", operacaoDoPedido), ("u", c.Admin.Id)));
        Assert.Equal(sucessosNaTrilhaAntes, await EscalarAsync("SELECT count(*) FROM audit.audit_events WHERE tenant_id = @t AND operation = @o AND outcome = 1", ("t", c.Tenant.TenantId.Value), ("o", operacaoDoPedido)));

        // A chave anterior continua autenticando (não é revogada nem tem a validade mudada).
        using var ticket = await c.Erp.EnviarAsync("/embed/v1/launch-tickets", new { externalUserId = "u1", challenge = EmbeddedTestSupport.Challenge(EmbeddedTestSupport.NovoVerifier()), parentOrigin = EmbeddedTestSupport.Origem });
        Assert.NotEqual(HttpStatusCode.Unauthorized, ticket.StatusCode);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Controle_positivo_com_a_autoridade_intacta_a_emissao_espera_a_trava_e_conclui_com_um_evento_e_um_segredo(bool rotacionar)
    {
        var c = await EmbeddedCenario.CriarAsync(banco, rotacionar ? "e0602-pos-rot" : "e0602-pos-cri", configurar: Configurar);
        await using var servidor = c.Api;
        await EmbeddedTestSupport.EntregarTodaAuditoriaAsync(c.Api);
        var chavesAntes = await ChavesAsync(c);
        var outboxAntes = await OutboxDeChaveAsync(c);

        var segurando = await SegurarAdmissaoAsync(c);
        var requisicao = EmitirAsync(c, rotacionar);
        _ = await EsperarBloqueadoPorAsync(segurando, "pg_advisory_xact_lock");
        Assert.False(requisicao.IsCompleted);
        await LiberarAdmissaoAsync(segurando, c);

        using var resposta = await requisicao.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        var criada = (await resposta.Content.ReadFromJsonAsync<ChaveCriadaDto>())!;
        Assert.StartsWith("ibsk_", criada.Secret);
        Assert.Equal(chavesAntes + 1, await ChavesAsync(c));
        Assert.Equal(outboxAntes + 1, await OutboxDeChaveAsync(c)); // exatamente um evento de sucesso, na outbox
        Assert.Equal(1, await EscalarAsync("SELECT count(*) FROM identity.audit_outbox WHERE tenant_id = @t AND operation = @o AND actor_user_id = @u AND resource_type = 'integration_key'",
            ("t", c.Tenant.TenantId.Value), ("o", rotacionar ? "identity.embed.key.rotate" : "identity.embed.key.create"), ("u", c.Admin.Id)));

        // Rotação: o fim das antigas foi programado (carência) e a chave anterior continua utilizável até lá. Criação: nenhuma validade muda.
        Assert.Equal(rotacionar ? 1 : 0, await ChavesComValidadeAsync(c));
        Assert.Equal(rotacionar, criada.OthersExpireAt is not null);
    }

    [Fact]
    public async Task O_limite_de_chaves_ativas_continua_valendo_e_a_chave_recusada_pelo_limite_nao_deixa_evento()
    {
        var c = await EmbeddedCenario.CriarAsync(banco, "e0602-limite", configurar: Configurar);
        await using var servidor = c.Api;
        Assert.Equal(HttpStatusCode.Created, (await EmitirAsync(c, false)).StatusCode); // a segunda (a primeira veio do cenário)
        await EmbeddedTestSupport.EntregarTodaAuditoriaAsync(c.Api);
        var chaves = await ChavesAsync(c);
        var outbox = await OutboxDeChaveAsync(c);

        using var terceira = await EmitirAsync(c, false);
        Assert.Equal(HttpStatusCode.Conflict, terceira.StatusCode);
        Assert.DoesNotContain("ibsk_", await terceira.Content.ReadAsStringAsync());
        Assert.Equal(chaves, await ChavesAsync(c));
        Assert.Equal(outbox, await OutboxDeChaveAsync(c));
    }

    // ------------------------------------------------------------------ operação já admitida antes da revogação (semântica) + ordem de travas

    [Fact]
    public async Task Emissao_ja_admitida_termina_e_a_retirada_de_autorizacao_que_a_espera_vem_depois_sem_inversao_de_travas_nem_deadlock()
    {
        var c = await EmbeddedCenario.CriarAsync(banco, "e0602-admitida", configurar: Configurar);
        await using var servidor = c.Api;
        var tokenDoOutro = await OutroAdministradorAsync(c);
        var chavesAntes = await ChavesAsync(c);

        // Alguém segura a LINHA DA CONEXÃO; a emissão é admitida (autoridade conferida, trava de admissão tomada) e fica parada nela.
        var segurandoConexao = await SegurarConexaoAsync(c);
        var emissao = EmitirAsync(c, false);
        var pidEmissao = await EsperarBloqueadoPorAsync(segurandoConexao, "FOR UPDATE");

        // Ordem observada por conexão: a MESMA conexão (backend) que espera a linha da conexão já detém a trava de admissão do tenant (admissão primeiro, conexão depois).
        Assert.Equal(1, await EscalarAsync(
            "SELECT count(*) FROM pg_locks WHERE pid = @p AND locktype = 'advisory' AND granted", ("p", pidEmissao)));

        // Outro administrador retira o EmbedManage do primeiro pelo caminho OFICIAL: ele precisa da trava de admissão, que a emissão já admitida detém; então ESPERA (a retirada vem depois da admissão efetiva).
        var retirada = RetirarEmbedManageAsync(c, tokenDoOutro);
        _ = await BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(pidEmissao, trechoDaConsulta: "pg_advisory_xact_lock"); // a retirada espera o backend da emissão admitida (a que detém a admissão), não qualquer espera do banco
        Assert.False(retirada.IsCompleted, "a retirada confirmou enquanto a emissão admitida esperava a conexão");
        var emissaoJaTerminou = emissao.IsCompleted;

        await ExecutarAsync(segurandoConexao, "COMMIT");
        await segurandoConexao.DisposeAsync();

        using var respostaEmissao = await emissao.WaitAsync(TimeSpan.FromSeconds(30));
        using var respostaRetirada = await retirada.WaitAsync(TimeSpan.FromSeconds(30)); // sem deadlock: as duas terminam, na ordem admissão -> retirada
        Assert.False(emissaoJaTerminou);
        Assert.Equal(HttpStatusCode.Created, respostaEmissao.StatusCode); // já admitida antes da revogação: vale (documentado)
        Assert.True(respostaRetirada.IsSuccessStatusCode, await respostaRetirada.Content.ReadAsStringAsync());
        Assert.Equal(chavesAntes + 1, await ChavesAsync(c)); // a chave admitida continua válida: nenhuma revogação automática
        Assert.Equal(0, await EscalarAsync("SELECT count(*) FROM identity.integration_keys WHERE tenant_id = @t AND connection_id = @c AND status = 'Revoked'", ("t", c.Tenant.TenantId.Value), ("c", c.Conexao.Id)));

        // Depois da retirada confirmada, novas emissões são recusadas.
        using var depois = await EmitirAsync(c, false);
        Assert.Equal(HttpStatusCode.Forbidden, depois.StatusCode);
        Assert.Equal(chavesAntes + 1, await ChavesAsync(c));
    }

    [Fact]
    public async Task Invariante_com_a_retirada_oficial_e_a_conexao_retida_nunca_ha_chave_emitida_depois_de_a_revogacao_confirmar()
    {
        // A reprodução do defeito original: a requisição passa pela verificação de EmbedManage, espera a trava da conexão Embedded, outro administrador retira a autorização (caminho oficial) e a conexão é liberada.
        var c = await EmbeddedCenario.CriarAsync(banco, "e0602-invariante", configurar: Configurar);
        await using var servidor = c.Api;
        var tokenDoOutro = await OutroAdministradorAsync(c);
        var chavesAntes = await ChavesAsync(c);

        var segurandoConexao = await SegurarConexaoAsync(c);
        var emissao = EmitirAsync(c, false);
        var pidEmissao = await EsperarBloqueadoPorAsync(segurandoConexao, "FOR UPDATE");

        var retirada = RetirarEmbedManageAsync(c, tokenDoOutro);
        // Ou a retirada confirma agora (sem coordenação), ou fica esperando a trava de admissão (coordenada). O que NÃO pode acontecer é confirmar e a chave sair depois.
        await EsperarAsync(async () => retirada.IsCompleted || (await BarreirasDeConcorrencia.EsperasBloqueadasPorAsync(pidEmissao)).Count > 0, "a retirada de autorização não terminou nem esperou a emissão admitida");
        var revogouAntesDaLiberacao = retirada.IsCompleted;

        await ExecutarAsync(segurandoConexao, "COMMIT");
        await segurandoConexao.DisposeAsync();
        using var respostaEmissao = await emissao.WaitAsync(TimeSpan.FromSeconds(30));
        using var respostaRetirada = await retirada.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(respostaRetirada.IsSuccessStatusCode, await respostaRetirada.Content.ReadAsStringAsync());

        var chavesDepois = await ChavesAsync(c);
        Assert.False(
            revogouAntesDaLiberacao && respostaEmissao.StatusCode == HttpStatusCode.Created,
            $"DEFEITO E071-06-02: a retirada de EmbedManage confirmou ENQUANTO a emissão esperava a conexão e a chave saiu depois (chaves {chavesAntes} -> {chavesDepois}).");
    }

    // ------------------------------------------------------------------ concorrência sem deadlock

    [Fact]
    public async Task Emissoes_rotacoes_e_alteracoes_de_autoridade_concorrentes_nao_geram_deadlock_nem_erro_de_servidor()
    {
        var c = await EmbeddedCenario.CriarAsync(banco, "e0602-conc", configurar: Configurar);
        await using var servidor = c.Api;
        var tokenDoOutro = await OutroAdministradorAsync(c);

        var tarefas = new List<Task<HttpStatusCode>>();
        for (var i = 0; i < 4; i++)
        {
            var rotacionar = i % 2 == 0;
            tarefas.Add(Task.Run(async () =>
            {
                using var r = await EmitirAsync(c, rotacionar);
                return r.StatusCode;
            }));
        }

        for (var i = 0; i < 3; i++)
        {
            var efeito = i % 2 == 0 ? "Deny" : "Grant";
            tarefas.Add(Task.Run(async () =>
            {
                using var r = await c.Api.EnviarAsync(tokenDoOutro, HttpMethod.Put, $"/users/{c.Admin.Id}/permissions", new { organizationId = (Guid?)null, permission = "EmbedManage", effect = efeito });
                return r.StatusCode;
            }));
        }

        var estados = await Task.WhenAll(tarefas).WaitAsync(TimeSpan.FromSeconds(90));
        Assert.DoesNotContain(estados, e => (int)e >= 500);
        Assert.All(estados.Take(4), e => Assert.Contains(e, new[] { HttpStatusCode.Created, HttpStatusCode.Forbidden, HttpStatusCode.Conflict }));
        Assert.True(await ChavesAsync(c) <= 1 + 4); // nunca mais chaves do que as emissões aceitas; o limite de ativas segue valendo
        Assert.True(await EscalarAsync("SELECT count(*) FROM identity.integration_keys WHERE tenant_id = @t AND connection_id = @c AND status = 'Active' AND (expires_at IS NULL OR expires_at > now())", ("t", c.Tenant.TenantId.Value), ("c", c.Conexao.Id)) <= 2);
    }

    [Theory]
    [InlineData(false)]
    [InlineData(true)]
    public async Task Usuario_desativado_enquanto_a_emissao_espera_a_admissao_e_negado_na_releitura_e_nada_e_gravado(bool rotacionar)
    {
        // A releitura sob a trava trata o usuário INATIVO como sem autoridade (RefreshAuthority nega usuário ausente ou inativo).
        var c = await EmbeddedCenario.CriarAsync(banco, rotacionar ? "e0602-inativo-rot" : "e0602-inativo-cri", configurar: Configurar);
        await using var servidor = c.Api;
        var chavesAntes = await ChavesAsync(c);
        var outboxAntes = await OutboxDeChaveAsync(c);

        var segurando = await SegurarAdmissaoAsync(c);
        var requisicao = EmitirAsync(c, rotacionar);
        _ = await EsperarBloqueadoPorAsync(segurando, "pg_advisory_xact_lock");
        await using (var direto = await AbrirAsync())
        {
            await ExecutarAsync(direto, "UPDATE identity.users SET status = 'Inactive' WHERE tenant_id = @t AND id = @u", ("t", c.Tenant.TenantId.Value), ("u", c.Admin.Id));
        }

        await LiberarAdmissaoAsync(segurando, c);
        using var resposta = await requisicao.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(HttpStatusCode.Forbidden, resposta.StatusCode);
        Assert.DoesNotContain("ibsk_", await resposta.Content.ReadAsStringAsync());
        Assert.Equal(chavesAntes, await ChavesAsync(c));
        Assert.Equal(outboxAntes, await OutboxDeChaveAsync(c));
    }

    // ------------------------------------------------------------------ a barreira é por PID

    [Fact]
    public async Task A_barreira_por_pid_nao_e_satisfeita_pela_espera_de_outra_conexao_e_e_satisfeita_pela_emissao()
    {
        var c = await EmbeddedCenario.CriarAsync(banco, "e0602-barreira-pid", configurar: Configurar);
        await using var servidor = c.Api;
        var segurando = await SegurarAdmissaoAsync(c);

        // Outra conexão, sem relação com a emissão, espera uma trava alheia: há uma espera de trava advisory no banco (a contagem global antiga a aceitaria), mas não é da emissão.
        const long chaveAlheia = 74_301_002;
        await using var dono = await AbrirAsync();
        await ExecutarAsync(dono, "SELECT pg_advisory_lock(@k)", ("k", chaveAlheia));
        await using var esperaAlheia = await AbrirAsync();
        var esperando = Task.Run(() => ExecutarAsync(esperaAlheia, "SELECT pg_advisory_lock(@k)", ("k", chaveAlheia)));
        _ = await EsperarBloqueadoPorAsync(dono, "pg_advisory_lock");
        Assert.True(await EscalarAsync("SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND NOT granted AND database = (SELECT oid FROM pg_database WHERE datname = current_database())") >= 1);
        var pidDoHolder = await BarreirasDeConcorrencia.PidDoBackendAsync(segurando);
        await Assert.ThrowsAsync<TimeoutException>(() => BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(pidDoHolder, TimeSpan.FromSeconds(1), "pg_advisory_xact_lock"));

        // A emissão de verdade satisfaz a mesma barreira.
        var requisicao = EmitirAsync(c, false);
        _ = await EsperarBloqueadoPorAsync(segurando, "pg_advisory_xact_lock");
        await LiberarAdmissaoAsync(segurando, c);
        using var resposta = await requisicao.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);

        await ExecutarAsync(dono, "SELECT pg_advisory_unlock(@k)", ("k", chaveAlheia));
        await esperando.WaitAsync(TimeSpan.FromSeconds(10));
        await ExecutarAsync(esperaAlheia, "SELECT pg_advisory_unlock(@k)", ("k", chaveAlheia));
    }
}
