using SameieHub.Domain;
using static SameieHub.Tests.Domain.InMemoryMeterRegister;

namespace SameieHub.Tests.Domain;

/// <summary>Replacing physical meters, annulling a replacement, physical information and external links.</summary>
public class MeterRegisterRulesTests
{
    private static readonly DateTime Start = new(2026, 10, 1, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Swap = new(2026, 10, 15, 12, 0, 0, DateTimeKind.Utc);
    private static readonly Guid AppId = new("11111111-2222-3333-4444-555555555555");
    private static readonly Guid OtherAppId = new("66666666-7777-8888-9999-000000000000");

    private readonly InMemoryMeterRegister _register = new();
    private readonly Meter _main;
    private readonly Meter _sub;

    public MeterRegisterRulesTests()
    {
        _main = _register.AddMainMeter();
        _sub = _register.AddSubMeter(1);
        _register.Read(_sub, Start, 8300m);
    }

    private MeterReplacementPlan Plan(MeterReplacementDetails details, Meter? meter = null)
    {
        return MeterRegisterRules.PlanReplacement(_register.Snapshot(), (meter ?? _sub).Id, details, Now);
    }

    private MeterRegisterProblem ProblemOf(Action action) => Assert.Throws<MeterRegisterException>(action).Problem;

    // Identity

    [Fact]
    public void AMeterOfBeforeThisMilestone_HasNoInventedInformation()
    {
        Assert.Null(_sub.SerialNumber);
        Assert.Null(_sub.InstalledAt);
        Assert.Null(_sub.RetiredAt);
        Assert.True(_sub.IsInService);
        Assert.True(_sub.WasInServiceAt(MeterReading.MinReadAt));
    }

    [Fact]
    public void AReplacement_GivesTheNewPhysicalMeterItsOwnIdentityAtTheSamePlace()
    {
        var publicId = _sub.PublicId;

        var newMeter = _register.Replace(_sub, Swap, 8450m, 0m, " SN-NY-1 ");

        Assert.Equal(publicId, _sub.PublicId);
        Assert.NotEqual(publicId, newMeter.PublicId);
        Assert.True(newMeter.IsSamePlace(_sub));
        Assert.Equal(_sub.CabinetNumber, newMeter.CabinetNumber);
        Assert.Equal("SN-NY-1", newMeter.SerialNumber);
        Assert.Equal(Swap, newMeter.InstalledAt);
        Assert.Equal(Swap, _sub.RetiredAt);
        Assert.Null(_sub.SerialNumber);
        Assert.Null(_sub.InstalledAt);
    }

    [Fact]
    public void AReplacement_RegistersOneReadingOnEachMeterAndMovesNone()
    {
        var newMeter = _register.Replace(_sub, Swap, 8450m, 0m);

        var oldReadings = _register.Snapshot().ReadingsOf(_sub.Id);
        var newReading = Assert.Single(_register.Snapshot().ReadingsOf(newMeter.Id));
        Assert.Equal([8300m, 8450m], oldReadings.Select(reading => reading.Kwh));
        Assert.Equal((Swap, 0m), (newReading.ReadAt, newReading.Kwh));
        var replacement = Assert.Single(_register.Replacements);
        Assert.Equal(oldReadings[1].Id, replacement.EndReadingId);
        Assert.Equal(newReading.Id, replacement.StartReadingId);
        Assert.Equal("Måleren var defekt", replacement.Reason);
    }

    [Fact]
    public void AReplacementWithoutValues_RecordsNoReadings()
    {
        var newMeter = _register.Replace(_sub, Swap, null, null);

        Assert.Single(_register.Snapshot().ReadingsOf(_sub.Id));
        Assert.Empty(_register.Snapshot().ReadingsOf(newMeter.Id));
        var replacement = Assert.Single(_register.Replacements);
        Assert.Null(replacement.EndReadingId);
        Assert.Null(replacement.StartReadingId);
    }

    // Refused replacements

    [Theory]
    [InlineData(false, nameof(MeterReplacementDetails.OldEndKwh))]
    [InlineData(true, nameof(MeterReplacementDetails.NewStartKwh))]
    public void AValueThatIsNeitherGivenNorStatedAsNotRead_IsRefused(bool newMeter, string field)
    {
        var details = Details(Swap, 8450m, 0m);
        details = newMeter ? details with { NewStartKwh = null } : details with { OldEndKwh = null };

        Assert.Equal(field, Assert.Throws<ArgumentException>(() => Plan(details)).ParamName);
        Assert.True(_sub.IsInService);
    }

    [Fact]
    public void AValueTogetherWithNotRead_IsRefused()
    {
        var details = Details(Swap, 8450m, 0m) with { OldEndNotRead = true };

        Assert.Equal(nameof(MeterReplacementDetails.OldEndKwh), Assert.Throws<ArgumentException>(() => Plan(details)).ParamName);
    }

    [Theory]
    [InlineData(-1, 0, nameof(MeterReplacementDetails.OldEndKwh))]
    [InlineData(8450, -1, nameof(MeterReplacementDetails.NewStartKwh))]
    [InlineData(8450, 0.0000001, nameof(MeterReplacementDetails.NewStartKwh))]
    public void AnImpossibleValue_IsRefusedAtItsField(double oldEnd, double newStart, string field)
    {
        var exception = Assert.Throws<ArgumentException>(() => Plan(Details(Swap, (decimal)oldEnd, (decimal)newStart)));

        Assert.Equal(field, exception.ParamName);
        Assert.True(_sub.IsInService);
    }

    [Fact]
    public void AnEndValueLowerThanAnEarlierReading_IsRefused()
    {
        var exception = Assert.Throws<MeterReadingSequenceException>(() => Plan(Details(Swap, 8299m, 0m)));

        Assert.Equal(_sub.Id, exception.MeterId);
        Assert.True(_sub.IsInService);
    }

    [Fact]
    public void ATimeInTheFutureOrNotInUtc_IsRefused()
    {
        foreach (var time in new[] { Now.AddMinutes(1), DateTime.SpecifyKind(Swap, DateTimeKind.Local), MeterReading.MinReadAt.AddDays(-1) })
        {
            var exception = Assert.Throws<ArgumentException>(() => Plan(Details(time, 8450m, 0m)));

            Assert.Equal(nameof(MeterReplacementDetails.ReplacedAt), exception.ParamName);
        }
    }

    [Theory]
    [InlineData(0)]
    [InlineData(1)]
    public void AReadingAtOrAfterTheReplacementTime_IsRefused(int hoursAfter)
    {
        _register.Read(_sub, Swap.AddHours(hoursAfter), 8400m);

        Assert.Equal(MeterRegisterProblem.ReadingsAtOrAfterReplacement, ProblemOf(() => Plan(Details(Swap, 8450m, 0m))));
    }

    [Theory]
    [InlineData("")]
    [InlineData("   ")]
    public void AReplacementWithoutAReason_IsRefused(string reason)
    {
        var exception = Assert.Throws<ArgumentException>(() => Plan(Details(Swap, 8450m, 0m) with { Reason = reason }));

        Assert.Equal(nameof(MeterReplacement.Reason), exception.ParamName);
    }

    [Fact]
    public void AMeterCanOnlyBeReplacedOnce()
    {
        _register.Replace(_sub, Swap, 8450m, 0m);

        Assert.Equal(MeterRegisterProblem.MeterNotInService, ProblemOf(() => Plan(Details(Swap.AddDays(1), 8460m, 0m))));
    }

    [Fact]
    public void ALaterReplacement_MustBeAfterTheInstallation()
    {
        var newMeter = _register.Replace(_sub, Swap, null, null);

        Assert.Equal(MeterRegisterProblem.NotAfterInstallation, ProblemOf(() => Plan(Details(Swap, null, null), newMeter)));
    }

    [Fact]
    public void TheNewMeterCannotHaveTheSerialNumberOfTheOldOne()
    {
        _sub.ChangePhysicalDetails("SN-1", null);

        Assert.Equal(MeterRegisterProblem.SameSerialNumber, ProblemOf(() => Plan(Details(Swap, 8450m, 0m, "sn-1"))));
    }

    [Fact]
    public void ASerialNumberOfAnotherMeterInService_IsRefused()
    {
        _main.ChangePhysicalDetails("SN-2", null);

        Assert.Equal(MeterRegisterProblem.SerialNumberInUse, ProblemOf(() => Plan(Details(Swap, 8450m, 0m, "SN-2"))));
    }

    [Fact]
    public void ATooLongSerialNumber_IsRefused()
    {
        var details = Details(Swap, 8450m, 0m, new string('1', Meter.MaxSerialNumberLength + 1));

        Assert.Equal(nameof(MeterReplacementDetails.NewSerialNumber), Assert.Throws<ArgumentException>(() => Plan(details)).ParamName);
    }

    // Annulment

    [Fact]
    public void AnAnnulledReplacement_PutsTheOldMeterBackAndKeepsEverythingAsHistory()
    {
        var newMeter = _register.Replace(_sub, Swap, 8450m, 0m, "SN-FEIL");

        _register.Annul("Feil lader ble valgt");

        Assert.True(_sub.IsInService);
        Assert.True(newMeter.IsAnnulled);
        Assert.False(newMeter.WasInServiceAt(Swap));
        Assert.Equal([8300m], _register.Snapshot().ReadingsOf(_sub.Id).Select(reading => reading.Kwh));
        Assert.Empty(_register.Snapshot().ReadingsOf(newMeter.Id));
        Assert.Equal(3, _register.Readings.Count);
        Assert.Equal([8450m, 0m], _register.Revisions.Select(revision => revision.Kwh));
        Assert.All(_register.Revisions, revision => Assert.Equal("Feil lader ble valgt", revision.Reason));
        var replacement = Assert.Single(_register.Replacements);
        Assert.True(replacement.IsAnnulled);
        Assert.Equal("Feil lader ble valgt", replacement.AnnulReason);
    }

    [Fact]
    public void AfterAnAnnulment_TheMeterCanBeReplacedCorrectly()
    {
        _register.Replace(_sub, Swap, 8450m, 0m, "SN-3");
        _register.Annul();

        var newMeter = _register.Replace(_sub, Swap.AddDays(1), 8460m, 2m, "SN-3");

        Assert.True(newMeter.IsInService);
    }

    [Fact]
    public void AReplacement_CannotBeAnnulledWhenTheNewMeterHasOtherReadings()
    {
        var newMeter = _register.Replace(_sub, Swap, 8450m, 0m);
        _register.Read(newMeter, Swap.AddDays(1), 3m);

        Assert.Equal(MeterRegisterProblem.NewMeterHasReadings, ProblemOf(() => _register.Annul()));
        Assert.False(_sub.IsInService);
    }

    [Fact]
    public void AReplacement_CannotBeAnnulledBeforeALaterOne()
    {
        var second = _register.Replace(_sub, Swap, null, null);
        _register.Replace(second, Swap.AddDays(1), null, null);

        var first = _register.Replacements[0];

        Assert.Equal(MeterRegisterProblem.NewMeterReplaced, MeterRegisterRules.FindAnnulmentProblem(_register.Snapshot(), first));
    }

    [Fact]
    public void AnAnnulment_NeedsAReason()
    {
        _register.Replace(_sub, Swap, 8450m, 0m);

        Assert.Throws<ArgumentException>(() => _register.Annul(" "));
        Assert.False(_sub.IsInService);
    }

    // Physical information

    [Fact]
    public void WhatIsKnownAboutAMeter_CanBeRecordedLater()
    {
        MeterRegisterRules.PlanPhysicalDetails(_register.Snapshot(), _sub.Id, "SN-4", Start.AddDays(-100), Now);

        Assert.Equal("SN-4", _sub.SerialNumber);
        Assert.Equal(Start.AddDays(-100), _sub.InstalledAt);
    }

    [Fact]
    public void AnInstallationAfterAReading_IsRefused()
    {
        var problem = ProblemOf(() => MeterRegisterRules.PlanPhysicalDetails(_register.Snapshot(), _sub.Id, null, Start.AddHours(1), Now));

        Assert.Equal(MeterRegisterProblem.ReadingsBeforeInstallation, problem);
    }

    [Fact]
    public void TheInstallationSetByAReplacement_CannotBeChanged_ButTheSerialNumberCan()
    {
        var newMeter = _register.Replace(_sub, Swap, null, null);

        var problem = ProblemOf(() => MeterRegisterRules.PlanPhysicalDetails(_register.Snapshot(), newMeter.Id, null, Swap.AddDays(-1), Now));
        MeterRegisterRules.PlanPhysicalDetails(_register.Snapshot(), newMeter.Id, "SN-5", Swap, Now);

        Assert.Equal(MeterRegisterProblem.InstallationSetByReplacement, problem);
        Assert.Equal("SN-5", newMeter.SerialNumber);
    }

    // External links

    [Fact]
    public void AReplacement_EndsTheLinkOfTheOldMeterAndContinuesItOnTheNewOne()
    {
        var link = _register.Link(_sub, AppId, Start);

        var newMeter = _register.Replace(_sub, Swap, 8450m, 0m);

        Assert.Equal(Swap, link.ValidTo);
        var continued = Assert.Single(_register.Snapshot().LinksOf(newMeter.Id));
        Assert.Equal((AppId, Swap, (DateTime?)null), (continued.ExternalId, continued.ValidFrom, continued.ValidTo));
        Assert.True(link.IsValidAt(Swap.AddTicks(-1)));
        Assert.False(link.IsValidAt(Swap));
        Assert.True(continued.IsValidAt(Swap));
    }

    [Fact]
    public void ALinkThatEndedBeforeTheReplacement_IsNotContinued()
    {
        _register.Link(_sub, AppId, Start, Swap.AddDays(-1));

        var newMeter = _register.Replace(_sub, Swap, 8450m, 0m);

        Assert.Empty(_register.Snapshot().LinksOf(newMeter.Id));
    }

    [Fact]
    public void ALinkStartingAfterTheReplacementTime_StopsTheReplacement()
    {
        _register.Link(_sub, AppId, Swap.AddHours(1));

        Assert.Equal(MeterRegisterProblem.LinkStartsAfterReplacement, ProblemOf(() => Plan(Details(Swap, 8450m, 0m))));
    }

    [Fact]
    public void AnAnnulment_GivesTheLinksTheirOldPeriodBack()
    {
        var link = _register.Link(_sub, AppId, Start);
        var newMeter = _register.Replace(_sub, Swap, 8450m, 0m);

        _register.Annul();

        Assert.Null(link.ValidTo);
        Assert.Empty(_register.Snapshot().LinksOf(newMeter.Id));
        var removed = Assert.Single(_register.ExternalIds, existing => existing.IsRemoved);
        Assert.Equal(newMeter.Id, removed.MeterId);
    }

    [Fact]
    public void AnExternalId_CannotMeanTwoMetersAtTheSameTime()
    {
        _register.Link(_sub, AppId, Start);

        Assert.Equal(MeterRegisterProblem.ExternalIdOverlap, ProblemOf(() => _register.Link(_main, AppId, Swap, source: "ladeavlesning")));
    }

    [Fact]
    public void AnExternalId_CanMeanAnotherMeterWhenTheFirstPeriodHasEnded()
    {
        _register.Link(_sub, AppId, Start, Swap);

        _register.Link(_main, AppId, Swap);

        Assert.Equal(2, _register.ExternalIds.Count);
    }

    [Fact]
    public void AMeter_HasOneLinkPerSourceAtATime()
    {
        _register.Link(_sub, AppId, Start);

        Assert.Equal(MeterRegisterProblem.MeterLinkOverlap, ProblemOf(() => _register.Link(_sub, OtherAppId, Swap)));
        _register.Link(_sub, OtherAppId, Swap, source: "Annen kilde");
    }

    [Fact]
    public void ARemovedLink_NoLongerBlocksItsPeriod_AndIsKept()
    {
        var link = _register.Link(_sub, AppId, Start);

        MeterRegisterRules.PlanLinkRemoval(_register.Snapshot(), link.Id, "Feil ID", Now);
        _register.Link(_main, AppId, Start);

        Assert.Equal("Feil ID", link.RemovalReason);
        Assert.Equal(2, _register.ExternalIds.Count);
    }

    [Fact]
    public void ALink_MustBeInsideTheServiceOfTheMeter()
    {
        var newMeter = _register.Replace(_sub, Swap, null, null);

        Assert.Equal(MeterRegisterProblem.LinkOutsideService, ProblemOf(() => _register.Link(newMeter, AppId, Swap.AddDays(-1))));
        Assert.Equal(MeterRegisterProblem.LinkOutsideService, ProblemOf(() => _register.Link(_sub, AppId, Start)));
        _register.Link(_sub, AppId, Start, Swap);
    }

    [Theory]
    [InlineData(0)]
    [InlineData(-1)]
    public void ALink_MustEndAfterItStarts(int hours)
    {
        var exception = Assert.Throws<ArgumentException>(() => _register.Link(_sub, AppId, Swap, Swap.AddHours(hours)));

        Assert.Equal(nameof(MeterExternalId.ValidTo), exception.ParamName);
    }

    [Fact]
    public void AnEmptyExternalId_IsRefused()
    {
        var exception = Assert.Throws<ArgumentException>(() => _register.Link(_sub, Guid.Empty, Start));

        Assert.Equal(nameof(MeterExternalId.ExternalId), exception.ParamName);
    }
}
