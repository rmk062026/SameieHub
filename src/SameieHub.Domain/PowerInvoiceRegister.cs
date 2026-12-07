namespace SameieHub.Domain;

/// <summary>Everything stored about power invoices, read in one go. There are few invoices, so the rules read them all.</summary>
/// <param name="Invoices">With their lines, oldest registered first.</param>
public record PowerInvoiceRegister(IReadOnlyList<PowerInvoice> Invoices, IReadOnlyList<PowerInvoiceRevision> Revisions);

/// <summary>
/// One change of an invoice, decided by <see cref="PowerInvoiceRules"/>. The invoice has an Id of 0 when it is new.
/// </summary>
/// <param name="Revision">What the invoice said before the change, or null when nothing needs to be kept.</param>
/// <param name="ReplacesLines">True when the invoice carries new lines that replace the stored ones.</param>
public record PowerInvoicePlan(PowerInvoice Invoice, PowerInvoiceRevision? Revision, bool ReplacesLines = false);

public interface IPowerInvoiceRepository
{
    Task<PowerInvoiceRegister> ReadAsync();

    /// <summary>
    /// Reads the register in a database transaction, lets <paramref name="plan"/> decide the change from it, and stores the
    /// result in the same transaction, so the plan is made from what is stored at that moment. If the plan throws, or storing
    /// fails, nothing is stored. When the task completes, the Ids have been assigned.
    /// </summary>
    /// <exception cref="PowerInvoiceException">The database refused the change because another invoice already has the reference, or the invoice was changed in the meantime.</exception>
    Task SaveAsync(Func<PowerInvoiceRegister, PowerInvoicePlan> plan);
}
