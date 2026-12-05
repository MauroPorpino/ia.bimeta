using System.Text.RegularExpressions;
using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;

namespace IaBimeta.Identity.Tests;

/// <summary>Decisão de 05/12/2026 (alternativa B): o motivo das confirmações sensíveis de usuário é um código predefinido por operação, validado no backend; nunca texto livre.</summary>
public class MotivosPredefinidosTests
{
    public static IEnumerable<object[]> Operacoes() => Enum.GetValues<SensitiveKind>().Select(k => new object[] { k });

    [Theory]
    [MemberData(nameof(Operacoes))]
    public void Cada_operacao_tem_uma_lista_fechada_de_codigos_curtos_compativeis_com_a_trilha(SensitiveKind operacao)
    {
        var codigos = SensitiveOperation.AllowedCodes(operacao);
        Assert.NotEmpty(codigos);
        Assert.Contains("outro", codigos);
        Assert.Equal(codigos.Count, codigos.Distinct().Count());
        Assert.All(codigos, c => Assert.Matches(new Regex("^[a-z][a-z0-9-]{1,39}$"), c));
    }

    [Theory]
    [MemberData(nameof(Operacoes))]
    public void Codigo_da_lista_e_aceito_e_devolvido_sem_alteracao(SensitiveKind operacao)
    {
        foreach (var codigo in SensitiveOperation.AllowedCodes(operacao))
        {
            Assert.Equal(codigo, SensitiveOperation.Require(true, " " + codigo + " ", operacao, reasonRequired: true));
        }
    }

    [Theory]
    [MemberData(nameof(Operacoes))]
    public void Texto_livre_codigo_inexistente_ou_de_caixa_diferente_e_recusado_mesmo_quando_o_motivo_e_opcional(SensitiveKind operacao)
    {
        foreach (var invalido in new[] { "saiu da empresa", "OUTRO", "inexistente", new string('x', 301) })
        {
            Assert.Throws<IdentityValidationException>(() => SensitiveOperation.Require(true, invalido, operacao, reasonRequired: false));
        }
    }

    [Theory]
    [MemberData(nameof(Operacoes))]
    public void Obrigatoriedade_e_confirmacao(SensitiveKind operacao)
    {
        Assert.Throws<IdentityValidationException>(() => SensitiveOperation.Require(true, null, operacao, reasonRequired: true));
        Assert.Throws<IdentityValidationException>(() => SensitiveOperation.Require(true, "   ", operacao, reasonRequired: true));
        Assert.Null(SensitiveOperation.Require(true, null, operacao, reasonRequired: false));
        Assert.Throws<IdentityValidationException>(() => SensitiveOperation.Require(false, "outro", operacao, reasonRequired: true));
    }

    [Fact]
    public void Um_codigo_de_outra_operacao_e_recusado()
    {
        Assert.Throws<IdentityValidationException>(() => SensitiveOperation.Require(true, "aparelho-perdido", SensitiveKind.Deactivate, reasonRequired: true));
        Assert.Throws<IdentityValidationException>(() => SensitiveOperation.Require(true, "saiu-da-empresa", SensitiveKind.Sessions, reasonRequired: false));
    }
}
