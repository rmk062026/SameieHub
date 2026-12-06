namespace SameieHub.Domain;

public enum ReadingRoundLineState
{
    /// <summary>A reading is registered. It can be 0 kWh.</summary>
    Read = 1,

    /// <summary>No reading is registered. This is never the same as 0 kWh, and nothing is estimated.</summary>
    Missing = 2,

    /// <summary>The round ended with a reading that has been deleted since. The line shows what it said.</summary>
    DeletedAfterwards = 3,

    /// <summary>The round was cancelled and deleted the reading it had registered. The reading and its history are kept.</summary>
    DeletedWithTheRound = 4,

    /// <summary>The round was cancelled. The reading existed on its own before it was tied to the round, and is unchanged.</summary>
    KeptOutsideTheRound = 5
}

/// <param name="Meter">The physical meter that was expected.</param>
/// <param name="Reading">The registered reading, or null when none is. A deleted reading is shown only after the round ended.</param>
/// <param name="CorrectionCount">How many times the reading has been corrected.</param>
/// <param name="Origin">Whether the round registered the reading or it was tied to the round later. Null when there is no reading.</param>
public record ReadingRoundLine(
    Meter Meter, MeterReading? Reading, ReadingRoundLineState State, int CorrectionCount, ReadingRoundLinkOrigin? Origin = null);

/// <summary>The stated count of places with a sub meter at the time of the round, beside the places that are expected.</summary>
/// <param name="Setup">The statement that holds at the time, or null when none does.</param>
public record ReadingRoundSetupCheck(FacilitySetup? Setup, int ExpectedPlaces)
{
    public bool HasStatement => Setup != null;

    /// <summary>True when there is no statement to disagree with, or the count equals the places.</summary>
    public bool Matches => Setup == null || Setup.SubMeterCount == ExpectedPlaces;

    public bool IsPhysicallyVerified => Setup is { IsPhysicallyVerified: true };
}

/// <summary>A round with what is expected, what is read and what is missing, and whether it can be completed.</summary>
public class ReadingRoundOverview
{
    public required ReadingRound Round { get; init; }

    /// <summary>The expected meters in order: the main meter first, then the sub meters by cabinet.</summary>
    public required IReadOnlyList<ReadingRoundLine> Lines { get; init; }

    /// <summary>Readings in the round of meters that were not expected.</summary>
    public required IReadOnlyList<MeterReading> UnexpectedReadings { get; init; }

    /// <summary>Readings at the time of the round that belong to no round and could be linked to this one.</summary>
    public required IReadOnlyList<MeterReading> LinkableReadings { get; init; }

    public required ReadingRoundSetupCheck SetupCheck { get; init; }

    /// <summary>What stops the round from being completed. Empty when it can be. Only a draft has any.</summary>
    public required IReadOnlyList<ReadingRoundProblem> Blockers { get; init; }

    /// <summary>How many readings of a finished round were corrected or deleted after it ended.</summary>
    public required int ChangesAfterwards { get; init; }

    public int ExpectedCount => Lines.Count;

    public int ReadCount => Lines.Count(line => line.State == ReadingRoundLineState.Read);

    public int MissingCount => Lines.Count(line => line.State != ReadingRoundLineState.Read);

    public bool CanComplete => Round.IsDraft && Blockers.Count == 0;

    public bool IsChecked => Round.CheckedAt != null;
}
