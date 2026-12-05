using System.Reflection;
using IaBimeta.ContactCenter.Application;
using IaBimeta.ContactCenter.Domain;
using IaBimeta.SharedKernel;

namespace IaBimeta.ContactCenter.Tests;

/// <summary>
/// H06-FUN-01: a supervisão de LEITURA pela organização (<see cref="Permission.QueueSupervise"/> + <see cref="Permission.QueueRead"/>, sem participação na fila). É função pura sobre o acesso: aqui se prova o que decide, inclusive o fechamento por padrão
/// (sem a verificação positiva da ausência de restrição por fila, não há supervisão) e que a leitura NUNCA abre escrita nem gestão.
/// </summary>
public sealed class SupervisaoPorOrganizacaoTests
{
    private static readonly TenantId Tenant = new TenantId(Guid.NewGuid());
    private static readonly DateTimeOffset Agora = new(2026, 12, 4, 12, 0, 0, TimeSpan.Zero);
    private static readonly Guid OrgA = Guid.NewGuid();
    private static readonly Guid OrgB = Guid.NewGuid();

    private static RequestContext Contexto(Guid organizacao, params Permission[] permissoes)
    {
        var principal = new ActorPrincipal(Guid.NewGuid(), Guid.NewGuid(), permissoes.Select(p => new PermissionGrant(p, organizacao)).ToArray(), null);
        var ctor = typeof(RequestContext).GetConstructor(BindingFlags.Instance | BindingFlags.NonPublic, new[] { typeof(TenantId), typeof(string), typeof(ActorPrincipal) })!;
        return (RequestContext)ctor.Invoke(new object?[] { Tenant, "teste", principal });
    }

    private static ServiceQueue Fila(Guid organizacao) => ServiceQueue.Create(Tenant, organizacao, null, null, "Fila", Agora);

    private static QueueItem Item(ServiceQueue fila, Guid organizacao) =>
        QueueItem.Enter(Tenant, Guid.NewGuid(), organizacao, null, null, fila.Id, Guid.NewGuid(), null, "teste", Agora);

    [Fact]
    public void Sem_a_verificacao_positiva_da_ausencia_de_restricao_nao_ha_supervisao_mesmo_com_as_duas_permissoes()
    {
        var fila = Fila(OrgA);
        var item = Item(fila, OrgA);
        var padrao = new QueueAccess(Contexto(OrgA, Permission.QueueRead, Permission.QueueSupervise), fila, null); // HasQueueRestrictions nasce verdadeiro: falha fechada

        Assert.False(padrao.OrganizationSupervision);
        Assert.False(padrao.CanReadConversation(item, QueueItemStatus.Assigned, Guid.NewGuid()));
        Assert.True(padrao.CanSee(item)); // ver o item continua sendo o que QueueRead sempre deu
    }

    [Fact]
    public void Com_as_duas_permissoes_e_sem_restricao_le_o_conteudo_em_qualquer_estado_mas_nao_opera_nem_gere()
    {
        var fila = Fila(OrgA);
        var item = Item(fila, OrgA);
        var acesso = new QueueAccess(Contexto(OrgA, Permission.QueueRead, Permission.QueueSupervise), fila, null, HasQueueRestrictions: false);

        Assert.True(acesso.OrganizationSupervision);
        Assert.True(acesso.CanReadConversation(item, QueueItemStatus.Waiting, null));
        Assert.True(acesso.CanReadConversation(item, QueueItemStatus.Assigned, Guid.NewGuid()));

        // Leitura não é intervenção: nada de operar sobre o atendimento de outro, nada de gerir fila.
        Assert.False(acesso.CanWork(item));
        Assert.False(acesso.CanWork(Guid.NewGuid()));
        Assert.False(acesso.IsManager);
        Assert.False(acesso.IsSupervisor);
        Assert.False(acesso.IsMember);
    }

    [Fact]
    public void QueueSupervise_exige_QueueRead_e_QueueRead_sozinha_nunca_basta()
    {
        var fila = Fila(OrgA);
        var item = Item(fila, OrgA);

        var semLeitura = new QueueAccess(Contexto(OrgA, Permission.QueueSupervise), fila, null, HasQueueRestrictions: false);
        Assert.False(semLeitura.OrganizationSupervision);
        Assert.False(semLeitura.CanReadConversation(item, QueueItemStatus.Waiting, null));

        var soLeitura = new QueueAccess(Contexto(OrgA, Permission.QueueRead), fila, null, HasQueueRestrictions: false);
        Assert.False(soLeitura.OrganizationSupervision);
        Assert.False(soLeitura.CanReadConversation(item, QueueItemStatus.Assigned, Guid.NewGuid()));
    }

    [Fact]
    public void A_supervisao_vale_so_na_organizacao_da_concessao()
    {
        var filaB = Fila(OrgB);
        var itemB = Item(filaB, OrgB);
        var acesso = new QueueAccess(Contexto(OrgA, Permission.QueueRead, Permission.QueueSupervise), filaB, null, HasQueueRestrictions: false);

        Assert.False(acesso.OrganizationSupervision);
        Assert.False(acesso.CanSee(itemB));
        Assert.False(acesso.CanReadConversation(itemB, QueueItemStatus.Waiting, null));
    }
}
