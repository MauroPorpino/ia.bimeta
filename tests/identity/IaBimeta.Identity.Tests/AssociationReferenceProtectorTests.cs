using IaBimeta.Identity.Application;

namespace IaBimeta.Identity.Tests;

/// <summary>
/// E071-18-01: a referência opaca da identidade confirmada (assinada, sem estado). Prova o que a associação exige dela: ida e volta fiel, recusa de qualquer adulteração, truncamento, lixo e vencimento (relógio controlado), chave compartilhada entre instâncias
/// e chaves inválidas recusadas. A correspondência com a pessoa efetivamente associada (e-mail atual sob a trava) é provada nos testes de integração.
/// </summary>
public class AssociationReferenceProtectorTests
{
    private static readonly DateTimeOffset Inicio = new(2026, 12, 9, 10, 0, 0, TimeSpan.Zero);
    private static readonly Guid Tenant = Guid.NewGuid();
    private static readonly Guid Ator = Guid.NewGuid();
    private static readonly Guid Organizacao = Guid.NewGuid();
    private static readonly Guid Pessoa = Guid.NewGuid();

    private static AssociationReferenceProtector Criar(RelogioManual relogio, string? chave = null, TimeSpan? validade = null) =>
        new(relogio, new IdentityOptions { AssociationReferenceKey = chave, AssociationReferenceLifetime = validade ?? TimeSpan.FromMinutes(10) });

    private static string ChaveNova() => Convert.ToBase64String(System.Security.Cryptography.RandomNumberGenerator.GetBytes(32));

    [Fact]
    public void Ida_e_volta_devolve_exatamente_o_contexto_e_o_hash_do_e_mail_confirmado()
    {
        var relogio = new RelogioManual(Inicio);
        var protetor = Criar(relogio);

        var referencia = protetor.Issue(Tenant, Ator, Organizacao, Pessoa, "pessoa@teste.local");
        var aberta = protetor.TryOpen(referencia);

        Assert.NotNull(aberta);
        Assert.Equal((Tenant, Ator, Organizacao, Pessoa), (aberta.TenantId, aberta.ActorUserId, aberta.OrganizationId, aberta.UserId));
        Assert.Equal(protetor.HashEmail("pessoa@teste.local"), aberta.EmailHash);
        Assert.NotEqual(protetor.HashEmail("outra@teste.local"), aberta.EmailHash);
        Assert.DoesNotContain("@", referencia);
        Assert.DoesNotContain("pessoa@teste.local", referencia);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("lixo")]
    [InlineData("a.b")]
    [InlineData("..")]
    public void Referencia_ausente_ou_malformada_nao_abre(string? referencia)
    {
        Assert.Null(Criar(new RelogioManual(Inicio)).TryOpen(referencia));
    }

    [Fact]
    public void Adulteracao_da_carga_ou_da_assinatura_e_o_truncamento_nao_abrem()
    {
        var protetor = Criar(new RelogioManual(Inicio));
        var referencia = protetor.Issue(Tenant, Ator, Organizacao, Pessoa, "pessoa@teste.local");
        var partes = referencia.Split('.');

        string Troca(string texto, int posicao) => texto[..posicao] + (texto[posicao] == 'A' ? 'B' : 'A') + texto[(posicao + 1)..];

        Assert.Null(protetor.TryOpen(Troca(partes[0], 5) + "." + partes[1])); // carga
        Assert.Null(protetor.TryOpen(partes[0] + "." + Troca(partes[1], 5))); // assinatura
        Assert.Null(protetor.TryOpen(referencia[..^4])); // truncada
        Assert.Null(protetor.TryOpen(partes[0])); // sem assinatura
        Assert.Null(protetor.TryOpen(partes[1] + "." + partes[0])); // partes trocadas
        Assert.Null(protetor.TryOpen(new string('A', 600))); // acima do limite
    }

    [Fact]
    public void A_referencia_vence_pelo_relogio_e_so_dentro_da_validade_abre()
    {
        var relogio = new RelogioManual(Inicio);
        var protetor = Criar(relogio, validade: TimeSpan.FromSeconds(30));
        var referencia = protetor.Issue(Tenant, Ator, Organizacao, Pessoa, "pessoa@teste.local");

        relogio.Avancar(TimeSpan.FromSeconds(29));
        Assert.NotNull(protetor.TryOpen(referencia));
        relogio.Avancar(TimeSpan.FromSeconds(2));
        Assert.Null(protetor.TryOpen(referencia));
    }

    [Fact]
    public void Chave_compartilhada_entre_instancias_aceita_e_chave_diferente_ou_sem_configuracao_em_outra_instancia_recusa()
    {
        var relogio = new RelogioManual(Inicio);
        var chave = ChaveNova();
        var instanciaA = Criar(relogio, chave);
        var instanciaB = Criar(relogio, chave);
        var outraChave = Criar(relogio, ChaveNova());
        var semChaveA = Criar(relogio);
        var semChaveB = Criar(relogio); // cada processo sem chave configurada tem a sua chave aleatória

        var referencia = instanciaA.Issue(Tenant, Ator, Organizacao, Pessoa, "pessoa@teste.local");

        Assert.NotNull(instanciaB.TryOpen(referencia));
        Assert.Null(outraChave.TryOpen(referencia)); // falha segura: nova identificação
        var semChave = semChaveA.Issue(Tenant, Ator, Organizacao, Pessoa, "pessoa@teste.local");
        Assert.NotNull(semChaveA.TryOpen(semChave));
        Assert.Null(semChaveB.TryOpen(semChave));
    }

    [Fact]
    public void O_hash_do_e_mail_e_chaveado_nao_e_o_sha256_puro_e_so_confere_com_a_mesma_chave()
    {
        var relogio = new RelogioManual(Inicio);
        var chave = ChaveNova();
        var a = Criar(relogio, chave);
        var b = Criar(relogio, chave);
        var outra = Criar(relogio, ChaveNova());
        var puro = System.Security.Cryptography.SHA256.HashData(System.Text.Encoding.UTF8.GetBytes("pessoa@teste.local"));

        Assert.NotEqual(puro, a.HashEmail("pessoa@teste.local")); // quem decodifica a referência não verifica palpites de e-mail sem a chave
        Assert.Equal(a.HashEmail("pessoa@teste.local"), b.HashEmail("pessoa@teste.local"));
        Assert.NotEqual(a.HashEmail("pessoa@teste.local"), outra.HashEmail("pessoa@teste.local"));
    }

    [Theory]
    [InlineData("nao-e-base64!!")]
    [InlineData("QUJD")] // 3 bytes: menor que 32
    public void Chave_invalida_ou_curta_e_recusada(string chave)
    {
        Assert.Throws<InvalidOperationException>(() => Criar(new RelogioManual(Inicio), chave));
    }

    [Theory]
    [InlineData("nao-e-base64!!")]
    [InlineData("QUJD")]
    public void A_validacao_da_subida_recusa_chave_invalida_ou_curta(string chave)
    {
        Assert.Throws<InvalidOperationException>(() => new IdentityOptions { AssociationReferenceKey = chave }.ValidateAssociationReference());
        new IdentityOptions().ValidateAssociationReference(); // sem chave: válido (chave por processo)
        new IdentityOptions { AssociationReferenceKey = ChaveNova() }.ValidateAssociationReference();
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(3601)]
    public void Validade_fora_de_5_segundos_a_1_hora_e_recusada(int segundos)
    {
        Assert.Throws<InvalidOperationException>(() => Criar(new RelogioManual(Inicio), validade: TimeSpan.FromSeconds(segundos)));
    }
}
