using IaBimeta.Identity.Domain.Licensing;

namespace IaBimeta.Identity.Application.Licensing;

/// <summary>As operações comerciais que exigem motivo (DE-E07-H19, plano §13.3).</summary>
public enum CommercialOperation
{
    PublishVersion,
    SetDefaultTable,
    ArchiveTable,
    PrepareContract,
    ChangeContract,
    DiscardContract,
    RegisterCondition,
    ScheduleConditionEnd,
    CancelCondition,
    ExpressReview,
}

/// <summary>
/// O catálogo ÚNICO de motivos comerciais (DE-E07-H19): códigos predefinidos por operação, sem texto livre, validados no backend e expostos por <c>GET /platform/commercial/reasons</c>. Classe própria, no mesmo padrão de
/// <see cref="SensitiveOperation"/>, para não expor motivos comerciais na rota de tenant (DV-2A-11). A auditoria registra o código; a descrição vem daqui.
/// </summary>
public static class CommercialReasons
{
    private static readonly IReadOnlyDictionary<CommercialOperation, string[]> Codes = new Dictionary<CommercialOperation, string[]>
    {
        [CommercialOperation.PublishVersion] = ["nova-tabela-comercial", "revisao-de-precos", "correcao-de-configuracao"],
        [CommercialOperation.SetDefaultTable] = ["mudanca-de-politica-comercial", "correcao-de-configuracao"],
        [CommercialOperation.ArchiveTable] = ["tabela-descontinuada", "correcao-de-configuracao"],
        [CommercialOperation.PrepareContract] = ["nova-contratacao-em-preparacao", "preparacao-de-regularizacao-de-legado"],
        [CommercialOperation.ChangeContract] = ["negociacao-com-o-cliente", "revisao-de-quantidade", "troca-de-versao-da-tabela", "correcao-de-configuracao"],
        [CommercialOperation.DiscardContract] = ["desistencia-do-cliente", "registro-duplicado-ou-incorreto", "correcao-de-configuracao"],
        [CommercialOperation.RegisterCondition] = ["negociacao-comercial", "retencao-de-cliente", "correcao-de-configuracao"],
        [CommercialOperation.ScheduleConditionEnd] = ["fim-da-negociacao", "revisao-comercial", "correcao-de-configuracao"],
        [CommercialOperation.CancelCondition] = ["negociacao-cancelada", "correcao-de-configuracao"],
        [CommercialOperation.ExpressReview] = ["revisao-por-ampliacao-ou-reducao", "correcao-de-configuracao"],
    };

    private static readonly IReadOnlyDictionary<string, string> Descriptions = new Dictionary<string, string>(StringComparer.Ordinal)
    {
        ["nova-tabela-comercial"] = "Nova tabela comercial",
        ["revisao-de-precos"] = "Revisão de preços",
        ["correcao-de-configuracao"] = "Correção de configuração",
        ["mudanca-de-politica-comercial"] = "Mudança de política comercial",
        ["tabela-descontinuada"] = "Tabela descontinuada",
        ["nova-contratacao-em-preparacao"] = "Nova contratação em preparação",
        ["preparacao-de-regularizacao-de-legado"] = "Preparação da regularização de empresa legada",
        ["negociacao-com-o-cliente"] = "Negociação com o cliente",
        ["revisao-de-quantidade"] = "Revisão de quantidade",
        ["troca-de-versao-da-tabela"] = "Troca de versão da tabela",
        ["desistencia-do-cliente"] = "Desistência do cliente",
        ["registro-duplicado-ou-incorreto"] = "Registro duplicado ou incorreto",
        ["negociacao-comercial"] = "Negociação comercial",
        ["retencao-de-cliente"] = "Retenção de cliente",
        ["fim-da-negociacao"] = "Fim da negociação",
        ["revisao-comercial"] = "Revisão comercial",
        ["negociacao-cancelada"] = "Negociação cancelada",
        ["revisao-por-ampliacao-ou-reducao"] = "Revisão por ampliação ou redução",
    };

    /// <summary>A operação de auditoria → a operação comercial cujo catálogo vale para o motivo (para descrever o código na trilha).</summary>
    private static readonly IReadOnlyDictionary<string, CommercialOperation> ByAuditOperation = new Dictionary<string, CommercialOperation>(StringComparer.Ordinal)
    {
        [CommercialAuditOperations.VersionPublish] = CommercialOperation.PublishVersion,
        [CommercialAuditOperations.TableSetDefault] = CommercialOperation.SetDefaultTable,
        [CommercialAuditOperations.TableArchive] = CommercialOperation.ArchiveTable,
        [CommercialAuditOperations.ContractPrepare] = CommercialOperation.PrepareContract,
        [CommercialAuditOperations.ContractChange] = CommercialOperation.ChangeContract,
        [CommercialAuditOperations.ContractDiscard] = CommercialOperation.DiscardContract,
        [CommercialAuditOperations.ConditionRegister] = CommercialOperation.RegisterCondition,
        [CommercialAuditOperations.ConditionScheduleEnd] = CommercialOperation.ScheduleConditionEnd,
        [CommercialAuditOperations.ConditionCancel] = CommercialOperation.CancelCondition,
        [CommercialAuditOperations.ExpressReview] = CommercialOperation.ExpressReview,
    };

    /// <summary>
    /// P3 (Prompt 07, H19): o motivo dos eventos DERIVADOS da revisão expressa — a substituição da mensalidade negociada numa alteração de contrato encerra, cancela ou registra condições. Esses eventos de condição levam
    /// este código do catálogo de <see cref="CommercialOperation.ExpressReview"/> (o mesmo do evento <c>condition.express-review</c> da operação principal), nunca o motivo da alteração do contrato, que é de outro catálogo.
    /// </summary>
    public const string ExpressReviewDerivedReason = "revisao-por-ampliacao-ou-reducao";

    /// <summary>
    /// Os eventos de condição podem ser derivados da revisão expressa: para eles vale TAMBÉM o catálogo dela. Os códigos da revisão expressa nunca são aceitos nas rotas diretas de condição (<see cref="Require"/> valida
    /// pelo catálogo da própria operação), então um evento de condição com esse código só nasce da revisão.
    /// </summary>
    private static readonly IReadOnlyDictionary<CommercialOperation, CommercialOperation> DerivedFrom = new Dictionary<CommercialOperation, CommercialOperation>
    {
        [CommercialOperation.RegisterCondition] = CommercialOperation.ExpressReview,
        [CommercialOperation.ScheduleConditionEnd] = CommercialOperation.ExpressReview,
        [CommercialOperation.CancelCondition] = CommercialOperation.ExpressReview,
    };

    public static IReadOnlyList<string> AllowedCodes(CommercialOperation operation) => Codes[operation];

    public static string? Describe(string code) => Descriptions.TryGetValue(code, out var d) ? d : null;

    public static IReadOnlyList<(CommercialOperation Operation, IReadOnlyList<(string Code, string Description)> Reasons)> Catalog() =>
        Enum.GetValues<CommercialOperation>()
            .Select(o => (o, (IReadOnlyList<(string Code, string Description)>)Codes[o].Select(c => (c, Descriptions[c])).ToList()))
            .ToList();

    public static bool IsRecognized(string auditOperation, string reason) =>
        ByAuditOperation.TryGetValue(auditOperation, out var op)
        && (Array.Exists(Codes[op], c => string.Equals(c, reason, StringComparison.Ordinal))
            || (DerivedFrom.TryGetValue(op, out var origem) && Array.Exists(Codes[origem], c => string.Equals(c, reason, StringComparison.Ordinal))));

    /// <summary>Exige a confirmação (quando pedida) e um código desta operação; texto livre, código de outra operação ou inexistente ⇒ 422 <c>commercial.invalid-reason</c>.</summary>
    public static string Require(CommercialOperation operation, string? reason)
    {
        var codigo = reason?.Trim();
        if (string.IsNullOrEmpty(codigo) || !Array.Exists(Codes[operation], c => string.Equals(c, codigo, StringComparison.Ordinal)))
        {
            throw new CommercialException(CommercialErrors.InvalidReason, "Escolha um dos motivos oferecidos para esta operação.");
        }

        return codigo;
    }

    public static void RequireConfirmation(bool confirmed)
    {
        if (!confirmed)
        {
            throw new CommercialException(CommercialErrors.ConfirmationRequired, "Confirme a operação para continuar.");
        }
    }
}

/// <summary>As operações de auditoria comerciais (todas sob <c>platform.commercial.</c>, na trilha do tenant técnico). Os eventos NUNCA levam preços nem valores de condição.</summary>
public static class CommercialAuditOperations
{
    public const string Prefix = "platform.commercial.";

    public const string TableCreate = Prefix + "price-table.create";
    public const string TableUpdate = Prefix + "price-table.update";
    public const string TableSetDefault = Prefix + "price-table.set-default";
    public const string TableArchive = Prefix + "price-table.archive";
    public const string VersionCreate = Prefix + "price-version.create";
    public const string VersionUpdate = Prefix + "price-version.update";
    public const string VersionDelete = Prefix + "price-version.delete";
    public const string VersionPublish = Prefix + "price-version.publish";
    public const string ContractPrepare = Prefix + "contract.prepare";
    public const string ContractChange = Prefix + "contract.change";
    public const string ContractDiscard = Prefix + "contract.discard";
    public const string ConditionRegister = Prefix + "condition.register";
    public const string ConditionScheduleEnd = Prefix + "condition.schedule-end";
    public const string ConditionCancel = Prefix + "condition.cancel";
    public const string ExpressReview = Prefix + "condition.express-review";
    public const string AccessApprove = Prefix + "access.approve";
}
