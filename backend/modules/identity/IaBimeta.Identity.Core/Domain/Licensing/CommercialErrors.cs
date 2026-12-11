namespace IaBimeta.Identity.Domain.Licensing;

/// <summary>Um problema de validação apontado num item (por exemplo, a faixa de índice 2), para a interface marcar a linha certa.</summary>
public sealed record CommercialIssue(string Code, string Message, int? Index = null);

/// <summary>Os códigos estáveis dos erros comerciais (plano §14). A API devolve o código no corpo do problema; a interface traduz.</summary>
public static class CommercialErrors
{
    // 409
    public const string Stale = "commercial.stale";
    public const string ContractExists = "commercial.contract-exists";
    public const string ConditionOverlap = "commercial.condition-overlap";
    public const string DefaultConflict = "commercial.default-conflict";
    public const string TableNameInUse = "commercial.table-name-in-use";
    public const string VersionDateInUse = "commercial.version-date-in-use";

    // 422
    public const string BandsMustStartAtOne = "commercial.bands-must-start-at-one";
    public const string BandsGap = "commercial.bands-gap";
    public const string BandsOverlap = "commercial.bands-overlap";
    public const string BandsEmpty = "commercial.bands-empty";
    public const string OnlyLastBandUnbounded = "commercial.only-last-band-unbounded";
    public const string BandsInvalidRange = "commercial.bands-invalid-range";
    public const string VersionImmutable = "commercial.version-immutable";
    public const string CurrencyMismatch = "commercial.currency-mismatch";
    public const string CurrencyNotAllowed = "commercial.currency-not-allowed";
    public const string QuantityAboveTable = "commercial.quantity-above-table";
    public const string QuantityOutOfRange = "commercial.quantity-out-of-range";
    public const string InvalidAmount = "commercial.invalid-amount";
    public const string RetroactiveDate = "commercial.retroactive-date";
    public const string ReadjustmentDate = "commercial.readjustment-date";
    public const string ConditionAlignment = "commercial.condition-alignment";
    public const string ConditionNotCancellable = "commercial.condition-not-cancellable";
    public const string ConditionNotEndable = "commercial.condition-not-endable";
    public const string ReviewRequiredFixedDiscount = "commercial.review-required.fixed-discount";
    public const string ReviewRequiredNegotiatedFee = "commercial.review-required.negotiated-fee";
    public const string DefaultRequiresPublishedVersion = "commercial.default-requires-published-version";
    public const string PlatformTenantNotLicensable = "commercial.platform-tenant-not-licensable";
    public const string InvalidReason = "commercial.invalid-reason";
    public const string ConfirmationRequired = "commercial.confirmation-required";
    public const string VersionNotPublished = "commercial.version-not-published";
    public const string TableArchived = "commercial.table-archived";
    public const string ContractNotEditable = "commercial.contract-not-editable";
    public const string InvalidDate = "commercial.invalid-date";
    public const string InvalidInput = "commercial.invalid-input";
    public const string TooManyEvents = "commercial.too-many-events";
}

/// <summary>O tipo HTTP de uma recusa comercial.</summary>
public enum CommercialFailureKind
{
    /// <summary>422: regra de negócio ou dado inválido.</summary>
    Validation,

    /// <summary>409: conflito de concorrência ou de unicidade.</summary>
    Conflict,
}

/// <summary>Recusa de uma regra comercial, com código estável e, quando houver, os problemas por item.</summary>
public sealed class CommercialException : Exception
{
    public CommercialException(string code, string message, CommercialFailureKind kind = CommercialFailureKind.Validation, IReadOnlyList<CommercialIssue>? issues = null)
        : base(message)
    {
        Code = code;
        Kind = kind;
        Issues = issues ?? Array.Empty<CommercialIssue>();
    }

    public string Code { get; }

    public CommercialFailureKind Kind { get; }

    public IReadOnlyList<CommercialIssue> Issues { get; }

    public static CommercialException Conflict(string code, string message) => new(code, message, CommercialFailureKind.Conflict);
}
