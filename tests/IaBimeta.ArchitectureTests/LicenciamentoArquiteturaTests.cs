using System.Text.RegularExpressions;

namespace IaBimeta.ArchitectureTests;

/// <summary>
/// Etapa 07.2A — verificações ESTRUTURAIS do fonte do subdomínio comercial (Licensing) do Identity. Todas as regras negativas têm controle positivo (o conjunto varrido não é vazio e a varredura enxerga as palavras num caso que as tem).
/// <list type="bullet">
/// <item>TC-2A-48 (H01-7): nenhum tipo de Licensing referencia escrita de vagas, política de usuários, guarda de admissão, gate operacional ou o <c>IUserAdminStore</c>.</item>
/// <item>TC-2A-49 (H02-1): nenhum <c>double</c>/<c>float</c> no código comercial.</item>
/// <item>TC-2A-52/81 (H21, ajuste 2): todo método público assíncrono dos serviços comerciais é CLASSIFICADO; os de escrita passam pela autoridade sob a trava (<c>RunAsync</c>), os de leitura pela borda (<c>RequireAsync</c>); método novo não classificado falha.</item>
/// <item>TC-2A-72 (inventário): toda operação pública de <c>PlatformOperatorService</c> e a aprovação da transição (H22) que muda autoridade de operador toma a trava EXCLUSIVA; a trava comercial é a COMPARTILHADA na mesma chave.</item>
/// </list>
/// </summary>
public class LicenciamentoArquiteturaTests
{
    private static readonly string Core = Path.Combine(RepositorioDeProjetos.Raiz, "backend", "modules", "identity", "IaBimeta.Identity.Core");
    private static readonly string Infra = Path.Combine(RepositorioDeProjetos.Raiz, "backend", "modules", "identity", "IaBimeta.Identity.Infrastructure");

    private static IReadOnlyList<string> ArquivosDeLicensing() =>
        Directory.GetFiles(Path.Combine(Core, "Application", "Licensing"), "*.cs")
            .Concat(Directory.GetFiles(Path.Combine(Core, "Domain", "Licensing"), "*.cs", SearchOption.AllDirectories))
            .Append(Path.Combine(Infra, "LicensingStore.cs"))
            .Append(Path.Combine(Infra, "Configurations", "LicensingConfigurations.cs"))
            .ToList();

    private static readonly Regex Assinatura = new(@"^    public (?:static )?(?:async )?[\w<>\?,\[\]\(\) ]+? (?<nome>\w+)\(", RegexOptions.Compiled);

    [Fact]
    public void TC_2A_48_licensing_nao_referencia_escrita_de_vagas_politica_guarda_de_admissao_nem_gate()
    {
        var arquivos = ArquivosDeLicensing();
        Assert.True(arquivos.Count >= 12, "o conjunto varrido não pode ser vazio");
        var proibidos = new[] { "TenantUserPolicy", "ITenantUserPolicyService", "UserAdmissionGuard", "IUserAdminStore", "ITenantOperationGate", "SetPolicyAsync", "ChangePolicyAsync", "EnsurePolicyAsync", "TenantStatus." };
        foreach (var arquivo in arquivos)
        {
            var fonte = File.ReadAllText(arquivo);
            foreach (var p in proibidos)
            {
                Assert.False(fonte.Contains(p, StringComparison.Ordinal), $"{Path.GetFileName(arquivo)} referencia {p}");
            }
        }

        // Controle positivo: a varredura enxerga a palavra num arquivo que a tem.
        Assert.Contains("IUserAdminStore", File.ReadAllText(Path.Combine(Core, "Application", "CommercialAccessTransitionService.cs")), StringComparison.Ordinal);
    }

    [Fact]
    public void TC_2A_49_sem_double_nem_float_no_codigo_comercial()
    {
        var tipoFlutuante = new Regex(@"\b(double|float|Double|Single)\b", RegexOptions.Compiled);
        var arquivos = ArquivosDeLicensing();
        Assert.NotEmpty(arquivos);
        foreach (var arquivo in arquivos)
        {
            foreach (var linha in File.ReadAllLines(arquivo).Where(l => !l.TrimStart().StartsWith("//", StringComparison.Ordinal)))
            {
                Assert.False(tipoFlutuante.IsMatch(linha), $"{Path.GetFileName(arquivo)}: {linha.Trim()}");
            }
        }

        Assert.Matches(tipoFlutuante, "var x = (double)y;"); // controle positivo
    }

    private static readonly IReadOnlyDictionary<string, (string[] Escrita, string[] Leitura)> Classificacao = new Dictionary<string, (string[], string[])>
    {
        ["PriceTableService.cs"] = (
            new[] { "CreateAsync", "UpdateAsync", "SetDefaultAsync", "ArchiveAsync", "CreateVersionAsync", "UpdateDraftAsync", "DeleteDraftAsync", "PublishAsync" },
            new[] { "ListAsync", "GetAsync", "VerifyIntegrityAsync", "ValidateAsync", "GetReasonsAsync" }),
        ["ContractPreparationService.cs"] = (
            new[] { "PrepareAsync", "ChangeAsync", "DiscardAsync", "RegisterConditionAsync", "ScheduleConditionEndAsync", "CancelConditionAsync" },
            new[] { "GetAsync", "GetHistoryAsync" }),
        ["CommercialSimulationService.cs"] = (
            Array.Empty<string>(),
            new[] { "QuoteAsync", "ExpansionAsync", "ReductionAsync", "ReadjustmentAsync" }),
    };

    /// <summary>Públicos auxiliares SEM acesso a dados de escrita: resolução da empresa (leitura do Tenancy antes da trava), catálogo estático, mapeamento e regras puras.</summary>
    private static readonly HashSet<string> Auxiliares = new(StringComparer.Ordinal) { "ResolveAsync", "ReasonCatalog", "ParseBands", "CurrentVersion", "ToView" };

    [Fact]
    public void TC_2A_52_e_81_todo_metodo_publico_comercial_e_classificado_e_passa_pela_autoridade()
    {
        var contados = 0;
        foreach (var (arquivo, (escrita, leitura)) in Classificacao)
        {
            var corpos = Corpos(File.ReadAllText(Path.Combine(Core, "Application", "Licensing", arquivo)));
            Assert.NotEmpty(corpos);
            foreach (var (nome, corpo) in corpos)
            {
                if (Auxiliares.Contains(nome))
                {
                    continue;
                }

                contados++;
                if (escrita.Contains(nome))
                {
                    Assert.True(corpo.Contains("_authority.RunAsync(", StringComparison.Ordinal) || corpo.Contains("WriteAsync(", StringComparison.Ordinal), $"{arquivo}.{nome} grava sem passar pela autoridade sob a trava");
                }
                else if (leitura.Contains(nome))
                {
                    Assert.True(corpo.Contains("_authority.RequireAsync(", StringComparison.Ordinal), $"{arquivo}.{nome} lê sem autorizar na borda");
                    Assert.DoesNotContain("SaveChangesAsync", corpo, StringComparison.Ordinal);
                }
                else
                {
                    Assert.Fail($"{arquivo}.{nome}: método público comercial NÃO classificado (escrita sob a trava ou leitura).");
                }
            }

            Assert.All(escrita.Concat(leitura), m => Assert.True(corpos.ContainsKey(m), $"{arquivo}.{m} não encontrado"));
        }

        Assert.True(contados >= 25);

        // O WriteAsync interno do serviço de tabelas usa a autoridade com a permissão de gestão.
        var tabelas = File.ReadAllText(Path.Combine(Core, "Application", "Licensing", "PriceTableService.cs"));
        Assert.Contains("_authority.RunAsync(Permission.PlatformPriceTableManage", tabelas, StringComparison.Ordinal);
    }

    [Fact]
    public void TC_2A_72_inventario_quem_muda_autoridade_de_operador_toma_a_trava_exclusiva_e_a_comercial_e_compartilhada_na_mesma_chave()
    {
        var operadores = Corpos(File.ReadAllText(Path.Combine(Core, "Application", "PlatformOperatorService.cs")));
        var mutantes = new[] { "AdmitAsync", "IssueAccessAsync", "RevokeSessionsAsync", "UpdateProfileAsync", "DeactivateAsync", "ReactivateAsync", "SetRoleAsync", "SetOverrideAsync", "RemoveOverrideAsync", "ResetOverridesAsync", "ProvisionFirstPlatformAdministratorAsync" };
        foreach (var m in mutantes)
        {
            Assert.True(operadores.TryGetValue(m, out var corpo), $"{m} não encontrado");
            Assert.True(corpo!.Contains("ExclusiveAsync(", StringComparison.Ordinal) || corpo.Contains("RunExclusiveAsync(", StringComparison.Ordinal), $"PlatformOperatorService.{m} muda autoridade sem a trava exclusiva");
        }

        // Todo público de PlatformOperatorService está no inventário (mutante) ou é consulta/regra conhecida.
        var conhecidos = mutantes.Concat(new[] { "ListAsync", "RequireCanListRolesAsync", "GetAsync", "IsUsableAdministrator" }).ToHashSet(StringComparer.Ordinal);
        Assert.All(operadores.Keys, k => Assert.True(conhecidos.Contains(k), $"PlatformOperatorService.{k} não classificado no inventário de autoridade"));

        var transicao = Corpos(File.ReadAllText(Path.Combine(Core, "Application", "CommercialAccessTransitionService.cs")));
        Assert.Contains("_store.RunExclusiveAsync(", transicao["ApproveAsync"], StringComparison.Ordinal);

        var exclusiva = File.ReadAllText(Path.Combine(Infra, "UserAdminStore.cs"));
        var compartilhada = File.ReadAllText(Path.Combine(Infra, "LicensingStore.cs"));
        Assert.Contains("pg_advisory_xact_lock(hashtextextended(", exclusiva, StringComparison.Ordinal);
        Assert.Contains("UserAdmissionLock.KeyFor(", exclusiva, StringComparison.Ordinal);
        Assert.Contains("pg_advisory_xact_lock_shared(hashtextextended(", compartilhada, StringComparison.Ordinal);
        Assert.Contains("UserAdmissionLock.KeyFor(", compartilhada, StringComparison.Ordinal);
        Assert.DoesNotContain("pg_advisory_xact_lock(hashtextextended(", compartilhada, StringComparison.Ordinal); // nunca exclusiva
    }

    /// <summary>
    /// R1 (Prompt 07, H17/H21) — garantia DEFENSIVA da autorização administrativa consolidada: toda operação de operador que muda autoridade confere, DENTRO da trava, a autoridade RELIDA do responsável (e não só o
    /// contexto da requisição), e as que mudam permissões conferem o RESULTADO. O contexto da requisição só é consultado na borda (<c>RequirePlatformAsync</c>) e na interseção (<c>HasAuthority</c>).
    /// </summary>
    [Fact]
    public void R1_operacoes_de_operador_conferem_a_autoridade_relida_sob_a_trava_e_o_resultado_das_permissoes()
    {
        var fonte = File.ReadAllText(Path.Combine(Core, "Application", "PlatformOperatorService.cs"));
        var operadores = Corpos(fonte);
        var sobreOAlvo = new[] { "IssueAccessAsync", "RevokeSessionsAsync", "UpdateProfileAsync", "DeactivateAsync", "ReactivateAsync", "SetRoleAsync", "SetOverrideAsync", "RemoveOverrideAsync", "ResetOverridesAsync" };
        foreach (var m in sobreOAlvo)
        {
            Assert.Contains("RequireAdministrableAsync(", operadores[m], StringComparison.Ordinal);
        }

        Assert.Contains("RequireFreshAuthorityAsync(contexto, Permission.PlatformOperatorManage", operadores["AdmitAsync"], StringComparison.Ordinal);
        var resultado = new Dictionary<string, string>
        {
            ["AdmitAsync"] = "RequireRoleAssignableAsync(",
            ["SetRoleAsync"] = "RequireRoleAssignableAsync(",
            ["SetOverrideAsync"] = "RequireResultCoveredAsync(",
            ["RemoveOverrideAsync"] = "RequireResultCoveredAsync(",
            ["ResetOverridesAsync"] = "RequireResultCoveredAsync(",
        };
        foreach (var (m, exigido) in resultado)
        {
            Assert.True(operadores[m].Contains(exigido, StringComparison.Ordinal), $"PlatformOperatorService.{m} muda permissões sem conferir o resultado ({exigido})");
        }

        // O contexto da requisição (que pode estar desatualizado em relação a uma revogação concorrente) só aparece na borda e na interseção — nunca como decisão isolada dentro de uma operação.
        var usos = Regex.Matches(fonte, @"contexto\.IsAllowed\(").Count;
        Assert.Equal(2, usos);
        Assert.Contains("!contexto.IsAllowed(permission, null)", fonte, StringComparison.Ordinal); // borda (RequirePlatformAsync)
        Assert.Contains("contexto.IsAllowed(permission, organizationId) && fresca.Any(", fonte, StringComparison.Ordinal); // interseção (HasAuthority)

        // A releitura usa a autoridade PERSISTIDA do responsável.
        Assert.Contains("_store.GetDetailAsync(responsavel", fonte, StringComparison.Ordinal);
    }

    /// <summary>
    /// R2 (Prompts 07 e 09, H22) — garantia DEFENSIVA da aprovação comercial pendente: só a aprovação expressa usa a porta que resolve a pendência; a marca só é ligada pela migration; as remoções comuns do store a preservam; o domínio recusa
    /// substituí-la e criá-la fora da migration.
    /// </summary>
    [Fact]
    public void R2_so_a_aprovacao_expressa_resolve_a_pendencia_comercial_e_a_restricao_individual_coexiste()
    {
        var chamadas = Directory.GetFiles(Path.Combine(RepositorioDeProjetos.Raiz, "backend"), "*.cs", SearchOption.AllDirectories)
            .Where(a => !a.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !a.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .Where(a => File.ReadAllText(a).Contains("ResolveCommercialApprovalAsync(", StringComparison.Ordinal))
            .Select(Path.GetFileName)
            .OrderBy(n => n, StringComparer.Ordinal)
            .ToList();
        Assert.Equal(new[] { "CommercialAccessTransitionService.cs", "UserAdminPorts.cs", "UserAdminStore.cs" }, chamadas); // uso, declaração e implementação

        // A marca de pendência só é gravada pelas migrations (nenhuma escrita da aplicação a liga) e só é desligada pela aprovação expressa.
        var codigo = Directory.GetFiles(Path.Combine(RepositorioDeProjetos.Raiz, "backend"), "*.cs", SearchOption.AllDirectories)
            .Where(a => !a.Contains($"{Path.DirectorySeparatorChar}bin{Path.DirectorySeparatorChar}", StringComparison.Ordinal) && !a.Contains($"{Path.DirectorySeparatorChar}obj{Path.DirectorySeparatorChar}", StringComparison.Ordinal)
                && !a.Contains($"{Path.DirectorySeparatorChar}Migrations{Path.DirectorySeparatorChar}", StringComparison.Ordinal))
            .ToList();
        var ligam = codigo.Where(a => Regex.IsMatch(File.ReadAllText(a), @"CommercialApprovalPending\s*=\s*true|commercial_approval_pending\s*=\s*TRUE")).Select(Path.GetFileName).ToList();
        Assert.Equal(new[] { "CommercialAccessTransitionSql.cs" }, ligam); // o SQL congelado usado pela migration Licensing04 (e pelos testes)
        var desligam = codigo.Where(a => File.ReadAllText(a).Contains("CommercialApprovalPending = false", StringComparison.Ordinal)).Select(Path.GetFileName).ToList();
        Assert.Equal(new[] { "UserPermissionOverride.cs" }, desligam); // só ApproveKeepingIndividualRestriction (chamada pelo store na aprovação)

        // O store: remoções comuns nunca apagam linha pendente; a restrição individual de uma linha pendente é retirada, não a linha.
        var store = File.ReadAllText(Path.Combine(Infra, "UserAdminStore.cs"));
        var remocaoEmMassa = store[store.IndexOf("public async Task<int> RemoveOverridesAsync", StringComparison.Ordinal)..store.IndexOf("public async Task ResolveCommercialApprovalAsync", StringComparison.Ordinal)];
        Assert.Contains("&& !o.CommercialApprovalPending)", remocaoEmMassa, StringComparison.Ordinal);
        Assert.Contains("o.CommercialApprovalPending && o.CreatedByUserId != null", remocaoEmMassa, StringComparison.Ordinal);
        Assert.Contains("if (item.IsCommercialApprovalPending())", store, StringComparison.Ordinal);

        // O domínio: restrição comercial sem autor não nasce pela aplicação; linha pendente não é substituída; o banco garante que pendência é sempre restrição comercial.
        var dominio = File.ReadAllText(Path.Combine(Core, "Domain", "UserPermissionOverride.cs"));
        Assert.Contains("IsCommercialTransitionShape(permission, organizationId, effect, createdByUserId)", dominio, StringComparison.Ordinal);
        Assert.Contains("if (CommercialApprovalPending)", dominio, StringComparison.Ordinal);
        var migration = Directory.GetFiles(Path.Combine(Infra, "Migrations"), "*_Licensing04CommercialApprovalPending.cs").Single();
        Assert.Contains("ck_user_permission_overrides_commercial_pending", File.ReadAllText(migration), StringComparison.Ordinal);
    }

    private static Dictionary<string, string> Corpos(string fonte)
    {
        var linhas = fonte.Split('\n');
        var resultado = new Dictionary<string, string>(StringComparer.Ordinal);
        for (var i = 0; i < linhas.Length; i++)
        {
            var casou = Assinatura.Match(linhas[i].TrimEnd('\r'));
            if (!casou.Success || linhas[i].Contains(" class ", StringComparison.Ordinal) || linhas[i].Contains(" record ", StringComparison.Ordinal))
            {
                continue;
            }

            var fim = i + 1;
            while (fim < linhas.Length && !Regex.IsMatch(linhas[fim], @"^    (?:(?:public|private|internal|protected)\b|///|\[)"))
            {
                fim++;
            }

            resultado[casou.Groups["nome"].Value] = string.Join('\n', linhas[i..fim]);
        }

        return resultado;
    }
}
