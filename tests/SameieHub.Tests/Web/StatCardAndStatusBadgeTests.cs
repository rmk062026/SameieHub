using Bunit;
using SameieHub.Web.Components.Shared;

namespace SameieHub.Tests.Web;

/// <summary>The two small shared components for key figures and status labels. The pages that use them have their own tests.</summary>
public class StatCardAndStatusBadgeTests : UiTestBase
{
    [Fact]
    public void StatCard_WithAnAddress_IsOneLinkWithValueAndLabel()
    {
        var cut = Render<StatCard>(parameters => parameters
            .Add(card => card.Label, "Åpne oppgaver")
            .Add(card => card.Value, "4")
            .Add(card => card.Href, "/oppgaver"));

        var link = cut.Find("a.stat-card.stat-link");
        Assert.Equal("/oppgaver", link.GetAttribute("href"));
        Assert.Equal("4", link.QuerySelector(".stat-value")!.TextContent);
        Assert.Equal("Åpne oppgaver", link.QuerySelector(".stat-label")!.TextContent);
        Assert.Empty(cut.FindAll(".stat-alert"));
        Assert.Empty(cut.FindAll(".stat-hint"));
    }

    [Fact]
    public void StatCard_WithoutAnAddress_IsNotALink()
    {
        var cut = Render<StatCard>(parameters => parameters
            .Add(card => card.Label, "Ladere")
            .Add(card => card.Value, "8"));

        Assert.Empty(cut.FindAll("a"));
        Assert.Single(cut.FindAll("div.stat-card"));
        Assert.Empty(cut.FindAll(".stat-link"));
    }

    [Fact]
    public void StatCard_AlertAndHint_AreShownAsTextAndAsTheAlertEdge()
    {
        var cut = Render<StatCard>(parameters => parameters
            .Add(card => card.Label, "Siste avstemming")
            .Add(card => card.Value, "Ufullstendig")
            .Add(card => card.Hint, "Differansen er ikke beregnet")
            .Add(card => card.Alert, true));

        Assert.Single(cut.FindAll(".stat-card.stat-alert"));
        Assert.Equal("Differansen er ikke beregnet", cut.Find(".stat-hint").TextContent);
    }

    [Fact]
    public void StatCard_PassesDataTestIdOn()
    {
        var cut = Render<StatCard>(parameters => parameters
            .Add(card => card.Label, "Ladere")
            .Add(card => card.Value, "8")
            .AddUnmatched("data-testid", "chargers-figure"));

        Assert.True(cut.HasTestId("chargers-figure"));
    }

    [Theory]
    [InlineData(StatusTone.Info, "status-new")]
    [InlineData(StatusTone.Warning, "status-in-progress")]
    [InlineData(StatusTone.Success, "status-decided")]
    [InlineData(StatusTone.Neutral, "status-closed")]
    [InlineData(StatusTone.Danger, "priority-high")]
    public void StatusBadge_EachTone_UsesTheClassTheOtherStatusBadgesHave(StatusTone tone, string expectedClass)
    {
        var cut = Render<StatusBadge>(parameters => parameters
            .Add(badge => badge.Text, "Tekst")
            .Add(badge => badge.Tone, tone));

        var badge = cut.Find("span.status-badge");
        Assert.Equal("Tekst", badge.TextContent);
        Assert.Contains(expectedClass, badge.ClassList);
    }

    [Fact]
    public void StatusBadge_KeepsExtraClassAndDataTestId()
    {
        var cut = Render<StatusBadge>(parameters => parameters
            .Add(badge => badge.Text, "Ufullstendig")
            .Add(badge => badge.Tone, StatusTone.Warning)
            .Add(badge => badge.Class, "ms-2")
            .AddUnmatched("data-testid", "badge"));

        var badge = cut.Find("[data-testid=badge]");
        Assert.Contains("ms-2", badge.ClassList);
        Assert.Contains("status-in-progress", badge.ClassList);
    }
}
