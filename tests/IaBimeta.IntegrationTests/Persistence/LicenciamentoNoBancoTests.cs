using System.Data;
using Npgsql;

namespace IaBimeta.IntegrationTests.Persistence;

/// <summary>
/// Etapa 07.2A — as garantias do BANCO (PostgreSQL real), por SQL direto, sem a aplicação: imutabilidade integral das versões publicadas (DE-E07-H14), estados só 1 e 9 (H01/H03), histórico somente acréscimo, moeda imutável e a NÃO
/// SOBREPOSIÇÃO de condições sob concorrência em READ COMMITTED, REPEATABLE READ e SERIALIZABLE (H10, ajuste técnico 4), sem extensão. Dados sintéticos; tenants são identificadores aleatórios (as tabelas comerciais não têm FK
/// para o Tenancy).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class LicenciamentoNoBancoTests(PostgresFixture banco)
{
    private async Task<NpgsqlConnection> AbrirAsync()
    {
        var conexao = new NpgsqlConnection(banco.ConnectionString);
        await conexao.OpenAsync();
        return conexao;
    }

    private static async Task ExecutarAsync(NpgsqlConnection c, string sql, NpgsqlTransaction? t = null, params (string Nome, object Valor)[] p)
    {
        await using var comando = new NpgsqlCommand(sql, c, t);
        foreach (var (nome, valor) in p)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        await comando.ExecuteNonQueryAsync();
    }

    private static async Task<T> EscalarAsync<T>(NpgsqlConnection c, string sql, params (string Nome, object Valor)[] p)
    {
        await using var comando = new NpgsqlCommand(sql, c);
        foreach (var (nome, valor) in p)
        {
            comando.Parameters.AddWithValue(nome, valor);
        }

        return (T)(await comando.ExecuteScalarAsync())!;
    }

    /// <summary>Uma tabela com uma versão (rascunho com uma faixa) e, se pedido, publicada.</summary>
    private async Task<(Guid Tabela, Guid Versao)> VersaoAsync(NpgsqlConnection c, bool publicar, string moeda = "BRL")
    {
        var tabela = Guid.NewGuid();
        var versao = Guid.NewGuid();
        await ExecutarAsync(c, """
            INSERT INTO identity.license_price_tables (id, name, currency_code, is_default, status, created_at, updated_at, revision)
            VALUES (@t, @n, @m, false, 1, now(), now(), 1);
            INSERT INTO identity.license_price_table_versions (id, table_id, version_number, status, effective_from, minimum_quantity, created_at, updated_at, revision)
            VALUES (@v, @t, 1, 1, current_date, 1, now(), now(), 1);
            INSERT INTO identity.license_price_bands (version_id, ordinal, from_quantity, to_quantity, unit_price) VALUES (@v, 0, 1, NULL, 13.37);
            """, null, ("t", tabela), ("v", versao), ("n", "sintetica-banco-" + Guid.NewGuid().ToString("N")), ("m", moeda));
        if (publicar)
        {
            await ExecutarAsync(c, "UPDATE identity.license_price_table_versions SET status = 2, composition_hash = repeat('a', 64), published_at = now() WHERE id = @v", null, ("v", versao));
        }

        return (tabela, versao);
    }

    private async Task<(Guid Contrato, Guid Tenant)> ContratoAsync(NpgsqlConnection c)
    {
        var (tabela, versao) = await VersaoAsync(c, publicar: true);
        var contrato = Guid.NewGuid();
        var tenant = Guid.NewGuid();
        await ExecutarAsync(c, """
            INSERT INTO identity.license_contracts (id, tenant_id, status, currency_code, price_table_id, price_table_version_id, licensed_quantity, planned_start_date, created_at, updated_at, revision)
            VALUES (@c, @tn, 1, 'BRL', @t, @v, 10, '2030-01-01', now(), now(), 1)
            """, null, ("c", contrato), ("tn", tenant), ("t", tabela), ("v", versao));
        return (contrato, tenant);
    }

    private const string InserirCondicao = """
        INSERT INTO identity.license_special_conditions (id, contract_id, tenant_id, kind, percent, valid_from, valid_until, status, created_at, recorded_on, revision)
        VALUES (gen_random_uuid(), @c, @tn, 1, 10, @de, @ate, 1, now(), current_date, 1)
        """;

    private static async Task<string> RecusaAsync(Func<Task> acao)
    {
        var ex = await Assert.ThrowsAsync<PostgresException>(acao);
        return ex.SqlState == "P0001" ? ex.MessageText.Split(':')[0] : ex.SqlState;
    }

    // ---- Imutabilidade integral (TC-2A-06, 07) ----

    [Fact]
    public async Task TC_2A_06_versao_publicada_recusa_update_de_qualquer_coluna_e_delete_e_faixas_recusam_update_e_delete()
    {
        await using var c = await AbrirAsync();
        var (_, versao) = await VersaoAsync(c, publicar: true);
        foreach (var sql in new[]
        {
            "UPDATE identity.license_price_table_versions SET effective_from = effective_from + 1 WHERE id = @v",
            "UPDATE identity.license_price_table_versions SET minimum_quantity = 7 WHERE id = @v",
            "UPDATE identity.license_price_table_versions SET composition_hash = repeat('b', 64) WHERE id = @v",
            "UPDATE identity.license_price_table_versions SET status = 1 WHERE id = @v",
            "DELETE FROM identity.license_price_table_versions WHERE id = @v",
            "UPDATE identity.license_price_bands SET unit_price = 99.99 WHERE version_id = @v",
            "UPDATE identity.license_price_bands SET to_quantity = 500 WHERE version_id = @v",
            "DELETE FROM identity.license_price_bands WHERE version_id = @v",
        })
        {
            Assert.Equal("commercial.version-immutable", await RecusaAsync(() => ExecutarAsync(c, sql, null, ("v", versao))));
        }

        Assert.Equal(13.37m, await EscalarAsync<decimal>(c, "SELECT unit_price FROM identity.license_price_bands WHERE version_id = @v", ("v", versao)));
    }

    [Fact]
    public async Task TC_2A_07_insert_e_movimentacao_de_faixa_em_publicada_e_truncate_recusados()
    {
        await using var c = await AbrirAsync();
        var (_, publicada) = await VersaoAsync(c, publicar: true);
        var (_, rascunho) = await VersaoAsync(c, publicar: false);

        Assert.Equal("commercial.version-immutable", await RecusaAsync(() => ExecutarAsync(c,
            "INSERT INTO identity.license_price_bands (version_id, ordinal, from_quantity, to_quantity, unit_price) VALUES (@v, 1, 2, NULL, 1.00)", null, ("v", publicada))));

        // Mover faixa do rascunho PARA a publicada e da publicada para o rascunho.
        Assert.Equal("commercial.version-immutable", await RecusaAsync(() => ExecutarAsync(c,
            "UPDATE identity.license_price_bands SET version_id = @p, ordinal = 9 WHERE version_id = @r", null, ("p", publicada), ("r", rascunho))));
        Assert.Equal("commercial.version-immutable", await RecusaAsync(() => ExecutarAsync(c,
            "UPDATE identity.license_price_bands SET version_id = @r, ordinal = 9 WHERE version_id = @p", null, ("p", publicada), ("r", rascunho))));

        // Versão não nasce publicada.
        Assert.Equal("commercial.version-immutable", await RecusaAsync(() => ExecutarAsync(c, """
            INSERT INTO identity.license_price_table_versions (id, table_id, version_number, status, effective_from, minimum_quantity, composition_hash, created_at, updated_at, revision)
            SELECT gen_random_uuid(), table_id, 99, 2, current_date + 400, 1, repeat('c', 64), now(), now(), 1 FROM identity.license_price_table_versions WHERE id = @v
            """, null, ("v", publicada))));

        foreach (var tabela in new[] { "license_price_bands", "license_price_table_versions", "license_price_tables", "license_contracts", "license_special_conditions", "license_contract_history" })
        {
            var codigo = await RecusaAsync(() => ExecutarAsync(c, $"TRUNCATE identity.{tabela} CASCADE"));
            Assert.StartsWith("commercial.", codigo);
        }
    }

    [Fact]
    public async Task TC_2A_07_faixa_incluida_durante_a_publicacao_e_recusada_depois_do_commit()
    {
        await using var publicador = await AbrirAsync();
        await using var intruso = await AbrirAsync();
        var (_, versao) = await VersaoAsync(publicador, publicar: false);

        // A publicação trava a versão (FOR UPDATE), como a aplicação faz, e ainda não confirmou.
        await using var tx = await publicador.BeginTransactionAsync();
        await ExecutarAsync(publicador, "SELECT 1 FROM identity.license_price_table_versions WHERE id = @v FOR UPDATE", tx, ("v", versao));

        // A inclusão concorrente fica esperando o FOR SHARE do gatilho.
        var inclusao = Task.Run(() => ExecutarAsync(intruso, "INSERT INTO identity.license_price_bands (version_id, ordinal, from_quantity, to_quantity, unit_price) VALUES (@v, 1, 2, NULL, 2.00)", null, ("v", versao)));
        await Task.Delay(600);
        Assert.False(inclusao.IsCompleted, "a inclusão deveria esperar a publicação");

        await ExecutarAsync(publicador, "UPDATE identity.license_price_table_versions SET status = 2, composition_hash = repeat('d', 64), published_at = now() WHERE id = @v", tx, ("v", versao));
        await tx.CommitAsync();

        Assert.Equal("commercial.version-immutable", await RecusaAsync(() => inclusao));
        Assert.Equal(1L, await EscalarAsync<long>(publicador, "SELECT count(*) FROM identity.license_price_bands WHERE version_id = @v", ("v", versao)));
    }

    [Fact]
    public async Task TC_2A_37_moeda_da_tabela_imutavel_no_banco()
    {
        await using var c = await AbrirAsync();
        var (tabela, _) = await VersaoAsync(c, publicar: false);
        Assert.Equal("commercial.currency-mismatch", await RecusaAsync(() => ExecutarAsync(c, "UPDATE identity.license_price_tables SET currency_code = 'USD' WHERE id = @t", null, ("t", tabela))));
    }

    // ---- Estados do contrato e histórico (TC-2A-14, 23) ----

    [Fact]
    public async Task TC_2A_14_contrato_so_nos_estados_1_e_9_e_nunca_excluido()
    {
        await using var c = await AbrirAsync();
        var (contrato, _) = await ContratoAsync(c);
        foreach (var estado in new[] { 0, 2, 3, 5, 8, 10 })
        {
            var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecutarAsync(c, "UPDATE identity.license_contracts SET status = @s WHERE id = @c", null, ("s", estado), ("c", contrato)));
            Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);
        }

        Assert.Equal("commercial.contract-not-editable", await RecusaAsync(() => ExecutarAsync(c, "DELETE FROM identity.license_contracts WHERE id = @c", null, ("c", contrato))));
        await ExecutarAsync(c, "UPDATE identity.license_contracts SET status = 9, discarded_at = now() WHERE id = @c", null, ("c", contrato));
        Assert.Equal("commercial.contract-not-editable", await RecusaAsync(() => ExecutarAsync(c, "UPDATE identity.license_contracts SET status = 1 WHERE id = @c", null, ("c", contrato))));
    }

    [Fact]
    public async Task TC_2A_23_historico_somente_acrescimo()
    {
        await using var c = await AbrirAsync();
        var (contrato, tenant) = await ContratoAsync(c);
        await ExecutarAsync(c, """
            INSERT INTO identity.license_contract_history (id, contract_id, tenant_id, sequence, kind, recorded_on, commercial_time_zone, calculation_rule_version, snapshot, occurred_at)
            VALUES (gen_random_uuid(), @c, @t, 1, 'contract.prepared', current_date, 'America/Sao_Paulo', 'licensing-calc-v1', '{}'::jsonb, now())
            """, null, ("c", contrato), ("t", tenant));
        Assert.Equal("commercial.history-append-only", await RecusaAsync(() => ExecutarAsync(c, "UPDATE identity.license_contract_history SET kind = 'x' WHERE contract_id = @c", null, ("c", contrato))));
        Assert.Equal("commercial.history-append-only", await RecusaAsync(() => ExecutarAsync(c, "DELETE FROM identity.license_contract_history WHERE contract_id = @c", null, ("c", contrato))));
    }

    // ---- Condições: alinhamento, imutabilidade dos valores e não sobreposição (TC-2A-19, 63, 80) ----

    [Fact]
    public async Task TC_2A_19_alinhamento_ao_dia_1_e_sobreposicao_recusados_pelo_banco()
    {
        await using var c = await AbrirAsync();
        var (contrato, tenant) = await ContratoAsync(c);
        var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecutarAsync(c, InserirCondicao, null, ("c", contrato), ("tn", tenant), ("de", new DateOnly(2030, 1, 2)), ("ate", DBNull.Value)));
        Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);
        ex = await Assert.ThrowsAsync<PostgresException>(() => ExecutarAsync(c, InserirCondicao, null, ("c", contrato), ("tn", tenant), ("de", new DateOnly(2030, 1, 1)), ("ate", new DateOnly(2030, 2, 15))));
        Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);

        await ExecutarAsync(c, InserirCondicao, null, ("c", contrato), ("tn", tenant), ("de", new DateOnly(2030, 1, 1)), ("ate", new DateOnly(2030, 4, 1)));
        // Adjacente (semiaberto): aceita.
        await ExecutarAsync(c, InserirCondicao, null, ("c", contrato), ("tn", tenant), ("de", new DateOnly(2030, 4, 1)), ("ate", new DateOnly(2030, 6, 1)));
        // Sobreposta: recusada.
        Assert.Equal("commercial.condition-overlap", await RecusaAsync(() => ExecutarAsync(c, InserirCondicao, null, ("c", contrato), ("tn", tenant), ("de", new DateOnly(2030, 3, 1)), ("ate", DBNull.Value))));
        // Valores de condição registrada não mudam.
        Assert.Equal("commercial.condition-alignment", await RecusaAsync(() => ExecutarAsync(c, "UPDATE identity.license_special_conditions SET percent = 50 WHERE contract_id = @c", null, ("c", contrato))));
        Assert.Equal("commercial.condition-not-cancellable", await RecusaAsync(() => ExecutarAsync(c, "DELETE FROM identity.license_special_conditions WHERE contract_id = @c", null, ("c", contrato))));
    }

    [Theory]
    [InlineData(IsolationLevel.ReadCommitted)]
    [InlineData(IsolationLevel.RepeatableRead)]
    [InlineData(IsolationLevel.Serializable)]
    public async Task TC_2A_63_e_80_duas_insercoes_sobrepostas_concorrentes_por_sql_direto_nunca_entram_juntas(IsolationLevel isolamento)
    {
        await using var preparo = await AbrirAsync();
        var (contrato, tenant) = await ContratoAsync(preparo);
        await using var a = await AbrirAsync();
        await using var b = await AbrirAsync();

        await using var txA = await a.BeginTransactionAsync(isolamento);
        await using var txB = await b.BeginTransactionAsync(isolamento);
        // B tira o snapshot ANTES de A inserir (o caso perigoso em REPEATABLE READ: B não enxergaria a linha de A).
        await ExecutarAsync(b, "SELECT count(*) FROM identity.license_special_conditions WHERE contract_id = @c", txB, ("c", contrato));
        await ExecutarAsync(a, InserirCondicao, txA, ("c", contrato), ("tn", tenant), ("de", new DateOnly(2031, 1, 1)), ("ate", DBNull.Value));

        var insercaoB = Task.Run(() => ExecutarAsync(b, InserirCondicao, txB, ("c", contrato), ("tn", tenant), ("de", new DateOnly(2031, 6, 1)), ("ate", new DateOnly(2031, 9, 1))));
        await Task.Delay(600);
        Assert.False(insercaoB.IsCompleted, "a segunda inserção deveria esperar a trava da linha do contrato");
        await txA.CommitAsync();

        var falha = await Assert.ThrowsAsync<PostgresException>(() => insercaoB);
        if (isolamento == IsolationLevel.ReadCommitted)
        {
            Assert.Equal("commercial.condition-overlap", falha.MessageText.Split(':')[0]);
        }
        else
        {
            Assert.Equal(PostgresErrorCodes.SerializationFailure, falha.SqlState);
        }

        await txB.RollbackAsync();
        Assert.Equal(1L, await EscalarAsync<long>(preparo, "SELECT count(*) FROM identity.license_special_conditions WHERE contract_id = @c AND status = 1", ("c", contrato)));
    }

    [Fact]
    public async Task TC_2A_15_dois_preparatorios_para_o_mesmo_tenant_o_indice_aceita_um()
    {
        await using var c = await AbrirAsync();
        var (contrato, tenant) = await ContratoAsync(c);
        var tabela = await EscalarAsync<Guid>(c, "SELECT price_table_id FROM identity.license_contracts WHERE id = @c", ("c", contrato));
        var versao = await EscalarAsync<Guid>(c, "SELECT price_table_version_id FROM identity.license_contracts WHERE id = @c", ("c", contrato));
        var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecutarAsync(c, """
            INSERT INTO identity.license_contracts (id, tenant_id, status, currency_code, price_table_id, price_table_version_id, licensed_quantity, planned_start_date, created_at, updated_at, revision)
            VALUES (gen_random_uuid(), @tn, 1, 'BRL', @t, @v, 3, '2030-01-01', now(), now(), 1)
            """, null, ("tn", tenant), ("t", tabela), ("v", versao)));
        Assert.Equal(PostgresErrorCodes.UniqueViolation, ex.SqlState);
    }

    [Fact]
    public async Task TC_2A_67_maximos_de_H20_no_postgresql_e_round_numeric_igual_ao_half_up()
    {
        await using var c = await AbrirAsync();
        var (_, versao) = await VersaoAsync(c, publicar: false);
        await ExecutarAsync(c, "UPDATE identity.license_price_bands SET unit_price = 99999999.99, to_quantity = 100000 WHERE version_id = @v", null, ("v", versao));
        Assert.Equal(99_999_999.99m, await EscalarAsync<decimal>(c, "SELECT unit_price FROM identity.license_price_bands WHERE version_id = @v", ("v", versao)));
        var ex = await Assert.ThrowsAsync<PostgresException>(() => ExecutarAsync(c, "UPDATE identity.license_price_bands SET unit_price = 100000000.00 WHERE version_id = @v", null, ("v", versao)));
        Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);
        ex = await Assert.ThrowsAsync<PostgresException>(() => ExecutarAsync(c, "UPDATE identity.license_price_bands SET unit_price = 0.00 WHERE version_id = @v", null, ("v", versao)));
        Assert.Equal(PostgresErrorCodes.CheckViolation, ex.SqlState);

        // numeric(18,2): o bruto máximo, a variação negativa máxima da negociada e a soma de 100 eventos cabem sem perda; numeric(7,4) guarda 100,0000.
        Assert.Equal(9_999_999_999_000.00m, await EscalarAsync<decimal>(c, "SELECT (100000 * 99999999.99)::numeric(18,2)"));
        Assert.Equal(-9_999_999_999_000.00m, await EscalarAsync<decimal>(c, "SELECT (-9999999999000.00)::numeric(18,2)"));
        Assert.Equal(999_999_999_999_999.00m, await EscalarAsync<decimal>(c, "SELECT (100 * 9999999999999.99)::numeric(18,2)"));
        Assert.Equal(100.0000m, await EscalarAsync<decimal>(c, "SELECT 100.0000::numeric(7,4)"));

        // TC-2A-31: o round(numeric, 2) do PostgreSQL (meio para longe do zero) coincide com o Half Up do motor num lote sintético.
        var aleatorio = new Random(31);
        for (var i = 0; i < 300; i++)
        {
            var valor = Math.Round((decimal)aleatorio.NextDouble() * 10000m, 3) + (i % 3 == 0 ? 0.005m : 0m);
            var doBanco = await EscalarAsync<decimal>(c, "SELECT round(@x::numeric, 2)", ("x", valor));
            Assert.Equal(IaBimeta.Identity.Domain.Licensing.Pricing.CommercialRounding.HalfUp2(valor), doBanco);
        }
    }

    [Fact]
    public void TC_2A_41_migrations_comerciais_nao_inserem_linhas_comerciais()
    {
        var raiz = AppContext.BaseDirectory;
        while (raiz is not null && !Directory.Exists(Path.Combine(raiz, "backend")))
        {
            raiz = Path.GetDirectoryName(raiz);
        }

        Assert.NotNull(raiz);
        var pasta = Path.Combine(raiz, "backend", "modules", "identity", "IaBimeta.Identity.Infrastructure", "Migrations");
        var arquivos = Directory.GetFiles(pasta, "*_Licensing0*.cs").Where(f => !f.EndsWith(".Designer.cs", StringComparison.Ordinal)).ToList();
        Assert.Equal(4, arquivos.Count); // Licensing01 a 03 e Licensing04CommercialApprovalPending (R2, Prompt 09)
        foreach (var arquivo in arquivos)
        {
            var texto = File.ReadAllText(arquivo);
            Assert.DoesNotMatch(@"INSERT\s+INTO\s+identity\.license_", texto);
            Assert.DoesNotContain("InsertData", texto, StringComparison.Ordinal);
        }
    }
}
