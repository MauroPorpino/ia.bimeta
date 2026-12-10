using System.Text.RegularExpressions;

namespace IaBimeta.ArchitectureTests;

/// <summary>
/// 07.1 B2, TC-16: TODA operação do Identity que cria, concede, altera ou revoga acesso de usuário decide DENTRO da seção exclusiva (<c>RunExclusiveAsync</c>: transação e trava de admissão do tenant) com a autoridade de quem a faz RELIDA lá
/// (<c>RefreshAuthorityAsync</c>, ou <c>RevalidateAdmissionAuthorityAsync</c> na admissão). O teste varre o fonte dos serviços de aplicação: cada método público assíncrono é CLASSIFICADO (de escrita, de leitura ou fora do escopo, com o motivo), e um método
/// novo, de qualquer tipo, que não esteja classificado FALHA, para que ninguém acrescente uma operação sem passar por esta decisão. As regras negativas têm controle positivo (a lista de escrita não é vazia, cada corpo foi encontrado e a varredura
/// enxerga as palavras que procura num serviço que as tem), para nunca passarem por conjunto vazio. É uma verificação ESTRUTURAL do fonte: a prova de comportamento está nos testes de integração da trava (B1 e B2).
/// </summary>
public class OperacoesDeUsuarioExigemAutoridadeSobATravaTests
{
    private static readonly Regex Assinatura = new(@"^    public (?:static )?(?:async )?[\w<>\?,\[\] ]+? (?<nome>\w+)\(", RegexOptions.Compiled);
    // O corpo de um método termina no PRÓXIMO membro: a declaração, mas também o doc-comment (///) ou o atributo que a antecede, para que o comentário do vizinho nunca entre no corpo (e dê palavra-chave falsa).
    private static readonly Regex InicioDeMembro = new(@"^    (?:(?:public|private|internal|protected)\b|///|\[)", RegexOptions.Compiled);

    private const string Aplicacao = "backend/modules/identity/IaBimeta.Identity.Core/Application";

    private static readonly IReadOnlyDictionary<string, string[]> Escrita = new Dictionary<string, string[]>
    {
        ["UserAdminService.cs"] = new[]
        {
            "AdmitAsync", "CreateWithPasswordAsync", "ReadmitAsync", "IssueFirstAccessAsync", "CancelTokenAsync", "CancelAdmissionAsync", "UpdateProfileAsync", "DeactivateAsync", "ReactivateAsync",
            "SetRoleAsync", "RevokeRoleAsync", "SetOverrideAsync", "RemoveOverrideAsync", "ResetOverridesAsync",
        },
        ["UserStructureLinkService.cs"] = new[] { "AddAsync", "RemoveAsync" },
        ["PasswordService.cs"] = new[] { "IssueResetAsync", "RevokeUserSessionsAsync" },
    };

    /// <summary>Métodos que não administram OUTRO usuário por autoridade de um responsável: leitura, o próprio usuário, o anônimo com token, o contexto de SISTEMA (provisionamento, seed e operador), e os delegados que só repassam ao serviço acima.</summary>
    private static readonly IReadOnlyDictionary<string, string[]> ForaDoEscopo = new Dictionary<string, string[]>
    {
        ["UserAdminService.cs"] = new[]
        {
            "GetUsageAsync", "ListAsync", "GetAsync", "IsUsableAdministrator",
            "LookupForAssociationAsync", // DE-E07-A04: só LÊ (localização por e-mail completo, resposta mínima; não concede nada)
            "AssociateByReferenceAsync", // DE-E07-A04 e E071-18-01: valida a referência da identidade confirmada e DELEGA ao SetRoleAsync (classificado como escrita), que decide sob a trava com a autoridade relida
        },
        ["UserStructureLinkService.cs"] = new[] { "ListAsync" },
        ["PasswordService.cs"] = new[] { "ChangeOwnPasswordAsync", "IssueResetForOperatorAsync", "RedeemResetAsync" },
        ["UserService.cs"] = new[]
        {
            "CreateAsync", "GrantRoleAsync", "RevokeRoleAsync", // delegam ao UserAdminService (CreateWithPasswordAsync, SetRoleAsync, RevokeRoleAsync)
            "ListAsync", "GetCurrentAsync", "SetMyPreferredLocaleAsync",
            "EnsureFirstTenantAdministratorAsync", "EnsureTenantAdministratorAsync", "ProvisionFirstAdministratorAsync", // só contexto de sistema
        },
    };

    private static string Fonte(string arquivo) => File.ReadAllText(Path.Combine(RepositorioDeProjetos.Raiz, Aplicacao, arquivo));

    private static IReadOnlyDictionary<string, string> Corpos(string arquivo)
    {
        var linhas = Fonte(arquivo).Split('\n');
        var resultado = new Dictionary<string, string>();
        for (var i = 0; i < linhas.Length; i++)
        {
            var casou = Assinatura.Match(linhas[i].TrimEnd('\r'));
            if (!casou.Success)
            {
                continue;
            }

            var fim = i + 1;
            while (fim < linhas.Length && !InicioDeMembro.IsMatch(linhas[fim]))
            {
                fim++;
            }

            resultado[casou.Groups["nome"].Value] = string.Join('\n', linhas[i..fim]);
        }

        return resultado;
    }

    /// <summary>O membro inteiro: da linha da assinatura até o próximo membro (declaração, doc-comment ou atributo), por POSIÇÃO.</summary>
    private static string CorpoDoMembro(string fonte, string inicioDaAssinatura)
    {
        var linhas = fonte.Split('\n');
        var i = Array.FindIndex(linhas, l => l.StartsWith(inicioDaAssinatura, StringComparison.Ordinal));
        Assert.True(i >= 0, $"membro não encontrado: {inicioDaAssinatura}");
        var fim = i + 1;
        while (fim < linhas.Length && !InicioDeMembro.IsMatch(linhas[fim]))
        {
            fim++;
        }

        return string.Join('\n', linhas[i..fim]);
    }

    /// <summary>Remove os comentários de linha (// e ///), para que texto de comentário nunca satisfaça nem quebre uma verificação do código.</summary>
    private static string SemComentarios(string codigo) => string.Join('\n', codigo.Split('\n').Select(l => Regex.Replace(l, @"//.*$", string.Empty)));

    [Fact]
    public void A_varredura_encontra_os_metodos_e_a_lista_de_escrita_nao_e_vazia()
    {
        Assert.NotEmpty(Escrita);
        Assert.All(Escrita.Values, nomes => Assert.NotEmpty(nomes));
        foreach (var (arquivo, nomes) in Escrita)
        {
            var corpos = Corpos(arquivo);
            Assert.All(nomes, nome =>
            {
                Assert.True(corpos.ContainsKey(nome), $"{arquivo}: método {nome} não encontrado na varredura");
                Assert.True(corpos[nome].Length > 200, $"{arquivo}: corpo de {nome} curto demais para ser o método (varredura quebrada)");
            });
        }

        // O recorte do corpo para antes do doc-comment do próximo membro: nenhum corpo carrega comentário de documentação de outro método.
        foreach (var arquivo in Escrita.Keys)
        {
            Assert.All(Corpos(arquivo), par => Assert.DoesNotContain("    /// <", par.Value));
        }

        // Controle positivo: a varredura enxerga a seção exclusiva e a releitura da autoridade onde elas existem.
        Assert.Contains("RunExclusiveAsync", Corpos("UserAdminService.cs")["DeactivateAsync"]);
        Assert.Contains("RefreshAuthorityAsync", Corpos("UserAdminService.cs")["DeactivateAsync"]);
    }

    [Fact]
    public void Toda_operacao_de_escrita_decide_dentro_da_secao_exclusiva_com_a_autoridade_relida_la()
    {
        foreach (var (arquivo, nomes) in Escrita)
        {
            var corpos = Corpos(arquivo);
            foreach (var nome in nomes)
            {
                var corpo = corpos[nome];
                Assert.True(corpo.Contains("RunExclusiveAsync", StringComparison.Ordinal), $"{arquivo}.{nome}: não roda dentro da seção exclusiva (transação + trava de admissão)");
                Assert.True(
                    corpo.Contains("RefreshAuthorityAsync", StringComparison.Ordinal) || corpo.Contains("RevalidateAdmissionAuthorityAsync", StringComparison.Ordinal),
                    $"{arquivo}.{nome}: não relê a autoridade de quem opera sob a trava");
            }
        }
    }

    [Fact]
    public void Toda_operacao_de_escrita_com_alvo_exige_que_o_alvo_seja_administravel_ou_o_alcance_da_concessao()
    {
        // Operações sobre um usuário EXISTENTE passam por RequireAdministrableAsync (sem autopromoção, cobertura das permissões, alcance estrutural quando global); as de CRIAÇÃO, pelo alcance do papel e dos vínculos (RequireRoleAssignable).
        var comAlvo = new (string Arquivo, string Nome)[]
        {
            ("UserAdminService.cs", "ReadmitAsync"), ("UserAdminService.cs", "IssueFirstAccessAsync"), ("UserAdminService.cs", "CancelTokenAsync"), ("UserAdminService.cs", "CancelAdmissionAsync"), ("UserAdminService.cs", "UpdateProfileAsync"),
            ("UserAdminService.cs", "DeactivateAsync"), ("UserAdminService.cs", "ReactivateAsync"), ("UserAdminService.cs", "SetRoleAsync"), ("UserAdminService.cs", "RevokeRoleAsync"), ("UserAdminService.cs", "SetOverrideAsync"),
            ("UserAdminService.cs", "RemoveOverrideAsync"), ("UserAdminService.cs", "ResetOverridesAsync"), ("UserStructureLinkService.cs", "AddAsync"), ("UserStructureLinkService.cs", "RemoveAsync"),
            ("PasswordService.cs", "IssueResetAsync"), ("PasswordService.cs", "RevokeUserSessionsAsync"),
        };
        Assert.NotEmpty(comAlvo);
        foreach (var (arquivo, nome) in comAlvo)
        {
            Assert.Contains("RequireAdministrableAsync", Corpos(arquivo)[nome]);
        }

        foreach (var criacao in new[] { "AdmitAsync", "CreateWithPasswordAsync" })
        {
            var corpo = Corpos("UserAdminService.cs")[criacao];
            Assert.True(corpo.Contains("RequireRoleAssignableAsync", StringComparison.Ordinal) && corpo.Contains("RevalidateAdmissionAuthorityAsync", StringComparison.Ordinal), $"{criacao}: sem o alcance do papel e dos vínculos, antes e sob a trava");
        }
    }

    [Fact]
    public void As_operacoes_globais_sobre_o_usuario_exigem_o_alcance_estrutural_do_alvo()
    {
        // R5: dados, situação, token, sessões e revogação só por quem alcança TODO o acesso do alvo na organização (BL-58 incluído).
        foreach (var (arquivo, nome) in new[]
        {
            ("UserAdminService.cs", "ReadmitAsync"), ("UserAdminService.cs", "IssueFirstAccessAsync"), ("UserAdminService.cs", "CancelTokenAsync"), ("UserAdminService.cs", "CancelAdmissionAsync"),
            ("UserAdminService.cs", "UpdateProfileAsync"), ("UserAdminService.cs", "DeactivateAsync"), ("UserAdminService.cs", "ReactivateAsync"),
            ("PasswordService.cs", "IssueResetAsync"), ("PasswordService.cs", "RevokeUserSessionsAsync"),
        })
        {
            // E071-10-01: o alcance estrutural é parte da autorização GLOBAL (nenhum opcional por chamador): a operação global chama o helper sem `localOrganizationId`, e o helper o aplica sempre.
            var corpo = Corpos(arquivo)[nome];
            Assert.Contains("RequireAdministrableAsync", corpo);
            Assert.DoesNotContain("localOrganizationId:", corpo);
            Assert.DoesNotContain("structureReach", corpo);
        }

        var fonte = Fonte("UserAdminService.cs"); // o helper é interno (fora da varredura de métodos públicos): o alcance estrutural vale sempre, sem parâmetro que o desligue
        Assert.Contains("&& await HasStructureReachAsync(contexto, detalhe, cancellationToken))", fonte);
        Assert.DoesNotContain("bool structureReach", fonte);

        // E a revogação do perfil na organização e as concessões usam o alcance da concessão (RequireGrantReachAsync, direto ou por RequireRoleAssignableAsync).
        Assert.Contains("RequireGrantReachAsync", Corpos("UserAdminService.cs")["RevokeRoleAsync"]);
        Assert.Contains("RequireRoleAssignableAsync", Corpos("UserAdminService.cs")["SetRoleAsync"]);
    }

    [Fact]
    public void E071_06_03_a_classificacao_local_ou_global_e_pelo_efeito_da_operacao_e_nunca_se_perde()
    {
        // Operações que só mudam o acesso do alvo a UMA organização são LOCAIS: a autoridade exigida é sobre aquela organização (e o estado anterior e o resultante do alvo nela), não sobre as outras organizações do alvo.
        var locais = new (string Arquivo, string Nome)[]
        {
            ("UserAdminService.cs", "SetRoleAsync"), ("UserAdminService.cs", "RevokeRoleAsync"), ("UserAdminService.cs", "SetOverrideAsync"), ("UserAdminService.cs", "RemoveOverrideAsync"), ("UserAdminService.cs", "ResetOverridesAsync"),
            ("UserStructureLinkService.cs", "AddAsync"), ("UserStructureLinkService.cs", "RemoveAsync"),
        };
        Assert.NotEmpty(locais);
        foreach (var (arquivo, nome) in locais)
        {
            var corpo = Corpos(arquivo)[nome];
            Assert.True(corpo.Contains("localOrganizationId:", StringComparison.Ordinal), $"{arquivo}.{nome}: operação local sem a autoridade LOCAL (localOrganizationId) sobre o alvo: o estado anterior do alvo na organização não seria avaliado");
            Assert.False(corpo.Contains("structureReach", StringComparison.Ordinal), $"{arquivo}.{nome}: operação local não pode exigir o alcance global do alvo");
        }

        // Operações que mudam dados, situação, credenciais ou sessões do usuário são GLOBAIS (todos os contextos do alvo), qualquer que seja a rota que as chame.
        var globais = new (string Arquivo, string Nome)[]
        {
            ("UserAdminService.cs", "ReadmitAsync"), ("UserAdminService.cs", "IssueFirstAccessAsync"), ("UserAdminService.cs", "CancelTokenAsync"), ("UserAdminService.cs", "CancelAdmissionAsync"), ("UserAdminService.cs", "UpdateProfileAsync"),
            ("UserAdminService.cs", "DeactivateAsync"), ("UserAdminService.cs", "ReactivateAsync"), ("PasswordService.cs", "IssueResetAsync"), ("PasswordService.cs", "RevokeUserSessionsAsync"),
        };
        Assert.NotEmpty(globais);
        foreach (var (arquivo, nome) in globais)
        {
            Assert.False(Corpos(arquivo)[nome].Contains("localOrganizationId", StringComparison.Ordinal), $"{arquivo}.{nome}: operação global tratada como local (abriria mão da autoridade sobre os demais contextos do alvo)");
        }

        // Controle positivo: o ponto único da decisão separa as duas autoridades e avalia o estado ANTERIOR do alvo na organização (E071-06-01), com a cobertura dele ali e a permissão ali; a global segue exigindo todos os escopos.
        var fonte = Fonte("UserAdminService.cs");
        Assert.Contains("localOrganizationId is { } local", fonte);
        Assert.Contains("CoversInOrganization(contexto, detalhe, local)", fonte);
        Assert.Contains("HasPreviousReachInOrganizationAsync(contexto, detalhe, local", fonte);
        Assert.Contains("HoldsInAllScopes(contexto, permission, detalhe) && Covers(contexto, detalhe)", fonte);
    }

    [Fact]
    public void E071_08_02_toda_operacao_que_muda_permissoes_efetivas_confere_o_estado_resultante_completo_com_o_calculo_oficial()
    {
        // As operações que mudam as permissões EFETIVAS de um usuário (admissão, cadastro, concessão/troca/revogação de perfil, ajustes, remoção de ajuste, restauração do padrão) conferem os GANHOS do alvo, em qualquer escopo, contra a autoridade
        // do responsável (relida sob a trava), depois das escritas e dentro da transação. Os vínculos de estrutura e a situação cadastral não mudam permissões efetivas (só a abrangência e o acesso, já tratados).
        var comEfeito = new[] { "AdmitAsync", "CreateWithPasswordAsync", "SetRoleAsync", "RevokeRoleAsync", "SetOverrideAsync", "RemoveOverrideAsync", "ResetOverridesAsync" };
        var corpos = Corpos("UserAdminService.cs");
        Assert.NotEmpty(comEfeito);
        foreach (var nome in comEfeito)
        {
            var corpo = SemComentarios(corpos[nome]); // um comentário que cite a conferência não a substitui
            Assert.True(corpo.Contains("RequireResultantAuthorityAsync", StringComparison.Ordinal), $"UserAdminService.{nome}: muda permissões efetivas e não confere o estado resultante (E071-08-02)");
            Assert.True(corpo.IndexOf("RequireResultantAuthorityAsync", StringComparison.Ordinal) > corpo.IndexOf("RunExclusiveAsync", StringComparison.Ordinal), $"UserAdminService.{nome}: a conferência do estado resultante precisa estar DENTRO da seção exclusiva");
        }

        // A conferência usa o cálculo oficial (nunca um segundo interpretador), descarrega as pendências do DbContext, relê o alvo e compara por escopo (tenant incluído); a recusa é auditada.
        var fonte = Fonte("UserAdminService.cs");
        // O recorte é o MEMBRO inteiro (da assinatura ao próximo membro) e sem comentários: nenhuma janela fixa de caracteres.
        var helper = SemComentarios(CorpoDoMembro(fonte, "    private async Task RequireResultantAuthorityAsync"));
        Assert.True(helper.Length > 400, "recorte do helper curto demais (varredura quebrada)");
        Assert.True(helper.IndexOf("SaveChangesAsync", StringComparison.Ordinal) < helper.IndexOf("GetDetailAsync", StringComparison.Ordinal), "as pendências precisam ser descarregadas ANTES de reler o alvo");
        Assert.Contains("_audit.WriteAsync", helper);
        Assert.Contains("throw new AccessDeniedException(ganho.Permission)", helper);
        Assert.Contains("_store.SaveChangesAsync", helper);
        Assert.Contains("_store.GetDetailAsync", helper);
        Assert.Contains("EffectivePermissions.Gained(before, EffectivePermissions.Compute(", helper);
        Assert.Contains("contexto.IsAllowed(ganho.Permission, ganho.OrganizationId)", helper);
        Assert.Contains("AuditOutcome.Denied", helper);
        // E071-12-01: o ganho exige, além da posse nominal, o ALCANCE ESTRUTURAL sobre o estado resultante (tenant: o conjunto completo; só organização: as organizações afetadas). Sem estas chamadas o helper volta a conferir só a posse.
        Assert.Contains("HasStructureReachAsync", helper);
        Assert.Contains("HasStructureReachInAsync", helper);
        Assert.DoesNotContain("OrganizationsWithPermission", helper); // não enumera as organizações existentes: a cobertura de tenant vale para as futuras
        Assert.Contains("IReadOnlyList<PermissionGrant> Compute(", Fonte("EffectivePermissions.cs")); // controle positivo: o único interpretador está onde se espera
    }

    [Fact]
    public void Nenhum_metodo_publico_novo_dos_servicos_de_usuario_escapa_da_classificacao()
    {
        foreach (var arquivo in new[] { "UserAdminService.cs", "UserStructureLinkService.cs", "PasswordService.cs", "UserService.cs" })
        {
            var classificados = (Escrita.GetValueOrDefault(arquivo) ?? Array.Empty<string>()).Concat(ForaDoEscopo.GetValueOrDefault(arquivo) ?? Array.Empty<string>()).ToHashSet();
            var existentes = Corpos(arquivo).Keys.ToList();
            Assert.NotEmpty(existentes);

            var semClasse = existentes.Where(n => !classificados.Contains(n)).ToList();
            Assert.True(semClasse.Count == 0, $"{arquivo}: método(s) público(s) sem classificação (de escrita exige trava e autoridade relida; ver este teste): {string.Join(", ", semClasse)}");

            var fantasmas = classificados.Where(n => !existentes.Contains(n)).ToList();
            Assert.True(fantasmas.Count == 0, $"{arquivo}: classificação aponta método inexistente: {string.Join(", ", fantasmas)}");
        }
    }

    /// <summary>
    /// DE-E07-A04 e E071-18-01/02: a carga da pessoa SEM a regra de visibilidade da consulta ordinária existe num único caminho: a primeira associação por REFERÊNCIA da identidade confirmada. A confirmação só é informada por `AssociateByReferenceAsync`, que antes valida a
    /// referência (assinatura, validade, tenant, quem identificou, destino); sob a trava a pessoa carregada precisa ter o MESMO e-mail confirmado, estar ATIVA e sem concessão no destino; e, em QUALQUER caminho (inclusive o por identificador), a primeira concessão só vai a
    /// pessoa ATIVA. O corpo de `SetRoleAsync` segue passando pelas mesmas verificações (autoridade relida, administrável/alcance local, perfil atribuível, estado resultante, último administrador).
    /// </summary>
    [Fact]
    public void DE_E07_A04_a_carga_sem_visibilidade_so_existe_na_associacao_por_referencia_e_a_regra_do_ativo_vale_em_todo_caminho()
    {
        var admin = Fonte("UserAdminService.cs");
        Assert.Single(Regex.Matches(admin, @"confirmation:\s*confirmacao")); // um único ponto informa a confirmação
        var corpoAssociar = Corpos("UserAdminService.cs")["AssociateByReferenceAsync"];
        Assert.Contains("confirmation: confirmacao", corpoAssociar);
        Assert.Contains("TryOpen", corpoAssociar); // a pessoa é a DA REFERÊNCIA validada, nunca o e-mail resolvido de novo
        Assert.Contains("confirmacao.ActorUserId", corpoAssociar);
        Assert.Contains("confirmacao.OrganizationId", corpoAssociar);
        Assert.Contains("RefreshAuthorityAsync", corpoAssociar); // autoridade persistida relida ANTES de revelar qualquer coisa
        Assert.Contains("AuditedAccess.RequireAsync", corpoAssociar);
        Assert.DoesNotContain("FindByEmailAsync", corpoAssociar);

        var corpoLocalizar = Corpos("UserAdminService.cs")["LookupForAssociationAsync"];
        Assert.Contains("RefreshAuthorityAsync", corpoLocalizar);
        Assert.Contains("AuditedAccess.RequireAsync", corpoLocalizar);
        Assert.Contains("ConsumeLookupBudget", corpoLocalizar); // freio contra varredura
        Assert.DoesNotContain("SetRoleAsync", corpoLocalizar); // localizar nunca concede

        var inicio = admin.IndexOf("private async Task<UserDetail> LoadForFirstAssociationAsync", StringComparison.Ordinal);
        Assert.True(inicio >= 0);
        var carga = admin.Substring(inicio, Math.Min(2200, admin.Length - inicio));
        Assert.Contains("HashEmail(detalhe.User.Email)", carga); // E071-18-01: o e-mail atual ainda é o confirmado
        Assert.Contains("FixedTimeEquals", carga);
        Assert.Contains("UserStatus.Active", carga);
        Assert.Contains("detalhe.Grants.Any(g => g.OrganizationId == organizationId)", carga);

        var setRole = Corpos("UserAdminService.cs")["SetRoleAsync"];
        Assert.Contains("confirmation: confirmation", setRole);
        Assert.Contains("RequireAdministrableAsync", setRole);
        Assert.Contains("RequireRoleAssignableAsync", setRole);
        Assert.Contains("RequireResultantAuthorityAsync", setRole);
        Assert.Contains("EnsureAdministratorRemainsAsync", setRole);
        Assert.Contains("RunExclusiveAsync", setRole);
        Assert.Contains("RefreshAuthorityAsync", setRole);
        // E071-18-02: a regra do ativo vale na PRIMEIRA concessão de qualquer contrato, dentro da trava, antes de gravar.
        Assert.Contains("detalhe.User.Status != UserStatus.Active", setRole);
        Assert.Contains("UserNotEligibleForAssociationException", setRole);
        Assert.True(setRole.IndexOf("detalhe.User.Status != UserStatus.Active", StringComparison.Ordinal) < setRole.IndexOf("_grants.AddAsync", StringComparison.Ordinal));

        // Nenhum outro arquivo do módulo informa a confirmação (rotas, serviços irmãos, adaptadores).
        var raiz = Path.Combine(RepositorioDeProjetos.Raiz, "backend/modules/identity");
        var outros = Directory.EnumerateFiles(raiz, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains(Path.DirectorySeparatorChar + "obj" + Path.DirectorySeparatorChar) && !f.Contains(Path.DirectorySeparatorChar + "bin" + Path.DirectorySeparatorChar))
            .Where(f => !f.EndsWith("UserAdminService.cs", StringComparison.Ordinal) && !f.EndsWith("AssociationReferenceProtector.cs", StringComparison.Ordinal))
            .Where(f => File.ReadAllText(f).Contains("confirmation:", StringComparison.Ordinal))
            .ToList();
        Assert.Empty(outros);
        Assert.Contains(Directory.EnumerateFiles(raiz, "*.cs", SearchOption.AllDirectories), f => f.EndsWith("UserAdminEndpoints.cs", StringComparison.Ordinal)); // controle positivo: o varrido existe
    }
}
