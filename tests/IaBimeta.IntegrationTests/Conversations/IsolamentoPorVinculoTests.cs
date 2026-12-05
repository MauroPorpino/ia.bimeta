using IaBimeta.Conversations.Contracts;
using IaBimeta.Conversations.Contracts.Queries;
using IaBimeta.SharedKernel;
using Microsoft.Extensions.DependencyInjection;

namespace IaBimeta.IntegrationTests.Conversations;

/// <summary>
/// E06-01 e E06-02 (correções da auditoria da Etapa 06), em PostgreSQL real e nos serviços reais do Conversations: os vínculos de unidade e setor RESTRINGEM a leitura de conversas, mensagens, encaminhamentos e traduções,
/// por identificador conhecido e em listagens paginadas (o filtro entra ANTES do corte da página). Quem não tem vínculo (usuário antigo, administrador geral) e o contexto de sistema continuam alcançando a organização inteira.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class IsolamentoPorVinculoTests(PostgresFixture banco)
{
    private sealed record Cena(CenarioDeConversas C, Guid UnidadeA, Guid UnidadeB, Guid SetorA1, Guid SetorA2, Guid SessaoA1, Guid SessaoA2, Guid SessaoSemSetorA, Guid SessaoB);

    private static RequestContext Usuario(CenarioDeConversas c, params StructureLink[] vinculos) =>
        new(c.Tenant.TenantId, "teste-isolamento", new ActorPrincipal(Guid.NewGuid(), Guid.NewGuid(), [new PermissionGrant(Permission.ConversationRead, c.OrganizacaoId)], null, vinculos));

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var uA = await c.CriarUnidadeAsync(c.OrganizacaoId, "Unidade A");
        var uB = await c.CriarUnidadeAsync(c.OrganizacaoId, "Unidade B");
        var a1 = await c.CriarSetorAsync(uA, "Setor A1");
        var a2 = await c.CriarSetorAsync(uA, "Setor A2");
        var canal = await c.CriarCanalAsync([uA, uB], uA);
        var sA1 = (await c.EntrarAsync("cliente-a1", "pergunta do setor A1", unidade: uA, setor: a1, canal: canal)).SessionId;
        var sA2 = (await c.EntrarAsync("cliente-a2", "pergunta do setor A2", unidade: uA, setor: a2, canal: canal)).SessionId;
        var sA0 = (await c.EntrarAsync("cliente-a0", "pergunta sem setor", unidade: uA, canal: canal)).SessionId;
        var sB = (await c.EntrarAsync("cliente-b", "pergunta privada da unidade B", unidade: uB, canal: canal)).SessionId;
        return new Cena(c, uA, uB, a1, a2, sA1, sA2, sA0, sB);
    }

    private static async Task<List<Guid>> ListarTudoAsync(CenarioDeConversas c, RequestContext contexto, int take)
    {
        var ids = new List<Guid>();
        string? cursor = null;
        var paginas = 0;
        do
        {
            var pagina = await c.ListarSessoesAsync(contexto, take, cursor);
            Assert.True(pagina.Items.Count > 0 || pagina.NextCursor is null, "uma página vazia no meio da paginação esconderia linhas por filtro posterior ao corte");
            ids.AddRange(pagina.Items.Select(s => s.Id));
            cursor = pagina.NextCursor;
            Assert.True(++paginas < 50);
        }
        while (cursor is not null);
        return ids;
    }

    [Fact]
    public async Task Usuario_restrito_a_uma_unidade_alcanca_so_ela_por_listagem_e_por_identificador_conhecido()
    {
        var s = await MontarAsync("iso-unid");
        var restrito = Usuario(s.C, new StructureLink(s.C.OrganizacaoId, s.UnidadeA, null));

        // Legítimo: a unidade autorizada, em qualquer setor dela e sem setor.
        var todas = await ListarTudoAsync(s.C, restrito, 50);
        Assert.Equal(new[] { s.SessaoA1, s.SessaoA2, s.SessaoSemSetorA }.Order(), todas.Order());
        Assert.NotNull(await s.C.SessaoAsync(s.SessaoA1, restrito));
        Assert.NotNull(await s.C.HistoricoAsync(s.SessaoA2, contexto: restrito));

        // Recusa: a outra unidade da MESMA organização, por identificador conhecido (todas as consultas por sessão).
        Assert.Null(await s.C.SessaoAsync(s.SessaoB, restrito));
        Assert.Null(await s.C.HistoricoAsync(s.SessaoB, contexto: restrito));
        Assert.Null(await s.C.RastroAsync(s.SessaoB, restrito));
        var mensagemB = (await s.C.HistoricoAsync(s.SessaoB))!.Items.First().Id;
        Assert.Null(await s.C.ComoAsync(restrito, sp => sp.GetRequiredService<IConversationQueries>().GetMessageTranslationsAsync(s.SessaoB, mensagemB)));

        // O sistema e quem não tem vínculo continuam alcançando tudo.
        Assert.Equal(4, (await ListarTudoAsync(s.C, s.C.ContextoDeSistema, 50)).Count);
        Assert.Equal(4, (await ListarTudoAsync(s.C, Usuario(s.C), 50)).Count);
        Assert.NotNull(await s.C.SessaoAsync(s.SessaoB, Usuario(s.C)));
    }

    [Fact]
    public async Task Listagem_paginada_com_vinculo_nao_vaza_nem_esconde_linhas_e_o_corte_da_pagina_e_depois_do_filtro()
    {
        var s = await MontarAsync("iso-pag");
        var canal = await s.C.CriarCanalAsync([s.UnidadeA, s.UnidadeB], s.UnidadeA);
        // Mais conversas de B (as mais recentes) do que de A: uma página de 1 só com filtro posterior viria vazia.
        for (var i = 0; i < 4; i++)
        {
            await s.C.EntrarAsync($"cliente-b-extra-{i}", "mais uma da B", unidade: s.UnidadeB, canal: canal);
        }

        var restrito = Usuario(s.C, new StructureLink(s.C.OrganizacaoId, s.UnidadeA, null));
        var paginado = await ListarTudoAsync(s.C, restrito, 1);
        Assert.Equal(new[] { s.SessaoA1, s.SessaoA2, s.SessaoSemSetorA }.Order(), paginado.Order());
        Assert.Equal(paginado.Count, paginado.Distinct().Count());
        Assert.Equal(8, (await ListarTudoAsync(s.C, s.C.ContextoDeSistema, 3)).Count);
    }

    [Fact]
    public async Task Vinculo_de_setor_nao_concede_a_unidade_inteira_nem_o_registro_sem_setor_E06_02()
    {
        var s = await MontarAsync("iso-setor");
        var noSetorA1 = Usuario(s.C, new StructureLink(s.C.OrganizacaoId, s.UnidadeA, s.SetorA1));

        Assert.Equal(new[] { s.SessaoA1 }, await ListarTudoAsync(s.C, noSetorA1, 50));
        Assert.NotNull(await s.C.SessaoAsync(s.SessaoA1, noSetorA1));
        Assert.Null(await s.C.SessaoAsync(s.SessaoA2, noSetorA1)); // outro setor da MESMA unidade
        Assert.Null(await s.C.SessaoAsync(s.SessaoSemSetorA, noSetorA1)); // registro sem setor na mesma unidade
        Assert.Null(await s.C.SessaoAsync(s.SessaoB, noSetorA1));
        Assert.Null(await s.C.HistoricoAsync(s.SessaoA2, contexto: noSetorA1));

        // Vínculos independentes se somam, sem misturar a unidade de um com o setor de outro.
        var composto = Usuario(s.C, new StructureLink(s.C.OrganizacaoId, s.UnidadeA, s.SetorA1), new StructureLink(s.C.OrganizacaoId, s.UnidadeB, null));
        Assert.Equal(new[] { s.SessaoA1, s.SessaoB }.Order(), (await ListarTudoAsync(s.C, composto, 50)).Order());
    }
}
