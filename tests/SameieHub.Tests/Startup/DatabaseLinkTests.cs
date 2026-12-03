using SameieHub.Web.Hosting;

namespace SameieHub.Tests.Startup;

/// <summary>
/// Other names that lead to the ordinary database: junctions, hard links, short (8.3) names and special written forms.
/// "The ordinary database" here is a made-up file in a temporary folder.
/// </summary>
public class DatabaseLinkTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "SameieHubLinkTests", Guid.NewGuid().ToString());
    private readonly DatabasePaths _paths;

    public DatabaseLinkTests()
    {
        _paths = new DatabasePaths(
            Path.Combine(_root, "SameieHubOrdinary", "sameiehub.db"),
            Path.Combine(_root, "SameieHubDev", "sameiehub-dev.db"),
            Path.Combine(_root, "SameieHubDemo", "sameiehub-demo.db"));
        Directory.CreateDirectory(Path.Combine(OrdinaryFolder, "restore"));
        File.WriteAllText(_paths.Ordinary, "Made-up content standing in for the user's own database.");
    }

    private string OrdinaryFolder => Path.GetDirectoryName(_paths.Ordinary)!;

    public void Dispose()
    {
        TestLinks.DeleteFolder(_root);
    }

    private DatabaseSelection Choose(string? configuredPath, ProgramBuild build = ProgramBuild.Development, bool allowOrdinary = false)
    {
        return DatabaseSelection.Choose(configuredPath, build, allowOrdinary, _paths);
    }

    private string Junction(string name, string targetFolder)
    {
        var link = Path.Combine(_root, name);
        TestLinks.CreateJunction(link, targetFolder);

        return link;
    }

    [Theory]
    [InlineData("", "sameiehub.db", nameof(ProgramBuild.Development))]
    [InlineData("", "annen.db", nameof(ProgramBuild.Development))]
    [InlineData("", @"ny mappe\ny.db", nameof(ProgramBuild.Development))]
    [InlineData("restore", "klargjort.db", nameof(ProgramBuild.Development))]
    [InlineData("", "sameiehub.db", nameof(ProgramBuild.PreviewWindows))]
    public void AJunctionIntoTheOrdinaryFolder_CountsAsTheOrdinaryDatabase(string folder, string file, string buildName)
    {
        var link = Junction("snarvei", Path.Combine(OrdinaryFolder, folder));

        var selection = Choose(Path.Combine(link, file), Enum.Parse<ProgramBuild>(buildName));

        Assert.Equal(DatabaseKind.Ordinary, selection.Kind);
        Assert.False(selection.IsAllowed);
    }

    [Fact]
    public void AJunctionToAnotherJunction_IsFollowedToTheEnd()
    {
        var first = Junction("første", OrdinaryFolder);
        var second = Junction("andre", first);

        var selection = Choose(Path.Combine(second, "sameiehub.db"));

        Assert.Equal(DatabaseRefusal.OrdinaryDatabaseInDevelopment, selection.Refusal);
    }

    [Theory]
    [InlineData(nameof(ProgramBuild.Development))]
    [InlineData(nameof(ProgramBuild.PreviewWindows))]
    public void ADevelopmentOrDemoFolderThatIsAJunctionToTheOrdinaryOne_IsRefused(string buildName)
    {
        var build = Enum.Parse<ProgramBuild>(buildName);
        TestLinks.CreateJunction(Path.GetDirectoryName(_paths.Development)!, OrdinaryFolder);
        TestLinks.CreateJunction(Path.GetDirectoryName(_paths.Demo)!, OrdinaryFolder);

        Assert.False(Choose(_paths.Development, build).IsAllowed);
        Assert.False(Choose(_paths.Demo, build).IsAllowed);
    }

    [Fact]
    public void TheOrdinaryDatabaseThroughALink_StillNeedsOnlyTheDeliberateChoiceInDevelopment()
    {
        var path = Path.Combine(Junction("snarvei", OrdinaryFolder), "sameiehub.db");

        Assert.True(Choose(path, allowOrdinary: true).IsAllowed);
        Assert.False(Choose(path, ProgramBuild.PreviewWindows, allowOrdinary: true).IsAllowed);
    }

    [Fact]
    public void WhenTheOrdinaryFolderIsItselfAJunction_ItsRealPlaceIsProtected()
    {
        var elsewhere = Path.Combine(_root, "flyttet");
        Directory.CreateDirectory(elsewhere);
        TestLinks.DeleteFolder(OrdinaryFolder);
        TestLinks.CreateJunction(OrdinaryFolder, elsewhere);

        var selection = Choose(Path.Combine(elsewhere, "sameiehub.db"));

        Assert.Equal(DatabaseRefusal.OrdinaryDatabaseInDevelopment, selection.Refusal);
    }

    [Fact]
    public void AShortNameOfTheOrdinaryFolder_CountsAsTheOrdinaryDatabase()
    {
        var shortFolder = TestLinks.GetShortPath(OrdinaryFolder);
        Assert.True(
            !string.Equals(shortFolder, OrdinaryFolder, StringComparison.OrdinalIgnoreCase),
            "This test needs short (8.3) names on the drive of the temporary folder.");

        var selection = Choose(Path.Combine(shortFolder, "sameiehub.db"));

        Assert.Equal(DatabaseRefusal.OrdinaryDatabaseInDevelopment, selection.Refusal);
    }

    [Fact]
    public void AHardLinkToTheOrdinaryDatabase_IsRefused()
    {
        var link = Path.Combine(_root, "uskyldig.db");
        TestLinks.CreateHardLink(link, _paths.Ordinary);

        var selection = Choose(link);

        Assert.Equal(DatabaseRefusal.PathCannotBeVerified, selection.Refusal);
    }

    [Theory]
    [InlineData("")]
    [InlineData(@"\sameiehub.db")]
    public void ABrokenJunction_IsRefused(string rest)
    {
        var target = Path.Combine(_root, "borte");
        Directory.CreateDirectory(target);
        var link = Junction("brutt", target);
        Directory.Delete(target);

        var selection = Choose(link + rest);

        Assert.Equal(DatabaseRefusal.PathCannotBeVerified, selection.Refusal);
    }

    [Theory]
    [InlineData(@"SameieHubOrdinary.\sameiehub.db")]
    [InlineData(@"SameieHubOrdinary\sameiehub.db.")]
    [InlineData(@"SameieHubOrdinary\sameiehub.db ")]
    [InlineData(@"SameieHubOrdinary\\sameiehub.db")]
    [InlineData(@"SameieHubDev\..\sameiehubordinary\SAMEIEHUB.DB")]
    public void OtherWaysToWriteTheOrdinaryDatabase_AreRefused(string written)
    {
        var selection = Choose(_root + @"\" + written);

        Assert.Equal(DatabaseRefusal.OrdinaryDatabaseInDevelopment, selection.Refusal);
    }

    [Theory]
    [InlineData(@"SameieHubOrdinary\sameiehub.db::$DATA")]
    [InlineData(@"SameieHubOrdinary::$INDEX_ALLOCATION\sameiehub.db")]
    [InlineData(@"SameieHubOrdinary\sameiehub.db:skjult")]
    public void AHiddenStreamName_IsNotAPlainFilePath(string written)
    {
        var selection = Choose(Path.Combine(_root, written), allowOrdinary: true);

        Assert.Equal(DatabaseRefusal.NotALocalFilePath, selection.Refusal);
    }

    [Theory]
    [InlineData(@"\/server\share\sameiehub.db")]
    [InlineData(@"/\server\share\sameiehub.db")]
    [InlineData("NUL")]
    public void ANetworkOrDeviceNameWrittenInAnotherWay_IsNotAPlainFilePath(string written)
    {
        var selection = Choose(written);

        Assert.Equal(DatabaseRefusal.NotALocalFilePath, selection.Refusal);
    }

    [Fact]
    public void ADriveThatDoesNotExist_CannotBeVerified()
    {
        var used = DriveInfo.GetDrives().Select(drive => char.ToUpperInvariant(drive.Name[0])).ToHashSet();
        var letter = "ZYXWVUTSRQ".First(candidate => !used.Contains(candidate));

        var selection = Choose($@"{letter}:\mappe\sameiehub.db");

        Assert.Equal(DatabaseRefusal.PathCannotBeVerified, selection.Refusal);
    }

    [Fact]
    public void AJunctionToAnOrdinaryTestFolder_IsAccepted()
    {
        var target = Path.Combine(_root, "egne testdata");
        Directory.CreateDirectory(target);
        var path = Path.Combine(Junction("snarvei", target), "egen.db");

        var selection = Choose(path);

        Assert.Equal(new DatabaseSelection(path, DatabaseKind.Other, DatabaseRefusal.None), selection);
    }

    [Fact]
    public void AFinishedWindowsVersion_IsNotAffectedByTheLinkRules()
    {
        var link = Path.Combine(_root, "annet-navn.db");
        TestLinks.CreateHardLink(link, _paths.Ordinary);

        Assert.True(Choose(link, ProgramBuild.ReleaseWindows).IsAllowed);
    }

    [Fact]
    public void Choosing_CreatesAndChangesNothing()
    {
        var before = Snapshot();

        Choose(null);
        Choose(_paths.Ordinary);
        Choose(Path.Combine(_root, "ny", "mappe", "egen.db"));

        Assert.Equal(before, Snapshot());
    }

    [Theory]
    [InlineData(@"\\?\C:\mappe\fil.db", @"C:\mappe\fil.db")]
    [InlineData(@"\\?\UNC\server\share\fil.db", @"\\server\share\fil.db")]
    [InlineData(@"C:\mappe\fil.db", @"C:\mappe\fil.db")]
    public void TheAnswerFromWindows_IsMadeAnOrdinaryPath(string answer, string expected)
    {
        Assert.Equal(expected, RealFilePath.RemoveDevicePrefix(answer));
    }

    private List<string> Snapshot()
    {
        return Directory.EnumerateFileSystemEntries(_root, "*", SearchOption.AllDirectories)
            .Order()
            .Select(entry => $"{entry}|{File.GetLastWriteTimeUtc(entry).Ticks}")
            .ToList();
    }
}
