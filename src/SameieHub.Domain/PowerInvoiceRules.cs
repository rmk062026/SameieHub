namespace SameieHub.Domain;

/// <summary>
/// The rules for power invoices. Each change is planned from the register as it is stored, before anything is changed, so a
/// refused change leaves the invoice as it was. Nothing here reads a meter or a reading: what an invoice says and what the
/// meters measured are kept apart.
/// </summary>
public static class PowerInvoiceRules
{
    /// <exception cref="ArgumentException">A value is invalid.</exception>
    /// <exception cref="PowerInvoiceException">The reference exists already, or the corrected invoice is not registered.</exception>
    public static PowerInvoicePlan PlanRegister(PowerInvoiceRegister register, int chargingFacilityId, PowerInvoiceInput input, DateTime now)
    {
        var invoice = PowerInvoice.Create(chargingFacilityId, input, now);
        EnsureNoDuplicate(register, invoice.Kind, invoice.SupplierKey, invoice.ReferenceKey, null);
        EnsureCorrectedInvoice(register, input.CorrectsInvoiceId, null);

        return new PowerInvoicePlan(invoice, null);
    }

    /// <exception cref="ArgumentException">A value is invalid, or the reason is missing (ParamName "Reason").</exception>
    /// <exception cref="PowerInvoiceException">The invoice is unknown, out of date, invalid, or the change conflicts with another invoice.</exception>
    public static PowerInvoicePlan PlanCorrect(
        PowerInvoiceRegister register, int invoiceId, int expectedRevision, PowerInvoiceInput input, string reason, DateTime now)
    {
        var invoice = Find(register, invoiceId);
        EnsureRevision(invoice, expectedRevision);
        invoice.EnsureNotInvalid();
        var revision = PowerInvoiceRevision.Capture(invoice, NextRevisionNumber(register, invoice), InvoiceChangeKind.Corrected, reason, now);

        EnsureNoDuplicate(register, input.Kind, PowerInvoice.KeyOf(input.Supplier ?? string.Empty), PowerInvoice.KeyOf(input.DocumentReference ?? string.Empty), invoice.Id);
        EnsureCorrectedInvoice(register, input.CorrectsInvoiceId, invoice.Id);
        invoice.Correct(input, now);

        return new PowerInvoicePlan(invoice, revision, ReplacesLines: true);
    }

    /// <exception cref="PowerInvoiceException">The invoice is unknown, out of date, invalid, a draft, checked, or its lines and totals differ without an explanation.</exception>
    public static PowerInvoicePlan PlanCheck(PowerInvoiceRegister register, int invoiceId, int expectedRevision, string? checkedBy, DateTime now)
    {
        var invoice = Find(register, invoiceId);
        EnsureRevision(invoice, expectedRevision);
        invoice.EnsureCanBeChecked();

        if (HasUnexplainedDiscrepancy(invoice))
        {
            throw new PowerInvoiceException(PowerInvoiceProblem.UnexplainedDiscrepancy);
        }

        invoice.MarkChecked(checkedBy, now);

        return new PowerInvoicePlan(invoice, null);
    }

    /// <exception cref="ArgumentException">The reason is missing (ParamName "Reason").</exception>
    /// <exception cref="PowerInvoiceException">The invoice is unknown, out of date, or already invalid.</exception>
    public static PowerInvoicePlan PlanInvalidate(PowerInvoiceRegister register, int invoiceId, int expectedRevision, string reason, DateTime now)
    {
        var invoice = Find(register, invoiceId);
        EnsureRevision(invoice, expectedRevision);
        invoice.EnsureNotInvalid();
        var revision = PowerInvoiceRevision.Capture(invoice, NextRevisionNumber(register, invoice), InvoiceChangeKind.Invalidated, reason, now);
        invoice.Invalidate(reason, now);

        return new PowerInvoicePlan(invoice, revision);
    }

    /// <summary>The invoice with its history, the places where its figures disagree, and what to look at.</summary>
    /// <param name="today">The date in Norway, to tell dates in the future from dates that have passed.</param>
    public static PowerInvoiceReview Review(PowerInvoiceRegister register, PowerInvoice invoice, DateOnly today)
    {
        var discrepancies = FindDiscrepancies(invoice);
        var similar = FindSimilar(register, invoice);

        return new PowerInvoiceReview(
            invoice,
            register.Revisions.Where(revision => revision.PowerInvoiceId == invoice.Id).OrderBy(revision => revision.RevisionNumber).ToList(),
            discrepancies,
            FindWarnings(invoice, today, similar.Count > 0),
            FindCheckBlockers(invoice, discrepancies),
            similar);
    }

    /// <summary>
    /// The places where figures that should agree do not: the lines and the total, the VAT and the totals, and quantity times
    /// price of a line. Only figures that the document states are compared, and nothing is filled in. An amount that equals the
    /// calculated one rounded to a whole øre is no discrepancy, because a document states its amounts in whole øre.
    /// </summary>
    public static IReadOnlyList<InvoiceDiscrepancy> FindDiscrepancies(PowerInvoice invoice)
    {
        var discrepancies = new List<InvoiceDiscrepancy>();

        var linesTotal = LinesTotalToCompare(invoice);
        if (linesTotal != null)
        {
            var sum = invoice.Lines.Sum(line => line.Amount);
            if (sum != linesTotal)
            {
                discrepancies.Add(new InvoiceDiscrepancy(InvoiceDiscrepancyKind.LinesVersusTotal, sum, linesTotal.Value));
            }
        }

        if (invoice.TotalExVat != null && invoice.VatTotal != null && invoice.TotalExVat + invoice.VatTotal != invoice.TotalInclVat)
        {
            discrepancies.Add(new InvoiceDiscrepancy(InvoiceDiscrepancyKind.VatAddsUp, invoice.TotalExVat.Value + invoice.VatTotal.Value, invoice.TotalInclVat));
        }

        if (invoice.TotalExVat != null && invoice.VatTotal != null && invoice.VatRate != null)
        {
            var vat = Round(invoice.TotalExVat.Value * invoice.VatRate.Value / 100m);
            if (vat != invoice.VatTotal)
            {
                discrepancies.Add(new InvoiceDiscrepancy(InvoiceDiscrepancyKind.VatRate, vat, invoice.VatTotal.Value));
            }
        }

        foreach (var line in invoice.Lines)
        {
            if (line.Quantity != null && line.UnitPrice != null)
            {
                var amount = Round(line.Quantity.Value * line.UnitPrice.Value);
                if (amount != line.Amount)
                {
                    discrepancies.Add(new InvoiceDiscrepancy(InvoiceDiscrepancyKind.LineQuantityTimesPrice, amount, line.Amount, line.SortOrder));
                }
            }
        }

        return discrepancies;
    }

    public static bool HasUnexplainedDiscrepancy(PowerInvoice invoice)
    {
        return invoice.DiscrepancyNote == null && FindDiscrepancies(invoice).Count > 0;
    }

    /// <summary>The total the lines are compared with: the one the invoice says the lines are counted in, or null when there is none.</summary>
    private static decimal? LinesTotalToCompare(PowerInvoice invoice)
    {
        if (invoice.Lines.Count == 0)
        {
            return null;
        }

        return invoice.LineAmountBasis switch
        {
            LineAmountBasis.ExVat => invoice.TotalExVat,
            LineAmountBasis.InclVat => invoice.TotalInclVat,
            _ => null
        };
    }

    private static decimal Round(decimal amount) => decimal.Round(amount, InvoiceNumberRules.MoneyDecimals, MidpointRounding.AwayFromZero);

    private static List<InvoiceWarning> FindWarnings(PowerInvoice invoice, DateOnly today, bool hasSimilar)
    {
        var warnings = new List<InvoiceWarning>();

        if (invoice.InvoiceDate > today)
        {
            warnings.Add(InvoiceWarning.FutureInvoiceDate);
        }

        if (invoice.PeriodTo > today)
        {
            warnings.Add(InvoiceWarning.FuturePeriod);
        }

        if (invoice.TotalInclVat < 0)
        {
            warnings.Add(InvoiceWarning.NegativeAmount);
        }

        if (invoice.BilledKwh < 0)
        {
            warnings.Add(InvoiceWarning.NegativeKwh);
        }

        if (!invoice.HasPeriod)
        {
            warnings.Add(InvoiceWarning.PeriodMissing);
        }

        if (invoice.Lines.Count > 0 && LinesTotalToCompare(invoice) == null)
        {
            warnings.Add(InvoiceWarning.LinesCannotBeCompared);
        }

        if (hasSimilar)
        {
            warnings.Add(InvoiceWarning.SimilarInvoice);
        }

        return warnings;
    }

    private static List<PowerInvoiceProblem> FindCheckBlockers(PowerInvoice invoice, IReadOnlyList<InvoiceDiscrepancy> discrepancies)
    {
        var blockers = new List<PowerInvoiceProblem>();

        if (invoice.Status == InvoiceStatus.Invalid)
        {
            blockers.Add(PowerInvoiceProblem.InvoiceIsInvalid);
        }

        if (!invoice.HasPeriod)
        {
            blockers.Add(PowerInvoiceProblem.PeriodMissing);
        }

        if (invoice.Status == InvoiceStatus.Checked)
        {
            blockers.Add(PowerInvoiceProblem.AlreadyChecked);
        }

        if (discrepancies.Count > 0 && invoice.DiscrepancyNote == null)
        {
            blockers.Add(PowerInvoiceProblem.UnexplainedDiscrepancy);
        }

        return blockers;
    }

    /// <summary>Invoices of the same supplier with the same period and total, but another reference. They are only a warning.</summary>
    private static List<int> FindSimilar(PowerInvoiceRegister register, PowerInvoice invoice)
    {
        if (invoice.Status == InvoiceStatus.Invalid || !invoice.HasPeriod)
        {
            return [];
        }

        var similar = new List<int>();
        foreach (var other in register.Invoices)
        {
            var isSimilar = other.Id != invoice.Id
                && other.Status != InvoiceStatus.Invalid
                && other.SupplierKey == invoice.SupplierKey
                && other.ReferenceKey != invoice.ReferenceKey
                && other.PeriodFrom == invoice.PeriodFrom
                && other.PeriodTo == invoice.PeriodTo
                && other.TotalInclVat == invoice.TotalInclVat;

            if (isSimilar)
            {
                similar.Add(other.Id);
            }
        }

        return similar;
    }

    private static void EnsureNoDuplicate(PowerInvoiceRegister register, InvoiceKind kind, string supplierKey, string referenceKey, int? exceptInvoiceId)
    {
        foreach (var other in register.Invoices)
        {
            var isDuplicate = other.Id != exceptInvoiceId
                && other.Status != InvoiceStatus.Invalid
                && other.Kind == kind
                && other.SupplierKey == supplierKey
                && other.ReferenceKey == referenceKey;

            if (isDuplicate)
            {
                throw new PowerInvoiceException(PowerInvoiceProblem.Duplicate);
            }
        }
    }

    private static void EnsureCorrectedInvoice(PowerInvoiceRegister register, int? correctedInvoiceId, int? ownId)
    {
        if (correctedInvoiceId == null)
        {
            return;
        }

        if (correctedInvoiceId == ownId)
        {
            throw new PowerInvoiceException(PowerInvoiceProblem.CorrectsItself);
        }

        if (register.Invoices.All(invoice => invoice.Id != correctedInvoiceId))
        {
            throw new PowerInvoiceException(PowerInvoiceProblem.CorrectedInvoiceNotFound);
        }
    }

    private static PowerInvoice Find(PowerInvoiceRegister register, int invoiceId)
    {
        return register.Invoices.FirstOrDefault(invoice => invoice.Id == invoiceId)
            ?? throw new PowerInvoiceException(PowerInvoiceProblem.NotFound);
    }

    private static void EnsureRevision(PowerInvoice invoice, int expectedRevision)
    {
        if (invoice.Revision != expectedRevision)
        {
            throw new PowerInvoiceException(PowerInvoiceProblem.ChangedInTheMeantime);
        }
    }

    private static int NextRevisionNumber(PowerInvoiceRegister register, PowerInvoice invoice)
    {
        return register.Revisions.Count(revision => revision.PowerInvoiceId == invoice.Id) + 1;
    }
}
