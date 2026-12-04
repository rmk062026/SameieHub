using System.Data.Common;
using System.Diagnostics;
using System.Globalization;
using System.Text;
using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Diagnostics;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.Extensions.Logging;

namespace SameieHub.Infrastructure.Persistence;

/// <summary>How long a start may wait or work before it gives up with a message. Neither limit can be switched off.</summary>
/// <param name="WaitForOtherProgram">How long to wait while another SameieHub program migrates the same database.</param>
/// <param name="Migration">
/// When the migration is cancelled, including any wait inside EF Core. A statement that is already running is not
/// interrupted: the limit takes effect before the next one.
/// </param>
public sealed record MigrationLimits(TimeSpan WaitForOtherProgram, TimeSpan Migration)
{
    public const int DefaultMigrationMinutes = 5;
    public const int LongestMigrationMinutes = 240;

    public static MigrationLimits Default { get; } = new(TimeSpan.FromSeconds(30), TimeSpan.FromMinutes(DefaultMigrationMinutes));

    /// <summary>The limits with the migration time a person has chosen, as text from a setting.</summary>
    /// <returns>The default when nothing is set, and null when the value is not a whole number of minutes within the bounds.</returns>
    public static MigrationLimits? FromMinutes(string? minutes)
    {
        if (string.IsNullOrWhiteSpace(minutes))
        {
            return Default;
        }

        var valid = int.TryParse(minutes, NumberStyles.None, CultureInfo.InvariantCulture, out var value)
            && value >= 1 && value <= LongestMigrationMinutes;

        return valid ? Default with { Migration = TimeSpan.FromMinutes(value) } : null;
    }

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

/// <summary>Runs EF Core's migrations under the time limit, and records which lock row they take.</summary>
public static class GuardedMigration
{
    /// <param name="context">Gives the database and its settings. The migration runs in a context of its own.</param>
    /// <param name="fileLock">The file lock the caller holds on the same database.</param>
    public static async Task RunAsync(SameieHubDbContext context, MigrationFileLock fileLock, MigrationLimits limits, CancellationToken cancellationToken = default)
    {
        var options = new DbContextOptionsBuilder<SameieHubDbContext>((DbContextOptions<SameieHubDbContext>)context.GetService<IDbContextOptions>())
            .AddInterceptors(new LockRowRecorder(fileLock))
            .Options;
        await using var migrating = new SameieHubDbContext(options);

        await limits.RunAsync(token => migrating.Database.MigrateAsync(token), cancellationToken);
    }
}

/// <summary>
/// Writes the time stamp of the lock row into the file lock at the moment EF Core has taken it. This relies on the text of
/// the command EF Core uses. If a new version words it differently, nothing is recorded, so no row is removed
/// automatically, and the tests fail.
/// </summary>
internal sealed class LockRowRecorder : DbCommandInterceptor
{
    private const string TakeLock = "INSERT OR IGNORE INTO \"__EFMigrationsLock\"(\"Id\", \"Timestamp\") VALUES(1, '";

    private readonly MigrationFileLock _fileLock;

    public LockRowRecorder(MigrationFileLock fileLock)
    {
        _fileLock = fileLock;
    }

    public override object? ScalarExecuted(DbCommand command, CommandExecutedEventData eventData, object? result)
    {
        Record(command.CommandText, result);

        return result;
    }

    public override ValueTask<object?> ScalarExecutedAsync(
        DbCommand command, CommandExecutedEventData eventData, object? result, CancellationToken cancellationToken = default)
    {
        Record(command.CommandText, result);

        return ValueTask.FromResult(result);
    }

    private void Record(string commandText, object? result)
    {
        var start = commandText.IndexOf(TakeLock, StringComparison.Ordinal);
        // 1 means this command inserted the row. With 0, somebody else holds the lock.
        if (start < 0 || result is not 1L)
        {
            return;
        }

        start += TakeLock.Length;
        var end = commandText.IndexOf('\'', start);
        if (end > start)
        {
            _fileLock.RecordLockRow(commandText[start..end]);
        }
    }
}

public enum MigrationBlock
{
    /// <summary>Another SameieHub program is migrating the database right now.</summary>
    OtherProgramMigrating,

    /// <summary>
    /// There is a lock row that this program cannot show to be its own. An older SameieHub or a developer tool may still
    /// be working, so it is only removed when a person asks for it.
    /// </summary>
    LockOfUnknownOrigin,

    /// <summary>The lock row may be removed, but something is using the database right now.</summary>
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
/// The file stays, is never deleted, and holds the time stamp of the last lock row a SameieHub program took.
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

    /// <summary>The whole file name of the database is kept, so "a.db" and "a.sqlite" never share a lock.</summary>
    public static string PathFor(string databasePath)
    {
        return Path.GetFullPath(databasePath) + ".migration-lock";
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

    /// <summary>Written through to the disk before it returns, so it is there when the program is killed right after.</summary>
    public void RecordLockRow(string timestamp)
    {
        _stream.SetLength(0);
        _stream.Position = 0;
        _stream.Write(Encoding.UTF8.GetBytes(timestamp));
        _stream.Flush(flushToDisk: true);
    }

    /// <summary>Null when no SameieHub program has recorded a lock row for this database.</summary>
    public string? ReadRecordedLockRow()
    {
        _stream.Position = 0;
        using var reader = new StreamReader(_stream, Encoding.UTF8, leaveOpen: true);
        var content = reader.ReadToEnd();

        return content.Length == 0 ? null : content;
    }

    public void Dispose()
    {
        _stream.Dispose();
    }
}

/// <summary>
/// EF Core marks a running migration with a row in <c>__EFMigrationsLock</c> and removes it afterwards. A process that is
/// killed leaves the row behind, and every later migration then waits for it, also when nothing is pending. The row says
/// nothing about who made it, and neither its age nor a quiet database shows that the maker has stopped.
/// </summary>
public static class LeftOverMigrationLock
{
    private const int Busy = 5;
    private const int Locked = 6;
    private const string FindTable = "SELECT COUNT(*) FROM sqlite_master WHERE type = 'table' AND name = '__EFMigrationsLock'";
    private const string FindRow = "SELECT Timestamp FROM __EFMigrationsLock WHERE Id = 1";

    /// <summary>
    /// Removes the row only when it is the one recorded in the file lock. The program that recorded it held that file
    /// lock, which the caller holds now, so that program has ended; and there is only room for one row, so nobody else
    /// can have taken the lock since.
    /// </summary>
    /// <returns>True when a row was removed.</returns>
    /// <exception cref="MigrationBlockedException">The row is not ours, or the database is in use. The row is left as it is.</exception>
    public static async Task<bool> RemoveOwnAsync(string databasePath, MigrationFileLock fileLock, ILogger logger, CancellationToken cancellationToken = default)
    {
        var row = await FindAsync(databasePath, cancellationToken);
        if (row == null)
        {
            return false;
        }

        if (row != fileLock.ReadRecordedLockRow())
        {
            throw new MigrationBlockedException(MigrationBlock.LockOfUnknownOrigin);
        }

        await DeleteAsync(databasePath, row, cancellationToken);
        logger.LogWarning("A migration lock left over from a SameieHub program that did not finish was removed.");

        return true;
    }

    /// <summary>The time stamp of the lock row, or null when there is none.</summary>
    /// <exception cref="MigrationBlockedException">The database is in use.</exception>
    public static async Task<string?> FindAsync(string databasePath, CancellationToken cancellationToken = default)
    {
        if (!File.Exists(databasePath))
        {
            return null;
        }

        // Idle connections kept by this process would otherwise look like another user of the database.
        SqliteConnection.ClearAllPools();

        try
        {
            await using var connection = await OpenAsync(databasePath, cancellationToken);

            return await ReadRowAsync(connection, cancellationToken);
        }
        catch (SqliteException exception) when (exception.SqliteErrorCode is Busy or Locked)
        {
            throw new MigrationBlockedException(MigrationBlock.DatabaseInUse, exception);
        }
    }

    /// <summary>
    /// Deletes the given row while SQLite gives this connection the database exclusively. That refuses when something
    /// reads or writes it, but it is not proof that no other program is working: the caller must know that.
    /// </summary>
    /// <exception cref="MigrationBlockedException">The database is in use, or the row has changed. Nothing is deleted.</exception>
    public static async Task DeleteAsync(string databasePath, string row, CancellationToken cancellationToken = default)
    {
        SqliteConnection.ClearAllPools();

        try
        {
            await using var exclusive = await OpenAsync(databasePath, cancellationToken);
            await ExecuteAsync(exclusive, "PRAGMA locking_mode = EXCLUSIVE", cancellationToken);
            await ExecuteAsync(exclusive, "BEGIN EXCLUSIVE", cancellationToken);

            if (await ReadRowAsync(exclusive, cancellationToken) != row)
            {
                throw new MigrationBlockedException(MigrationBlock.DatabaseInUse);
            }

            await ExecuteAsync(exclusive, "DELETE FROM __EFMigrationsLock", cancellationToken);
            await ExecuteAsync(exclusive, "COMMIT", cancellationToken);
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
