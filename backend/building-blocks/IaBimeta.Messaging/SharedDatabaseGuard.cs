using Npgsql;

namespace IaBimeta.Messaging;

/// <summary>
/// A identidade de um banco PostgreSQL como o PRÓPRIO servidor a informa: o nome, o identificador (OID) do banco e o instante em que o servidor subiu. Dois endereços que devolvem a mesma identidade são o mesmo banco do mesmo servidor,
/// quaisquer que sejam o apelido do endereço, as credenciais ou a ordem dos parâmetros da string de conexão.
/// </summary>
public sealed record DatabaseIdentity(string Database, long DatabaseOid, DateTime ServerStartedAtUtc);

/// <summary>
/// E06-R3-01: a coordenação entre a transferência (Conversations, trava estrutural compartilhada) e a desativação de estrutura (Tenancy, trava exclusiva), e a trava de admissão de usuários (Identity e Tenancy), é feita por travas
/// consultivas do PostgreSQL (<c>pg_advisory_xact_lock</c>), que são DE UM BANCO: só coordenam quem usa o MESMO banco do mesmo servidor. Esta guarda impede a partida (API e Worker) quando as conexões efetivamente resolvidas dos módulos
/// que dependem delas não puderem ser PROVADAS como o mesmo banco. A prova é, nesta ordem: (1) a mesma localização (servidor, porta e nome do banco, comparados depois da normalização do <see cref="NpgsqlConnectionStringBuilder"/>: sinônimos,
/// caixa e ordem dos parâmetros não importam, e as credenciais PODEM diferir); (2) se a localização textual difere (por exemplo, apelidos de endereço), a identidade informada pelo próprio servidor em cada conexão. Se nem uma nem outra
/// provar, a configuração é recusada: não se presume que seja segura. Nada de senha, usuário ou string de conexão sai nas mensagens.
/// </summary>
public static class SharedDatabaseGuard
{
    /// <summary>Os módulos cujo funcionamento depende das travas consultivas compartilhadas (a ordem só serve às mensagens). R6-01: o Channels entra porque o Receiver toma, na gravação do Inbox, a trava estrutural compartilhada do tenant. R5-06: o ContactCenter entra porque a prioridade do atendimento toma a trava estrutural e a de localização da sessão, as mesmas do Conversations e do Tenancy.</summary>
    public static IReadOnlyList<string> LockedModules { get; } = ["Tenancy", "Identity", "Conversations", "ContactCenter", "Channels"];

    /// <param name="connectionStringOf">A string de conexão EFETIVA do módulo (já com os fallbacks do host), ou nulo se não houver. Módulos sem string são ignorados: a falta é tratada onde a conexão é usada.</param>
    /// <param name="probe">Lê a identidade do banco de uma conexão (para os testes); por padrão consulta o servidor, sem pool e com limite curto.</param>
    /// <exception cref="InvalidOperationException">As conexões não puderam ser provadas como o mesmo banco.</exception>
    /// <param name="lockProof">
    /// R4-08: a PROVA direta da premissa (as travas consultivas coordenam): uma conexão toma uma trava consultiva sintética e a outra, aberta pelo outro endereço, a tenta; se a tentativa FALHA, as duas compartilham a trava, isto é, o mesmo banco do mesmo
    /// servidor. Por padrão é usada quando a identidade também é consultada no servidor real; os testes que injetam só a identidade não abrem conexão.
    /// </param>
    public static void Require(Func<string, string?> connectionStringOf, Func<NpgsqlConnectionStringBuilder, DatabaseIdentity>? probe = null, Func<NpgsqlConnectionStringBuilder, NpgsqlConnectionStringBuilder, bool>? lockProof = null)
    {
        ArgumentNullException.ThrowIfNull(connectionStringOf);

        var resolvidas = new List<(string Modulo, NpgsqlConnectionStringBuilder Conexao, string Local)>();
        foreach (var modulo in LockedModules)
        {
            var texto = connectionStringOf(modulo);
            if (string.IsNullOrWhiteSpace(texto))
            {
                continue;
            }

            NpgsqlConnectionStringBuilder conexao;
            try
            {
                conexao = new NpgsqlConnectionStringBuilder(texto);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) // qualquer falha de interpretação: sem entender a string, não há como provar o mesmo banco
            {
                throw new InvalidOperationException($"A string de conexão do módulo '{modulo}' é inválida (a configuração não pôde ser interpretada); não é possível provar que ele usa o mesmo banco dos demais módulos.");
            }

            // R4-08: lista de servidores (failover, balanceamento, escolha por atributo de sessão) é AMBÍGUA: não há como garantir que todas as conexões do processo cheguem ao mesmo banco, então a configuração é recusada.
            if ((conexao.Host ?? string.Empty).Contains(',', StringComparison.Ordinal))
            {
                throw new InvalidOperationException($"A string de conexão do módulo '{modulo}' lista mais de um servidor (failover ou balanceamento): a configuração é ambígua e não é suportada, pois não se pode garantir o mesmo banco para as travas consultivas. " + Orientacao);
            }

            resolvidas.Add((modulo, conexao, LocalOf(conexao)));
        }

        if (resolvidas.Count < 2 || resolvidas.Select(r => r.Local).Distinct(StringComparer.Ordinal).Count() == 1)
        {
            return; // um só módulo configurado, ou a mesma localização: provado sem abrir conexão
        }

        // Localizações textuais diferentes: só a identidade informada pelo próprio servidor E a prova da trava consultiva demonstram que é o mesmo banco (R4-08: apelidos de loopback e de IPv4/IPv6 podem alcançar instâncias distintas).
        var provaDaTrava = lockProof ?? (probe is null ? ProveSharedLock : null);
        probe ??= ProbeServer;
        var identidades = new List<(string Modulo, string Local, DatabaseIdentity Identidade)>();
        var jaSondadas = new Dictionary<string, DatabaseIdentity>(StringComparer.Ordinal); // uma sondagem por conexão distinta (módulos com a mesma string, por fallback, não repetem a consulta)
        foreach (var (modulo, conexao, local) in resolvidas)
        {
            try
            {
                if (!jaSondadas.TryGetValue(conexao.ConnectionString, out var identidade))
                {
                    identidade = probe(conexao);
                    jaSondadas[conexao.ConnectionString] = identidade;
                }

                identidades.Add((modulo, local, identidade));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                throw new InvalidOperationException(
                    $"Não foi possível comprovar que o módulo '{modulo}' ({local}) usa o mesmo banco PostgreSQL dos demais módulos ({ex.GetType().Name} ao consultar o servidor). " + Orientacao);
            }
        }

        var referencia = identidades[0];
        var divergente = identidades.FirstOrDefault(i => i.Identidade != referencia.Identidade);
        if (divergente.Modulo is not null)
        {
            throw new InvalidOperationException(
                $"Os módulos '{referencia.Modulo}' ({referencia.Local}) e '{divergente.Modulo}' ({divergente.Local}) apontam para bancos PostgreSQL DIFERENTES. " + Orientacao);
        }

        if (provaDaTrava is not null)
        {
            var conexaoDeReferencia = resolvidas.First(r => r.Modulo == referencia.Modulo).Conexao;
            foreach (var (modulo, conexao, local) in resolvidas.Where(r => r.Local != referencia.Local))
            {
                bool compartilha;
                try
                {
                    compartilha = provaDaTrava(conexaoDeReferencia, conexao);
                }
                catch (Exception ex) when (ex is not OutOfMemoryException)
                {
                    throw new InvalidOperationException(
                        $"Não foi possível comprovar pela trava consultiva que o módulo '{modulo}' ({local}) usa o mesmo banco PostgreSQL dos demais módulos ({ex.GetType().Name}). " + Orientacao);
                }

                if (!compartilha)
                {
                    throw new InvalidOperationException(
                        $"A trava consultiva tomada pelo módulo '{referencia.Modulo}' ({referencia.Local}) NÃO é vista pelo módulo '{modulo}' ({local}): os endereços não levam ao mesmo banco. " + Orientacao);
                }
            }
        }
    }

    /// <summary>Prova direta: a conexão A toma uma trava consultiva sintética de sessão; a conexão B só a obtém se NÃO forem o mesmo banco. Sem pool, com limite curto; solta tudo ao final.</summary>
    private static bool ProveSharedLock(NpgsqlConnectionStringBuilder a, NpgsqlConnectionStringBuilder b)
    {
        var chave = Random.Shared.NextInt64(long.MinValue / 2, long.MaxValue / 2);
        var ca = new NpgsqlConnectionStringBuilder(a.ConnectionString) { Pooling = false, Timeout = 5, CommandTimeout = 5 };
        var cb = new NpgsqlConnectionStringBuilder(b.ConnectionString) { Pooling = false, Timeout = 5, CommandTimeout = 5 };
        using var conexaoA = new NpgsqlConnection(ca.ConnectionString);
        using var conexaoB = new NpgsqlConnection(cb.ConnectionString);
        conexaoA.Open();
        conexaoB.Open();
        if (!TryLock(conexaoA, chave))
        {
            return false; // chave sintética já tomada por outro (improvável): não prova nada, e a configuração é recusada
        }

        try
        {
            if (TryLock(conexaoB, chave))
            {
                Unlock(conexaoB, chave);
                return false; // a trava de A não é vista por B: bancos distintos
            }

            return true;
        }
        finally
        {
            Unlock(conexaoA, chave);
        }
    }

    private static bool TryLock(NpgsqlConnection conexao, long chave)
    {
        using var comando = new NpgsqlCommand("SELECT pg_try_advisory_lock(@k)", conexao);
        comando.Parameters.AddWithValue("k", chave);
        return (bool)comando.ExecuteScalar()!;
    }

    private static void Unlock(NpgsqlConnection conexao, long chave)
    {
        using var comando = new NpgsqlCommand("SELECT pg_advisory_unlock(@k)", conexao);
        comando.Parameters.AddWithValue("k", chave);
        comando.ExecuteScalar();
    }

    private const string Orientacao =
        "A coordenação entre transferências e desativações de estrutura, e a trava de admissão de usuários, usam travas consultivas do PostgreSQL, que só valem dentro de um mesmo banco: Tenancy, Identity, Conversations e ContactCenter precisam usar o mesmo banco do mesmo servidor "
        + "(credenciais podem diferir). Ajuste 'ConnectionStrings:Default' (ou as strings dos módulos) para o mesmo servidor, porta e banco.";

    /// <summary>
    /// A localização normalizada: servidor (minúsculas), porta e nome do banco. Credenciais e demais parâmetros NÃO entram. R4-08: NENHUM apelido é tratado como equivalente (<c>localhost</c>, <c>127.0.0.1</c> e <c>::1</c> podem alcançar instâncias distintas, por exemplo
    /// IPv4 e IPv6): só o MESMO texto de endereço prova a mesma localização sem sondagem; endereços diferentes exigem a identidade do servidor e a prova da trava consultiva.
    /// </summary>
    internal static string LocalOf(NpgsqlConnectionStringBuilder conexao) =>
        $"{(conexao.Host ?? string.Empty).Trim().ToLowerInvariant()}:{conexao.Port}/{conexao.Database}";

    private static DatabaseIdentity ProbeServer(NpgsqlConnectionStringBuilder original)
    {
        var teste = new NpgsqlConnectionStringBuilder(original.ConnectionString) { Pooling = false, Timeout = 5, CommandTimeout = 5 };
        using var conexao = new NpgsqlConnection(teste.ConnectionString);
        conexao.Open();
        using var comando = new NpgsqlCommand(
            "SELECT current_database(), (SELECT oid::bigint FROM pg_database WHERE datname = current_database()), pg_postmaster_start_time()", conexao);
        using var leitor = comando.ExecuteReader();
        if (!leitor.Read())
        {
            throw new InvalidOperationException("O servidor não informou a identidade do banco.");
        }

        return new DatabaseIdentity(leitor.GetString(0), leitor.GetInt64(1), leitor.GetDateTime(2).ToUniversalTime());
    }
}
