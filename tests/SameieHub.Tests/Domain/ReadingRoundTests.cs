using SameieHub.Domain;
using SameieHub.Tests.Fakes;

namespace SameieHub.Tests.Domain;

/// <summary>The reading rounds, with made-up meters held in fakes. Storage and concurrency are tested against SQLite.</summary>
public class ReadingRoundTests
{
    private readonly FakeMeterRepository _meters = new();
    private readonly FakeMeterReadingRepository _readings = new();
    private readonly FakeHousingUnitRepository _units = new();
    private readonly ManualTimeProvider _clock = new(new DateTime(2026, 11, 18, 10, 30, 0, DateTimeKind.Utc));
    private readonly ChargingService _charging;
    private readonly MeterRegisterService _register;
    private readonly ReadingRoundService _rounds;

    private Meter _main = default!;
    private readonly List<Meter> _subs = [];

    public ReadingRoundTests()
    {
        var facility = new FakeChargingFacilityRepository(_meters);
        _charging = new ChargingService(facility, new FakeEvChargerRepository(_meters), _meters, _readings, _units, _clock);
        _register = new MeterRegisterService(new FakeMeterRegisterRepository(_meters, _readings), _clock);
        _rounds = new ReadingRoundService(new FakeReadingRoundRepository(_meters, _readings, facility), facility, _clock);
    }

    private DateTime Now => _clock.GetUtcNow().UtcDateTime;

    private DateTime At(int daysAgo) => Now.Date.AddDays(-daysAgo).AddHours(8);

    /// <summary>A facility with the given number of sub meters, one of them in each fuse cabinet 1 to 99.</summary>
    private async Task SetUpAsync(int subMeterCount, int? statedCount = null)
    {
        await _charging.SetUpFacilityAsync("Ladeanlegg");
        await _charging.DeclareAsync(statedCount ?? subMeterCount);

        _main = (await _charging.GetMainMeterAsync())!;
        for (var number = 1; number <= subMeterCount; number++)
        {
            var unit = new HousingUnit($"Fiktivdalen {number}");
            await _units.AddAsync(unit);
            var charger = await _charging.RegisterChargerAsync(unit.Id, new EvChargerDetails { ChargerNumber = $"L{number}" }, number);
            _subs.Add((await _charging.GetSubMeterAsync(charger.Id))!);
        }
    }

    private IEnumerable<Meter> AllMeters => _subs.Prepend(_main);

    private async Task<ReadingRoundOverview> OpenAsync(int daysAgo = 3)
    {
        var round = await _rounds.CreateRoundAsync(At(daysAgo), null);

        return await ReviewAsync(round.PublicId);
    }

    private async Task<ReadingRoundOverview> ReviewAsync(Guid publicId) => (await _rounds.GetRoundAsync(publicId))!;

    private async Task<ReadingRoundOverview> ReadEverythingAsync(ReadingRoundOverview overview, decimal kwh = 100m)
    {
        foreach (var meter in AllMeters)
        {
            await _rounds.RegisterReadingAsync(overview.Round.Id, meter.Id, kwh, null);
        }

        return await ReviewAsync(overview.Round.PublicId);
    }

    private async Task<ReadingRoundOverview> CheckAsync(ReadingRoundOverview overview)
    {
        await _rounds.MarkCheckedAsync(overview.Round.Id, overview.Round.Revision);

        return await ReviewAsync(overview.Round.PublicId);
    }

    private async Task<ReadingRoundOverview> CompleteAsync(ReadingRoundOverview overview)
    {
        await _rounds.CompleteAsync(overview.Round.Id, overview.Round.Revision);

        return await ReviewAsync(overview.Round.PublicId);
    }

    private static async Task<ReadingRoundProblem> ProblemOfAsync(Func<Task> action)
    {
        return (await Assert.ThrowsAsync<ReadingRoundException>(action)).Problem;
    }

    // Empty, partial and full rounds

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(8)]
    public async Task AnEmptyRound_ExpectsTheMainMeterAndEverySubMeter(int subMeterCount)
    {
        await SetUpAsync(subMeterCount);

        var overview = await OpenAsync();

        Assert.Equal(ReadingRoundStatus.Draft, overview.Round.Status);
        Assert.Equal((subMeterCount + 1, 0, subMeterCount + 1), (overview.ExpectedCount, overview.ReadCount, overview.MissingCount));
        Assert.True(overview.Lines[0].Meter.IsMain);
        Assert.Equal(Enumerable.Range(1, subMeterCount), overview.Lines.Skip(1).Select(line => line.Meter.CabinetNumber!.Value));
        Assert.All(overview.Lines, line => Assert.Equal((ReadingRoundLineState.Missing, null), (line.State, line.Reading)));
        Assert.Equal([ReadingRoundProblem.NotAllRead, ReadingRoundProblem.NotChecked], overview.Blockers);
        Assert.False(overview.CanComplete);
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(8)]
    public async Task APartlyFilledRound_CountsWhatIsReadAndWhatIsMissing(int subMeterCount)
    {
        await SetUpAsync(subMeterCount);
        var overview = await OpenAsync();

        await _rounds.RegisterReadingAsync(overview.Round.Id, _main.Id, 500m, null);
        await _rounds.RegisterReadingAsync(overview.Round.Id, _subs[0].Id, 40m, null);
        overview = await ReviewAsync(overview.Round.PublicId);

        Assert.Equal((subMeterCount + 1, 2, subMeterCount - 1), (overview.ExpectedCount, overview.ReadCount, overview.MissingCount));
        Assert.Equal(ReadingRoundProblem.NotAllRead, overview.Blockers[0]);
        Assert.Equal(ReadingRoundLineState.Missing, overview.Lines[^1].State);
    }

    [Fact]
    public async Task ZeroKwh_IsAReadingAndIsNeverTheSameAsMissing()
    {
        await SetUpAsync(2);
        var overview = await OpenAsync();

        await _rounds.RegisterReadingAsync(overview.Round.Id, _subs[0].Id, 0m, null);
        overview = await ReviewAsync(overview.Round.PublicId);

        var zero = overview.Lines.Single(line => line.Meter.Id == _subs[0].Id);
        var missing = overview.Lines.Single(line => line.Meter.Id == _subs[1].Id);
        Assert.Equal((ReadingRoundLineState.Read, 0m), (zero.State, zero.Reading!.Kwh));
        Assert.Equal((ReadingRoundLineState.Missing, null), (missing.State, missing.Reading));
        Assert.Equal(1, overview.ReadCount);
        Assert.Empty(await _charging.GetReadingsAsync(_subs[1].Id));
    }

    [Fact]
    public async Task AFullyReadAndCheckedRound_CanBeCompleted()
    {
        await SetUpAsync(5);
        var overview = await ReadEverythingAsync(await OpenAsync());
        Assert.Equal([ReadingRoundProblem.NotChecked], overview.Blockers);

        overview = await CheckAsync(overview);
        Assert.True(overview.CanComplete);
        overview = await CompleteAsync(overview);

        Assert.Equal(ReadingRoundStatus.Completed, overview.Round.Status);
        Assert.Equal(_clock.GetUtcNow().UtcDateTime, overview.Round.CompletedAt);
        Assert.Equal((6, 6, 0), (overview.ExpectedCount, overview.ReadCount, overview.MissingCount));
        Assert.Empty(overview.Blockers);
    }

    [Fact]
    public async Task ARoundWithAMissingReading_CannotBeCheckedOrCompleted()
    {
        await SetUpAsync(2);
        var overview = await OpenAsync();
        await _rounds.RegisterReadingAsync(overview.Round.Id, _main.Id, 500m, null);
        overview = await ReviewAsync(overview.Round.PublicId);

        Assert.Equal(ReadingRoundProblem.NotAllRead, await ProblemOfAsync(() => _rounds.MarkCheckedAsync(overview.Round.Id, overview.Round.Revision)));
        Assert.Equal(ReadingRoundProblem.NotAllRead, await ProblemOfAsync(() => _rounds.CompleteAsync(overview.Round.Id, overview.Round.Revision)));
    }

    [Fact]
    public async Task ARoundThatIsNotChecked_CannotBeCompleted()
    {
        await SetUpAsync(2);
        var overview = await ReadEverythingAsync(await OpenAsync());

        Assert.Equal(ReadingRoundProblem.NotChecked, await ProblemOfAsync(() => _rounds.CompleteAsync(overview.Round.Id, overview.Round.Revision)));
        Assert.Equal(ReadingRoundStatus.Draft, (await ReviewAsync(overview.Round.PublicId)).Round.Status);
    }

    [Fact]
    public async Task TheReadingsOfARound_AreOrdinaryReadingsWithTheirOwnIdentity()
    {
        await SetUpAsync(2);
        var overview = await OpenAsync();

        var reading = await _rounds.RegisterReadingAsync(overview.Round.Id, _subs[0].Id, 40.123456m, "Lest av eier");

        var stored = Assert.Single(await _charging.GetReadingsAsync(_subs[0].Id));
        Assert.Equal((reading.Id, reading.PublicId, At(3), 40.123456m), (stored.Id, stored.PublicId, stored.ReadAt, stored.Kwh));
        Assert.NotEqual(overview.Round.PublicId, stored.PublicId);
    }

    [Fact]
    public async Task TheTimeOfARound_KeepsItsSecondsAndFractions()
    {
        await SetUpAsync(2);
        var readAt = At(3).AddMinutes(7).AddSeconds(42).AddTicks(1234);

        var round = await _rounds.CreateRoundAsync(readAt, null);
        var reading = await _rounds.RegisterReadingAsync(round.Id, _main.Id, 10m, null);

        Assert.Equal(readAt, (await ReviewAsync(round.PublicId)).Round.ReadAt);
        Assert.Equal(readAt, reading.ReadAt);
    }

    // Setup and meters

    [Fact]
    public async Task WhenTheStatedCountDiffersFromTheRegisteredMeters_TheRoundCannotBeCompleted()
    {
        await SetUpAsync(4, statedCount: 5);
        var overview = await CheckAsync(await ReadEverythingAsync(await OpenAsync()));

        Assert.False(overview.SetupCheck.Matches);
        Assert.Equal((5, 4), (overview.SetupCheck.Setup!.SubMeterCount, overview.SetupCheck.ExpectedPlaces));
        Assert.Equal([ReadingRoundProblem.SetupMismatch], overview.Blockers);
        Assert.Equal(ReadingRoundProblem.SetupMismatch, await ProblemOfAsync(() => _rounds.CompleteAsync(overview.Round.Id, overview.Round.Revision)));
    }

    [Fact]
    public async Task WhenNoCountIsStated_TheRoundCanBeCompletedAndSaysSo()
    {
        await _charging.SetUpFacilityAsync("Ladeanlegg");
        _main = (await _charging.GetMainMeterAsync())!;
        var overview = await CheckAsync(await ReadEverythingAsync(await OpenAsync()));

        Assert.False(overview.SetupCheck.HasStatement);
        Assert.True(overview.CanComplete);
    }

    [Fact]
    public async Task TheStatedCountOfTheTimeOfTheRoundIsUsed_NotTheLatestOne()
    {
        await SetUpAsync(2, statedCount: 2);
        await _charging.RegisterFacilitySetupAsync(At(1), 3, null, "Ny lader planlagt");

        var overview = await OpenAsync(daysAgo: 3);

        Assert.Equal(2, overview.SetupCheck.Setup!.SubMeterCount);
        Assert.True(overview.SetupCheck.Matches);
    }

    [Fact]
    public async Task AMeterThatWasReplacedBeforeTheRound_IsNotExpectedButTheNewOneIs()
    {
        await SetUpAsync(2);
        var old = _subs[0];
        await _charging.RegisterReadingAsync(old.Id, new MeterReadingDetails { ReadAt = At(30), Kwh = 80m });
        var replacement = await _register.ReplaceMeterAsync(old.Id, InMemoryMeterRegister.Details(At(10), 120m, 0m));
        var overview = await OpenAsync();

        Assert.DoesNotContain(overview.Lines, line => line.Meter.Id == old.Id);
        Assert.Contains(overview.Lines, line => line.Meter.Id == replacement.NewMeterId);
        Assert.Equal(3, overview.ExpectedCount);
        Assert.Equal(ReadingRoundProblem.MeterNotExpected,
            await ProblemOfAsync(() => _rounds.RegisterReadingAsync(overview.Round.Id, old.Id, 130m, null)));
    }

    [Fact]
    public async Task AReadingOnTheNewMeterNeverMixesWithTheValuesOfTheOldOne()
    {
        await SetUpAsync(2);
        var old = _subs[0];
        await _charging.RegisterReadingAsync(old.Id, new MeterReadingDetails { ReadAt = At(30), Kwh = 8000m });
        var replacement = await _register.ReplaceMeterAsync(old.Id, InMemoryMeterRegister.Details(At(10), 8100m, 0m));
        var overview = await OpenAsync();

        var reading = await _rounds.RegisterReadingAsync(overview.Round.Id, replacement.NewMeterId, 12m, null);

        Assert.Equal(replacement.NewMeterId, reading.MeterId);
        Assert.Equal([8000m, 8100m], (await _charging.GetReadingsAsync(old.Id)).Select(existing => existing.Kwh));
    }

    [Fact]
    public async Task AtTheTimeOfAReplacement_BothTheOldAndTheNewMeterAreExpected()
    {
        await SetUpAsync(2);
        var old = _subs[0];
        await _charging.RegisterReadingAsync(old.Id, new MeterReadingDetails { ReadAt = At(30), Kwh = 8000m });
        var replacement = await _register.ReplaceMeterAsync(old.Id, InMemoryMeterRegister.Details(At(10), 8100m, 0m));

        var overview = await OpenAsync(daysAgo: 10);

        Assert.Equal(4, overview.ExpectedCount);
        Assert.Equal(0, overview.ReadCount);
        var offered = overview.LinkableReadings.Select(reading => reading.MeterId).Order();
        Assert.Equal(new[] { old.Id, replacement.NewMeterId }.Order(), offered);
        Assert.Equal(4, overview.MissingCount);
        Assert.Equal(2, overview.SetupCheck.ExpectedPlaces);
    }

    // Existing readings

    [Fact]
    public async Task ReadingsRegisteredBeforeTheRound_AreNotTouchedByCreatingIt_ButAreOffered()
    {
        await SetUpAsync(2);
        var earlier = await _charging.RegisterReadingAsync(_subs[0].Id, new MeterReadingDetails { ReadAt = At(3), Kwh = 40m });
        var otherTime = await _charging.RegisterReadingAsync(_subs[1].Id, new MeterReadingDetails { ReadAt = At(3).AddMinutes(1), Kwh = 50m });

        var overview = await OpenAsync();

        Assert.Equal(0, overview.ReadCount);
        Assert.All(overview.Lines, line => Assert.Equal(ReadingRoundLineState.Missing, line.State));
        Assert.Equal(earlier.Id, Assert.Single(overview.LinkableReadings).Id);
        var stored = Assert.Single(await _charging.GetReadingsAsync(_subs[0].Id));
        Assert.Equal((earlier.Id, earlier.PublicId, 40m, false), (stored.Id, stored.PublicId, stored.Kwh, stored.IsDeleted));
        Assert.Empty(await _charging.GetReadingHistoryAsync(_subs[0].Id));
        Assert.Equal(otherTime.Id, Assert.Single(await _charging.GetReadingsAsync(_subs[1].Id)).Id);
    }

    [Fact]
    public async Task ALinkedReading_KeepsItsIdentityAndIsMarkedAsLinkedLater()
    {
        await SetUpAsync(2);
        var earlier = await _charging.RegisterReadingAsync(_subs[0].Id, new MeterReadingDetails { ReadAt = At(3), Kwh = 40m });
        var overview = await OpenAsync();

        await _rounds.LinkReadingAsync(overview.Round.Id, earlier.Id);

        var line = (await ReviewAsync(overview.Round.PublicId)).Lines.Single(existing => existing.Meter.Id == _subs[0].Id);
        Assert.Equal((ReadingRoundLineState.Read, earlier.Id, earlier.PublicId, ReadingRoundLinkOrigin.LinkedLater),
            (line.State, line.Reading!.Id, line.Reading.PublicId, line.Origin));
    }

    [Fact]
    public async Task ARegisteredReading_IsMarkedAsCreatedByTheRound()
    {
        await SetUpAsync(2);
        var overview = await OpenAsync();
        await _rounds.RegisterReadingAsync(overview.Round.Id, _subs[0].Id, 40m, null);

        var line = (await ReviewAsync(overview.Round.PublicId)).Lines.Single(existing => existing.Meter.Id == _subs[0].Id);

        Assert.Equal(ReadingRoundLinkOrigin.CreatedByRound, line.Origin);
    }

    [Fact]
    public async Task AReadingRegisteredLaterAtTheTimeOfTheRound_CanBeLinkedButIsNotDuplicated()
    {
        await SetUpAsync(2);
        var overview = await OpenAsync();
        var outside = await _charging.RegisterReadingAsync(_subs[0].Id, new MeterReadingDetails { ReadAt = At(3), Kwh = 40m });
        overview = await ReviewAsync(overview.Round.PublicId);

        Assert.Equal(outside.Id, Assert.Single(overview.LinkableReadings).Id);
        Assert.Equal(ReadingRoundProblem.ReadingExistsOutsideTheRound,
            await ProblemOfAsync(() => _rounds.RegisterReadingAsync(overview.Round.Id, _subs[0].Id, 41m, null)));

        await _rounds.LinkReadingAsync(overview.Round.Id, outside.Id);
        overview = await ReviewAsync(overview.Round.PublicId);

        Assert.Empty(overview.LinkableReadings);
        Assert.Equal(outside.Id, overview.Lines.Single(line => line.Meter.Id == _subs[0].Id).Reading!.Id);
        Assert.Equal(ReadingRoundProblem.ReadingCannotBeLinked, await ProblemOfAsync(() => _rounds.LinkReadingAsync(overview.Round.Id, outside.Id)));
    }

    [Fact]
    public async Task AReadingAtAnotherTime_CannotBeLinked()
    {
        await SetUpAsync(2);
        var overview = await OpenAsync();
        var other = await _charging.RegisterReadingAsync(_subs[0].Id, new MeterReadingDetails { ReadAt = At(2), Kwh = 40m });

        Assert.Equal(ReadingRoundProblem.ReadingCannotBeLinked, await ProblemOfAsync(() => _rounds.LinkReadingAsync(overview.Round.Id, other.Id)));
    }

    // Double registration

    [Fact]
    public async Task RegisteringTheSameMeterTwice_IsRefusedAndKeepsTheFirstValue()
    {
        await SetUpAsync(2);
        var overview = await OpenAsync();
        var first = await _rounds.RegisterReadingAsync(overview.Round.Id, _subs[0].Id, 40m, null);

        var problem = await ProblemOfAsync(() => _rounds.RegisterReadingAsync(overview.Round.Id, _subs[0].Id, 40m, null));

        Assert.Equal(ReadingRoundProblem.AlreadyRegistered, problem);
        var stored = Assert.Single(await _charging.GetReadingsAsync(_subs[0].Id));
        Assert.Equal((first.Id, 40m), (stored.Id, stored.Kwh));
    }

    [Fact]
    public async Task AMeterThatIsNotInTheFacility_IsNotExpected()
    {
        await SetUpAsync(2);
        var overview = await OpenAsync();

        Assert.Equal(ReadingRoundProblem.MeterNotExpected, await ProblemOfAsync(() => _rounds.RegisterReadingAsync(overview.Round.Id, 999, 1m, null)));
    }

    [Fact]
    public async Task ADeletedReadingInADraft_CanBeRegisteredAgain()
    {
        await SetUpAsync(2);
        var overview = await OpenAsync();
        var wrong = await _rounds.RegisterReadingAsync(overview.Round.Id, _subs[0].Id, 400m, null);
        await _charging.DeleteReadingAsync(wrong.Id, "Feil måler");

        var again = await _rounds.RegisterReadingAsync(overview.Round.Id, _subs[0].Id, 40m, null);

        overview = await ReviewAsync(overview.Round.PublicId);
        Assert.Equal(again.Id, overview.Lines.Single(line => line.Meter.Id == _subs[0].Id).Reading!.Id);
        Assert.NotEqual(wrong.Id, again.Id);
    }

    // Values

    [Fact]
    public async Task AValueThatIsLowerThanAnEarlierReading_IsRefusedAndNamesTheMeter()
    {
        await SetUpAsync(2);
        await _charging.RegisterReadingAsync(_subs[0].Id, new MeterReadingDetails { ReadAt = At(20), Kwh = 100m });
        var overview = await OpenAsync();

        var exception = await Assert.ThrowsAsync<MeterReadingSequenceException>(() => _rounds.RegisterReadingAsync(overview.Round.Id, _subs[0].Id, 90m, null));

        Assert.Equal(_subs[0].Id, exception.MeterId);
        Assert.DoesNotContain((await ReviewAsync(overview.Round.PublicId)).Lines, line => line.State == ReadingRoundLineState.Read);
    }

    [Theory]
    [InlineData(-1)]
    [InlineData(10000000)]
    public async Task AnInvalidValue_IsRefused(int kwh)
    {
        await SetUpAsync(2);
        var overview = await OpenAsync();

        var exception = await Assert.ThrowsAsync<ArgumentException>(() => _rounds.RegisterReadingAsync(overview.Round.Id, _subs[0].Id, kwh, null));

        Assert.Equal("Kwh", exception.ParamName);
    }

    [Fact]
    public async Task MoreThanSixDecimals_AreRefusedAndNeverRounded()
    {
        await SetUpAsync(2);
        var overview = await OpenAsync();

        var exception = await Assert.ThrowsAsync<ArgumentException>(() => _rounds.RegisterReadingAsync(overview.Round.Id, _subs[0].Id, 1.1234567m, null));

        Assert.Equal("Kwh", exception.ParamName);
    }

    [Fact]
    public async Task ATimeInTheFutureOrBeforeTheLimit_IsRefusedWhenARoundIsOpened()
    {
        await SetUpAsync(2);

        foreach (var readAt in new[] { Now.AddMinutes(1), new DateTime(1999, 12, 31, 0, 0, 0, DateTimeKind.Utc), DateTime.SpecifyKind(At(3), DateTimeKind.Local) })
        {
            var exception = await Assert.ThrowsAsync<ArgumentException>(() => _rounds.CreateRoundAsync(readAt, null));
            Assert.Equal("ReadAt", exception.ParamName);
        }

        Assert.Empty(await _rounds.GetRoundsAsync());
    }

    [Fact]
    public async Task ARoundWithoutAFacility_CannotBeOpened()
    {
        await Assert.ThrowsAsync<InvalidOperationException>(() => _rounds.CreateRoundAsync(At(3), null));
    }

    // Rounds that exist together

    [Fact]
    public async Task OnlyOneRoundCanBeOpenAtATime()
    {
        await SetUpAsync(2);
        await OpenAsync(daysAgo: 5);

        Assert.Equal(ReadingRoundProblem.AnotherRoundIsOpen, await ProblemOfAsync(() => _rounds.CreateRoundAsync(At(3), null)));
        Assert.Single(await _rounds.GetRoundsAsync());
    }

    [Fact]
    public async Task ATimeThatIsTakenByARoundThatIsNotCancelled_CannotBeUsedAgain()
    {
        await SetUpAsync(2);
        var overview = await CompleteAsync(await CheckAsync(await ReadEverythingAsync(await OpenAsync(daysAgo: 5))));

        Assert.Equal(ReadingRoundStatus.Completed, overview.Round.Status);
        Assert.Equal(ReadingRoundProblem.ReadAtIsTaken, await ProblemOfAsync(() => _rounds.CreateRoundAsync(At(5), null)));
    }

    [Fact]
    public async Task ATimeThatBelongedToACancelledRound_CanBeUsedAgain()
    {
        await SetUpAsync(2);
        var overview = await OpenAsync(daysAgo: 5);
        await _rounds.CancelAsync(overview.Round.Id, overview.Round.Revision, "Feil dato");

        var again = await _rounds.CreateRoundAsync(At(5), null);

        Assert.Equal(2, (await _rounds.GetRoundsAsync()).Count);
        Assert.NotEqual(overview.Round.PublicId, again.PublicId);
    }

    [Fact]
    public async Task TheRoundsAreListedWithTheLatestFirst_AndHistoricalRoundsAreKept()
    {
        await SetUpAsync(2);
        await CompleteAsync(await CheckAsync(await ReadEverythingAsync(await OpenAsync(daysAgo: 10), 100m)));
        await CompleteAsync(await CheckAsync(await ReadEverythingAsync(await OpenAsync(daysAgo: 3), 150m)));

        var rounds = await _rounds.GetRoundsAsync();

        Assert.Equal([At(3), At(10)], rounds.Select(round => round.Round.ReadAt));
        Assert.All(rounds, round => Assert.Equal(ReadingRoundStatus.Completed, round.Round.Status));
        Assert.Equal([100m, 150m], (await _charging.GetReadingsAsync(_main.Id)).Select(reading => reading.Kwh));
    }

    // Transitions

    [Fact]
    public async Task ACompletedRound_CannotBeChangedAgain()
    {
        await SetUpAsync(2);
        var overview = await CompleteAsync(await CheckAsync(await ReadEverythingAsync(await OpenAsync())));

        var round = overview.Round;
        Assert.Equal(ReadingRoundProblem.RoundCompleted, await ProblemOfAsync(() => _rounds.CompleteAsync(round.Id, round.Revision)));
        Assert.Equal(ReadingRoundProblem.RoundCompleted, await ProblemOfAsync(() => _rounds.CancelAsync(round.Id, round.Revision, "Skulle ikke")));
        Assert.Equal(ReadingRoundProblem.RoundCompleted, await ProblemOfAsync(() => _rounds.MarkCheckedAsync(round.Id, round.Revision)));
        Assert.Equal(ReadingRoundProblem.RoundCompleted, await ProblemOfAsync(() => _rounds.RegisterReadingAsync(round.Id, _main.Id, 1m, null)));
        Assert.Equal(ReadingRoundProblem.RoundCompleted, await ProblemOfAsync(() => _rounds.LinkReadingAsync(round.Id, 1)));
        Assert.Equal((ReadingRoundStatus.Completed, round.Revision), ((await ReviewAsync(round.PublicId)).Round.Status, (await ReviewAsync(round.PublicId)).Round.Revision));
    }

    [Fact]
    public async Task ACancelledRound_CannotBeChangedAgain()
    {
        await SetUpAsync(2);
        var overview = await OpenAsync();
        await _rounds.CancelAsync(overview.Round.Id, overview.Round.Revision, "Feil dato");
        var round = (await ReviewAsync(overview.Round.PublicId)).Round;

        Assert.Equal(ReadingRoundProblem.RoundCancelled, await ProblemOfAsync(() => _rounds.CompleteAsync(round.Id, round.Revision)));
        Assert.Equal(ReadingRoundProblem.RoundCancelled, await ProblemOfAsync(() => _rounds.CancelAsync(round.Id, round.Revision, "Igjen")));
        Assert.Equal(ReadingRoundProblem.RoundCancelled, await ProblemOfAsync(() => _rounds.RegisterReadingAsync(round.Id, _main.Id, 1m, null)));
        Assert.Equal(ReadingRoundProblem.RoundCancelled, await ProblemOfAsync(() => _rounds.MarkCheckedAsync(round.Id, round.Revision)));
        Assert.Equal("Feil dato", round.CancelReason);
    }

    [Fact]
    public async Task ADecisionOnAScreenThatIsOutOfDate_IsRefused()
    {
        await SetUpAsync(2);
        var overview = await ReadEverythingAsync(await OpenAsync());
        var seen = overview.Round.Revision;
        await _rounds.MarkCheckedAsync(overview.Round.Id, seen);

        Assert.Equal(ReadingRoundProblem.ChangedInTheMeantime, await ProblemOfAsync(() => _rounds.CompleteAsync(overview.Round.Id, seen)));
        Assert.Equal(ReadingRoundProblem.ChangedInTheMeantime, await ProblemOfAsync(() => _rounds.CancelAsync(overview.Round.Id, seen, "Utdatert")));
        Assert.Equal(ReadingRoundStatus.Draft, (await ReviewAsync(overview.Round.PublicId)).Round.Status);
    }

    [Fact]
    public async Task EveryStepMovesTheRevisionOn()
    {
        await SetUpAsync(2);
        var overview = await OpenAsync();
        var revisions = new List<int> { overview.Round.Revision };

        foreach (var meter in AllMeters)
        {
            await _rounds.RegisterReadingAsync(overview.Round.Id, meter.Id, 10m, null);
            revisions.Add((await ReviewAsync(overview.Round.PublicId)).Round.Revision);
        }

        Assert.Equal(revisions.Order(), revisions);
        Assert.Equal(revisions.Count, revisions.Distinct().Count());
    }

    [Fact]
    public async Task ACancelledRound_KeepsItsReadingsAsHistoryWithTheReason()
    {
        await SetUpAsync(2);
        var overview = await OpenAsync();
        var reading = await _rounds.RegisterReadingAsync(overview.Round.Id, _subs[0].Id, 40m, null);
        overview = await ReviewAsync(overview.Round.PublicId);

        await _rounds.CancelAsync(overview.Round.Id, overview.Round.Revision, "Lest på feil dato");

        overview = await ReviewAsync(overview.Round.PublicId);
        Assert.Equal(ReadingRoundStatus.Cancelled, overview.Round.Status);
        Assert.Empty(await _charging.GetAllReadingsAsync());
        var history = Assert.Single(await _charging.GetReadingHistoryAsync(_subs[0].Id));
        Assert.Equal(reading.Id, history.Reading.Id);
        Assert.True(history.Reading.IsDeleted);
        var revision = Assert.Single(history.Revisions);
        Assert.Equal((MeterReadingChangeKind.Deleted, 40m), (revision.ChangeKind, revision.Kwh));
        Assert.Contains("Lest på feil dato", revision.Reason);
        var line = overview.Lines.Single(existing => existing.Meter.Id == _subs[0].Id);
        Assert.Equal((ReadingRoundLineState.DeletedWithTheRound, reading.Id), (line.State, line.Reading!.Id));
        Assert.Equal(ReadingRoundLineState.Missing, overview.Lines.Single(existing => existing.Meter.Id == _main.Id).State);
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public async Task CancellingNeedsAReason(string reason)
    {
        await SetUpAsync(2);
        var overview = await OpenAsync();

        var exception = await Assert.ThrowsAsync<ArgumentException>(() => _rounds.CancelAsync(overview.Round.Id, overview.Round.Revision, reason));

        Assert.Equal("Reason", exception.ParamName);
        Assert.Equal(ReadingRoundStatus.Draft, (await ReviewAsync(overview.Round.PublicId)).Round.Status);
    }

    [Fact]
    public async Task AReadingOfAnotherRound_IsNotTouchedWhenARoundIsCancelled()
    {
        await SetUpAsync(2);
        var first = await CompleteAsync(await CheckAsync(await ReadEverythingAsync(await OpenAsync(daysAgo: 10), 100m)));
        var second = await OpenAsync(daysAgo: 3);
        await _rounds.RegisterReadingAsync(second.Round.Id, _main.Id, 150m, null);

        await _rounds.CancelAsync(second.Round.Id, (await ReviewAsync(second.Round.PublicId)).Round.Revision, "Avbrutt");

        Assert.Equal([100m], (await _charging.GetReadingsAsync(_main.Id)).Select(reading => reading.Kwh));
        Assert.Equal(first.ReadCount, (await ReviewAsync(first.Round.PublicId)).ReadCount);
    }

    [Fact]
    public async Task ACompletedRound_KeepsTheMetersItExpectedWhenLaterMetersAreReplaced()
    {
        await SetUpAsync(2);
        await CompleteAsync(await CheckAsync(await ReadEverythingAsync(await OpenAsync(daysAgo: 10))));
        await _register.ReplaceMeterAsync(_subs[0].Id, InMemoryMeterRegister.Details(At(2), 120m, 0m));

        var overview = (await _rounds.GetRoundsAsync()).Single();

        Assert.Equal(3, overview.ExpectedCount);
        Assert.Equal(3, overview.ReadCount);
        Assert.Contains(overview.Lines, line => line.Meter.Id == _subs[0].Id);
    }

    // Cancelling and the readings that existed before

    [Fact]
    public async Task CancellingARound_NeverChangesAReadingThatExistedBeforeItWasLinked()
    {
        await SetUpAsync(2);
        var independent = await _charging.RegisterReadingAsync(_subs[0].Id, new MeterReadingDetails { ReadAt = At(3), Kwh = 40m, Notes = "Opprinnelig" });
        var overview = await OpenAsync();
        await _rounds.LinkReadingAsync(overview.Round.Id, independent.Id);
        overview = await ReviewAsync(overview.Round.PublicId);

        await _rounds.CancelAsync(overview.Round.Id, overview.Round.Revision, "Feil runde");

        var stored = Assert.Single(await _charging.GetReadingsAsync(_subs[0].Id));
        Assert.Equal((independent.Id, independent.PublicId, 40m, "Opprinnelig", false), (stored.Id, stored.PublicId, stored.Kwh, stored.Notes, stored.IsDeleted));
        Assert.Empty(await _charging.GetReadingHistoryAsync(_subs[0].Id));
        overview = await ReviewAsync(overview.Round.PublicId);
        var line = overview.Lines.Single(existing => existing.Meter.Id == _subs[0].Id);
        Assert.Equal((ReadingRoundLineState.KeptOutsideTheRound, independent.Id), (line.State, line.Reading!.Id));
        Assert.Equal(0, overview.ReadCount);
    }

    [Fact]
    public async Task CancellingARound_DeletesOnlyWhatTheRoundRegistered()
    {
        await SetUpAsync(2);
        var independent = await _charging.RegisterReadingAsync(_subs[0].Id, new MeterReadingDetails { ReadAt = At(3), Kwh = 40m });
        var overview = await OpenAsync();
        await _rounds.LinkReadingAsync(overview.Round.Id, independent.Id);
        var created = await _rounds.RegisterReadingAsync(overview.Round.Id, _subs[1].Id, 50m, null);
        overview = await ReviewAsync(overview.Round.PublicId);

        await _rounds.CancelAsync(overview.Round.Id, overview.Round.Revision, "Feil runde");

        Assert.Equal([independent.Id], (await _charging.GetAllReadingsAsync()).Select(reading => reading.Id));
        var history = Assert.Single(await _charging.GetReadingHistoryAsync(_subs[1].Id));
        Assert.Equal((created.Id, true), (history.Reading.Id, history.Reading.IsDeleted));
    }

    [Fact]
    public async Task AReadingThatWasReleasedByACancellation_CanBeLinkedToANewRoundAtTheSameTime()
    {
        await SetUpAsync(2);
        var independent = await _charging.RegisterReadingAsync(_subs[0].Id, new MeterReadingDetails { ReadAt = At(3), Kwh = 40m });
        var first = await OpenAsync();
        await _rounds.LinkReadingAsync(first.Round.Id, independent.Id);
        await _rounds.CancelAsync(first.Round.Id, (await ReviewAsync(first.Round.PublicId)).Round.Revision, "Feil runde");

        var second = await OpenAsync();

        Assert.Equal(independent.Id, Assert.Single(second.LinkableReadings).Id);
        await _rounds.LinkReadingAsync(second.Round.Id, independent.Id);
        Assert.Equal(independent.Id, (await ReviewAsync(second.Round.PublicId)).Lines.Single(line => line.Meter.Id == _subs[0].Id).Reading!.Id);
    }

    [Fact]
    public async Task CancellingTwice_ChangesNothingTheSecondTime()
    {
        await SetUpAsync(2);
        var overview = await OpenAsync();
        await _rounds.RegisterReadingAsync(overview.Round.Id, _subs[0].Id, 40m, null);
        overview = await ReviewAsync(overview.Round.PublicId);
        await _rounds.CancelAsync(overview.Round.Id, overview.Round.Revision, "Første");
        var cancelled = await ReviewAsync(overview.Round.PublicId);
        var revisionsBefore = (await _charging.GetReadingHistoryAsync(_subs[0].Id)).Single().Revisions.Count;

        var problem = await ProblemOfAsync(() => _rounds.CancelAsync(cancelled.Round.Id, cancelled.Round.Revision, "Andre"));

        Assert.Equal(ReadingRoundProblem.RoundCancelled, problem);
        var after = await ReviewAsync(overview.Round.PublicId);
        Assert.Equal(("Første", cancelled.Round.Revision, cancelled.Round.CancelledAt), (after.Round.CancelReason, after.Round.Revision, after.Round.CancelledAt));
        Assert.Equal(revisionsBefore, (await _charging.GetReadingHistoryAsync(_subs[0].Id)).Single().Revisions.Count);
    }

    [Fact]
    public async Task ACancelledRound_CannotLinkReadings()
    {
        await SetUpAsync(2);
        var independent = await _charging.RegisterReadingAsync(_subs[0].Id, new MeterReadingDetails { ReadAt = At(3), Kwh = 40m });
        var overview = await OpenAsync();
        await _rounds.CancelAsync(overview.Round.Id, overview.Round.Revision, "Feil runde");

        Assert.Equal(ReadingRoundProblem.RoundCancelled, await ProblemOfAsync(() => _rounds.LinkReadingAsync(overview.Round.Id, independent.Id)));
    }

    [Fact]
    public async Task AReadingThatBelongsToAnotherRound_CannotBeLinkedAndIsNotOffered()
    {
        await SetUpAsync(2);
        var first = await OpenAsync();
        var created = await _rounds.RegisterReadingAsync(first.Round.Id, _subs[0].Id, 40m, null);
        await _rounds.CancelAsync(first.Round.Id, (await ReviewAsync(first.Round.PublicId)).Round.Revision, "Feil runde");

        var second = await OpenAsync();

        Assert.Empty(second.LinkableReadings);
        Assert.Equal(ReadingRoundProblem.ReadingCannotBeLinked, await ProblemOfAsync(() => _rounds.LinkReadingAsync(second.Round.Id, created.Id)));
    }
}
