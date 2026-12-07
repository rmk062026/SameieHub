namespace SameieHub.Domain;

/// <summary>
/// One document from a supplier: an invoice, a credit note or a prepayment, as the document states it. The amounts of an
/// invoice are kept apart from what the meters measured: nothing here is calculated from readings, and nothing is divided
/// between housing units. Every change of a registered invoice is kept as a <see cref="PowerInvoiceRevision"/>.
/// </summary>
public class PowerInvoice
{
    public const int MaxSupplierLength = 100;
    public const int MaxReferenceLength = 50;
    public const int MaxNotesLength = 500;
    public const int MaxReasonLength = 500;
    public const int MaxCheckedByLength = 100;
    public const int MaxLines = 200;

    public static readonly DateOnly MinDate = new(2000, 1, 1);
    public static readonly DateOnly MaxDate = new(2100, 12, 31);

    private readonly List<PowerInvoiceLine> _lines = [];

    public int Id { get; private set; }

    /// <summary>Identifies the invoice outside this database. It never changes.</summary>
    public Guid PublicId { get; private set; }

    public int ChargingFacilityId { get; private set; }

    public InvoiceKind Kind { get; private set; }

    public InvoiceServiceKind Service { get; private set; }

    public string Supplier { get; private set; } = string.Empty;

    /// <summary>The supplier without regard to case and extra spaces. Used to find duplicates.</summary>
    public string SupplierKey { get; private set; } = string.Empty;

    public string DocumentReference { get; private set; } = string.Empty;

    /// <summary>The reference without regard to case and extra spaces. Used to find duplicates.</summary>
    public string ReferenceKey { get; private set; } = string.Empty;

    public DateOnly InvoiceDate { get; private set; }

    public DateOnly? DueDate { get; private set; }

    public DateOnly? PeriodFrom { get; private set; }

    public DateOnly? PeriodTo { get; private set; }

    public decimal TotalInclVat { get; private set; }

    public decimal? TotalExVat { get; private set; }

    public decimal? VatRate { get; private set; }

    public decimal? VatTotal { get; private set; }

    public LineAmountBasis LineAmountBasis { get; private set; }

    public decimal? BilledKwh { get; private set; }

    public int? CorrectsInvoiceId { get; private set; }

    public string? CorrectsReferenceText { get; private set; }

    public string? DiscrepancyNote { get; private set; }

    public string? Notes { get; private set; }

    public InvoiceStatus Status { get; private set; }

    /// <summary>Counts every change. A screen that shows an older number is out of date, so a decision made on it is refused.</summary>
    public int Revision { get; private set; }

    /// <summary>UTC. Cleared by every change of the invoice.</summary>
    public DateTime? CheckedAt { get; private set; }

    public string? CheckedBy { get; private set; }

    public string? InvalidReason { get; private set; }

    /// <summary>UTC.</summary>
    public DateTime? InvalidatedAt { get; private set; }

    /// <summary>UTC.</summary>
    public DateTime CreatedAt { get; private set; }

    /// <summary>UTC.</summary>
    public DateTime UpdatedAt { get; private set; }

    public IReadOnlyList<PowerInvoiceLine> Lines => _lines;

    public bool HasPeriod => PeriodFrom != null;

    // Used by EF Core when it reads an invoice from the database.
    private PowerInvoice()
    {
    }

    /// <exception cref="ArgumentException">A value is invalid (ParamName is the name of the field).</exception>
    public static PowerInvoice Create(int chargingFacilityId, PowerInvoiceInput input, DateTime now)
    {
        TextRules.EnsurePositiveId(chargingFacilityId, nameof(chargingFacilityId));
        TextRules.EnsureUtc(now, nameof(now));

        var invoice = new PowerInvoice { PublicId = Guid.NewGuid(), ChargingFacilityId = chargingFacilityId, Revision = 1, CreatedAt = now };
        invoice.Apply(input, now);
        invoice.Status = invoice.HasPeriod ? InvoiceStatus.Registered : InvoiceStatus.Draft;

        return invoice;
    }

    /// <summary>The text without regard to case and extra spaces.</summary>
    public static string KeyOf(string text)
    {
        return string.Join(' ', text.Split((char[]?)null, StringSplitOptions.RemoveEmptyEntries)).ToUpperInvariant();
    }

    /// <summary>
    /// Replaces everything the document states. A draft with a period becomes registered, a checked invoice becomes
    /// registered, and the check is cleared. The earlier values are kept by the revision the rules make before this is called.
    /// </summary>
    /// <exception cref="ArgumentException">A value is invalid. Nothing is changed.</exception>
    /// <exception cref="PowerInvoiceException">The invoice is invalid, or a registered invoice would lose its period.</exception>
    public void Correct(PowerInvoiceInput input, DateTime now)
    {
        TextRules.EnsureUtc(now, nameof(now));
        EnsureNotInvalid();

        if (input.PeriodFrom == null && Status != InvoiceStatus.Draft)
        {
            throw new PowerInvoiceException(PowerInvoiceProblem.PeriodCannotBeRemoved);
        }

        Apply(input, now);
        Status = HasPeriod ? InvoiceStatus.Registered : InvoiceStatus.Draft;
        CheckedAt = null;
        CheckedBy = null;
        Revision++;
    }

    /// <summary>Whether the lines and the totals agree is decided by <see cref="PowerInvoiceRules"/> before this is called.</summary>
    /// <exception cref="PowerInvoiceException">The invoice is invalid, not complete, or already checked.</exception>
    public void MarkChecked(string? checkedBy, DateTime now)
    {
        TextRules.EnsureUtc(now, nameof(now));
        var name = TextRules.NormalizeOptional(checkedBy, MaxCheckedByLength, nameof(CheckedBy));
        EnsureCanBeChecked();

        Status = InvoiceStatus.Checked;
        CheckedAt = now;
        CheckedBy = name;
        UpdatedAt = now;
        Revision++;
    }

    /// <exception cref="PowerInvoiceException">The invoice is invalid, a draft, or already checked.</exception>
    internal void EnsureCanBeChecked()
    {
        EnsureNotInvalid();

        if (Status == InvoiceStatus.Draft)
        {
            throw new PowerInvoiceException(PowerInvoiceProblem.PeriodMissing);
        }

        if (Status == InvoiceStatus.Checked)
        {
            throw new PowerInvoiceException(PowerInvoiceProblem.AlreadyChecked);
        }
    }

    /// <exception cref="ArgumentException">The reason is missing or too long (ParamName "Reason").</exception>
    /// <exception cref="PowerInvoiceException">The invoice is already invalid.</exception>
    public void Invalidate(string reason, DateTime now)
    {
        TextRules.EnsureUtc(now, nameof(now));
        var normalized = TextRules.NormalizeRequired(reason, MaxReasonLength, "Reason");
        EnsureNotInvalid();

        Status = InvoiceStatus.Invalid;
        InvalidReason = normalized;
        InvalidatedAt = now;
        UpdatedAt = now;
        Revision++;
    }

    /// <summary>Called by a repository when the invoice is stored. The Id can only be assigned once.</summary>
    public void AssignId(int id)
    {
        TextRules.EnsurePositiveId(id, nameof(id));

        if (Id != 0)
        {
            throw new InvalidOperationException("The invoice already has an Id.");
        }

        Id = id;
    }

    internal void EnsureNotInvalid()
    {
        if (Status == InvoiceStatus.Invalid)
        {
            throw new PowerInvoiceException(PowerInvoiceProblem.InvoiceIsInvalid);
        }
    }

    /// <summary>Checks every value first and changes the invoice only when all of them are valid.</summary>
    private void Apply(PowerInvoiceInput input, DateTime now)
    {
        var supplier = TextRules.NormalizeRequired(input.Supplier, MaxSupplierLength, nameof(Supplier));
        var reference = TextRules.NormalizeRequired(input.DocumentReference, MaxReferenceLength, nameof(DocumentReference));
        EnsureDate(input.InvoiceDate, nameof(InvoiceDate));
        EnsurePeriod(input);
        EnsureDueDate(input);
        var totalInclVat = InvoiceNumberRules.EnsureMoney(input.TotalInclVat, nameof(TotalInclVat));
        var totalExVat = InvoiceNumberRules.EnsureMoney(input.TotalExVat, nameof(TotalExVat));
        var vatTotal = InvoiceNumberRules.EnsureMoney(input.VatTotal, nameof(VatTotal));
        EnsureVatRate(input.VatRate);
        var billedKwh = InvoiceNumberRules.EnsureQuantity(input.BilledKwh, nameof(BilledKwh));
        var correctsText = TextRules.NormalizeOptional(input.CorrectsReferenceText, MaxReferenceLength, nameof(CorrectsReferenceText));
        var discrepancyNote = TextRules.NormalizeOptional(input.DiscrepancyNote, MaxNotesLength, nameof(DiscrepancyNote));
        var notes = TextRules.NormalizeOptional(input.Notes, MaxNotesLength, nameof(Notes));
        var lines = CreateLines(input.Lines);

        Kind = input.Kind;
        Service = input.Service;
        Supplier = supplier;
        SupplierKey = KeyOf(supplier);
        DocumentReference = reference;
        ReferenceKey = KeyOf(reference);
        InvoiceDate = input.InvoiceDate;
        DueDate = input.DueDate;
        PeriodFrom = input.PeriodFrom;
        PeriodTo = input.PeriodTo;
        TotalInclVat = totalInclVat;
        TotalExVat = totalExVat;
        VatRate = input.VatRate;
        VatTotal = vatTotal;
        LineAmountBasis = input.LineAmountBasis;
        BilledKwh = billedKwh;
        CorrectsInvoiceId = input.CorrectsInvoiceId;
        CorrectsReferenceText = correctsText;
        DiscrepancyNote = discrepancyNote;
        Notes = notes;
        UpdatedAt = now;

        _lines.Clear();
        _lines.AddRange(lines);
    }

    private static void EnsureDate(DateOnly date, string field)
    {
        if (date < MinDate || date > MaxDate)
        {
            throw new ArgumentException($"{field} must be from {MinDate} to {MaxDate}.", field);
        }
    }

    private static void EnsurePeriod(PowerInvoiceInput input)
    {
        if (input.PeriodFrom == null && input.PeriodTo != null)
        {
            throw new ArgumentException("PeriodFrom is required when PeriodTo is stated.", nameof(PeriodFrom));
        }

        if (input.PeriodFrom != null && input.PeriodTo == null)
        {
            throw new ArgumentException("PeriodTo is required when PeriodFrom is stated.", nameof(PeriodTo));
        }

        if (input.PeriodFrom != null)
        {
            EnsureDate(input.PeriodFrom.Value, nameof(PeriodFrom));
            EnsureDate(input.PeriodTo!.Value, nameof(PeriodTo));

            if (input.PeriodTo < input.PeriodFrom)
            {
                throw new ArgumentException("The period cannot end before it starts.", nameof(PeriodTo));
            }
        }
    }

    private static void EnsureDueDate(PowerInvoiceInput input)
    {
        if (input.DueDate != null)
        {
            EnsureDate(input.DueDate.Value, nameof(DueDate));

            if (input.DueDate < input.InvoiceDate)
            {
                throw new ArgumentException("The due date cannot be before the invoice date.", nameof(DueDate));
            }
        }
    }

    private static void EnsureVatRate(decimal? rate)
    {
        if (rate != null && (rate < 0 || rate > 100 || decimal.Round(rate.Value, 2) != rate))
        {
            throw new ArgumentException("VatRate must be from 0 to 100 percent with at most two decimals.", nameof(VatRate));
        }
    }

    private static List<PowerInvoiceLine> CreateLines(IReadOnlyList<PowerInvoiceLineInput> inputs)
    {
        if (inputs.Count > MaxLines)
        {
            throw new ArgumentException($"An invoice can have at most {MaxLines} lines.", "Lines");
        }

        var lines = new List<PowerInvoiceLine>();
        foreach (var input in inputs)
        {
            lines.Add(PowerInvoiceLine.Create(input, lines.Count + 1));
        }

        return lines;
    }
}
