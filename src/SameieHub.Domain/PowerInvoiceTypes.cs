namespace SameieHub.Domain;

/// <summary>What kind of document it is. A credit note has negative amounts, which are valid.</summary>
public enum InvoiceKind
{
    Invoice = 1,
    CreditNote = 2,

    /// <summary>An invoice for money paid in advance (akonto).</summary>
    Prepayment = 3,
    Other = 4
}

/// <summary>What the document is for, so electricity and grid rent can be told apart in a list. Never required.</summary>
public enum InvoiceServiceKind
{
    NotStated = 1,
    Energy = 2,
    Grid = 3,
    Combined = 4,
    Other = 5
}

public enum InvoiceStatus
{
    /// <summary>Stored incomplete: the period is not known. It cannot be checked.</summary>
    Draft = 1,

    Registered = 2,

    /// <summary>A person has confirmed the invoice. Any change makes it <see cref="Registered"/> again.</summary>
    Checked = 3,

    /// <summary>Entered by mistake or replaced. It is kept with its history and never changed.</summary>
    Invalid = 4
}

/// <summary>Whether the amounts on the lines are with or without VAT, as the document states it.</summary>
public enum LineAmountBasis
{
    NotStated = 1,
    ExVat = 2,
    InclVat = 3
}

public enum InvoiceLineKind
{
    Energy = 1,
    GridRent = 2,
    Tax = 3,

    /// <summary>Electricity support. Normally a negative amount.</summary>
    Support = 4,

    /// <summary>A prepayment that is deducted. Normally a negative amount.</summary>
    PrepaymentDeduction = 5,

    Rounding = 6,
    Other = 7
}

/// <summary>Chosen by the person who registers the line. It is never derived from the line.</summary>
public enum InvoiceCostType
{
    Unspecified = 1,
    Variable = 2,
    Fixed = 3
}

public enum InvoiceLineUnit
{
    NotStated = 1,
    Kwh = 2,
    Month = 3,
    Day = 4,
    Kw = 5,
    Other = 6
}

public enum InvoiceChangeKind
{
    Corrected = 1,
    Invalidated = 2
}

/// <summary>One line of an invoice as the document states it. Nothing in it is calculated.</summary>
/// <param name="Amount">With or without VAT as <see cref="PowerInvoiceInput.LineAmountBasis"/> says. May be negative.</param>
/// <param name="Quantity">For example 800 (kWh) or 1 (month). Not part of any sum: the kWh of different lines overlap.</param>
/// <param name="UnitText">Required when the unit is <see cref="InvoiceLineUnit.Other"/>, and not allowed otherwise.</param>
/// <param name="UnitPrice">Only when the document states it.</param>
public record PowerInvoiceLineInput(
    string Description,
    decimal Amount,
    InvoiceLineKind Kind = InvoiceLineKind.Other,
    InvoiceCostType CostType = InvoiceCostType.Unspecified,
    decimal? Quantity = null,
    InvoiceLineUnit Unit = InvoiceLineUnit.NotStated,
    string? UnitText = null,
    decimal? UnitPrice = null);

/// <summary>
/// What a person enters for an invoice. Only the supplier, the reference, the invoice date and the total including VAT are
/// always required; the period is required before the invoice can leave the draft. Everything else is stated only when the
/// document states it, and a value that is not stated is never calculated.
/// </summary>
public record PowerInvoiceInput
{
    public required string Supplier { get; init; }

    public required string DocumentReference { get; init; }

    public InvoiceKind Kind { get; init; } = InvoiceKind.Invoice;

    public InvoiceServiceKind Service { get; init; } = InvoiceServiceKind.NotStated;

    public required DateOnly InvoiceDate { get; init; }

    public DateOnly? DueDate { get; init; }

    /// <summary>Both period dates are stated, or neither.</summary>
    public DateOnly? PeriodFrom { get; init; }

    public DateOnly? PeriodTo { get; init; }

    /// <summary>May be negative (a credit note).</summary>
    public required decimal TotalInclVat { get; init; }

    public decimal? TotalExVat { get; init; }

    /// <summary>Only when the document states one rate for all of it, in percent. Empty when there are several rates.</summary>
    public decimal? VatRate { get; init; }

    public decimal? VatTotal { get; init; }

    public LineAmountBasis LineAmountBasis { get; init; } = LineAmountBasis.NotStated;

    /// <summary>The kWh the document states. It belongs to this document: it is never added to the kWh of another invoice.</summary>
    public decimal? BilledKwh { get; init; }

    public int? CorrectsInvoiceId { get; init; }

    /// <summary>The reference of the document that is corrected, when that document is not registered here.</summary>
    public string? CorrectsReferenceText { get; init; }

    /// <summary>Why the lines and the totals differ, when they do.</summary>
    public string? DiscrepancyNote { get; init; }

    public string? Notes { get; init; }

    public IReadOnlyList<PowerInvoiceLineInput> Lines { get; init; } = [];
}
