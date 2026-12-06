using Microsoft.EntityFrameworkCore;
using SameieHub.Domain;

namespace SameieHub.Infrastructure.Persistence;

// The four charging repositories follow the other repositories: each method uses its own short-lived DbContext,
// so objects returned here are never tracked by a context. Where more than one row must be stored together,
// the method opens an explicit database transaction. If anything fails, the transaction is not committed and
// SQLite rolls everything back.

public class EfChargingFacilityRepository : IChargingFacilityRepository
{
    private readonly IDbContextFactory<SameieHubDbContext> _contextFactory;

    public EfChargingFacilityRepository(IDbContextFactory<SameieHubDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task AddWithMainMeterAsync(ChargingFacility facility, Func<int, Meter> createMainMeter)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync();

        try
        {
            context.ChargingFacilities.Add(facility);
            await context.SaveChangesAsync();

            context.Meters.Add(createMainMeter(facility.Id));
            await context.SaveChangesAsync();

            await transaction.CommitAsync();
        }
        catch (DbUpdateException exception) when (SqliteConstraintErrors.IsCheckViolation(exception, SameieHubDbContext.OneFacilityConstraint))
        {
            throw new ChargingFacilityAlreadyExistsException();
        }
    }

    public async Task<ChargingFacility?> GetAsync()
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.ChargingFacilities.AsNoTracking().OrderBy(facility => facility.Id).FirstOrDefaultAsync();
    }

    public async Task AddSetupAsync(FacilitySetup setup)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        context.FacilitySetups.Add(setup);
        await context.SaveChangesAsync();
    }

    public async Task<IReadOnlyList<FacilitySetup>> GetSetupsAsync()
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.FacilitySetups.AsNoTracking().OrderBy(setup => setup.Id).ToListAsync();
    }
}

public class EfEvChargerRepository : IEvChargerRepository
{
    private readonly IDbContextFactory<SameieHubDbContext> _contextFactory;

    public EfEvChargerRepository(IDbContextFactory<SameieHubDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task AddWithSubMeterAsync(EvCharger charger, Func<int, Meter> createSubMeter)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        await using var transaction = await context.Database.BeginTransactionAsync();

        try
        {
            context.EvChargers.Add(charger);
            await context.SaveChangesAsync();

            context.Meters.Add(createSubMeter(charger.Id));
            await context.SaveChangesAsync();

            await transaction.CommitAsync();
        }
        catch (DbUpdateException exception) when (SqliteConstraintErrors.IsUniqueViolation(exception, "EvChargers.HousingUnitId"))
        {
            throw new EvChargerAlreadyExistsException(charger.HousingUnitId, exception);
        }
    }

    public async Task<EvCharger?> GetByIdAsync(int id)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.EvChargers.AsNoTracking().FirstOrDefaultAsync(charger => charger.Id == id);
    }

    public async Task<EvCharger?> GetByHousingUnitIdAsync(int housingUnitId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.EvChargers.AsNoTracking().FirstOrDefaultAsync(charger => charger.HousingUnitId == housingUnitId);
    }

    public async Task<IReadOnlyList<EvCharger>> GetAllAsync()
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.EvChargers.AsNoTracking().OrderBy(charger => charger.Id).ToListAsync();
    }

    public async Task UpdateAsync(EvCharger charger)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        // The charger was loaded by another context, so Update tells this one to save all its values.
        context.EvChargers.Update(charger);
        await context.SaveChangesAsync();
    }
}

public class EfMeterRepository : IMeterRepository
{
    private readonly IDbContextFactory<SameieHubDbContext> _contextFactory;

    public EfMeterRepository(IDbContextFactory<SameieHubDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task AddAsync(Meter meter)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        context.Meters.Add(meter);
        await context.SaveChangesAsync();
    }

    public async Task<Meter?> GetByIdAsync(int id)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.Meters.AsNoTracking().FirstOrDefaultAsync(meter => meter.Id == id);
    }

    public async Task<IReadOnlyList<Meter>> GetAllAsync()
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.Meters.AsNoTracking().OrderBy(meter => meter.Id).ToListAsync();
    }

    public async Task UpdateCabinetNumberAsync(Meter meter)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        // Only this column is written. The object can be older than a replacement that has retired the meter.
        context.Meters.Attach(meter);
        context.Entry(meter).Property(entity => entity.CabinetNumber).IsModified = true;
        await context.SaveChangesAsync();
    }
}

public class EfMeterReadingRepository : IMeterReadingRepository
{
    private const string DuplicateTimeIndex = "MeterReadings.MeterId, MeterReadings.ReadAt";
    private const string DuplicateRevisionIndex = "MeterReadingRevisions.ReadingId, MeterReadingRevisions.RevisionNumber";

    private readonly IDbContextFactory<SameieHubDbContext> _contextFactory;

    public EfMeterReadingRepository(IDbContextFactory<SameieHubDbContext> contextFactory)
    {
        _contextFactory = contextFactory;
    }

    public async Task AddAsync(MeterReading reading)
    {
        await AddRangeAsync([reading]);
    }

    public async Task AddRangeAsync(IReadOnlyList<MeterReading> readings)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();
        // SQLite takes the write lock when the transaction begins, so nothing can change between the check and the save.
        await using var transaction = await context.Database.BeginTransactionAsync();

        // The service has already checked the chronology, but another change may have been stored since.
        foreach (var reading in readings)
        {
            await EnsureStillFitsAsync(context, reading);
        }

        try
        {
            context.MeterReadings.AddRange(readings);
            await context.SaveChangesAsync();

            await transaction.CommitAsync();
        }
        catch (DbUpdateException exception) when (SqliteConstraintErrors.IsUniqueViolation(exception, DuplicateTimeIndex))
        {
            throw DuplicateTimeException(exception);
        }
    }

    public async Task<MeterReading?> GetByIdAsync(int id)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.MeterReadings.AsNoTracking().FirstOrDefaultAsync(reading => reading.Id == id);
    }

    public async Task<IReadOnlyList<MeterReading>> GetByMeterIdAsync(int meterId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.MeterReadings
            .AsNoTracking()
            .Where(reading => reading.MeterId == meterId && reading.DeletedAt == null)
            .OrderBy(reading => reading.Id)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<MeterReading>> GetAllAsync()
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.MeterReadings
            .AsNoTracking()
            .Where(reading => reading.DeletedAt == null)
            .OrderBy(reading => reading.Id)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<MeterReading>> GetDeletedByMeterIdAsync(int meterId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.MeterReadings
            .AsNoTracking()
            .Where(reading => reading.MeterId == meterId && reading.DeletedAt != null)
            .OrderBy(reading => reading.Id)
            .ToListAsync();
    }

    public async Task<IReadOnlyList<MeterReadingRevision>> GetRevisionsByMeterIdAsync(int meterId)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        return await context.MeterReadingRevisions
            .AsNoTracking()
            .Where(revision => revision.MeterId == meterId)
            .OrderBy(revision => revision.Id)
            .ToListAsync();
    }

    public async Task SaveChangeAsync(MeterReading reading, MeterReadingRevision revision)
    {
        await using var context = await _contextFactory.CreateDbContextAsync();

        // SQLite takes the write lock when the transaction begins, so nothing can change between the checks and the save.
        await using var transaction = await context.Database.BeginTransactionAsync();

        await EnsureUnchangedAsync(context, revision);
        if (revision.ChangeKind != MeterReadingChangeKind.Deleted)
        {
            await EnsureStillFitsAsync(context, reading);
        }

        await NoteChangeInRoundAsync(context, reading, revision);

        context.MeterReadings.Update(reading);
        context.MeterReadingRevisions.Add(revision);

        try
        {
            // The reading, the revision and the number of its round are stored together, or none of them is.
            await context.SaveChangesAsync();
            await transaction.CommitAsync();
        }
        catch (DbUpdateException exception) when (SqliteConstraintErrors.IsUniqueViolation(exception, DuplicateRevisionIndex))
        {
            throw new MeterReadingChangedException(exception);
        }
        catch (DbUpdateException exception) when (SqliteConstraintErrors.IsUniqueViolation(exception, DuplicateTimeIndex))
        {
            throw DuplicateTimeException(exception);
        }
    }

    /// <summary>
    /// A reading in a reading round keeps the time of the round, and a cancelled round stays cancelled. Every change of such a
    /// reading moves the number of the round on, so a screen showing the round from before it is refused, and in a draft it
    /// takes the confirmation that the values were checked away.
    /// </summary>
    private static async Task NoteChangeInRoundAsync(SameieHubDbContext context, MeterReading reading, MeterReadingRevision revision)
    {
        var round = await context.ReadingRounds.FirstOrDefaultAsync(
            existing => context.ReadingRoundReadings.Any(link => link.ReadingId == reading.Id && link.ReleasedAt == null && link.ReadingRoundId == existing.Id));
        if (round == null)
        {
            return;
        }

        if (round.Status == ReadingRoundStatus.Cancelled && revision.ChangeKind == MeterReadingChangeKind.Restored)
        {
            throw new ReadingRoundException(ReadingRoundProblem.RoundCancelled);
        }

        if (revision.ChangeKind == MeterReadingChangeKind.Corrected && reading.ReadAt != round.ReadAt)
        {
            throw new ArgumentException("A reading in a reading round has the time of the round.", nameof(MeterReadingDetails.ReadAt));
        }

        if (round.IsDraft)
        {
            round.ReadingsChanged();
        }
        else
        {
            round.CorrectedAfterwards();
        }
    }

    /// <summary>The revision holds the reading as it was when the change was made. It must still be what is stored.</summary>
    private static async Task EnsureUnchangedAsync(SameieHubDbContext context, MeterReadingRevision revision)
    {
        var stored = await context.MeterReadings.AsNoTracking().FirstOrDefaultAsync(reading => reading.Id == revision.ReadingId);
        var wasDeleted = revision.ChangeKind == MeterReadingChangeKind.Restored;

        if (stored == null
            || stored.IsDeleted != wasDeleted
            || stored.ReadAt != revision.ReadAt
            || stored.Kwh != revision.Kwh
            || stored.Notes != revision.Notes)
        {
            throw new MeterReadingChangedException();
        }
    }

    /// <summary>
    /// Applies the service period of the meter and the chronology rule of <see cref="MeterHistory"/> to what is stored
    /// right now.
    /// </summary>
    private static async Task EnsureStillFitsAsync(SameieHubDbContext context, MeterReading reading)
    {
        var meter = await context.Meters.AsNoTracking().FirstOrDefaultAsync(existing => existing.Id == reading.MeterId);
        meter?.EnsureInServiceAt(reading.ReadAt);

        var others = await context.MeterReadings
            .AsNoTracking()
            .Where(other => other.MeterId == reading.MeterId && other.Id != reading.Id && other.DeletedAt == null)
            .ToListAsync();

        try
        {
            MeterHistory.EnsureFits(others, reading.ReadAt, reading.Kwh);
        }
        catch (MeterReadingSequenceException exception)
        {
            throw exception.ForMeter(reading.MeterId);
        }
    }

    /// <summary>The service checks for duplicate times first. This is the same error when the database catches it.</summary>
    private static ArgumentException DuplicateTimeException(DbUpdateException exception)
    {
        return new ArgumentException("The meter already has a reading at this time.", nameof(MeterReadingDetails.ReadAt), exception);
    }
}
