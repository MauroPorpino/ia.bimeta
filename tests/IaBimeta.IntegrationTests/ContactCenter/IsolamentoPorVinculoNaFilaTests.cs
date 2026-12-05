using IaBimeta.Identity.Domain;
using IaBimeta.IntegrationTests.Conversations;
using IaBimeta.SharedKernel;

namespace IaBimeta.IntegrationTests.ContactCenter;

/// <summary>
/// Validação complementar da Etapa 06 (E06-01), PostgreSQL real e filas EFETIVAMENTE populadas: a listagem do ContactCenter, a consulta direta por identificador, o histórico, a conversa e as mensagens de um item respeitam os
/// vínculos de unidade e setor do usuário. O filtro entra antes do corte da página: com os itens mais antigos (que a fila entrega primeiro) na unidade que o usuário NÃO alcança, uma página de 2 ainda traz os 2 da unidade dele.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class IsolamentoPorVinculoNaFilaTests(PostgresFixture banco)
{
    private sealed record Cena(CenarioDeConversas C, Guid UnidadeA, Guid UnidadeB, Guid SetorA1, Guid[] ItensB, Guid ItemA1, Guid ItemA2, Guid ItemSemSetorA, Agente Supervisor);

    private static RequestContext ComVinculos(RequestContext origem, params StructureLink[] vinculos) =>
        new(origem.TenantId, "teste-vinculos", new ActorPrincipal(origem.Principal!.UserId, origem.Principal.SessionId, origem.Principal.Grants, null, vinculos));

    private async Task<Cena> MontarAsync(string prefixo)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var uA = await c.CriarUnidadeAsync(c.OrganizacaoId, "Unidade A");
        var uB = await c.CriarUnidadeAsync(c.OrganizacaoId, "Unidade B");
        var a1 = await c.CriarSetorAsync(uA, "Setor A1");
        var a2 = await c.CriarSetorAsync(uA, "Setor A2");
        var fila = await c.CriarFilaAsync("Fila geral"); // da organização inteira: cobre todas as unidades e setores

        // Os itens da unidade B entram PRIMEIRO (a fila entrega os mais antigos primeiro): sem filtro antes do corte da página, uma página pequena viria só com eles.
        var itensB = new List<Guid>();
        for (var i = 0; i < 3; i++)
        {
            itensB.Add((await c.NaFilaAsync(await c.NovaConversaAsync(unidade: uB), fila.Id)).Id);
        }

        var itemA1 = (await c.NaFilaAsync(await c.NovaConversaAsync(unidade: uA, setor: a1), fila.Id)).Id;
        var itemA2 = (await c.NaFilaAsync(await c.NovaConversaAsync(unidade: uA, setor: a2), fila.Id)).Id;
        var itemSemSetor = (await c.NaFilaAsync(await c.NovaConversaAsync(unidade: uA), fila.Id)).Id;
        var supervisor = await c.NovoAgenteAsync(banco, papel: Role.OrganizationAdmin);
        return new Cena(c, uA, uB, a1, [.. itensB], itemA1, itemA2, itemSemSetor, supervisor);
    }

    [Fact]
    public async Task Listagem_de_itens_com_vinculo_de_unidade_so_traz_a_unidade_e_o_corte_da_pagina_vem_depois_do_filtro()
    {
        var s = await MontarAsync("fila-unid");
        var restrito = ComVinculos(s.Supervisor.Contexto, new StructureLink(s.C.OrganizacaoId, s.UnidadeA, null));

        // Sem vínculo (usuário antigo): a organização inteira, como antes (6 itens).
        Assert.Equal(6, (await s.C.ItensAsync(s.Supervisor.Contexto)).Count);

        var todos = await s.C.ItensAsync(restrito);
        Assert.Equal(new[] { s.ItemA1, s.ItemA2, s.ItemSemSetorA }.Order(), todos.Select(i => i.Id).Order());

        // Página de 2: os itens da B (os mais antigos) NÃO ocupam a página; ela vem cheia com 2 da unidade do usuário.
        var pagina = await s.C.ItensAsync(restrito, take: 2);
        Assert.Equal(2, pagina.Count);
        Assert.All(pagina, i => Assert.DoesNotContain(i.Id, s.ItensB));
        Assert.All(pagina, i => Assert.Equal(s.UnidadeA, i.BusinessUnitId));
    }

    [Fact]
    public async Task Consulta_direta_historico_conversa_e_mensagens_de_item_de_outra_unidade_respondem_como_inexistentes()
    {
        var s = await MontarAsync("fila-direta");
        var restrito = ComVinculos(s.Supervisor.Contexto, new StructureLink(s.C.OrganizacaoId, s.UnidadeA, null));
        var itemB = s.ItensB[0];

        // A unidade autorizada: tudo acessível.
        Assert.NotNull(await s.C.ItemAsync(s.ItemA1, restrito));
        Assert.NotNull(await s.C.HistoricoDoItemAsync(s.ItemA1, restrito));
        Assert.NotNull(await s.C.ConversaDoItemAsync(s.ItemA1, restrito));
        Assert.NotNull(await s.C.MensagensDoItemAsync(s.ItemA1, restrito));

        // Outra unidade da MESMA organização: por identificador conhecido, nada (nem metadado, nem conversa, nem mensagens).
        Assert.Null(await s.C.ItemAsync(itemB, restrito));
        Assert.Null(await s.C.HistoricoDoItemAsync(itemB, restrito));
        Assert.Null(await s.C.ConversaDoItemAsync(itemB, restrito));
        Assert.Null(await s.C.MensagensDoItemAsync(itemB, restrito));

        // Quem não tem vínculo continua alcançando.
        Assert.NotNull(await s.C.ItemAsync(itemB, s.Supervisor.Contexto));
        Assert.NotNull(await s.C.MensagensDoItemAsync(itemB, s.Supervisor.Contexto));
    }

    [Fact]
    public async Task Vinculo_de_setor_nao_concede_a_unidade_inteira_na_fila_E06_02()
    {
        var s = await MontarAsync("fila-setor");
        var noSetor = ComVinculos(s.Supervisor.Contexto, new StructureLink(s.C.OrganizacaoId, s.UnidadeA, s.SetorA1));

        Assert.Equal(new[] { s.ItemA1 }, (await s.C.ItensAsync(noSetor)).Select(i => i.Id).ToArray());
        Assert.NotNull(await s.C.ItemAsync(s.ItemA1, noSetor));
        Assert.Null(await s.C.ItemAsync(s.ItemA2, noSetor)); // outro setor da mesma unidade
        Assert.Null(await s.C.ItemAsync(s.ItemSemSetorA, noSetor)); // item sem setor na mesma unidade
        Assert.Null(await s.C.MensagensDoItemAsync(s.ItemA2, noSetor));
        Assert.Null(await s.C.ConversaDoItemAsync(s.ItemSemSetorA, noSetor));
    }
}
