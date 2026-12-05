using IaBimeta.ContactCenter.Application;
using IaBimeta.ContactCenter.Domain;
using IaBimeta.Identity.Domain;
using IaBimeta.IntegrationTests.Conversations;
using IaBimeta.SharedKernel;

namespace IaBimeta.IntegrationTests.ContactCenter;

/// <summary>
/// H06-FUN-01 (decisões aprovadas em 03/12/2026): o supervisor da organização (perfil Manager: <see cref="Permission.QueueRead"/> + <see cref="Permission.QueueSupervise"/>), SEM participação em fila, lê o conteúdo dos atendimentos da abrangência dele; quem participa
/// de alguma fila da organização fica restrito às filas dele; a leitura não concede intervenção; QueueRead sozinha continua sem abrir o conteúdo. PostgreSQL real.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class SupervisaoDeFilasTests(PostgresFixture banco)
{
    [Fact]
    public async Task Supervisor_da_organizacao_sem_participacao_le_o_conteudo_de_qualquer_fila_e_estado_mas_nao_opera_nem_gere()
    {
        var c = await CenarioDeConversas.CriarAsync(banco, "supsemfila");
        var filaA = await c.CriarFilaAsync("Fila A");
        var filaB = await c.CriarFilaAsync("Fila B");
        var ana = await c.AgenteNaFilaAsync(banco, filaA.Id);
        var sergio = await c.NovoAgenteAsync(banco, null, Role.Manager); // o perfil Supervisor, sem nenhuma participação em fila

        var sessaoA = (await c.EntrarAsync(ContactCenterTestSupport.Unico("contato"), texto: "Qual o preparo do exame A?")).SessionId;
        var itemA = await c.NaFilaAsync(sessaoA, filaA.Id);
        var itemB = await c.NaFilaAsync(await c.NovaConversaAsync(), filaB.Id);

        // Aguardando: lê (como o atendente da fila leria).
        Assert.Equal("Qual o preparo do exame A?", Assert.Single((await c.MensagensDoItemAsync(itemA.Id, sergio.Contexto))!.Items).Text);
        Assert.Equal(sessaoA, (await c.ConversaDoItemAsync(itemA.Id, sergio.Contexto))!.Id);

        // Assumido por outra pessoa: o conteúdo continua legível pela supervisão (o atendente comum não leria).
        await c.AssumirAsync(itemA.Id, ana.Contexto);
        Assert.Equal("Qual o preparo do exame A?", Assert.Single((await c.MensagensDoItemAsync(itemA.Id, sergio.Contexto))!.Items).Text);
        Assert.NotNull(await c.ConversaDoItemAsync(itemB.Id, sergio.Contexto)); // outra fila da mesma organização

        // H06-UI-05 (só apresentação): a leitura do item diz à interface que o supervisor, sem participação na fila, NÃO pode assumir (a ação aparece desabilitada, com o motivo); a atendente da fila pode. O backend recusa de qualquer forma (abaixo).
        Assert.False((await c.ItemAsync(itemB.Id, sergio.Contexto))!.CanClaim);
        Assert.True((await c.ItemAsync(itemA.Id, ana.Contexto))!.CanClaim);
        await Assert.ThrowsAsync<QueueAccessDeniedException>(() => c.AssumirAsync(itemB.Id, sergio.Contexto));

        // Ler não é intervir: nenhuma operação sobre o atendimento de outro, nada de gestão.
        await Assert.ThrowsAsync<QueueAccessDeniedException>(() => c.DevolverAIAAsync(itemA.Id, sergio.Contexto));
        await Assert.ThrowsAsync<QueueAccessDeniedException>(() => c.AtribuirAsync(itemA.Id, sergio.Id, sergio.Contexto));
        Assert.Equal(ana.Id, (await c.ItemAsync(itemA.Id))!.AssignedUserId);
        await Assert.ThrowsAsync<AccessDeniedException>(() => c.CriarFilaAsync("Fila do supervisor", contexto: sergio.Contexto));
    }

    [Fact]
    public async Task Supervisor_que_participa_de_uma_fila_fica_restrito_as_filas_dele_a_restricao_explicita_prevalece()
    {
        var c = await CenarioDeConversas.CriarAsync(banco, "suprestrito");
        var filaA = await c.CriarFilaAsync("Fila A");
        var filaB = await c.CriarFilaAsync("Fila B");
        var ana = await c.AgenteNaFilaAsync(banco, filaA.Id);
        var beto = await c.AgenteNaFilaAsync(banco, filaB.Id);
        var sergio = await c.NovoAgenteAsync(banco, null, Role.Manager);
        await c.AdicionarAtendenteAsync(filaA.Id, sergio.Id); // restrição por fila: ele atende (só) a Fila A

        var itemA = await c.NaFilaAsync(await c.NovaConversaAsync(), filaA.Id);
        var itemB = await c.NaFilaAsync(await c.NovaConversaAsync(), filaB.Id);
        await c.AssumirAsync(itemA.Id, ana.Contexto);
        await c.AssumirAsync(itemB.Id, beto.Contexto);

        // A supervisão por organização NÃO se soma à restrição: com participação, vale o que o papel dele na fila dá. Na Fila A (membro comum) não lê o atendimento de outro; na B (sem participação) também não.
        await Assert.ThrowsAsync<QueueAccessDeniedException>(() => c.ConversaDoItemAsync(itemA.Id, sergio.Contexto));
        await Assert.ThrowsAsync<QueueAccessDeniedException>(() => c.ConversaDoItemAsync(itemB.Id, sergio.Contexto));

        // Como SUPERVISOR da Fila A (papel explícito na fila), lê só a dela.
        await c.AdicionarAtendenteAsync(filaA.Id, sergio.Id, QueueMemberRole.Supervisor);
        Assert.NotNull(await c.ConversaDoItemAsync(itemA.Id, sergio.Contexto));
        await Assert.ThrowsAsync<QueueAccessDeniedException>(() => c.ConversaDoItemAsync(itemB.Id, sergio.Contexto));
    }

    [Fact]
    public async Task Permissao_de_supervisao_sem_leitura_de_filas_nao_ve_nada_e_atendente_nao_ganha_a_leitura_do_conteudo()
    {
        var c = await CenarioDeConversas.CriarAsync(banco, "supsemleitura");
        var fila = await c.CriarFilaAsync();
        var ana = await c.AgenteNaFilaAsync(banco, fila.Id);
        var item = await c.NaFilaAsync(await c.NovaConversaAsync(), fila.Id);
        await c.AssumirAsync(item.Id, ana.Contexto);

        // QueueSupervise sem QueueRead: a ausência de uma permissão não é concedida pela outra.
        var soSupervisao = c.Usuario(c.OrganizacaoId, Permission.OrganizationRead, Permission.QueueSupervise);
        Assert.Null(await c.ItemAsync(item.Id, soSupervisao));
        Assert.Null(await c.ConversaDoItemAsync(item.Id, soSupervisao));

        // O atendente (QueueRead, sem QueueSupervise) que NÃO é da fila continua sem o conteúdo de quem outro assumiu.
        var outro = await c.NovoAgenteAsync(banco, null, Role.Attendant);
        Assert.Equal(item.Id, (await c.ItemAsync(item.Id, outro.Contexto))!.Id); // vê o item (QueueRead)...
        await Assert.ThrowsAsync<QueueAccessDeniedException>(() => c.ConversaDoItemAsync(item.Id, outro.Contexto)); // ...mas não o conteúdo
        await Assert.ThrowsAsync<QueueAccessDeniedException>(() => c.MensagensDoItemAsync(item.Id, outro.Contexto));
    }

    [Fact]
    public async Task Supervisao_de_outra_organizacao_ou_de_outro_tenant_nao_alcanca_o_conteudo()
    {
        var c = await CenarioDeConversas.CriarAsync(banco, "supisolado");
        var fila = await c.CriarFilaAsync();
        var item = await c.NaFilaAsync(await c.NovaConversaAsync(), fila.Id);

        var deOutraOrg = c.Usuario(Guid.NewGuid(), Permission.OrganizationRead, Permission.QueueRead, Permission.QueueSupervise);
        Assert.Null(await c.ItemAsync(item.Id, deOutraOrg));
        Assert.Null(await c.ConversaDoItemAsync(item.Id, deOutraOrg));
        Assert.Null(await c.MensagensDoItemAsync(item.Id, deOutraOrg));

        var outro = await CenarioDeConversas.CriarAsync(banco, "supisolado2");
        var deOutroTenant = outro.Usuario(outro.OrganizacaoId, Permission.OrganizationRead, Permission.QueueRead, Permission.QueueSupervise);
        Assert.Null(await c.ConversaDoItemAsync(item.Id, deOutroTenant));
    }
}
