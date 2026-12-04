using System.Diagnostics;
using Microsoft.Data.Sqlite;
using Microsoft.Extensions.Logging;

namespace SameieHub.Infrastructure.Persistence;

/// <summary>How long a start may wait or work before it gives up with a message.</summary>
/// <param name="WaitForOtherProgram">How long to wait while another SameieHub program migrates the same database.</param>
/// <param name="ObserveLeftOverLock">How long a lock row of EF Core must stay unchanged before it can be seen as left over.</param>
/// <param name="Migration">
/// When the migration is cancelled, including any wait inside EF Core. A statement that is already running is not
/// interrupted: the limit takes effect before the next one.
/// </param>
public sealed record MigrationLimits(TimeSpan WaitForOtherProgram, TimeSpan ObserveLeftOverLock, TimeSpan Migration)
{
    public static MigrationLimits Default { get; } = new(TimeSpan.FromSeconds(30), TimeSpan.FromSeconds(5), TimeSpan.FromMinutes(5));

    /// <exception cref="MigrationBlockedException">The migration did not finish in time. Its transaction is rolled back.</exception>
    public async Task RunAsync(Func<CancellationToken, Task> migrate, CancellationToken cancellationToken = default)
    {
        using var limit = CancellationTokenSource.CreateLinkedTokenSource(cancellationToken);
        limit.CancelAfter(Migration);

        try
        {
            await migrate(limit.Token);
        }
        catch (OperationCanceledException exception) when (!cancellationToken.IsCancellationRequested)
        {
            throw new MigrationBlockedException(MigrationBlock.TimedOut, exception);
        }
    }
}

public enum MigrationBlock
{
    /// <summary>Another SameieHub program is migrating the database right now.</summary>
    OtherProgramMigrating,

    /// <summary>There is a lock row, and it cannot be shown to be left over because something is using the database.</summary>
    DatabaseInUse,

    TimedOut
}

/// <summary>The database was not migrated, because it was not safe or took too long. The message holds no path or data.</summary>
public class MigrationBlockedException : Exception
{
    public MigrationBlockedException(MigrationBlock reason, Exception? innerException = null)
        : base($"The database was not migrated: {reason}.", innerException)
    {
        Reason = reason;
    }

    public MigrationBlock Reason { get; }
}

/// <summary>
/// Held by a SameieHub program while it migrates a database: an exclusive open of a file next to the database. Windows
/// releases it when the process ends, also when it is killed, so unlike EF Core's lock row it can never be left over.
/// The file itself stays and is never deleted.
/// </summary>
public sealed class MigrationFileLock : IDisposable
{
    private const int SharingViolation = 32;
    private const int LockViolation = 33;

    private static readonly TimeSpan PollInterval = TimeSpan.FromMilliseconds(100);

    private readonly FileStream _stream;

    private MigrationFileLock(FileStream stream)
    {
        _stream = stream;
    }

    public static string PathFor(string databasePath)
    {
        return Path.ChangeExtension(Path.GetFullPath(databasePath), ".migration-lock");
    }

    /// <exception cref="MigrationBlockedException">Another process still held the lock when the wait was over.</exception>
    public static async Task<MigrationFileLock> AcquireAsync(string databasePath, TimeSpan wait, CancellationToken cancellationToken = default)
    {
        var path = PathFor(databasePath);
        Directory.CreateDirectory(Path.GetDirectoryName(path)!);

        var waited = Stopwatch.StartNew();
        while (true)
        {
            try
            {
                return new MigrationFileLock(new FileStream(path, FileMode.OpenOrCreate, FileAccess.ReadWrite, FileShare.None));
            }
            catch (IOException exception) when ((exception.HResult & 0xFFFF) is SharingViolation or LockViolation)
            {
                if (waited.Elapsed >= wait)
                {
                    throw new MigrationBlockedException(MigrationBlock.OtherProgramMigrating, exception);
                }
            }

            await Task.Delay(PollInterval, cancellationToken);
        }
    }

    public void Dispose()
    {
        _stream.Dispose();
    }
}

/// <summary>
/// EF Core marks a running migration with a row in <c>__EFMigrationsLock</c> and removes it afterwards. A process that is
/// killed leaves the row behind, and every later migration then waits for it, also when nothing is pending.
/// </summary>
public static class LeftOverMigrationLock
{
    private const int Busy = 5;
    private const int Locked = 6;
    private const string FindTable = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = '__EFMigrationsLock'";
    private const string FindRow = "SELECT Timestamp FROM __EFMigrationsLock WHERE Id = 1";

    /// <summary>
    /// Removes the row when it is shown to be left over. The caller must hold the <see cref="MigrationFileLock"/>, which
    /// rules out other programs with this protection. Programs without it (an older SameieHub, the EF tools) are ruled
    /// out by two further conditions: the same row stays for the whole observation time, and SQLite then gives this
    /// connection the database exclusively, which fails while anything reads or writes it.
    /// </summary>
    /// <returns>True when a row was removed.</returns>
    /// <exception cref="MigrationBlockedException">The conditions are not met. The row is left as it is.</exception>
    public static async Task<bool> RemoveAsync(string databasePath, TimeSpan observation, ILogger logger, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(databasePath))
        {
            return false;
        }

        // Idle connections kept by this process would otherwise look like another user of the database.
        SqliteConnection.ClearAllPools();

        try
        {
            string? seen;
            await using (var connection = await OpenAsync(databasePath, cancellationToken))
            {
                seen = await ReadRowAsync(connection, cancellationToken);
            }

            if (seen == null)
            {
                return false;
            }

            logger.LogWarning("The database has a migration lock row. It is observed before anything is done with it.");
            await Task.Delay(observation, cancellationToken);

            await using var exclusive = await OpenAsync(databasePath, cancellationToken);
            await ExecuteAsync(exclusive, "PRAGMA locking_mode = EXCLUSIVE", cancellationToken);
            await ExecuteAsync(exclusive, "BEGIN EXCLUSIVE", cancellationToken);

            if (await ReadRowAsync(exclusive, cancellationToken) != seen)
            {
                // Someone released or took the lock while it was observed, so a migration is alive.
                throw new MigrationBlockedException(MigrationBlock.DatabaseInUse);
            }

            await ExecuteAsync(exclusive, "DELETE FROM __EFMigrationsLock", cancellationToken);
            await ExecuteAsync(exclusive, "COMMIT", cancellationToken);
            logger.LogWarning("A migration lock left over from a program that did not finish was removed.");

            return true;
        }
        catch (SqliteException exception) when (exception.SqliteErrorCode is Busy or Locked)
        {
            throw new MigrationBlockedException(MigrationBlock.DatabaseInUse, exception);
        }
    }

    /// <summary>Opened for writing, so SQLite can first undo what a killed program had not finished writing.</summary>
    private static async Task<SqliteConnection> OpenAsync(string databasePath, CancellationToken cancellationToken)
    {
        var connectionString = new SqliteConnectionStringBuilder
        {
            DataSource = databasePath,
            Mode = SqliteOpenMode.ReadWrite,
            Pooling = false,
            DefaultTimeout = 1
        }.ToString();

        var connection = new SqliteConnection(connectionString);
        await connection.OpenAsync(cancellationToken);

        return connection;
    }

    private static async Task<string?> ReadRowAsync(SqliteConnection connection, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = FindTable;
        if (Convert.ToInt64(await command.ExecuteScalarAsync(cancellationToken)) == 0)
        {
            return null;
        }

        command.CommandText = FindRow;

        return (await command.ExecuteScalarAsync(cancellationToken))?.ToString();
    }

    private static async Task ExecuteAsync(SqliteConnection connection, string sql, CancellationToken cancellationToken)
    {
        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync(cancellationToken);
    }
}
