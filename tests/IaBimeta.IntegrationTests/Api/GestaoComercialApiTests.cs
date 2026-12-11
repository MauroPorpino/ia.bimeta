using System.Net;
using System.Net.Http.Json;
using System.Text.Json;
using IaBimeta.Api.Provisioning;
using IaBimeta.Identity.Application;
using IaBimeta.Identity.Application.Licensing;
using IaBimeta.Identity.Domain;
using IaBimeta.Identity.Infrastructure;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Application;
using IaBimeta.Tenancy.Contracts;
using Microsoft.AspNetCore.Routing;
using Microsoft.Extensions.Configuration;
using Microsoft.Extensions.DependencyInjection;
using Npgsql;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// Etapa 07.2A pela API REAL (HTTP, PostgreSQL real, dados SINTÉTICOS): B1 (tabelas e versões), B2 (contrato preparatório, condições, histórico, ocupação agregada), B3 (simulações), autorização por papel e ajuste individual,
/// autoridade comercial sob concorrência (trava compartilhada × exclusiva), transição das permissões (DE-E07-H22) e AUSÊNCIA de efeito operacional. O tenant técnico é único no banco: os testes criam operadores e empresas próprios.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed partial class GestaoComercialApiTests(PostgresFixture banco)
{
    /// <summary>O banco do fixture, para a outra parte desta classe (correções da auditoria, E072A-04).</summary>
    private PostgresFixture Banco => banco;

    private const string Senha = PostgresFixture.PasswordPadrao;

    private sealed record Operador(Guid Id, string Email, string Token);

    private static readonly object[] FaixasSinteticas =
    {
        new { from = 1, to = 4, unitPrice = "21.13" },
        new { from = 5, to = 12, unitPrice = "17.07" },
        new { from = 13, to = 40, unitPrice = "11.91" },
    };

    private static DateOnly Hoje() => new CommercialClock(TimeProvider.System, new CommercialTimeZoneOptions()).Today();

    private static DateOnly ProximoMes(int meses = 1) => new DateOnly(Hoje().Year, Hoje().Month, 1).AddMonths(meses);

    private async Task<TenantInfo> PlataformaAsync()
    {
        await using var escopo = banco.NovoEscopo();
        return await escopo.ServiceProvider.GetRequiredService<TenantAdministrationService>().EnsurePlatformTenantAsync("Plataforma BImeta (teste)");
    }

    private async Task<Operador> OperadorAsync(ApiServer api, Role papel)
    {
        var plataforma = await PlataformaAsync();
        var email = $"com{Guid.NewGuid().ToString("N")[..10]}@plataforma.local";
        Guid id;
        await using (var escopo = banco.NovoEscopo(PostgresFixture.Contexto(plataforma)))
        {
            var sp = escopo.ServiceProvider;
            var agora = DateTimeOffset.UtcNow;
            var usuario = User.Create(plataforma.TenantId, email, "Operador comercial de teste", sp.GetRequiredService<PasswordHasher>().Hash(Senha), agora);
            await sp.GetRequiredService<IUserRepository>().AddAsync(usuario, UserOrganizationGrant.Create(plataforma.TenantId, usuario.Id, null, papel, agora, null), default);
            id = usuario.Id;
        }

        return new Operador(id, email, await LoginAsync(api, email));
    }

    private static async Task<string> LoginAsync(ApiServer api, string email)
    {
        using var resposta = await api.Client.PostAsJsonAsync("/platform/auth/login", new { email, password = Senha });
        Assert.Equal(HttpStatusCode.OK, resposta.StatusCode);
        return (await resposta.Content.ReadFromJsonAsync<JsonElement>()).GetProperty("token").GetString()!;
    }

    private static async Task<(HttpStatusCode Status, JsonElement Corpo)> ChamarAsync(ApiServer api, string token, HttpMethod metodo, string caminho, object? corpo = null)
    {
        using var resposta = await api.EnviarAsync(token, metodo, caminho, corpo);
        var texto = await resposta.Content.ReadAsStringAsync();
        return (resposta.StatusCode, string.IsNullOrWhiteSpace(texto) ? default : JsonDocument.Parse(texto).RootElement.Clone());
    }

    private static string Codigo(JsonElement problema) => problema.GetProperty("code").GetString()!;

    /// <summary>JSON canônico (chaves ordenadas), para comparar respostas da API com o instantâneo gravado em jsonb (que reordena as chaves).</summary>
    private static string Canonico(JsonElement e) => e.ValueKind switch
    {
        JsonValueKind.Object => "{" + string.Join(",", e.EnumerateObject().OrderBy(p => p.Name, StringComparer.Ordinal).Select(p => JsonSerializer.Serialize(p.Name) + ":" + Canonico(p.Value))) + "}",
        JsonValueKind.Array => "[" + string.Join(",", e.EnumerateArray().Select(Canonico)) + "]",
        _ => e.GetRawText(),
    };

    /// <summary>Uma tabela com uma versão PUBLICADA (vigência hoje) com as faixas informadas.</summary>
    private static async Task<(Guid Tabela, Guid Versao)> TabelaPublicadaAsync(ApiServer api, string token, object[]? faixas = null, int minimo = 1)
    {
        var (s, t) = await ChamarAsync(api, token, HttpMethod.Post, "/platform/commercial/price-tables", new { name = "SINTÉTICA " + Guid.NewGuid().ToString("N")[..8], currency = "BRL" });
        Assert.Equal(HttpStatusCode.Created, s);
        var tabela = t.GetProperty("table").GetProperty("id").GetGuid();
        var (s2, d) = await ChamarAsync(api, token, HttpMethod.Post, $"/platform/commercial/price-tables/{tabela}/versions", new { });
        Assert.Equal(HttpStatusCode.Created, s2);
        var rascunho = d.GetProperty("versions")[0];
        var versao = rascunho.GetProperty("id").GetGuid();
        var (s3, _) = await ChamarAsync(api, token, HttpMethod.Put, $"/platform/commercial/price-versions/{versao}",
            new { effectiveFrom = Hoje(), minimumQuantity = minimo, bands = faixas ?? FaixasSinteticas, revision = rascunho.GetProperty("revision").GetInt32() });
        Assert.Equal(HttpStatusCode.OK, s3);
        var (s4, _) = await ChamarAsync(api, token, HttpMethod.Post, $"/platform/commercial/price-versions/{versao}/publish", new { confirm = true, reason = "nova-tabela-comercial" });
        Assert.Equal(HttpStatusCode.OK, s4);
        return (tabela, versao);
    }

    private static async Task<string> EmpresaAsync(ApiServer api, string token, int limite = 3)
    {
        var slug = $"com-{Guid.NewGuid().ToString("N")[..8]}";
        using var resposta = await api.EnviarAsync(token, HttpMethod.Post, "/platform/companies", new
        {
            slug, name = $"Empresa {slug}", legalName = $"Empresa {slug} Ltda", document = "11.222.333/0001-81", contactName = "Contato", contactEmail = "contato@empresa.local",
            maxUsers = limite, registrationEnabled = true, adminEmail = $"admin@{slug}.local", adminName = "Administrador da empresa",
        });
        Assert.Equal(HttpStatusCode.Created, resposta.StatusCode);
        return slug;
    }

    /// <summary>TC-2A-40: o estado OPERACIONAL de uma empresa (política, usuários, sessões, situação e histórico de situação), para comparar antes e depois dos fluxos comerciais.</summary>
    private async Task<string> InstantaneoOperacionalAsync(Guid tenant)
    {
        await using var c = new NpgsqlConnection(banco.ConnectionString);
        await c.OpenAsync();
        await using var comando = new NpgsqlCommand("""
            SELECT concat_ws('|',
              (SELECT coalesce(string_agg(concat(max_users, ':', registration_enabled, ':', updated_at), ','), '') FROM identity.tenant_user_policies WHERE tenant_id = @t),
              (SELECT coalesce(string_agg(concat(id, ':', status, ':', status_changed_at, ':', auth_mode, ':', password_hash), ',' ORDER BY id), '') FROM identity.users WHERE tenant_id = @t),
              (SELECT coalesce(string_agg(concat(id, ':', revoked_at, ':', expires_at), ',' ORDER BY id), '') FROM identity.sessions WHERE tenant_id = @t),
              (SELECT coalesce(string_agg(concat(user_id, ':', organization_id, ':', role), ',' ORDER BY user_id), '') FROM identity.user_organization_grants WHERE tenant_id = @t),
              (SELECT coalesce(string_agg(concat(user_id, ':', permission, ':', effect), ',' ORDER BY id), '') FROM identity.user_permission_overrides WHERE tenant_id = @t),
              (SELECT concat(status, ':', kind, ':', name, ':', legal_name) FROM tenancy.tenants WHERE id = @t),
              (SELECT count(*) FROM tenancy.tenant_status_changes WHERE tenant_id = @t))
            """, c);
        comando.Parameters.AddWithValue("t", tenant);
        return (string)(await comando.ExecuteScalarAsync())!;
    }

    private async Task<Guid> TenantIdAsync(string slug)
    {
        await using var escopo = banco.NovoEscopo();
        return (await escopo.ServiceProvider.GetRequiredService<IaBimeta.Tenancy.Contracts.Queries.ITenantDirectory>().FindBySlugAsync(slug))!.TenantId.Value;
    }

    private async Task<long> ContarAsync(string sql, params (string, object)[] p)
    {
        await using var c = new NpgsqlConnection(banco.ConnectionString);
        await c.OpenAsync();
        await using var comando = new NpgsqlCommand(sql, c);
        foreach (var (n, v) in p)
        {
            comando.Parameters.AddWithValue(n, v);
        }

        return Convert.ToInt64(await comando.ExecuteScalarAsync());
    }

    // ===================== B1 =====================

    [Fact]
    public async Task B1_tabelas_validacao_publicacao_imutabilidade_padrao_hash_e_auditoria_sem_precos()
    {
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var op = await OperadorAsync(api, Role.PlatformCommercial);
        var nome = "SINTÉTICA nome " + Guid.NewGuid().ToString("N")[..8];

        var (s, t) = await ChamarAsync(api, op.Token, HttpMethod.Post, "/platform/commercial/price-tables", new { name = nome });
        Assert.Equal(HttpStatusCode.Created, s);
        var tabela = t.GetProperty("table").GetProperty("id").GetGuid();
        Assert.Equal("BRL", t.GetProperty("table").GetProperty("currency").GetString());
        (s, t) = await ChamarAsync(api, op.Token, HttpMethod.Post, "/platform/commercial/price-tables", new { name = nome.ToUpperInvariant() });
        Assert.Equal((HttpStatusCode.Conflict, "commercial.table-name-in-use"), (s, Codigo(t)));
        (s, t) = await ChamarAsync(api, op.Token, HttpMethod.Post, "/platform/commercial/price-tables", new { name = "x" + nome, currency = "USD" });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "commercial.currency-not-allowed"), (s, Codigo(t)));

        (s, t) = await ChamarAsync(api, op.Token, HttpMethod.Post, $"/platform/commercial/price-tables/{tabela}/versions", new { });
        var versao = t.GetProperty("versions")[0].GetProperty("id").GetGuid();
        var revisao = t.GetProperty("versions")[0].GetProperty("revision").GetInt32();

        // TC-2A-01/03: todos os problemas, com o índice da faixa; o rascunho recusa faixas inválidas.
        var (sv, validacao) = await ChamarAsync(api, op.Token, HttpMethod.Post, "/platform/commercial/price-versions/validate", new
        {
            bands = new object[] { new { from = 2, to = 5, unitPrice = "1.00" }, new { from = 7, to = (int?)null, unitPrice = "0.00" }, new { from = 8, to = 9, unitPrice = "1.00" } },
        });
        Assert.Equal(HttpStatusCode.OK, sv);
        Assert.False(validacao.GetProperty("valid").GetBoolean());
        var codigos = validacao.GetProperty("issues").EnumerateArray().Select(i => (i.GetProperty("code").GetString(), i.GetProperty("index").GetInt32())).ToList();
        Assert.Contains(("commercial.bands-must-start-at-one", 0), codigos);
        Assert.Contains(("commercial.bands-gap", 1), codigos);
        Assert.Contains(("commercial.only-last-band-unbounded", 1), codigos);
        Assert.Contains(("commercial.invalid-amount", 1), codigos);
        (sv, validacao) = await ChamarAsync(api, op.Token, HttpMethod.Post, "/platform/commercial/price-versions/validate", new { bands = FaixasSinteticas, previewQuantity = 6 });
        Assert.True(validacao.GetProperty("valid").GetBoolean());
        Assert.Equal("118.66", validacao.GetProperty("preview").GetProperty("tableReference").GetString()); // 4×21,13 + 2×17,07

        (s, t) = await ChamarAsync(api, op.Token, HttpMethod.Put, $"/platform/commercial/price-versions/{versao}", new { effectiveFrom = Hoje(), bands = new object[] { new { from = 2, to = (int?)null, unitPrice = "1.00" } }, revision = revisao });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "commercial.bands-must-start-at-one"), (s, Codigo(t)));

        // TC-2A-09/H15: vigência retroativa recusada na publicação; hoje aceita.
        (s, t) = await ChamarAsync(api, op.Token, HttpMethod.Put, $"/platform/commercial/price-versions/{versao}", new { effectiveFrom = Hoje().AddDays(-1), minimumQuantity = 3, bands = FaixasSinteticas, revision = revisao });
        Assert.Equal(HttpStatusCode.OK, s);
        revisao = t.GetProperty("versions")[0].GetProperty("revision").GetInt32();
        (s, t) = await ChamarAsync(api, op.Token, HttpMethod.Post, $"/platform/commercial/price-versions/{versao}/publish", new { confirm = true, reason = "nova-tabela-comercial" });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "commercial.retroactive-date"), (s, Codigo(t)));
        (s, t) = await ChamarAsync(api, op.Token, HttpMethod.Put, $"/platform/commercial/price-versions/{versao}", new { effectiveFrom = Hoje(), minimumQuantity = 3, bands = FaixasSinteticas, revision = revisao - 1 });
        Assert.Equal((HttpStatusCode.Conflict, "commercial.stale"), (s, Codigo(t)));
        (s, _) = await ChamarAsync(api, op.Token, HttpMethod.Put, $"/platform/commercial/price-versions/{versao}", new { effectiveFrom = Hoje(), minimumQuantity = 3, bands = FaixasSinteticas, revision = revisao });
        Assert.Equal(HttpStatusCode.OK, s);

        // TC-2A-66: confirmação e motivo do catálogo da operação.
        (s, t) = await ChamarAsync(api, op.Token, HttpMethod.Post, $"/platform/commercial/price-versions/{versao}/publish", new { confirm = true, reason = "um motivo em texto livre" });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "commercial.invalid-reason"), (s, Codigo(t)));
        (s, t) = await ChamarAsync(api, op.Token, HttpMethod.Post, $"/platform/commercial/price-versions/{versao}/publish", new { confirm = true, reason = "desistencia-do-cliente" });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "commercial.invalid-reason"), (s, Codigo(t)));
        (s, t) = await ChamarAsync(api, op.Token, HttpMethod.Post, $"/platform/commercial/price-versions/{versao}/publish", new { reason = "revisao-de-precos" });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "commercial.confirmation-required"), (s, Codigo(t)));
        (s, t) = await ChamarAsync(api, op.Token, HttpMethod.Post, $"/platform/commercial/price-versions/{versao}/publish", new { confirm = true, reason = "revisao-de-precos" });
        Assert.Equal(HttpStatusCode.OK, s);
        var publicada = t.GetProperty("versions")[0];
        Assert.Equal("Published", publicada.GetProperty("status").GetString());
        Assert.Equal(3, publicada.GetProperty("minimumQuantity").GetInt32());
        Assert.True(publicada.GetProperty("isCurrent").GetBoolean());

        // TC-2A-69: hash gravado = recalculado.
        var integridade = await api.LerAsync<JsonElement>(op.Token, $"/platform/commercial/price-versions/{versao}/integrity");
        Assert.True(integridade.GetProperty("matches").GetBoolean());

        // TC-2A-05/H14: publicada (usada ou não) não se edita nem se exclui pela aplicação.
        (s, t) = await ChamarAsync(api, op.Token, HttpMethod.Put, $"/platform/commercial/price-versions/{versao}", new { effectiveFrom = Hoje(), minimumQuantity = 1, bands = FaixasSinteticas, revision = publicada.GetProperty("revision").GetInt32() });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "commercial.version-immutable"), (s, Codigo(t)));
        (s, t) = await ChamarAsync(api, op.Token, HttpMethod.Delete, $"/platform/commercial/price-versions/{versao}");
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "commercial.version-immutable"), (s, Codigo(t)));

        // TC-2A-08: padrão exige versão publicada; arquivar a padrão é recusado; troca mantém uma só.
        var (sOutra, outra) = await ChamarAsync(api, op.Token, HttpMethod.Post, "/platform/commercial/price-tables", new { name = "SINTÉTICA outra " + Guid.NewGuid().ToString("N")[..8] });
        var outraId = outra.GetProperty("table").GetProperty("id").GetGuid();
        (s, t) = await ChamarAsync(api, op.Token, HttpMethod.Post, $"/platform/commercial/price-tables/{outraId}/default", new { confirm = true, reason = "mudanca-de-politica-comercial" });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "commercial.default-requires-published-version"), (s, Codigo(t)));
        (s, t) = await ChamarAsync(api, op.Token, HttpMethod.Post, $"/platform/commercial/price-tables/{tabela}/default", new { confirm = true, reason = "mudanca-de-politica-comercial" });
        Assert.Equal(HttpStatusCode.OK, s);
        Assert.True(t.GetProperty("table").GetProperty("isDefault").GetBoolean());
        (s, t) = await ChamarAsync(api, op.Token, HttpMethod.Post, $"/platform/commercial/price-tables/{tabela}/archive", new { confirm = true, reason = "tabela-descontinuada" });
        Assert.Equal((HttpStatusCode.Conflict, "commercial.default-conflict"), (s, Codigo(t)));
        Assert.Equal(1L, await ContarAsync("SELECT count(*) FROM identity.license_price_tables WHERE is_default"));
        _ = sOutra;

        // TC-2A-12/24 (parcial) e H21: auditoria na outbox do Identity, com o motivo, SEM preços.
        var eventos = await ContarAsync("SELECT count(*) FROM identity.audit_outbox WHERE operation = 'platform.commercial.price-version.publish' AND resource_id = @r AND reason = 'revisao-de-precos'", ("r", versao.ToString()));
        Assert.Equal(1L, eventos);
        Assert.Equal(0L, await ContarAsync("SELECT count(*) FROM identity.audit_outbox WHERE operation LIKE 'platform.commercial.%' AND (resource_id LIKE '%21.13%' OR coalesce(reason, '') LIKE '%21.13%' OR resource_id LIKE '%17.07%')"));
    }

    // ===================== B2 =====================

    [Fact]
    public async Task B2_contrato_preparatorio_condicoes_revisao_expressa_historico_e_nenhum_efeito_operacional()
    {
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await OperadorAsync(api, Role.PlatformAdministrator);
        var slug = await EmpresaAsync(api, admin.Token, limite: 3);
        var tenant = await TenantIdAsync(slug);
        var (tabela, versao) = await TabelaPublicadaAsync(api, admin.Token);
        var antes = await InstantaneoOperacionalAsync(tenant);
        var rota = $"/platform/companies/{slug}/commercial";

        // Sem contrato: leitura mostra nenhum, com a faixa de aviso e a ocupação agregada.
        var vazio = await api.LerAsync<JsonElement>(admin.Token, rota + "/contract");
        Assert.Equal(JsonValueKind.Null, vazio.GetProperty("commercial").GetProperty("contract").ValueKind);
        Assert.Contains("preparatório", vazio.GetProperty("commercial").GetProperty("notice").GetString());

        // TC-2A-28: quantidade acima da última faixa finita (40).
        var (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Post, rota + "/contract", new { versionId = versao, quantity = 41, plannedStartDate = ProximoMes(), confirm = true, reason = "nova-contratacao-em-preparacao" });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "commercial.quantity-above-table"), (s, Codigo(t)));

        // TC-2A-43: quantidade (7) diferente do limite operacional (3) — só registro preparatório.
        (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Post, rota + "/contract", new { versionId = versao, quantity = 7, plannedStartDate = ProximoMes(), confirm = true, reason = "nova-contratacao-em-preparacao" });
        Assert.Equal(HttpStatusCode.Created, s);
        var contrato = t.GetProperty("commercial").GetProperty("contract");
        Assert.Equal("Preparation", contrato.GetProperty("status").GetString());
        Assert.Equal("TableOnly", contrato.GetProperty("calculation").GetProperty("composition").GetProperty("variant").GetString());
        Assert.Equal("135.73", contrato.GetProperty("calculation").GetProperty("tableReference").GetString()); // 4×21,13 + 3×17,07
        var vagas = t.GetProperty("seatSummary");
        Assert.Equal(("Limited", 3, 1, 2, 0), (vagas.GetProperty("limitKind").GetString(), vagas.GetProperty("limit").GetInt32(), vagas.GetProperty("occupied").GetInt32(), vagas.GetProperty("available").GetInt32(), vagas.GetProperty("exceededBy").GetInt32()));
        Assert.Equal(new[] { "available", "exceededBy", "limit", "limitKind", "occupied" }, vagas.EnumerateObject().Select(p => p.Name).OrderBy(n => n, StringComparer.Ordinal));

        (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Post, rota + "/contract", new { versionId = versao, quantity = 2, plannedStartDate = ProximoMes(), confirm = true, reason = "nova-contratacao-em-preparacao" });
        Assert.Equal((HttpStatusCode.Conflict, "commercial.contract-exists"), (s, Codigo(t)));

        // TC-2A-19/62: condições alinhadas ao dia 1 de mês ainda não iniciado; sem sobreposição; encerramento programado; cancelamento só antes do início.
        (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Post, rota + "/conditions", new { kind = "PercentDiscount", value = "12.5000", validFrom = ProximoMes().AddDays(1), confirm = true, reason = "negociacao-comercial" });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "commercial.condition-alignment"), (s, Codigo(t)));
        (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Post, rota + "/conditions", new { kind = "PercentDiscount", value = "12.5000", validFrom = ProximoMes(0), confirm = true, reason = "negociacao-comercial" });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "commercial.condition-alignment"), (s, Codigo(t)));
        (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Post, rota + "/conditions", new { kind = "PercentDiscount", value = "12.5000", validFrom = ProximoMes(), confirm = true, reason = "negociacao-comercial" });
        Assert.Equal(HttpStatusCode.Created, s);
        var composicao = t.GetProperty("commercial").GetProperty("contract").GetProperty("calculation").GetProperty("composition");
        Assert.Equal(("PercentDiscount", "135.73", "118.76", "16.97"), (composicao.GetProperty("variant").GetString(), composicao.GetProperty("gross").GetString(), composicao.GetProperty("monthly").GetString(), composicao.GetProperty("discount").GetString()));
        var percentual = t.GetProperty("commercial").GetProperty("contract").GetProperty("conditions")[0].GetProperty("id").GetGuid();

        // TC-2A-55: a negociada não acumula com o desconto (sobreposição recusada); indeterminada bloqueia posterior.
        (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Post, rota + "/conditions", new { kind = "NegotiatedFee", value = "100.00", validFrom = ProximoMes(3), confirm = true, reason = "negociacao-comercial" });
        Assert.Equal((HttpStatusCode.Conflict, "commercial.condition-overlap"), (s, Codigo(t)));
        (s, _) = await ChamarAsync(api, admin.Token, HttpMethod.Post, $"{rota}/conditions/{percentual}/schedule-end", new { validUntil = ProximoMes(3), confirm = true, reason = "fim-da-negociacao" });
        Assert.Equal(HttpStatusCode.OK, s);

        // TC-2A-54: negociada ACIMA da tabela, a partir do mês 3: aviso, variação positiva, sem desconto.
        (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Post, rota + "/conditions", new { kind = "NegotiatedFee", value = "199.99", validFrom = ProximoMes(3), confirm = true, reason = "negociacao-comercial" });
        Assert.Equal(HttpStatusCode.Created, s);
        var negociada = t.GetProperty("commercial").GetProperty("contract").GetProperty("conditions").EnumerateArray().Single(c => c.GetProperty("kind").GetString() == "NegotiatedFee").GetProperty("id").GetGuid();

        // TC-2A-57/H05: desconto fixo maior que o bruto (135,73) é recusado; período livre depois de encerrar a negociada.
        (s, _) = await ChamarAsync(api, admin.Token, HttpMethod.Post, $"{rota}/conditions/{negociada}/schedule-end", new { validUntil = ProximoMes(5), confirm = true, reason = "revisao-comercial" });
        Assert.Equal(HttpStatusCode.OK, s);
        (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Post, rota + "/conditions", new { kind = "FixedDiscount", value = "135.74", validFrom = ProximoMes(5), confirm = true, reason = "negociacao-comercial" });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "commercial.review-required.fixed-discount"), (s, Codigo(t)));
        (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Post, rota + "/conditions", new { kind = "FixedDiscount", value = "100.00", validFrom = ProximoMes(5), confirm = true, reason = "negociacao-comercial" });
        Assert.Equal(HttpStatusCode.Created, s);
        var fixo = t.GetProperty("commercial").GetProperty("contract").GetProperty("conditions").EnumerateArray().Single(c => c.GetProperty("kind").GetString() == "FixedDiscount").GetProperty("id").GetGuid();

        // TC-2A-57: alteração que tornaria o fixo (100,00) maior que o bruto (4 licenças = 4×21,13 = 84,52) ⇒ revisão expressa.
        var revisao = t.GetProperty("commercial").GetProperty("contract").GetProperty("revision").GetInt32();
        (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Put, rota + "/contract", new { versionId = versao, quantity = 4, plannedStartDate = ProximoMes(), revision = revisao, negotiatedFeeReview = new { mode = "keep" }, confirm = true, reason = "revisao-de-quantidade" });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "commercial.review-required.fixed-discount"), (s, Codigo(t)));

        // TC-2A-56/H06: mudança de quantidade com negociada viva exige revisão expressa.
        (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Put, rota + "/contract", new { versionId = versao, quantity = 9, plannedStartDate = ProximoMes(), revision = revisao, confirm = true, reason = "revisao-de-quantidade" });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "commercial.review-required.negotiated-fee"), (s, Codigo(t)));
        (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Put, rota + "/contract", new { versionId = versao, quantity = 9, plannedStartDate = ProximoMes(), revision = revisao, negotiatedFeeReview = new { mode = "keep" }, confirm = true, reason = "revisao-de-quantidade" });
        Assert.Equal(HttpStatusCode.OK, s);
        Assert.Equal(9, t.GetProperty("commercial").GetProperty("contract").GetProperty("licensedQuantity").GetInt32());

        // Cancelar condição futura (antes do início) — R-C3.
        (s, _) = await ChamarAsync(api, admin.Token, HttpMethod.Post, $"{rota}/conditions/{fixo}/cancel", new { confirm = true, reason = "negociacao-cancelada" });
        Assert.Equal(HttpStatusCode.OK, s);

        // TC-2A-21: nova versão publicada NÃO muda contrato, composição nem histórico.
        var antesDaNova = await api.LerAsync<JsonElement>(admin.Token, rota + "/contract");
        var historicoAntes = await api.LerAsync<JsonElement>(admin.Token, rota + "/contract/history");
        var (_, d) = await ChamarAsync(api, admin.Token, HttpMethod.Post, $"/platform/commercial/price-tables/{tabela}/versions", new { copyFromVersionId = versao });
        var nova = d.GetProperty("versions")[0];
        await ChamarAsync(api, admin.Token, HttpMethod.Put, $"/platform/commercial/price-versions/{nova.GetProperty("id").GetGuid()}",
            new { effectiveFrom = Hoje().AddDays(1), bands = new object[] { new { from = 1, to = (int?)null, unitPrice = "1.00" } }, revision = nova.GetProperty("revision").GetInt32() });
        (s, _) = await ChamarAsync(api, admin.Token, HttpMethod.Post, $"/platform/commercial/price-versions/{nova.GetProperty("id").GetGuid()}/publish", new { confirm = true, reason = "revisao-de-precos" });
        Assert.Equal(HttpStatusCode.OK, s);
        var depoisDaNova = await api.LerAsync<JsonElement>(admin.Token, rota + "/contract");
        Assert.Equal(antesDaNova.GetProperty("commercial").GetProperty("contract").GetRawText(), depoisDaNova.GetProperty("commercial").GetProperty("contract").GetRawText());
        Assert.Equal(historicoAntes.GetRawText(), (await api.LerAsync<JsonElement>(admin.Token, rota + "/contract/history")).GetRawText());

        // TC-2A-22/64/79: histórico registrado × efetivo × futuras conhecidas.
        var hist = await api.LerAsync<JsonElement>(admin.Token, $"{rota}/contract/history?asOf={Hoje():yyyy-MM-dd}");
        var tipos = hist.GetProperty("recorded").EnumerateArray().Select(e => e.GetProperty("kind").GetString()).ToList();
        Assert.Equal("contract.prepared", tipos[0]);
        Assert.Contains("condition.cancelled", tipos);
        Assert.All(hist.GetProperty("recorded").EnumerateArray(), e => Assert.Equal("America/Sao_Paulo", e.GetProperty("commercialTimeZone").GetString()));
        Assert.Equal(new[] { 1, 2, 3, 4, 5, 6, 7, 8, 9 }.Take(tipos.Count), hist.GetProperty("recorded").EnumerateArray().Select(e => e.GetProperty("sequence").GetInt32()));
        var futuras = hist.GetProperty("futureKnownAtDate").EnumerateArray().Select(c => c.GetProperty("kind").GetString()).ToList();
        Assert.Contains("PercentDiscount", futuras);
        Assert.Contains("NegotiatedFee", futuras);
        Assert.DoesNotContain("FixedDiscount", futuras); // cancelada hoje: não é mais conhecida como futura
        var noMes3 = await api.LerAsync<JsonElement>(admin.Token, $"{rota}/contract/history?asOf={ProximoMes(3):yyyy-MM-dd}");
        Assert.Equal("NegotiatedFee", noMes3.GetProperty("effective").GetProperty("condition").GetProperty("kind").GetString());
        var comp = noMes3.GetProperty("effective").GetProperty("calculation").GetProperty("composition");
        Assert.Equal(("NegotiatedFee", "above"), (comp.GetProperty("variant").GetString(), comp.GetProperty("direction").GetString()));
        Assert.False(comp.TryGetProperty("discount", out _));

        // Descartar; um novo preparatório passa a ser possível.
        var atual = await api.LerAsync<JsonElement>(admin.Token, rota + "/contract");
        (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Post, rota + "/contract/discard", new { confirm = true, reason = "desistencia-do-cliente", revision = atual.GetProperty("commercial").GetProperty("contract").GetProperty("revision").GetInt32() });
        Assert.Equal(HttpStatusCode.OK, s);
        Assert.Equal(JsonValueKind.Null, t.GetProperty("commercial").GetProperty("contract").ValueKind);
        Assert.Equal("Discarded", t.GetProperty("commercial").GetProperty("previous")[0].GetProperty("status").GetString());

        // TC-2A-40/43: NADA operacional mudou (política, usuários, sessões, ajustes, situação e histórico de situação).
        Assert.Equal(antes, await InstantaneoOperacionalAsync(tenant));
    }

    [Fact]
    public async Task TC_2A_65_e_H16_seatSummary_ilimitado_e_legado_nunca_zero_e_tenant_tecnico_recusado()
    {
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var op = await OperadorAsync(api, Role.PlatformCommercial);
        var (_, versao) = await TabelaPublicadaAsync(api, op.Token);

        var legado = await banco.RegistrarTenantAsync("comlegado");
        var ilimitado = await banco.RegistrarTenantAsync("comilimitado");
        await using (var escopo = banco.NovoEscopo(PostgresFixture.Contexto(ilimitado)))
        {
            Assert.True(await escopo.ServiceProvider.GetRequiredService<TenantUserPolicyService>().EnsureAsync(ilimitado.TenantId, null, true));
        }

        var antesLegado = await InstantaneoOperacionalAsync(legado.TenantId.Value);
        var (s, t) = await ChamarAsync(api, op.Token, HttpMethod.Post, $"/platform/companies/{legado.Slug}/commercial/contract",
            new { versionId = versao, quantity = 12, plannedStartDate = ProximoMes(), confirm = true, reason = "preparacao-de-regularizacao-de-legado" });
        Assert.Equal(HttpStatusCode.Created, s);
        var v = t.GetProperty("seatSummary");
        Assert.Equal("LegacyUnlimited", v.GetProperty("limitKind").GetString());
        Assert.Equal(JsonValueKind.Null, v.GetProperty("limit").ValueKind);
        Assert.Equal(JsonValueKind.Null, v.GetProperty("available").ValueKind);
        Assert.Equal(antesLegado, await InstantaneoOperacionalAsync(legado.TenantId.Value)); // H16: o legado continua sem política

        var i = (await api.LerAsync<JsonElement>(op.Token, $"/platform/companies/{ilimitado.Slug}/commercial/contract")).GetProperty("seatSummary");
        Assert.Equal("Unlimited", i.GetProperty("limitKind").GetString());
        // TC-2A-17: o contrato preparado para o legado NUNCA aparece na consulta de outra empresa (o tenant vem do registro pelo identificador da rota).
        Assert.Equal(JsonValueKind.Null, (await api.LerAsync<JsonElement>(op.Token, $"/platform/companies/{ilimitado.Slug}/commercial/contract")).GetProperty("commercial").GetProperty("contract").ValueKind);
        Assert.Equal(legado.TenantId.Value, (await api.LerAsync<JsonElement>(op.Token, $"/platform/companies/{legado.Slug}/commercial/contract")).GetProperty("commercial").GetProperty("customerTenantId").GetGuid());
        Assert.Equal(JsonValueKind.Null, i.GetProperty("available").ValueKind);

        (s, t) = await ChamarAsync(api, op.Token, HttpMethod.Post, $"/platform/companies/{PlatformTenant.Slug}/commercial/contract",
            new { versionId = versao, quantity = 1, plannedStartDate = ProximoMes(), confirm = true, reason = "nova-contratacao-em-preparacao" });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "commercial.platform-tenant-not-licensable"), (s, Codigo(t)));
    }

    // ===================== B3 =====================

    [Fact]
    public async Task B3_simulacoes_nao_gravam_e_coincidem_com_contrato_e_historico()
    {
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await OperadorAsync(api, Role.PlatformAdministrator);
        var slug = await EmpresaAsync(api, admin.Token, limite: 5);
        var er = new object[]
        {
            new { from = 1, to = 5, unitPrice = "99.00" }, new { from = 6, to = 10, unitPrice = "89.00" }, new { from = 11, to = 20, unitPrice = "79.00" },
            new { from = 21, to = 30, unitPrice = "69.00" }, new { from = 31, to = 50, unitPrice = "59.00" },
        };
        var (tabela, versao) = await TabelaPublicadaAsync(api, admin.Token, er, minimo: 10);
        var (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Post, $"/platform/companies/{slug}/commercial/contract",
            new { versionId = versao, quantity = 25, plannedStartDate = ProximoMes(), confirm = true, reason = "nova-contratacao-em-preparacao" });
        Assert.Equal(HttpStatusCode.Created, s);
        await ChamarAsync(api, admin.Token, HttpMethod.Post, $"/platform/companies/{slug}/commercial/conditions", new { kind = "PercentDiscount", value = "7.3300", validFrom = ProximoMes(), confirm = true, reason = "negociacao-comercial" });

        var contagens = new[] { "license_price_tables", "license_price_table_versions", "license_price_bands", "license_contracts", "license_special_conditions", "license_contract_history" };
        async Task<string> TotaisAsync()
        {
            var partes = new List<long>();
            foreach (var tab in contagens)
            {
                partes.Add(await ContarAsync($"SELECT count(*) FROM identity.{tab}"));
            }

            partes.Add(await ContarAsync("SELECT count(*) FROM identity.audit_outbox WHERE operation LIKE 'platform.commercial.%' AND outcome <> 3"));
            return string.Join(",", partes);
        }

        var antes = await TotaisAsync();

        // TC-2A-71 (ER, rotulado) pela API: 25 → 35 em 15/01, mês de 31 dias.
        var (se, exp) = await ChamarAsync(api, admin.Token, HttpMethod.Post, "/platform/commercial/simulations/expansion",
            new { scenario = new { versionId = versao, quantity = 25 }, events = new[] { new { quantity = 35, availabilityDate = new DateOnly(2027, 1, 15) } } });
        Assert.Equal(HttpStatusCode.OK, se);
        var evento = exp.GetProperty("months")[0].GetProperty("events")[0];
        Assert.Equal(("2075.00", "2715.00", "640.00", 17, 31, "350.97"),
            (evento.GetProperty("previousMonthly").GetString(), evento.GetProperty("newMonthly").GetString(), evento.GetProperty("delta").GetString(), evento.GetProperty("remainingDays").GetInt32(), evento.GetProperty("periodDays").GetInt32(), evento.GetProperty("prorated").GetString()));
        Assert.Equal(64, exp.GetProperty("fingerprint").GetString()!.Length);

        // TC-2A-46: simulação da empresa = composição do contrato = instantâneo do histórico (mesmos insumos).
        var contrato = (await api.LerAsync<JsonElement>(admin.Token, $"/platform/companies/{slug}/commercial/contract")).GetProperty("commercial").GetProperty("contract");
        var (sq, cot) = await ChamarAsync(api, admin.Token, HttpMethod.Post, "/platform/commercial/simulations/quote", new { versionId = versao, quantity = 25, condition = new { kind = "PercentDiscount", value = "7.3300" } });
        Assert.Equal(HttpStatusCode.OK, sq);
        Assert.Equal(Canonico(contrato.GetProperty("calculation")), Canonico(cot.GetProperty("calculation")));
        var historico = await api.LerAsync<JsonElement>(admin.Token, $"/platform/companies/{slug}/commercial/contract/history");
        var ultimo = historico.GetProperty("recorded").EnumerateArray().Last();
        Assert.Equal(Canonico(contrato.GetProperty("calculation")), Canonico(ultimo.GetProperty("snapshot").GetProperty("calculation"))); // jsonb reordena as chaves: compara o conteúdo

        // Cotação pela tabela + data e mínimo contratual informativo (H24).
        (sq, cot) = await ChamarAsync(api, admin.Token, HttpMethod.Post, "/platform/commercial/simulations/quote", new { tableId = tabela, date = Hoje(), quantity = 3 });
        Assert.Equal(HttpStatusCode.OK, sq);
        Assert.Contains(cot.GetProperty("signals").EnumerateArray(), x => x.GetProperty("code").GetString() == "commercial.below-contract-minimum");

        // Ampliação da EMPRESA (cenário pelo contrato) e redução com ocupação informativa.
        (se, _) = await ChamarAsync(api, admin.Token, HttpMethod.Post, "/platform/commercial/simulations/expansion",
            new { scenario = new { companySlug = slug }, events = new[] { new { quantity = 30, availabilityDate = ProximoMes(2).AddDays(9) }, new { quantity = 33, availabilityDate = ProximoMes(2).AddDays(9) } } });
        Assert.Equal(HttpStatusCode.OK, se);
        var (sr, red) = await ChamarAsync(api, admin.Token, HttpMethod.Post, "/platform/commercial/simulations/reduction", new { scenario = new { companySlug = slug }, newQuantity = 20 });
        Assert.Equal(HttpStatusCode.OK, sr);
        Assert.Equal(ProximoMes(), DateOnly.Parse(red.GetProperty("effectiveFrom").GetString()!));

        // TC-2A-59/H09: reajuste só no dia 1 de mês futuro; individual e coletivo.
        var (_, d) = await ChamarAsync(api, admin.Token, HttpMethod.Post, $"/platform/commercial/price-tables/{tabela}/versions", new { copyFromVersionId = versao });
        var destino = d.GetProperty("versions")[0];
        await ChamarAsync(api, admin.Token, HttpMethod.Put, $"/platform/commercial/price-versions/{destino.GetProperty("id").GetGuid()}",
            new { effectiveFrom = ProximoMes(), minimumQuantity = 10, bands = er.Select((_, i) => (object)new { from = new[] { 1, 6, 11, 21, 31 }[i], to = new[] { 5, 10, 20, 30, 50 }[i], unitPrice = new[] { "104.00", "93.50", "83.00", "72.50", "62.00" }[i] }).ToArray(), revision = destino.GetProperty("revision").GetInt32() });
        await ChamarAsync(api, admin.Token, HttpMethod.Post, $"/platform/commercial/price-versions/{destino.GetProperty("id").GetGuid()}/publish", new { confirm = true, reason = "revisao-de-precos" });
        var destinoId = destino.GetProperty("id").GetGuid();
        var (sj, rj) = await ChamarAsync(api, admin.Token, HttpMethod.Post, "/platform/commercial/simulations/readjustment", new { scenario = new { companySlug = slug }, targetVersionId = destinoId, effectiveFrom = ProximoMes().AddDays(1) });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "commercial.readjustment-date"), (sj, Codigo(rj)));
        (sj, rj) = await ChamarAsync(api, admin.Token, HttpMethod.Post, "/platform/commercial/simulations/readjustment", new { scenario = new { companySlug = slug }, targetVersionId = destinoId, effectiveFrom = new DateOnly(Hoje().Year, Hoje().Month, 1) });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "commercial.readjustment-date"), (sj, Codigo(rj)));
        (sj, rj) = await ChamarAsync(api, admin.Token, HttpMethod.Post, "/platform/commercial/simulations/readjustment", new { scenario = new { companySlug = slug }, targetVersionId = destinoId, effectiveFrom = ProximoMes() });
        Assert.Equal(HttpStatusCode.OK, sj);
        var item = Assert.Single(rj.GetProperty("items").EnumerateArray());
        Assert.Equal("PercentDiscount", item.GetProperty("conditionKind").GetString());
        (sj, rj) = await ChamarAsync(api, admin.Token, HttpMethod.Post, "/platform/commercial/simulations/readjustment", new { sourceVersionId = versao, targetVersionId = destinoId, effectiveFrom = ProximoMes(2) });
        Assert.Equal(HttpStatusCode.OK, sj);
        Assert.Equal("collective", rj.GetProperty("mode").GetString());
        Assert.Contains(rj.GetProperty("items").EnumerateArray(), x => x.GetProperty("companySlug").GetString() == slug);

        // TC-2A-60: as simulações não gravaram nada (as publicações do destino, feitas acima por rota de escrita, são descontadas).
        var depois = await TotaisAsync();
        Assert.NotEqual(antes, depois); // a nova versão do destino foi gravada pela rota de escrita
        var antesSim = await TotaisAsync();
        foreach (var corpo in new object[] { new { versionId = versao, quantity = 7 }, new { tableId = tabela, quantity = 50 } })
        {
            await ChamarAsync(api, admin.Token, HttpMethod.Post, "/platform/commercial/simulations/quote", corpo);
        }

        await ChamarAsync(api, admin.Token, HttpMethod.Post, "/platform/commercial/simulations/reduction", new { scenario = new { companySlug = slug }, newQuantity = 3, hypotheticalNegotiatedFee = "10.00" });
        await ChamarAsync(api, admin.Token, HttpMethod.Post, "/platform/commercial/simulations/readjustment", new { sourceVersionId = versao, targetVersionId = destinoId, effectiveFrom = ProximoMes(3) });
        Assert.Equal(antesSim, await TotaisAsync());
    }

    // ===================== Autorização (H17, H22) =====================

    [Fact]
    public async Task TC_2A_11_18_68_74_permissoes_por_papel_restricao_individual_e_separacao()
    {
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await OperadorAsync(api, Role.PlatformAdministrator);
        var consulta = await OperadorAsync(api, Role.PlatformViewer);
        var comercial = await OperadorAsync(api, Role.PlatformCommercial);
        var slug = await EmpresaAsync(api, admin.Token);
        var (tabela, versao) = await TabelaPublicadaAsync(api, comercial.Token);

        // Visualizador: só consulta comercial.
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(consulta.Token, HttpMethod.Get, "/platform/commercial/price-tables"));
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(consulta.Token, HttpMethod.Get, $"/platform/companies/{slug}/commercial/contract"));
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(consulta.Token, HttpMethod.Post, "/platform/commercial/simulations/quote", new { versionId = versao, quantity = 3 }));
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(consulta.Token, HttpMethod.Post, "/platform/commercial/price-tables", new { name = "SINTÉTICA proibida" }));
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(consulta.Token, HttpMethod.Post, $"/platform/companies/{slug}/commercial/contract", new { versionId = versao, quantity = 1, plannedStartDate = ProximoMes(), confirm = true, reason = "nova-contratacao-em-preparacao" }));
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(consulta.Token, HttpMethod.Get, "/platform/commercial/audit"));

        // Comercial: gestão e auditoria comercial, mas NÃO a auditoria administrativa nem operadores.
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(comercial.Token, HttpMethod.Get, "/platform/commercial/audit"));
        var auditoria = await api.LerAsync<JsonElement>(comercial.Token, "/platform/commercial/audit?pageSize=200");
        Assert.All(auditoria.GetProperty("items").EnumerateArray(), e => Assert.StartsWith("platform.commercial.", e.GetProperty("operation").GetString()));
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(comercial.Token, HttpMethod.Get, "/platform/audit"));
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(comercial.Token, HttpMethod.Get, "/platform/operators"));

        // Restrição individual (modelo híbrido) prevalece: o administrador restringe a gestão de tabelas do comercial.
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(admin.Token, HttpMethod.Put, $"/platform/operators/{comercial.Id}/permissions", new { permission = "PlatformPriceTableManage", effect = "Deny" }));
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(comercial.Token, HttpMethod.Post, $"/platform/commercial/price-tables/{tabela}/versions", new { }));
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(comercial.Token, HttpMethod.Get, $"/platform/commercial/price-tables/{tabela}"));

        // TC-2A-74: operador só com a consulta comercial não alcança empresas, operadores, auditoria administrativa nem rotas de empresa.
        foreach (var p in new[] { "PlatformTenantRead", "PlatformOverviewRead" })
        {
            Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(admin.Token, HttpMethod.Put, $"/platform/operators/{consulta.Id}/permissions", new { permission = p, effect = "Deny" }));
        }

        foreach (var rota in new[] { "/platform/companies", $"/platform/companies/{slug}", "/platform/overview", "/platform/operators", "/platform/audit" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(consulta.Token, HttpMethod.Get, rota));
        }

        foreach (var rota in new[] { "/users", "/conversations", "/queues", "/organizations" })
        {
            Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(consulta.Token, HttpMethod.Get, rota));
        }

        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(consulta.Token, HttpMethod.Get, $"/platform/companies/{slug}/commercial/contract"));
    }

    [Fact]
    public async Task TC_2A_42_45_53_sessao_de_empresa_nao_alcanca_nenhuma_rota_comercial_e_nomes_sem_limite()
    {
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await OperadorAsync(api, Role.PlatformAdministrator);
        var slug = await EmpresaAsync(api, admin.Token);
        var empresa = await banco.RegistrarTenantAsync("comsessao");
        var usuario = await banco.CriarAdministradorDoTenantAsync(empresa);
        var token = await api.LoginAsync(usuario);

        var rotas = api.Services.GetRequiredService<EndpointDataSource>().Endpoints.OfType<RouteEndpoint>()
            .Where(e => (e.RoutePattern.RawText ?? string.Empty).Contains("/commercial", StringComparison.Ordinal)).ToList();
        Assert.True(rotas.Count >= 20, $"rotas comerciais encontradas: {rotas.Count}");
        foreach (var rota in rotas)
        {
            var caminho = (rota.RoutePattern.RawText ?? string.Empty).Replace("{slug}", slug).Replace("{tableId:guid}", Guid.NewGuid().ToString()).Replace("{versionId:guid}", Guid.NewGuid().ToString()).Replace("{conditionId:guid}", Guid.NewGuid().ToString());
            foreach (var metodo in rota.Metadata.GetMetadata<Microsoft.AspNetCore.Routing.HttpMethodMetadata>()!.HttpMethods)
            {
                var status = await api.StatusAsync(token, new HttpMethod(metodo), caminho, metodo == "GET" ? null : new { });
                Assert.True(status == HttpStatusCode.Forbidden, $"{metodo} {caminho} respondeu {(int)status} para sessão de empresa");
            }

            Assert.DoesNotMatch("limit|registration|user-?polic|tenant-?polic|max-?users|habilita", rota.RoutePattern.RawText ?? string.Empty);
        }

        Assert.DoesNotContain(Enum.GetNames<Permission>(), n => System.Text.RegularExpressions.Regex.IsMatch(n, "Limit|Registration|UserPolicy", System.Text.RegularExpressions.RegexOptions.IgnoreCase));
    }

    [Fact]
    public async Task TC_2A_75_H22_transicao_relatorio_previo_e_aprovacao_expressa_so_da_relacao()
    {
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var aprovado = await OperadorAsync(api, Role.PlatformCommercial);
        var naoAprovado = await OperadorAsync(api, Role.PlatformAdministrator);
        var novo = await OperadorAsync(api, Role.PlatformViewer);

        // "Existentes" no momento da migration = estes dois (o filtro só existe porque o banco de teste é compartilhado).
        await using (var c = new NpgsqlConnection(banco.ConnectionString))
        {
            await c.OpenAsync();
            await using var comando = new NpgsqlCommand(CommercialAccessTransitionSql.Build(new[] { aprovado.Id, naoAprovado.Id }), c);
            Assert.Equal(10, await comando.ExecuteNonQueryAsync());
            await using var repetido = new NpgsqlCommand(CommercialAccessTransitionSql.Build(new[] { aprovado.Id, naoAprovado.Id }), c);
            Assert.Equal(0, await repetido.ExecuteNonQueryAsync()); // idempotente
            await using var marca = new NpgsqlCommand(CommercialAccessTransitionSql.MarkPending(new[] { aprovado.Id, naoAprovado.Id }), c); // o que a Licensing04 grava (R2, Prompt 09)
            Assert.Equal(10, await marca.ExecuteNonQueryAsync());
            await using var marcaRepetida = new NpgsqlCommand(CommercialAccessTransitionSql.MarkPending(new[] { aprovado.Id, naoAprovado.Id }), c);
            Assert.Equal(0, await marcaRepetida.ExecuteNonQueryAsync()); // idempotente
        }

        // Os existentes perdem o acesso comercial (novos login: as permissões vêm do estado persistido); o operador NOVO tem pelo papel; o resto da plataforma continua igual.
        var tokenAprovado = await LoginAsync(api, aprovado.Email);
        var tokenNaoAprovado = await LoginAsync(api, naoAprovado.Email);
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(tokenAprovado, HttpMethod.Get, "/platform/commercial/price-tables"));
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(tokenNaoAprovado, HttpMethod.Get, "/platform/commercial/price-tables"));
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(tokenNaoAprovado, HttpMethod.Get, "/platform/operators"));
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(tokenAprovado, HttpMethod.Get, "/platform/companies"));
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(novo.Token, HttpMethod.Get, "/platform/commercial/price-tables"));

        // Relatório prévio (só leitura) e aprovação sem confirmação (nada muda).
        var saida = new StringWriter();
        Assert.Equal(0, await CommercialAccessCommand.ExecuteAsync(api.Services, new[] { "report" }, saida));
        Assert.Contains(aprovado.Email, saida.ToString());
        Assert.Contains("restritas pela transição: [PlatformCommercialRead", saida.ToString());
        saida = new StringWriter();
        Assert.Equal(0, await CommercialAccessCommand.ExecuteAsync(api.Services, new[] { "approve", "--operator", aprovado.Email }, saida));
        Assert.Contains("SIMULAÇÃO", saida.ToString());
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(await LoginAsync(api, aprovado.Email), HttpMethod.Get, "/platform/commercial/price-tables"));

        // E-mail desconhecido: nada aplicado.
        Assert.Equal(2, await CommercialAccessCommand.ExecuteAsync(api.Services, new[] { "approve", "--operator", aprovado.Email, "--operator", "ninguem@plataforma.local", "--confirm" }, new StringWriter()));
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(await LoginAsync(api, aprovado.Email), HttpMethod.Get, "/platform/commercial/price-tables"));

        // Uma restrição MANUAL (com autor) não é removida pela aprovação.
        await using (var c = new NpgsqlConnection(banco.ConnectionString))
        {
            await c.OpenAsync();
            await using var comando = new NpgsqlCommand("UPDATE identity.user_permission_overrides SET created_by_user_id = @a WHERE user_id = @u AND permission = 'PlatformCommercialAuditRead'", c);
            comando.Parameters.AddWithValue("a", naoAprovado.Id);
            comando.Parameters.AddWithValue("u", aprovado.Id);
            Assert.Equal(1, await comando.ExecuteNonQueryAsync());
        }

        saida = new StringWriter();
        Assert.Equal(0, await CommercialAccessCommand.ExecuteAsync(api.Services, new[] { "approve", "--operator", aprovado.Email, "--confirm" }, saida));
        Assert.Contains("APROVAÇÃO APLICADA: 4 restrição", saida.ToString());

        var tokenDepois = await LoginAsync(api, aprovado.Email);
        Assert.Equal(HttpStatusCode.OK, await api.StatusAsync(tokenDepois, HttpMethod.Get, "/platform/commercial/price-tables"));
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(tokenDepois, HttpMethod.Get, "/platform/commercial/audit")); // a restrição manual continua
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(await LoginAsync(api, naoAprovado.Email), HttpMethod.Get, "/platform/commercial/price-tables")); // fora da relação
        Assert.Equal(1L, await ContarAsync("SELECT count(*) FROM identity.audit_outbox WHERE operation = 'platform.commercial.access.approve' AND resource_id = @r", ("r", aprovado.Id.ToString())));
        Assert.Equal(0L, await ContarAsync("SELECT count(*) FROM identity.audit_outbox WHERE operation = 'platform.commercial.access.approve' AND resource_id = @r", ("r", naoAprovado.Id.ToString())));
    }

    // ===================== Autoridade sob concorrência (H21) =====================

    private async Task<(NpgsqlConnection Conexao, NpgsqlTransaction Transacao)> TravaDaPlataformaAsync(bool compartilhada)
    {
        var plataforma = await PlataformaAsync();
        var c = new NpgsqlConnection(banco.ConnectionString);
        await c.OpenAsync();
        var tx = await c.BeginTransactionAsync();
        await using var comando = new NpgsqlCommand(compartilhada ? "SELECT pg_advisory_xact_lock_shared(hashtextextended(@k, 0))" : "SELECT pg_advisory_xact_lock(hashtextextended(@k, 0))", c, tx);
        comando.Parameters.AddWithValue("k", UserAdmissionLock.KeyFor(plataforma.TenantId));
        await comando.ExecuteNonQueryAsync();
        return (c, tx);
    }

    /// <summary>
    /// VC-2A-03: em vez de uma espera fixa, PROVA pelo catálogo do PostgreSQL (<c>pg_locks</c>) que existe um pedido NÃO concedido da trava de autoridade da plataforma — ou seja, que a requisição chegou à trava e está
    /// bloqueada nela — e que ela não terminou. Falha se a requisição terminar antes (não esperou a trava) ou se o pedido não aparecer no prazo.
    /// </summary>
    private async Task EsperarNaTravaDaPlataformaAsync(Task requisicao, string mensagem)
    {
        var plataforma = await PlataformaAsync();
        await using var c = new NpgsqlConnection(banco.ConnectionString);
        await c.OpenAsync();
        var limite = DateTime.UtcNow.AddSeconds(30);
        while (true)
        {
            Assert.False(requisicao.IsCompleted, mensagem);
            await using var consulta = new NpgsqlCommand("""
                SELECT count(*) FROM pg_locks l, LATERAL (SELECT hashtextextended(@k, 0) AS h) chave
                WHERE l.locktype = 'advisory' AND NOT l.granted AND l.objsubid = 1
                  AND l.classid::text::bigint = ((chave.h >> 32) & 4294967295) AND l.objid::text::bigint = (chave.h & 4294967295)
                """, c);
            consulta.Parameters.AddWithValue("k", UserAdmissionLock.KeyFor(plataforma.TenantId));
            if (Convert.ToInt64(await consulta.ExecuteScalarAsync()) > 0)
            {
                Assert.False(requisicao.IsCompleted, mensagem);
                return;
            }

            Assert.True(DateTime.UtcNow < limite, $"{mensagem}: nenhum pedido bloqueado na trava da plataforma apareceu em 30 s");
            await Task.Delay(25);
        }
    }

    [Fact]
    public async Task TC_2A_51_73_revogacao_confirmada_durante_a_espera_recusa_a_operacao_comercial_sob_a_trava()
    {
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var op = await OperadorAsync(api, Role.PlatformCommercial);
        var outro = await OperadorAsync(api, Role.PlatformCommercial);
        var nome = "SINTÉTICA corrida " + Guid.NewGuid().ToString("N")[..8];

        // Ramo 1: uma mudança de autoridade (trava EXCLUSIVA) está em curso; a operação comercial passa pela borda e espera; a revogação confirma; a releitura sob a trava recusa.
        var (c, tx) = await TravaDaPlataformaAsync(compartilhada: false);
        await using (c)
        {
            var operacao = api.StatusAsync(op.Token, HttpMethod.Post, "/platform/commercial/price-tables", new { name = nome });
            await EsperarNaTravaDaPlataformaAsync(operacao, "a operação comercial deveria esperar a mudança de autoridade");
            await using (var revoga = new NpgsqlCommand("INSERT INTO identity.user_permission_overrides (tenant_id, id, user_id, organization_id, permission, effect, created_at, created_by_user_id) SELECT tenant_id, gen_random_uuid(), id, NULL, 'PlatformPriceTableManage', 'Deny', now(), id FROM identity.users WHERE id = @u", c, tx))
            {
                revoga.Parameters.AddWithValue("u", op.Id);
                Assert.Equal(1, await revoga.ExecuteNonQueryAsync());
            }

            await tx.CommitAsync();
            Assert.Equal(HttpStatusCode.Forbidden, await operacao);
        }

        Assert.Equal(0L, await ContarAsync("SELECT count(*) FROM identity.license_price_tables WHERE name = @n", ("n", nome)));

        // TC-2A-73: a SESSÃO revogada (ou o operador desativado) durante a espera também é recusada sob a trava.
        (c, tx) = await TravaDaPlataformaAsync(compartilhada: false);
        await using (c)
        {
            var operacao = api.StatusAsync(outro.Token, HttpMethod.Post, "/platform/commercial/price-tables", new { name = nome });
            await EsperarNaTravaDaPlataformaAsync(operacao, "a operação comercial do operador cuja sessão será revogada deveria esperar");
            await using (var revoga = new NpgsqlCommand("UPDATE identity.sessions SET revoked_at = now() WHERE user_id = @u AND revoked_at IS NULL", c, tx))
            {
                revoga.Parameters.AddWithValue("u", outro.Id);
                Assert.True(await revoga.ExecuteNonQueryAsync() >= 1);
            }

            await tx.CommitAsync();
            Assert.Equal(HttpStatusCode.Forbidden, await operacao);
        }

        Assert.Equal(0L, await ContarAsync("SELECT count(*) FROM identity.license_price_tables WHERE name = @n", ("n", nome)));
        // VC-2A-03: as duas recusas sob a trava são auditadas como Denied (na trilha do Audit, depois de liberada a trava); nenhuma escrita comercial foi para a outbox.
        foreach (var recusado in new[] { op.Id, outro.Id })
        {
            Assert.Equal(1L, await ContarAsync("SELECT count(*) FROM audit.audit_events WHERE operation = 'platform.commercial.price-table.create' AND outcome = 2 AND actor_user_id = @u", ("u", recusado)));
            Assert.Equal(0L, await ContarAsync("SELECT count(*) FROM identity.audit_outbox WHERE operation = 'platform.commercial.price-table.create' AND actor_user_id = @u", ("u", recusado)));
        }
    }

    [Fact]
    public async Task TC_2A_51_72_44_operacao_comercial_em_curso_segura_a_revogacao_nao_bloqueia_outra_comercial_nem_a_admissao_do_cliente()
    {
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await OperadorAsync(api, Role.PlatformAdministrator);
        var comercial = await OperadorAsync(api, Role.PlatformCommercial);
        var slug = await EmpresaAsync(api, admin.Token);
        var (_, versao) = await TabelaPublicadaAsync(api, comercial.Token);

        // Uma operação comercial em curso (trava COMPARTILHADA): outra comercial não espera; a mudança de autoridade (exclusiva) espera.
        var (c, tx) = await TravaDaPlataformaAsync(compartilhada: true);
        await using (c)
        {
            var paralela = await api.StatusAsync(comercial.Token, HttpMethod.Post, "/platform/commercial/price-tables", new { name = "SINTÉTICA paralela " + Guid.NewGuid().ToString("N")[..8] });
            Assert.Equal(HttpStatusCode.Created, paralela);

            var revogacao = api.StatusAsync(admin.Token, HttpMethod.Put, $"/platform/operators/{comercial.Id}/permissions", new { permission = "PlatformContractManage", effect = "Deny" });
            await EsperarNaTravaDaPlataformaAsync(revogacao, "a mudança de autoridade deveria esperar a operação comercial em curso");
            await tx.CommitAsync();
            Assert.Equal(HttpStatusCode.OK, await revogacao);
        }

        // Depois do commit da revogação, a releitura recusa.
        Assert.Equal(HttpStatusCode.Forbidden, await api.StatusAsync(comercial.Token, HttpMethod.Post, $"/platform/companies/{slug}/commercial/contract",
            new { versionId = versao, quantity = 2, plannedStartDate = ProximoMes(), confirm = true, reason = "nova-contratacao-em-preparacao" }));

        // TC-2A-44: a trava de ADMISSÃO do cliente, detida por outra transação, não bloqueia a operação comercial sobre ele.
        var tenant = await TenantIdAsync(slug);
        await using var cliente = new NpgsqlConnection(banco.ConnectionString);
        await cliente.OpenAsync();
        await using var txCliente = await cliente.BeginTransactionAsync();
        await using (var trava = new NpgsqlCommand("SELECT pg_advisory_xact_lock(hashtextextended(@k, 0))", cliente, txCliente))
        {
            trava.Parameters.AddWithValue("k", UserAdmissionLock.KeyFor(new TenantId(tenant)));
            await trava.ExecuteNonQueryAsync();
        }

        var preparo = api.StatusAsync(admin.Token, HttpMethod.Post, $"/platform/companies/{slug}/commercial/contract",
            new { versionId = versao, quantity = 2, plannedStartDate = ProximoMes(), confirm = true, reason = "nova-contratacao-em-preparacao" });
        var concluiu = await Task.WhenAny(preparo, Task.Delay(TimeSpan.FromSeconds(15))) == preparo;
        await txCliente.RollbackAsync();
        Assert.True(concluiu, "a operação comercial não pode depender da trava de admissão do cliente");
        Assert.Equal(HttpStatusCode.Created, await preparo);
    }

    [Fact]
    public async Task TC_2A_20_duas_condicoes_sobrepostas_concorrentes_pela_aplicacao_so_uma_entra()
    {
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await OperadorAsync(api, Role.PlatformAdministrator);
        var slug = await EmpresaAsync(api, admin.Token);
        var (_, versao) = await TabelaPublicadaAsync(api, admin.Token);
        await ChamarAsync(api, admin.Token, HttpMethod.Post, $"/platform/companies/{slug}/commercial/contract", new { versionId = versao, quantity = 6, plannedStartDate = ProximoMes(), confirm = true, reason = "nova-contratacao-em-preparacao" });

        var tarefas = Enumerable.Range(0, 6).Select(i => api.StatusAsync(admin.Token, HttpMethod.Post, $"/platform/companies/{slug}/commercial/conditions",
            new { kind = i % 2 == 0 ? "PercentDiscount" : "NegotiatedFee", value = i % 2 == 0 ? "5.0000" : "80.00", validFrom = ProximoMes(1 + (i % 3)), confirm = true, reason = "negociacao-comercial" })).ToList();
        var resultados = await Task.WhenAll(tarefas);
        Assert.Equal(1, resultados.Count(r => r == HttpStatusCode.Created));
        Assert.All(resultados.Where(r => r != HttpStatusCode.Created), r => Assert.Equal(HttpStatusCode.Conflict, r));
        var tenant = await TenantIdAsync(slug);
        Assert.Equal(1L, await ContarAsync("SELECT count(*) FROM identity.license_special_conditions WHERE tenant_id = @t AND status = 1", ("t", tenant)));
    }

    [Fact]
    public async Task TC_2A_10_publicacoes_concorrentes_da_mesma_tabela_so_uma_vence_e_TC_2A_38_moeda_divergente()
    {
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var op = await OperadorAsync(api, Role.PlatformCommercial);
        var (s, t) = await ChamarAsync(api, op.Token, HttpMethod.Post, "/platform/commercial/price-tables", new { name = "SINTÉTICA concorrente " + Guid.NewGuid().ToString("N")[..8] });
        var tabela = t.GetProperty("table").GetProperty("id").GetGuid();
        var versoes = new List<Guid>();
        for (var i = 0; i < 2; i++)
        {
            (s, t) = await ChamarAsync(api, op.Token, HttpMethod.Post, $"/platform/commercial/price-tables/{tabela}/versions", new { });
            var v = t.GetProperty("versions")[0];
            (s, _) = await ChamarAsync(api, op.Token, HttpMethod.Put, $"/platform/commercial/price-versions/{v.GetProperty("id").GetGuid()}", new { effectiveFrom = Hoje().AddDays(10), bands = FaixasSinteticas, revision = v.GetProperty("revision").GetInt32() });
            Assert.Equal(HttpStatusCode.OK, s);
            versoes.Add(v.GetProperty("id").GetGuid());
        }

        var publicacoes = await Task.WhenAll(versoes.Select(v => api.StatusAsync(op.Token, HttpMethod.Post, $"/platform/commercial/price-versions/{v}/publish", new { confirm = true, reason = "nova-tabela-comercial" })));
        Assert.Equal(1, publicacoes.Count(x => x == HttpStatusCode.OK));
        Assert.Equal(1L, await ContarAsync("SELECT count(*) FROM identity.license_price_table_versions WHERE table_id = @t AND status = 2", ("t", tabela)));

        // TC-2A-38: uma versão de OUTRA moeda (só alcançável por SQL direto) não serve a um contrato em BRL.
        var admin = await OperadorAsync(api, Role.PlatformAdministrator);
        var slug = await EmpresaAsync(api, admin.Token);
        var (_, versaoBrl) = await TabelaPublicadaAsync(api, admin.Token);
        await ChamarAsync(api, admin.Token, HttpMethod.Post, $"/platform/companies/{slug}/commercial/contract", new { versionId = versaoBrl, quantity = 2, plannedStartDate = ProximoMes(), confirm = true, reason = "nova-contratacao-em-preparacao" });
        var versaoUsd = Guid.NewGuid();
        await using (var c = new NpgsqlConnection(banco.ConnectionString))
        {
            await c.OpenAsync();
            var tabelaUsd = Guid.NewGuid();
            await using var comando = new NpgsqlCommand("""
                INSERT INTO identity.license_price_tables (id, name, currency_code, is_default, status, created_at, updated_at, revision) VALUES (@t, @n, 'USD', false, 1, now(), now(), 1);
                INSERT INTO identity.license_price_table_versions (id, table_id, version_number, status, effective_from, minimum_quantity, created_at, updated_at, revision) VALUES (@v, @t, 1, 1, current_date, 1, now(), now(), 1);
                INSERT INTO identity.license_price_bands (version_id, ordinal, from_quantity, to_quantity, unit_price) VALUES (@v, 0, 1, NULL, 3.00);
                UPDATE identity.license_price_table_versions SET status = 2, composition_hash = repeat('e', 64), published_at = now() WHERE id = @v;
                """, c);
            comando.Parameters.AddWithValue("t", tabelaUsd);
            comando.Parameters.AddWithValue("v", versaoUsd);
            comando.Parameters.AddWithValue("n", "SINTÉTICA usd " + Guid.NewGuid().ToString("N")[..8]);
            await comando.ExecuteNonQueryAsync();
        }

        var atual = (await api.LerAsync<JsonElement>(admin.Token, $"/platform/companies/{slug}/commercial/contract")).GetProperty("commercial").GetProperty("contract");
        (s, t) = await ChamarAsync(api, admin.Token, HttpMethod.Put, $"/platform/companies/{slug}/commercial/contract",
            new { versionId = versaoUsd, quantity = 2, plannedStartDate = ProximoMes(), revision = atual.GetProperty("revision").GetInt32(), confirm = true, reason = "troca-de-versao-da-tabela" });
        Assert.Equal((HttpStatusCode.UnprocessableEntity, "commercial.currency-mismatch"), (s, Codigo(t)));
    }

    [Fact]
    public async Task TC_2A_61_data_comercial_na_virada_utc_e_fuso_gravado_no_historico()
    {
        // 02:30 UTC = 23:30 do dia anterior em São Paulo: "hoje comercial" é o dia anterior.
        var relogio = new RelogioManual();
        relogio.Avancar(new DateTimeOffset(2027, 3, 1, 2, 30, 0, TimeSpan.Zero) - relogio.GetUtcNow());
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false), relogio);
        var op = await OperadorAsync(api, Role.PlatformCommercial);
        var (_, t) = await ChamarAsync(api, op.Token, HttpMethod.Post, "/platform/commercial/price-tables", new { name = "SINTÉTICA fuso " + Guid.NewGuid().ToString("N")[..8] });
        Assert.Equal(new DateOnly(2027, 2, 28), DateOnly.Parse(t.GetProperty("commercialToday").GetString()!));
        Assert.Equal("America/Sao_Paulo", t.GetProperty("commercialTimeZone").GetString());

        // Vigência em 28/02 (hoje comercial) é aceita; 27/02 é retroativa.
        var tabela = t.GetProperty("table").GetProperty("id").GetGuid();
        var (_, d) = await ChamarAsync(api, op.Token, HttpMethod.Post, $"/platform/commercial/price-tables/{tabela}/versions", new { });
        var v = d.GetProperty("versions")[0];
        Assert.Equal(new DateOnly(2027, 3, 1), DateOnly.Parse(v.GetProperty("effectiveFrom").GetString()!)); // dia 1 do mês seguinte ao "hoje" comercial
        var (s, _) = await ChamarAsync(api, op.Token, HttpMethod.Put, $"/platform/commercial/price-versions/{v.GetProperty("id").GetGuid()}", new { effectiveFrom = new DateOnly(2027, 2, 28), bands = FaixasSinteticas, revision = v.GetProperty("revision").GetInt32() });
        Assert.Equal(HttpStatusCode.OK, s);
        (s, _) = await ChamarAsync(api, op.Token, HttpMethod.Post, $"/platform/commercial/price-versions/{v.GetProperty("id").GetGuid()}/publish", new { confirm = true, reason = "nova-tabela-comercial" });
        Assert.Equal(HttpStatusCode.OK, s);

        // O histórico grava a data comercial JÁ RESOLVIDA e o fuso usado; mudar a configuração depois não altera o que foi gravado (H08, H23).
        var admin = await OperadorAsync(api, Role.PlatformAdministrator);
        var slug = await EmpresaAsync(api, admin.Token);
        (s, _) = await ChamarAsync(api, admin.Token, HttpMethod.Post, $"/platform/companies/{slug}/commercial/contract",
            new { versionId = v.GetProperty("id").GetGuid(), quantity = 2, plannedStartDate = new DateOnly(2027, 4, 1), confirm = true, reason = "nova-contratacao-em-preparacao" });
        Assert.Equal(HttpStatusCode.Created, s);

        var configuracaoUtc = ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false);
        configuracaoUtc["Licensing:CommercialTimeZone"] = "UTC";
        await using var apiUtc = await ApiServer.StartAsync("Development", configuracaoUtc, relogio);
        var adminUtc = await OperadorAsync(apiUtc, Role.PlatformAdministrator);
        var hist = await apiUtc.LerAsync<JsonElement>(adminUtc.Token, $"/platform/companies/{slug}/commercial/contract/history");
        var entrada = hist.GetProperty("recorded")[0];
        Assert.Equal("2027-02-28", entrada.GetProperty("recordedOn").GetString());
        Assert.Equal("America/Sao_Paulo", entrada.GetProperty("commercialTimeZone").GetString());
        Assert.Equal("2027-03-01", (await apiUtc.LerAsync<JsonElement>(adminUtc.Token, $"/platform/companies/{slug}/commercial/contract")).GetProperty("commercial").GetProperty("commercialToday").GetString());
    }

    /// <summary>
    /// TC-2A-12/24 (H21): falha injetada AO GUARDAR a auditoria na outbox, depois da escrita comercial e do histórico: nada fica gravado (mesma transação). A falha é um gatilho TEMPORÁRIO no banco de TESTE que recusa só as
    /// entradas de auditoria deste teste (pelo ator), removido no fim.
    /// </summary>
    [Fact]
    public async Task TC_2A_12_e_24_falha_na_outbox_desfaz_escrita_comercial_e_historico()
    {
        await using var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await OperadorAsync(api, Role.PlatformAdministrator);
        var slug = await EmpresaAsync(api, admin.Token);
        var (_, versao) = await TabelaPublicadaAsync(api, admin.Token);
        var vitima = await OperadorAsync(api, Role.PlatformAdministrator);
        var sufixo = Guid.NewGuid().ToString("N")[..12];

        async Task ExecutarAsync(string sql)
        {
            await using var c = new NpgsqlConnection(banco.ConnectionString);
            await c.OpenAsync();
            await using var comando = new NpgsqlCommand(sql, c);
            await comando.ExecuteNonQueryAsync();
        }

        await ExecutarAsync($"""
            CREATE FUNCTION identity.teste_falha_outbox_{sufixo}() RETURNS trigger LANGUAGE plpgsql AS $fn$
            BEGIN
                IF NEW.actor_user_id = '{vitima.Id:D}' AND NEW.operation LIKE 'platform.commercial.%' THEN
                    RAISE EXCEPTION 'falha injetada na outbox (teste)';
                END IF;
                RETURN NEW;
            END $fn$;
            CREATE TRIGGER teste_falha_outbox_{sufixo} BEFORE INSERT ON identity.audit_outbox FOR EACH ROW EXECUTE FUNCTION identity.teste_falha_outbox_{sufixo}();
            """);
        try
        {
            var nome = "SINTÉTICA falha " + sufixo;
            Assert.Equal(HttpStatusCode.InternalServerError, await api.StatusAsync(vitima.Token, HttpMethod.Post, "/platform/commercial/price-tables", new { name = nome }));
            Assert.Equal(0L, await ContarAsync("SELECT count(*) FROM identity.license_price_tables WHERE name = @n", ("n", nome)));

            var tenant = await TenantIdAsync(slug);
            Assert.Equal(HttpStatusCode.InternalServerError, await api.StatusAsync(vitima.Token, HttpMethod.Post, $"/platform/companies/{slug}/commercial/contract",
                new { versionId = versao, quantity = 2, plannedStartDate = ProximoMes(), confirm = true, reason = "nova-contratacao-em-preparacao" }));
            Assert.Equal(0L, await ContarAsync("SELECT count(*) FROM identity.license_contracts WHERE tenant_id = @t", ("t", tenant)));
            Assert.Equal(0L, await ContarAsync("SELECT count(*) FROM identity.license_contract_history WHERE tenant_id = @t", ("t", tenant)));

            // Controle: o mesmo pedido, por outro operador (sem a falha), grava contrato, histórico e auditoria juntos.
            Assert.Equal(HttpStatusCode.Created, await api.StatusAsync(admin.Token, HttpMethod.Post, $"/platform/companies/{slug}/commercial/contract",
                new { versionId = versao, quantity = 2, plannedStartDate = ProximoMes(), confirm = true, reason = "nova-contratacao-em-preparacao" }));
            Assert.Equal(1L, await ContarAsync("SELECT count(*) FROM identity.license_contract_history WHERE tenant_id = @t", ("t", tenant)));
        }
        finally
        {
            await ExecutarAsync($"DROP TRIGGER teste_falha_outbox_{sufixo} ON identity.audit_outbox; DROP FUNCTION identity.teste_falha_outbox_{sufixo}();");
        }
    }

    [Fact]
    public void TC_2A_76_fuso_invalido_impede_a_partida()
    {
        var excecao = Assert.ThrowsAny<Exception>(() =>
        {
            var configuracao = ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false);
            configuracao["Licensing:CommercialTimeZone"] = "E. South America Standard Time";
            _ = IaBimeta.Api.ApiHost.Build(new[] { "--environment=Development" }, b => b.Configuration.AddInMemoryCollection(configuracao));
        });
        Assert.Contains("IANA", excecao.ToString());
    }
}
