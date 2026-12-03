namespace SameieHub.Tests.Startup;

public class TestLinksTests : IDisposable
{
    private readonly string _root = Path.Combine(Path.GetTempPath(), "SameieHubCleanupTests", Guid.NewGuid().ToString());

    public TestLinksTests()
    {
        Directory.CreateDirectory(Folder);
    }

    private string Folder => Path.Combine(_root, "mappe");

    private string LockedFile => Path.Combine(Folder, "laast.db");

    public void Dispose()
    {
        TestLinks.DeleteFolder(_root);
    }

    [Fact]
    public void AFileThatIsReleasedShortlyAfter_DoesNotStopTheDeletion()
    {
        var handle = LockAFile();
        var release = new Thread(() =>
        {
            Thread.Sleep(500);
            handle.Dispose();
        });
        release.Start();

        try
        {
            TestLinks.DeleteFolder(Folder);
        }
        finally
        {
            release.Join();
        }

        Assert.False(Directory.Exists(Folder));
    }

    [Fact]
    public void AFileThatStaysLocked_StillFailsTheDeletion()
    {
        using var handle = LockAFile();

        Assert.Throws<IOException>(() => TestLinks.DeleteFolder(Folder));
        Assert.True(File.Exists(LockedFile));
    }

    [Fact]
    public void AJunction_IsRemovedWithoutDeletingWhatItLeadsTo()
    {
        var target = Path.Combine(_root, "annet sted");
        var kept = Path.Combine(target, "behold.txt");
        Directory.CreateDirectory(target);
        File.WriteAllText(kept, "Fiktivt innhold.");
        TestLinks.CreateJunction(Path.Combine(Folder, "snarvei"), target);

        TestLinks.DeleteFolder(Folder);

        Assert.False(Directory.Exists(Folder));
        Assert.True(File.Exists(kept));
    }

    private FileStream LockAFile()
    {
        return new FileStream(LockedFile, FileMode.CreateNew, FileAccess.ReadWrite, FileShare.None);
    }
}
