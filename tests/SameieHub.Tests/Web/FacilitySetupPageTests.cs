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
        var cut = Render<ReconciliationView>(parameters => parameters.Add(view => view.Reconciliation, reconciliation).Add(view => view.ShowDetails, true));

        Assert.Contains("Ufullstendig", cut.Markup);
        Assert.Equal("Ikke beregnet", cut.FindByTestId("difference").TextContent);
        Assert.Contains("3", cut.FindByTestId("expected-count").TextContent);
        Assert.Contains("2", cut.FindByTestId("read-count").TextContent);
        Assert.Contains("1", cut.FindByTestId("missing-count").TextContent);
    }

    private static readonly DateTime PeriodStart = new(2026, 10, 20, 8, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime PeriodEnd = new(2026, 11, 10, 8, 0, 0, DateTimeKind.Utc);

    private async Task ReadAsync(int index, decimal? start, decimal? end)
    {
        var meter = await SubMeterAsync(index);
        if (start != null)
        {
            await Charging.RegisterReadingAsync(meter.Id, new MeterReadingDetails { ReadAt = PeriodStart, Kwh = start.Value });
        }

        if (end != null)
        {
            await Charging.RegisterReadingAsync(meter.Id, new MeterReadingDetails { ReadAt = PeriodEnd, Kwh = end.Value });
        }
    }

    private async Task<IRenderedComponent<ReconciliationView>> RenderReconciliationAsync()
    {
        var reconciliation = await Charging.ReconcileAsync(PeriodStart, PeriodEnd);

        return Render<ReconciliationView>(parameters => parameters.Add(view => view.Reconciliation, reconciliation).Add(view => view.ShowDetails, true));
    }

    [Theory]
    [InlineData(2)]
    [InlineData(5)]
    [InlineData(8)]
    public async Task N10_TheCountsInTheViewAddUp_WhenOneMeterIsNotRead(int meters)
    {
        await SeedFacilityAsync(meters, meters);
        await Charging.RegisterReadingAsync(MainMeter.Id, new MeterReadingDetails { ReadAt = PeriodStart, Kwh = 100m });
        await Charging.RegisterReadingAsync(MainMeter.Id, new MeterReadingDetails { ReadAt = PeriodEnd, Kwh = 200m });
        for (var index = 0; index < meters; index++)
        {
            await ReadAsync(index, 10m, index == 0 ? null : 20m);
        }

        var cut = await RenderReconciliationAsync();

        Assert.Contains(meters.ToString(), cut.FindByTestId("expected-count").TextContent);
        Assert.Contains((meters - 1).ToString(), cut.FindByTestId("read-count").TextContent);
        Assert.Contains("1", cut.FindByTestId("missing-count").TextContent);
        Assert.Equal("Ikke beregnet", cut.FindByTestId("difference").TextContent);
    }

    [Fact]
    public async Task ACountThatWasNotCheckedAtTheFacility_IsMarkedInTheBadgeAndAnAlert_AndACheckedOneIsNot()
    {
        await SeedFacilityAsync(chargerCount: 2, statedCount: 2);
        await Charging.RegisterReadingAsync(MainMeter.Id, new MeterReadingDetails { ReadAt = PeriodStart, Kwh = 100m });
        await Charging.RegisterReadingAsync(MainMeter.Id, new MeterReadingDetails { ReadAt = PeriodEnd, Kwh = 200m });
        await ReadAsync(0, 10m, 20m);
        await ReadAsync(1, 10m, 20m);

        var unchecked_ = await RenderReconciliationAsync();

        Assert.Contains("Fullstendig", unchecked_.Markup);
        Assert.Equal("Antall ikke kontrollert ved anlegget", unchecked_.FindByTestId("verification-badge").TextContent);
        Assert.Contains("ikke kontrollert ved anlegget", unchecked_.FindByTestId("not-physically-verified").TextContent);
        Assert.Contains("ikke kontrollert ved anlegget", unchecked_.FindByTestId("stated-count").TextContent);

        await Charging.RegisterFacilitySetupAsync(PeriodStart.AddDays(-1), 2, Checked, "Talt opp");
        var verified = await RenderReconciliationAsync();

        Assert.Equal("Antall kontrollert ved anlegget", verified.FindByTestId("verification-badge").TextContent);
        Assert.False(verified.HasTestId("not-physically-verified"));
    }

    [Fact]
    public async Task ZeroKwhOnAReadMeter_IsShownAsZero_AndAMeterThatIsNotReadIsShownAsMissing()
    {
        await SeedFacilityAsync(chargerCount: 3, statedCount: 3);
        await Charging.RegisterReadingAsync(MainMeter.Id, new MeterReadingDetails { ReadAt = PeriodStart, Kwh = 100m });
        await Charging.RegisterReadingAsync(MainMeter.Id, new MeterReadingDetails { ReadAt = PeriodEnd, Kwh = 200m });
        await ReadAsync(0, 10m, 20m);
        await ReadAsync(1, 10m, 10m);
        await ReadAsync(2, 10m, null);

        var cut = await RenderReconciliationAsync();

        var rows = cut.FindAll("tbody tr").Select(row => row.QuerySelectorAll("td")).ToList();
        var consumptions = rows.Select(cells => cells[^2].TextContent.Trim()).ToList();
        Assert.Contains("0 kWh", consumptions);
        Assert.Contains("Mangler", consumptions);
        Assert.Equal(1, consumptions.Count(text => text == "Mangler"));
        Assert.Equal("Ikke beregnet", cut.FindByTestId("difference").TextContent);
    }
}
