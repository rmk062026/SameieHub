using Microsoft.EntityFrameworkCore;
using SameieHub.Domain;

namespace SameieHub.Infrastructure.Persistence;

/// <summary>
/// Stores the power invoices. Every change begins a transaction, reads the register in it, lets the domain plan the change
/// and saves the result, so the plan is made from what is stored at that moment. If anything throws, nothing is committed.
/// </summary>
public class EfPowerInvoiceRepository : IPowerInvoiceRepository
{
    private const string ReferenceIndex = "PowerInvoices.SupplierKey, PowerInvoices.ReferenceKey, PowerInvoices.Kind";
    private const string RevisionNumberIndex = "PowerInvoiceRevisions.PowerInvoiceId, PowerInvoiceRevisions.RevisionNumber";

    private readonly IDbContextFactory<SameieHubDbContext> _contextFactory;

    public EfPowerInvoiceRepository(IDbContextFactory<SameieHubDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<PowerInvoiceRegister> ReadAsync()
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync();

        return await ReadAsync(context);
    }

    public async Task SaveAsync(Func<PowerInvoiceRegister, PowerInvoicePlan> plan)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync();

        var change = plan(await ReadAsync(context));

        try
        {
            await StoreAsync(context, change);
            await transaction.CommitAsync();
        }
        catch (DbUpdateException exception) when (SqliteConstraintErrors.IsUniqueViolation(exception, ReferenceIndex))
        {
            throw new PowerInvoiceException(PowerInvoiceProblem.Duplicate, exception);
        }
        catch (DbUpdateException exception) when (SqliteConstraintErrors.IsUniqueViolation(exception, RevisionNumberIndex))
        {
            throw new PowerInvoiceException(PowerInvoiceProblem.ChangedInTheMeantime, exception);
        }
    }

    private static async Task StoreAsync(SameieHubDbContext context, PowerInvoicePlan change)
    {
        if (change.ReplacesLines)
        {
            // The invoice carries its new lines; the stored ones are removed, and their values are in the revision.
            await context.PowerInvoiceLines.Where(line => line.PowerInvoiceId == change.Invoice.Id).ExecuteDeleteAsync();
            context.PowerInvoices.Update(change.Invoice);
        }
        else if (change.Invoice.Id == 0)
        {
            context.PowerInvoices.Add(change.Invoice);
        }
        else
        {
            // Only the invoice itself changes. Its lines are attached as they are, so they are not written again.
            context.PowerInvoices.Attach(change.Invoice);
            context.Entry(change.Invoice).State = EntityState.Modified;
        }

        if (change.Revision != null)
        {
            context.PowerInvoiceRevisions.Add(change.Revision);
        }

        await context.SaveChangesAsync();
    }

    /// <summary>The objects are not tracked, so a refused plan leaves nothing behind in the context.</summary>
    private static async Task<PowerInvoiceRegister> ReadAsync(SameieHubDbContext context)
    {
        return new PowerInvoiceRegister(
            await context.PowerInvoices.AsNoTracking().Include(invoice => invoice.Lines.OrderBy(line => line.SortOrder)).OrderBy(invoice => invoice.Id).ToListAsync(),
            await context.PowerInvoiceRevisions.AsNoTracking().OrderBy(revision => revision.Id).ToListAsync());
    }
}
