using Bunit;
using SameieHub.Domain;
using SameieHub.Web.Components.Pages.Charging;

namespace SameieHub.Tests.Web;

/// <summary>Correcting, deleting and restoring readings in the user interface, and the history that is shown.</summary>
public class ReadingHistoryPagesTests : ChargingUiTestBase
{
    // A read time with seconds and a fraction, like a reading that was imported.
    private static readonly DateTime ReadAt = new DateTime(2026, 11, 1, 7, 15, 41, DateTimeKind.Utc).AddMilliseconds(250);

    private async Task<MeterReading> SeedReadingAsync(decimal kwh = 10m)
    {
        await SeedFacilityAsync(1);

        return await Charging.RegisterReadingAsync(MainMeter.Id, new MeterReadingDetails { ReadAt = ReadAt, Kwh = kwh });
    }

    private IRenderedComponent<MeterReadingsPanel> RenderPanel()
    {
        var cut = Render<MeterReadingsPanel>(parameters => parameters.Add(panel => panel.MeterId, MainMeter.Id));
        cut.WaitForElement("[data-testid=reading-panel-ready]");

        return cut;
    }

    private static void Click(IRenderedComponent<MeterReadingsPanel> cut, string text)
    {
        cut.FindAll("button").First(button => button.TextContent.Trim() == text).Click();
    }

    private async Task<MeterReading> ActiveReadingAsync() => (await Charging.GetReadingsAsync(MainMeter.Id)).Single();

    [Theory]
    [InlineData("1,000001", "1.000001")]
    [InlineData("1,123456000", "1.123456")]
    [InlineData(" 9 999 999,999999 ", "9999999.999999")]
    public void Input_AcceptsUpToSixDecimals(string text, string expected)
    {
        Assert.Null(ChargingInput.TryParseKwh(text, out var kwh));
        Assert.Equal(decimal.Parse(expected, System.Globalization.CultureInfo.InvariantCulture), kwh);
    }

    [Theory]
    [InlineData("1,1234567")]
    [InlineData("1,00000000000000000000000000000001")]
    [InlineData("100,12345600000000000000000000000001")]
    public void Input_WithMoreThanSixDecimals_IsRefusedNeverRounded(string text)
    {
        var error = ChargingInput.TryParseKwh(text, out var kwh);

        Assert.Contains("6 desimaler", error);
        Assert.Null(kwh);
    }

    [Theory]
    [InlineData("1234.000001", "1234,000001")]
    [InlineData("9999999.999999", "9999999,999999")]
    [InlineData("12.500000", "12,5")]
    public void Numbers_AreShownWithEveryDecimalTheyHave(string value, string expected)
    {
        Assert.Equal(expected, ChargingText.Number(decimal.Parse(value, System.Globalization.CultureInfo.InvariantCulture)));
    }

    [Fact]
    public void CorrectedTime_LeftUnchanged_KeepsTheSecondsOfTheOriginal()
    {
        var error = ChargingInput.TryConvertCorrectedTime(ChargingInput.ToInputValue(ReadAt), null, ReadAt, out var utc);

        Assert.Null(error);
        Assert.Equal(ReadAt, utc);
    }

    [Fact]
    public void CorrectedTime_Changed_IsTheNewTime()
    {
        var error = ChargingInput.TryConvertCorrectedTime("2026-11-01T08:16", null, ReadAt, out var utc);

        Assert.Null(error);
        Assert.Equal(new DateTime(2026, 11, 1, 7, 16, 0, DateTimeKind.Utc), utc);
    }

    [Theory]
    [InlineData(true, 0)]
    [InlineData(false, 1)]
    public void CorrectedTime_InTheRepeatedHour_KeepsTheSecondsOnlyForTheSameOccurrence(bool summerTime, int utcHour)
    {
        // 02:30 happens twice on 25 October 2026: first 00:30 UTC, then 01:30 UTC.
        var original = new DateTime(2026, 10, 25, utcHour, 30, 12, DateTimeKind.Utc);

        ChargingInput.TryConvertCorrectedTime("2026-10-25T02:30", summerTime, original, out var same);
        ChargingInput.TryConvertCorrectedTime("2026-10-25T02:30", !summerTime, original, out var other);

        Assert.Equal(original, same);
        Assert.Equal(0, other.Second);
        Assert.NotEqual(original.Hour, other.Hour);
    }

    [Fact]
    public async Task Correcting_OnlyTheValue_KeepsTheReadTimeToTheFraction()
    {
        await SeedReadingAsync();
        var cut = RenderPanel();

        Click(cut, "Korriger");
        cut.Find($"#correct-kwh-{MainMeter.Id}").Input("10,000001");
        cut.Find($"#correct-reason-{MainMeter.Id}").Input("Lest feil siffer");
        cut.Find(".correction-form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("Avlesningen er korrigert", cut.Markup));
        var reading = await ActiveReadingAsync();
        Assert.Equal(ReadAt, reading.ReadAt);
        Assert.Equal(10.000001m, reading.Kwh);
    }

    [Fact]
    public async Task Correcting_OnlyTheNote_KeepsEveryDecimalOfTheValue()
    {
        await SeedReadingAsync(1234.567891m);
        var cut = RenderPanel();

        Click(cut, "Korriger");
        Assert.Equal("1234,567891", cut.Find($"#correct-kwh-{MainMeter.Id}").GetAttribute("value"));
        cut.Find($"#correct-notes-{MainMeter.Id}").Change("Avlest av styret");
        cut.Find($"#correct-reason-{MainMeter.Id}").Input("La til merknad");
        cut.Find(".correction-form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("Avlesningen er korrigert", cut.Markup));
        Assert.Equal(1234.567891m, (await ActiveReadingAsync()).Kwh);
    }

    [Fact]
    public async Task Correcting_WithoutChangingAnything_SaysSoAndAddsNoHistory()
    {
        await SeedReadingAsync();
        var cut = RenderPanel();

        Click(cut, "Korriger");
        cut.Find($"#correct-reason-{MainMeter.Id}").Input("Kontrollert");
        cut.Find(".correction-form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("Ingenting var endret", cut.Markup));
        Assert.Empty(await Charging.GetReadingHistoryAsync(MainMeter.Id));
    }

    [Fact]
    public async Task Correcting_WithoutAReason_ShowsMessageAndChangesNothing()
    {
        await SeedReadingAsync();
        var cut = RenderPanel();

        Click(cut, "Korriger");
        cut.Find($"#correct-kwh-{MainMeter.Id}").Input("12");
        cut.Find(".correction-form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("Skriv en begrunnelse", cut.Find(".correction-form").TextContent));
        Assert.Equal(10m, (await ActiveReadingAsync()).Kwh);
    }

    [Fact]
    public async Task Correcting_WithSevenDecimals_KeepsWhatWasTypedAndTheStoredValue()
    {
        await SeedReadingAsync();
        var cut = RenderPanel();

        Click(cut, "Korriger");
        cut.Find($"#correct-kwh-{MainMeter.Id}").Input("10,1234567");
        cut.Find($"#correct-reason-{MainMeter.Id}").Input("Mer presis");
        cut.Find(".correction-form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("6 desimaler", cut.Find(".correction-form").TextContent));
        Assert.Equal("10,1234567", cut.Find($"#correct-kwh-{MainMeter.Id}").GetAttribute("value"));
        Assert.Equal(10m, (await ActiveReadingAsync()).Kwh);
    }

    [Fact]
    public async Task Deleting_WithoutAReason_ShowsMessageAndKeepsTheReading()
    {
        await SeedReadingAsync();
        var cut = RenderPanel();

        Click(cut, "Slett");
        Click(cut, "Ja, slett avlesningen");

        cut.WaitForAssertion(() => Assert.Contains("Skriv en begrunnelse", cut.Find("[role=alertdialog]").TextContent));
        Assert.Single(await Charging.GetReadingsAsync(MainMeter.Id));
    }

    [Fact]
    public async Task ADeletedReading_IsShownInTheHistoryWithItsReasonAndCanBeRestored()
    {
        await SeedReadingAsync();
        var cut = RenderPanel();

        Click(cut, "Slett");
        cut.Find($"#delete-reason-{MainMeter.Id}").Input("Registrert på feil måler");
        Click(cut, "Ja, slett avlesningen");

        cut.WaitForAssertion(() =>
        {
            var history = cut.Find("[data-testid=reading-history]").TextContent;
            Assert.Contains("Slettet", history);
            Assert.Contains("Registrert på feil måler", history);
            Assert.Contains("10 kWh", history);
        });
        Assert.Empty(await Charging.GetReadingsAsync(MainMeter.Id));

        Click(cut, "Gjenopprett");
        cut.Find($"#restore-reason-{MainMeter.Id}").Input("Den var riktig");
        Click(cut, "Ja, gjenopprett avlesningen");

        cut.WaitForAssertion(() => Assert.Contains("Avlesningen er gjenopprettet", cut.Markup));
        Assert.Equal(ReadAt, (await ActiveReadingAsync()).ReadAt);
        Assert.Contains("Den var riktig", cut.Find("[data-testid=reading-history]").TextContent);
    }

    [Fact]
    public async Task Restoring_WhenTheTimeIsTaken_ExplainsWhyAndRestoresNothing()
    {
        var reading = await SeedReadingAsync();
        await Charging.DeleteReadingAsync(reading.Id, "Feil verdi");
        await Charging.RegisterReadingAsync(MainMeter.Id, new MeterReadingDetails { ReadAt = ReadAt, Kwh = 9 });
        var cut = RenderPanel();

        Click(cut, "Gjenopprett");
        cut.Find($"#restore-reason-{MainMeter.Id}").Input("Angre");
        Click(cut, "Ja, gjenopprett avlesningen");

        cut.WaitForAssertion(() => Assert.Contains("samme tidspunkt", cut.Find("[data-testid=restore-dialog]").TextContent));
        Assert.Equal(9m, (await ActiveReadingAsync()).Kwh);
    }

    [Fact]
    public async Task ACorrection_IsShownInTheHistoryWithTheValueFromBefore()
    {
        var reading = await SeedReadingAsync(10.000001m);
        await Charging.CorrectReadingAsync(reading.Id, new MeterReadingDetails { ReadAt = ReadAt, Kwh = 12m }, "Byttet om siffer");

        var cut = RenderPanel();

        var history = cut.Find("[data-testid=reading-history]").TextContent;
        Assert.Contains("Korrigert", history);
        Assert.Contains("10,000001 kWh", history);
        Assert.Contains("Byttet om siffer", history);
    }

    // The same reading open in two tabs: what the user has not seen is never overwritten or deleted.

    private Task CorrectInAnotherTabAsync(int readingId, decimal kwh)
    {
        return Charging.CorrectReadingAsync(readingId, new MeterReadingDetails { ReadAt = ReadAt, Kwh = kwh }, "Fra en annen fane");
    }

    [Fact]
    public async Task SavingAForm_AfterTheReadingWasCorrectedElsewhere_OverwritesNothing()
    {
        var reading = await SeedReadingAsync();
        var cut = RenderPanel();
        Click(cut, "Korriger");
        await CorrectInAnotherTabAsync(reading.Id, 15m);

        cut.Find($"#correct-kwh-{MainMeter.Id}").Input("12");
        cut.Find($"#correct-reason-{MainMeter.Id}").Input("Fra den gamle fanen");
        cut.Find(".correction-form").Submit();

        cut.WaitForAssertion(() => Assert.Contains("endret i mellomtiden", cut.Markup));
        Assert.Equal(15m, (await ActiveReadingAsync()).Kwh);
        Assert.Single((await Charging.GetReadingHistoryAsync(MainMeter.Id)).Single().Revisions);
    }

    [Fact]
    public async Task ConfirmingADeletion_AfterTheReadingWasCorrectedElsewhere_DeletesNothing()
    {
        var reading = await SeedReadingAsync();
        var cut = RenderPanel();
        Click(cut, "Slett");
        await CorrectInAnotherTabAsync(reading.Id, 15m);

        cut.Find($"#delete-reason-{MainMeter.Id}").Input("Fra den gamle fanen");
        Click(cut, "Ja, slett avlesningen");

        cut.WaitForAssertion(() => Assert.Contains("endret i mellomtiden", cut.Markup));
        Assert.Equal(15m, (await ActiveReadingAsync()).Kwh);
    }

    [Fact]
    public async Task ConfirmingARestore_AfterTheReadingWasChangedElsewhere_RestoresNothing()
    {
        var reading = await SeedReadingAsync();
        await Charging.DeleteReadingAsync(reading.Id, "Feil verdi");
        var cut = RenderPanel();
        Click(cut, "Gjenopprett");
        await Charging.RestoreReadingAsync(reading.Id, "Fra en annen fane");
        await CorrectInAnotherTabAsync(reading.Id, 15m);
        await Charging.DeleteReadingAsync(reading.Id, "Fra en annen fane");

        cut.Find($"#restore-reason-{MainMeter.Id}").Input("Fra den gamle fanen");
        Click(cut, "Ja, gjenopprett avlesningen");

        cut.WaitForAssertion(() => Assert.Contains("endret i mellomtiden", cut.Find("[data-testid=restore-dialog]").TextContent));
        Assert.Empty(await Charging.GetReadingsAsync(MainMeter.Id));
    }

    [Fact]
    public async Task AMeterWithoutChanges_ShowsNoHistory()
    {
        await SeedReadingAsync();

        var cut = RenderPanel();

        Assert.Empty(cut.FindAll("[data-testid=reading-history]"));
    }
}
