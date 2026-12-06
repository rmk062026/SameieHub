using Bunit;
using SameieHub.Web.Components.Pages;
using SameieHub.Web.Components.Pages.Charging;

namespace SameieHub.Tests.Web;

/// <summary>The key figures on the dashboard and at the top of Elbillading. The calculations behind them are tested in the domain tests.</summary>
public class KeyFigureSummaryTests : ChargingUiTestBase
{
    private static readonly DateTime Start = new(2026, 11, 1, 7, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime End = new(2026, 11, 8, 7, 0, 0, DateTimeKind.Utc);

    private async Task<IRenderedComponent<ChargingIndex>> RenderIndexAsync()
    {
        await Task.CompletedTask;
        var cut = Render<ChargingIndex>();
        cut.WaitForElement("[data-testid=charging-summary]");

        return cut;
    }

    private IRenderedComponent<Dashboard> RenderDashboard()
    {
        var cut = Render<Dashboard>();
        cut.WaitForElement("[data-testid=charging-status]");
        cut.WaitForAssertion(() => Assert.True(cut.HasTestId("charging-figures") || cut.FindAll("[data-testid=charging-status] .text-muted").Count > 0));

        return cut;
    }

    private static string Figure(IRenderedComponent<ChargingIndex> cut, string testId, string part)
    {
        return cut.FindByTestId(testId).QuerySelector(part)!.TextContent;
    }

    // Elbillading

    [Fact]
    public async Task Index_CompleteReconciliation_ShowsTheDifferenceAndChargerCountOnTop()
    {
        await SeedFacilityAsync(8);
        await RegisterFullSetAsync(Start, 1000, 100);
        await RegisterFullSetAsync(End, 1100, 110);

        var cut = await RenderIndexAsync();

        Assert.Equal("8", Figure(cut, "chargers-figure", ".stat-value"));
        Assert.Equal("8 i bruk", Figure(cut, "chargers-figure", ".stat-hint"));
        Assert.Equal("+20 kWh", Figure(cut, "reconciliation-figure", ".stat-value"));
        Assert.Equal("0", Figure(cut, "missing-readings-figure", ".stat-value"));
        Assert.Empty(cut.FindAll("[data-testid=charging-summary] .stat-alert"));
    }

    [Fact]
    public async Task Index_IncompleteReconciliation_IsAWarningInTheSummaryAndStillExplainedInTheDetails()
    {
        await SeedFacilityAsync(7);
        await RegisterFullSetAsync(Start, 1000, 100);
        await RegisterFullSetAsync(End, 1100, 110);

        var cut = await RenderIndexAsync();

        var figure = cut.FindByTestId("reconciliation-figure");
        Assert.Contains("stat-alert", figure.ClassList);
        Assert.Equal("Ufullstendig", figure.QuerySelector(".stat-value")!.TextContent);
        Assert.Contains("Differansen er ikke beregnet", figure.QuerySelector(".stat-hint")!.TextContent);
        Assert.Contains("Ufullstendig", cut.FindByTestId("reconciliation-status").TextContent);
        Assert.Equal("ikke beregnet", cut.FindByTestId("reconciliation-status").QuerySelector("[data-testid=difference]")!.TextContent);
    }

    [Fact]
    public async Task Index_UnverifiedChargerCount_IsStillShownInTheSummaryAndTheDetails()
    {
        await SeedFacilityAsync(8);
        await RegisterFullSetAsync(Start, 1000, 100);
        await RegisterFullSetAsync(End, 1100, 110);

        var cut = await RenderIndexAsync();

        Assert.Contains("antall ikke kontrollert ved anlegget", Figure(cut, "reconciliation-figure", ".stat-hint"));
        Assert.Contains("Antall ikke kontrollert ved anlegget", cut.FindByTestId("verification-badge").TextContent);
    }

    [Fact]
    public async Task Index_ChargerWithoutAReading_IsAnAlertInTheSummary()
    {
        await SeedFacilityAsync(8);

        var cut = await RenderIndexAsync();

        var figure = cut.FindByTestId("missing-readings-figure");
        Assert.Equal("8", figure.QuerySelector(".stat-value")!.TextContent);
        Assert.Contains("stat-alert", figure.ClassList);
        Assert.Equal("Ingen ennå", Figure(cut, "reconciliation-figure", ".stat-value"));
    }

    [Fact]
    public async Task Index_OpenRound_ShowsHowManyMetersAreReadAndLinksToTheRound()
    {
        await SeedFacilityAsync(3);
        var round = await Rounds.CreateRoundAsync(End, null);
        await Rounds.RegisterReadingAsync(round.Id, MainMeter.Id, 100m, null);

        var cut = await RenderIndexAsync();

        var figure = cut.FindByTestId("round-figure");
        Assert.Equal("Avlesningsrunde pågår", figure.QuerySelector(".stat-label")!.TextContent);
        Assert.Equal("1 av 4", figure.QuerySelector(".stat-value")!.TextContent);
        Assert.Equal("3 mangler", figure.QuerySelector(".stat-hint")!.TextContent);
        Assert.Equal($"/elbillading/runder/{round.PublicId}", figure.GetAttribute("href"));
    }

    [Fact]
    public async Task Index_WithoutRounds_HasNoRoundFigure()
    {
        await SeedFacilityAsync(3);

        var cut = await RenderIndexAsync();

        Assert.False(cut.HasTestId("round-figure"));
    }

    // Dashboard

    [Fact]
    public async Task Dashboard_WithoutAFacility_HasNoChargingFigures()
    {
        await Service.RegisterAsync("Storgata 1A");

        var cut = RenderDashboard();

        Assert.False(cut.HasTestId("charging-figures"));
        Assert.Contains("Ladeanlegget er ikke satt opp", cut.FindByTestId("charging-status").TextContent);
    }

    [Fact]
    public async Task Dashboard_CompleteReconciliationAndOpenRound_ShowsBothFigures()
    {
        await SeedFacilityAsync(8);
        await RegisterFullSetAsync(Start, 1000, 100);
        await RegisterFullSetAsync(End, 1100, 110);
        await Rounds.CreateRoundAsync(End.AddDays(1), null);

        var cut = RenderDashboard();

        Assert.Equal("+20 kWh", cut.FindByTestId("reconciliation-figure").QuerySelector(".stat-value")!.TextContent);
        Assert.Equal("0 av 9", cut.FindByTestId("round-figure").QuerySelector(".stat-value")!.TextContent);
        Assert.Contains("differanse", cut.FindByTestId("charging-status").TextContent);
    }

    [Fact]
    public async Task Dashboard_IncompleteReconciliation_IsAnAlertFigureAndStillExplainedInText()
    {
        await SeedFacilityAsync(7);
        await RegisterFullSetAsync(Start, 1000, 100);
        await RegisterFullSetAsync(End, 1100, 110);

        var cut = RenderDashboard();

        Assert.Contains("stat-alert", cut.FindByTestId("reconciliation-figure").ClassList);
        Assert.Contains("ufullstendig", cut.FindByTestId("charging-status").TextContent);
        Assert.Contains("Se hva som mangler", cut.FindByTestId("charging-status").TextContent);
    }
}
