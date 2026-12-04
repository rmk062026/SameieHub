using Bunit;
using Microsoft.AspNetCore.Components;
using Microsoft.Extensions.DependencyInjection;
using SameieHub.Domain;
using SameieHub.Web.Components.Pages.Charging;

namespace SameieHub.Tests.Web;

/// <summary>Replacing a physical meter in the user interface, and what is shown about the old and the new meter.</summary>
public class MeterReplacementPagesTests : ChargingUiTestBase
{
    // 18 November 2026 is the date of the test clock. The replacement is 8 November at 09:00 Norwegian time.
    private const string ReplacedText = "2026-11-08T09:00";
    private static readonly DateTime Before = new(2026, 10, 19, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime Replaced = new(2026, 11, 8, 8, 0, 0, DateTimeKind.Utc);

    private async Task<Meter> SeedMeterAsync()
    {
        await SeedFacilityAsync(1);
        var meter = await SubMeterAsync(0);
        await Charging.RegisterReadingAsync(meter.Id, new MeterReadingDetails { ReadAt = Before, Kwh = 8300m });

        return meter;
    }

    private async Task<Meter> ReplaceInServiceAsync(Meter old, decimal? oldEnd = 8450m, decimal? newStart = 0m)
    {
        var replacement = await MeterRegister.ReplaceMeterAsync(old.Id, new MeterReplacementDetails
        {
            ReplacedAt = Replaced,
            Reason = "Defekt display",
            NewSerialNumber = "SN-NY",
            OldEndKwh = oldEnd,
            OldEndNotRead = oldEnd == null,
            NewStartKwh = newStart,
            NewStartNotRead = newStart == null
        });

        return (await Charging.GetMetersAsync()).Single(meter => meter.Id == replacement.NewMeterId);
    }

    private IRenderedComponent<MeterReplace> RenderForm(Meter meter)
    {
        var cut = Render<MeterReplace>(parameters => parameters.Add(page => page.MeterId, meter.Id));
        cut.WaitForElement("form");

        return cut;
    }

    private IRenderedComponent<PhysicalMeterSection> RenderSection(Meter meter)
    {
        var cut = Render<PhysicalMeterSection>(parameters => parameters.Add(section => section.MeterId, meter.Id));
        cut.WaitForElement("[data-testid=physical-meter-ready]");

        return cut;
    }

    private static void Fill(IRenderedComponent<MeterReplace> cut, string oldEnd, string newStart, string reason)
    {
        cut.Find("#replacedAt").Change(ReplacedText);
        cut.Find("#oldEnd").Input(oldEnd);
        cut.Find("#newStart").Input(newStart);
        cut.Find("#reason").Input(reason);
    }

    private static void Click<TComponent>(IRenderedComponent<TComponent> cut, string text)
        where TComponent : IComponent
    {
        cut.FindAll("button").First(button => button.TextContent.Trim() == text).Click();
    }

    [Fact]
    public async Task ACompleteForm_ReplacesTheMeterAndGoesToTheNewOne()
    {
        var old = await SeedMeterAsync();
        var cut = RenderForm(old);

        Fill(cut, "8450", "0", "Defekt display");
        cut.Find("#newSerial").Change("SN-NY");
        cut.Find("form").Submit();

        var register = await MeterRegister.GetAsync();
        var replacement = Assert.Single(register.Replacements);
        Assert.Equal(Replaced, replacement.ReplacedAt);
        Assert.Equal("SN-NY", register.MeterWithId(replacement.NewMeterId).SerialNumber);
        Assert.Equal([8300m, 8450m], register.ReadingsOf(old.Id).Select(reading => reading.Kwh));
        Assert.EndsWith($"/elbillading/maler/{replacement.NewMeterId}?status=byttet", Services.GetRequiredService<NavigationManager>().Uri);
    }

    [Fact]
    public async Task AnEmptyForm_ExplainsWhatIsMissingAndStoresNothing()
    {
        var old = await SeedMeterAsync();
        var cut = RenderForm(old);

        cut.Find("form").Submit();

        Assert.Contains("Oppgi sluttavlesningen", cut.Markup);
        Assert.Contains("Oppgi startavlesningen", cut.Markup);
        Assert.Contains("Skriv en begrunnelse", cut.Markup);
        Assert.Contains("Ingenting er lagret", cut.Markup);
        Assert.Empty((await MeterRegister.GetAsync()).Replacements);
    }

    [Fact]
    public async Task TickingNotRead_WarnsThatThePeriodWillBeIncompleteAndStoresNoValue()
    {
        var old = await SeedMeterAsync();
        var cut = RenderForm(old);

        cut.Find("#replacedAt").Change(ReplacedText);
        cut.Find("#oldNotRead").Change(true);
        cut.Find("#newNotRead").Change(true);
        Assert.Contains("ufullstendig", cut.Find("[data-testid=incomplete-warning]").TextContent);
        cut.Find("#reason").Input("Brann i skapet");
        cut.Find("form").Submit();

        var register = await MeterRegister.GetAsync();
        var replacement = Assert.Single(register.Replacements);
        Assert.Empty(register.ReadingsOf(replacement.NewMeterId));
        Assert.Single(register.ReadingsOf(old.Id));
    }

    [Fact]
    public async Task AnEndValueLowerThanTheLastReading_IsExplainedAtTheField()
    {
        var old = await SeedMeterAsync();
        var cut = RenderForm(old);

        Fill(cut, "8000", "0", "Defekt");
        cut.Find("form").Submit();

        Assert.Contains("lavere enn avlesningen", cut.Markup);
        Assert.Empty((await MeterRegister.GetAsync()).Replacements);
    }

    [Fact]
    public async Task ATimeBeforeTheLastReading_IsExplainedAndStoresNothing()
    {
        var old = await SeedMeterAsync();
        var cut = RenderForm(old);

        Fill(cut, "8450", "0", "Defekt");
        cut.Find("#replacedAt").Change("2026-10-01T09:00");
        cut.Find("form").Submit();

        Assert.Contains("avlesning på eller etter byttetidspunktet", cut.Markup);
        Assert.Empty((await MeterRegister.GetAsync()).Replacements);
    }

    [Fact]
    public async Task ADatabaseFailure_IsReportedAndNothingIsClaimedToBeStored()
    {
        var old = await SeedMeterAsync();
        var cut = RenderForm(old);
        MeterRegisterRepository.FailOnSave = true;

        Fill(cut, "8450", "0", "Defekt");
        cut.Find("form").Submit();

        Assert.Contains("Kunne ikke lagre målerbyttet. Ingenting er lagret.", cut.Markup);
    }

    [Fact]
    public async Task AReplacedMeter_CannotBeReplacedAgain()
    {
        var old = await SeedMeterAsync();
        await ReplaceInServiceAsync(old);

        var cut = Render<MeterReplace>(parameters => parameters.Add(page => page.MeterId, old.Id));

        cut.WaitForElement("[data-testid=not-in-service]");
        Assert.Empty(cut.FindAll("form"));
    }

    [Fact]
    public async Task TheChargerPage_ShowsTheMeterInServiceAndLinksToTheEarlierOne()
    {
        var old = await SeedMeterAsync();
        var newMeter = await ReplaceInServiceAsync(old);

        var cut = Render<ChargerDetail>(parameters => parameters.Add(page => page.Id, Chargers[0].Id));
        cut.WaitForElement("[data-testid=meters-at-place]");

        var section = cut.Find("[data-testid=physical-meter]").TextContent;
        Assert.Contains("I drift", section);
        Assert.Contains("SN-NY", section);
        Assert.Contains("Defekt display", section);
        Assert.NotNull(cut.Find($"[data-testid=meters-at-place] a[href='/elbillading/maler/{old.Id}']"));
        Assert.NotNull(cut.Find($"a[href='/elbillading/maler/{newMeter.Id}/bytt']"));
    }

    [Fact]
    public async Task TheOldMeterPage_ShowsThatItIsOutOfServiceAndKeepsItsReadings()
    {
        var old = await SeedMeterAsync();
        await ReplaceInServiceAsync(old);

        var cut = Render<MeterHistoryPage>(parameters => parameters.Add(page => page.MeterId, old.Id));
        cut.WaitForElement("[data-testid=reading-table]");
        cut.WaitForElement("[data-testid=physical-meter-ready]");

        Assert.Contains("tidligere måler", cut.Markup);
        Assert.Contains("Tatt ut", cut.Find("[data-testid=physical-meter]").TextContent);
        Assert.Contains("8450 kWh", cut.Find("[data-testid=reading-table]").TextContent);
        Assert.Empty(cut.FindAll($"a[href='/elbillading/maler/{old.Id}/bytt']"));
    }

    [Fact]
    public async Task AMissingValue_IsPointedOutAndCanBeRegisteredAtTheReplacementTime()
    {
        var old = await SeedMeterAsync();
        var newMeter = await ReplaceInServiceAsync(old, oldEnd: null);
        var cut = RenderSection(newMeter);

        var warning = cut.Find("[data-testid=missing-replacement-reading]");
        Assert.Contains("Sluttavlesningen på den gamle måleren", warning.TextContent);
        cut.Find("[data-testid=missing-replacement-reading] input").Input("8450");
        Click(cut, "Registrer avlesningen");

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=missing-replacement-reading]")));
        var end = (await Charging.GetReadingsAsync(old.Id))[^1];
        Assert.Equal((Replaced, 8450m), (end.ReadAt, end.Kwh));
    }

    [Fact]
    public async Task AnAnnulment_NeedsAReasonAndPutsTheOldMeterBack()
    {
        var old = await SeedMeterAsync();
        var newMeter = await ReplaceInServiceAsync(old);
        var cut = RenderSection(newMeter);

        Click(cut, "Ja, annuller målerbyttet");
        Assert.Contains("Skriv en begrunnelse", cut.Markup);
        cut.Find($"#annul-reason-{newMeter.Id}").Input("Feil lader");
        Click(cut, "Ja, annuller målerbyttet");

        cut.WaitForAssertion(() => Assert.Contains("Målerbyttet er annullert.", cut.Markup));
        Assert.Contains("Annullert", cut.Markup);
        Assert.Equal(old.Id, (await Charging.GetSubMeterAsync(Chargers[0].Id))!.Id);
    }

    [Fact]
    public async Task AnAnnulmentThatIsNoLongerPossible_IsExplainedAndNotOffered()
    {
        var old = await SeedMeterAsync();
        var newMeter = await ReplaceInServiceAsync(old);
        await Charging.RegisterReadingAsync(newMeter.Id, new MeterReadingDetails { ReadAt = Replaced.AddDays(5), Kwh = 20m });

        var cut = RenderSection(newMeter);

        Assert.Contains("registrert utenom selve byttet", cut.Find("[data-testid=annul-not-possible]").TextContent);
        Assert.Empty(cut.FindAll("[data-testid=annul-replacement]"));
    }

    [Fact]
    public async Task AStartValueFilledInAfterTheReplacement_MustBeDeletedByTheUserBeforeTheAnnulment()
    {
        var old = await SeedMeterAsync();
        var newMeter = await ReplaceInServiceAsync(old, newStart: null);
        await Charging.RegisterReadingAsync(newMeter.Id, new MeterReadingDetails { ReadAt = Replaced, Kwh = 3m });

        var cut = RenderSection(newMeter);

        Assert.Contains("registrert utenom selve byttet", cut.Find("[data-testid=annul-not-possible]").TextContent);
        Assert.Empty(cut.FindAll("[data-testid=annul-replacement]"));
        Assert.Single(await Charging.GetReadingsAsync(newMeter.Id));
    }

    [Fact]
    public async Task UnknownInformation_IsShownAsUnknownAndCanBeRecorded()
    {
        var meter = await SeedMeterAsync();
        var cut = RenderSection(meter);
        Assert.Contains("Ukjent", cut.Find("[data-testid=physical-meter]").TextContent);

        cut.Find($"#serial-{meter.Id}").Input("SN-1");
        cut.Find("form[aria-label='Opplysninger om måleren']").Submit();

        cut.WaitForAssertion(() => Assert.Contains("Opplysningene er lagret.", cut.Markup));
        var stored = (await Charging.GetMetersAsync()).Single(existing => existing.Id == meter.Id);
        Assert.Equal("SN-1", stored.SerialNumber);
        Assert.Null(stored.InstalledAt);
    }

    [Fact]
    public async Task CorrectingTheTimeOfAReplacementReading_IsExplained()
    {
        var old = await SeedMeterAsync();
        await ReplaceInServiceAsync(old);
        var cut = Render<MeterReadingsPanel>(parameters => parameters.Add(panel => panel.MeterId, old.Id));
        cut.WaitForElement("[data-testid=reading-panel-ready]");

        Click(cut, "Korriger");
        cut.Find($"#correct-time-{old.Id}").Change("2026-11-07T09:00");
        cut.Find($"#correct-reason-{old.Id}").Input("Annen dag");
        cut.Find(".correction-form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("tidspunktet kan ikke endres", cut.Find(".correction-form").TextContent));
    }

    [Fact]
    public async Task TheReadingForm_ListsTheMetersThatWereInServiceAtTheChosenTime()
    {
        var old = await SeedMeterAsync();
        var newMeter = await ReplaceInServiceAsync(old);
        var cut = Render<ReadingSetCreate>();
        cut.WaitForElement("#readAt");
        Assert.NotEmpty(cut.FindAll($"#kwh-{newMeter.Id}"));
        Assert.Empty(cut.FindAll($"#kwh-{old.Id}"));

        cut.Find($"#kwh-{newMeter.Id}").Input("125");
        cut.Find("#readAt").Change("2026-11-01T09:00");

        Assert.NotEmpty(cut.FindAll($"#kwh-{old.Id}"));
        Assert.Empty(cut.FindAll($"#kwh-{newMeter.Id}"));
        Assert.Contains("er fjernet", cut.Find("[data-testid=cleared-values]").TextContent);
    }

    [Fact]
    public async Task TheReconciliation_ShowsWhatEachPhysicalMeterMeasured()
    {
        var old = await SeedMeterAsync();
        await Charging.RegisterReadingAsync(MainMeter.Id, new MeterReadingDetails { ReadAt = Before, Kwh = 1000m });
        var newMeter = await ReplaceInServiceAsync(old);
        var end = Replaced.AddDays(5);
        await Charging.RegisterReadingAsync(newMeter.Id, new MeterReadingDetails { ReadAt = end, Kwh = 125m });
        await Charging.RegisterReadingAsync(MainMeter.Id, new MeterReadingDetails { ReadAt = end, Kwh = 1300m });

        var cut = Render<ReconciliationPage>();
        cut.WaitForElement("[data-testid=meter-segment]");

        var segments = cut.FindAll("[data-testid=meter-segment]").Select(segment => segment.TextContent).ToList();
        Assert.Equal(2, segments.Count);
        Assert.Contains("150 kWh", segments[0]);
        Assert.Contains("125 kWh", segments[1]);
        Assert.Contains("275 kWh", cut.Markup);
    }
}
