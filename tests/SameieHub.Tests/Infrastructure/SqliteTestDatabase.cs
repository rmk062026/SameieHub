using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.EntityFrameworkCore.Infrastructure;
using Microsoft.EntityFrameworkCore.Migrations;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging.Abstractions;
using SameieHub.Domain;
using SameieHub.Infrastructure;
using SameieHub.Infrastructure.Persistence;
using SameieHub.Tests.Fakes;

namespace SameieHub.Tests.Infrastructure;

/// <summary>
/// A real SQLite database in a temporary folder, created through the same migrations as the application.
/// </summary>
public sealed class SqliteTestDatabase : IAsyncDisposable
{
    private readonly string _folder = Path.Combine(Path.GetTempPath(), "SameieHubTests", Guid.NewGuid().ToString());
    private ServiceProvider _provider;
    private IServiceScope _scope;

    private SqliteTestDatabase()
    {
        DatabasePath = Path.Combine(_folder, "test.db");
        _provider = BuildProvider();
        _scope = _provider.CreateScope();
    }

    public string DatabasePath { get; }

    /// <summary>The clock used by the board case service. It only moves when the test moves it.</summary>
    public ManualTimeProvider Clock { get; } = new(new DateTime(2026, 11, 18, 10, 30, 0, DateTimeKind.Utc));

    public HousingUnitService Service => _scope.ServiceProvider.GetRequiredService<HousingUnitService>();

    public IHousingUnitRepository Repository => _scope.ServiceProvider.GetRequiredService<IHousingUnitRepository>();

    public BoardCaseService BoardCases => _scope.ServiceProvider.GetRequiredService<BoardCaseService>();

    public IBoardCaseRepository BoardCaseRepository => _scope.ServiceProvider.GetRequiredService<IBoardCaseRepository>();

    public TaskItemService Tasks => _scope.ServiceProvider.GetRequiredService<TaskItemService>();

    public MeetingService Meetings => _scope.ServiceProvider.GetRequiredService<MeetingService>();

    public ChargingService Charging => _scope.ServiceProvider.GetRequiredService<ChargingService>();

    public ReadingRoundService Rounds => _scope.ServiceProvider.GetRequiredService<ReadingRoundService>();

    public PowerInvoiceService Invoices => _scope.ServiceProvider.GetRequiredService<PowerInvoiceService>();

    public IPowerInvoiceRepository InvoiceRepository => _scope.ServiceProvider.GetRequiredService<IPowerInvoiceRepository>();

    public IReadingRoundRepository RoundRepository => _scope.ServiceProvider.GetRequiredService<IReadingRoundRepository>();

    public MeterRegisterService MeterRegister => _scope.ServiceProvider.GetRequiredService<MeterRegisterService>();

    public IMeterReadingRepository ReadingRepository => _scope.ServiceProvider.GetRequiredService<IMeterReadingRepository>();

    public IEvChargerRepository ChargerRepository => _scope.ServiceProvider.GetRequiredService<IEvChargerRepository>();

    public IMeterRepository MeterRepository => _scope.ServiceProvider.GetRequiredService<IMeterRepository>();

    public IChargingFacilityRepository FacilityRepository => _scope.ServiceProvider.GetRequiredService<IChargingFacilityRepository>();

    public ITaskItemRepository TaskRepository => _scope.ServiceProvider.GetRequiredService<ITaskItemRepository>();

    public static async Task<SqliteTestDatabase> CreateAsync()
    {
        var database = new SqliteTestDatabase();
        await database._provider.MigrateSameieHubDatabaseAsync();

        return database;
    }

    /// <summary>
    /// Creates the database file without applying any migrations, for testing upgrades from older schemas.
    /// </summary>
    public static Task<SqliteTestDatabase> CreateUnmigratedAsync()
    {
        var database = new SqliteTestDatabase();
        Directory.CreateDirectory(database._folder);

        return Task.FromResult(database);
    }

    public async Task MigrateToFirstMigrationAsync()
    {
        await MigrateToAsync(migrations => migrations.First());
    }

    /// <summary>
    /// Applies migrations up to and including the one with the given name, for example "AddHousingUnitDetails".
    /// </summary>
    public async Task MigrateToMigrationAsync(string migrationName)
    {
        await MigrateToAsync(migrations => migrations.Single(id => id.EndsWith("_" + migrationName)));
    }

    private async Task MigrateToAsync(Func<IEnumerable<string>, string> chooseMigration)
    {
        var factory = _provider.GetRequiredService<IDbContextFactory<SameieHubDbContext>>();
        await using var context = await factory.CreateDbContextAsync();

        var targetMigration = chooseMigration(context.Database.GetMigrations());
        await context.GetService<IMigrator>().MigrateAsync(targetMigration);
    }

    /// <summary>Upgrades the database in the same way as the Windows program does when it starts.</summary>
    public async Task UpgradeAsync()
    {
        var factory = _provider.GetRequiredService<IDbContextFactory<SameieHubDbContext>>();
        await new DatabaseUpgrader(DatabasePath, factory, Clock, NullLogger<DatabaseUpgrader>.Instance).UpgradeAsync();
    }

    /// <summary>The migrations this program contains, oldest first.</summary>
    public IReadOnlyList<string> GetKnownMigrations()
    {
        var factory = _provider.GetRequiredService<IDbContextFactory<SameieHubDbContext>>();
        using var context = factory.CreateDbContext();

        return context.Database.GetMigrations().ToList();
    }

    /// <summary>The migrations recorded in the database file, oldest first.</summary>
    public async Task<IReadOnlyList<string>> GetAppliedMigrationsAsync()
    {
        var factory = _provider.GetRequiredService<IDbContextFactory<SameieHubDbContext>>();
        await using var context = await factory.CreateDbContextAsync();

        return (await context.Database.GetAppliedMigrationsAsync()).ToList();
    }

    public Task MigrateToLatestAsync()
    {
        return _provider.MigrateSameieHubDatabaseAsync();
    }

    public async Task ExecuteSqlAsync(string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={DatabasePath}");
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = sql;
        await command.ExecuteNonQueryAsync();
    }

    public async Task<string?> QueryTextAsync(string sql)
    {
        await using var connection = new SqliteConnection($"Data Source={DatabasePath}");
        await connection.OpenAsync();

        await using var command = connection.CreateCommand();
        command.CommandText = sql;

        return (await command.ExecuteScalarAsync())?.ToString();
    }

    /// <summary>
    /// Replaces all services, like restarting the application against the same database file.
    /// </summary>
    public async Task RestartAsync()
    {
        await StopAsync();
        _provider = BuildProvider();
        _scope = _provider.CreateScope();
        await _provider.MigrateSameieHubDatabaseAsync();
    }

    /// <summary>Closes every connection so the database file can be deleted, like stopping the demo before a reset.</summary>
    public Task StopForResetAsync()
    {
        return StopAsync();
    }

    public async ValueTask DisposeAsync()
    {
        await StopAsync();

        if (Directory.Exists(_folder))
        {
            Directory.Delete(_folder, recursive: true);
        }
    }

    private async Task StopAsync()
    {
        _scope.Dispose();
        await _provider.DisposeAsync();
        SqliteConnection.ClearAllPools();
    }

    private ServiceProvider BuildProvider()
    {
        var services = new ServiceCollection();
        services.AddSameieHubInfrastructure(DatabasePath);
        services.AddScoped<HousingUnitService>();
        services.AddScoped<BoardCaseService>();
        services.AddScoped<TaskItemService>();
        services.AddScoped<MeetingService>();
        services.AddScoped<ChargingService>();
        services.AddScoped<MeterRegisterService>();
        services.AddScoped<ReadingRoundService>();
        services.AddScoped<PowerInvoiceService>();
        services.AddSingleton<TimeProvider>(Clock);

        return services.BuildServiceProvider(validateScopes: true);
    }
}
