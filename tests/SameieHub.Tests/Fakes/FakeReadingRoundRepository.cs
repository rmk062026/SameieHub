using SameieHub.Domain;

namespace SameieHub.Tests.Fakes;

/// <summary>
/// Stores planned reading round changes in the other fakes. Unlike the real repository it cannot undo a plan that fails
/// halfway, and it knows nothing about the database indexes; atomic storage is tested against SQLite.
/// </summary>
public class FakeReadingRoundRepository : IReadingRoundRepository
{
    private readonly FakeMeterRepository _meters;
    private readonly FakeMeterReadingRepository _readings;
    private readonly FakeChargingFacilityRepository _facility;
    private readonly List<ReadingRound> _rounds = [];
    private readonly List<ReadingRoundReading> _links = [];
    private readonly List<ReadingRoundMeter> _expected = [];

    public FakeReadingRoundRepository(FakeMeterRepository meters, FakeMeterReadingRepository readings, FakeChargingFacilityRepository facility)
    {
        _meters = meters;
        _readings = readings;
        _facility = facility;
    }

    public async Task<ReadingRoundRegister> ReadAsync()
    {
        return new ReadingRoundRegister(
            _rounds.Select(Copy).ToList(),
            _links.ToList(),
            _expected.ToList(),
            await _meters.GetAllAsync(),
            _readings.Everything(),
            _readings.EveryRevision(),
            await _facility.GetSetupsAsync());
    }

    public async Task SaveAsync(Func<ReadingRoundRegister, ReadingRoundPlan> plan)
    {
        var change = plan(await ReadAsync());

        if (change.Round.Id == 0)
        {
            change.Round.AssignId(_rounds.Count + 1);
            _rounds.Add(change.Round);
        }
        else
        {
            _rounds[_rounds.FindIndex(round => round.Id == change.Round.Id)] = change.Round;
        }

        foreach (var readingId in change.LinkReadingIds)
        {
            _links.Add(new ReadingRoundReading(change.Round.Id, readingId, change.Now, ReadingRoundLinkOrigin.LinkedLater));
        }

        if (change.NewReading != null)
        {
            await _readings.AddAsync(change.NewReading);
            _links.Add(new ReadingRoundReading(change.Round.Id, change.NewReading.Id, change.Now, ReadingRoundLinkOrigin.CreatedByRound));
        }

        foreach (var (reading, revision) in change.Deletions)
        {
            await _readings.SaveChangeAsync(reading, revision);
        }

        _expected.AddRange(change.ExpectedMeterIds.Select(meterId => new ReadingRoundMeter(change.Round.Id, meterId)));
    }

    /// <summary>A row is not the object that was read from it: a page that holds a round does not see another tab change it.</summary>
    private static ReadingRound Copy(ReadingRound round)
    {
        var memberwiseClone = typeof(object).GetMethod("MemberwiseClone", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!;

        return (ReadingRound)memberwiseClone.Invoke(round, null)!;
    }
}
