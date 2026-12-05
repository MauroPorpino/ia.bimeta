using IaBimeta.SharedKernel;

namespace IaBimeta.Tenancy.Application;

/// <summary>
/// Calcula a situação operacional EFETIVA de um contexto (decisão 08 e Ratificação 01, 30/11/2026). Uma organização inativa bloqueia as unidades e os setores dela; uma unidade inativa bloqueia os setores dela; um setor
/// inativo bloqueia só o setor. A situação cadastral dos subordinados NUNCA é alterada: ao reativar o superior, o que estava ativo volta a operar e o que foi desativado individualmente continua inativo.
/// <para>
/// <b>Setor compartilhado.</b> Distingue a PROPRIEDADE ADMINISTRATIVA (a organização responsável pelo cadastro do setor) do CONTEXTO ATENDIDO (a organização e a unidade da operação). Quando o setor é de OUTRA organização
/// que a atendida, o contexto opera se: a organização atendida (e a unidade atendida) estão operacionalmente ativas; o setor está cadastralmente ativo; e a abrangência configurada do setor atende o contexto. A inativação da
/// organização responsável (ou da unidade dele) NÃO bloqueia o atendimento a outras organizações ativas e autorizadas: ela bloqueia só as operações e os dados privados DELA (o contexto cuja organização é a responsável cai
/// na regra normal). A inativação não transfere a propriedade, não altera o cadastro e não amplia a abrangência. Nenhuma permissão é concedida aqui: a autorização do usuário é outra camada.
/// </para>
/// Falha fechada em qualquer incoerência.
/// </summary>
public sealed class StructureOperationGate : IStructureOperationGate
{
    private readonly IStructureStore _store;

    public StructureOperationGate(IStructureStore store)
    {
        _store = store;
    }

    public async Task<StructureOperationState> GetAsync(TenantId tenantId, Guid organizationId, Guid? businessUnitId, Guid? departmentId, CancellationToken cancellationToken = default, ReceiptEvidence? receipt = null)
    {
        ArgumentNullException.ThrowIfNull(tenantId);
        var cadeia = await _store.LoadChainAsync(tenantId, organizationId, businessUnitId, departmentId, cancellationToken);

        DateTimeOffset? desde = null;
        // R8-01: os elementos da cadeia que contribuem para o corte (quando e qual), para julgar a evidência da recepção só sobre as restaurações que alteraram ESTE contexto.
        var contribuintes = new List<(DateTimeOffset Quando, string Elemento)>();
        void Marcar(DateTimeOffset? quando, string elemento)
        {
            if (quando is { } contribuicao)
            {
                contribuintes.Add((contribuicao, elemento));
            }

            if (quando is { } q && (desde is null || q > desde))
            {
                desde = q;
            }
        }

        if (cadeia.Organization is null)
        {
            return StructureOperationState.Blocked("not-found");
        }

        if (!cadeia.Organization.IsActive)
        {
            return StructureOperationState.Blocked("organization");
        }

        Marcar(cadeia.Organization.ReactivatedAt, "organization");

        if (businessUnitId is not null)
        {
            if (cadeia.Unit is null || cadeia.Unit.OrganizationId != organizationId)
            {
                return StructureOperationState.Blocked("not-found");
            }

            if (!cadeia.Unit.IsActive)
            {
                return StructureOperationState.Blocked("business-unit");
            }

            Marcar(cadeia.Unit.ReactivatedAt, "unit");
        }

        if (departmentId is not null)
        {
            var setor = cadeia.Department;
            if (setor is null)
            {
                return StructureOperationState.Blocked("not-found");
            }

            // A organização responsável pelo cadastro (pode ser outra, no setor compartilhado) precisa existir; se é o contexto atendido, já foi avaliada acima.
            if (cadeia.DepartmentOrganization is null)
            {
                return StructureOperationState.Blocked("not-found");
            }

            var compartilhado = setor.OrganizationId != organizationId;

            // R4-02: a abrangência configurada vale para TODO contexto, inclusive o da organização responsável (propriedade administrativa não é autorização operacional) e para a unidade: retirar uma unidade (ou a própria responsável)
            // da abrangência bloqueia o que já existe nela. A regra é a mesma do diretório (Department.ServesContext). R4-05: o corte de atendimento do contexto (desde quando é atendido de forma contínua) entra em OperationalSince.
            if (!setor.ServesContext(organizationId, businessUnitId, cadeia.Coverages))
            {
                return StructureOperationState.Blocked("coverage");
            }

            Marcar(cadeia.ServedSince, "served");

            if (compartilhado)
            {
                // Ratificação 01: o contexto atendido é outro. A situação da organização responsável (e da unidade dela) NÃO entra: ela só bloqueia as operações dela.
            }
            else if (!cadeia.DepartmentOrganization.IsActive)
            {
                return StructureOperationState.Blocked("organization");
            }
            else
            {
                Marcar(cadeia.DepartmentOrganization.ReactivatedAt, "department-organization");
            }

            if (setor.BusinessUnitId is not null)
            {
                if (cadeia.DepartmentUnit is null || cadeia.DepartmentUnit.OrganizationId != setor.OrganizationId)
                {
                    return StructureOperationState.Blocked("not-found");
                }

                // A unidade do setor é da organização responsável: só bloqueia o contexto dela (mesma lógica da organização).
                if (!compartilhado)
                {
                    if (!cadeia.DepartmentUnit.IsActive)
                    {
                        return StructureOperationState.Blocked("business-unit");
                    }

                    Marcar(cadeia.DepartmentUnit.ReactivatedAt, "department-unit");
                }
            }

            if (!setor.IsActive)
            {
                return StructureOperationState.Blocked("department");
            }

            Marcar(setor.ReactivatedAt, "department");
        }

        return new StructureOperationState(true, null, desde) { ReceivedBeforeRestoration = receipt is not null && await ReceivedBeforeAsync(tenantId, cadeia, contribuintes, receipt, cancellationToken) };
    }

    /// <summary>
    /// R8-01: a mensagem chegou ANTES de uma restauração que alterou a cadeia DESTE contexto? Com o snapshot da recepção e a transação que aplicou cada restauração (colunas de txid, carimbadas por gatilho), a prova é de visibilidade transacional, sem
    /// relógio: a restauração não estava confirmada no instante da recepção (ainda em curso, ou confirmada depois). Restauração de outro contexto, abrangência que continuou atendendo o contexto e transação desfeita não aparecem na cadeia e nunca
    /// marcam. O elemento sem transação gravada (linha anterior à migração) ou o snapshot que não é confiável (evento antigo, outro cluster, texto inválido) cai no instante, como antes.
    /// </summary>
    private async Task<bool> ReceivedBeforeAsync(TenantId tenantId, StructureChain cadeia, List<(DateTimeOffset Quando, string Elemento)> contribuintes, ReceiptEvidence receipt, CancellationToken cancellationToken)
    {
        if (contribuintes.Count == 0)
        {
            return false; // contexto atendido desde sempre e nunca restaurado
        }

        var transacoes = new Dictionary<string, long?>();
        var julgamento = new ReceiptJudgement(false, false);
        if (receipt.Snapshot is { } snapshot)
        {
            var ids = await _store.LoadChainTxIdsAsync(tenantId, cadeia, cancellationToken);
            transacoes["organization"] = ids.Organization;
            transacoes["unit"] = ids.Unit;
            transacoes["department"] = ids.Department;
            transacoes["department-organization"] = ids.DepartmentOrganization;
            transacoes["department-unit"] = ids.DepartmentUnit;
            transacoes["served"] = ids.Served;
            var comTransacao = contribuintes.Select(c => transacoes[c.Elemento]).Where(t => t is not null).Select(t => t!.Value).ToList();
            if (comTransacao.Count > 0)
            {
                julgamento = await _store.JudgeReceiptAsync(comTransacao, snapshot, cancellationToken);
            }
        }

        if (julgamento.Valid && julgamento.RestoredAfter)
        {
            return true;
        }

        // Reserva por instante: os elementos sem transação gravada e, se a evidência não é confiável, todos.
        return contribuintes.Any(c => receipt.At < c.Quando && (!julgamento.Valid || !transacoes.TryGetValue(c.Elemento, out var tx) || tx is null));
    }
}
