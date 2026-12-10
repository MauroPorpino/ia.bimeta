using System.Net;
using System.Net.Http.Json;
using System.Text;
using IaBimeta.Identity.Domain;
using IaBimeta.IntegrationTests.Api;
using IaBimeta.SharedKernel;
using Npgsql;

namespace IaBimeta.IntegrationTests.Embedded;

/// <summary>
/// 07.1, achados E071-08-01 (P1) e E071-08-04 (P2). TODA operação administrativa de ESCRITA do Embedded (conexões, ativação, chaves, identidades, sessões e mapeamentos estruturais) decide a autoridade (EmbedManage) no ponto efetivo
/// da admissão, sob a trava de admissão do tenant (a mesma que serializa toda alteração de autoridade), e não só antes de esperar. Contra PostgreSQL real e o host real, com barreiras determinísticas por PID de backend
/// (<see cref="BarreirasDeConcorrencia"/>: só a espera de um backend BLOQUEADO PELO backend que o teste segura satisfaz a barreira).
/// <list type="bullet">
/// <item><b>Recusa</b>: a operação passou pela verificação inicial, a retirada oficial de EmbedManage (PUT /users/{id}/permissions) entrou na fila da trava de admissão ANTES dela e confirmou; a operação, admitida depois, é recusada (403),
/// nada é gravado, nenhum evento de sucesso, nenhum segredo, nenhum acesso novo.</item>
/// <item><b>Serialização</b>: a operação admitida primeiro detém a trava de admissão enquanto espera o recurso; a retirada oficial ESPERA e vem depois (a operação admitida conclui; credenciais e acessos já emitidos não são revogados por isso).</item>
/// </list>
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AdministracaoEmbeddedAutoridadeNaAdmissaoApiTests(PostgresFixture banco)
{
    public enum Op
    {
        CriarConexao,
        AtualizarConexao,
        DesativarConexao,
        ReativarConexao,
        RevogarChave,
        MapearIdentidade,
        DesativarIdentidade,
        ReativarIdentidade,
        RevogarSessoes,
        CriarMapeamento,
        TrocarCodigoDoMapeamento,
        DesativarMapeamento,
        ReativarMapeamento,
    }

    public static IEnumerable<object[]> Operacoes() => Enum.GetValues<Op>().Select(o => new object[] { o });

    private static void Configurar(Dictionary<string, string?> k) => k["Identity:EmbeddedLockTimeout"] = "00:00:30";

    // ------------------------------------------------------------------ a operação sob teste

    private sealed class Alvo
    {
        public required Func<Task<HttpResponseMessage>> Executar { get; init; }

        public required HttpStatusCode Sucesso { get; init; }

        /// <summary>A tabela em que a escrita efetiva da operação acontece (a barreira "recurso" da serialização).</summary>
        public required string TabelaDoEfeito { get; init; }

        /// <summary>O nome da operação nos eventos de SUCESSO.</summary>
        public required string OperacaoAuditada { get; init; }

        /// <summary>Verifica que o acesso que a operação abriria NÃO existe (reativações e mapeamentos recusados).</summary>
        public Func<string, Task>? SemAcessoNovo { get; init; }

        /// <summary>Verifica que o acesso JÁ existente continua valendo (credenciais, sessões e identidades anteriores preservadas).</summary>
        public Func<string, Task>? AcessoAnteriorPreservado { get; init; }
    }

    private async Task<Alvo> MontarAsync(Op op, EmbeddedCenario c)
    {
        var caminho = $"/embedded/connections/{c.Conexao.Id}";
        object corpoConexao(string nome) => new { name = nome, mode = "FullAttendant", provisioning = "JitAttendant", allowedOrigins = new[] { EmbeddedTestSupport.Origem }, allowStartConversation = false };
        Task<HttpResponseMessage> Admin(HttpMethod m, string rota, object? corpo = null) => c.Api.EnviarAsync(c.TokenDoAdmin, m, rota, corpo);

        async Task<HttpResponseMessage> Ticket(string usuarioExterno)
        {
            return await c.Erp.EnviarAsync("/embed/v1/launch-tickets", new { externalUserId = usuarioExterno, challenge = EmbeddedTestSupport.Challenge(EmbeddedTestSupport.NovoVerifier()), parentOrigin = EmbeddedTestSupport.Origem });
        }

        async Task Ok(Task<HttpResponseMessage> t)
        {
            using var r = await t;
            Assert.True(r.IsSuccessStatusCode, "preparo falhou: " + r.StatusCode + " " + await r.Content.ReadAsStringAsync());
        }

        async Task<VinculoDto> Mapear(string externo)
        {
            var atendente = await banco.CriarUsuarioAsync(c.Tenant, c.Organizacao.Id, Role.Attendant);
            using var r = await Admin(HttpMethod.Put, caminho + "/identities", new { externalUserId = externo, userId = atendente.Id });
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
            return (await r.Content.ReadFromJsonAsync<VinculoDto>())!;
        }

        async Task<Guid> CriarMapeamento(string codigo)
        {
            using var r = await Admin(HttpMethod.Post, caminho + "/structure-mappings", new { kind = "Organization", externalCode = codigo, organizationId = c.Organizacao.Id });
            Assert.Equal(HttpStatusCode.Created, r.StatusCode);
            return (await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("id").GetGuid();
        }

        switch (op)
        {
            case Op.CriarConexao:
                return new Alvo
                {
                    TabelaDoEfeito = "integration_connections",
                    OperacaoAuditada = "identity.embed.connection.create",
                    Sucesso = HttpStatusCode.Created,
                    Executar = () => Admin(HttpMethod.Post, "/embedded/connections", new { organizationId = c.Organizacao.Id, name = "Conexão nova", mode = "FullAttendant", provisioning = "JitAttendant", allowedOrigins = new[] { EmbeddedTestSupport.Origem }, allowStartConversation = false }),
                    AcessoAnteriorPreservado = async _ => Assert.NotEqual(HttpStatusCode.Unauthorized, (await Ticket("u1")).StatusCode),
                };

            case Op.AtualizarConexao:
                return new Alvo
                {
                    TabelaDoEfeito = "integration_connections",
                    OperacaoAuditada = "identity.embed.connection.update",
                    Sucesso = HttpStatusCode.OK,
                    Executar = () => Admin(HttpMethod.Put, caminho, corpoConexao("Renomeada")),
                };

            case Op.DesativarConexao:
                return new Alvo
                {
                    TabelaDoEfeito = "integration_connections",
                    OperacaoAuditada = "identity.embed.connection.disable",
                    Sucesso = HttpStatusCode.OK,
                    Executar = () => Admin(HttpMethod.Post, caminho + "/disable"),
                    AcessoAnteriorPreservado = async _ => Assert.NotEqual(HttpStatusCode.Unauthorized, (await Ticket("u1")).StatusCode),
                };

            case Op.ReativarConexao:
                await Ok(Admin(HttpMethod.Post, caminho + "/disable"));
                return new Alvo
                {
                    TabelaDoEfeito = "integration_connections",
                    OperacaoAuditada = "identity.embed.connection.enable",
                    Sucesso = HttpStatusCode.OK,
                    Executar = () => Admin(HttpMethod.Post, caminho + "/enable"),
                    SemAcessoNovo = async _ =>
                    {
                        using var r = await Ticket("u1");
                        Assert.False(r.IsSuccessStatusCode, "a conexão continua desativada: a chave existente não pode abrir acesso (" + r.StatusCode + ")");
                    },
                };

            case Op.RevogarChave:
                return new Alvo
                {
                    TabelaDoEfeito = "integration_keys",
                    OperacaoAuditada = "identity.embed.key.revoke",
                    Sucesso = HttpStatusCode.NoContent,
                    Executar = () => Admin(HttpMethod.Post, $"{caminho}/keys/{c.Chave.KeyId}/revoke"),
                    AcessoAnteriorPreservado = async _ =>
                    {
                        using var r = await Ticket("u1");
                        Assert.True(r.IsSuccessStatusCode, "a chave existente deveria continuar autenticando: " + r.StatusCode);
                    },
                };

            case Op.MapearIdentidade:
            {
                var atendente = await banco.CriarUsuarioAsync(c.Tenant, c.Organizacao.Id, Role.Attendant);
                return new Alvo
                {
                    TabelaDoEfeito = "external_identities",
                    OperacaoAuditada = "identity.embed.identity.map",
                    Sucesso = HttpStatusCode.OK,
                    Executar = () => Admin(HttpMethod.Put, caminho + "/identities", new { externalUserId = "mapeado-1", userId = atendente.Id }),
                    SemAcessoNovo = async leitor => Assert.Empty(await c.Api.LerAsync<List<VinculoDto>>(leitor, caminho + "/identities")),
                };
            }

            case Op.DesativarIdentidade:
            {
                var v = await Mapear("e-des");
                return new Alvo
                {
                    TabelaDoEfeito = "external_identities",
                    OperacaoAuditada = "identity.embed.identity.status",
                    Sucesso = HttpStatusCode.NoContent,
                    Executar = () => Admin(HttpMethod.Post, $"{caminho}/identities/{v.Id}/disable"),
                    AcessoAnteriorPreservado = async _ =>
                    {
                        using var r = await Ticket("e-des");
                        Assert.True(r.IsSuccessStatusCode, "o vínculo continua ativo: " + r.StatusCode);
                    },
                };
            }

            case Op.ReativarIdentidade:
            {
                var v = await Mapear("e-rea");
                await Ok(Admin(HttpMethod.Post, $"{caminho}/identities/{v.Id}/disable"));
                return new Alvo
                {
                    TabelaDoEfeito = "external_identities",
                    OperacaoAuditada = "identity.embed.identity.status",
                    Sucesso = HttpStatusCode.NoContent,
                    Executar = () => Admin(HttpMethod.Post, $"{caminho}/identities/{v.Id}/enable"),
                    SemAcessoNovo = async _ =>
                    {
                        using var r = await Ticket("e-rea");
                        Assert.False(r.IsSuccessStatusCode, "o vínculo continua desativado: não pode abrir acesso (" + r.StatusCode + ")");
                    },
                };
            }

            case Op.RevogarSessoes:
                _ = await c.EntrarAsync("sessao-1");
                return new Alvo
                {
                    TabelaDoEfeito = "integration_connections",
                    OperacaoAuditada = "identity.embed.session.revoke",
                    Sucesso = HttpStatusCode.OK,
                    Executar = () => Admin(HttpMethod.Post, caminho + "/sessions/revoke", new { }),
                };

            case Op.CriarMapeamento:
                return new Alvo
                {
                    TabelaDoEfeito = "structure_mappings",
                    OperacaoAuditada = "identity.structure-mapping.create",
                    Sucesso = HttpStatusCode.Created,
                    Executar = () => Admin(HttpMethod.Post, caminho + "/structure-mappings", new { kind = "Organization", externalCode = "MAP-NOVO", organizationId = c.Organizacao.Id }),
                };

            case Op.TrocarCodigoDoMapeamento:
            {
                var id = await CriarMapeamento("MAP-ANTIGO");
                return new Alvo
                {
                    TabelaDoEfeito = "structure_mappings",
                    OperacaoAuditada = "identity.structure-mapping.update",
                    Sucesso = HttpStatusCode.OK,
                    Executar = () => Admin(HttpMethod.Put, $"{caminho}/structure-mappings/{id}", new { externalCode = "MAP-TROCADO" }),
                };
            }

            case Op.DesativarMapeamento:
            {
                var id = await CriarMapeamento("MAP-DES");
                return new Alvo
                {
                    TabelaDoEfeito = "structure_mappings",
                    OperacaoAuditada = "identity.structure-mapping.disable",
                    Sucesso = HttpStatusCode.OK,
                    Executar = () => Admin(HttpMethod.Post, $"{caminho}/structure-mappings/{id}/disable"),
                };
            }

            case Op.ReativarMapeamento:
            {
                var id = await CriarMapeamento("MAP-REA");
                await Ok(Admin(HttpMethod.Post, $"{caminho}/structure-mappings/{id}/disable"));
                return new Alvo
                {
                    TabelaDoEfeito = "structure_mappings",
                    OperacaoAuditada = "identity.structure-mapping.enable",
                    Sucesso = HttpStatusCode.OK,
                    Executar = () => Admin(HttpMethod.Post, $"{caminho}/structure-mappings/{id}/enable"),
                    SemAcessoNovo = async leitor =>
                    {
                        using var r = await c.Api.EnviarAsync(leitor, HttpMethod.Get, $"{caminho}/structure-mappings/resolve?kind=Organization&code=MAP-REA");
                        Assert.Equal(HttpStatusCode.OK, r.StatusCode);
                        Assert.False((await r.Content.ReadFromJsonAsync<System.Text.Json.JsonElement>()).GetProperty("found").GetBoolean(), "o mapeamento continua desativado: não pode resolver");
                    },
                };
            }

            default:
                throw new ArgumentOutOfRangeException(nameof(op));
        }
    }

    // ------------------------------------------------------------------ apoio: SQL, estado e barreiras

    private static async Task<NpgsqlConnection> AbrirAsync()
    {
        var conexao = new NpgsqlConnection(TestDatabase.ConnectionString);
        await conexao.OpenAsync();
        return conexao;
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

    /// <summary>O estado persistido do Embedded do tenant (conexões, chaves, vínculos, mapeamentos e sessões embutidas), linha a linha: qualquer escrita muda o texto.</summary>
    private static async Task<string> EstadoAsync(EmbeddedCenario c)
    {
        var texto = new StringBuilder();
        await using var conexao = await AbrirAsync();
        foreach (var (tabela, filtro) in new[] { ("integration_connections", ""), ("integration_keys", ""), ("external_identities", ""), ("structure_mappings", ""), ("sessions", "AND x.kind = 'Embedded'") })
        {
            await using var comando = new NpgsqlCommand($"SELECT coalesce(string_agg(to_jsonb(x)::text, '|' ORDER BY to_jsonb(x)::text), '') FROM identity.{tabela} x WHERE x.tenant_id = @t {filtro}", conexao);
            comando.Parameters.AddWithValue("t", c.Tenant.TenantId.Value);
            texto.Append(tabela).Append('=').Append((string)(await comando.ExecuteScalarAsync())!).Append('\n');
        }

        return texto.ToString();
    }

    private static Task<long> SucessosAsync(EmbeddedCenario c, Alvo a) => EscalarAsync(
        "SELECT (SELECT count(*) FROM identity.audit_outbox WHERE tenant_id = @t AND operation = @o) + (SELECT count(*) FROM audit.audit_events WHERE tenant_id = @t AND operation = @o AND outcome = 1)", ("t", c.Tenant.TenantId.Value), ("o", a.OperacaoAuditada));

    private static async Task<BackendDeTeste> SegurarAdmissaoAsync(EmbeddedCenario c)
    {
        var backend = await BackendDeTeste.AbrirAsync();
        await backend.ExecAsync("SELECT pg_advisory_lock(hashtextextended(@k, 0))", ("k", UserAdmissionLock.KeyFor(c.Tenant.TenantId)));
        return backend;
    }

    private static async Task LiberarAdmissaoAsync(BackendDeTeste backend, EmbeddedCenario c)
    {
        await backend.ExecAsync("SELECT pg_advisory_unlock(hashtextextended(@k, 0))", ("k", UserAdmissionLock.KeyFor(c.Tenant.TenantId)));
        await backend.DisposeAsync();
    }

    private async Task<string> TokenDeOutroAdministradorAsync(EmbeddedCenario c)
    {
        var outro = await banco.CriarAdministradorDoTenantAsync(c.Tenant);
        return await c.Api.LoginAsync(outro);
    }

    private static Task<HttpResponseMessage> RetirarEmbedManageAsync(EmbeddedCenario c, string tokenDoOutro) =>
        c.Api.EnviarAsync(tokenDoOutro, HttpMethod.Put, $"/users/{c.Admin.Id}/permissions", new { organizationId = (Guid?)null, permission = "EmbedManage", effect = "Deny" });

    private const string EsperaDeAdmissao = "pg_advisory_xact_lock";

    // ------------------------------------------------------------------ 1. revogação confirmada ANTES da admissão efetiva: recusa

    [Theory]
    [MemberData(nameof(Operacoes))]
    public async Task E071_08_01_retirada_oficial_confirmada_antes_da_admissao_efetiva_recusa_a_operacao_sem_gravar_nada(Op op)
    {
        var c = await EmbeddedCenario.CriarAsync(banco, "e0801-rec-" + (int)op, configurar: Configurar);
        await using var servidor = c.Api;
        var tokenDoOutro = await TokenDeOutroAdministradorAsync(c);
        var alvo = await MontarAsync(op, c);
        await EmbeddedTestSupport.EntregarTodaAuditoriaAsync(c.Api);
        var estadoAntes = await EstadoAsync(c);
        var sucessosAntes = await SucessosAsync(c, alvo);

        // A trava de admissão fica retida. A RETIRADA OFICIAL de EmbedManage entra na fila primeiro; a operação (que passou pela verificação inicial: a autoridade ainda existe) entra depois.
        var segurando = await SegurarAdmissaoAsync(c);
        var retirada = RetirarEmbedManageAsync(c, tokenDoOutro);
        var pidRetirada = await BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(segurando.Pid, trechoDaConsulta: EsperaDeAdmissao);
        var operacao = alvo.Executar();
        int pidOperacao;
        try
        {
            pidOperacao = await BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(segurando.Pid, TimeSpan.FromSeconds(8), EsperaDeAdmissao, [pidRetirada]);
        }
        catch (TimeoutException)
        {
            await LiberarAdmissaoAsync(segurando, c);
            using var semEspera = await operacao.WaitAsync(TimeSpan.FromSeconds(30));
            using var r = await retirada.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Fail($"DEFEITO E071-08-01/04 ({op}): a operação NÃO esperou a trava de admissão (autoridade não é decidida no ponto efetivo da admissão). Operação respondeu {(int)semEspera.StatusCode} sem coordenar com a retirada de autoridade (retirada {(int)r.StatusCode}); estado alterado: {estadoAntes != await EstadoAsync(c)}.");
            return;
        }

        Assert.False(operacao.IsCompleted, "a operação deveria estar parada na trava de admissão");
        Assert.False(retirada.IsCompleted, "a retirada deveria estar parada na trava de admissão");
        Assert.NotEqual(pidRetirada, pidOperacao);

        await LiberarAdmissaoAsync(segurando, c);
        using var respostaRetirada = await retirada.WaitAsync(TimeSpan.FromSeconds(30));
        using var resposta = await operacao.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(respostaRetirada.IsSuccessStatusCode, await respostaRetirada.Content.ReadAsStringAsync());
        var corpo = await resposta.Content.ReadAsStringAsync();

        Assert.True(resposta.StatusCode == HttpStatusCode.Forbidden, $"{op}: esperado 403 (autoridade revogada antes da admissão efetiva), veio {(int)resposta.StatusCode}: {corpo}");
        Assert.DoesNotContain("ibsk_", corpo);
        Assert.Equal(estadoAntes, await EstadoAsync(c)); // nenhuma escrita em conexões, chaves, vínculos, mapeamentos nem sessões
        Assert.Equal(sucessosAntes, await SucessosAsync(c, alvo)); // nenhum evento de SUCESSO
        if (alvo.SemAcessoNovo is { } semAcesso)
        {
            await semAcesso(tokenDoOutro);
        }

        if (alvo.AcessoAnteriorPreservado is { } preservado)
        {
            await preservado(tokenDoOutro);
        }

        // A negação é auditada (direta), com o administrador como ator.
        await EmbeddedTestSupport.EntregarTodaAuditoriaAsync(c.Api);
        Assert.True(await EscalarAsync("SELECT count(*) FROM audit.audit_events WHERE tenant_id = @t AND operation = @o AND outcome = 2 AND actor_user_id = @u", ("t", c.Tenant.TenantId.Value), ("o", alvo.OperacaoAuditada), ("u", c.Admin.Id)) >= 1);
    }

    // ------------------------------------------------------------------ 2. controle positivo: sem perda de autoridade a operação conclui

    [Theory]
    [MemberData(nameof(Operacoes))]
    public async Task E071_08_01_controle_positivo_sem_perda_de_autoridade_a_operacao_espera_a_admissao_e_conclui_com_um_evento(Op op)
    {
        var c = await EmbeddedCenario.CriarAsync(banco, "e0801-pos-" + (int)op, configurar: Configurar);
        await using var servidor = c.Api;
        var alvo = await MontarAsync(op, c);
        await EmbeddedTestSupport.EntregarTodaAuditoriaAsync(c.Api);
        var estadoAntes = await EstadoAsync(c);
        var sucessosAntes = await SucessosAsync(c, alvo);

        var segurando = await SegurarAdmissaoAsync(c);
        var operacao = alvo.Executar();
        _ = await BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(segurando.Pid, trechoDaConsulta: EsperaDeAdmissao);
        Assert.False(operacao.IsCompleted);
        await LiberarAdmissaoAsync(segurando, c);

        using var resposta = await operacao.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(resposta.StatusCode == alvo.Sucesso, $"{op}: esperado {(int)alvo.Sucesso}, veio {(int)resposta.StatusCode}: {await resposta.Content.ReadAsStringAsync()}");
        await EmbeddedTestSupport.EntregarTodaAuditoriaAsync(c.Api);
        Assert.NotEqual(estadoAntes, await EstadoAsync(c));
        Assert.Equal(sucessosAntes + 1, await SucessosAsync(c, alvo)); // exatamente um evento de sucesso
    }

    // ------------------------------------------------------------------ 3. operação ADMITIDA primeiro: a retirada de autoridade espera e vem depois

    [Theory]
    [MemberData(nameof(Operacoes))]
    public async Task E071_08_01_operacao_admitida_primeiro_conclui_e_a_retirada_oficial_de_autoridade_espera_e_vem_depois(Op op)
    {
        var c = await EmbeddedCenario.CriarAsync(banco, "e0801-adm-" + (int)op, configurar: Configurar);
        await using var servidor = c.Api;
        var tokenDoOutro = await TokenDeOutroAdministradorAsync(c);
        var alvo = await MontarAsync(op, c);
        await EmbeddedTestSupport.EntregarTodaAuditoriaAsync(c.Api);
        var estadoAntes = await EstadoAsync(c);

        // Alguém bloqueia as ESCRITAS da tabela do efeito (leitura livre): a operação é admitida (autoridade conferida) e fica parada no efeito.
        await using var recurso = await BackendDeTeste.AbrirAsync();
        await recurso.ExecAsync("BEGIN");
        await recurso.ExecAsync($"LOCK TABLE identity.{alvo.TabelaDoEfeito} IN SHARE ROW EXCLUSIVE MODE");
        var operacao = alvo.Executar();
        var pidOperacao = await BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(recurso.Pid);

        // A retirada oficial agora: precisa da trava de admissão, que a operação já admitida detém. Ela tem de ESPERAR a operação (o backend dela é o bloqueador).
        var retirada = RetirarEmbedManageAsync(c, tokenDoOutro);
        int pidRetirada;
        try
        {
            pidRetirada = await BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(pidOperacao, TimeSpan.FromSeconds(8));
        }
        catch (TimeoutException)
        {
            var retiradaConfirmou = retirada.IsCompleted;
            await recurso.ExecAsync("COMMIT");
            using var rOp = await operacao.WaitAsync(TimeSpan.FromSeconds(30));
            using var rRet = await retirada.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.Fail($"DEFEITO E071-08-01/04 ({op}): a retirada de autoridade NÃO esperou a operação já admitida (retirada confirmou durante a espera={retiradaConfirmou}: {(int)rRet.StatusCode}); a operação concluiu depois com {(int)rOp.StatusCode} e estado alterado={estadoAntes != await EstadoAsync(c)}: alteração efetivada com autoridade já revogada.");
            return;
        }

        Assert.False(retirada.IsCompleted, "a retirada confirmou enquanto a operação admitida esperava o efeito");
        Assert.NotEqual(pidOperacao, pidRetirada);
        Assert.False(operacao.IsCompleted);

        await recurso.ExecAsync("COMMIT");
        using var respostaOperacao = await operacao.WaitAsync(TimeSpan.FromSeconds(30)); // sem deadlock: as duas terminam, na ordem operação -> retirada
        using var respostaRetirada = await retirada.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(respostaOperacao.StatusCode == alvo.Sucesso, $"{op}: admitida antes da revogação, deve concluir ({(int)alvo.Sucesso}); veio {(int)respostaOperacao.StatusCode}: {await respostaOperacao.Content.ReadAsStringAsync()}");
        Assert.True(respostaRetirada.IsSuccessStatusCode, await respostaRetirada.Content.ReadAsStringAsync());
        Assert.NotEqual(estadoAntes, await EstadoAsync(c));

        // Depois da retirada confirmada, uma nova operação do mesmo tipo é recusada.
        var estadoDepois = await EstadoAsync(c);
        var alvo2 = alvo.Executar;
        using var depois = await alvo2();
        Assert.True(depois.StatusCode is HttpStatusCode.Forbidden, $"{op}: após a retirada confirmada deve ser recusada (403), veio {(int)depois.StatusCode}");
        Assert.Equal(estadoDepois, await EstadoAsync(c));
    }

    // ------------------------------------------------------------------ 4. a barreira por PID: a espera de OUTRA conexão não a satisfaz

    [Fact]
    public async Task E071_08_01_espera_de_outra_conexao_nao_satisfaz_a_barreira_por_pid_da_admissao()
    {
        var c = await EmbeddedCenario.CriarAsync(banco, "e0801-barreira", configurar: Configurar);
        await using var servidor = c.Api;

        // A conexão que a operação precisa esperar (a admissão do tenant) e uma conexão QUALQUER, sem relação, também em espera por uma trava alheia.
        var segurando = await SegurarAdmissaoAsync(c);
        await using var outroDono = await BackendDeTeste.AbrirAsync();
        const long chaveAlheia = 74_301_001;
        await outroDono.ExecAsync("SELECT pg_advisory_lock(@k)", ("k", chaveAlheia));
        await using var esperaAlheia = await BackendDeTeste.AbrirAsync();
        var esperando = Task.Run(() => esperaAlheia.ExecAsync("SELECT pg_advisory_lock(@k)", ("k", chaveAlheia)));
        await BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(outroDono.Pid);

        // Há uma espera de trava no banco (o que a contagem GLOBAL antiga aceitaria), mas nenhuma é da operação: a barreira por PID da admissão NÃO é satisfeita.
        Assert.True(await EscalarAsync("SELECT count(*) FROM pg_locks WHERE locktype = 'advisory' AND NOT granted AND database = (SELECT oid FROM pg_database WHERE datname = current_database())") >= 1);
        await Assert.ThrowsAsync<TimeoutException>(() => BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(segurando.Pid, TimeSpan.FromSeconds(1), EsperaDeAdmissao));

        // E a operação real, esta sim, satisfaz.
        var operacao = c.Api.EnviarAsync(c.TokenDoAdmin, HttpMethod.Post, $"/embedded/connections/{c.Conexao.Id}/disable");
        _ = await BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(segurando.Pid, trechoDaConsulta: EsperaDeAdmissao);
        await LiberarAdmissaoAsync(segurando, c);
        using var resposta = await operacao.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);

        await outroDono.ExecAsync("SELECT pg_advisory_unlock(@k)", ("k", chaveAlheia));
        await esperando.WaitAsync(TimeSpan.FromSeconds(10));
        await esperaAlheia.ExecAsync("SELECT pg_advisory_unlock(@k)", ("k", chaveAlheia));
    }

    // ------------------------------------------------------------------ 5. outras formas de perder a autoridade: remoção da concessão e desativação do usuário

    public enum Retirada
    {
        RemocaoDaConcessao,
        DesativacaoDoUsuario,
    }

    public static IEnumerable<object[]> OperacoesPorRetirada() =>
        new[] { Op.DesativarConexao, Op.RevogarChave, Op.MapearIdentidade, Op.CriarMapeamento }
            .SelectMany(o => Enum.GetValues<Retirada>().Select(r => new object[] { o, r }));

    [Theory]
    [MemberData(nameof(OperacoesPorRetirada))]
    public async Task E071_08_01_remocao_da_concessao_ou_desativacao_do_usuario_confirmada_antes_da_admissao_efetiva_recusa_a_operacao(Op op, Retirada retirada)
    {
        var c = await EmbeddedCenario.CriarAsync(banco, $"e0801-ret-{(int)op}-{(int)retirada}", configurar: Configurar);
        await using var servidor = c.Api;
        var tokenDoOutro = await TokenDeOutroAdministradorAsync(c);
        var alvo = await MontarAsync(op, c);
        await EmbeddedTestSupport.EntregarTodaAuditoriaAsync(c.Api);
        var estadoAntes = await EstadoAsync(c);
        var sucessosAntes = await SucessosAsync(c, alvo);

        var segurando = await SegurarAdmissaoAsync(c);
        Task<HttpResponseMessage>? oficial = null;
        var ignorar = new List<int>();
        if (retirada == Retirada.DesativacaoDoUsuario)
        {
            // pelo serviço oficial: entra na fila da admissão ANTES da operação e confirma antes dela
            oficial = c.Api.EnviarAsync(tokenDoOutro, HttpMethod.Post, $"/users/{c.Admin.Id}/deactivate", new { confirmed = true, reason = "outro" });
            ignorar.Add(await BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(segurando.Pid, trechoDaConsulta: EsperaDeAdmissao));
        }

        var operacao = alvo.Executar();
        _ = await BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(segurando.Pid, trechoDaConsulta: EsperaDeAdmissao, ignorar: ignorar);
        Assert.False(operacao.IsCompleted);

        if (retirada == Retirada.RemocaoDaConcessao)
        {
            await using var direto = await BackendDeTeste.AbrirAsync();
            await direto.ExecAsync("DELETE FROM identity.user_organization_grants WHERE tenant_id = @t AND user_id = @u", ("t", c.Tenant.TenantId.Value), ("u", c.Admin.Id));
        }

        await LiberarAdmissaoAsync(segurando, c);
        if (oficial is not null)
        {
            using var r = await oficial.WaitAsync(TimeSpan.FromSeconds(30));
            Assert.True(r.IsSuccessStatusCode, await r.Content.ReadAsStringAsync());
        }

        using var resposta = await operacao.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.True(resposta.StatusCode == HttpStatusCode.Forbidden, $"{op}/{retirada}: esperado 403, veio {(int)resposta.StatusCode}: {await resposta.Content.ReadAsStringAsync()}");
        Assert.Equal(estadoAntes, await EstadoAsync(c));
        Assert.Equal(sucessosAntes, await SucessosAsync(c, alvo));
    }

    // ------------------------------------------------------------------ 6. MapIdentity: o alvo é relido sob a trava

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public async Task E071_08_01_mapeamento_de_identidade_rele_a_elegibilidade_do_alvo_sob_a_trava_de_admissao(int variante)
    {
        var c = await EmbeddedCenario.CriarAsync(banco, "e0801-alvo-" + variante, configurar: Configurar);
        await using var servidor = c.Api;
        var atendente = await banco.CriarUsuarioAsync(c.Tenant, c.Organizacao.Id, Role.Attendant);
        await EmbeddedTestSupport.EntregarTodaAuditoriaAsync(c.Api);
        var estadoAntes = await EstadoAsync(c);

        var segurando = await SegurarAdmissaoAsync(c);
        var operacao = c.Api.EnviarAsync(c.TokenDoAdmin, HttpMethod.Put, $"/embedded/connections/{c.Conexao.Id}/identities", new { externalUserId = "alvo-1", userId = atendente.Id });
        _ = await BarreirasDeConcorrencia.AguardarEsperaBloqueadaPorAsync(segurando.Pid, trechoDaConsulta: EsperaDeAdmissao);

        // o alvo deixa de ser elegível (desativado, ou sem concessão) ENQUANTO a operação espera, com a autoridade do responsável intacta
        await using (var direto = await BackendDeTeste.AbrirAsync())
        {
            if (variante == 0)
            {
                await direto.ExecAsync("UPDATE identity.users SET status = 'Inactive' WHERE tenant_id = @t AND id = @u", ("t", c.Tenant.TenantId.Value), ("u", atendente.Id));
            }
            else
            {
                await direto.ExecAsync("DELETE FROM identity.user_organization_grants WHERE tenant_id = @t AND user_id = @u", ("t", c.Tenant.TenantId.Value), ("u", atendente.Id));
            }
        }

        await LiberarAdmissaoAsync(segurando, c);
        using var resposta = await operacao.WaitAsync(TimeSpan.FromSeconds(30));
        Assert.Equal(HttpStatusCode.UnprocessableEntity, resposta.StatusCode);
        Assert.Equal(0, await EscalarAsync("SELECT count(*) FROM identity.external_identities WHERE tenant_id = @t", ("t", c.Tenant.TenantId.Value)));
        _ = estadoAntes;
    }
}
