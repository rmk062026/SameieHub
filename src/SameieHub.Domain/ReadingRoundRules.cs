namespace SameieHub.Domain;

/// <summary>
/// The rules of the reading rounds, with no storage. Each Plan method decides one change from the register and returns what
/// is to be stored, or throws and stores nothing. The repository calls them inside the transaction that stores the result.
/// </summary>
public static class ReadingRoundRules
{
    /// <summary>
    /// The physical meters that are to be read at the time: those in service then, the main meter first and then the sub
    /// meters by cabinet. At the time of a replacement both the old and the new meter are in service, so both are expected.
    /// </summary>
    public static List<Meter> ExpectedMeters(IEnumerable<Meter> meters, DateTime readAt)
    {
        return meters
            .Where(meter => meter.WasInServiceAt(readAt))
            .OrderBy(meter => !meter.IsMain)
            .ThenBy(meter => meter.CabinetNumber ?? 0)
            .ThenBy(meter => meter.Id)
            .ToList();
    }

    public static ReadingRoundOverview Review(ReadingRoundRegister register, ReadingRound round)
    {
        var links = register.Links.Where(link => link.ReadingRoundId == round.Id).ToList();
        var linkedIds = links.Select(link => link.ReadingId).ToHashSet();
        var linked = register.Readings.Where(reading => linkedIds.Contains(reading.Id)).ToList();
        var expected = ExpectedFor(register, round);
        var expectedIds = expected.Select(meter => meter.Id).ToHashSet();

        var lines = expected.Select(meter => LineFor(register, round, meter, linked, links)).ToList();
        var unexpected = linked.Where(reading => !reading.IsDeleted && !expectedIds.Contains(reading.MeterId)).ToList();
        var setupCheck = new ReadingRoundSetupCheck(
            FacilitySetupHistory.EffectiveAt(register.Setups, round.ReadAt),
            expected.Where(meter => !meter.IsMain).Select(meter => meter.EvChargerId).Distinct().Count());

        return new ReadingRoundOverview
        {
            Round = round,
            Lines = lines,
            UnexpectedReadings = unexpected,
            LinkableReadings = round.IsDraft ? FindLinkable(register, round, expectedIds) : [],
            SetupCheck = setupCheck,
            Blockers = round.IsDraft ? FindBlockers(round, lines, unexpected, setupCheck) : [],
            ChangesAfterwards = CountChangesAfterwards(register, round, linkedIds)
        };
    }

    /// <exception cref="ArgumentException">A value is invalid (ParamName "ReadAt" or "Notes").</exception>
    /// <exception cref="ReadingRoundException">Another round is open, or the time is taken.</exception>
    public static ReadingRoundPlan PlanCreate(ReadingRoundRegister register, int facilityId, DateTime readAt, string? notes, DateTime now)
    {
        var round = new ReadingRound(facilityId, readAt, notes, now);

        if (register.Rounds.Any(existing => existing.IsDraft))
        {
            throw new ReadingRoundException(ReadingRoundProblem.AnotherRoundIsOpen);
        }

        if (register.Rounds.Any(existing => existing.Status != ReadingRoundStatus.Cancelled && existing.ReadAt == readAt))
        {
            throw new ReadingRoundException(ReadingRoundProblem.ReadAtIsTaken);
        }

        // Readings that already exist at this time are not touched. They are offered, and tied to the round only on request.
        return new ReadingRoundPlan { Round = round, Now = now };
    }

    /// <exception cref="KeyNotFoundException">No round has the Id.</exception>
    /// <exception cref="ReadingRoundException">The round is not a draft, the meter is not expected, or it already has a reading.</exception>
    /// <exception cref="ArgumentException">The value is invalid (ParamName "Kwh" or "Notes").</exception>
    /// <exception cref="MeterReadingSequenceException">The value does not fit the chronology of the meter.</exception>
    public static ReadingRoundPlan PlanRegisterReading(
        ReadingRoundRegister register, int roundId, int meterId, MeterReadingDetails details, DateTime now)
    {
        var round = register.RoundWithId(roundId);
        EnsureDraft(round);

        var meter = ExpectedMeters(register.Meters, round.ReadAt).FirstOrDefault(expected => expected.Id == meterId)
            ?? throw new ReadingRoundException(ReadingRoundProblem.MeterNotExpected);

        var existing = register.Readings.FirstOrDefault(reading => reading.MeterId == meterId && !reading.IsDeleted && reading.ReadAt == round.ReadAt);
        if (existing != null)
        {
            var isInThisRound = register.Links.Any(link => link.ReadingRoundId == roundId && link.IsActive && link.ReadingId == existing.Id);

            throw new ReadingRoundException(isInThisRound
                ? ReadingRoundProblem.AlreadyRegistered
                : ReadingRoundProblem.ReadingExistsOutsideTheRound);
        }

        // The time is the time of the round, whatever the caller says.
        var reading = new MeterReading(meterId, details with { ReadAt = round.ReadAt }, now);
        EnsureFitsChronology(register, meter, reading);

        round.ReadingsChanged();

        return new ReadingRoundPlan { Round = round, Now = now, NewReading = reading };
    }

    /// <exception cref="KeyNotFoundException">No round or reading has the Id.</exception>
    /// <exception cref="ReadingRoundException">The round is not a draft, or the reading cannot be linked.</exception>
    public static ReadingRoundPlan PlanLinkReading(ReadingRoundRegister register, int roundId, int readingId, DateTime now)
    {
        var round = register.RoundWithId(roundId);
        EnsureDraft(round);

        var reading = register.Readings.FirstOrDefault(existing => existing.Id == readingId)
            ?? throw new KeyNotFoundException($"Reading {readingId} was not found.");

        var expectedIds = ExpectedMeters(register.Meters, round.ReadAt).Select(meter => meter.Id).ToHashSet();
        var isLinkable = FindLinkable(register, round, expectedIds).Any(candidate => candidate.Id == reading.Id);
        if (!isLinkable)
        {
            throw new ReadingRoundException(ReadingRoundProblem.ReadingCannotBeLinked);
        }

        round.ReadingsChanged();

        return new ReadingRoundPlan { Round = round, Now = now, LinkReadingIds = [reading.Id] };
    }

    /// <summary>Marks the values as checked against the meters. Every expected meter must be read first.</summary>
    /// <exception cref="ReadingRoundException">The round is not a draft, is out of date, or is not fully read.</exception>
    public static ReadingRoundPlan PlanMarkChecked(ReadingRoundRegister register, int roundId, int expectedRevision, DateTime now)
    {
        var round = register.RoundWithId(roundId);
        EnsureDraft(round);
        EnsureRevision(round, expectedRevision);

        var overview = Review(register, round);
        var blockers = overview.Blockers.Where(problem => problem is ReadingRoundProblem.NotAllRead or ReadingRoundProblem.UnexpectedReadings).ToList();
        if (blockers.Count > 0)
        {
            throw new ReadingRoundException(blockers[0]);
        }

        round.MarkChecked(now);

        return new ReadingRoundPlan { Round = round, Now = now };
    }

    /// <exception cref="ReadingRoundException">The round is not a draft, is out of date, or something stops it (see <see cref="ReadingRoundOverview.Blockers"/>).</exception>
    public static ReadingRoundPlan PlanComplete(ReadingRoundRegister register, int roundId, int expectedRevision, DateTime now)
    {
        var round = register.RoundWithId(roundId);
        EnsureDraft(round);
        EnsureRevision(round, expectedRevision);

        var overview = Review(register, round);
        if (overview.Blockers.Count > 0)
        {
            throw new ReadingRoundException(overview.Blockers[0]);
        }

        round.Complete(now);

        return new ReadingRoundPlan
        {
            Round = round,
            Now = now,
            ExpectedMeterIds = overview.Lines.Select(line => line.Meter.Id).ToList()
        };
    }

    /// <summary>
    /// Cancels a draft. The readings the round registered are deleted logically with the reason, and they and their history
    /// are kept. Readings that were tied to the round later are released and not changed.
    /// </summary>
    /// <exception cref="ArgumentException">The reason is missing or too long (ParamName "Reason").</exception>
    /// <exception cref="ReadingRoundException">The round is not a draft, or is out of date.</exception>
    public static ReadingRoundPlan PlanCancel(ReadingRoundRegister register, int roundId, int expectedRevision, string reason, DateTime now)
    {
        var round = register.RoundWithId(roundId);
        EnsureDraft(round);
        EnsureRevision(round, expectedRevision);

        var expectedIds = ExpectedMeters(register.Meters, round.ReadAt).Select(meter => meter.Id).ToList();
        round.Cancel(reason, now);

        // The round deletes only what it registered itself. A reading that existed on its own and was tied to the round later
        // is released and stays exactly as it was.
        var activeLinks = register.Links.Where(link => link.ReadingRoundId == roundId && link.IsActive).ToList();
        var createdIds = activeLinks.Where(link => link.Origin == ReadingRoundLinkOrigin.CreatedByRound).Select(link => link.ReadingId).ToHashSet();
        var released = activeLinks.Where(link => link.Origin == ReadingRoundLinkOrigin.LinkedLater).ToList();
        var deletions = new List<(MeterReading, MeterReadingRevision)>();

        foreach (var reading in register.Readings.Where(existing => createdIds.Contains(existing.Id) && !existing.IsDeleted))
        {
            var number = register.Revisions.Count(revision => revision.ReadingId == reading.Id) + 1;
            var revision = MeterReadingRevision.Capture(reading, number, MeterReadingChangeKind.Deleted, $"Runde avbrutt: {round.CancelReason}", now);
            reading.Delete(now);
            deletions.Add((reading, revision));
        }

        foreach (var link in released)
        {
            link.Release(now);
        }

        return new ReadingRoundPlan { Round = round, Now = now, Deletions = deletions, ReleasedLinks = released, ExpectedMeterIds = expectedIds };
    }

    private static List<Meter> ExpectedFor(ReadingRoundRegister register, ReadingRound round)
    {
        if (round.IsDraft)
        {
            return ExpectedMeters(register.Meters, round.ReadAt);
        }

        // A round that has ended keeps the meters it expected then, whatever has happened to the meters since.
        var snapshot = register.ExpectedMeters.Where(expected => expected.ReadingRoundId == round.Id).Select(expected => expected.MeterId).ToHashSet();

        return register.Meters
            .Where(meter => snapshot.Contains(meter.Id))
            .OrderBy(meter => !meter.IsMain)
            .ThenBy(meter => meter.CabinetNumber ?? 0)
            .ThenBy(meter => meter.Id)
            .ToList();
    }

    private static ReadingRoundLine LineFor(
        ReadingRoundRegister register, ReadingRound round, Meter meter, List<MeterReading> linked, List<ReadingRoundReading> links)
    {
        var ofMeter = linked.Where(reading => reading.MeterId == meter.Id).OrderBy(reading => reading.Id).ToList();
        var last = ofMeter.LastOrDefault();

        if (round.Status == ReadingRoundStatus.Cancelled)
        {
            return CancelledLine(register, meter, last, links);
        }

        var active = ofMeter.LastOrDefault(reading => !reading.IsDeleted);
        if (active != null)
        {
            return new ReadingRoundLine(meter, active, ReadingRoundLineState.Read, CountCorrections(register, active), OriginOf(links, active));
        }

        if (!round.IsDraft && last != null)
        {
            return new ReadingRoundLine(meter, last, ReadingRoundLineState.DeletedAfterwards, CountCorrections(register, last), OriginOf(links, last));
        }

        return new ReadingRoundLine(meter, null, ReadingRoundLineState.Missing, 0);
    }

    private static ReadingRoundLine CancelledLine(
        ReadingRoundRegister register, Meter meter, MeterReading? last, List<ReadingRoundReading> links)
    {
        if (last == null)
        {
            return new ReadingRoundLine(meter, null, ReadingRoundLineState.Missing, 0);
        }

        var link = links.First(candidate => candidate.ReadingId == last.Id);
        var state = link.Origin == ReadingRoundLinkOrigin.LinkedLater
            ? ReadingRoundLineState.KeptOutsideTheRound
            : ReadingRoundLineState.DeletedWithTheRound;

        return new ReadingRoundLine(meter, last, state, CountCorrections(register, last), link.Origin);
    }

    private static ReadingRoundLinkOrigin OriginOf(List<ReadingRoundReading> links, MeterReading reading)
    {
        return links.First(link => link.ReadingId == reading.Id).Origin;
    }

    private static int CountCorrections(ReadingRoundRegister register, MeterReading reading)
    {
        return register.Revisions.Count(revision => revision.ReadingId == reading.Id && revision.ChangeKind == MeterReadingChangeKind.Corrected);
    }

    private static List<MeterReading> FindLinkable(ReadingRoundRegister register, ReadingRound round, HashSet<int> expectedIds)
    {
        var linkedIds = register.Links.Where(link => link.IsActive).Select(link => link.ReadingId).ToHashSet();

        return register.Readings
            .Where(reading => !reading.IsDeleted
                && reading.ReadAt == round.ReadAt
                && expectedIds.Contains(reading.MeterId)
                && !linkedIds.Contains(reading.Id))
            .OrderBy(reading => reading.MeterId)
            .ToList();
    }

    private static List<ReadingRoundProblem> FindBlockers(
        ReadingRound round, List<ReadingRoundLine> lines, List<MeterReading> unexpected, ReadingRoundSetupCheck setupCheck)
    {
        var blockers = new List<ReadingRoundProblem>();

        if (lines.Any(line => line.State != ReadingRoundLineState.Read))
        {
            blockers.Add(ReadingRoundProblem.NotAllRead);
        }

        if (unexpected.Count > 0)
        {
            blockers.Add(ReadingRoundProblem.UnexpectedReadings);
        }

        if (!setupCheck.Matches)
        {
            blockers.Add(ReadingRoundProblem.SetupMismatch);
        }

        if (round.CheckedAt == null)
        {
            blockers.Add(ReadingRoundProblem.NotChecked);
        }

        return blockers;
    }

    private static int CountChangesAfterwards(ReadingRoundRegister register, ReadingRound round, HashSet<int> linkedIds)
    {
        if (round.Status != ReadingRoundStatus.Completed)
        {
            return 0;
        }

        return register.Revisions.Count(revision => linkedIds.Contains(revision.ReadingId) && revision.ChangedAt > round.CompletedAt);
    }

    private static void EnsureFitsChronology(ReadingRoundRegister register, Meter meter, MeterReading reading)
    {
        var others = register.Readings.Where(existing => existing.MeterId == meter.Id && !existing.IsDeleted);

        try
        {
            MeterHistory.EnsureFits(others, reading.ReadAt, reading.Kwh);
        }
        catch (MeterReadingSequenceException exception)
        {
            throw exception.ForMeter(meter.Id);
        }
    }

    private static void EnsureDraft(ReadingRound round)
    {
        if (!round.IsDraft)
        {
            throw new ReadingRoundException(round.Status == ReadingRoundStatus.Completed
                ? ReadingRoundProblem.RoundCompleted
                : ReadingRoundProblem.RoundCancelled);
        }
    }

    private static void EnsureRevision(ReadingRound round, int expectedRevision)
    {
        if (round.Revision != expectedRevision)
        {
            throw new ReadingRoundException(ReadingRoundProblem.ChangedInTheMeantime);
        }
    }
}
