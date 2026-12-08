using SameieHub.Domain;

namespace SameieHub.Tests.Fakes;

/// <summary>
/// Holds the invoices in memory. It hands out the stored objects themselves, so the rules must validate before they change
/// anything. Unlike the real repository it knows nothing about the database indexes or about concurrent changes; those are
/// tested against SQLite.
/// </summary>
public class FakePowerInvoiceRepository : IPowerInvoiceRepository
{
    private readonly List<PowerInvoice> _invoices = [];
    private readonly List<PowerInvoiceRevision> _revisions = [];

    public Task<PowerInvoiceRegister> ReadAsync()
    {
        return Task.FromResult(new PowerInvoiceRegister(_invoices.ToList(), _revisions.ToList()));
    }

    public async Task SaveAsync(Func<PowerInvoiceRegister, PowerInvoicePlan> plan)
    {
        var change = plan(await ReadAsync());

        if (change.Invoice.Id == 0)
        {
            change.Invoice.AssignId(_invoices.Count + 1);
            _invoices.Add(change.Invoice);
        }

        if (change.Revision != null)
        {
            change.Revision.AssignId(_revisions.Count + 1);
            _revisions.Add(change.Revision);
        }
    }
}
