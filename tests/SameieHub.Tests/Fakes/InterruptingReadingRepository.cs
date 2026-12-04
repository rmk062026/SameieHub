using SameieHub.Domain;

namespace SameieHub.Tests.Fakes;

/// <summary>
/// Passes every call on to another repository, and runs one other action at a chosen point. This plays a second user
/// whose change is stored between two steps of the first one.
/// </summary>
public class InterruptingReadingRepository : IMeterReadingRepository
{
    private readonly IMeterReadingRepository _inner;
    private Func<Task>? _beforeRevisions;
    private Func<Task>? _afterRevisions;
    private Func<Task>? _beforeAdding;

    public InterruptingReadingRepository(IMeterReadingRepository inner)
    {
        _inner = inner;
    }

    /// <summary>Runs the action once, just before or just after the revisions are read for the next change.</summary>
    public void Interrupt(bool beforeTheRevisionsAreRead, Func<Task> action)
    {
        if (beforeTheRevisionsAreRead)
        {
            _beforeRevisions = action;
        }
        else
        {
            _afterRevisions = action;
        }
    }

    /// <summary>Runs the action once, after the new readings have been checked and just before they are stored.</summary>
    public void InterruptBeforeAdding(Func<Task> action)
    {
        _beforeAdding = action;
    }

    public async Task<IReadOnlyList<MeterReadingRevision>> GetRevisionsByMeterIdAsync(int meterId)
    {
        await RunOnceAsync(ref _beforeRevisions);
        var revisions = await _inner.GetRevisionsByMeterIdAsync(meterId);
        await RunOnceAsync(ref _afterRevisions);

        return revisions;
    }

    public async Task AddAsync(MeterReading reading)
    {
        await RunOnceAsync(ref _beforeAdding);
        await _inner.AddAsync(reading);
    }

    public async Task AddRangeAsync(IReadOnlyList<MeterReading> readings)
    {
        await RunOnceAsync(ref _beforeAdding);
        await _inner.AddRangeAsync(readings);
    }

    public Task<MeterReading?> GetByIdAsync(int id) => _inner.GetByIdAsync(id);

    public Task<IReadOnlyList<MeterReading>> GetByMeterIdAsync(int meterId) => _inner.GetByMeterIdAsync(meterId);

    public Task<IReadOnlyList<MeterReading>> GetAllAsync() => _inner.GetAllAsync();

    public Task<IReadOnlyList<MeterReading>> GetDeletedByMeterIdAsync(int meterId) => _inner.GetDeletedByMeterIdAsync(meterId);

    public Task SaveChangeAsync(MeterReading reading, MeterReadingRevision revision) => _inner.SaveChangeAsync(reading, revision);

    private static Task RunOnceAsync(ref Func<Task>? action)
    {
        var run = action;
        action = null;

        return run == null ? Task.CompletedTask : run();
    }
}
