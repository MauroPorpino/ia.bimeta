using System.Net;
using IaBimeta.Identity.Application;
using IaBimeta.Identity.Domain;
using IaBimeta.Identity.Infrastructure;
using IaBimeta.IntegrationTests.Channels;
using IaBimeta.IntegrationTests.Conversations;
using IaBimeta.SharedKernel;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IaBimeta.IntegrationTests.Api;

/// <summary>
/// Etapa 06, complementação final (H06-UI-09): o registro da CONFIRMAÇÃO de uma operação sensível de usuário é atômico com a operação. Ele é guardado na outbox do Identity DENTRO da mesma transação (e sob a mesma trava do tenant): ou a operação e o
/// registro são confirmados juntos, ou nenhum; a entrega à trilha é depois, pelo Worker. Tudo contra PostgreSQL real, pelos serviços reais (o ator é um gestor com a autoridade PERSISTIDA, relida dentro da trava).
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AtomicidadeDaAuditoriaDeConfirmacaoTests(PostgresFixture banco)
{
    private const string Operacao = "identity.user.deactivate.confirmed";

    private sealed record Cena(CenarioDeConversas C, RequestContext Ator, UsuarioCriado Alvo);

    private async Task<Cena> MontarAsync()
    {
        var c = await CenarioDeConversas.CriarAsync(banco, "ui09-atom");
        var ator = await banco.CriarGestorExternoAsync(c.Tenant);
        var alvo = await banco.CriarUsuarioAsync(c.Tenant, c.OrganizacaoId, Role.Attendant);
        return new Cena(c, ator, alvo);
    }

    private static Task<List<PendingAudit>> PendentesAsync(Cena s) =>
        s.C.ComoAsync(s.C.ContextoDeSistema, sp => sp.GetRequiredService<IdentityDbContext>().AuditOutbox.AsNoTracking().Where(a => a.Operation.EndsWith(".confirmed")).ToListAsync());

    private static Task<string> StatusDoAlvoAsync(Cena s) =>
        s.C.ComoAsync(s.Ator, async sp => (await sp.GetRequiredService<UserAdminService>().GetAsync(s.Alvo.Id)).Status);

    private static Task<bool> PersonalizadoAsync(Cena s) =>
        s.C.ComoAsync(s.Ator, async sp => (await sp.GetRequiredService<UserAdminService>().GetAsync(s.Alvo.Id)).Customized);

    private static Task<int> ComoAtorAsync(Cena s, Func<IServiceProvider, Task> acao) =>
        s.C.ComoAsync(s.Ator, async sp => { await acao(sp); return 0; });

    private static Task<int> EntregarAsync(Cena s) =>
        s.C.ComoAsync(new RequestContext(s.C.Tenant.TenantId, "worker-reconciler"), sp => sp.GetRequiredService<IIdentityAuditOutbox>().FlushAsync(100, default));

    [Fact]
    public async Task A_operacao_e_o_registro_da_confirmacao_sao_confirmados_juntos_e_a_trilha_recebe_o_motivo_na_entrega()
    {
        var s = await MontarAsync();
        _ = await EntregarAsync(s); // BL-60 (07.1 B1): o preparo (criar o alvo) deixa o evento dele na outbox; o Worker ja o teria entregue. A contagem abaixo e so da desativacao.

        await ComoAtorAsync(s, sp => sp.GetRequiredService<UserAdminService>().DeactivateAsync(s.Alvo.Id, default, new SensitiveAudit(Operacao, "saiu-da-empresa")));

        Assert.Equal("Inactive", await StatusDoAlvoAsync(s));
        var linha = Assert.Single(await PendentesAsync(s));
        Assert.Equal(Operacao, linha.Operation);
        Assert.Equal(s.Alvo.Id.ToString(), linha.ResourceId);
        Assert.Equal("saiu-da-empresa", linha.Reason);
        Assert.Equal(s.Ator.Principal!.UserId, linha.ActorUserId); // quem agiu e quando são os da operação, não os da entrega

        // Ainda não está na trilha: a entrega é do Worker, depois do efeito. Entregue, o motivo chega à trilha uma única vez (idempotente).
        Assert.Empty(await s.C.AuditoriaAsync(Operacao, s.Alvo.Id.ToString()));
        Assert.Equal(2, await EntregarAsync(s)); // o evento principal (identity.user.deactivate) e a confirmação (distinta, com o motivo)
        var trilha = Assert.Single(await s.C.AuditoriaAsync(Operacao, s.Alvo.Id.ToString()));
        Assert.Equal("saiu-da-empresa", trilha.Reason);
        Assert.Equal(s.Ator.Principal!.UserId, trilha.ActorUserId);
        Assert.Empty(await PendentesAsync(s));
    }

    [Fact]
    public async Task Se_o_registro_nao_pode_ser_guardado_a_operacao_inteira_e_desfeita_e_nada_fica_pendente()
    {
        var s = await MontarAsync();
        var operacaoInvalida = new string('a', PendingAudit.OperationMaxLength + 1); // a falha acontece DENTRO da transação, depois de a desativação já ter sido gravada

        await Assert.ThrowsAsync<IdentityValidationException>(() => ComoAtorAsync(s, sp =>
            sp.GetRequiredService<UserAdminService>().DeactivateAsync(s.Alvo.Id, default, new SensitiveAudit(operacaoInvalida, "x"))));

        Assert.Equal("Active", await StatusDoAlvoAsync(s)); // a desativação foi desfeita com o registro
        Assert.Empty(await PendentesAsync(s));
    }

    [Fact]
    public async Task Se_o_registro_nao_pode_ser_guardado_a_personalizacao_de_permissao_tambem_e_desfeita()
    {
        var s = await MontarAsync();
        var operacaoInvalida = new string('b', PendingAudit.OperationMaxLength + 1);

        await Assert.ThrowsAsync<IdentityValidationException>(() => ComoAtorAsync(s, sp =>
            sp.GetRequiredService<UserAdminService>().SetOverrideAsync(s.Alvo.Id, s.C.OrganizacaoId, Permission.QueueRead, OverrideEffect.Deny, default, new SensitiveAudit(operacaoInvalida, "x"))));

        Assert.False(await PersonalizadoAsync(s));
        Assert.Empty(await PendentesAsync(s));
    }

    [Fact]
    public async Task Operacao_recusada_nao_deixa_registro_de_confirmacao()
    {
        var s = await MontarAsync();

        // Ninguém administra a si mesmo: a recusa vem de dentro da trava, e nenhum registro é guardado.
        await Assert.ThrowsAsync<AccessDeniedException>(() => ComoAtorAsync(s, sp =>
            sp.GetRequiredService<UserAdminService>().DeactivateAsync(s.Ator.Principal!.UserId, default, new SensitiveAudit(Operacao, "x"))));

        Assert.Empty(await PendentesAsync(s));
    }

    [Fact]
    public async Task O_registro_fora_da_transacao_da_operacao_falha_fechado()
    {
        var s = await MontarAsync();
        var entrada = PendingAudit.Create(s.C.Tenant.TenantId, new IaBimeta.Audit.Contracts.AuditEntry(Operacao, "user", s.Alvo.Id.ToString(), IaBimeta.Audit.Contracts.AuditOutcome.Success, Reason: "x"), s.Ator.Principal!.UserId, "teste", DateTimeOffset.UtcNow);

        await Assert.ThrowsAsync<InvalidOperationException>(() => ComoAtorAsync(s, sp => sp.GetRequiredService<IUserAdminStore>().AddPendingAuditAsync(entrada, default)));

        Assert.Empty(await PendentesAsync(s));
    }

    [Fact]
    public async Task A_remocao_de_vinculo_e_a_revogacao_de_sessoes_tambem_guardam_o_registro_junto_com_o_efeito()
    {
        var s = await MontarAsync();

        var revogadas = await s.C.ComoAsync(s.Ator, sp => sp.GetRequiredService<PasswordService>().RevokeUserSessionsAsync(s.C.OrganizacaoId, s.Alvo.Id, default, new SensitiveAudit("identity.user.sessions.revoke.confirmed", null)));
        Assert.Equal(0, revogadas); // o alvo não tinha sessão ativa: o efeito é vazio, mas a confirmação continua registrada, na mesma transação
        var linha = Assert.Single(await PendentesAsync(s));
        Assert.Equal("identity.user.sessions.revoke.confirmed", linha.Operation);
        Assert.Null(linha.Reason);
    }
}



