using System.Net;
using IaBimeta.Conversations.Application;
using IaBimeta.Conversations.Contracts;
using IaBimeta.Conversations.Contracts.Commands;
using IaBimeta.IntegrationTests.Api;
using IaBimeta.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace IaBimeta.IntegrationTests.Conversations;

/// <summary>
/// R4-06 (quarta auditoria, 01/12/2026): com o contexto estrutural do atendimento já inativo, o conteúdo do arquivo NÃO é entregue ao verificador (ClamAV): a verificação PRÉVIA recusa antes da inspeção; a verificação FINAL, sob a trava estrutural, depois da
/// inspeção, continua valendo (a inativação durante a inspeção é recusada ali) e não deixa mensagem, evento, objeto armazenado nem reserva de cota. Verificador SIMULADO (espião): nenhum ClamAV, nenhuma chamada externa.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class VerificacaoDeArquivoAposRecusaEstruturalTests(PostgresFixture banco)
{
    /// <summary>Espião: conta as chamadas e pode executar uma ação DURANTE a inspeção (por exemplo, inativar a estrutura).</summary>
    private sealed class VerificadorEspiao : IAttachmentScanner
    {
        private int _chamadas;

        public int Chamadas => Volatile.Read(ref _chamadas);

        public Func<Task>? DuranteAInspecao { get; set; }

        public async Task<ScanVerdict> ScanAsync(MessageKind kind, string mimeType, ReadOnlyMemory<byte> content, CancellationToken cancellationToken)
        {
            Interlocked.Increment(ref _chamadas);
            if (DuranteAInspecao is { } acao)
            {
                await acao();
            }

            return ScanVerdict.Clean;
        }
    }

    private async Task<(CenarioDeConversas C, ApiServer Api, string Admin, Guid Sessao, Guid Autor)> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        _ = await banco.CriarOrganizacaoAsync(c.Tenant, "Organização B " + prefixo); // a organização do atendimento nunca é a última ativa
        var api = await ApiServer.StartAsync("Development", ApiServer.ConfiguracaoDeDesenvolvimento(cabecalhoHabilitado: false));
        var admin = await api.LoginAsync(await banco.CriarAdministradorDoTenantAsync(c.Tenant));
        var (sessao, autor) = await AnexosDeTeste.HumanoAsync(c);
        return (c, api, admin, sessao, autor);
    }

    private static async Task AlterarOrganizacaoAsync(ApiServer api, string admin, Guid org, bool ativa)
    {
        using var r = await api.EnviarAsync(admin, HttpMethod.Post, $"/organizations/{org}/status", new { active = ativa, reason = "R4-06", confirmed = true });
        Assert.Equal(HttpStatusCode.NoContent, r.StatusCode);
    }

    [Fact]
    public async Task Contexto_ja_inativo_recusa_antes_do_verificador_e_ativo_aciona_o_verificador_normalmente()
    {
        var (c, api, admin, sessao, autor) = await MontarAsync("r406-previa");
        await using var servidor = api;
        await using var anexos = new AnexosDeTeste(banco);
        var espiao = new VerificadorEspiao();
        var k = anexos.Criar(verificador: espiao);

        // Contexto ativo: o verificador é acionado e o arquivo é aceito.
        var ativo = await anexos.EnviarArquivoAsync(k, c, sessao, autor);
        Assert.Equal(RegisterHumanReplyOutcome.Applied, ativo.Outcome);
        Assert.Equal(1, espiao.Chamadas);
        var objetosAntes = AnexosDeTeste.Objetos(k, c);

        // Contexto inativo: recusa ANTES da inspeção (o conteúdo não chega ao verificador), sem mensagem nova e sem objeto novo.
        await AlterarOrganizacaoAsync(api, admin, c.OrganizacaoId, false);
        var recusada = await anexos.EnviarArquivoAsync(k, c, sessao, autor);
        Assert.Equal(RegisterHumanReplyOutcome.StructureNotOperational, recusada.Outcome);
        Assert.Equal(1, espiao.Chamadas); // nenhuma chamada nova ao verificador
        Assert.Equal(objetosAntes, AnexosDeTeste.Objetos(k, c));
        Assert.Equal(1, (await c.HistoricoAsync(sessao, 100))!.Items.Count(m => m.Author == MessageAuthor.Human));

        // Reativado, volta a verificar e aceitar.
        await AlterarOrganizacaoAsync(api, admin, c.OrganizacaoId, true);
        Assert.Equal(RegisterHumanReplyOutcome.Applied, (await anexos.EnviarArquivoAsync(k, c, sessao, autor)).Outcome);
        Assert.Equal(2, espiao.Chamadas);
    }

    [Fact]
    public async Task Inativacao_durante_a_inspecao_e_recusada_na_verificacao_final_sem_mensagem_evento_objeto_nem_cota()
    {
        var (c, api, admin, sessao, autor) = await MontarAsync("r406-final");
        await using var servidor = api;
        await using var anexos = new AnexosDeTeste(banco);
        var espiao = new VerificadorEspiao { DuranteAInspecao = () => AlterarOrganizacaoAsync(api, admin, c.OrganizacaoId, false) };
        var k = anexos.Criar(verificador: espiao);
        var eventosAntes = c.TotalDeEventosDoTenant;

        // A verificação prévia passou (contexto ativo); durante a inspeção a estrutura é inativada; a verificação FINAL, sob a trava, recusa.
        var resultado = await anexos.EnviarArquivoAsync(k, c, sessao, autor);

        Assert.Equal(RegisterHumanReplyOutcome.StructureNotOperational, resultado.Outcome);
        Assert.Equal(1, espiao.Chamadas);
        Assert.Equal(0, AnexosDeTeste.Objetos(k, c)); // nenhum objeto armazenado
        Assert.Equal(0, (await c.HistoricoAsync(sessao, 100))!.Items.Count(m => m.Author == MessageAuthor.Human)); // nenhuma mensagem oficial
        Assert.Equal(eventosAntes, c.TotalDeEventosDoTenant); // nenhum evento de solicitação de envio

        // Nenhuma reserva de cota ficou: com a cota no limite mínimo e o contexto reativado, o mesmo arquivo cabe (a cota só conta o que foi gravado).
        await AlterarOrganizacaoAsync(api, admin, c.OrganizacaoId, true);
        espiao.DuranteAInspecao = null;
        Assert.Equal(RegisterHumanReplyOutcome.Applied, (await anexos.EnviarArquivoAsync(k, c, sessao, autor)).Outcome);
        Assert.Equal(1, AnexosDeTeste.Objetos(k, c));
    }
}
