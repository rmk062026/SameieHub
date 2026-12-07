using Bunit;
using SameieHub.Domain;
using SameieHub.Web.Components.Pages.Charging;

namespace SameieHub.Tests.Web;

/// <summary>
/// The tables that become cards on a narrow screen. The switch is made by CSS (table-cards), so the markup is the same on every width:
/// these tests check that every cell has the label the card shows, that the actions are real links and buttons, and that
/// nothing the table shows on a desktop is left out.
/// </summary>
public class MobileTableTests : ChargingUiTestBase
{
    private static readonly DateTime Start = new(2026, 11, 1, 7, 0, 0, DateTimeKind.Utc);
    private static readonly DateTime End = new(2026, 11, 8, 7, 0, 0, DateTimeKind.Utc);

    // Reading rounds

    [Fact]
    public async Task Rounds_EachRoundIsACardWithAllFiguresAndALabelOnEveryCell()
    {
        await SeedFacilityAsync(3);
        var round = await Rounds.CreateRoundAsync(End, null);
        await Rounds.RegisterReadingAsync(round.Id, MainMeter.Id, 100m, null);

        var cut = Render<ReadingRoundsPage>();
        cut.WaitForElement("[data-testid=rounds-table]");

        Assert.Contains("table-cards", cut.FindByTestId("rounds-table").ClassList);
        var row = cut.Find("[data-testid=round-row]");
        var labels = row.QuerySelectorAll("td[data-label]").Select(cell => cell.GetAttribute("data-label")).ToList();
        Assert.Equal(["Status", "Forventet", "Avlest", "Mangler", "Kontrollert"], labels);
        Assert.Equal("1 av 4 avlest", row.QuerySelector("[data-testid=round-progress] span")!.TextContent);
        Assert.Equal("Nei", row.QuerySelector("td[data-label=Kontrollert]")!.TextContent);
        Assert.Equal("3", row.QuerySelector("td[data-label=Mangler]")!.TextContent);
    }

    [Fact]
    public async Task Rounds_TheActionIsALinkToTheRoundWithANameThatSaysWhichRound()
    {
        await SeedFacilityAsync(2);
        var draft = await Rounds.CreateRoundAsync(End, null);

        var cut = Render<ReadingRoundsPage>();
        cut.WaitForElement("[data-testid=rounds-table]");

        var link = cut.Find("[data-testid=round-row] td.cell-actions a");
        Assert.Equal($"/elbillading/runder/{draft.PublicId}", link.GetAttribute("href"));
        Assert.StartsWith("Fortsett", link.TextContent.Trim());
        Assert.Contains("runden 08.11.2026 08:00", link.TextContent);
    }

    // Meter history

    [Fact]
    public async Task History_EveryCellHasALabel_AndTheCorrectionAndDeleteButtonsStillWork()
    {
        await SeedFacilityAsync(1);
        await Charging.RegisterReadingAsync(MainMeter.Id, new MeterReadingDetails { ReadAt = Start, Kwh = 10 });
        await Charging.RegisterReadingAsync(MainMeter.Id, new MeterReadingDetails { ReadAt = End, Kwh = 30 });

        var cut = Render<MeterReadingsPanel>(parameters => parameters.Add(panel => panel.MeterId, MainMeter.Id));
        cut.WaitForElement("[data-testid=reading-table]");

        var firstRow = cut.FindAll("[data-testid=reading-table] tbody tr")[0];
        Assert.Equal(["Avlest", "Målerstand", "Forbruk siden forrige"], firstRow.QuerySelectorAll("td[data-label]").Select(cell => cell.GetAttribute("data-label")).ToList());
        Assert.Contains("+20 kWh", firstRow.TextContent);

        cut.FindAll("[data-testid=reading-table] tbody tr")[0].QuerySelector("button.btn-outline-secondary")!.Click();
        Assert.NotNull(cut.Find(".correction-form"));
        cut.Find(".correction-form button[type=button]").Click();
        cut.FindAll("[data-testid=reading-table] tbody tr")[0].QuerySelector("button.btn-outline-danger")!.Click();
        Assert.NotNull(cut.Find("[role=alertdialog]"));
    }

    // Reconciliation

    [Fact]
    public async Task Reconciliation_PerMeterTableHasLabelsIncludingTheCabinetAndTheStatus()
    {
        await SeedFacilityAsync(7);
        await RegisterFullSetAsync(Start, 1000, 100);
        await RegisterFullSetAsync(End, 1100, 110);

        var cut = Render<ReconciliationPage>();
        cut.WaitForElement("[data-testid=meter-table]");

        var table = cut.FindByTestId("meter-table");
        Assert.Contains("table-cards", table.ClassList);
        var row = table.QuerySelectorAll("tbody tr")[1];
        Assert.Equal(["Skap", "Forbruk i perioden", "Status"], row.QuerySelectorAll("td[data-label]").Select(cell => cell.GetAttribute("data-label")).ToList());
        Assert.Equal(["Måler", "Skap", "Forbruk i perioden", "Status"], table.QuerySelectorAll("th").Select(cell => cell.TextContent).ToList());
    }

    [Fact]
    public async Task Reconciliation_IncompleteBasis_ShowsNoDifferenceAndStillShowsTheWarnings()
    {
        await SeedFacilityAsync(7);
        await RegisterFullSetAsync(Start, 1000, 100);
        await RegisterFullSetAsync(End, 1100, 110);

        var cut = Render<ReconciliationPage>();
        cut.WaitForElement("[data-testid=meter-table]");

        Assert.Equal("Ikke beregnet", cut.FindByTestId("difference").TextContent);
        Assert.Contains("Avstemmingen er ufullstendig", cut.Markup);
        Assert.Contains("Antall ikke kontrollert ved anlegget", cut.FindByTestId("verification-badge").TextContent);
    }
}
