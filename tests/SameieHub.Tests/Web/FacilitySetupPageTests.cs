using Bunit;
using SameieHub.Domain;
using SameieHub.Web.Components.Pages.Charging;

namespace SameieHub.Tests.Web;

/// <summary>The facility page: counts, cabinets, stated and checked count, and registering a new statement.</summary>
public class FacilitySetupPageTests : ChargingUiTestBase
{
    private static readonly DateTime Checked = new(2026, 11, 2, 8, 0, 0, DateTimeKind.Utc);

    private IRenderedComponent<FacilitySetupPage> RenderPage()
    {
        var cut = Render<FacilitySetupPage>();
        cut.WaitForElement("[data-testid=facility-counts]");

        return cut;
    }

    [Fact]
    public async Task ShowsUnitsChargersAndMetersAsSeparateNumbers()
    {
        await SeedFacilityAsync(chargerCount: 3, statedCount: 3);
        await Service.RegisterAsync("Uten lader 99");

        var cut = RenderPage();

        Assert.Equal("4", cut.FindByTestId("unit-count").TextContent);
        Assert.Equal("3", cut.FindByTestId("charger-count").TextContent);
        Assert.Equal("3", cut.FindByTestId("registered-count").TextContent);
        Assert.Contains("3", cut.FindByTestId("stated-count").TextContent);
        Assert.Contains("stemmer", cut.FindByTestId("count-status").TextContent);
    }

    [Theory]
    [InlineData(1)]
    [InlineData(4)]
    [InlineData(12)]
    public async Task ListsTheCabinetsThatHoldMeters_WhateverTheNumber(int chargers)
    {
        await SeedFacilityAsync(chargers, chargers);

        var cut = RenderPage();

        var cabinets = cut.FindAll("[data-testid=cabinet]");
        Assert.Equal(chargers > 4 ? 2 : 1, cabinets.Count);
        Assert.Equal(chargers, cut.FindAll("[data-testid=cabinet-meter]").Count);
    }

    [Fact]
    public async Task AStatedCountAboveTheRegisteredOnes_IsReportedAsADeviation()
    {
        await SeedFacilityAsync(chargerCount: 3, statedCount: 5);

        var cut = RenderPage();

        Assert.Contains("bare 3 er registrert", cut.FindByTestId("count-status").TextContent);
    }

    [Fact]
    public async Task ACheckedCountThatDiffersFromTheRegisteredOnes_IsShownSeparately()
    {
        await SeedFacilityAsync(chargerCount: 3, statedCount: 3);
        await Charging.RegisterFacilitySetupAsync(Checked, 3, Checked, "Talt opp");
        await Charging.RegisterChargerAsync(
            (await Service.RegisterAsync("Ny bolig 7")).Id, new EvChargerDetails { ChargerNumber = "L9" }, 3);

        var cut = RenderPage();

        Assert.Contains("Ved siste opptelling", cut.FindByTestId("checked-differs").TextContent);
        Assert.Contains("kontrollert", cut.FindByTestId("stated-count").TextContent, StringComparison.OrdinalIgnoreCase);
    }

    [Fact]
    public async Task AFacilityThatIsNotSetUp_OffersNoForm()
    {
        var cut = Render<FacilitySetupPage>();
        cut.WaitForAssertion(() => Assert.Contains("ikke satt opp", cut.Markup));

        Assert.Empty(cut.FindAll("form"));
    }

    [Fact]
    public async Task AnEmptyForm_ExplainsWhatIsMissingAndStoresNothing()
    {
        await SeedFacilityAsync(chargerCount: 2, statedCount: 2);
        var cut = RenderPage();
        cut.Find("#subMeterCount").Input("");

        cut.Find("form[aria-label='Oppgi antall undermålere']").Submit();

        Assert.Contains("heltall fra 0 til", cut.Markup);
        Assert.Contains("Skriv en begrunnelse", cut.Markup);
        Assert.Contains("Ingenting er lagret", cut.Markup);
        Assert.Single(await Charging.GetFacilitySetupsAsync());
    }

    [Fact]
    public async Task ACompleteForm_StoresANewStatementAndKeepsTheOldOne()
    {
        await SeedFacilityAsync(chargerCount: 2, statedCount: 2);
        var cut = RenderPage();

        cut.Find("#subMeterCount").Input("3");
        cut.Find("#setupReason").Input("Ny lader kommer");
        cut.Find("form[aria-label='Oppgi antall undermålere']").Submit();

        cut.WaitForAssertion(() => Assert.Contains("lagret", cut.FindByTestId("saved-notice").TextContent));
        var all = await Charging.GetFacilitySetupsAsync();
        Assert.Equal([2, 3], all.Select(setup => setup.SubMeterCount));
        Assert.Equal("Ny lader kommer", all[1].Reason);
        Assert.False(all[1].IsPhysicallyVerified);
        Assert.Equal(2, cut.FindAll("[data-testid=setup-row]").Count);
    }

    [Fact]
    public async Task TickingThatTheMetersWereCounted_StoresTheCheckTime()
    {
        await SeedFacilityAsync(chargerCount: 2, statedCount: 2);
        var cut = RenderPage();

        cut.Find("#wasChecked").Change(true);
        cut.Find("#subMeterCount").Input("2");
        cut.Find("#setupReason").Input("Talt opp i begge skap");
        cut.Find("form[aria-label='Oppgi antall undermålere']").Submit();

        cut.WaitForAssertion(() => cut.FindByTestId("saved-notice"));
        Assert.NotNull((await Charging.GetFacilitySetupsAsync())[^1].PhysicallyVerifiedAt);
    }

    [Fact]
    public async Task TheReconciliation_SaysWhatIsMissingBeforeThePeriodCanBeReconciled()
    {
        await SeedFacilityAsync(chargerCount: 3, statedCount: 3);
        var start = new DateTime(2026, 10, 20, 8, 0, 0, DateTimeKind.Utc);
        var end = new DateTime(2026, 11, 10, 8, 0, 0, DateTimeKind.Utc);
        await Charging.RegisterReadingAsync(MainMeter.Id, new MeterReadingDetails { ReadAt = start, Kwh = 100m });
        await Charging.RegisterReadingAsync(MainMeter.Id, new MeterReadingDetails { ReadAt = end, Kwh = 200m });
        for (var index = 0; index < 3; index++)
        {
            var meter = await SubMeterAsync(index);
            await Charging.RegisterReadingAsync(meter.Id, new MeterReadingDetails { ReadAt = start, Kwh = 10m });
            if (index > 0)
            {
                await Charging.RegisterReadingAsync(meter.Id, new MeterReadingDetails { ReadAt = end, Kwh = 20m });
            }
        }

        var reconciliation = await Charging.ReconcileAsync(start, end);
        var cut = Render<ReconciliationView>(parameters => parameters.Add(view => view.Reconciliation, reconciliation));

        Assert.Contains("Ufullstendig", cut.Markup);
        Assert.Equal("Ikke beregnet", cut.FindByTestId("difference").TextContent);
        Assert.Contains("3", cut.FindByTestId("expected-count").TextContent);
        Assert.Contains("2", cut.FindByTestId("read-count").TextContent);
        Assert.Contains("1", cut.FindByTestId("missing-count").TextContent);
    }
}
