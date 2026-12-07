namespace SameieHub.Domain;

public enum InvoiceDiscrepancyKind
{
    /// <summary>The sum of the lines is not the total, counted the way <see cref="LineAmountBasis"/> says.</summary>
    LinesVersusTotal = 1,

    /// <summary>The total excluding VAT plus the VAT is not the total including VAT.</summary>
    VatAddsUp = 2,

    /// <summary>The stated VAT rate of the total excluding VAT does not give the stated VAT, not even rounded to a whole øre.</summary>
    VatRate = 3,

    /// <summary>The quantity times the unit price of a line does not give its amount, not even rounded to a whole øre.</summary>
    LineQuantityTimesPrice = 4
}

/// <summary>A place where two figures of the document that should agree do not. It is shown and must be explained, never hidden.</summary>
/// <param name="Expected">What the other figures of the document give.</param>
/// <param name="Stated">What the document states.</param>
/// <param name="LineNumber">The line, counted from 1, for <see cref="InvoiceDiscrepancyKind.LineQuantityTimesPrice"/>.</param>
public record InvoiceDiscrepancy(InvoiceDiscrepancyKind Kind, decimal Expected, decimal Stated, int? LineNumber = null)
{
    public decimal Difference => Stated - Expected;
}

public enum InvoiceWarning
{
    FutureInvoiceDate = 1,
    FuturePeriod = 2,
    NegativeAmount = 3,
    NegativeKwh = 4,

    /// <summary>The period is not known, so the invoice is a draft.</summary>
    PeriodMissing = 5,

    /// <summary>The invoice has lines, but does not say whether they include VAT, so they are not compared with a total.</summary>
    LinesCannotBeCompared = 6,

    /// <summary>Another invoice has the same supplier, period and total. It could be the same document entered twice.</summary>
    SimilarInvoice = 7
}

/// <summary>An invoice with its history and what a person should look at. Nothing in it is stored.</summary>
/// <param name="Revisions">Oldest first.</param>
/// <param name="CheckBlockers">What stops the invoice from being checked. Empty when it can be.</param>
/// <param name="SimilarInvoiceIds">The invoices that give <see cref="InvoiceWarning.SimilarInvoice"/>.</param>
public record PowerInvoiceReview(
    PowerInvoice Invoice,
    IReadOnlyList<PowerInvoiceRevision> Revisions,
    IReadOnlyList<InvoiceDiscrepancy> Discrepancies,
    IReadOnlyList<InvoiceWarning> Warnings,
    IReadOnlyList<PowerInvoiceProblem> CheckBlockers,
    IReadOnlyList<int> SimilarInvoiceIds);
