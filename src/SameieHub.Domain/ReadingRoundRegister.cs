namespace SameieHub.Domain;

/// <summary>Everything a change of a reading round is planned from. Readings include the deleted ones, so history is whole.</summary>
public record ReadingRoundRegister(
    IReadOnlyList<ReadingRound> Rounds,
    IReadOnlyList<ReadingRoundReading> Links,
    IReadOnlyList<ReadingRoundMeter> ExpectedMeters,
    IReadOnlyList<Meter> Meters,
    IReadOnlyList<MeterReading> Readings,
    IReadOnlyList<MeterReadingRevision> Revisions,
    IReadOnlyList<FacilitySetup> Setups)
{
    /// <exception cref="KeyNotFoundException">No round has the Id.</exception>
    public ReadingRound RoundWithId(int roundId)
    {
        return Rounds.FirstOrDefault(round => round.Id == roundId)
            ?? throw new KeyNotFoundException($"Reading round {roundId} was not found.");
    }
}

/// <summary>What <see cref="ReadingRoundRules"/> has decided to store. The repository stores all of it, or none of it.</summary>
public record ReadingRoundPlan
{
    /// <summary>The round, new (Id 0) or changed.</summary>
    public required ReadingRound Round { get; init; }

    public required DateTime Now { get; init; }

    /// <summary>A new reading to store and link to the round.</summary>
    public MeterReading? NewReading { get; init; }

    /// <summary>Stored readings the user has asked to tie to the round. They are linked as <see cref="ReadingRoundLinkOrigin.LinkedLater"/>.</summary>
    public IReadOnlyList<int> LinkReadingIds { get; init; } = [];

    /// <summary>Readings to delete logically, each with the revision that keeps what it said.</summary>
    public IReadOnlyList<(MeterReading Reading, MeterReadingRevision Revision)> Deletions { get; init; } = [];

    /// <summary>Links of readings that were tied to the round later, released because the round was cancelled.</summary>
    public IReadOnlyList<ReadingRoundReading> ReleasedLinks { get; init; } = [];

    /// <summary>The meters that were expected when the round ended. Empty while the round is a draft.</summary>
    public IReadOnlyList<int> ExpectedMeterIds { get; init; } = [];
}

public interface IReadingRoundRepository
{
    Task<ReadingRoundRegister> ReadAsync();

    /// <summary>
    /// Reads the register in a database transaction, lets <paramref name="plan"/> decide the change from it, and stores the
    /// result in the same transaction, so the plan is made from what is stored at that moment. If the plan throws, or storing
    /// fails, nothing is stored.
    /// </summary>
    /// <exception cref="ReadingRoundException">The database refused the change as it conflicts with another round.</exception>
    Task SaveAsync(Func<ReadingRoundRegister, ReadingRoundPlan> plan);
}
