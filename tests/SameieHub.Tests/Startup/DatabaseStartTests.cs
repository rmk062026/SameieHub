using System.Diagnostics;
using System.Text;
using Microsoft.Data.Sqlite;
using SameieHub.Tests.Infrastructure;
using SameieHub.Web.Hosting;
using static SameieHub.Tests.Startup.ProgramProcess;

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

    /// <summary>
    /// The program was killed, so SQLite may have to finish or undo its last write. A read-only connection cannot do that.
    /// Windows frees the files of a killed process a little later than it reports the process as ended, and SQLite's recovery
    /// needs the -wal and -shm files for itself. The read therefore starts only when the files can be opened exclusively.
    /// </summary>
    private static async Task<string?> ReadKilledDatabaseAsync(string path, string sql)
    {
        await WaitUntilTheFilesAreFreeAsync(path);

        try
        {
            await using var connection = new SqliteConnection($"Data Source={path};Mode=ReadWrite;Pooling=False");
            await connection.OpenAsync();
            await using var command = connection.CreateCommand();
            command.CommandText = sql;

            return (await command.ExecuteScalarAsync())?.ToString();
        }
        catch (SqliteException exception)
        {
            var files = string.Join(", ", Directory.GetFiles(Path.GetDirectoryName(path)!).Select(file => $"{Path.GetFileName(file)} ({new FileInfo(file).Length} bytes)"));
            throw new InvalidOperationException(
                $"SQLite could not read the killed database: error {exception.SqliteErrorCode}, extended error {exception.SqliteExtendedErrorCode}. Files: {files}.",
                exception);
        }
    }

    private static async Task WaitUntilTheFilesAreFreeAsync(string path)
    {
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(30));
        foreach (var file in new[] { path, path + "-wal", path + "-shm" })
        {
            while (File.Exists(file) && !CanBeOpenedExclusively(file))
            {
                await Task.Delay(20, timeout.Token);
            }
        }
    }

    private static bool CanBeOpenedExclusively(string file)
    {
        try
        {
            using var stream = new FileStream(file, FileMode.Open, FileAccess.Read, FileShare.None);

            return true;
        }
        catch (IOException)
        {
            return false;
        }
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
        return ProgramProcess.Start(_profile, databasePath, args);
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
}
