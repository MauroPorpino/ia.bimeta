using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Domain;

namespace IaBimeta.Tenancy.Tests;

/// <summary>Etapa 06, decisões 02 e 03: validação cadastral (CNPJ numérico e alfanumérico, identificação estrangeira, fuso) e o modelo flexível (setor direto na organização, situação cadastral).</summary>
public sealed class StructureRulesTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly DateTimeOffset Agora = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    // Gera um CNPJ (numérico ou alfanumérico) com os dígitos verificadores corretos, pelo algoritmo oficial (valor = ASCII - 48).
    private static string Cnpj(string raiz12)
    {
        static int Dv(string s, int[] pesos)
        {
            var soma = 0;
            for (var i = 0; i < pesos.Length; i++)
            {
                soma += (s[i] - '0') * pesos[i];
            }

            var resto = soma % 11;
            return resto < 2 ? 0 : 11 - resto;
        }

        var d1 = Dv(raiz12, [5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]);
        var com1 = raiz12 + d1;
        var d2 = Dv(com1, [6, 5, 4, 3, 2, 9, 8, 7, 6, 5, 4, 3, 2]);
        return com1 + d2;
    }

    [Theory]
    [InlineData("11.222.333/0001-81")]
    [InlineData("11222333000181")]
    public void Cnpj_numerico_valido_e_normalizado(string valor) =>
        Assert.Equal("11222333000181", StructureRules.NormalizeTaxId(valor, "BR"));

    [Fact]
    public void Cnpj_alfanumerico_valido_e_aceito_com_ou_sem_mascara()
    {
        var cnpj = Cnpj("12ABC34501DE");
        Assert.True(StructureRules.IsValidCnpj(cnpj));
        Assert.Equal(cnpj, StructureRules.NormalizeTaxId(cnpj.ToLowerInvariant(), "BR"));
        Assert.Equal(cnpj, StructureRules.NormalizeTaxId($"{cnpj[..2]}.{cnpj[2..5]}.{cnpj[5..8]}/{cnpj[8..12]}-{cnpj[12..]}", "BR"));
    }

    [Theory]
    [InlineData("11222333000182")] // dígito verificador errado
    [InlineData("00000000000000")] // todos iguais
    [InlineData("123")]
    [InlineData("1122233300018A")] // letra no dígito verificador
    public void Cnpj_invalido_e_recusado(string valor) =>
        Assert.Throws<TenancyValidationException>(() => StructureRules.NormalizeTaxId(valor, "BR"));

    [Fact]
    public void Identificacao_fiscal_estrangeira_e_texto_livre_e_vazio_significa_nao_informada()
    {
        Assert.Equal("30-12345678-9", StructureRules.NormalizeTaxId(" 30-12345678-9 ", "AR"));
        Assert.Null(StructureRules.NormalizeTaxId("   ", "BR"));
        Assert.Null(StructureRules.NormalizeTaxId(null, "AR"));
        Assert.Throws<TenancyValidationException>(() => StructureRules.NormalizeTaxId(new string('x', StructureRules.TaxIdMaxLength + 1), "AR"));
    }

    [Fact]
    public void Pais_e_fuso_sao_validados()
    {
        Assert.Equal("BR", StructureRules.RequireCountry(" br "));
        Assert.Throws<TenancyValidationException>(() => StructureRules.RequireCountry("BRA"));
        Assert.Equal("America/Sao_Paulo", StructureRules.RequireTimeZone("America/Sao_Paulo"));
        Assert.Throws<TenancyValidationException>(() => StructureRules.RequireTimeZone("Marte/Olympus"));
        Assert.Null(StructureRules.OptionalTimeZone(null));
    }

    [Fact]
    public void Organizacao_nasce_ativa_com_pais_e_fuso_padrao_e_o_cnpj_nunca_muda_o_identificador()
    {
        var org = Organization.Create(Tenant, "Matriz Ltda", Agora);
        var id = org.Id;
        Assert.True(org.IsActive);
        Assert.Equal("BR", org.Country);
        Assert.Equal("America/Sao_Paulo", org.TimeZone);

        org.UpdateDetails("Matriz Ltda", "Matriz Comércio Ltda", null, "11222333000181", "BR", "America/Manaus", null, "contato@matriz.com.br", null);
        org.UpdateDetails("Matriz Ltda", null, null, "11.222.333/0001-81", "BR", "America/Manaus", null, null, null);
        Assert.Equal(id, org.Id);
        Assert.Equal("11222333000181", org.TaxId);
    }

    [Fact]
    public void Setor_pode_ser_direto_na_organizacao_e_a_unidade_e_opcional()
    {
        var org = Guid.NewGuid();
        var direto = Department.Create(Tenant, org, null, "Financeiro", Agora);
        Assert.Null(direto.BusinessUnitId);
        Assert.Equal(org, direto.OrganizationId);
        Assert.Equal(DepartmentCoverageMode.Own, direto.Coverage);

        Assert.Throws<TenancyValidationException>(() => Department.Create(Tenant, Guid.Empty, null, "X", Agora));
    }

    [Fact]
    public void Unidade_tem_tipo_opcional_e_fuso_proprio_opcional()
    {
        var org = Organization.Create(Tenant, "Org", Agora);
        var unidade = BusinessUnit.Create(Tenant, org.Id, "Loja Centro", BusinessUnitKind.Unspecified, Agora);
        Assert.Equal(BusinessUnitKind.Unspecified, unidade.Kind);
        Assert.Null(unidade.TimeZone);

        unidade.UpdateDetails("Loja Centro", BusinessUnitKind.Store, null, org.Country, null, null, null, "America/Fortaleza");
        Assert.Equal(BusinessUnitKind.Store, unidade.Kind);
        Assert.Equal("America/Fortaleza", unidade.TimeZone);
    }

    [Fact]
    public void Mudar_a_situacao_registra_o_corte_de_reativacao_so_ao_reativar_e_e_idempotente()
    {
        var org = Organization.Create(Tenant, "Org", Agora);
        Assert.False(org.SetActive(true, Agora.AddHours(1)));
        Assert.Null(org.ReactivatedAt);

        Assert.True(org.SetActive(false, Agora.AddHours(2)));
        Assert.False(org.IsActive);
        Assert.Null(org.ReactivatedAt);

        Assert.True(org.SetActive(true, Agora.AddHours(3)));
        Assert.Equal(Agora.AddHours(3), org.ReactivatedAt);
    }
}
