using Microsoft.Data.Sqlite;
using Microsoft.EntityFrameworkCore;
using Microsoft.Extensions.DependencyInjection;
using Microsoft.Extensions.Logging;
using Microsoft.Extensions.Logging.Abstractions;
using SameieHub.Domain;
using SameieHub.Infrastructure.Backup;
using SameieHub.Infrastructure.Persistence;
using SameieHub.Infrastructure.Restore;

namespace SameieHub.Infrastructure;

public static class ServiceCollectionExtensions
{
    public static IServiceCollection AddSameieHubInfrastructure(this IServiceCollection services, string databasePath)
    {
        var folder = Path.GetDirectoryName(databasePath);
        if (!string.IsNullOrEmpty(folder))
        {
            Directory.CreateDirectory(folder);
        }

        services.AddDbContextFactory<SameieHubDbContext>(options =>
            options.UseSqlite($"Data Source={databasePath};Foreign Keys=True"));
        services.AddScoped<IHousingUnitRepository, EfHousingUnitRepository>();
        services.AddScoped<IBoardCaseRepository, EfBoardCaseRepository>();
        services.AddScoped<ITaskItemRepository, EfTaskItemRepository>();
        services.AddScoped<IMeetingRepository, EfMeetingRepository>();
        services.AddScoped<IChargingFacilityRepository, EfChargingFacilityRepository>();
        services.AddScoped<IEvChargerRepository, EfEvChargerRepository>();
        services.AddScoped<IMeterRepository, EfMeterRepository>();
        services.AddScoped<IMeterRegisterRepository, EfMeterRegisterRepository>();
        services.AddScoped<IMeterReadingRepository, EfMeterReadingRepository>();
        services.AddScoped<IReadingRoundRepository, EfReadingRoundRepository>();
        services.AddScoped<IPowerInvoiceRepository, EfPowerInvoiceRepository>();
        services.AddSingleton<IDatabaseBackup>(provider => new SqliteDatabaseBackup(
            databasePath,
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<SqliteDatabaseBackup>>()));
        services.AddSingleton(provider => new BackupTransfer(
            databasePath,
            provider.GetRequiredService<IDatabaseBackup>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<BackupTransfer>>()));
        services.AddSingleton<IDatabaseRestore>(provider => new SqliteDatabaseRestore(
            databasePath,
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<SqliteDatabaseRestore>>()));

        services.AddSingleton(provider => new DatabaseUpgrader(
            databasePath,
            provider.GetRequiredService<IDbContextFactory<SameieHubDbContext>>(),
            provider.GetRequiredService<TimeProvider>(),
            provider.GetRequiredService<ILogger<DatabaseUpgrader>>(),
            provider.GetService<MigrationLimits>()));

        return services;
    }

    /// <summary>
    /// Creates the database or applies pending migrations. Migrations are the only way the schema is created.
    /// </summary>
    /// <exception cref="MigrationBlockedException">It was not safe to migrate, or it took too long.</exception>
    public static async Task MigrateSameieHubDatabaseAsync(this IServiceProvider services, MigrationLimits? limits = null)
    {
        limits ??= services.GetService<MigrationLimits>() ?? MigrationLimits.Default;
        var factory = services.GetRequiredService<IDbContextFactory<SameieHubDbContext>>();
        var logger = services.GetService<ILoggerFactory>()?.CreateLogger(nameof(LeftOverMigrationLock)) ?? NullLogger.Instance;

        await using var context = await factory.CreateDbContextAsync();
        var databasePath = new SqliteConnectionStringBuilder(context.Database.GetConnectionString()).DataSource;

        using var migrationLock = await MigrationFileLock.AcquireAsync(databasePath, limits.WaitForOtherProgram);
        await LeftOverMigrationLock.RemoveOwnAsync(databasePath, migrationLock, logger);
        await GuardedMigration.RunAsync(context, migrationLock, limits);
    }
}
