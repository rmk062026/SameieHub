using Microsoft.EntityFrameworkCore;
using SameieHub.Domain;

namespace SameieHub.Infrastructure.Persistence;

/// <summary>
/// Stores changes of the physical meters. Every change begins a transaction, reads the register in it, lets the domain
/// plan the change and saves the result. SQLite takes the write lock when the transaction begins, so nothing can change
/// between what is read and what is saved. If anything throws, nothing is committed.
/// </summary>
public class EfMeterRegisterRepository : IMeterRegisterRepository
{
    private readonly IDbContextFactory<SameieHubDbContext> _contextFactory;

    public EfMeterRegisterRepository(IDbContextFactory<SameieHubDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<MeterRegister> ReadAsync()
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync();

        return await ReadAsync(context);
    }

    public async Task<MeterReplacement> ReplaceAsync(Func<MeterRegister, MeterReplacementPlan> plan)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync();

        var change = plan(await ReadAsync(context));

        // The old meter is retired first, so its place is free for the new one.
        context.Meters.Update(change.OldMeter);
        await context.SaveChangesAsync();

        context.Meters.Add(change.NewMeter);
        await context.SaveChangesAsync();

        if (change.EndReading != null)
        {
            context.MeterReadings.Add(change.EndReading);
        }

        var startReading = change.CreateStartReading();
        if (startReading != null)
        {
            context.MeterReadings.Add(startReading);
        }

        await context.SaveChangesAsync();

        var replacement = change.CreateRecord(startReading);
        context.MeterReplacements.Add(replacement);

        var (ended, added) = change.MoveLinks();
        context.MeterExternalIds.UpdateRange(ended);
        context.MeterExternalIds.AddRange(added);
        await context.SaveChangesAsync();

        await transaction.CommitAsync();

        return replacement;
    }

    public async Task AnnulAsync(Func<MeterRegister, MeterReplacementAnnulment> plan)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync();

        var change = plan(await ReadAsync(context));

        // The new meter leaves service first, so the place is free for the old one.
        context.Meters.Update(change.NewMeter);
        await context.SaveChangesAsync();

        context.Meters.Update(change.OldMeter);
        context.MeterReplacements.Update(change.Replacement);
        context.MeterExternalIds.UpdateRange(change.ChangedLinks);

        foreach (var (reading, revision) in change.DeletedReadings)
        {
            context.MeterReadings.Update(reading);
            context.MeterReadingRevisions.Add(revision);
        }

        await context.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public async Task SaveMeterAsync(Func<MeterRegister, Meter> plan)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync();

        context.Meters.Update(plan(await ReadAsync(context)));

        await context.SaveChangesAsync();
        await transaction.CommitAsync();
    }

    public async Task<MeterExternalId> SaveExternalIdAsync(Func<MeterRegister, MeterExternalId> plan)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync();

        var link = plan(await ReadAsync(context));

        // Update adds a link without an Id and saves the changes of one that has it.
        context.MeterExternalIds.Update(link);

        await context.SaveChangesAsync();
        await transaction.CommitAsync();

        return link;
    }

    /// <summary>The objects are not tracked, so a refused plan leaves nothing behind in the context.</summary>
    private static async Task<MeterRegister> ReadAsync(SameieHubDbContext context)
    {
        return new MeterRegister(
            await context.Meters.AsNoTracking().OrderBy(meter => meter.Id).ToListAsync(),
            await context.MeterReadings.AsNoTracking().Where(reading => reading.DeletedAt == null).OrderBy(reading => reading.Id).ToListAsync(),
            await context.MeterReadingRevisions.AsNoTracking().OrderBy(revision => revision.Id).ToListAsync(),
            await context.MeterReplacements.AsNoTracking().OrderBy(replacement => replacement.Id).ToListAsync(),
            await context.MeterExternalIds.AsNoTracking().OrderBy(link => link.Id).ToListAsync());
    }
}
