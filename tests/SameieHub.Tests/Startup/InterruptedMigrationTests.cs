using System.Diagnostics;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SameieHub.Infrastructure;
using SameieHub.Infrastructure.Persistence;
using SameieHub.Tests.Infrastructure;
using SameieHub.Web.Hosting;
using static SameieHub.Tests.Infrastructure.MigrationLockTestData;
using static SameieHub.Tests.Startup.ProgramProcess;

namespace SameieHub.Tests.Startup;

/// <summary>
/// Real processes: the built program is killed while it upgrades a temporary version 1 database with made-up data, and is
/// then started again.
/// </summary>
public class InterruptedMigrationTests : IAsyncLifetime
{
    private const string Running = "SameieHub is running on";
    private const string Listening = "Now listening on";

    /// <summary>Made-up readings, so that the upgrade takes long enough to be interrupted.</summary>
    private const string ManyReadings =
        "WITH RECURSIVE n(i) AS (SELECT 1 UNION ALL SELECT i + 1 FROM n WHERE i < 100000) "
        + "INSERT INTO MeterReadings (MeterId, ReadAt, Kwh, RegisteredAt, UpdatedAt, Notes) "
        + "SELECT 1, datetime('2001-01-01', '+' || i || ' minutes'), i || '.0', '2001-01-01 00:00:00', '2001-01-01 00:00:00', 'Fiktiv' FROM n";

    private readonly string _profile = Path.Combine(Path.GetTempPath(), "SameieHubProfileTests", Guid.NewGuid().ToString());
    private SqliteTestDatabase _database = null!;
    private Dictionary<string, string> _columns = null!;
    private List<string> _before = null!;

    public async Task InitializeAsync()
    {
        Directory.CreateDirectory(Path.Combine(_profile, "AppData", "Local"));
        _database = await CreateV1DatabaseAsync();
        await _database.ExecuteSqlAsync(ManyReadings);
        _columns = await V1UpgradeTests.ReadColumnsAsync(_database);
        _before = await ReadRowsAsync();
        SqliteConnection.ClearAllPools();
    }

    public async Task DisposeAsync()
    {
        await _database.DisposeAsync();
        TestLinks.DeleteFolder(_profile);
    }

    private Task<List<string>> ReadRowsAsync() => V1UpgradeTests.ReadRowsAsync(_database.QueryTextAsync, _columns);

    private Process StartWindowsProgram() => Start(_profile, _database.DatabasePath, "--windows-host", "--unattended", "--urls", "http://127.0.0.1:0");

    private async Task<SqliteConnection> OpenAsync()
    {
        var connection = new SqliteConnection($"Data Source={_database.DatabasePath};Mode=ReadWrite;Pooling=False;Default Timeout=1");
        await connection.OpenAsync();

        return connection;
    }

    private static async Task<object?> ExecuteAsync(SqliteConnection connection, string sql)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        return await command.ExecuteScalarAsync();
    }

    /// <summary>
    /// One connection is kept open while waiting. Opening and closing the database again and again would make SQLite tidy
    /// away its side files under the program's feet, which no real use does at that rate.
    /// </summary>
    private async Task WaitForLockRowAsync(Func<Process> start, Func<Process, SqliteConnection, Task> whenSeen)
    {
        await using var watcher = await OpenAsync();
        await ExecuteAsync(watcher, "SELECT COUNT(*) FROM MeterReadings");
        using var program = start();
        try
        {
            var waited = Stopwatch.StartNew();
            while (!await HasLockRowAsync(watcher))
            {
                if (program.HasExited)
                {
                    Assert.Fail($"The program ended ({program.ExitCode}) before the lock row was seen:{Environment.NewLine}"
                        + await program.StandardOutput.ReadToEndAsync() + await program.StandardError.ReadToEndAsync());
                }

                Assert.True(waited.Elapsed < TimeSpan.FromSeconds(60), "The program never took the migration lock.");
                // Not Task.Delay: even its shortest wait on Windows is long enough for the whole migration.
                Thread.Yield();
            }

            await whenSeen(program, watcher);
        }
        finally
        {
            await StopAsync(program);
        }
    }

    private static async Task<bool> HasLockRowAsync(SqliteConnection connection)
    {
        try
        {
            return Convert.ToInt64(await ExecuteAsync(connection, "SELECT COUNT(*) FROM __EFMigrationsLock")) == 1;
        }
        catch (SqliteException)
        {
            // The table is not there yet, or the program is writing just now.
            return false;
        }
    }

    /// <summary>
    /// Right after a process has been killed, Windows can still be letting go of its view of the database's shared memory
    /// file, and SQLite then answers with an I/O error (seen on the build server). The check waits for that to pass.
    /// </summary>
    private async Task WaitUntilReadableAsync()
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                await using var connection = await OpenAsync();
                await ExecuteAsync(connection, "SELECT COUNT(*) FROM MeterReadings");

                return;
            }
            catch (SqliteException exception) when (exception.SqliteErrorCode == 10)
            {
                Assert.True(waited.Elapsed < TimeSpan.FromSeconds(30),
                    $"The database could not be read after the program was killed: {exception.Message} ({exception.SqliteExtendedErrorCode}).");
                await Task.Delay(200);
            }
        }
    }

    /// <summary>
    /// A killed process can have ended while its single instance lock still counts as held for a moment, and the next
    /// start then answers that SameieHub is already running. The tests are about the migration lock, so they wait for that
    /// to pass.
    /// </summary>
    private async Task WaitUntilNoInstanceHoldsTheDatabaseAsync()
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            using (var free = InstanceLock.TryAcquire(InstanceLock.PathFor(_database.DatabasePath)))
            {
                if (free != null)
                {
                    return;
                }
            }

            Assert.True(waited.Elapsed < TimeSpan.FromSeconds(30), "The instance lock was still held after the program was killed.");
            await Task.Delay(100);
        }
    }

    private async Task AssertUpgradedWithEveryRowAsync()
    {
        await WaitUntilReadableAsync();
        Assert.Equal(_before, await ReadRowsAsync());
        Assert.Equal(_database.GetKnownMigrations(), await _database.GetAppliedMigrationsAsync());
        Assert.Equal("0", await LockRowsAsync(_database));
        Assert.Equal("ok", await _database.QueryTextAsync("PRAGMA integrity_check"));
    }

    /// <summary>The program is held inside its migration, so that it is certainly running and then certainly interrupted.</summary>
    [Fact]
    public async Task AProgramKilledInTheMiddleOfAMigration_LeavesALockThatTheNextStartRemoves()
    {
        await WaitForLockRowAsync(StartWindowsProgram, async (program, watcher) =>
        {
            // Tried once, without waiting: waiting would let the program finish first. When SQLite says busy, the program
            // is already writing and keeps others out by itself.
            var result = SQLitePCL.raw.sqlite3_exec(watcher.Handle, "BEGIN IMMEDIATE");
            Assert.Contains(result, new[] { SQLitePCL.raw.SQLITE_OK, SQLitePCL.raw.SQLITE_BUSY });

            // While it lives, another start is told so and does not touch the lock.
            var exception = await Assert.ThrowsAsync<DatabaseUpgradeException>(UpgradeFromThisProcessAsync);
            Assert.Equal(DatabaseUpgradeFailure.OtherProgramMigrating, exception.Reason);

            await StopAsync(program);
        });

        // Nothing of the interrupted migration is left, only the lock row.
        await WaitUntilReadableAsync();
        Assert.Equal(V1UpgradeTests.V1Migrations, await _database.GetAppliedMigrationsAsync());
        Assert.Equal("1", await LockRowsAsync(_database));
        Assert.Equal(_before, await ReadRowsAsync());
        SqliteConnection.ClearAllPools();
        await WaitUntilNoInstanceHoldsTheDatabaseAsync();

        using var next = StartWindowsProgram();
        try
        {
            var output = await ReadUntilAsync(next, Running);
            Assert.Contains("migration lock left over from a SameieHub program", output);
        }
        finally
        {
            await StopAsync(next);
        }

        await AssertUpgradedWithEveryRowAsync();
    }

    /// <summary>
    /// Killed while it works, at different points. Wherever in the upgrade the process was, the next start either succeeds,
    /// or, if it was killed before it could record its lock, refuses and succeeds after the controlled removal.
    /// </summary>
    [Theory]
    [InlineData(0)]
    [InlineData(50)]
    [InlineData(300)]
    public async Task AProgramKilledWhileItUpgrades_CanBeStartedAgain(int millisecondsAfterTheLock)
    {
        await WaitForLockRowAsync(StartWindowsProgram, async (program, _) =>
        {
            await Task.Delay(millisecondsAfterTheLock);
            await StopAsync(program);
        });

        if (!await TryStartAsync())
        {
            Assert.Equal(0, millisecondsAfterTheLock);
            await RemoveTheLockOnRequestAsync();
            Assert.True(await TryStartAsync());
        }

        await AssertUpgradedWithEveryRowAsync();
    }

    [Fact]
    public async Task ALockOfUnknownOrigin_StopsTheProgramUntilAPersonAsksForItToBeRemoved()
    {
        await LeaveLockRowAsync(_database);
        SqliteConnection.ClearAllPools();

        Assert.False(await TryStartAsync());
        Assert.Equal("1", await LockRowsAsync(_database));
        Assert.Equal(_before, await ReadRowsAsync());
        SqliteConnection.ClearAllPools();

        await RemoveTheLockOnRequestAsync();
        Assert.True(await TryStartAsync());

        await AssertUpgradedWithEveryRowAsync();
    }

    [Fact]
    public async Task AnInvalidMigrationTime_StopsTheStartWithoutTouchingTheDatabase()
    {
        var before = await File.ReadAllBytesAsync(_database.DatabasePath);

        var (exitCode, output) = await RunToEndAsync("--windows-host", "--unattended", "--Database:MigrationTimeoutMinutes=0");

        Assert.Equal(1, exitCode);
        Assert.Contains("MigrationTimeoutMinutes", output);
        Assert.Equal(before, await File.ReadAllBytesAsync(_database.DatabasePath));
        Assert.False(File.Exists(MigrationFileLock.PathFor(_database.DatabasePath)));
    }

    [Fact]
    public async Task TwoProgramsStartedTogether_BothStartAndUpgradeOnce()
    {
        using var first = Start(_profile, _database.DatabasePath, "--urls", "http://127.0.0.1:0");
        using var second = Start(_profile, _database.DatabasePath, "--urls", "http://127.0.0.1:0");
        try
        {
            await Task.WhenAll(ReadUntilAsync(first, Listening), ReadUntilAsync(second, Listening));
        }
        finally
        {
            await StopAsync(first);
            await StopAsync(second);
        }

        await AssertUpgradedWithEveryRowAsync();
    }

    /// <summary>Starts the Windows program and ends it again.</summary>
    /// <returns>False when it refused because the lock is of unknown origin. Any other end fails the test.</returns>
    private async Task<bool> TryStartAsync()
    {
        await WaitUntilNoInstanceHoldsTheDatabaseAsync();
        using var program = StartWindowsProgram();
        var output = new StringBuilder();
        using var timeout = new CancellationTokenSource(TimeSpan.FromSeconds(60));
        try
        {
            while (await program.StandardOutput.ReadLineAsync(timeout.Token) is { } line)
            {
                output.AppendLine(line);
                if (line.Contains(Running))
                {
                    return true;
                }
            }
        }
        finally
        {
            await StopAsync(program);
        }

        // The whole output is shown, so another reason for refusing can be seen where the test runs.
        Assert.True(output.ToString().Contains("MigrationLockOfUnknownOrigin"), output.ToString());

        return false;
    }

    private async Task RemoveTheLockOnRequestAsync()
    {
        await WaitUntilReadableAsync();
        var (exitCode, output) = await RunToEndAsync("--windows-host", "--unattended", "--remove-migration-lock");

        Assert.True(exitCode == 0, output);
        Assert.Equal("0", await LockRowsAsync(_database));
        SqliteConnection.ClearAllPools();
    }

    private async Task<(int ExitCode, string Output)> RunToEndAsync(params string[] args)
    {
        using var program = Start(_profile, _database.DatabasePath, args);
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

    private async Task UpgradeFromThisProcessAsync()
    {
        await using var provider = new ServiceCollection().AddSameieHubInfrastructure(_database.DatabasePath).BuildServiceProvider();
        var factory = provider.GetRequiredService<IDbContextFactory<SameieHubDbContext>>();
        var limits = MigrationLimits.Default with { WaitForOtherProgram = TimeSpan.FromMilliseconds(200) };
        await new DatabaseUpgrader(_database.DatabasePath, factory, _database.Clock, NullLogger<DatabaseUpgrader>.Instance, limits).UpgradeAsync();
    }
}
