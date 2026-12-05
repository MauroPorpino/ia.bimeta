using System.Text.Json;
using IaBimeta.Capabilities.Application;
using IaBimeta.Capabilities.Contracts;
using IaBimeta.Capabilities.Domain;
using IaBimeta.Capabilities.Infrastructure;
using IaBimeta.IntegrationTests.Agents;
using IaBimeta.IntegrationTests.ContactCenter;
using IaBimeta.IntegrationTests.Conversations;
using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Application;
using IaBimeta.Tenancy.Domain;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;

namespace IaBimeta.IntegrationTests.Capabilities;

/// <summary>
/// E06-04 (segunda rodada), PostgreSQL real, conector SIMULADO (nenhuma chamada real): a ADMISSÃO da operação externa é a leitura do gate imediatamente antes de invocar o conector; uma escrita PENDENTE de confirmação nunca é "já admitida".
/// As intercalações são determinísticas (interceptador sobre o <see cref="IStructureOperationGate"/>, que desativa a estrutura exatamente depois da N-ésima leitura). Contextos de organização, unidade e setor.
/// </summary>
[Collection(PostgresCollection.Name)]
public sealed class AdmissaoEConfirmacaoPorEstruturaTests(PostgresFixture banco)
{
    private sealed record Cena(CenarioDeConversas C, string Host, Guid Unidade, Guid Setor, Guid Sessao, Guid OutraOrganizacao);

    private static JsonElement Texto(string valor) => JsonSerializer.SerializeToElement(valor);

    private async Task<Cena> MontarAsync(string prefixo, bool exigeConfirmacao)
    {
        var c = await CenarioDeConversas.CriarAsync(banco, prefixo);
        var outra = (await banco.CriarOrganizacaoAsync(c.Tenant, "Segunda organização " + Guid.NewGuid().ToString("N")[..6])).Id; // a da conexão não é a última ativa
        var unidade = await c.CriarUnidadeAsync(c.OrganizacaoId, "Unidade da escrita");
        var setor = await c.CriarSetorAsync(unidade, "Setor da escrita");
        var sessao = (await c.EntrarAsync("cliente-escrita", "oi", unidade: unidade, setor: setor)).SessionId;

        var host = $"erp-{Guid.NewGuid().ToString("N")[..10]}.example.com";
        banco.Erp.Roteiro = req => ErpSimulado.Json(200, req.Uri.Host == host ? "{}" : "{}");
        var admin = PostgresFixture.ContextoDeUsuario(c.Tenant, Guid.NewGuid(), new PermissionGrant(Permission.IntegrationManage, null), new PermissionGrant(Permission.IntegrationRead, null));
        await c.ComoAsync(admin, async sp =>
        {
            var conexoes = sp.GetRequiredService<ConnectionService>();
            var conexao = await conexoes.CreateAsync(new ConnectionRequest(c.OrganizacaoId, "erp-" + Guid.NewGuid().ToString("N")[..8], "ERP de testes", $"https://{host}/api", IaBimeta.Capabilities.Contracts.Ports.ConnectorAuthType.None, null, null, null, null, null, null));
            await conexoes.SetEnabledAsync(conexao.Id, true);
            var definicoes = sp.GetRequiredService<DefinitionService>();
            var molde = new CapabilityOperationSpec(
                exigeConfirmacao ? "POST" : "PUT", // PUT é naturalmente idempotente: a escrita DIRETA (sem confirmação) exige idempotência comprovada
                "/baixas/{codigo}",
                [new CapabilityParameterSpec("codigo", CapabilityParameterType.String, CapabilityParameterLocation.Path, true, "Código da baixa", MaxLength: 40, Pattern: "^[a-z0-9-]+$")],
                [],
                exigeConfirmacao ? IdempotencySupport.None : IdempotencySupport.Proven,
                MaxAttempts: 1);
            var rascunho = await definicoes.SaveDraftAsync(new DefinitionRequest(conexao.Id, "baixa.registrar", "Registrar baixa", "Registra uma baixa.", CapabilityEffect.Write, exigeConfirmacao, [CapabilityCaller.Workflow], molde, null, CapabilityDataClass.Public));
            await definicoes.PublishAsync(rascunho.Id);
            return 0;
        });

        return new Cena(c, host, unidade, setor, sessao, outra);
    }

    private static CapabilityInvocation Invocacao(Cena s, string codigo, string chave) =>
        new("baixa.registrar", new Dictionary<string, JsonElement> { ["codigo"] = Texto(codigo) }, CapabilityCaller.Workflow, chave, s.Sessao, "corr-" + chave, s.C.OrganizacaoId, s.Unidade, s.Setor);

    private static CapabilityExecutionService ExecutorComGate(IServiceProvider sp, IStructureOperationGate porta)
    {
        var executor = sp.GetRequiredService<CapabilityExecutionService>();
        typeof(CapabilityExecutionService).GetField("_structureGate", System.Reflection.BindingFlags.NonPublic | System.Reflection.BindingFlags.Instance)!.SetValue(executor, porta);
        return executor;
    }

    private static Task<CapabilityResult> ExecutarAsync(Cena s, CapabilityInvocation invocacao, Func<Task>? depoisDaLeitura = null, int leitura = 1) =>
        s.C.ComoAsync(s.C.ContextoDeSistema, sp =>
        {
            if (depoisDaLeitura is null)
            {
                return sp.GetRequiredService<CapabilityExecutionService>().ExecuteAsync(invocacao);
            }

            var (porta, controle) = Interceptador<IStructureOperationGate>.Envolver(sp.GetRequiredService<IStructureOperationGate>());
            controle.Depois("GetAsync", depoisDaLeitura, leitura);
            return ExecutorComGate(sp, porta).ExecuteAsync(invocacao);
        });

    private static Task<CapabilityResult> ConfirmarAsync(Cena s, Guid execucao) =>
        s.C.ComoAsync(
            PostgresFixture.ContextoDeUsuario(s.C.Tenant, Guid.NewGuid(), new PermissionGrant(Permission.IntegrationExecuteWrite, s.C.OrganizacaoId), new PermissionGrant(Permission.IntegrationRead, s.C.OrganizacaoId)),
            sp => sp.GetRequiredService<CapabilityExecutionService>().ConfirmAsync(execucao));

    private static Task MudarSituacaoAsync(Cena s, StructureKind tipo, bool ativa) =>
        s.C.ComoAsync(s.C.ContextoDeSistema, async sp =>
        {
            var id = tipo switch { StructureKind.Organization => s.C.OrganizacaoId, StructureKind.BusinessUnit => s.Unidade, _ => s.Setor };
            await sp.GetRequiredService<StructureAdminService>().SetStatusAsync(tipo, id, ativa, "teste de admissão", true);
            return 0;
        });

    private static Task<CapabilityExecution> LinhaAsync(Cena s, Guid id) =>
        s.C.ComoAsync(s.C.ContextoDeSistema, sp => sp.GetRequiredService<CapabilitiesDbContext>().Executions.AsNoTracking().SingleAsync(e => e.Id == id));

    // 1 e 2: escrita pendente de confirmação, desativação e tentativa de confirmação: zero chamadas ao conector

    [Theory]
    [InlineData(StructureKind.Organization)]
    [InlineData(StructureKind.BusinessUnit)]
    [InlineData(StructureKind.Department)]
    public async Task Escrita_pendente_de_confirmacao_nao_e_admitida_depois_da_desativacao_e_a_confirmacao_repetida_nao_chama_o_conector(StructureKind alvo)
    {
        var s = await MontarAsync($"admissao-pend-{alvo}".ToLowerInvariant(), exigeConfirmacao: true);

        var pendente = await ExecutarAsync(s, Invocacao(s, "b1", "chave-pendente-1"));
        Assert.True(pendente.Status == CapabilityExecutionStatus.AwaitingConfirmation, $"esperava pendência, veio {pendente.Status}: {pendente.Error?.Code}");
        Assert.Empty(banco.Erp.De(s.Host)); // pendente de confirmação: nada saiu

        await MudarSituacaoAsync(s, alvo, false);
        var recusada = await ConfirmarAsync(s, pendente.ExecutionId);

        Assert.Equal("structure-inactive", recusada.Error?.Code);
        Assert.Empty(banco.Erp.De(s.Host)); // zero chamadas ao conector
        var linha = await LinhaAsync(s, pendente.ExecutionId);
        Assert.Equal((CapabilityExecutionStatus.Failed, 0), (linha.Status, linha.Attempts)); // recusa registrada, sem tentativa contada

        // Confirmações repetidas: a execução já não está pendente (idempotência), e nada chega ao conector.
        var repetida = await ConfirmarAsync(s, pendente.ExecutionId);
        Assert.Equal("not-pending", repetida.Error?.Code);
        Assert.Empty(banco.Erp.De(s.Host));

        // Reativada: uma NOVA operação legítima é admitida e concluída ao confirmar.
        await MudarSituacaoAsync(s, alvo, true);
        var nova = await ExecutarAsync(s, Invocacao(s, "b2", "chave-pendente-2"));
        Assert.Equal(CapabilityExecutionStatus.AwaitingConfirmation, nova.Status);
        var confirmada = await ConfirmarAsync(s, nova.ExecutionId);
        Assert.Equal(CapabilityExecutionStatus.Succeeded, confirmada.Status);
        Assert.Single(banco.Erp.De(s.Host));
    }

    [Fact]
    public async Task Escrita_pendente_criada_antes_da_desativacao_nao_e_confirmada_depois_da_reativacao()
    {
        var s = await MontarAsync("admissao-antiga", exigeConfirmacao: true);
        var antiga = await ExecutarAsync(s, Invocacao(s, "b3", "chave-antiga"));
        Assert.Equal(CapabilityExecutionStatus.AwaitingConfirmation, antiga.Status);

        await MudarSituacaoAsync(s, StructureKind.Department, false);
        await MudarSituacaoAsync(s, StructureKind.Department, true);

        // A estrutura voltou, mas a pendência é anterior à reativação: não ganha validade nova por ser confirmada agora.
        var resultado = await ConfirmarAsync(s, antiga.ExecutionId);
        Assert.Equal("structure-reactivated-stale", resultado.Error?.Code);
        Assert.Empty(banco.Erp.De(s.Host));
    }

    // 3 a 6: execução direta, intercalada deterministicamente entre a conferência preliminar e a admissão efetiva

    [Theory]
    [InlineData(StructureKind.Organization)]
    [InlineData(StructureKind.BusinessUnit)]
    [InlineData(StructureKind.Department)]
    public async Task Desativacao_entre_a_conferencia_preliminar_e_a_admissao_efetiva_recusa_sem_chamar_o_conector_e_a_admitida_antes_conclui(StructureKind alvo)
    {
        var s = await MontarAsync($"admissao-direta-{alvo}".ToLowerInvariant(), exigeConfirmacao: false);

        // A 1.ª leitura é a conferência PRELIMINAR (rejeição barata, sem tocar o conector). Desativada logo depois dela, a admissão efetiva (2.ª leitura, imediatamente antes do conector) já vê a estrutura inativa.
        var recusada = await ExecutarAsync(s, Invocacao(s, "d1", "chave-direta-1"), () => MudarSituacaoAsync(s, alvo, false), leitura: 1);
        Assert.Equal("structure-inactive", recusada.Error?.Code);
        Assert.Empty(banco.Erp.De(s.Host));
        var linha = await LinhaAsync(s, recusada.ExecutionId);
        Assert.Equal((CapabilityExecutionStatus.Failed, 0), (linha.Status, linha.Attempts)); // nenhuma chamada contada

        // Controle positivo: admitida (2.ª leitura operacional) ANTES da desativação, a operação conclui (regra aprovada), mesmo que a estrutura seja desativada logo depois.
        await MudarSituacaoAsync(s, alvo, true);
        var admitida = await ExecutarAsync(s, Invocacao(s, "d2", "chave-direta-2"), () => MudarSituacaoAsync(s, alvo, false), leitura: 2);
        Assert.Equal(CapabilityExecutionStatus.Succeeded, admitida.Status);
        Assert.Single(banco.Erp.De(s.Host));

        // Nova operação depois da desativação efetiva: recusada na conferência preliminar, sem criar chamada.
        var nova = await ExecutarAsync(s, Invocacao(s, "d3", "chave-direta-3"));
        Assert.Equal("structure-inactive", nova.Error?.Code);
        Assert.Single(banco.Erp.De(s.Host));

        // Reativada, uma nova operação legítima volta a ser admitida.
        await MudarSituacaoAsync(s, alvo, true);
        var depois = await ExecutarAsync(s, Invocacao(s, "d4", "chave-direta-4"));
        Assert.Equal(CapabilityExecutionStatus.Succeeded, depois.Status);
        Assert.Equal(2, banco.Erp.De(s.Host).Count);
    }

    [Fact]
    public async Task Confirmacao_de_escrita_admitida_antes_da_desativacao_conclui_e_o_mesmo_pedido_repetido_nao_chama_de_novo()
    {
        var s = await MontarAsync("admissao-confirma-ok", exigeConfirmacao: true);
        var pendente = await ExecutarAsync(s, Invocacao(s, "c1", "chave-confirma"));

        // A confirmação lê o gate (admissão) e só DEPOIS a estrutura é desativada: a operação já admitida conclui, uma vez.
        var confirmada = await s.C.ComoAsync(
            PostgresFixture.ContextoDeUsuario(s.C.Tenant, Guid.NewGuid(), new PermissionGrant(Permission.IntegrationExecuteWrite, s.C.OrganizacaoId), new PermissionGrant(Permission.IntegrationRead, s.C.OrganizacaoId)),
            sp =>
            {
                var (porta, controle) = Interceptador<IStructureOperationGate>.Envolver(sp.GetRequiredService<IStructureOperationGate>());
                controle.Depois("GetAsync", () => MudarSituacaoAsync(s, StructureKind.Department, false));
                return ExecutorComGate(sp, porta).ConfirmAsync(pendente.ExecutionId);
            });

        Assert.Equal(CapabilityExecutionStatus.Succeeded, confirmada.Status);
        Assert.Single(banco.Erp.De(s.Host));
        Assert.Equal("not-pending", (await ConfirmarAsync(s, pendente.ExecutionId)).Error?.Code);
        Assert.Single(banco.Erp.De(s.Host)); // idempotência: nenhuma segunda chamada
    }
}
