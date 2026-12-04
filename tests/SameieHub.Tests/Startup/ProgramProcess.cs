using System.Diagnostics;
using System.Text;
using SameieHub.Web.Hosting;

namespace SameieHub.Tests.Startup;

/// <summary>
/// The built program as its own process with a made-up Windows user folder (<c>USERPROFILE</c>), so that no database of the
/// real user can be reached.
/// </summary>
internal static class ProgramProcess
{
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    public static Process Start(string profile, string? databasePath, params string[] args)
    {
        var program = typeof(Program).Assembly.Location;
        var start = new ProcessStartInfo("dotnet")
        {
            WorkingDirectory = Path.GetDirectoryName(program)!,
            RedirectStandardOutput = true,
            RedirectStandardError = true,
            StandardOutputEncoding = Encoding.UTF8,
            StandardErrorEncoding = Encoding.UTF8,
            UseShellExecute = false
        };
        start.ArgumentList.Add(program);
        foreach (var argument in args)
        {
            start.ArgumentList.Add(argument);
        }

        // Other tests set Database__Path in this process, and the new process must not inherit it.
        start.Environment.Remove("Database__Path");
        start.Environment.Remove(WindowsHost.EnvironmentVariableName);
        start.Environment["USERPROFILE"] = profile;
        if (databasePath != null)
        {
            start.Environment["Database__Path"] = databasePath;
        }

        return Process.Start(start)!;
    }

    public static async Task<string> ReadUntilAsync(Process program, string expected)
    {
        var output = new StringBuilder();
        using var timeout = new CancellationTokenSource(Patience);
        while (!output.ToString().Contains(expected))
        {
            var line = await program.StandardOutput.ReadLineAsync(timeout.Token);
            if (line == null)
            {
                await StopAsync(program);
                Assert.Fail($"The program ended before it wrote \"{expected}\":{Environment.NewLine}{output}{await program.StandardError.ReadToEndAsync()}");
            }

            output.AppendLine(line);
        }

        return output.ToString();
    }

    /// <summary>Ends the process at once, without letting it finish or tidy up anything.</summary>
    public static async Task StopAsync(Process program)
    {
        if (!program.HasExited)
        {
            program.Kill(entireProcessTree: true);
        }

        await program.WaitForExitAsync();
    }
}
