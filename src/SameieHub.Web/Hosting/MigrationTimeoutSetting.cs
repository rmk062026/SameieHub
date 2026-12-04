using SameieHub.Infrastructure.Persistence;

namespace SameieHub.Web.Hosting;

/// <summary>How many minutes an upgrade of the database may take. Set it for a start that needs more than the default.</summary>
internal static class MigrationTimeoutSetting
{
    /// <summary>Also readable from the environment variable <c>Database__MigrationTimeoutMinutes</c>.</summary>
    public const string Name = "Database:MigrationTimeoutMinutes";

    /// <returns>Null when the setting is there but not valid. Such a start is refused rather than guessed at.</returns>
    public static MigrationLimits? Read(IConfiguration configuration)
    {
        return MigrationLimits.FromMinutes(configuration[Name]);
    }
}
