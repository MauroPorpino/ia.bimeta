using IaBimeta.Identity.Domain.Licensing.Pricing;

namespace IaBimeta.Identity.Domain.Licensing;

public enum PriceTableStatus
{
    Active = 1,
    Archived = 2,
}

public enum PriceTableVersionStatus
{
    Draft = 1,
    Published = 2,
}

/// <summary>Contrato da 07.2A: SÓ dois estados (DE-E07-H01, H03). Os demais valores ficam reservados a uma migration aprovada da 07.2B; o banco recusa outros (<c>CHECK (status IN (1, 9))</c>).</summary>
public enum LicenseContractStatus
{
    Preparation = 1,
    Discarded = 9,
}

public enum SpecialConditionKind
{
    PercentDiscount = 1,
    FixedDiscount = 2,
    NegotiatedFee = 3,
}

public enum SpecialConditionStatus
{
    Registered = 1,
    Cancelled = 2,
}

/// <summary>Uma tabela comercial (catálogo da plataforma; não pertence a um tenant cliente). A moeda é fixada na criação e imutável.</summary>
public sealed class PriceTable
{
    public const int NameMaxLength = 120;
    public const int DescriptionMaxLength = 500;

    private PriceTable()
    {
        Name = null!;
        CurrencyCode = null!;
    }

    public Guid Id { get; private set; }

    public string Name { get; private set; }

    public string? Description { get; private set; }

    public string CurrencyCode { get; private set; }

    public bool IsDefault { get; private set; }

    public PriceTableStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedByUserId { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedByUserId { get; private set; }

    public int Revision { get; private set; }

    public static PriceTable Create(string? name, string? description, CurrencyCode currency, DateTimeOffset now, Guid? by)
    {
        var (nome, descricao) = ValidateTexts(name, description);
        return new PriceTable
        {
            Id = Guid.CreateVersion7(),
            Name = nome,
            Description = descricao,
            CurrencyCode = currency.Code,
            Status = PriceTableStatus.Active,
            CreatedAt = now,
            CreatedByUserId = by,
            UpdatedAt = now,
            UpdatedByUserId = by,
            Revision = 1,
        };
    }

    public void Rename(string? name, string? description, DateTimeOffset now, Guid? by)
    {
        RequireActive();
        (Name, Description) = ValidateTexts(name, description);
        Touch(now, by);
    }

    public void MarkDefault(bool isDefault, DateTimeOffset now, Guid? by)
    {
        if (isDefault)
        {
            RequireActive();
        }

        IsDefault = isDefault;
        Touch(now, by);
    }

    public void Archive(DateTimeOffset now, Guid? by)
    {
        RequireActive();
        if (IsDefault)
        {
            throw new CommercialException(CommercialErrors.DefaultConflict, "A tabela padrão não pode ser arquivada: defina outra tabela como padrão antes.", CommercialFailureKind.Conflict);
        }

        Status = PriceTableStatus.Archived;
        Touch(now, by);
    }

    public void RequireActive()
    {
        if (Status != PriceTableStatus.Active)
        {
            throw new CommercialException(CommercialErrors.TableArchived, "A tabela está arquivada.");
        }
    }

    internal void Touch(DateTimeOffset now, Guid? by)
    {
        UpdatedAt = now;
        UpdatedByUserId = by;
        Revision++;
    }

    private static (string Name, string? Description) ValidateTexts(string? name, string? description)
    {
        var nome = name?.Trim();
        if (string.IsNullOrEmpty(nome) || nome.Length > NameMaxLength || nome.Any(char.IsControl))
        {
            throw new CommercialException(CommercialErrors.InvalidInput, $"Informe o nome da tabela (até {NameMaxLength} caracteres).");
        }

        var descricao = string.IsNullOrWhiteSpace(description) ? null : description.Trim();
        if (descricao is not null && (descricao.Length > DescriptionMaxLength || descricao.Any(c => char.IsControl(c) && c is not '\n')))
        {
            throw new CommercialException(CommercialErrors.InvalidInput, $"A descrição tem no máximo {DescriptionMaxLength} caracteres.");
        }

        return (nome, descricao);
    }
}

/// <summary>Uma faixa persistida de uma versão (ordem 0, 1, 2…).</summary>
public sealed class PriceBandRow
{
    private PriceBandRow()
    {
    }

    public Guid VersionId { get; private set; }

    public int Ordinal { get; private set; }

    public int FromQuantity { get; private set; }

    public int? ToQuantity { get; private set; }

    public decimal UnitPrice { get; private set; }

    public static PriceBandRow Create(Guid versionId, int ordinal, PriceBand band) =>
        new() { VersionId = versionId, Ordinal = ordinal, FromQuantity = band.From, ToQuantity = band.To, UnitPrice = band.UnitPrice };

    public PriceBand ToBand() => new(FromQuantity, ToQuantity, UnitPrice);
}

/// <summary>
/// Uma versão de tabela: rascunho editável ou PUBLICADA, integralmente imutável (DE-E07-H14): nenhuma coluna da versão nem faixa muda depois de publicada, usada ou não. Correções por nova versão. O mínimo contratual é atributo da
/// versão (DE-E07-H24), independente da primeira faixa, só informativo na 07.2A.
/// </summary>
public sealed class PriceTableVersion
{
    private PriceTableVersion()
    {
    }

    public Guid Id { get; private set; }

    public Guid TableId { get; private set; }

    public int VersionNumber { get; private set; }

    public PriceTableVersionStatus Status { get; private set; }

    public DateOnly EffectiveFrom { get; private set; }

    public int MinimumQuantity { get; private set; }

    public string? CompositionHash { get; private set; }

    public DateTimeOffset? PublishedAt { get; private set; }

    public Guid? PublishedByUserId { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedByUserId { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedByUserId { get; private set; }

    public int Revision { get; private set; }

    public bool IsPublished => Status == PriceTableVersionStatus.Published;

    public static PriceTableVersion CreateDraft(Guid tableId, int versionNumber, DateOnly effectiveFrom, int minimumQuantity, DateTimeOffset now, Guid? by)
    {
        ValidateMinimum(minimumQuantity);
        return new PriceTableVersion
        {
            Id = Guid.CreateVersion7(),
            TableId = tableId,
            VersionNumber = versionNumber,
            Status = PriceTableVersionStatus.Draft,
            EffectiveFrom = effectiveFrom,
            MinimumQuantity = minimumQuantity,
            CreatedAt = now,
            CreatedByUserId = by,
            UpdatedAt = now,
            UpdatedByUserId = by,
            Revision = 1,
        };
    }

    public void UpdateDraft(DateOnly effectiveFrom, int minimumQuantity, DateTimeOffset now, Guid? by)
    {
        RequireDraft();
        ValidateMinimum(minimumQuantity);
        EffectiveFrom = effectiveFrom;
        MinimumQuantity = minimumQuantity;
        Touch(now, by);
    }

    public void Publish(string compositionHash, DateTimeOffset now, Guid? by)
    {
        RequireDraft();
        CompositionHash = compositionHash;
        Status = PriceTableVersionStatus.Published;
        PublishedAt = now;
        PublishedByUserId = by;
        Touch(now, by);
    }

    public void RequireDraft()
    {
        if (IsPublished)
        {
            throw new CommercialException(CommercialErrors.VersionImmutable, "A versão publicada é imutável: crie uma nova versão para corrigir.");
        }
    }

    private void Touch(DateTimeOffset now, Guid? by)
    {
        UpdatedAt = now;
        UpdatedByUserId = by;
        Revision++;
    }

    private static void ValidateMinimum(int minimum)
    {
        if (minimum < CommercialLimits.MinQuantity || minimum > CommercialLimits.MaxQuantity)
        {
            throw new CommercialException(CommercialErrors.QuantityOutOfRange, $"O mínimo contratual deve estar entre {CommercialLimits.MinQuantity} e {CommercialLimits.MaxQuantity}.");
        }
    }
}

/// <summary>
/// Contrato comercial PREPARATÓRIO de um tenant cliente (DE-E07-H01, H03, H16): só "Em preparação" ou "Descartado". Não é lido por nenhum guarda de vagas e não altera limite, usuários, sessões nem situação da empresa. O
/// <see cref="CustomerTenantId"/> vem SEMPRE do registro do Tenancy (pelo identificador da rota), nunca do corpo; a entidade NÃO é <c>ITenantOwned</c> porque é escrita no contexto da plataforma.
/// </summary>
public sealed class LicenseContract
{
    private LicenseContract()
    {
        CurrencyCode = null!;
    }

    public Guid Id { get; private set; }

    public Guid CustomerTenantId { get; private set; }

    public LicenseContractStatus Status { get; private set; }

    public string CurrencyCode { get; private set; }

    public Guid PriceTableId { get; private set; }

    public Guid PriceTableVersionId { get; private set; }

    public int LicensedQuantity { get; private set; }

    public DateOnly PlannedStartDate { get; private set; }

    public DateOnly? PlannedEndDate { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedByUserId { get; private set; }

    public DateTimeOffset UpdatedAt { get; private set; }

    public Guid? UpdatedByUserId { get; private set; }

    public DateTimeOffset? DiscardedAt { get; private set; }

    public Guid? DiscardedByUserId { get; private set; }

    public int Revision { get; private set; }

    public static LicenseContract Prepare(Guid customerTenantId, PriceTableVersion version, string currency, int quantity, DateOnly plannedStart, DateOnly? plannedEnd, DateTimeOffset now, Guid? by)
    {
        Validate(quantity, plannedStart, plannedEnd);
        return new LicenseContract
        {
            Id = Guid.CreateVersion7(),
            CustomerTenantId = customerTenantId,
            Status = LicenseContractStatus.Preparation,
            CurrencyCode = currency,
            PriceTableId = version.TableId,
            PriceTableVersionId = version.Id,
            LicensedQuantity = quantity,
            PlannedStartDate = plannedStart,
            PlannedEndDate = plannedEnd,
            CreatedAt = now,
            CreatedByUserId = by,
            UpdatedAt = now,
            UpdatedByUserId = by,
            Revision = 1,
        };
    }

    public void Change(PriceTableVersion version, int quantity, DateOnly plannedStart, DateOnly? plannedEnd, DateTimeOffset now, Guid? by)
    {
        RequirePreparation();
        Validate(quantity, plannedStart, plannedEnd);
        PriceTableId = version.TableId;
        PriceTableVersionId = version.Id;
        LicensedQuantity = quantity;
        PlannedStartDate = plannedStart;
        PlannedEndDate = plannedEnd;
        UpdatedAt = now;
        UpdatedByUserId = by;
        Revision++;
    }

    public void Discard(DateTimeOffset now, Guid? by)
    {
        RequirePreparation();
        Status = LicenseContractStatus.Discarded;
        DiscardedAt = now;
        DiscardedByUserId = by;
        UpdatedAt = now;
        UpdatedByUserId = by;
        Revision++;
    }

    public void RequirePreparation()
    {
        if (Status != LicenseContractStatus.Preparation)
        {
            throw new CommercialException(CommercialErrors.ContractNotEditable, "O contrato foi descartado e não pode ser alterado.");
        }
    }

    private static void Validate(int quantity, DateOnly plannedStart, DateOnly? plannedEnd)
    {
        if (quantity < CommercialLimits.MinQuantity || quantity > CommercialLimits.MaxQuantity)
        {
            throw new CommercialException(CommercialErrors.QuantityOutOfRange, $"A quantidade de licenças deve estar entre {CommercialLimits.MinQuantity} e {CommercialLimits.MaxQuantity}.");
        }

        if (plannedEnd is { } fim && fim < plannedStart)
        {
            throw new CommercialException(CommercialErrors.InvalidDate, "O fim planejado não pode ser anterior ao início planejado.");
        }
    }
}

/// <summary>
/// Condição especial de um contrato preparatório (DE-E07-H05, H06, H10): intervalo SEMIABERTO <c>[ValidFrom, ValidUntil)</c>, ambos no dia 1 de um mês comercial (<c>ValidUntil</c> nulo = indeterminada); uma só
/// condição registrada por período (sem sobreposição; a negociada não acumula com desconto). Valores nunca se alteram: troca = encerrar + registrar nova.
/// </summary>
public sealed class SpecialCondition
{
    private SpecialCondition()
    {
    }

    public Guid Id { get; private set; }

    public Guid ContractId { get; private set; }

    public Guid CustomerTenantId { get; private set; }

    public SpecialConditionKind Kind { get; private set; }

    public decimal? Percent { get; private set; }

    public decimal? Amount { get; private set; }

    public DateOnly ValidFrom { get; private set; }

    public DateOnly? ValidUntil { get; private set; }

    public SpecialConditionStatus Status { get; private set; }

    public DateTimeOffset CreatedAt { get; private set; }

    public Guid? CreatedByUserId { get; private set; }

    /// <summary>A data comercial do registro: base da consulta "futuras conhecidas na data" (ajuste técnico 3).</summary>
    public DateOnly RecordedOn { get; private set; }

    public DateTimeOffset? EndScheduledAt { get; private set; }

    public Guid? EndScheduledByUserId { get; private set; }

    public DateOnly? EndScheduledOn { get; private set; }

    public DateTimeOffset? CancelledAt { get; private set; }

    public Guid? CancelledByUserId { get; private set; }

    public DateOnly? CancelledOn { get; private set; }

    public int Revision { get; private set; }

    public ConditionTerms Terms => Kind switch
    {
        SpecialConditionKind.PercentDiscount => new PercentDiscountTerms(Percent!.Value),
        SpecialConditionKind.FixedDiscount => new FixedDiscountTerms(Amount!.Value),
        _ => new NegotiatedFeeTerms(Amount!.Value),
    };

    public static SpecialCondition Register(LicenseContract contract, ConditionTerms terms, DateOnly validFrom, DateOnly? validUntil, DateOnly today, DateTimeOffset now, Guid? by)
    {
        MonthlyComposer.ValidateTerms(terms);
        RequireFirstOfMonth(validFrom, "início");
        if (validUntil is { } fim)
        {
            RequireFirstOfMonth(fim, "encerramento");
            if (fim <= validFrom)
            {
                throw new CommercialException(CommercialErrors.ConditionAlignment, "O encerramento precisa ser posterior ao início.");
            }
        }

        // R-C1: nunca antes do mês do início planejado, e nunca num mês comercial já iniciado (no mínimo, o dia 1 do mês seguinte a hoje).
        var minimo = new DateOnly(contract.PlannedStartDate.Year, contract.PlannedStartDate.Month, 1);
        var seguinte = CommercialPeriod.FirstOfNextMonth(today);
        if (seguinte > minimo)
        {
            minimo = seguinte;
        }

        if (validFrom < minimo)
        {
            throw new CommercialException(CommercialErrors.ConditionAlignment, $"A condição só pode começar a partir de {minimo:dd/MM/yyyy} (dia 1 de um mês que ainda não começou e não antes do início planejado).");
        }

        var (tipo, percentual, valor) = terms switch
        {
            PercentDiscountTerms p => (SpecialConditionKind.PercentDiscount, (decimal?)p.Percent, (decimal?)null),
            FixedDiscountTerms f => (SpecialConditionKind.FixedDiscount, null, f.Amount),
            NegotiatedFeeTerms n => (SpecialConditionKind.NegotiatedFee, null, n.Amount),
            _ => throw new InvalidOperationException("Tipo de condição desconhecido."),
        };

        return new SpecialCondition
        {
            Id = Guid.CreateVersion7(),
            ContractId = contract.Id,
            CustomerTenantId = contract.CustomerTenantId,
            Kind = tipo,
            Percent = percentual,
            Amount = valor,
            ValidFrom = validFrom,
            ValidUntil = validUntil,
            Status = SpecialConditionStatus.Registered,
            CreatedAt = now,
            CreatedByUserId = by,
            RecordedOn = today,
            Revision = 1,
        };
    }

    /// <summary>R-C2: encerramento programado no dia 1 de um mês FUTURO (≥ mês seguinte a hoje) e posterior ao início; só para condição registrada ainda sem fim ou com fim posterior.</summary>
    public void ScheduleEnd(DateOnly validUntil, DateOnly today, DateTimeOffset now, Guid? by)
    {
        if (Status != SpecialConditionStatus.Registered)
        {
            throw new CommercialException(CommercialErrors.ConditionNotEndable, "Só uma condição registrada pode ter o encerramento programado.");
        }

        RequireFirstOfMonth(validUntil, "encerramento");
        if (validUntil < CommercialPeriod.FirstOfNextMonth(today) || validUntil <= ValidFrom || (ValidUntil is { } atual && validUntil >= atual))
        {
            throw new CommercialException(CommercialErrors.ConditionAlignment, "O encerramento precisa ser o dia 1 de um mês futuro, depois do início e antes do encerramento já programado.");
        }

        ValidUntil = validUntil;
        EndScheduledAt = now;
        EndScheduledByUserId = by;
        EndScheduledOn = today;
        Revision++;
    }

    /// <summary>R-C3: cancelar só ANTES do início; depois disso, só encerramento programado.</summary>
    public void Cancel(DateOnly today, DateTimeOffset now, Guid? by)
    {
        if (Status != SpecialConditionStatus.Registered || today >= ValidFrom)
        {
            throw new CommercialException(CommercialErrors.ConditionNotCancellable, "Só uma condição registrada que ainda não começou pode ser cancelada; depois do início, programe o encerramento.");
        }

        Status = SpecialConditionStatus.Cancelled;
        CancelledAt = now;
        CancelledByUserId = by;
        CancelledOn = today;
        Revision++;
    }

    /// <summary>Vigente na data (R-C7: a condição vale para meses inteiros; o motor usa a vigente no dia 1 do mês da referência).</summary>
    public bool IsEffectiveOn(DateOnly date) =>
        Status == SpecialConditionStatus.Registered && ValidFrom <= date && (ValidUntil is null || date < ValidUntil.Value);

    /// <summary>[f₁, u₁) ∩ [f₂, u₂) ≠ ∅ (u nulo = +∞).</summary>
    public static bool Overlaps(DateOnly from1, DateOnly? until1, DateOnly from2, DateOnly? until2) =>
        (until2 is null || from1 < until2.Value) && (until1 is null || from2 < until1.Value);

    private static void RequireFirstOfMonth(DateOnly date, string what)
    {
        if (date.Day != 1)
        {
            throw new CommercialException(CommercialErrors.ConditionAlignment, $"A data de {what} da condição precisa ser o dia 1 de um mês.");
        }
    }
}

/// <summary>Uma entrada do histórico comercial (somente acréscimo; o banco recusa UPDATE, DELETE e TRUNCATE). O instantâneo é JSON com valores em cadeias decimais e nunca é recalculado.</summary>
public sealed class ContractHistoryEntry
{
    private ContractHistoryEntry()
    {
        Kind = null!;
        CommercialTimeZone = null!;
        Snapshot = null!;
        CalculationRuleVersion = null!;
    }

    public Guid Id { get; private set; }

    public Guid ContractId { get; private set; }

    public Guid CustomerTenantId { get; private set; }

    public int Sequence { get; private set; }

    public string Kind { get; private set; }

    /// <summary>A data comercial em que o registro foi feito (já resolvida no fuso comercial vigente na hora).</summary>
    public DateOnly RecordedOn { get; private set; }

    public string CommercialTimeZone { get; private set; }

    public string CalculationRuleVersion { get; private set; }

    public string? CompositionHash { get; private set; }

    public string Snapshot { get; private set; }

    public Guid? ActorUserId { get; private set; }

    public string? ReasonCode { get; private set; }

    public DateTimeOffset OccurredAt { get; private set; }

    public static ContractHistoryEntry Create(LicenseContract contract, int sequence, string kind, DateOnly recordedOn, string timeZone, string? compositionHash, string snapshot, Guid? actor, string? reason, DateTimeOffset now) =>
        new()
        {
            Id = Guid.CreateVersion7(),
            ContractId = contract.Id,
            CustomerTenantId = contract.CustomerTenantId,
            Sequence = sequence,
            Kind = kind,
            RecordedOn = recordedOn,
            CommercialTimeZone = timeZone,
            CalculationRuleVersion = CalculationRule.Version,
            CompositionHash = compositionHash,
            Snapshot = snapshot,
            ActorUserId = actor,
            ReasonCode = reason,
            OccurredAt = now,
        };
}
