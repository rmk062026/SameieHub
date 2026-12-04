namespace SameieHub.Tests.Infrastructure;

/// <summary>A version 1 database with made-up data, and the lock row EF Core writes while it migrates.</summary>
internal static class MigrationLockTestData
{
    public const string InsertLockRow =
        "CREATE TABLE IF NOT EXISTS __EFMigrationsLock (Id INTEGER NOT NULL CONSTRAINT PK___EFMigrationsLock PRIMARY KEY, Timestamp TEXT NOT NULL);"
        + "INSERT INTO __EFMigrationsLock (Id, Timestamp) VALUES (1, '2026-12-01 08:00:00+00:00');";

    public static async Task<SqliteTestDatabase> CreateV1DatabaseAsync()
    {
        var database = await SqliteTestDatabase.CreateUnmigratedAsync();
        var script = await File.ReadAllTextAsync(Path.Combine(AppContext.BaseDirectory, "Fixtures", "v1.0.0-kodehode.sql"));
        await database.ExecuteSqlAsync(script.Replace("\r\n", "\n"));
        await database.ExecuteSqlAsync("PRAGMA journal_mode = WAL");

        return database;
    }

    public static Task LeaveLockRowAsync(SqliteTestDatabase database)
    {
        return database.ExecuteSqlAsync(InsertLockRow);
    }

    public static Task<string?> LockRowsAsync(SqliteTestDatabase database)
    {
        return database.QueryTextAsync("SELECT COUNT(*) FROM __EFMigrationsLock");
    }
}
