namespace SameieHub.Domain;

public enum ReadingRoundProblem
{
    /// <summary>Another round is still a draft. It is finished or cancelled first.</summary>
    AnotherRoundIsOpen = 1,

    /// <summary>A round that is not cancelled already has this time.</summary>
    ReadAtIsTaken = 2,

    RoundCompleted = 3,

    RoundCancelled = 4,

    /// <summary>The round was changed since the screen was loaded, perhaps in another tab. Nothing is stored.</summary>
    ChangedInTheMeantime = 5,

    /// <summary>The meter is not one of those expected at the time of the round.</summary>
    MeterNotExpected = 6,

    /// <summary>The meter already has a reading in this round. Nothing is stored.</summary>
    AlreadyRegistered = 7,

    /// <summary>The meter has a reading at the time of the round that does not belong to a round. It can be linked.</summary>
    ReadingExistsOutsideTheRound = 8,

    /// <summary>The reading cannot be linked: it is deleted, belongs to a round, or has another time or meter.</summary>
    ReadingCannotBeLinked = 9,

    NotAllRead = 10,

    /// <summary>A reading in the round is of a meter that is not expected. It is deleted or the round is cancelled.</summary>
    UnexpectedReadings = 11,

    /// <summary>The places with a sub meter differ from the stated count of the facility at the time of the round.</summary>
    SetupMismatch = 12,

    NotChecked = 13
}

/// <summary>A change of a reading round was refused. Nothing was stored.</summary>
public class ReadingRoundException : InvalidOperationException
{
    public ReadingRoundException(ReadingRoundProblem problem, Exception? innerException = null)
        : base($"The change of the reading round was refused: {problem}.", innerException)
    {
        Problem = problem;
    }

    public ReadingRoundProblem Problem { get; }
}
