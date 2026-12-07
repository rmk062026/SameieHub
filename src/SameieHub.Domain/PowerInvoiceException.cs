namespace SameieHub.Domain;

public enum PowerInvoiceProblem
{
    NotFound = 1,

    /// <summary>The same supplier and reference already exist for this kind of document, and that invoice is not invalid.</summary>
    Duplicate = 2,

    /// <summary>The invoice was changed since the screen was loaded, perhaps in another tab. Nothing is stored.</summary>
    ChangedInTheMeantime = 3,

    InvoiceIsInvalid = 4,

    /// <summary>The period is not known, so the invoice cannot be checked.</summary>
    PeriodMissing = 5,

    /// <summary>A registered invoice has a period; it cannot be removed again.</summary>
    PeriodCannotBeRemoved = 6,

    AlreadyChecked = 7,

    /// <summary>The lines and the totals differ, and no explanation is stated.</summary>
    UnexplainedDiscrepancy = 8,

    CorrectedInvoiceNotFound = 9,

    CorrectsItself = 10
}

/// <summary>A change of an invoice was refused. Nothing was stored.</summary>
public class PowerInvoiceException : InvalidOperationException
{
    public PowerInvoiceException(PowerInvoiceProblem problem, Exception? innerException = null)
        : base($"The change of the invoice was refused: {problem}.", innerException)
    {
        Problem = problem;
    }

    public PowerInvoiceProblem Problem { get; }
}
