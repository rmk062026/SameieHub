using Microsoft.EntityFrameworkCore;
using SameieHub.Domain;

namespace SameieHub.Infrastructure.Persistence;

/// <summary>
/// Stores the reading rounds. Every change begins a transaction, reads the register in it, lets the domain plan the change
/// and saves the result, so the plan is made from what is stored at that moment. If anything throws, nothing is committed.
/// </summary>
public class EfReadingRoundRepository : IReadingRoundRepository
{
    private const string OpenRoundIndex = "ReadingRounds.ChargingFacilityId";
    private const string RoundTimeIndex = "ReadingRounds.ChargingFacilityId, ReadingRounds.ReadAt";
    private const string LinkIndex = "ReadingRoundReadings.ReadingId";
    private const string ReadingTimeIndex = "MeterReadings.MeterId, MeterReadings.ReadAt";

    private readonly IDbContextFactory<SameieHubDbContext> _contextFactory;

    public EfReadingRoundRepository(IDbContextFactory<SameieHubDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task<ReadingRoundRegister> ReadAsync()
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync();

        return await ReadAsync(context);
    }

    public async Task SaveAsync(Func<ReadingRoundRegister, ReadingRoundPlan> plan)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync();

        var change = plan(await ReadAsync(context));

        try
        {
            await StoreAsync(context, change);
            await transaction.CommitAsync();
        }
        catch (DbUpdateException exception) when (SqliteConstraintErrors.IsUniqueViolation(exception, OpenRoundIndex))
        {
            throw new ReadingRoundException(ReadingRoundProblem.AnotherRoundIsOpen, exception);
        }
        catch (DbUpdateException exception) when (SqliteConstraintErrors.IsUniqueViolation(exception, RoundTimeIndex))
        {
            throw new ReadingRoundException(ReadingRoundProblem.ReadAtIsTaken, exception);
        }
        catch (DbUpdateException exception) when (SqliteConstraintErrors.IsUniqueViolation(exception, LinkIndex))
        {
            throw new ReadingRoundException(ReadingRoundProblem.ReadingCannotBeLinked, exception);
        }
        catch (DbUpdateException exception) when (SqliteConstraintErrors.IsUniqueViolation(exception, ReadingTimeIndex))
        {
            throw new ReadingRoundException(ReadingRoundProblem.ReadingExistsOutsideTheRound, exception);
        }
    }

    private static async Task StoreAsync(SameieHubDbContext context, ReadingRoundPlan change)
    {
        // Update adds a round without an Id and saves the changes of one that has it.
        context.ReadingRounds.Update(change.Round);
        await context.SaveChangesAsync();

        foreach (var readingId in change.LinkReadingIds)
        {
            context.ReadingRoundReadings.Add(new ReadingRoundReading(change.Round.Id, readingId, change.Now, ReadingRoundLinkOrigin.LinkedLater));
        }

        if (change.NewReading != null)
        {
            context.MeterReadings.Add(change.NewReading);
            await context.SaveChangesAsync();
            context.ReadingRoundReadings.Add(
                new ReadingRoundReading(change.Round.Id, change.NewReading.Id, change.Now, ReadingRoundLinkOrigin.CreatedByRound));
        }

        foreach (var link in change.ReleasedLinks)
        {
            context.ReadingRoundReadings.Update(link);
        }

        foreach (var (reading, revision) in change.Deletions)
        {
            context.MeterReadings.Update(reading);
            context.MeterReadingRevisions.Add(revision);
        }

        foreach (var meterId in change.ExpectedMeterIds)
        {
            context.ReadingRoundMeters.Add(new ReadingRoundMeter(change.Round.Id, meterId));
        }

        await context.SaveChangesAsync();
    }

    /// <summary>The objects are not tracked, so a refused plan leaves nothing behind in the context.</summary>
    private static async Task<ReadingRoundRegister> ReadAsync(SameieHubDbContext context)
    {
        return new ReadingRoundRegister(
            await context.ReadingRounds.AsNoTracking().OrderBy(round => round.Id).ToListAsync(),
            await context.ReadingRoundReadings.AsNoTracking().OrderBy(link => link.Id).ToListAsync(),
            await context.ReadingRoundMeters.AsNoTracking().ToListAsync(),
            await context.Meters.AsNoTracking().OrderBy(meter => meter.Id).ToListAsync(),
            await context.MeterReadings.AsNoTracking().OrderBy(reading => reading.Id).ToListAsync(),
            await context.MeterReadingRevisions.AsNoTracking().OrderBy(revision => revision.Id).ToListAsync(),
            await context.FacilitySetups.AsNoTracking().OrderBy(setup => setup.Id).ToListAsync());
    }
}
