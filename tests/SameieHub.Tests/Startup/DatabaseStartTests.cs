using System.Diagnostics;
using System.Text;
using Microsoft.Data.Sqlite;
using SameieHub.Tests.Infrastructure;
using SameieHub.Web.Hosting;

namespace SameieHub.Tests.Startup;

/// <summary>
/// Starts the built program as its own process with a made-up Windows user folder (<c>USERPROFILE</c>), so that "the ordinary
/// database" of that process lies in a temporary folder. Every test first asks the program which database it would use, and
/// goes no further unless the answer lies in that folder.
/// </summary>
public class DatabaseStartTests : IDisposable
{
    private static readonly byte[] OwnData = Encoding.UTF8.GetBytes("Fiktivt innhold som står for brukerens egen database.");

    private readonly string _profile = Path.Combine(Path.GetTempPath(), "SameieHubProfileTests", Guid.NewGuid().ToString());

    public DatabaseStartTests()
    {
        Directory.CreateDirectory(Path.Combine(_profile, "AppData", "Local"));
        Directory.CreateDirectory(OrdinaryFolder);
        File.WriteAllBytes(OrdinaryDatabase, OwnData);
    }

    private string OrdinaryFolder => Path.Combine(_profile, "AppData", "Local", "SameieHub");

    private string OrdinaryDatabase => Path.Combine(OrdinaryFolder, "sameiehub.db");

    private string DevelopmentDatabase => Path.Combine(_profile, "AppData", "Local", "SameieHubDev", "sameiehub-dev.db");

    public void Dispose()
    {
        SqliteConnection.ClearAllPools();
        TestLinks.DeleteFolder(_profile);
    }

    [Fact]
    public async Task ADevelopmentStart_CreatesItsOwnDatabaseAndLeavesTheOrdinaryOneAlone()
    {
        await AssertTheProgramSeesTheMadeUpUserFolderAsync();

        using var program = Start(null, "--urls", "http://127.0.0.1:0");
        var output = await ReadUntilAsync(program, "Now listening on");
        await StopAsync(program);

        Assert.Contains($"Database: utviklingsdatabasen ({DevelopmentDatabase})", output);
        Assert.True(File.Exists(DevelopmentDatabase));
        AssertTheOrdinaryFolderIsUntouched();
    }

    [Fact]
    public async Task ADevelopmentStart_UpgradesOnlyItsOwnDatabaseWhenTheOrdinaryOneIsFromVersion1()
    {
        await AssertTheProgramSeesTheMadeUpUserFolderAsync();
        await WriteV1DatabaseAsync(OrdinaryDatabase);
        var before = File.ReadAllBytes(OrdinaryDatabase);

        using var program = Start(null, "--urls", "http://127.0.0.1:0");
        await ReadUntilAsync(program, "Now listening on");
        await StopAsync(program);

        const string newColumn = "SELECT COUNT(*) FROM pragma_table_info('MeterReadings') WHERE name = 'PublicId'";
        Assert.Equal("1", await ReadKilledDatabaseAsync(DevelopmentDatabase, newColumn));
        Assert.Equal([OrdinaryDatabase], Directory.GetFileSystemEntries(OrdinaryFolder));
        Assert.Equal(before, File.ReadAllBytes(OrdinaryDatabase));
    }

    /// <summary>The program was killed, so SQLite may have to finish or undo its last write. A read-only connection cannot do that.</summary>
    private static async Task<string?> ReadKilledDatabaseAsync(string path, string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={path};Mode=ReadWrite;Pooling=False");
        await connection.OpenAsync();
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        return (await command.ExecuteScalarAsync())?.ToString();
    }

    private static async Task WriteV1DatabaseAsync(string path)
    {
        await using var database = await SqliteTestDatabase.CreateUnmigratedAsync();
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "v1.0.0-kodehode.sql"));
        await database.ExecuteSqlAsync(script.Replace("\r\n", "\n"));
        SqliteConnection.ClearAllPools();
        File.Copy(database.DatabasePath, path, overwrite: true);
    }

    [Theory]
    [InlineData]
    [InlineData("--windows-host", "--unattended")]
    public async Task AStartPointedAtTheOrdinaryDatabase_EndsWithoutOpeningIt(params string[] args)
    {
        await AssertTheProgramSeesTheMadeUpUserFolderAsync();

        var (exitCode, output) = await RunAsync(OrdinaryDatabase, args);

        Assert.Equal(1, exitCode);
        Assert.Contains("utviklingsstarten peker", output);
        Assert.False(File.Exists(DevelopmentDatabase));
        AssertTheOrdinaryFolderIsUntouched();
    }

    [Fact]
    public async Task ADevelopmentStartWhoseOwnFolderLeadsToTheOrdinaryOne_EndsWithoutOpeningIt()
    {
        await AssertTheProgramSeesTheMadeUpUserFolderAsync();
        TestLinks.CreateJunction(Path.GetDirectoryName(DevelopmentDatabase)!, OrdinaryFolder);

        var (exitCode, output) = await RunAsync(null, "--urls", "http://127.0.0.1:0");

        Assert.Equal(1, exitCode);
        Assert.Contains("utviklingsstarten peker", output);
        AssertTheOrdinaryFolderIsUntouched();
    }

    [Fact]
    public async Task ShowDatabase_WithPathAndSwitch_NamesTheOrdinaryDatabaseWithoutOpeningIt()
    {
        await AssertTheProgramSeesTheMadeUpUserFolderAsync();

        var (exitCode, output) = await RunAsync(OrdinaryDatabase, DatabaseSelection.ShowSwitchName, DatabaseSelection.AllowOrdinarySwitchName);

        Assert.Equal(0, exitCode);
        // The console of the new process has its own code page, so only text without æ, ø and å is compared.
        Assert.Contains($"re databasen ({OrdinaryDatabase})", output);
        AssertTheOrdinaryFolderIsUntouched();
    }

    private async Task AssertTheProgramSeesTheMadeUpUserFolderAsync()
    {
        var (exitCode, output) = await RunAsync(null, DatabaseSelection.ShowSwitchName);

        Assert.Equal(0, exitCode);
        Assert.Contains($"Database: utviklingsdatabasen ({DevelopmentDatabase})", output);
        Assert.False(Directory.Exists(Path.GetDirectoryName(DevelopmentDatabase)), "--show-database must not create anything.");
    }

    private void AssertTheOrdinaryFolderIsUntouched()
    {
        Assert.Equal([OrdinaryDatabase], Directory.GetFileSystemEntries(OrdinaryFolder));
        Assert.Equal(OwnData, File.ReadAllBytes(OrdinaryDatabase));
    }

    private Process Start(string? databasePath, params string[] args)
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
        start.Environment["USERPROFILE"] = _profile;
        if (databasePath != null)
        {
            start.Environment["Database__Path"] = databasePath;
        }

        return Process.Start(start)!;
    }

    private async Task<(int ExitCode, string Output)> RunAsync(string? databasePath, params string[] args)
    {
        using var program = Start(databasePath, args);
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            var output = program.StandardOutput.ReadToEndAsync(timeout.Token);
            var errors = program.StandardError.ReadToEndAsync(timeout.Token);
            await program.WaitForExitAsync(timeout.Token);

            return (program.ExitCode, await output + await errors);
        }
        finally
        {
            await StopAsync(program);
        }
    }

    private static async Task<string> ReadUntilAsync(Process program, string expected)
    {
        var output = new StringBuilder();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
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

    private static async Task StopAsync(Process program)
    {
        if (!program.HasExited)
        {
            program.Kill(entireProcessTree: true);
        }

        await program.WaitForExitAsync();
    }
}
