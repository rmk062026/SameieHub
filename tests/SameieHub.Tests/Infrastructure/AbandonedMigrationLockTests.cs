using System.Data.Common;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SameieHub.Infrastructure;
using SameieHub.Infrastructure.Persistence;
using SameieHub.Infrastructure.Restore;
using static SameieHub.Tests.Infrastructure.MigrationLockTestData;

namespace SameieHub.Tests.Infrastructure;

/// <summary>
/// A lock row that EF Core left behind because a program was killed while it migrated, and the cases where such a row must
/// not be removed. Temporary SQLite databases with made-up data only.
/// </summary>
public class AbandonedMigrationLockTests
{
    /// <summary>Long enough for any machine, and short enough to show that a start is not waiting for ever.</summary>
    private static readonly TimeSpan Patience = TimeSpan.FromSeconds(60);

    private static readonly MigrationLimits ShortLimits = new(TimeSpan.FromMilliseconds(300), TimeSpan.FromSeconds(30));

    private static async Task CompletesAsync(Task task)
    {
        Assert.True(await Task.WhenAny(task, Task.Delay(Patience)) == task, "The start was still waiting for the abandoned migration lock.");
        await task;
    }

    private static async Task<DatabaseUpgradeException> UpgradeIsRefusedAsync(SqliteTestDatabase database, MigrationLimits limits)
    {
        var upgrade = Task.Run(() => UpgradeAsync(database, limits));
        Assert.True(await Task.WhenAny(upgrade, Task.Delay(Patience)) == upgrade, "The start was still waiting.");

        return await Assert.ThrowsAsync<DatabaseUpgradeException>(() => upgrade);
    }

    private static Task UpgradeAsync(SqliteTestDatabase database, MigrationLimits limits)
    {
        return WithUpgraderAsync(database, limits, async upgrader =>
        {
            await upgrader.UpgradeAsync();

            return true;
        });
    }

    private static async Task<T> WithUpgraderAsync<T>(SqliteTestDatabase database, MigrationLimits limits, Func<DatabaseUpgrader, Task<T>> use)
    {
        await using var provider = new ServiceCollection().AddSameieHubInfrastructure(database.DatabasePath).BuildServiceProvider();
        var factory = provider.GetRequiredService<IDbContextFactory<SameieHubDbContext>>();

        return await use(new DatabaseUpgrader(database.DatabasePath, factory, database.Clock, NullLogger<DatabaseUpgrader>.Instance, limits));
    }

    private static async Task<SqliteConnection> OpenOtherProgramAsync(SqliteTestDatabase database, params string[] statements)
    {
        var connection = new SqliteConnection($"Data Source={database.DatabasePath};Pooling=False");
        await connection.OpenAsync();
        foreach (var sql in statements)
        {
            await using var command = connection.CreateCommand();
            command.CommandText = sql;
            await command.ExecuteScalarAsync();
        }

        return connection;
    }

    private static string[] BackupsOf(SqliteTestDatabase database)
    {
        var folder = Path.Combine(Path.GetDirectoryName(database.DatabasePath)!, DatabaseUpgrader.BackupFolderName);

        return Directory.Exists(folder) ? Directory.GetFiles(folder) : [];
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheWindowsStart_RemovesAnAbandonedLockAndKeepsEveryRow(bool needsUpgrade)
    {
        await using var database = await CreateV1DatabaseAsync();
        var columns = await V1UpgradeTests.ReadColumnsAsync(database);
        if (!needsUpgrade)
        {
            await database.UpgradeAsync();
        }

        var before = await V1UpgradeTests.ReadRowsAsync(database.QueryTextAsync, columns);
        await LeaveOwnLockRowAsync(database);

        await CompletesAsync(Task.Run(() => database.UpgradeAsync()));

        Assert.Equal(before, await V1UpgradeTests.ReadRowsAsync(database.QueryTextAsync, columns));
        Assert.Equal(database.GetKnownMigrations(), await database.GetAppliedMigrationsAsync());
        Assert.Equal("0", await LockRowsAsync(database));
    }

    [Fact]
    public async Task TheDevelopmentStart_RemovesAnAbandonedLock()
    {
        await using var database = await CreateV1DatabaseAsync();
        await LeaveOwnLockRowAsync(database);

        await CompletesAsync(Task.Run(() => database.MigrateToLatestAsync()));

        Assert.Equal(database.GetKnownMigrations(), await database.GetAppliedMigrationsAsync());
        Assert.Equal("0", await LockRowsAsync(database));
    }

    [Fact]
    public async Task RepeatedStartsAfterARecovery_ChangeNothingAndMakeNoMoreBackups()
    {
        await using var database = await CreateV1DatabaseAsync();
        var columns = await V1UpgradeTests.ReadColumnsAsync(database);
        var before = await V1UpgradeTests.ReadRowsAsync(database.QueryTextAsync, columns);
        await LeaveOwnLockRowAsync(database);

        for (var start = 0; start < 3; start++)
        {
            await CompletesAsync(Task.Run(() => database.UpgradeAsync()));
            database.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        Assert.Single(BackupsOf(database));
        Assert.Equal(before, await V1UpgradeTests.ReadRowsAsync(database.QueryTextAsync, columns));
        Assert.Equal("0", await LockRowsAsync(database));
    }

    [Fact]
    public async Task TwoStartsAtTheSameTime_BothSucceedAndTheDatabaseIsUpgradedOnce()
    {
        await using var database = await CreateV1DatabaseAsync();
        var columns = await V1UpgradeTests.ReadColumnsAsync(database);
        var before = await V1UpgradeTests.ReadRowsAsync(database.QueryTextAsync, columns);
        await LeaveOwnLockRowAsync(database);

        await CompletesAsync(Task.WhenAll(
            Task.Run(() => UpgradeAsync(database, MigrationLimits.Default)),
            Task.Run(() => UpgradeAsync(database, MigrationLimits.Default))));

        Assert.Single(BackupsOf(database));
        Assert.Equal(before, await V1UpgradeTests.ReadRowsAsync(database.QueryTextAsync, columns));
        Assert.Equal(database.GetKnownMigrations(), await database.GetAppliedMigrationsAsync());
    }

    [Fact]
    public async Task WhileAnotherSameieHubProgramMigrates_TheStartIsRefusedAndNothingIsTouched()
    {
        await using var database = await CreateV1DatabaseAsync();
        await LeaveLockRowAsync(database);
        using var other = await MigrationFileLock.AcquireAsync(database.DatabasePath, TimeSpan.Zero);

        var exception = await UpgradeIsRefusedAsync(database, ShortLimits);

        Assert.Equal(DatabaseUpgradeFailure.OtherProgramMigrating, exception.Reason);
        Assert.Empty(BackupsOf(database));
        Assert.Equal("1", await LockRowsAsync(database));
        Assert.Equal(V1UpgradeTests.V1Migrations, await database.GetAppliedMigrationsAsync());
    }

    /// <summary>Even a row that is SameieHub's own is not deleted while something else uses the database.</summary>
    [Theory]
    [InlineData("BEGIN IMMEDIATE")]
    [InlineData("BEGIN", "SELECT COUNT(*) FROM MeterReadings")]
    [InlineData("SELECT COUNT(*) FROM MeterReadings")]
    public async Task WhileAnotherProgramUsesTheDatabase_TheLockRowIsNotRemoved(params string[] statements)
    {
        await using var database = await CreateV1DatabaseAsync();
        var columns = await V1UpgradeTests.ReadColumnsAsync(database);
        var before = await V1UpgradeTests.ReadRowsAsync(database.QueryTextAsync, columns);
        await LeaveOwnLockRowAsync(database);
        SqliteConnection.ClearAllPools();

        DatabaseUpgradeException exception;
        await using (await OpenOtherProgramAsync(database, statements))
        {
            exception = await UpgradeIsRefusedAsync(database, ShortLimits);
        }

        Assert.Equal(DatabaseUpgradeFailure.DatabaseInUse, exception.Reason);
        Assert.True(File.Exists(exception.BackupPath));
        Assert.Equal("1", await LockRowsAsync(database));
        Assert.Equal(V1UpgradeTests.V1Migrations, await database.GetAppliedMigrationsAsync());
        Assert.Equal(before, await V1UpgradeTests.ReadRowsAsync(database.QueryTextAsync, columns));
    }

    /// <summary>No record at all, or the record of an earlier row: either way SameieHub cannot know who holds this one.</summary>
    [Theory]
    [InlineData(null, "WAL")]
    [InlineData(null, "DELETE")]
    [InlineData("2026-11-30 07:00:00+00:00", "WAL")]
    [InlineData("2026-11-30 07:00:00+00:00", "DELETE")]
    public async Task ALockRowOfUnknownOrigin_IsNeverRemovedAutomatically(string? recorded, string journalMode)
    {
        await using var database = await CreateV1DatabaseAsync();
        await database.ExecuteSqlAsync($"PRAGMA journal_mode = {journalMode}");
        var columns = await V1UpgradeTests.ReadColumnsAsync(database);
        var before = await V1UpgradeTests.ReadRowsAsync(database.QueryTextAsync, columns);
        await LeaveLockRowAsync(database);
        if (recorded != null)
        {
            await RecordAsync(database, recorded);
        }

        for (var start = 0; start < 2; start++)
        {
            var exception = await UpgradeIsRefusedAsync(database, ShortLimits);
            Assert.Equal(DatabaseUpgradeFailure.LockOfUnknownOrigin, exception.Reason);
            Assert.True(File.Exists(exception.BackupPath));
            database.Clock.Advance(TimeSpan.FromMinutes(1));
        }

        var development = await Assert.ThrowsAsync<MigrationBlockedException>(() => database.MigrateToLatestAsync());

        Assert.Equal(MigrationBlock.LockOfUnknownOrigin, development.Reason);
        Assert.Equal(LockRowTimestamp, await database.QueryTextAsync("SELECT Timestamp FROM __EFMigrationsLock"));
        Assert.Equal(V1UpgradeTests.V1Migrations, await database.GetAppliedMigrationsAsync());
        Assert.Equal(before, await V1UpgradeTests.ReadRowsAsync(database.QueryTextAsync, columns));
    }

    /// <summary>
    /// A real EF Core migration by a program without SameieHub's protection, paused right after it took its lock. In a
    /// database without WAL, SQLite sees nothing of it, however long one waits.
    /// </summary>
    [Theory]
    [InlineData("WAL", true)]
    [InlineData("WAL", false)]
    [InlineData("DELETE", true)]
    [InlineData("DELETE", false)]
    public async Task TheLockOfALivingForeignMigration_IsLeftAloneAndThatMigrationFinishes(string journalMode, bool pooling)
    {
        await using var database = await CreateV1DatabaseAsync();
        await database.ExecuteSqlAsync($"PRAGMA journal_mode = {journalMode}");
        SqliteConnection.ClearAllPools();
        var pause = new PauseAfterTheLock();
        var options = new DbContextOptionsBuilder<SameieHubDbContext>()
            .UseSqlite($"Data Source={database.DatabasePath};Pooling={pooling}")
            .AddInterceptors(pause)
            .Options;
        await using var foreign = new SameieHubDbContext(options);
        var migration = Task.Run(() => foreign.Database.MigrateAsync());
        await pause.Reached.Task.WaitAsync(Patience);

        var exception = await UpgradeIsRefusedAsync(database, ShortLimits);
        pause.Continue.SetResult();
        await CompletesAsync(migration);

        // In WAL the open connection of the other program may be noticed first. Either way nothing is removed.
        Assert.Contains(exception.Reason, new[] { DatabaseUpgradeFailure.LockOfUnknownOrigin, DatabaseUpgradeFailure.DatabaseInUse });
        Assert.Equal(database.GetKnownMigrations(), await database.GetAppliedMigrationsAsync());
    }

    /// <summary>If a new version of EF Core words its command differently, this fails.</summary>
    [Fact]
    public async Task AMigration_RecordsTheLockRowItTook()
    {
        await using var database = await CreateV1DatabaseAsync();

        await database.MigrateToLatestAsync();

        using var fileLock = await MigrationFileLock.AcquireAsync(database.DatabasePath, TimeSpan.Zero);
        Assert.Matches(@"^\d{4}-\d{2}-\d{2} \d{2}:\d{2}:\d{2}(\.\d+)?\+00:00$", fileLock.ReadRecordedLockRow());
    }

    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task TheControlledRemoval_BacksUpFirstAndThenRemovesTheRow(bool needsUpgrade)
    {
        await using var database = await CreateV1DatabaseAsync();
        var columns = await V1UpgradeTests.ReadColumnsAsync(database);
        if (!needsUpgrade)
        {
            await database.UpgradeAsync();
        }

        var before = await V1UpgradeTests.ReadRowsAsync(database.QueryTextAsync, columns);
        var migrations = await database.GetAppliedMigrationsAsync();
        await LeaveLockRowAsync(database);
        database.Clock.Advance(TimeSpan.FromMinutes(1));

        var backup = await WithUpgraderAsync(database, ShortLimits, upgrader => upgrader.RemoveMigrationLockAsync());

        Assert.StartsWith(DatabaseUpgrader.LockRemovalBackupPrefix, Path.GetFileName(backup));
        Assert.Equal(before, await V1UpgradeTests.ReadRowsAsync(sql => DatabaseTestFiles.ScalarAsync(backup!, sql), columns));
        Assert.Equal("0", await LockRowsAsync(database));
        Assert.Equal(migrations, await database.GetAppliedMigrationsAsync());
        Assert.Equal(before, await V1UpgradeTests.ReadRowsAsync(database.QueryTextAsync, columns));
        Assert.Null(await WithUpgraderAsync(database, ShortLimits, upgrader => upgrader.RemoveMigrationLockAsync()));
    }

    [Fact]
    public async Task TheControlledRemoval_IsRefusedWhileTheDatabaseIsBeingWritten()
    {
        await using var database = await CreateV1DatabaseAsync();
        await LeaveLockRowAsync(database);
        SqliteConnection.ClearAllPools();

        DatabaseUpgradeException exception;
        await using (await OpenOtherProgramAsync(database, "BEGIN IMMEDIATE"))
        {
            exception = await Assert.ThrowsAsync<DatabaseUpgradeException>(
                () => WithUpgraderAsync(database, ShortLimits, upgrader => upgrader.RemoveMigrationLockAsync()));
        }

        Assert.Equal(DatabaseUpgradeFailure.DatabaseInUse, exception.Reason);
        Assert.Equal("1", await LockRowsAsync(database));
    }

    [Fact]
    public async Task DatabasesThatDifferOnlyInTheirExtension_HaveTheirOwnLocks()
    {
        var folder = Path.Combine(Path.GetTempPath(), "SameieHubLockNameTests", Guid.NewGuid().ToString());
        try
        {
            var first = Path.Combine(folder, "sameiehub.db");
            var second = Path.Combine(folder, "sameiehub.sqlite");
            using var firstLock = await MigrationFileLock.AcquireAsync(first, TimeSpan.Zero);
            using var secondLock = await MigrationFileLock.AcquireAsync(second, TimeSpan.Zero);
            firstLock.RecordLockRow("first");
            secondLock.RecordLockRow("second");

            Assert.NotEqual(MigrationFileLock.PathFor(first), MigrationFileLock.PathFor(second));
            Assert.Equal("first", firstLock.ReadRecordedLockRow());
            Assert.Equal("second", secondLock.ReadRecordedLockRow());
        }
        finally
        {
            Directory.Delete(folder, recursive: true);
        }
    }

    [Theory]
    [InlineData(null, 5)]
    [InlineData("", 5)]
    [InlineData("1", 1)]
    [InlineData("240", 240)]
    public void TheMigrationTime_CanBeChosenWithinItsBounds(string? setting, int minutes)
    {
        Assert.Equal(TimeSpan.FromMinutes(minutes), MigrationLimits.FromMinutes(setting)!.Migration);
    }

    [Theory]
    [InlineData("0")]
    [InlineData("-1")]
    [InlineData("241")]
    [InlineData("1.5")]
    [InlineData("99999999999")]
    [InlineData("uendelig")]
    public void AMigrationTimeThatWouldBeWrongOrEndless_IsNotAccepted(string setting)
    {
        Assert.Null(MigrationLimits.FromMinutes(setting));
    }

    private sealed class PauseAfterTheLock : DbCommandInterceptor
    {
        public TaskCompletionSource Reached { get; } = new();

        public TaskCompletionSource Continue { get; } = new();

        public override async ValueTask<object?> ScalarExecutedAsync(
            DbCommand command, CommandExecutedEventData eventData, object? result, CancellationToken cancellationToken = default)
        {
            if (command.CommandText.Contains("INSERT OR IGNORE INTO \"__EFMigrationsLock\""))
            {
                Reached.TrySetResult();
                await Continue.Task;
            }

            return result;
        }
    }

    [Fact]
    public async Task AMigrationThatDoesNotFinishInTime_IsCancelledAndTheDatabaseIsAsItWas()
    {
        await using var database = await CreateV1DatabaseAsync();
        var columns = await V1UpgradeTests.ReadColumnsAsync(database);
        var before = await V1UpgradeTests.ReadRowsAsync(database.QueryTextAsync, columns);

        var exception = await UpgradeIsRefusedAsync(database, ShortLimits with { Migration = TimeSpan.Zero });

        Assert.Equal(DatabaseUpgradeFailure.MigrationTimedOut, exception.Reason);
        Assert.True(File.Exists(exception.BackupPath));
        Assert.Equal(V1UpgradeTests.V1Migrations, await database.GetAppliedMigrationsAsync());
        Assert.Equal(before, await V1UpgradeTests.ReadRowsAsync(database.QueryTextAsync, columns));
    }

    /// <summary>EF Core itself waits for its lock row without any limit, but it does stop when it is cancelled.</summary>
    [Fact]
    public async Task EfCoresOwnWaitForTheLockRow_EndsAtTheTimeLimit()
    {
        await using var database = await CreateV1DatabaseAsync();
        await LeaveLockRowAsync(database);
        await using var provider = new ServiceCollection().AddSameieHubInfrastructure(database.DatabasePath).BuildServiceProvider();
        await using var context = await provider.GetRequiredService<IDbContextFactory<SameieHubDbContext>>().CreateDbContextAsync();
        var limits = ShortLimits with { Migration = TimeSpan.FromSeconds(3) };

        var wait = Task.Run(() => limits.RunAsync(token => context.Database.MigrateAsync(token)));
        Assert.True(await Task.WhenAny(wait, Task.Delay(Patience)) == wait, "EF Core did not stop waiting.");
        var exception = await Assert.ThrowsAsync<MigrationBlockedException>(() => wait);

        Assert.Equal(MigrationBlock.TimedOut, exception.Reason);
        Assert.Equal("1", await LockRowsAsync(database));
    }

    [Fact]
    public async Task ACancellationFromTheCaller_IsNotReportedAsATimeLimit()
    {
        using var caller = new CancellationTokenSource(TimeSpan.FromMilliseconds(100));

        await Assert.ThrowsAnyAsync<OperationCanceledException>(
            () => MigrationLimits.Default.RunAsync(token => Task.Delay(Timeout.Infinite, token), caller.Token));
    }

    [Fact]
    public async Task AMigrationThatFailsAfterARecovery_LeavesNoLockAndCanBeRunAgain()
    {
        await using var database = await CreateV1DatabaseAsync();
        var columns = await V1UpgradeTests.ReadColumnsAsync(database);
        var before = await V1UpgradeTests.ReadRowsAsync(database.QueryTextAsync, columns);
        await LeaveOwnLockRowAsync(database);
        await database.ExecuteSqlAsync("CREATE TABLE MeterReadingRevisions (InTheWay INTEGER)");

        var exception = await UpgradeIsRefusedAsync(database, ShortLimits);

        Assert.Equal(DatabaseUpgradeFailure.MigrationFailed, exception.Reason);
        Assert.Equal("0", await LockRowsAsync(database));
        Assert.Equal(before, await V1UpgradeTests.ReadRowsAsync(database.QueryTextAsync, columns));

        await database.ExecuteSqlAsync("DROP TABLE MeterReadingRevisions");
        database.Clock.Advance(TimeSpan.FromMinutes(1));
        // Also shows that the file lock was released after the failure.
        await CompletesAsync(Task.Run(() => UpgradeAsync(database, ShortLimits)));

        Assert.Equal(before, await V1UpgradeTests.ReadRowsAsync(database.QueryTextAsync, columns));
        Assert.Equal(database.GetKnownMigrations(), await database.GetAppliedMigrationsAsync());
    }

    /// <summary>A backup taken after a killed migration carries the lock row. The restored database must not.</summary>
    [Theory]
    [InlineData(true)]
    [InlineData(false)]
    public async Task ARestoredBackupWithALockRow_DoesNotMakeTheNextStartWait(bool olderBackup)
    {
        await using var backup = await CreateV1DatabaseAsync();
        var columns = await V1UpgradeTests.ReadColumnsAsync(backup);
        if (!olderBackup)
        {
            await backup.UpgradeAsync();
        }

        var expected = await V1UpgradeTests.ReadRowsAsync(backup.QueryTextAsync, columns);
        await LeaveLockRowAsync(backup);
        await backup.StopForResetAsync();

        await using var live = await SqliteTestDatabase.CreateAsync();
        await live.StopForResetAsync();
        var restore = new SqliteDatabaseRestore(live.DatabasePath, live.Clock, NullLogger<SqliteDatabaseRestore>.Instance);

        await CompletesAsync(Task.Run(() => restore.PrepareAsync(backup.DatabasePath)));
        Assert.Equal(RestoreOutcomeKind.Applied, restore.ApplyPendingRestore().Kind);

        Assert.Equal(expected, await V1UpgradeTests.ReadRowsAsync(live.QueryTextAsync, columns));
        // An upgraded backup has an empty lock table again, a current one has none until the next start.
        var hasTable = await live.QueryTextAsync("SELECT COUNT(*) FROM sqlite_master WHERE name = '__EFMigrationsLock'") == "1";
        Assert.Equal("0", hasTable ? await LockRowsAsync(live) : "0");
        SqliteConnection.ClearAllPools();
        await CompletesAsync(Task.Run(() => UpgradeAsync(live, MigrationLimits.Default)));
        Assert.Equal(expected, await V1UpgradeTests.ReadRowsAsync(live.QueryTextAsync, columns));
        // The backup file itself is only read.
        Assert.Equal("1", await LockRowsAsync(backup));
    }
}
