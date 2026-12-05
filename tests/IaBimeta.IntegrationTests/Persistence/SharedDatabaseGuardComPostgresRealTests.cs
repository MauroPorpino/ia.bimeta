using IaBimeta.Messaging;
using Npgsql;

namespace IaBimeta.IntegrationTests.Persistence;

/// <summary>
/// R4-08 (quarta auditoria, 01/12/2026), com o PostgreSQL REAL do ambiente de testes: a prova pela trava consultiva (e pela identidade do servidor) aceita o que é de fato o mesmo banco (endereços diferentes do mesmo servidor, credenciais
/// diferentes) e recusa banco diferente no mesmo servidor, sem expor senha. Provado: mesmo endpoint; localhost x 127.0.0.1 (se ambos alcançam o servidor); banco diferente. Apenas recusado preventivamente (não comprovável aqui):
/// IPv6 (<c>::1</c>) quando o servidor não escuta nele, e instâncias distintas atrás de apelidos.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SharedDatabaseGuardComPostgresRealTests(PostgresFixture banco)
{
    private NpgsqlConnectionStringBuilder Base => new(banco.ConnectionString);

    private static string Com(NpgsqlConnectionStringBuilder b, string host, string? bancoDeDados = null, string? usuario = null, string? senha = null)
    {
        var c = new NpgsqlConnectionStringBuilder(b.ConnectionString) { Host = host };
        if (bancoDeDados is not null) { c.Database = bancoDeDados; }
        if (usuario is not null) { c.Username = usuario; }
        if (senha is not null) { c.Password = senha; }
        return c.ConnectionString;
    }

    [Fact]
    public void Mesmo_endpoint_e_aceito_e_enderecos_diferentes_do_mesmo_servidor_sao_provados_pela_trava_real()
    {
        var b = Base;
        var textual = Com(b, b.Host!);
        SharedDatabaseGuard.Require(m => textual); // o mesmo texto: sem sondagem

        // localhost x 127.0.0.1 alcançam o MESMO servidor e banco neste ambiente: provado pela identidade e pela trava (conexões reais).
        SharedDatabaseGuard.Require(m => m == "Tenancy" ? Com(b, "127.0.0.1") : Com(b, "localhost"));
    }

    [Fact]
    public void Banco_diferente_no_mesmo_servidor_e_recusado_pela_prova_real_sem_expor_credenciais()
    {
        var b = Base;
        var falha = Assert.Throws<InvalidOperationException>(() => SharedDatabaseGuard.Require(m => m == "Tenancy" ? Com(b, "127.0.0.1") : Com(b, "localhost", bancoDeDados: "postgres")));
        Assert.Contains("DIFERENTES", falha.Message);
        Assert.DoesNotContain(b.Password!, falha.Message); // o nome do usuário de teste coincide com o do banco (que a mensagem mostra de propósito): só a senha e o texto "Password=" nunca aparecem
        Assert.DoesNotContain("Password=", falha.Message, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public void Endereco_inalcancavel_e_recusado_e_credencial_errada_tambem_sem_vazar_a_senha()
    {
        var b = Base;
        var inalcancavel = Assert.Throws<InvalidOperationException>(() => SharedDatabaseGuard.Require(m => m == "Tenancy" ? Com(b, b.Host!) : Com(b, "127.0.0.2", usuario: b.Username)));
        Assert.Contains("Não foi possível comprovar", inalcancavel.Message);

        var credencial = Assert.Throws<InvalidOperationException>(() => SharedDatabaseGuard.Require(m => m == "Tenancy" ? Com(b, "127.0.0.1") : Com(b, "localhost", senha: "SENHA-ERRADA-SINTETICA")));
        Assert.DoesNotContain("SENHA-ERRADA-SINTETICA", credencial.Message);
        Assert.DoesNotContain(b.Password!, credencial.Message);
    }
}
