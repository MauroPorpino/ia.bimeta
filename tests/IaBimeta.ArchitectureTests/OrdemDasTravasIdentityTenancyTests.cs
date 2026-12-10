using System.Text.RegularExpressions;

namespace IaBimeta.ArchitectureTests;

/// <summary>
/// 07.1 B1, TC-17 (plano §6.2 e §6.4, G04): hoje o Identity NÃO toma a <c>StructureLock</c> (a trava estrutural do Tenancy) e o Tenancy NÃO usa a <c>UserAdmissionLock</c> (a trava de admissão do Identity). Cada módulo toma só a SUA trava, então não
/// há aresta de espera entre eles nem ordem de travas a inverter. Este teste preserva a arquitetura ATUAL; ele não proíbe uma alternativa futura DOCUMENTADA (por exemplo, a trava estrutural compartilhada do plano §6.2(b), que exigiria ADR): quem
/// a adotar altera este teste no mesmo commit do ADR. As regras negativas têm controle positivo (cada módulo usa a PRÓPRIA trava, e os conjuntos varridos não são vazios), para nunca passarem por conjunto vazio.
/// </summary>
public class OrdemDasTravasIdentityTenancyTests
{
    private static readonly Regex UsaStructureLock = new(@"\bStructureLock\b", RegexOptions.Compiled);
    private static readonly Regex UsaUserAdmissionLock = new(@"\bUserAdmissionLock\b", RegexOptions.Compiled);

    private static IReadOnlyList<string> FontesDoModulo(string modulo)
    {
        var pasta = Path.Combine(RepositorioDeProjetos.Raiz, "backend", "modules", modulo);
        var separador = Path.DirectorySeparatorChar;
        return Directory.EnumerateFiles(pasta, "*.cs", SearchOption.AllDirectories)
            .Where(f => !f.Contains($"{separador}obj{separador}") && !f.Contains($"{separador}bin{separador}"))
            .ToList();
    }

    private static IReadOnlyList<string> ArquivosQueCasam(string modulo, Regex regra) =>
        FontesDoModulo(modulo).Where(f => regra.IsMatch(File.ReadAllText(f))).Select(Path.GetFileName).Cast<string>().OrderBy(n => n, StringComparer.Ordinal).ToList();

    [Fact]
    public void Os_conjuntos_varridos_nao_sao_vazios_e_cada_projeto_do_modulo_existe()
    {
        Assert.True(FontesDoModulo("identity").Count > 20, "nenhum fonte do Identity encontrado: a varredura estaria vazia");
        Assert.True(FontesDoModulo("tenancy").Count > 20, "nenhum fonte do Tenancy encontrado: a varredura estaria vazia");

        var projetos = RepositorioDeProjetos.LerProjetos().Select(p => p.Nome).ToList();
        Assert.Contains("IaBimeta.Identity.Core", projetos);
        Assert.Contains("IaBimeta.Identity.Infrastructure", projetos);
        Assert.Contains("IaBimeta.Identity.Presentation", projetos);
        Assert.Contains("IaBimeta.Tenancy.Core", projetos);
        Assert.Contains("IaBimeta.Tenancy.Infrastructure", projetos);
    }

    [Fact]
    public void Controle_positivo_cada_modulo_usa_a_propria_trava()
    {
        Assert.Contains("UserAdminStore.cs", ArquivosQueCasam("identity", UsaUserAdmissionLock));
        Assert.Contains("StructureStore.cs", ArquivosQueCasam("tenancy", UsaStructureLock));
    }

    [Fact]
    public void Nenhum_projeto_do_Identity_usa_a_StructureLock()
    {
        Assert.Empty(ArquivosQueCasam("identity", UsaStructureLock));
    }

    [Fact]
    public void Nenhum_projeto_do_Tenancy_usa_a_UserAdmissionLock()
    {
        Assert.Empty(ArquivosQueCasam("tenancy", UsaUserAdmissionLock));
    }
}
