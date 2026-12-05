using IaBimeta.SharedKernel;
using IaBimeta.Tenancy.Application;
using IaBimeta.Tenancy.Domain;

namespace IaBimeta.Tenancy.Tests;

/// <summary>Etapa 06, decisão 08: a situação operacional EFETIVA (cadastral + estruturas superiores), sem alterar a situação cadastral dos subordinados.</summary>
public sealed class StructureOperationGateTests
{
    private static readonly TenantId Tenant = new(Guid.NewGuid());
    private static readonly DateTimeOffset T0 = new(2026, 11, 29, 12, 0, 0, TimeSpan.Zero);

    private sealed class Estrutura
    {
        public Organization Org { get; } = Organization.Create(Tenant, "Org", T0);

        public Organization OutraOrg { get; } = Organization.Create(Tenant, "Outra", T0);

        /// <summary>A terceira organização (C): fora da abrangência do setor compartilhado (Ratificação 01).</summary>
        public Organization OrgC { get; } = Organization.Create(Tenant, "C", T0);

        public BusinessUnit Unidade { get; }

        /// <summary>Unidade da organização B (a atendida), para o cenário "unidade atendida inativa".</summary>
        public BusinessUnit UnidadeDeB { get; }

        public Department Setor { get; }

        public Department SetorDireto { get; }

        /// <summary>Setor compartilhado: pertence a Org (A) e atende A e B (modo Selected), nunca C.</summary>
        public Department Compartilhado { get; }

        /// <summary>Setor AllTenant (abrangência dinâmica): pertence a Org (A) e atende toda organização do tenant.</summary>
        public Department TodoOTenant { get; }

        public List<DepartmentCoverage> Abrangencias { get; } = new();

        /// <summary>Simula a falha de leitura da cadeia (inclusive a leitura do corte de atendimento): nunca pode virar "atendido desde sempre".</summary>
        public bool FalhaNaLeitura { get; set; }

        /// <summary>O corte de atendimento do contexto consultado (linha de <c>department_service_epochs</c>); nulo = sem linha (atendido desde sempre).</summary>
        public DateTimeOffset? CorteDoContexto { get; set; }

        public Estrutura()
        {
            Unidade = BusinessUnit.Create(Tenant, Org.Id, "U1", BusinessUnitKind.Branch, T0);
            UnidadeDeB = BusinessUnit.Create(Tenant, OutraOrg.Id, "UB", BusinessUnitKind.Branch, T0);
            Setor = Department.Create(Tenant, Org.Id, Unidade.Id, "S1", T0);
            SetorDireto = Department.Create(Tenant, Org.Id, null, "Direto", T0);
            Compartilhado = Department.Create(Tenant, Org.Id, null, "Compartilhado", T0);
            Compartilhado.SetCoverage(DepartmentCoverageMode.Selected);
            Abrangencias.Add(DepartmentCoverage.Create(Tenant, Compartilhado.Id, Org.Id, null));
            Abrangencias.Add(DepartmentCoverage.Create(Tenant, Compartilhado.Id, OutraOrg.Id, null));
            TodoOTenant = Department.Create(Tenant, Org.Id, null, "Todo o tenant", T0);
            TodoOTenant.SetCoverage(DepartmentCoverageMode.AllTenant);
        }

        public Task<StructureOperationState> EstadoAsync(Guid org, Guid? unidade, Guid? setor)
        {
            var gate = new StructureOperationGate(new MemoriaDaEstrutura(this));
            return gate.GetAsync(Tenant, org, unidade, setor);
        }
    }

    private sealed class MemoriaDaEstrutura(Estrutura e) : IStructureStore
    {
        public Task<StructureChain> LoadChainAsync(TenantId tenantId, Guid organizationId, Guid? businessUnitId, Guid? departmentId, CancellationToken ct)
        {
            if (e.FalhaNaLeitura)
            {
                throw new InvalidOperationException("falha simulada de leitura da estrutura");
            }

            var orgs = new[] { e.Org, e.OutraOrg, e.OrgC };
            var org = orgs.FirstOrDefault(o => o.Id == organizationId);
            var unidade = new[] { e.Unidade, e.UnidadeDeB }.FirstOrDefault(u => u.Id == businessUnitId);
            var setor = new[] { e.Setor, e.SetorDireto, e.Compartilhado, e.TodoOTenant }.FirstOrDefault(s => s.Id == departmentId);
            var orgDoSetor = setor is null ? null : orgs.FirstOrDefault(o => o.Id == setor.OrganizationId);
            var unidadeDoSetor = setor?.BusinessUnitId == e.Unidade.Id ? e.Unidade : null;
            var abrangencias = setor is not null && setor.Coverage == DepartmentCoverageMode.Selected
                ? e.Abrangencias.Where(c => c.DepartmentId == setor.Id).ToList()
                : null;
            return Task.FromResult(new StructureChain(org, unidade, setor, orgDoSetor, unidadeDoSetor, abrangencias, e.CorteDoContexto));
        }

        public Task<Organization?> FindOrganizationAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();

        public Task<BusinessUnit?> FindUnitAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();

        public Task<Department?> FindDepartmentAsync(Guid id, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<Organization>> ListOrganizationsAsync(StructureFilter filter, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<BusinessUnit>> ListUnitsAsync(Guid? organizationId, StructureFilter filter, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<Department>> ListDepartmentsAsync(Guid? organizationId, Guid? businessUnitId, bool onlyWithoutUnit, StructureFilter filter, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<DepartmentCoverage>> ListCoveragesAsync(Guid departmentId, CancellationToken ct) => throw new NotSupportedException();

        public Task<int> CountActiveOrganizationsAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<TaxIdMatch>> FindByTaxIdAsync(string taxId, StructureKind? exceptKind, Guid? exceptId, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<StructureChange>> ListChangesAsync(StructureKind kind, Guid structureId, int take, CancellationToken ct) => throw new NotSupportedException();

        public void Track(object entity) => throw new NotSupportedException();

        public void AddChange(StructureChange change) => throw new NotSupportedException();

        public Task ReplaceCoveragesAsync(Guid departmentId, IReadOnlyList<DepartmentCoverage> next, CancellationToken ct) => throw new NotSupportedException();

        public Task<IReadOnlyList<DepartmentServiceEpoch>> ListServiceEpochsAsync(Guid departmentId, CancellationToken ct) => throw new NotSupportedException();

        public Task ReplaceServiceEpochsAsync(Guid departmentId, IReadOnlyList<DepartmentServiceEpoch> next, CancellationToken ct) => throw new NotSupportedException();

        public Task SaveAsync(CancellationToken ct) => throw new NotSupportedException();

        public Task<T> RunExclusiveAsync<T>(TenantId tenantId, Func<CancellationToken, Task<T>> action, CancellationToken ct) => action(ct);

        public Task<ChainTxIds> LoadChainTxIdsAsync(TenantId tenantId, StructureChain chain, CancellationToken ct) => Task.FromResult(new ChainTxIds(null, null, null, null, null, null));

        public Task<ReceiptJudgement> JudgeReceiptAsync(IReadOnlyList<long> txIds, string snapshot, CancellationToken ct) => Task.FromResult(new ReceiptJudgement(false, false));
    }

    [Fact]
    public async Task A_falha_de_leitura_da_estrutura_ou_do_corte_propaga_e_nunca_vira_contexto_atendido_desde_sempre()
    {
        var e = new Estrutura { FalhaNaLeitura = true };

        // Sem estado devolvido não há "operacional": o consumidor falha fechado (a exceção interrompe a operação, ou ele a trata como bloqueio "unavailable").
        await Assert.ThrowsAsync<InvalidOperationException>(() => e.EstadoAsync(e.Org.Id, e.Unidade.Id, e.Setor.Id));
    }

    [Fact]
    public async Task O_corte_de_atendimento_do_contexto_entra_em_OperationalSince_e_so_o_maior_instante_vale()
    {
        var e = new Estrutura { CorteDoContexto = T0.AddDays(10) };
        var estado = await e.EstadoAsync(e.Org.Id, e.Unidade.Id, e.Setor.Id);
        Assert.True(estado.IsOperational);
        Assert.Equal(T0.AddDays(10), estado.OperationalSince); // o corte vale quando é o maior

        e.Unidade.SetActive(false, T0.AddDays(20));
        e.Unidade.SetActive(true, T0.AddDays(30));
        var depois = await e.EstadoAsync(e.Org.Id, e.Unidade.Id, e.Setor.Id);
        Assert.Equal(T0.AddDays(30), depois.OperationalSince); // a reativação posterior prevalece sobre o corte (o corte nunca REDUZ o instante)
    }

    [Fact]
    public async Task Tudo_ativo_e_operacional_sem_corte()
    {
        var e = new Estrutura();
        var estado = await e.EstadoAsync(e.Org.Id, e.Unidade.Id, e.Setor.Id);
        Assert.True(estado.IsOperational);
        Assert.Null(estado.OperationalSince);
    }

    [Fact]
    public async Task Organizacao_inativa_bloqueia_unidade_e_setor_sem_alterar_a_situacao_cadastral_deles()
    {
        var e = new Estrutura();
        e.Org.SetActive(false, T0.AddHours(1));

        Assert.Equal("organization", (await e.EstadoAsync(e.Org.Id, e.Unidade.Id, e.Setor.Id)).BlockedBy);
        Assert.Equal("organization", (await e.EstadoAsync(e.Org.Id, null, e.SetorDireto.Id)).BlockedBy);
        Assert.True(e.Unidade.IsActive);
        Assert.True(e.Setor.IsActive);
    }

    [Fact]
    public async Task Unidade_inativa_bloqueia_seus_setores_mas_nao_o_setor_direto_da_organizacao()
    {
        var e = new Estrutura();
        e.Unidade.SetActive(false, T0.AddHours(1));

        Assert.Equal("business-unit", (await e.EstadoAsync(e.Org.Id, e.Unidade.Id, e.Setor.Id)).BlockedBy);
        Assert.True((await e.EstadoAsync(e.Org.Id, null, e.SetorDireto.Id)).IsOperational);
    }

    [Fact]
    public async Task Setor_inativo_bloqueia_so_ele()
    {
        var e = new Estrutura();
        e.Setor.SetActive(false, T0.AddHours(1));

        Assert.Equal("department", (await e.EstadoAsync(e.Org.Id, e.Unidade.Id, e.Setor.Id)).BlockedBy);
        Assert.True((await e.EstadoAsync(e.Org.Id, e.Unidade.Id, null)).IsOperational);
    }

    [Fact]
    public async Task Reativar_o_superior_restaura_o_que_estava_ativo_e_mantem_inativo_o_desativado_individualmente()
    {
        var e = new Estrutura();
        e.Setor.SetActive(false, T0.AddHours(1)); // desativado individualmente
        e.Org.SetActive(false, T0.AddHours(2));
        e.Org.SetActive(true, T0.AddHours(3));

        Assert.True((await e.EstadoAsync(e.Org.Id, e.Unidade.Id, null)).IsOperational);
        Assert.Equal("department", (await e.EstadoAsync(e.Org.Id, e.Unidade.Id, e.Setor.Id)).BlockedBy);
        Assert.Equal(T0.AddHours(3), (await e.EstadoAsync(e.Org.Id, e.Unidade.Id, null)).OperationalSince);
    }

    [Fact]
    public async Task O_corte_e_a_maior_reativacao_da_cadeia()
    {
        var e = new Estrutura();
        e.Unidade.SetActive(false, T0.AddHours(1));
        e.Unidade.SetActive(true, T0.AddHours(5));
        e.Org.SetActive(false, T0.AddHours(2));
        e.Org.SetActive(true, T0.AddHours(3));

        Assert.Equal(T0.AddHours(5), (await e.EstadoAsync(e.Org.Id, e.Unidade.Id, null)).OperationalSince);
    }

    // ---- Ratificação 01 (30/11/2026): continuidade operacional dos setores compartilhados. A = responsável pelo setor, B = atendida, C = fora da abrangência. ----

    [Fact]
    public async Task R01_A_B_e_setor_ativos_operam_em_A_e_em_B()
    {
        var e = new Estrutura();
        Assert.True((await e.EstadoAsync(e.Org.Id, null, e.Compartilhado.Id)).IsOperational);
        Assert.True((await e.EstadoAsync(e.OutraOrg.Id, null, e.Compartilhado.Id)).IsOperational);
    }

    [Fact]
    public async Task R01_A_inativa_e_B_ativa_bloqueia_A_e_preserva_B()
    {
        var e = new Estrutura();
        e.Org.SetActive(false, T0.AddHours(1));

        Assert.Equal("organization", (await e.EstadoAsync(e.Org.Id, null, e.Compartilhado.Id)).BlockedBy);
        var emB = await e.EstadoAsync(e.OutraOrg.Id, null, e.Compartilhado.Id);
        Assert.True(emB.IsOperational);
        // O cadastro do setor e a abrangência não mudam: a inativação não transfere a propriedade nem amplia nada.
        Assert.True(e.Compartilhado.IsActive);
        Assert.Equal(e.Org.Id, e.Compartilhado.OrganizationId);
        Assert.Equal(DepartmentCoverageMode.Selected, e.Compartilhado.Coverage);
        Assert.Equal(2, e.Abrangencias.Count);
    }

    [Fact]
    public async Task R01_A_ativa_e_B_inativa_preserva_A_e_bloqueia_B()
    {
        var e = new Estrutura();
        e.OutraOrg.SetActive(false, T0.AddHours(1));

        Assert.True((await e.EstadoAsync(e.Org.Id, null, e.Compartilhado.Id)).IsOperational);
        Assert.Equal("organization", (await e.EstadoAsync(e.OutraOrg.Id, null, e.Compartilhado.Id)).BlockedBy);
    }

    [Fact]
    public async Task R01_A_e_B_inativas_nao_autorizam_nenhuma_operacao_nesses_contextos()
    {
        var e = new Estrutura();
        e.Org.SetActive(false, T0.AddHours(1));
        e.OutraOrg.SetActive(false, T0.AddHours(1));

        Assert.False((await e.EstadoAsync(e.Org.Id, null, e.Compartilhado.Id)).IsOperational);
        Assert.False((await e.EstadoAsync(e.OutraOrg.Id, null, e.Compartilhado.Id)).IsOperational);
    }

    [Fact]
    public async Task R01_Setor_inativo_bloqueia_independentemente_da_situacao_das_organizacoes()
    {
        var e = new Estrutura();
        e.Compartilhado.SetActive(false, T0.AddHours(1));

        Assert.Equal("department", (await e.EstadoAsync(e.Org.Id, null, e.Compartilhado.Id)).BlockedBy);
        Assert.Equal("department", (await e.EstadoAsync(e.OutraOrg.Id, null, e.Compartilhado.Id)).BlockedBy);
    }

    [Fact]
    public async Task R01_Organizacao_C_ativa_fora_da_abrangencia_e_negada()
    {
        var e = new Estrutura();
        var estado = await e.EstadoAsync(e.OrgC.Id, null, e.Compartilhado.Id);
        Assert.False(estado.IsOperational);
        Assert.Equal("coverage", estado.BlockedBy);
    }

    [Fact]
    public async Task R01_Unidade_atendida_inativa_bloqueia_a_operacao_nessa_unidade()
    {
        var e = new Estrutura();
        e.UnidadeDeB.SetActive(false, T0.AddHours(1));

        Assert.Equal("business-unit", (await e.EstadoAsync(e.OutraOrg.Id, e.UnidadeDeB.Id, e.Compartilhado.Id)).BlockedBy);
        Assert.True((await e.EstadoAsync(e.OutraOrg.Id, null, e.Compartilhado.Id)).IsOperational); // a organização atendida, sem a unidade inativa, segue operando
    }

    [Fact]
    public async Task R01_Reativar_a_responsavel_restaura_so_os_contextos_dela_e_nao_move_o_corte_de_B()
    {
        var e = new Estrutura();
        e.Org.SetActive(false, T0.AddHours(1));
        e.Org.SetActive(true, T0.AddHours(4));

        // A voltou: o corte dela é a reativação; o de B NÃO foi movido pela reativação de A (B nunca esteve bloqueada por A), logo nada de B é reprocessado por causa disso.
        Assert.Equal(T0.AddHours(4), (await e.EstadoAsync(e.Org.Id, null, e.Compartilhado.Id)).OperationalSince);
        Assert.Null((await e.EstadoAsync(e.OutraOrg.Id, null, e.Compartilhado.Id)).OperationalSince);
    }

    [Fact]
    public async Task R01_Setor_exclusivo_de_unidade_nao_regride()
    {
        var e = new Estrutura();
        // Setor da unidade da própria organização: a regra normal (organização e unidade do setor bloqueiam).
        e.Unidade.SetActive(false, T0.AddHours(1));
        Assert.Equal("business-unit", (await e.EstadoAsync(e.Org.Id, e.Unidade.Id, e.Setor.Id)).BlockedBy);
        e.Unidade.SetActive(true, T0.AddHours(2));
        e.Org.SetActive(false, T0.AddHours(3));
        Assert.Equal("organization", (await e.EstadoAsync(e.Org.Id, e.Unidade.Id, e.Setor.Id)).BlockedBy);
    }

    // ---- Ratificação 04: AllTenant tem abrangência dinâmica; não amplia permissões de usuário (o gate só avalia o estado operacional). ----

    [Fact]
    public async Task R04_AllTenant_atende_qualquer_organizacao_ativa_do_tenant_inclusive_a_recem_cadastrada()
    {
        var e = new Estrutura();
        Assert.True((await e.EstadoAsync(e.OutraOrg.Id, null, e.TodoOTenant.Id)).IsOperational);
        Assert.True((await e.EstadoAsync(e.OrgC.Id, null, e.TodoOTenant.Id)).IsOperational); // C nunca foi listada: entra dinamicamente
    }

    [Fact]
    public async Task R04_AllTenant_respeita_organizacao_inativa_setor_inativo_e_responsavel_inativa()
    {
        var e = new Estrutura();
        e.OrgC.SetActive(false, T0.AddHours(1)); // recém-cadastrada ou depois inativada: bloqueia só ela
        Assert.Equal("organization", (await e.EstadoAsync(e.OrgC.Id, null, e.TodoOTenant.Id)).BlockedBy);

        e.Org.SetActive(false, T0.AddHours(2)); // a responsável inativa não derruba as outras ativas
        Assert.True((await e.EstadoAsync(e.OutraOrg.Id, null, e.TodoOTenant.Id)).IsOperational);
        Assert.Equal("organization", (await e.EstadoAsync(e.Org.Id, null, e.TodoOTenant.Id)).BlockedBy);

        e.TodoOTenant.SetActive(false, T0.AddHours(3)); // setor inativo bloqueia todos
        Assert.Equal("department", (await e.EstadoAsync(e.OutraOrg.Id, null, e.TodoOTenant.Id)).BlockedBy);
    }

    [Fact]
    public async Task Incoerencia_e_estrutura_inexistente_falham_fechado()
    {
        var e = new Estrutura();
        Assert.Equal("not-found", (await e.EstadoAsync(Guid.NewGuid(), null, null)).BlockedBy);
        Assert.Equal("not-found", (await e.EstadoAsync(e.OutraOrg.Id, e.Unidade.Id, null)).BlockedBy); // unidade de outra organização
        Assert.Equal("not-found", (await e.EstadoAsync(e.Org.Id, null, Guid.NewGuid())).BlockedBy);
    }
}
