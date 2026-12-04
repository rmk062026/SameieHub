using SameieHub.Domain;

namespace SameieHub.Tests.Fakes;

/// <summary>
/// Stores planned register changes in the other fakes. Unlike the real repository it cannot undo a plan that fails halfway;
/// atomic storage is tested against SQLite.
/// </summary>
public class FakeMeterRegisterRepository : IMeterRegisterRepository
{
    private readonly FakeMeterRepository _meters;
    private readonly FakeMeterReadingRepository _readings;
    private readonly List<MeterReplacement> _replacements = [];
    private readonly List<MeterExternalId> _links = [];

    public FakeMeterRegisterRepository(FakeMeterRepository meters, FakeMeterReadingRepository readings)
    {
        _meters = meters;
        _readings = readings;
    }

    /// <summary>Simulates a database failure when a change is stored.</summary>
    public bool FailOnSave { get; set; }

    public async Task<MeterRegister> ReadAsync()
    {
        var meters = await _meters.GetAllAsync();
        var revisions = new List<MeterReadingRevision>();
        foreach (var meter in meters)
        {
            revisions.AddRange(await _readings.GetRevisionsByMeterIdAsync(meter.Id));
        }

        return new MeterRegister(meters, await _readings.GetAllAsync(), revisions, _replacements.ToList(), _links.ToList());
    }

    public async Task<MeterReplacement> ReplaceAsync(Func<MeterRegister, MeterReplacementPlan> plan)
    {
        EnsureAvailable();
        var change = plan(await ReadAsync());

        await _meters.AddAsync(change.NewMeter);
        if (change.EndReading != null)
        {
            await _readings.AddAsync(change.EndReading);
        }

        var start = change.CreateStartReading();
        if (start != null)
        {
            await _readings.AddAsync(start);
        }

        var replacement = change.CreateRecord(start);
        replacement.AssignId(_replacements.Count + 1);
        _replacements.Add(replacement);

        foreach (var link in change.MoveLinks().Added)
        {
            Add(link);
        }

        return replacement;
    }

    public async Task AnnulAsync(Func<MeterRegister, MeterReplacementAnnulment> plan)
    {
        EnsureAvailable();
        var change = plan(await ReadAsync());

        foreach (var (reading, revision) in change.DeletedReadings)
        {
            await _readings.SaveChangeAsync(reading, revision);
        }
    }

    public async Task SaveMeterAsync(Func<MeterRegister, Meter> plan)
    {
        EnsureAvailable();
        plan(await ReadAsync());
    }

    public async Task<MeterExternalId> SaveExternalIdAsync(Func<MeterRegister, MeterExternalId> plan)
    {
        EnsureAvailable();
        var link = plan(await ReadAsync());
        if (link.Id == 0)
        {
            Add(link);
        }

        return link;
    }

    private void Add(MeterExternalId link)
    {
        link.AssignId(_links.Count + 1);
        _links.Add(link);
    }

    private void EnsureAvailable()
    {
        if (FailOnSave)
        {
            throw new IOException("The database is unavailable.");
        }
    }
}
