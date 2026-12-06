using Bunit;
using Microsoft.Extensions.DependencyInjection;
using SameieHub.Domain;
using SameieHub.Web.Components.Pages.Charging;

namespace SameieHub.Tests.Web;

/// <summary>The pages for reading rounds: the list, the detail page and what they show for empty, partial, completed and cancelled rounds.</summary>
public class ReadingRoundPagesTests : ChargingUiTestBase
{
    private DateTime At(int daysAgo) => Clock.GetUtcNow().UtcDateTime.Date.AddDays(-daysAgo).AddHours(8);

    private async Task<ReadingRound> OpenRoundAsync(int daysAgo = 3) => await Rounds.CreateRoundAsync(At(daysAgo), null);

    private async Task<IEnumerable<Meter>> AllMetersAsync()
    {
        var meters = new List<Meter> { MainMeter };
        for (var index = 0; index < Chargers.Count; index++)
        {
            meters.Add(await SubMeterAsync(index));
        }

        return meters;
    }

    private async Task ReadEverythingAsync(ReadingRound round, decimal kwh = 100m)
    {
        foreach (var meter in await AllMetersAsync())
        {
            await Rounds.RegisterReadingAsync(round.Id, meter.Id, kwh, null);
        }
    }

    private async Task<ReadingRoundOverview> ReviewAsync(ReadingRound round) => (await Rounds.GetRoundAsync(round.PublicId))!;

    private async Task CompleteAsync(ReadingRound round)
    {
        await ReadEverythingAsync(round);
        await Rounds.MarkCheckedAsync(round.Id, (await ReviewAsync(round)).Round.Revision);
        await Rounds.CompleteAsync(round.Id, (await ReviewAsync(round)).Round.Revision);
    }

    private IRenderedComponent<ReadingRoundPage> RenderRound(ReadingRound round)
    {
        var cut = Render<ReadingRoundPage>(parameters => parameters.Add(page => page.PublicId, round.PublicId));
        cut.WaitForElement("[data-testid=round-summary]");

        return cut;
    }

    private IRenderedComponent<ReadingRoundsPage> RenderList()
    {
        var cut = Render<ReadingRoundsPage>();
        cut.WaitForAssertion(() => Assert.DoesNotContain("Laster rundene", cut.Markup));

        return cut;
    }

    private static void Register(IRenderedComponent<ReadingRoundPage> cut, Meter meter, string text)
    {
        cut.Find($"#kwh-{meter.Id}").Change(text);
        cut.Find($"form[aria-label='Registrer avlesning for {ReadingRoundText.MeterLabel(meter)}']").Submit();
    }

    private static string TextOf(IRenderedComponent<ReadingRoundPage> cut, string testId) => cut.FindByTestId(testId).TextContent.Trim();

    // The list

    [Fact]
    public async Task TheListWithoutRounds_SaysSoAndOffersANewRound()
    {
        await SeedFacilityAsync(2, 2);

        var cut = RenderList();

        Assert.Contains("ingen avlesningsrunder", cut.FindByTestId("no-rounds").TextContent);
        Assert.NotNull(cut.Find("form[aria-label='Ny avlesningsrunde']"));
        var tabs = cut.FindAll("nav[aria-label=Elbillading] a").Select(tab => tab.TextContent.Trim()).ToList();
        Assert.Equal(["Oversikt", "Ny avlesning", "Runder", "Avstemming", "Anlegg"], tabs);
    }

    [Fact]
    public void TheListWithoutAFacility_OffersNoRound()
    {
        var cut = Render<ReadingRoundsPage>();

        cut.WaitForAssertion(() => Assert.Contains("ikke satt opp", cut.Markup));
        Assert.Empty(cut.FindAll("form"));
    }

    [Fact]
    public async Task ANewRound_IsCreatedFromTheFormAndOpened()
    {
        await SeedFacilityAsync(2, 2);
        var cut = RenderList();

        cut.Find("#roundReadAt").Change("2026-11-15T09:30");
        cut.Find("form[aria-label='Ny avlesningsrunde']").Submit();

        var round = Assert.Single(await Rounds.GetRoundsAsync());
        Assert.Equal(new DateTime(2026, 11, 15, 8, 30, 0, DateTimeKind.Utc), round.Round.ReadAt);
        Assert.EndsWith(round.Round.PublicId.ToString(), Services.GetRequiredService<Microsoft.AspNetCore.Components.NavigationManager>().Uri);
    }

    [Fact]
    public async Task TheListShowsEveryRoundWithItsCounts_AndOffersNoSecondDraft()
    {
        await SeedFacilityAsync(4, 4);
        var completed = await OpenRoundAsync(10);
        await CompleteAsync(completed);
        var draft = await OpenRoundAsync(3);
        await Rounds.RegisterReadingAsync(draft.Id, MainMeter.Id, 500m, null);

        var cut = RenderList();

        var rows = cut.FindAll("[data-testid=round-row]");
        Assert.Equal(2, rows.Count);
        Assert.Contains("Utkast", rows[0].TextContent);
        Assert.Equal(["5", "1", "4"], rows[0].QuerySelectorAll("td").Skip(2).Take(3).Select(cell => cell.TextContent.Trim()));
        Assert.Contains("Fullført", rows[1].TextContent);
        Assert.Contains("Fortsett", rows[0].TextContent);
        Assert.Contains("Åpne", rows[1].TextContent);
        Assert.Contains("1 av 5", cut.FindByTestId("open-round").TextContent);
        Assert.Empty(cut.FindAll("form[aria-label='Ny avlesningsrunde']"));
    }

    [Fact]
    public async Task AnOpenRound_BlocksTheFormWithAnExplanation_WhenAnotherTabOpenedIt()
    {
        await SeedFacilityAsync(2, 2);
        var cut = RenderList();
        await OpenRoundAsync(5);

        cut.Find("#roundReadAt").Change("2026-11-15T09:30");
        cut.Find("form[aria-label='Ny avlesningsrunde']").Submit();

        cut.WaitForAssertion(() => Assert.Contains("fortsatt et utkast", cut.Markup));
        Assert.Single(await Rounds.GetRoundsAsync());
    }

    [Fact]
    public async Task ATimeInTheFuture_IsRefusedWithAMessage()
    {
        await SeedFacilityAsync(2, 2);
        var cut = RenderList();

        cut.Find("#roundReadAt").Change("2026-12-24T09:30");
        cut.Find("form[aria-label='Ny avlesningsrunde']").Submit();

        Assert.Contains("fremtiden", cut.Markup);
        Assert.Empty(await Rounds.GetRoundsAsync());
    }

    // The round: empty, partial, zero and missing

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(8)]
    public async Task AnEmptyRound_ShowsExpectedReadAndMissingForAnyNumberOfMeters(int chargers)
    {
        await SeedFacilityAsync(chargers, chargers);
        var round = await OpenRoundAsync();

        var cut = RenderRound(round);

        Assert.Equal("Utkast", TextOf(cut, "round-status"));
        Assert.Equal(((chargers + 1).ToString(), "0", (chargers + 1).ToString()), (TextOf(cut, "expected-count"), TextOf(cut, "read-count"), TextOf(cut, "missing-count")));
        var lines = cut.FindAll("[data-testid=round-line]");
        Assert.Equal(chargers + 1, lines.Count);
        Assert.All(lines, line => Assert.Contains("Mangler", line.TextContent));
        Assert.True(cut.FindByTestId("complete").HasAttribute("disabled"));
        Assert.Contains(cut.FindAll("[data-testid=blocker]"), blocker => blocker.TextContent.Contains("aldri som 0 kWh"));
    }

    [Fact]
    public async Task ZeroKwh_IsShownAsAReading_NeverAsMissing()
    {
        await SeedFacilityAsync(2, 2);
        var round = await OpenRoundAsync();
        var first = await SubMeterAsync(0);
        var cut = RenderRound(round);

        Register(cut, first, "0");

        cut.WaitForAssertion(() => Assert.Equal("1", TextOf(cut, "read-count")));
        var line = cut.Find($"[data-meter-id='{first.Id}']");
        Assert.Contains("Avlest", line.TextContent);
        Assert.Contains("0 kWh", line.QuerySelector("[data-testid=line-value]")!.TextContent);
        var other = cut.Find($"[data-meter-id='{(await SubMeterAsync(1)).Id}']");
        Assert.Contains("Mangler", other.QuerySelector("[data-testid=line-value]")!.TextContent);
        Assert.DoesNotContain("0 kWh", other.TextContent);
        Assert.Equal("2", TextOf(cut, "missing-count"));
    }

    [Fact]
    public async Task AnEmptyField_IsNotStoredAsZero()
    {
        await SeedFacilityAsync(2, 2);
        var round = await OpenRoundAsync();
        var first = await SubMeterAsync(0);
        var cut = RenderRound(round);

        Register(cut, first, "");

        Assert.Contains("Skriv 0 hvis måleren viser 0", cut.FindByTestId("line-error").TextContent);
        Assert.Empty(await Charging.GetReadingsAsync(first.Id));
    }

    [Theory]
    [InlineData("abc", "som et tall")]
    [InlineData("-5", "negativ")]
    [InlineData("1,1234567", "desimaler")]
    public async Task AnInvalidValue_IsExplainedAndNothingIsStored(string text, string expected)
    {
        await SeedFacilityAsync(2, 2);
        var round = await OpenRoundAsync();
        var first = await SubMeterAsync(0);
        var cut = RenderRound(round);

        Register(cut, first, text);

        Assert.Contains(expected, cut.FindByTestId("line-error").TextContent);
        Assert.Empty(await Charging.GetReadingsAsync(first.Id));
    }

    [Fact]
    public async Task AValueLowerThanAnEarlierReading_IsRefusedAtTheMeter()
    {
        await SeedFacilityAsync(2, 2);
        var first = await SubMeterAsync(0);
        await Charging.RegisterReadingAsync(first.Id, new MeterReadingDetails { ReadAt = At(20), Kwh = 100m });
        var round = await OpenRoundAsync();
        var cut = RenderRound(round);

        Register(cut, first, "90");

        Assert.Contains("kan ikke gå ned", cut.FindByTestId("line-error").TextContent);
        Assert.Single(await Charging.GetReadingsAsync(first.Id));
    }

    [Fact]
    public async Task APartlyFilledRound_CanBeOpenedAgainAndContinued()
    {
        await SeedFacilityAsync(3, 3);
        var round = await OpenRoundAsync();
        await Rounds.RegisterReadingAsync(round.Id, MainMeter.Id, 1000m, null);

        var cut = RenderRound(round);

        Assert.Equal(("4", "1", "3"), (TextOf(cut, "expected-count"), TextOf(cut, "read-count"), TextOf(cut, "missing-count")));
        Register(cut, await SubMeterAsync(0), "12,5");
        cut.WaitForAssertion(() => Assert.Equal("2", TextOf(cut, "read-count")));
        Assert.Contains("12,5 kWh", cut.FindAll("[data-testid=round-line]")[1].TextContent);
    }

    // Checking and completing

    [Fact]
    public async Task ARoundIsCheckedAndThenCompleted()
    {
        await SeedFacilityAsync(2, 2);
        var round = await OpenRoundAsync();
        await ReadEverythingAsync(round);
        var cut = RenderRound(round);
        Assert.True(cut.FindByTestId("complete").HasAttribute("disabled"));
        Assert.Contains("ikke kontrollert", cut.FindByTestId("blocker").TextContent);

        cut.FindByTestId("mark-checked").Click();
        cut.WaitForAssertion(() => Assert.False(cut.FindByTestId("complete").HasAttribute("disabled")));
        Assert.Contains("Alle målere er avlest og kontrollert", cut.FindByTestId("can-complete").TextContent);
        cut.FindByTestId("complete").Click();

        cut.WaitForAssertion(() => Assert.Equal("Fullført", TextOf(cut, "round-status")));
        Assert.Empty(cut.FindAll("form[aria-label^='Registrer avlesning']"));
        Assert.Empty(cut.FindAll("[data-testid=complete]"));
        Assert.Equal(ReadingRoundStatus.Completed, (await ReviewAsync(round)).Round.Status);
    }

    [Fact]
    public async Task AStatedCountThatDoesNotMatch_StopsTheCompletionAndSaysWhy()
    {
        await SeedFacilityAsync(3, 5);
        var round = await OpenRoundAsync();
        await ReadEverythingAsync(round);
        await Rounds.MarkCheckedAsync(round.Id, (await ReviewAsync(round)).Round.Revision);

        var cut = RenderRound(round);

        Assert.True(cut.FindByTestId("complete").HasAttribute("disabled"));
        Assert.Contains("oppgitt antall", cut.FindByTestId("blocker").TextContent);
        Assert.Contains("Stemmer ikke", cut.FindByTestId("setup-check").TextContent);
    }

    [Fact]
    public async Task ADecisionOnAPageThatIsOutOfDate_IsRefusedAndThePageIsReloaded()
    {
        await SeedFacilityAsync(2, 2);
        var round = await OpenRoundAsync();
        await ReadEverythingAsync(round);
        await Rounds.MarkCheckedAsync(round.Id, (await ReviewAsync(round)).Round.Revision);
        var cut = RenderRound(round);

        // Another tab checks the round again, which moves its number on.
        await Rounds.MarkCheckedAsync(round.Id, (await ReviewAsync(round)).Round.Revision);
        cut.FindByTestId("complete").Click();

        cut.WaitForAssertion(() => Assert.Contains("endret i en annen fane", cut.FindByTestId("round-error").TextContent));
        Assert.Equal(ReadingRoundStatus.Draft, (await ReviewAsync(round)).Round.Status);
        Assert.Equal("Utkast", TextOf(cut, "round-status"));
    }

    [Fact]
    public async Task ARegistrationInASecondTabForAMeterThatIsAlreadyRead_IsNotStoredTwice()
    {
        await SeedFacilityAsync(2, 2);
        var round = await OpenRoundAsync();
        var first = await SubMeterAsync(0);
        var cut = RenderRound(round);
        await Rounds.RegisterReadingAsync(round.Id, first.Id, 10m, null);

        Register(cut, first, "11");

        cut.WaitForAssertion(() => Assert.Contains("allerede en avlesning", cut.FindByTestId("round-error").TextContent));
        Assert.Equal(10m, Assert.Single(await Charging.GetReadingsAsync(first.Id)).Kwh);
    }

    // Cancelling

    [Fact]
    public async Task CancellingNeedsAReason_AndKeepsTheReadingsInTheirHistory()
    {
        await SeedFacilityAsync(2, 2);
        var round = await OpenRoundAsync();
        await Rounds.RegisterReadingAsync(round.Id, MainMeter.Id, 1000m, null);
        var cut = RenderRound(round);

        cut.FindByTestId("start-cancel").Click();
        cut.Find("form[aria-label='Avbryt runden']").Submit();
        Assert.Contains("Skriv en begrunnelse", cut.FindByTestId("cancel-error").TextContent);
        Assert.Equal(ReadingRoundStatus.Draft, (await ReviewAsync(round)).Round.Status);

        cut.Find("#cancelReason").Input("Feil dato");
        cut.Find("form[aria-label='Avbryt runden']").Submit();

        cut.WaitForAssertion(() => Assert.Equal("Avbrutt", TextOf(cut, "round-status")));
        Assert.Contains("Feil dato", cut.Markup);
        Assert.Empty(await Charging.GetAllReadingsAsync());
        Assert.Single(await Charging.GetReadingHistoryAsync(MainMeter.Id));
        Assert.Empty(cut.FindAll("[data-testid=start-cancel]"));
    }

    [Fact]
    public async Task CancellingARoundWithALinkedReading_KeepsThatReadingAndSaysSo()
    {
        await SeedFacilityAsync(2, 2);
        var round = await OpenRoundAsync();
        var first = await SubMeterAsync(0);
        var outside = await Charging.RegisterReadingAsync(first.Id, new MeterReadingDetails { ReadAt = round.ReadAt, Kwh = 40m });
        await Rounds.LinkReadingAsync(round.Id, outside.Id);
        var cut = RenderRound(round);
        Assert.Contains("Knyttet til runden i etterkant", cut.FindByTestId("line-linked-later").TextContent);

        cut.FindByTestId("start-cancel").Click();
        Assert.Contains("blir ikke endret", cut.Markup);
        cut.Find("#cancelReason").Input("Feil runde");
        cut.Find("form[aria-label='Avbryt runden']").Submit();

        cut.WaitForAssertion(() => Assert.Equal("Avbrutt", TextOf(cut, "round-status")));
        Assert.Contains("Beholdt som egen avlesning", cut.Find($"[data-meter-id='{first.Id}']").TextContent);
        Assert.Equal(outside.Id, Assert.Single(await Charging.GetAllReadingsAsync()).Id);
        Assert.Empty(await Charging.GetReadingHistoryAsync(first.Id));
    }

    // After completion

    [Fact]
    public async Task ACorrectionAfterCompletion_ShowsOnTheLineAndTheRoundStaysCompleted()
    {
        await SeedFacilityAsync(2, 2);
        var round = await OpenRoundAsync();
        await CompleteAsync(round);
        var line = (await ReviewAsync(round)).Lines[1];
        Clock.Advance(TimeSpan.FromHours(2));

        await Charging.CorrectReadingAsync(line.Reading!.Id, new MeterReadingDetails { ReadAt = line.Reading.ReadAt, Kwh = 101m }, "Lest feil");
        var cut = RenderRound(round);

        Assert.Equal("Fullført", TextOf(cut, "round-status"));
        Assert.Contains("1 endring", cut.FindByTestId("changes-afterwards").TextContent);
        var row = cut.Find($"[data-meter-id='{line.Meter.Id}']");
        Assert.Contains("101 kWh", row.TextContent);
        Assert.Contains("Rettet 1 gang", row.TextContent);
        Assert.Contains("Rett med begrunnelse", row.TextContent);
    }

    [Fact]
    public async Task ADeletionAfterCompletion_ShowsTheMeterAsDeletedAndNeverAsZero()
    {
        await SeedFacilityAsync(2, 2);
        var round = await OpenRoundAsync();
        await CompleteAsync(round);
        var line = (await ReviewAsync(round)).Lines[2];
        Clock.Advance(TimeSpan.FromHours(2));
        await Charging.DeleteReadingAsync(line.Reading!.Id, "Lest på feil måler");

        var cut = RenderRound(round);

        var row = cut.Find($"[data-meter-id='{line.Meter.Id}']");
        Assert.Contains("Slettet etter at runden var avsluttet", row.TextContent);
        Assert.Equal("1", TextOf(cut, "missing-count"));
    }

    [Fact]
    public async Task AReplacedMeter_IsShownByItsPhysicalMeter()
    {
        await SeedFacilityAsync(2, 2);
        var old = await SubMeterAsync(0);
        await Charging.RegisterReadingAsync(old.Id, new MeterReadingDetails { ReadAt = At(30), Kwh = 8000m });
        var replacement = await MeterRegister.ReplaceMeterAsync(old.Id, InMemoryReplacement(At(10)));
        var round = await OpenRoundAsync();

        var cut = RenderRound(round);

        var ids = cut.FindAll("[data-testid=round-line]").Select(line => line.GetAttribute("data-meter-id")).ToList();
        Assert.Equal(3, ids.Count);
        Assert.DoesNotContain(old.Id.ToString(), ids);
        Assert.Contains(replacement.NewMeterId.ToString(), ids);
    }

    [Fact]
    public async Task AReadingThatWasRegisteredOutsideTheRound_IsOfferedAndLinkedOnRequest()
    {
        await SeedFacilityAsync(2, 2);
        var round = await OpenRoundAsync();
        var first = await SubMeterAsync(0);
        var outside = await Charging.RegisterReadingAsync(first.Id, new MeterReadingDetails { ReadAt = round.ReadAt, Kwh = 40m });
        var cut = RenderRound(round);

        Assert.Contains("40 kWh", cut.FindByTestId("linkable-reading").TextContent);
        cut.Find("[data-testid=linkable-reading] button").Click();

        cut.WaitForAssertion(() => Assert.Empty(cut.FindAll("[data-testid=linkable]")));
        Assert.Contains("40 kWh", cut.Find($"[data-meter-id='{first.Id}']").TextContent);
        Assert.Equal(outside.Id, (await ReviewAsync(round)).Lines.Single(line => line.Meter.Id == first.Id).Reading!.Id);
    }

    [Fact]
    public async Task ARoundThatDoesNotExist_SaysSo()
    {
        await SeedFacilityAsync(2, 2);

        var cut = Render<ReadingRoundPage>(parameters => parameters.Add(page => page.PublicId, Guid.NewGuid()));

        cut.WaitForAssertion(() => Assert.Contains("Fant ikke runden", cut.Markup));
    }

    private static MeterReplacementDetails InMemoryReplacement(DateTime replacedAt)
    {
        return new MeterReplacementDetails { ReplacedAt = replacedAt, Reason = "Måleren var defekt", OldEndKwh = 8100m, NewStartKwh = 0m };
    }
}
