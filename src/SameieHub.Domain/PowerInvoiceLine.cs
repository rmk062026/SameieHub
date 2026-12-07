namespace SameieHub.Domain;

/// <summary>
/// One line of a <see cref="PowerInvoice"/>, as the document states it. A line is replaced as a whole when the invoice is
/// corrected; the earlier lines are kept in the revision of the invoice.
/// </summary>
public class PowerInvoiceLine
{
    public const int MaxDescriptionLength = 200;
    public const int MaxUnitTextLength = 30;

    public int Id { get; private set; }

    public int PowerInvoiceId { get; private set; }

    /// <summary>1, 2, 3 and so on, in the order of the document.</summary>
    public int SortOrder { get; private set; }

    public string Description { get; private set; } = string.Empty;

    public InvoiceLineKind Kind { get; private set; }

    public InvoiceCostType CostType { get; private set; }

    public decimal? Quantity { get; private set; }

    public InvoiceLineUnit Unit { get; private set; }

    public string? UnitText { get; private set; }

    public decimal? UnitPrice { get; private set; }

    /// <summary>With or without VAT as the invoice states. May be negative.</summary>
    public decimal Amount { get; private set; }

    // Used by EF Core when it reads a line from the database.
    private PowerInvoiceLine()
    {
    }

    /// <exception cref="ArgumentException">A value is invalid (ParamName "Description", "Quantity", "UnitText", "UnitPrice" or "Amount").</exception>
    internal static PowerInvoiceLine Create(PowerInvoiceLineInput input, int sortOrder)
    {
        var unitText = TextRules.NormalizeOptional(input.UnitText, MaxUnitTextLength, nameof(UnitText));
        if (input.Unit == InvoiceLineUnit.Other != (unitText != null))
        {
            throw new ArgumentException("UnitText is required for the unit Other, and not allowed for any other unit.", nameof(UnitText));
        }

        return new PowerInvoiceLine
        {
            SortOrder = sortOrder,
            Description = TextRules.NormalizeRequired(input.Description, MaxDescriptionLength, nameof(Description)),
            Kind = input.Kind,
            CostType = input.CostType,
            Quantity = InvoiceNumberRules.EnsureQuantity(input.Quantity, nameof(Quantity)),
            Unit = input.Unit,
            UnitText = unitText,
            UnitPrice = InvoiceNumberRules.EnsureUnitPrice(input.UnitPrice, nameof(UnitPrice)),
            Amount = InvoiceNumberRules.EnsureMoney(input.Amount, nameof(Amount))
        };
    }
}
