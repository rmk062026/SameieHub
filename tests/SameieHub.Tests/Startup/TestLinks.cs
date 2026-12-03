using System.Diagnostics;
using System.Runtime.InteropServices;
using System.Text;

namespace SameieHub.Tests.Startup;

/// <summary>Makes other names for files and folders inside a temporary folder. None of them needs administrator rights.</summary>
internal static class TestLinks
{
    private const int DeleteAttempts = 20;
    private static readonly TimeSpan PauseBetweenAttempts = TimeSpan.FromMilliseconds(250);

    public static void CreateJunction(string link, string targetFolder)
    {
        RunMklink("/J", link, targetFolder);
    }

    public static void CreateHardLink(string link, string targetFile)
    {
        RunMklink("/H", link, targetFile);
    }

    public static string GetShortPath(string path)
    {
        var buffer = new StringBuilder(1024);
        var length = GetShortPathNameW(path, buffer, buffer.Capacity);
        Assert.True(length > 0 && length < buffer.Capacity, $"No short path for {path}.");

        return buffer.ToString();
    }

    /// <summary>
    /// Deletes a temporary folder. Junctions are removed first, as links, so nothing is deleted through them. A file that is
    /// briefly in use is waited for; one that stays in use for about five seconds still fails the test.
    /// </summary>
    public static void DeleteFolder(string folder)
    {
        for (var attempt = 1; ; attempt++)
        {
            try
            {
                DeleteFolderOnce(folder);

                return;
            }
            catch (Exception exception) when (attempt < DeleteAttempts && exception is IOException or UnauthorizedAccessException)
            {
                // Windows, or a virus scanner, can hold a file for a moment after the process that used it has ended.
                Thread.Sleep(PauseBetweenAttempts);
            }
        }
    }

    private static void DeleteFolderOnce(string folder)
    {
        if (!Directory.Exists(folder))
        {
            return;
        }

        var options = new EnumerationOptions { RecurseSubdirectories = true, AttributesToSkip = 0 };
        var links = new DirectoryInfo(folder).EnumerateDirectories("*", options)
            .Where(entry => entry.Attributes.HasFlag(FileAttributes.ReparsePoint))
            .Select(entry => entry.FullName)
            .ToList();
        foreach (var link in links)
        {
            Directory.Delete(link);
        }

        Directory.Delete(folder, recursive: true);
    }

    private static void RunMklink(string kind, string link, string target)
    {
        var start = new ProcessStartInfo("cmd.exe", $"/c mklink {kind} \"{link}\" \"{target}\"")
        {
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            UseShellExecute = false
        };
        using var process = Process.Start(start)!;
        process.WaitForExit();

        Assert.True(process.ExitCode == 0, $"mklink {kind} failed: {process.StandardError.ReadToEnd()}");
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode)]
    private static extern int GetShortPathNameW(string path, StringBuilder shortPath, int length);
}
