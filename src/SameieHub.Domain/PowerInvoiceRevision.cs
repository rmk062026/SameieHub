using System.Text.Json;
using System.Text.Json.Serialization;

namespace SameieHub.Domain;

/// <summary>One line of an invoice as it was before a change.</summary>
public record PowerInvoiceLineSnapshot(
    int SortOrder,
    string Description,
    InvoiceLineKind Kind,
    InvoiceCostType CostType,
    decimal? Quantity,
    InvoiceLineUnit Unit,
    string? UnitText,
    decimal? UnitPrice,
    decimal Amount);

/// <summary>An invoice as it was before a change: the header and every line.</summary>
public record PowerInvoiceSnapshot(
    InvoiceKind Kind,
    InvoiceServiceKind Service,
    string Supplier,
    string DocumentReference,
    DateOnly InvoiceDate,
    DateOnly? DueDate,
    DateOnly? PeriodFrom,
    DateOnly? PeriodTo,
    decimal TotalInclVat,
    decimal? TotalExVat,
    decimal? VatRate,
    decimal? VatTotal,
    LineAmountBasis LineAmountBasis,
    decimal? BilledKwh,
    int? CorrectsInvoiceId,
    string? CorrectsReferenceText,
    string? DiscrepancyNote,
    string? Notes,
    InvoiceStatus Status,
    int Revision,
    DateTime? CheckedAt,
    string? CheckedBy,
    IReadOnlyList<PowerInvoiceLineSnapshot> Lines);

/// <summary>
/// One change of an invoice: what the invoice said before the change, when it was changed and why. Revisions are only ever
/// added. The values are kept as one block of text, so the history of an invoice never depends on the columns of the invoice.
/// </summary>
public class PowerInvoiceRevision
{
    private static readonly JsonSerializerOptions SnapshotOptions = new() { Converters = { new JsonStringEnumConverter() } };

    public int Id { get; private set; }

    public int PowerInvoiceId { get; private set; }

    /// <summary>1 for the first change of the invoice, then 2, 3 and so on.</summary>
    public int RevisionNumber { get; private set; }

    public InvoiceChangeKind ChangeKind { get; private set; }

    /// <summary>The invoice before the change, as JSON. Read it with <see cref="ReadSnapshot"/>.</summary>
    public string SnapshotJson { get; private set; } = string.Empty;

    /// <summary>UTC.</summary>
    public DateTime ChangedAt { get; private set; }

    public string Reason { get; private set; } = string.Empty;

    // Used by EF Core when it reads a revision from the database.
    private PowerInvoiceRevision()
    {
    }

    /// <summary>Records the invoice as it is now, so it must be called before the invoice is changed.</summary>
    /// <exception cref="ArgumentException">The reason is missing or too long (ParamName "Reason").</exception>
    public static PowerInvoiceRevision Capture(
        PowerInvoice invoice, int revisionNumber, InvoiceChangeKind changeKind, string reason, DateTime changedAt)
    {
        TextRules.EnsurePositiveId(invoice.Id, nameof(invoice));
        TextRules.EnsurePositiveId(revisionNumber, nameof(revisionNumber));
        TextRules.EnsureUtc(changedAt, nameof(changedAt));

        return new PowerInvoiceRevision
        {
            PowerInvoiceId = invoice.Id,
            RevisionNumber = revisionNumber,
            ChangeKind = changeKind,
            SnapshotJson = JsonSerializer.Serialize(Snapshot(invoice), SnapshotOptions),
            ChangedAt = changedAt,
            Reason = TextRules.NormalizeRequired(reason, PowerInvoice.MaxReasonLength, nameof(Reason))
        };
    }

    public PowerInvoiceSnapshot ReadSnapshot()
    {
        return JsonSerializer.Deserialize<PowerInvoiceSnapshot>(SnapshotJson, SnapshotOptions)
            ?? throw new InvalidOperationException("The revision holds no invoice.");
    }

    /// <summary>Called by a repository when the revision is stored. The Id can only be assigned once.</summary>
    public void AssignId(int id)
    {
        TextRules.EnsurePositiveId(id, nameof(id));

        if (Id != 0)
        {
            throw new InvalidOperationException("The revision already has an Id.");
        }

        Id = id;
    }

    private static PowerInvoiceSnapshot Snapshot(PowerInvoice invoice)
    {
        var lines = invoice.Lines
            .Select(line => new PowerInvoiceLineSnapshot(
                line.SortOrder, line.Description, line.Kind, line.CostType, line.Quantity, line.Unit, line.UnitText, line.UnitPrice, line.Amount))
            .ToList();

        return new PowerInvoiceSnapshot(
            invoice.Kind, invoice.Service, invoice.Supplier, invoice.DocumentReference, invoice.InvoiceDate, invoice.DueDate,
            invoice.PeriodFrom, invoice.PeriodTo, invoice.TotalInclVat, invoice.TotalExVat, invoice.VatRate, invoice.VatTotal,
            invoice.LineAmountBasis, invoice.BilledKwh, invoice.CorrectsInvoiceId, invoice.CorrectsReferenceText,
            invoice.DiscrepancyNote, invoice.Notes, invoice.Status, invoice.Revision, invoice.CheckedAt, invoice.CheckedBy, lines);
    }
}
