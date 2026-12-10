using System.Text.RegularExpressions;

namespace IaBimeta.ArchitectureTests;

/// <summary>
/// 07.1, E071-06-02 e E071-08-01/04: a emissão e a rotação de chave de integração (CREDENCIAL) e TODA escrita administrativa do Embedded (conexões, ativação, chaves, identidades, sessões) e dos mapeamentos estruturais decidem a autoridade
/// de quem as pede no ponto efetivo da admissão: o store toma a trava de admissão do tenant ANTES de tocar a conexão, as chaves, os vínculos ou os mapeamentos e, sob ela, chama o delegado que relê a autoridade persistida. Nenhum método do
/// store que toma a trava de admissão toca a linha da conexão (nem a trava de FK dela) ANTES de tomá-la (ordem: admissão do tenant, recurso), então não há inversão com os demais caminhos (JIT, resgate, emissão, revogação, administração).
/// Verificação ESTRUTURAL do fonte (a prova de comportamento, com PostgreSQL real e barreiras, está em <c>ChaveEmbeddedAutoridadeNaAdmissaoApiTests</c> e <c>AdministracaoEmbeddedAutoridadeNaAdmissaoApiTests</c>); as regras negativas têm
/// controle positivo para nunca passarem por conjunto vazio.
/// </summary>
public class OrdemDasTravasDoEmbeddedTests
{
    private static readonly Regex Membro = new(@"^    (?:public|private|internal)\b[^\n]*?\b(?<nome>\w+)\(", RegexOptions.Compiled | RegexOptions.Multiline);

    private static string Fonte(string relativo) => File.ReadAllText(Path.Combine(RepositorioDeProjetos.Raiz, relativo.Replace('/', Path.DirectorySeparatorChar)));

    private static IReadOnlyDictionary<string, string> Corpos(string texto)
    {
        var linhas = texto.Split('\n');
        var inicios = new List<(string Nome, int Linha)>();
        for (var i = 0; i < linhas.Length; i++)
        {
            var casou = Membro.Match(linhas[i].TrimEnd('\r'));
            if (casou.Success)
            {
                inicios.Add((casou.Groups["nome"].Value, i));
            }
        }

        var corpos = new Dictionary<string, string>();
        for (var k = 0; k < inicios.Count; k++)
        {
            var fim = k + 1 < inicios.Count ? inicios[k + 1].Linha : linhas.Length;
            corpos[inicios[k].Nome] = string.Join('\n', linhas[inicios[k].Linha..fim]);
        }

        return corpos;
    }

    private const string Store = "backend/modules/identity/IaBimeta.Identity.Infrastructure/EmbeddedStore.cs";
    private const string Servico = "backend/modules/identity/IaBimeta.Identity.Core/Application/IntegrationAdminService.cs";
    private const string Mapeamentos = "backend/modules/identity/IaBimeta.Identity.Core/Application/StructureMappingService.cs";
    private const string MapeamentosStore = "backend/modules/identity/IaBimeta.Identity.Infrastructure/StructureStores.cs";

    /// <summary>Só código executável conta: comentários que citam travas ou tabelas não são travas.</summary>
    private static string SemComentarios(string trecho) =>
        string.Join('\n', trecho.Split('\n').Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)));

    private static readonly string[] MarcasDeEscritaOuRecurso =
    [
        "integration_connections", "integration_keys", "external_identities", "FOR UPDATE", "FOR KEY SHARE", "FOR SHARE",
        "ExecuteUpdateAsync", "SaveChangesAsync(", ".Add(", "_db.IntegrationConnections", "_db.IntegrationKeys", "_db.ExternalIdentities", "_db.StructureMappings",
    ];

    [Fact]
    public void A_emissao_de_chave_toma_a_admissao_do_tenant_depois_rele_a_autoridade_e_so_entao_trava_a_conexao()
    {
        var corpo = Corpos(Fonte(Store))["TryAddKeyCoreAsync"];
        var admissao = corpo.IndexOf("pg_advisory_xact_lock", StringComparison.Ordinal);
        var autorizacao = corpo.IndexOf("await authorize(", StringComparison.Ordinal);
        var conexao = corpo.IndexOf("integration_connections", StringComparison.Ordinal);

        Assert.True(admissao >= 0, "TryAddKeyCoreAsync não toma a trava de admissão do tenant");
        Assert.True(autorizacao > admissao, "a autoridade precisa ser relida DEPOIS de a trava de admissão ser tomada");
        Assert.True(conexao > autorizacao, "a linha da conexão só pode ser travada DEPOIS da trava de admissão e da releitura da autoridade (ordem: admissão, conexão, chaves)");
        Assert.Contains("UserAdmissionLock.KeyFor(key.TenantId)", corpo);
    }

    [Fact]
    public void O_delegado_de_autorizacao_rele_a_autoridade_persistida_e_exige_EmbedManage_de_novo()
    {
        var corpos = Corpos(Fonte(Servico));
        var delegado = corpos["AuthorizeAdminWriteAsync"];
        Assert.Contains("RefreshAuthorityAsync", delegado);
        Assert.Contains("Permission.EmbedManage", delegado);

        // A emissão de credencial continua usando o mesmo delegado, por AuthorizeKeyIssueAsync.
        Assert.Contains("AuthorizeAdminWriteAsync", corpos["AuthorizeKeyIssueAsync"]);

        // E o único caminho que cria ou rotaciona credencial entrega esse delegado ao store.
        var emissao = corpos["AddKeyAsync"];
        Assert.Contains("AuthorizeKeyIssueAsync", emissao);
        Assert.Contains("TryAddKeyAsync", emissao);
        Assert.Contains("Autorizar", emissao);
    }

    [Fact]
    public void Nenhum_metodo_do_store_toma_a_conexao_antes_da_trava_de_admissao_que_ele_mesmo_toma()
    {
        var corpos = Corpos(Fonte(Store));
        static bool TomaAdmissao(string corpo) => corpo.Contains("pg_advisory_xact_lock", StringComparison.Ordinal) || corpo.Contains("AdmitirEAutorizarAsync(", StringComparison.Ordinal);
        var comAdmissao = corpos.Where(p => TomaAdmissao(p.Value)).ToList();

        // Controle positivo: os caminhos que tomam a trava de admissão estão no conjunto varrido (a emissão, o JIT, o auxiliar e todas as escritas administrativas).
        foreach (var esperado in new[] { "TryAddKeyCoreAsync", "TryProvisionFederatedUserAsync", "AdmitirEAutorizarAsync", "AddConnectionAsync", "SaveChangesAsync", "SaveConnectionStatusAsync", "RevokeKeyAsync", "TryAddIdentityAsync", "SetIdentityStatusCoreAsync", "RevokeEmbeddedSessionsCoreAsync" })
        {
            Assert.Contains(comAdmissao, p => p.Key == esperado);
        }

        foreach (var (nome, corpo) in comAdmissao)
        {
            var marca = new[] { corpo.IndexOf("pg_advisory_xact_lock", StringComparison.Ordinal), corpo.IndexOf("AdmitirEAutorizarAsync(", StringComparison.Ordinal) }.Where(i => i >= 0).Min();
            var codigoAntes = SemComentarios(corpo[..marca]);
            Assert.True(!codigoAntes.Contains("integration_connections") && !codigoAntes.Contains("FOR KEY SHARE") && !codigoAntes.Contains("FOR UPDATE"), $"{nome} toca a conexão ou toma trava de linha ANTES da trava de admissão (inversão)");
        }
    }

    [Fact]
    public void Toda_escrita_administrativa_do_store_toma_a_admissao_e_autoriza_antes_de_qualquer_recurso()
    {
        var corpos = Corpos(Fonte(Store));
        var escritas = new[] { "AddConnectionAsync", "SaveChangesAsync", "SaveConnectionStatusAsync", "RevokeKeyAsync", "TryAddIdentityAsync", "SetIdentityStatusCoreAsync", "RevokeEmbeddedSessionsCoreAsync" };
        foreach (var nome in escritas)
        {
            var inteiro = SemComentarios(corpos[nome]);
            var corpo = inteiro[(inteiro.IndexOf((char)10) + 1)..]; // sem a linha da assinatura (o nome do método SaveChangesAsync não é uma escrita)
            var chamada = corpo.IndexOf("AdmitirEAutorizarAsync(", StringComparison.Ordinal);
            Assert.True(chamada >= 0, $"{nome}: não toma a admissão do tenant nem relê a autoridade");
            Assert.Contains("authorize", corpo.Substring(chamada, Math.Min(120, corpo.Length - chamada))); // o delegado recebido é o que vai ao auxiliar

            var primeiroRecurso = MarcasDeEscritaOuRecurso.Select(m => corpo.IndexOf(m, StringComparison.Ordinal)).Where(i => i >= 0).DefaultIfEmpty(int.MaxValue).Min();
            Assert.True(chamada < primeiroRecurso, $"{nome}: toca um recurso (linha, tabela ou escrita) ANTES da admissão + autorização");
            var abreTransacao = corpo.IndexOf("BeginAsync(", StringComparison.Ordinal);
            Assert.True(abreTransacao >= 0 && abreTransacao < chamada, $"{nome}: a admissão precisa rodar DENTRO da transação da escrita");
        }

        // O auxiliar toma a trava ANTES de chamar o delegado.
        var auxiliar = SemComentarios(corpos["AdmitirEAutorizarAsync"]);
        var admissao = auxiliar.IndexOf("pg_advisory_xact_lock", StringComparison.Ordinal);
        Assert.True(admissao >= 0 && auxiliar.IndexOf("await authorize(", StringComparison.Ordinal) > admissao, "o auxiliar precisa tomar a trava de admissão ANTES de chamar o delegado");
        Assert.Contains("UserAdmissionLock.KeyFor(tenantId)", auxiliar);

        // Controle da regra: um corpo que toca o recurso antes (como seria o defeito) é detectado pela mesma medida.
        const string defeituoso = "await using var t = await BeginAsync(ct);\nawait _db.IntegrationConnections.ExecuteUpdateAsync(x);\nawait AdmitirEAutorizarAsync(id, authorize, ct);";
        var c = defeituoso.IndexOf("AdmitirEAutorizarAsync(", StringComparison.Ordinal);
        Assert.True(MarcasDeEscritaOuRecurso.Select(m => defeituoso.IndexOf(m, StringComparison.Ordinal)).Where(i => i >= 0).Min() < c);
    }

    [Fact]
    public void Toda_escrita_administrativa_do_servico_entrega_o_delegado_de_autorizacao_ao_store()
    {
        var corpos = Corpos(Fonte(Servico));
        var escritas = new Dictionary<string, string>
        {
            ["CreateConnectionAsync"] = "_store.AddConnectionAsync(",
            ["UpdateConnectionAsync"] = "_store.SaveChangesAsync(",
            ["SetConnectionStatusAsync"] = "_store.SaveConnectionStatusAsync(",
            ["RevokeKeyAsync"] = "_store.RevokeKeyAsync(",
            ["MapIdentityAsync"] = "_store.TryAddIdentityAsync(",
            ["SetIdentityStatusAsync"] = "_store.SetIdentityStatusAsync(",
            ["RevokeSessionsAsync"] = "_store.RevokeEmbeddedSessionsAsAdminAsync(",
        };

        foreach (var (metodo, chamada) in escritas)
        {
            var linhas = SemComentarios(corpos[metodo]).Split('\n').Where(l => l.Contains(chamada, StringComparison.Ordinal)).ToList();
            Assert.NotEmpty(linhas);
            Assert.All(linhas, l => Assert.True(l.Contains("AutorizarNaAdmissao(") || l.Contains("AutorizarEReverAlvoAsync"), l));
            Assert.Contains("AutorizarNaAdmissao(", SemComentarios(corpos[metodo]));
        }

        // A limpeza física posterior (sessões e tickets de uma operação JÁ admitida) é a única chamada sem delegado, e só existe após a escrita administrativa dos dois métodos.
        foreach (var metodo in new[] { "SetConnectionStatusAsync", "SetIdentityStatusAsync" })
        {
            var corpo = SemComentarios(corpos[metodo]);
            var escrita = corpo.IndexOf(escritas[metodo], StringComparison.Ordinal);
            var limpeza = corpo.IndexOf("_store.RevokeEmbeddedSessionsAsync(", StringComparison.Ordinal);
            Assert.True(escrita >= 0 && limpeza > escrita, $"{metodo}: a limpeza das sessões só pode vir DEPOIS da escrita autorizada");
        }

        // Nenhuma outra escrita do store no serviço escapa da regra (controle contra método novo).
        var chamadasDeEscrita = new[] { "AddConnectionAsync(", "SaveChangesAsync(", "SaveConnectionStatusAsync(", "RevokeKeyAsync(", "TryAddIdentityAsync(", "SetIdentityStatusAsync(", "TryAddKeyAsync(" };
        var todas = corpos.Where(p => chamadasDeEscrita.Any(w => p.Value.Contains("_store." + w, StringComparison.Ordinal))).Select(p => p.Key).ToHashSet();
        Assert.NotEmpty(todas);
        Assert.Subset(escritas.Keys.Append("AddKeyAsync").ToHashSet(), todas);
    }

    [Fact]
    public void Os_mapeamentos_estruturais_autorizam_sob_a_admissao_do_tenant_sem_travas_do_Tenancy_E071_08_04()
    {
        var servico = Corpos(Fonte(Mapeamentos));
        foreach (var (metodo, chamada) in new[] { ("CreateAsync", "_mappings.AddAsync("), ("ChangeCodeAsync", "_mappings.SaveChangesAsync("), ("SetActiveAsync", "_mappings.SaveChangesAsync(") })
        {
            var linhas = SemComentarios(servico[metodo]).Split('\n').Where(l => l.Contains(chamada, StringComparison.Ordinal)).ToList();
            Assert.NotEmpty(linhas);
            Assert.All(linhas, l => Assert.True(l.Contains("AutorizarNaAdmissao(") || l.Contains("AutorizarEReverAlvoAsync"), l));
            Assert.Contains("AutorizarNaAdmissao(", SemComentarios(servico[metodo]));
        }

        var delegado = servico["AutorizarNaAdmissao"];
        Assert.Contains("RefreshAuthorityAsync", delegado);
        Assert.Contains("Permission.EmbedManage", delegado);

        var textoStore = Fonte(MapeamentosStore);
        var corpo = SemComentarios(Corpos(textoStore)["GravarAsync"]);
        var abre = corpo.IndexOf("BeginTransactionAsync(", StringComparison.Ordinal);
        var admissao = corpo.IndexOf("pg_advisory_xact_lock", StringComparison.Ordinal);
        var autoriza = corpo.IndexOf("await authorize(", StringComparison.Ordinal);
        var escreve = corpo.IndexOf("SaveChangesAsync(", StringComparison.Ordinal);
        Assert.True(abre >= 0 && abre < admissao && admissao < autoriza && autoriza < escreve, "mapeamento: transação, admissão do tenant, autorização e só então a escrita");
        Assert.DoesNotContain("preparar?.Invoke()", corpo[..autoriza]); // a entidade só entra no contexto depois da autorização

        // Fronteira Identity/Tenancy: o store dos mapeamentos não toma nenhuma trava do Tenancy nem de estrutura (ordem nova entre os módulos).
        var soMapeamentos = textoStore[textoStore.IndexOf("class StructureMappingStore", StringComparison.Ordinal)..];
        Assert.DoesNotContain("Tenancy", SemComentarios(soMapeamentos));
        Assert.DoesNotContain("StructureLock", SemComentarios(soMapeamentos));
    }
}
