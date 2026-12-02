using SameieHub.Infrastructure.Demo;
using SameieHub.Infrastructure.Persistence;
using SameieHub.Web.Hosting;

namespace SameieHub.Tests.Startup;

/// <summary>The rules for which database a start may use. The paths are made up, so no real database is involved.</summary>
public class DatabaseSelectionTests
{
    private static readonly string Root = Path.Combine(Path.GetTempPath(), "SameieHubSelectionTests");

    private static readonly DatabasePaths Paths = new(
        Path.Combine(Root, "SameieHub", "sameiehub.db"),
        Path.Combine(Root, "SameieHubDev", "sameiehub-dev.db"),
        Path.Combine(Root, "SameieHubDemo", "sameiehub-demo.db"));

    private static DatabaseSelection Choose(string? configuredPath, ProgramBuild build, bool allowOrdinary = false)
    {
        return DatabaseSelection.Choose(configuredPath, build, allowOrdinary, Paths);
    }

    [Theory]
    [InlineData(null)]
    [InlineData("")]
    [InlineData("   ")]
    public void ADevelopmentStartWithoutAPath_UsesTheDevelopmentDatabase(string? configuredPath)
    {
        var selection = Choose(configuredPath, ProgramBuild.Development);

        Assert.Equal(new DatabaseSelection(Paths.Development, DatabaseKind.Development, DatabaseRefusal.None), selection);
    }

    [Fact]
    public void AFinishedWindowsVersionWithoutAPath_KeepsTheOrdinaryDatabase()
    {
        var selection = Choose(null, ProgramBuild.ReleaseWindows);

        Assert.Equal(new DatabaseSelection(Paths.Ordinary, DatabaseKind.Ordinary, DatabaseRefusal.None), selection);
    }

    [Fact]
    public void AFinishedWindowsVersion_UsesAGivenPathExactlyAsWritten()
    {
        var selection = Choose(@"\\server\share\sameiehub.db", ProgramBuild.ReleaseWindows);

        Assert.Equal(@"\\server\share\sameiehub.db", selection.Path);
        Assert.True(selection.IsAllowed);
    }

    [Fact]
    public void APreviewVersionWithoutAPath_IsRefusedTheOrdinaryDatabase()
    {
        var selection = Choose(null, ProgramBuild.PreviewWindows);

        Assert.Equal(Paths.Ordinary, selection.Path);
        Assert.Equal(DatabaseRefusal.OrdinaryDatabaseInPreviewVersion, selection.Refusal);
    }

    [Fact]
    public void APreviewVersion_CannotBeAllowedToUseTheOrdinaryDatabase()
    {
        var selection = Choose(Paths.Ordinary, ProgramBuild.PreviewWindows, allowOrdinary: true);

        Assert.Equal(DatabaseRefusal.OrdinaryDatabaseInPreviewVersion, selection.Refusal);
    }

    public static TheoryData<string> WaysToPointIntoTheOrdinaryFolder()
    {
        return new TheoryData<string>
        {
            Paths.Ordinary,
            Paths.Ordinary.ToUpperInvariant(),
            Path.Combine(Root, "SameieHubDev", "..", "SameieHub", "sameiehub.db"),
            Paths.Ordinary.Replace('\\', '/'),
            @"\\?\" + Paths.Ordinary,
            Path.Combine(Root, "SameieHub", "annen.db"),
            Path.Combine(Root, "SameieHub", "pre-migration", "kopi.db"),
            Path.Combine(Root, "SameieHub")
        };
    }

    [Theory]
    [MemberData(nameof(WaysToPointIntoTheOrdinaryFolder))]
    public void ADevelopmentStartThatPointsIntoTheOrdinaryFolder_IsRefused(string configuredPath)
    {
        var selection = Choose(configuredPath, ProgramBuild.Development);

        Assert.False(selection.IsAllowed);
    }

    [Fact]
    public void ADevelopmentStart_MayUseTheOrdinaryDatabaseOnlyWithPathAndSwitchTogether()
    {
        var selection = Choose(Paths.Ordinary, ProgramBuild.Development, allowOrdinary: true);

        Assert.True(selection.IsAllowed);
        Assert.Equal(DatabaseKind.Ordinary, selection.Kind);
    }

    [Fact]
    public void TheSwitchAlone_DoesNotChooseTheOrdinaryDatabase()
    {
        var selection = Choose(null, ProgramBuild.Development, allowOrdinary: true);

        Assert.Equal(Paths.Development, selection.Path);
    }

    [Theory]
    [InlineData("file:C:/temp/sameiehub.db")]
    [InlineData(@"\\localhost\C$\temp\sameiehub.db")]
    [InlineData("C:\\temp\\a.db;Data Source=C:\\temp\\b.db")]
    [InlineData("|DataDirectory|sameiehub.db")]
    [InlineData(":memory:")]
    public void ADevelopmentStart_AcceptsOnlyAPlainLocalFilePath(string configuredPath)
    {
        var selection = Choose(configuredPath, ProgramBuild.Development, allowOrdinary: true);

        Assert.Equal(DatabaseRefusal.NotALocalFilePath, selection.Refusal);
    }

    [Theory]
    [InlineData(nameof(ProgramBuild.Development))]
    [InlineData(nameof(ProgramBuild.PreviewWindows))]
    public void AnotherDatabase_CanAlwaysBeChosen(string buildName)
    {
        var build = Enum.Parse<ProgramBuild>(buildName);
        var testDatabase = Path.Combine(Root, "test", "egen.db");

        var selection = Choose(testDatabase, build);

        Assert.Equal(new DatabaseSelection(testDatabase, DatabaseKind.Other, DatabaseRefusal.None), selection);
    }

    [Fact]
    public void ARelativePath_IsMadeFullSoThatTheCheckedPathIsTheOneUsed()
    {
        var selection = Choose("egen.db", ProgramBuild.Development);

        Assert.Equal(Path.GetFullPath("egen.db"), selection.Path);
    }

    [Fact]
    public void TheDemoDatabase_IsRecognised()
    {
        var selection = Choose(Paths.Demo, ProgramBuild.Development);

        Assert.Equal(DatabaseKind.Demo, selection.Kind);
        Assert.True(selection.IsAllowed);
    }

    [Theory]
    [InlineData(false, "2.0.0-alpha.0", nameof(ProgramBuild.Development))]
    [InlineData(false, "2.0.0", nameof(ProgramBuild.Development))]
    [InlineData(true, "2.0.0-alpha.7", nameof(ProgramBuild.PreviewWindows))]
    [InlineData(true, "2.0.0-rc.1", nameof(ProgramBuild.PreviewWindows))]
    [InlineData(true, "1.0.1-dev.4", nameof(ProgramBuild.PreviewWindows))]
    [InlineData(true, "ukjent", nameof(ProgramBuild.PreviewWindows))]
    [InlineData(true, "2.0.0", nameof(ProgramBuild.ReleaseWindows))]
    [InlineData(true, "2.1.3", nameof(ProgramBuild.ReleaseWindows))]
    public void OnlyAPublishedProgramWithAFinishedVersion_IsARelease(bool published, string version, string expected)
    {
        Assert.Equal(Enum.Parse<ProgramBuild>(expected), DatabaseSelection.BuildOf(published, version));
    }

    [Fact]
    public void TheThreeDatabasesOfThisUser_AreInThreeDifferentFolders()
    {
        var paths = DatabasePaths.ForThisUser();
        var folders = new[] { paths.Ordinary, paths.Development, paths.Demo }.Select(path => Path.GetDirectoryName(path)!.ToUpperInvariant());

        Assert.Equal(3, folders.Distinct().Count());
        Assert.Equal(DatabaseLocation.GetDefaultPath(), paths.Ordinary);
        Assert.Equal(DemoDatabaseLocation.GetPath(), paths.Demo);
        Assert.EndsWith(Path.Combine("SameieHubDev", "sameiehub-dev.db"), paths.Development);
    }
}
