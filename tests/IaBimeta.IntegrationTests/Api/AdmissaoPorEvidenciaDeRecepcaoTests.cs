using System.Net;
using IaBimeta.Channels.Application;
using IaBimeta.Conversations.Contracts;
using IaBimeta.Conversations.Contracts.Commands;
using IaBimeta.Conversations.Contracts.Queries;
using IaBimeta.Identity.Domain;
using IaBimeta.IntegrationTests.Agents;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Application;
using IaBimeta.Tenancy.Contracts;
using IaBimeta.Tenancy.Contracts.Queries;
using IaBimeta.Tenancy.Domain;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// Nona auditoria (02/12/2026), R8-01, com PostgreSQL real, Api, Worker e Receiver reais (só a OpenAI e a Graph API são simuladas). A elegibilidade de uma mensagem que esperou no Inbox NÃO depende de contenção de trava nem de relógio: o Receiver
/// deixa o snapshot transacional do banco como evidência da ordem da recepção, e o Tenancy julga, sobre a localização EFETIVA da sessão, as restauração que de fato alteraram a cadeia daquele contexto. Cobre os dois comportamentos
/// incorretos apontados (sessão transferida suprimida por restauração não relacionada; contexto continuamente atendido suprimido por alteração de abrangência), as restaurações reais em curso (sem commit), o rollback e a
/// localização que muda entre a recepção e o processamento.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AdmissaoPorEvidenciaDeRecepcaoTests(PostgresFixture banco)
{
    private static readonly string Execucao = Guid.NewGuid().ToString("N")[..8];

    private static string Id(string nome) => $"wamid.{nome}-{Execucao}";

    private static Func<CapturaHttp, CancellationToken, Task<HttpResponseMessage>> Responde(string texto) =>
        (_, _) => Task.FromResult(ServidorOpenAiSimulado.Sucesso(CenarioDeAgentes.Responder(texto), 150, 0, 25, "req_r801"));

    private sealed record Cena(EnsaioDeWhatsApp E, TenantInfo Tenant, string Admin, Guid Unidade0, Guid UnidadeC, string NumeroC, Guid InstanciaC);

    private async Task<Cena> MontarAsync(string prefixo)
    {
        // O escopo de sistema do ensaio (ComoSistemaAsync) usa o relógio simulado COMPARTILHADO dos Agents, que outros testes adiantam: sem reiniciá-lo, a transferência da sessão ficaria datada no futuro em relação às mensagens reais do Receiver.
        banco.RelogioDosAgentes.Sincronizar();
        var e = await EnsaioDeWhatsApp.IniciarAsync(banco, prefixo);
        await e.Ia.CadastrarChaveAsync();
        e.Ia.OpenAi.Roteiros.Definir(EnsaioDeIa.ChaveCanario, Responde("Resposta automática do ensaio."));

        TenantInfo tenant;
        await using (var consulta = banco.NovoEscopo())
        {
            tenant = await consulta.ServiceProvider.GetRequiredService<ITenantDirectory>().FindBySlugAsync(e.Ia.Slug) ?? throw new InvalidOperationException("O tenant do ensaio não existe.");
        }

        var admin = await e.Ia.Api.LoginAsync(await banco.CriarAdministradorDoTenantAsync(tenant));
        var unidade0 = (Guid)(await EscalarAsync("SELECT default_business_unit_id FROM channels.channel_instances WHERE id = @i", ("i", e.InstanciaId)))!;

        var numeroC = $"5511{Random.Shared.NextInt64(100000000, 999999999)}";
        Guid unidadeC = Guid.Empty;
        Guid instanciaC = Guid.Empty;
        await e.Ia.ComoSistemaAsync(async sp =>
        {
            var unidade = await sp.GetRequiredService<BusinessUnitService>().CreateAsync(e.OrganizacaoId, "Filial " + prefixo, BusinessUnitKind.Branch);
            unidadeC = unidade.Id;
            var instancias = sp.GetRequiredService<ChannelInstanceService>();
            var instancia = await instancias.RegisterAsync(e.ContaId, "Número C " + prefixo, numeroC, "+55 11 3000-0001", null);
            instanciaC = instancia.Id;
            await instancias.AuthorizeUnitAsync(instancia.Id, unidade.Id);
            await instancias.SetDefaultsAsync(instancia.Id, unidade.Id, null);
            await instancias.ActivateAsync(instancia.Id);
            await instancias.AuthorizeUnitAsync(e.InstanciaId, unidade.Id); // a sessão do número 1 pode ser transferida para a filial
            return 0;
        });

        return new Cena(e, tenant, admin, unidade0, unidadeC, numeroC, instanciaC);
    }

    private NpgsqlConnection Abrir()
    {
        var conexao = new NpgsqlConnection(banco.ConnectionString);
        conexao.Open();
        return conexao;
    }

    private async Task<object?> EscalarAsync(string sql, params (string Nome, object Valor)[] parametros)
    {
        await using var conexao = Abrir();
        await using var comando = new NpgsqlCommand(sql, conexao);
        foreach (var (nome, valor) in parametros)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        var r = await comando.ExecuteScalarAsync();
        return r is DBNull ? null : r;
    }

    private async Task UnidadeAsync(Cena c, Guid unidade, bool ativa)
    {
        using var r = await c.E.Ia.Api.EnviarAsync(c.Admin, HttpMethod.Post, $"/business-units/{unidade}/status", new { active = ativa, reason = "R8-01", confirmed = true });
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
    }

    private async Task<bool?> MarcadaAsync(string idDoProvedor) =>
        (bool?)await EscalarAsync("SELECT received_while_structure_blocked FROM conversations.messages WHERE provider_event_id = @p", ("p", idDoProvedor));

    private async Task AguardarRegistradaAsync(string idDoProvedor) =>
        await EnsaioDeIa.AguardarAsync(async () => await MarcadaAsync(idDoProvedor) is not null, $"a mensagem {idDoProvedor} deveria ser registrada");

    private static async Task AguardarRespostasAsync(Cena c, int quantidade) =>
        await c.E.EsperarAsync(async () => c.E.Graph.Capturas.Count == quantidade, $"deveriam sair {quantidade} resposta(s) pelo WhatsApp");

    private static async Task NadaAMaisAsync(Cena c, int respostasEsperadas)
    {
        await Task.Delay(TimeSpan.FromSeconds(3));
        Assert.Equal(respostasEsperadas, c.E.Graph.Capturas.Count);
        Assert.Equal(respostasEsperadas, (await c.E.Ia.LedgerAsync()).AsArray().Count);
        Assert.Equal(respostasEsperadas, (await c.E.Ia.TurnosAsync()).AsArray().Count);
    }

    private Task<HttpStatusCode> EnviarAsync(Cena c, string numero, string idDaMensagem, string cliente, string nome, string texto) =>
        c.E.EnviarWebhookAsync(c.E.PayloadDeTexto(idDaMensagem, cliente, nome, texto, numero: numero));

    /// <summary>Uma sessão já existente para o contato, na localização do número (a primeira mensagem é respondida e conta uma resposta).</summary>
    private async Task<Guid> SessaoExistenteAsync(Cena c, string numero, string idDaMensagem, string cliente, string nome)
    {
        var antes = c.E.Graph.Capturas.Count;
        Assert.Equal(HttpStatusCode.OK, await EnviarAsync(c, numero, idDaMensagem, cliente, nome, "Olá"));
        var sessao = await c.E.EsperarSessaoAsync(nome);
        await AguardarRespostasAsync(c, antes + 1);
        return sessao;
    }

    private async Task TransferirAsync(Cena c, Guid sessao, Guid unidade, Guid? setor = null)
    {
        var visao = await c.E.Ia.ComoSistemaAsync(sp => sp.GetRequiredService<IConversationQueries>().GetSessionAsync(sessao));
        var resultado = await c.E.Ia.ComoSistemaAsync(sp => sp.GetRequiredService<IHandlingCommands>().TransferSessionAsync(
            new TransferSessionCommand(sessao, unidade, setor, visao!.StateVersion, Guid.NewGuid(), "r8-01")));
        Assert.Equal(TransferOutcome.Applied, resultado.Outcome);
    }

    /// <summary>A reativação de uma unidade EM CURSO, sem commit, com o código REAL do Tenancy: a escrita da auditoria (depois de gravar a estrutura, antes do commit) fica bloqueada por uma trava de tabela até a liberação.</summary>
    private async Task<(Task<HttpResponseMessage> Reativacao, Func<Task> Liberar)> ReativacaoRealEmCursoAsync(Cena c, Guid unidade)
    {
        var conexao = Abrir();
        var tx = await conexao.BeginTransactionAsync();
        await using (var trava = new NpgsqlCommand("LOCK TABLE audit.audit_events IN ACCESS EXCLUSIVE MODE", conexao, tx))
        {
            await trava.ExecuteNonQueryAsync();
        }

        var tarefa = c.E.Ia.Api.EnviarAsync(c.Admin, HttpMethod.Post, $"/business-units/{unidade}/status", new { active = true, reason = "R8-01", confirmed = true });
        // A estrutura já foi gravada (sem commit) quando a escrita da auditoria bloqueia: dá tempo ao código real de chegar lá.
        await Task.Delay(TimeSpan.FromSeconds(2));
        Assert.False(tarefa.IsCompleted, "a reativação real deveria estar em curso (bloqueada na auditoria)");
        return (tarefa, async () =>
        {
            await tx.CommitAsync();
            await tx.DisposeAsync();
            await conexao.DisposeAsync();
        });
    }

    // 1: sessão transferida recebendo mensagem durante restauração NÃO relacionada (o 1.º comportamento incorreto da 8.ª auditoria)

    [Fact]
    public async Task Sessao_transferida_recebendo_mensagem_com_uma_restauracao_nao_relacionada_em_curso_continua_elegivel_e_a_origem_so_conta_se_a_mensagem_chegou_nela()
    {
        var c = await MontarAsync("r801a");
        await using var ensaio = c.E;
        const string cliente = "5511999980101";
        var sessao = await SessaoExistenteAsync(c, ensaio.NumeroDoCanal, Id("T0"), cliente, "Mauro");
        await TransferirAsync(c, sessao, c.UnidadeC); // a sessão agora está na Filial (unidade C)
        var respostasAntes = ensaio.Graph.Capturas.Count;
        await ensaio.Ia.PararWorkerAsync();

        // A unidade de ORIGEM (matriz) é restaurada com a restauração em curso (sem commit) quando a mensagem chega: NÃO é o contexto da sessão.
        await UnidadeAsync(c, c.Unidade0, false);
        await using (var conexao = Abrir())
        {
            await using var tx = await conexao.BeginTransactionAsync();
            await using (var restaura = new NpgsqlCommand("UPDATE tenancy.business_units SET is_active = TRUE, reactivated_at = now() WHERE tenant_id = @t AND id = @u", conexao, tx))
            {
                restaura.Parameters.AddWithValue("t", c.Tenant.TenantId.Value);
                restaura.Parameters.AddWithValue("u", c.Unidade0);
                await restaura.ExecuteNonQueryAsync();
            }

            Assert.Equal(HttpStatusCode.OK, await EnviarAsync(c, ensaio.NumeroDoCanal, Id("T1"), cliente, "Mauro", "Mais uma dúvida")); // a rota do número aponta para a matriz, a sessão está na filial
            await tx.CommitAsync();
        }

        await ensaio.Ia.SubirWorkerAsync();
        await AguardarRegistradaAsync(Id("T1"));
        await AguardarRespostasAsync(c, respostasAntes + 1);
        Assert.False(await MarcadaAsync(Id("T1"))); // contexto da sessão (filial) continuamente operacional: elegível
        await NadaAMaisAsync(c, respostasAntes + 1);
    }

    [Fact]
    public async Task Sessao_transferida_depois_da_recepcao_tem_a_origem_julgada_e_a_mensagem_recebida_com_a_origem_bloqueada_nao_vira_automacao()
    {
        var c = await MontarAsync("r801b");
        await using var ensaio = c.E;
        const string cliente = "5511999980201";
        var sessao = await SessaoExistenteAsync(c, ensaio.NumeroDoCanal, Id("U0"), cliente, "Mauro");
        var respostasAntes = ensaio.Graph.Capturas.Count;
        await ensaio.Ia.PararWorkerAsync();

        await UnidadeAsync(c, c.Unidade0, false); // a localização da sessão está bloqueada quando a mensagem chega
        Assert.Equal(HttpStatusCode.OK, await EnviarAsync(c, ensaio.NumeroDoCanal, Id("U1"), cliente, "Mauro", "Preciso de jejum?"));
        await UnidadeAsync(c, c.Unidade0, true); // restaurada depois da recepção
        await TransferirAsync(c, sessao, c.UnidadeC); // com o Worker parado: a Inbox ainda não foi processada // depois da restauração, o atendente transfere a sessão para um contexto operacional
        await ensaio.Ia.SubirWorkerAsync();

        await AguardarRegistradaAsync(Id("U1"));
        Assert.True(await MarcadaAsync(Id("U1"))); // a origem foi restaurada depois da recepção: a mensagem não vira automação por ter sido transferida
        await NadaAMaisAsync(c, respostasAntes);
    }

    // 2: alteração REAL de abrangência mantendo atendida a organização responsável (o 2.º comportamento incorreto da 8.ª auditoria)

    private async Task<Guid> CriarSetorDaMatrizAsync(Cena c, string nome) =>
        await c.E.Ia.ComoSistemaAsync(async sp => (await sp.GetRequiredService<DepartmentService>().CreateAsync(c.Unidade0, nome)).Id);

    private Task<HttpResponseMessage> AbrangenciaAsync(Cena c, Guid setor, params Guid[] unidades) =>
        c.E.Ia.Api.EnviarAsync(c.Admin, HttpMethod.Put, $"/departments/{setor}/coverage", new
        {
            mode = "Selected",
            targets = unidades.Select(u => new { organizationId = c.E.OrganizacaoId, businessUnitId = (Guid?)u }).ToArray(),
        });

    [Fact]
    public async Task Alteracao_real_de_abrangencia_nao_suprime_a_mensagem_do_contexto_que_continuou_atendido_e_o_corte_dele_fica_intacto()
    {
        var c = await MontarAsync("r801c");
        await using var ensaio = c.E;
        var setor = await CriarSetorDaMatrizAsync(c, "Triagem " + Execucao);
        using (var r = await AbrangenciaAsync(c, setor, c.Unidade0))
        {
            Assert.Equal(HttpStatusCode.OK, r.StatusCode); // só a matriz é atendida pelo setor (que é dela)
        }

        const string cliente = "5511999980301";
        var sessao = await SessaoExistenteAsync(c, ensaio.NumeroDoCanal, Id("A0"), cliente, "Mauro");
        await TransferirAsync(c, sessao, c.Unidade0, setor); // a sessão passa a ser atendida pelo setor da organização, no contexto (matriz, setor)
        var respostasAntes = ensaio.Graph.Capturas.Count;
        await ensaio.Ia.PararWorkerAsync();

        // A mensagem é aceita ANTES da alteração de abrangência.
        Assert.Equal(HttpStatusCode.OK, await EnviarAsync(c, ensaio.NumeroDoCanal, Id("A1"), cliente, "Mauro", "Preciso de jejum?"));

        // A alteração REAL de abrangência: a matriz continua atendida; a filial passa a ser atendida também.
        using (var r = await AbrangenciaAsync(c, setor, c.Unidade0, c.UnidadeC))
        {
            Assert.Equal(HttpStatusCode.OK, r.StatusCode);
        }

        // A matriz é atendida pelo setor dela desde sempre (sem linha de época); só o que PASSA a ser atendido ganha corte novo, carimbado com a transação. (A preservação da época de quem continua atendido é provada no gate, em EvidenciaDeRecepcaoNoGateTests.)
        Assert.NotNull(await EscalarAsync("SELECT served_since_txid FROM tenancy.department_service_epochs WHERE department_id = @d AND business_unit_id = @u", ("d", setor), ("u", c.UnidadeC)));

        await ensaio.Ia.SubirWorkerAsync();
        await AguardarRegistradaAsync(Id("A1"));
        await AguardarRespostasAsync(c, respostasAntes + 1);
        Assert.False(await MarcadaAsync(Id("A1"))); // continuamente atendido: elegível, mesmo com a alteração de abrangência depois da recepção
        await NadaAMaisAsync(c, respostasAntes + 1);
    }

    // 3: contexto efetivamente bloqueado recebendo mensagem durante a restauração REAL sem commit; 4: a mensagem espera na Inbox até depois dela

    [Fact]
    public async Task Mensagem_do_contexto_bloqueado_durante_a_restauracao_real_sem_commit_fica_no_historico_sem_automacao_e_a_posterior_e_normal()
    {
        var c = await MontarAsync("r801d");
        await using var ensaio = c.E;
        await ensaio.Ia.PararWorkerAsync();
        await UnidadeAsync(c, c.Unidade0, false);

        var (reativacao, liberar) = await ReativacaoRealEmCursoAsync(c, c.Unidade0);
        Assert.Equal(HttpStatusCode.OK, await EnviarAsync(c, ensaio.NumeroDoCanal, Id("D1"), "5511999980401", "Mauro", "Preciso de jejum?")); // chega com a restauração sem commit
        Assert.Equal(HttpStatusCode.OK, await EnviarAsync(c, c.NumeroC, Id("D2"), "5511999980402", "Ana", "Qual o horário?")); // contexto não afetado
        await liberar();
        using (var resposta = await reativacao)
        {
            Assert.Equal(HttpStatusCode.NoContent, resposta.StatusCode);
        }

        await ensaio.Ia.SubirWorkerAsync();
        await AguardarRegistradaAsync(Id("D1"));
        await AguardarRegistradaAsync(Id("D2"));
        await AguardarRespostasAsync(c, 1);
        Assert.Equal("5511999980402", Assert.Single(ensaio.Graph.Capturas).Para);
        Assert.True(await MarcadaAsync(Id("D1")));
        Assert.False(await MarcadaAsync(Id("D2")));

        // Mensagem legítima depois da restauração: normal.
        Assert.Equal(HttpStatusCode.OK, await EnviarAsync(c, ensaio.NumeroDoCanal, Id("D3"), "5511999980403", "Pedro", "E o preço?"));
        await AguardarRespostasAsync(c, 2);
        Assert.False(await MarcadaAsync(Id("D3")));
        await NadaAMaisAsync(c, 2);
    }

    // 6: rollback com contexto ativo e com contexto bloqueado

    [Fact]
    public async Task Rollback_da_alteracao_nao_afeta_o_contexto_ativo_e_o_contexto_bloqueado_continua_bloqueado()
    {
        var c = await MontarAsync("r801e");
        await using var ensaio = c.E;
        await ensaio.Ia.PararWorkerAsync();
        await UnidadeAsync(c, c.Unidade0, false); // contexto bloqueado

        await using (var conexao = Abrir())
        {
            await using var tx = await conexao.BeginTransactionAsync();
            // Restauração da matriz (bloqueada) e desativação da filial (ativa) em curso, as duas DESFEITAS.
            foreach (var (unidade, ativa) in new[] { (c.Unidade0, true), (c.UnidadeC, false) })
            {
                await using var altera = new NpgsqlCommand("UPDATE tenancy.business_units SET is_active = @a, reactivated_at = CASE WHEN @a THEN now() ELSE reactivated_at END WHERE tenant_id = @t AND id = @u", conexao, tx);
                altera.Parameters.AddWithValue("a", ativa);
                altera.Parameters.AddWithValue("t", c.Tenant.TenantId.Value);
                altera.Parameters.AddWithValue("u", unidade);
                await altera.ExecuteNonQueryAsync();
            }

            Assert.Equal(HttpStatusCode.OK, await EnviarAsync(c, ensaio.NumeroDoCanal, Id("E1"), "5511999980501", "Mauro", "Preciso de jejum?"));
            Assert.Equal(HttpStatusCode.OK, await EnviarAsync(c, c.NumeroC, Id("E2"), "5511999980502", "Ana", "Qual o horário?"));
            await tx.RollbackAsync();
        }

        await ensaio.Ia.SubirWorkerAsync();
        await AguardarRegistradaAsync(Id("E1"));
        await AguardarRegistradaAsync(Id("E2"));
        await AguardarRespostasAsync(c, 1);
        Assert.Equal("5511999980502", Assert.Single(ensaio.Graph.Capturas).Para); // o contexto ativo seguiu normalmente
        Assert.False(await MarcadaAsync(Id("E2")));
        Assert.True(await MarcadaAsync(Id("E1"))); // o contexto bloqueado continua bloqueado (a restauração foi desfeita)

        // Depois, a restauração REAL do contexto bloqueado: a mensagem do intervalo continua sem automação, e a nova é normal.
        await UnidadeAsync(c, c.Unidade0, true);
        Assert.Equal(HttpStatusCode.OK, await EnviarAsync(c, ensaio.NumeroDoCanal, Id("E3"), "5511999980503", "Pedro", "E o preço?"));
        await AguardarRespostasAsync(c, 2);
        Assert.False(await MarcadaAsync(Id("E3")));
        Assert.True(await MarcadaAsync(Id("E1")));
        await NadaAMaisAsync(c, 2);
    }
}
