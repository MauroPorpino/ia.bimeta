using IaBimeta.Messaging;
using Npgsql;

namespace IaBimeta.Messaging.Tests;

/// <summary>
/// E06-R3-01: a guarda que impede a partida quando Tenancy, Identity e Conversations não puderem ser PROVADOS como o mesmo banco (as travas consultivas do PostgreSQL são de um banco). As conexões são as EFETIVAS (com os fallbacks
/// do host); a localização é comparada depois da normalização (não como texto); as credenciais podem diferir; sem prova, recusa. As mensagens nunca trazem senha, usuário nem a string de conexão.
/// </summary>
public sealed class SharedDatabaseGuardTests
{
    private const string Senha = "SENHA-SINTETICA-NAO-DEVE-VAZAR";
    private const string Usuario = "usuario-sintetico-nao-deve-vazar";

    private static Func<string, string?> Strings(params (string Modulo, string? Texto)[] itens)
    {
        var mapa = itens.ToDictionary(i => i.Modulo, i => i.Texto);
        // O mesmo fallback dos hosts: a do módulo, senão a Default, senão a do Tenancy.
        return modulo => (mapa.GetValueOrDefault(modulo) ?? mapa.GetValueOrDefault("Default") ?? mapa.GetValueOrDefault("Tenancy"));
    }

    private static Func<NpgsqlConnectionStringBuilder, DatabaseIdentity> SemSondagem { get; } = _ => throw new InvalidOperationException("a sondagem não deveria ser usada: a localização já prova o mesmo banco");

    // 1. Conexão Default compartilhada

    [Fact]
    public void Conexao_Default_compartilhada_e_aceita_sem_abrir_conexao()
    {
        SharedDatabaseGuard.Require(Strings(("Default", $"Host=db;Port=5433;Database=ia;Username={Usuario};Password={Senha}")), SemSondagem);
    }

    // 2. Conexões específicas equivalentes (ordem de parâmetros, sinônimos, caixa, apelidos de loopback e porta implícita)

    [Fact]
    public void Conexoes_especificas_equivalentes_sao_aceitas_independente_da_ordem_dos_parametros_e_dos_sinonimos()
    {
        SharedDatabaseGuard.Require(
            Strings(
                ("Tenancy", $"Host=DB;Port=5432;Database=ia;Username={Usuario};Password={Senha}"),
                ("Identity", $"Password={Senha};Username={Usuario};Database=ia;Port=5432;Host=db"),
                ("Conversations", $"Server=db;Database=ia;User ID={Usuario};Password={Senha}")), // Server, User ID e a porta padrão (5432)
            SemSondagem);
    }

    // R4-08: apelidos de loopback NÃO são mais presumidos equivalentes (localhost, 127.0.0.1 e ::1 podem alcançar instâncias distintas, por exemplo IPv4 e IPv6): exigem a identidade do servidor E a prova da trava consultiva.

    private static readonly Func<NpgsqlConnectionStringBuilder, NpgsqlConnectionStringBuilder, bool> TravaVista = (_, _) => true;
    private static readonly Func<NpgsqlConnectionStringBuilder, NpgsqlConnectionStringBuilder, bool> TravaNaoVista = (_, _) => false;

    private static Func<string, string?> Loopbacks { get; } = Strings(
        ("Tenancy", "Host=localhost;Port=5433;Database=ia;Username=a;Password=b"), ("Conversations", "Host=127.0.0.1;Port=5433;Database=ia;Username=a;Password=b"), ("Identity", "Host=::1;Port=5433;Database=ia;Username=a;Password=b"));

    [Fact]
    public void Apelidos_de_loopback_so_sao_aceitos_com_a_identidade_do_servidor_e_a_trava_vista_pelas_duas_conexoes()
    {
        var consultas = 0;
        SharedDatabaseGuard.Require(Loopbacks, _ => { consultas++; return new DatabaseIdentity("ia", 100, DateTime.UnixEpoch); }, TravaVista);
        Assert.True(consultas >= 1); // houve sondagem: o apelido sozinho não prova
    }

    [Fact]
    public void Apelidos_de_loopback_sem_comprovacao_sao_recusados()
    {
        // Sem a sondagem, a configuração é recusada (nada de presumir equivalência por apelido).
        var semProva = Assert.Throws<InvalidOperationException>(() => SharedDatabaseGuard.Require(Loopbacks, _ => throw new TimeoutException("sem servidor")));
        Assert.Contains("Não foi possível comprovar", semProva.Message);

        // A identidade igual NÃO basta: se a trava tomada por uma conexão não é vista pela outra (IPv4 x IPv6 em instâncias distintas), é recusada.
        var naoVista = Assert.Throws<InvalidOperationException>(() => SharedDatabaseGuard.Require(Loopbacks, _ => new DatabaseIdentity("ia", 100, DateTime.UnixEpoch), TravaNaoVista));
        Assert.Contains("NÃO é vista", naoVista.Message);

        // Falha ao provar pela trava: recusada, só o tipo do erro na mensagem.
        var falhaNaTrava = Assert.Throws<InvalidOperationException>(() => SharedDatabaseGuard.Require(Loopbacks, _ => new DatabaseIdentity("ia", 100, DateTime.UnixEpoch), (_, _) => throw new TimeoutException($"x {Senha}")));
        Assert.Contains("TimeoutException", falhaNaTrava.Message);
        Assert.DoesNotContain(Senha, falhaNaTrava.Message);
    }

    [Fact]
    public void O_mesmo_endereco_textual_e_aceito_sem_sondagem_inclusive_loopback()
    {
        SharedDatabaseGuard.Require(Strings(("Tenancy", "Host=localhost;Port=5433;Database=ia;Username=a;Password=b"), ("Conversations", "Host=LOCALHOST;Port=5433;Database=ia;Username=c;Password=d")), SemSondagem);
    }

    [Fact]
    public void Listas_de_varios_servidores_sao_recusadas_por_ambiguidade_sem_expor_credenciais()
    {
        var falha = Assert.Throws<InvalidOperationException>(() => SharedDatabaseGuard.Require(
            Strings(("Tenancy", $"Host=a,b;Database=ia;Username={Usuario};Password={Senha}"), ("Conversations", $"Host=b,a;Database=ia;Username={Usuario};Password={Senha}")), SemSondagem));
        Assert.Contains("mais de um servidor", falha.Message);
        Assert.DoesNotContain(Senha, falha.Message);
        Assert.DoesNotContain(Usuario, falha.Message);

        // Até uma lista num único módulo (os demais com o mesmo texto) é ambígua e recusada.
        Assert.Throws<InvalidOperationException>(() => SharedDatabaseGuard.Require(Strings(("Default", "Host=a,b;Database=ia")), SemSondagem));
    }

    // 3. Credenciais diferentes para o mesmo banco

    [Fact]
    public void Credenciais_diferentes_para_o_mesmo_banco_sao_aceitas()
    {
        SharedDatabaseGuard.Require(
            Strings(("Tenancy", "Host=db;Database=ia;Username=dono;Password=x1"), ("Conversations", "Host=db;Database=ia;Username=somente_conversas;Password=x2"), ("Identity", "Host=db;Database=ia;Username=somente_identidade;Password=x3")),
            SemSondagem);
    }

    // 4. Bancos distintos

    [Fact]
    public void Bancos_distintos_no_mesmo_servidor_sao_recusados_pela_identidade_informada_pelo_servidor()
    {
        var consultas = new List<string>();
        var falha = Assert.Throws<InvalidOperationException>(() => SharedDatabaseGuard.Require(
            Strings(("Tenancy", $"Host=db;Database=ia;Username={Usuario};Password={Senha}"), ("Conversations", $"Host=db;Database=outro;Username={Usuario};Password={Senha}")),
            conexao =>
            {
                consultas.Add(conexao.Database!);
                return new DatabaseIdentity(conexao.Database!, conexao.Database == "ia" ? 100 : 200, DateTime.UnixEpoch);
            }));

        Assert.Equal(new[] { "ia", "outro" }, consultas);
        Assert.Contains("DIFERENTES", falha.Message);
        Assert.Contains("Tenancy", falha.Message);
        Assert.Contains("Conversations", falha.Message);
    }

    // 5. Servidores divergentes

    [Fact]
    public void Servidores_divergentes_sao_recusados_mesmo_com_o_mesmo_nome_de_banco()
    {
        var falha = Assert.Throws<InvalidOperationException>(() => SharedDatabaseGuard.Require(
            Strings(("Tenancy", $"Host=servidor-a;Database=ia;Username={Usuario};Password={Senha}"), ("Conversations", $"Host=servidor-b;Database=ia;Username={Usuario};Password={Senha}")),
            conexao => new DatabaseIdentity("ia", 100, conexao.Host == "servidor-a" ? DateTime.UnixEpoch : DateTime.UnixEpoch.AddHours(1)))); // o mesmo banco "ia", mas o servidor subiu em instantes diferentes: outro servidor

        Assert.Contains("DIFERENTES", falha.Message);
    }

    [Fact]
    public void Enderecos_diferentes_do_MESMO_servidor_e_banco_sao_aceitos_pela_identidade_do_servidor()
    {
        // Dois endereços (por exemplo, um nome de rede e um IP) que o servidor reconhece como o mesmo banco e o mesmo servidor: provado pela identidade, não pelo texto.
        var identidade = new DatabaseIdentity("ia", 100, DateTime.UnixEpoch);
        SharedDatabaseGuard.Require(Strings(("Tenancy", "Host=db.interno;Database=ia;Username=a;Password=b"), ("Conversations", "Host=10.0.0.5;Database=ia;Username=a;Password=b")), _ => identidade);
    }

    [Fact]
    public void Sem_conseguir_comprovar_a_configuracao_e_recusada_sem_presumir_que_seja_segura()
    {
        var falha = Assert.Throws<InvalidOperationException>(() => SharedDatabaseGuard.Require(
            Strings(("Tenancy", $"Host=a;Database=ia;Username={Usuario};Password={Senha}"), ("Conversations", $"Host=b;Database=ia;Username={Usuario};Password={Senha}")),
            _ => throw new TimeoutException($"falha ao conectar com {Senha}")));

        Assert.Contains("Não foi possível comprovar", falha.Message);
        Assert.Contains("TimeoutException", falha.Message); // só o TIPO do erro
    }

    [Fact]
    public void String_de_conexao_ilegivel_e_recusada()
    {
        var falha = Assert.Throws<InvalidOperationException>(() => SharedDatabaseGuard.Require(Strings(("Tenancy", "isto não é uma string de conexão ;;;="), ("Conversations", "Host=db;Database=ia")), SemSondagem));
        Assert.Contains("inválida", falha.Message);
    }

    // 6. Mensagens sem credenciais

    [Fact]
    public void Nenhuma_mensagem_de_erro_expoe_senha_usuario_ou_a_string_de_conexao()
    {
        var textos = new List<string>();
        foreach (var caso in new Action[]
        {
            () => SharedDatabaseGuard.Require(
                Strings(("Tenancy", $"Host=db;Database=ia;Username={Usuario};Password={Senha}"), ("Conversations", $"Host=db;Database=outro;Username={Usuario};Password={Senha}")),
                c => new DatabaseIdentity(c.Database!, c.Database == "ia" ? 1 : 2, DateTime.UnixEpoch)),
            () => SharedDatabaseGuard.Require(
                Strings(("Tenancy", $"Host=a;Database=ia;Username={Usuario};Password={Senha}"), ("Conversations", $"Host=b;Database=ia;Username={Usuario};Password={Senha}")),
                _ => throw new InvalidOperationException($"erro com {Senha} e {Usuario}")),
            () => SharedDatabaseGuard.Require(Strings(("Tenancy", $"Password={Senha};;;=Username={Usuario}"), ("Conversations", "Host=db;Database=ia")), SemSondagem),
        })
        {
            var falha = Assert.Throws<InvalidOperationException>(caso);
            textos.Add(falha.Message + (falha.InnerException?.Message ?? string.Empty));
        }

        Assert.All(textos, t =>
        {
            Assert.DoesNotContain(Senha, t);
            Assert.DoesNotContain(Usuario, t);
            Assert.DoesNotContain("Password=", t, StringComparison.OrdinalIgnoreCase);
        });
    }

    // Preservação do comportamento atual

    [Fact]
    public void Sem_nenhuma_conexao_ou_com_um_unico_modulo_a_guarda_nao_interfere()
    {
        SharedDatabaseGuard.Require(Strings(), SemSondagem);
        SharedDatabaseGuard.Require(Strings(("Conversations", "Host=db;Database=ia")), SemSondagem);
    }

    [Fact]
    public void Os_modulos_que_dependem_das_travas_estao_declarados()
    {
        Assert.Equal(new[] { "Tenancy", "Identity", "Conversations", "ContactCenter", "Channels" }, SharedDatabaseGuard.LockedModules);
    }

    [Fact]
    public void ContactCenter_em_banco_diferente_dos_demais_modulos_coordenados_e_recusado_sem_expor_credenciais()
    {
        // R5-06: a prioridade do atendimento (ContactCenter) toma a trava estrutural e a de localização da sessão, as mesmas do Conversations e do Tenancy: se ele aponta para OUTRO banco, a coordenação não existe e a partida é recusada.
        var falha = Assert.Throws<InvalidOperationException>(() => SharedDatabaseGuard.Require(
            Strings(
                ("Tenancy", $"Host=db;Database=ia;Username={Usuario};Password={Senha}"),
                ("Identity", $"Host=db;Database=ia;Username={Usuario};Password={Senha}"),
                ("Conversations", $"Host=db;Database=ia;Username={Usuario};Password={Senha}"),
                ("ContactCenter", $"Host=db;Database=fila;Username={Usuario};Password={Senha}")),
            conexao => new DatabaseIdentity(conexao.Database!, conexao.Database == "ia" ? 100 : 200, DateTime.UnixEpoch)));

        Assert.Contains("ContactCenter", falha.Message);
        Assert.DoesNotContain(Senha, falha.Message);
        Assert.DoesNotContain(Usuario, falha.Message);
    }

    [Fact]
    public void ContactCenter_sem_string_propria_herda_a_padrao_e_o_mesmo_banco_e_aceito()
    {
        SharedDatabaseGuard.Require(
            Strings(
                ("Tenancy", $"Host=db;Database=ia;Username={Usuario};Password={Senha}"),
                ("ContactCenter", $"Host=db;Database=ia;Username=outro_usuario;Password=outra_senha")),
            SemSondagem);
    }
}