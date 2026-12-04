using SameieHub.Infrastructure.Persistence;

namespace SameieHub.Web.Hosting;

/// <summary>
/// The controlled recovery a person runs when SameieHub refuses to remove a migration lock by itself. The program removes the
/// lock and ends: it does not start the server or migrate.
/// </summary>
internal static class MigrationLockRemoval
{
    public const string SwitchName = "--remove-migration-lock";

    /// <returns>The exit code: 0 when the database is without a lock afterwards, 1 when nothing was removed.</returns>
    public static async Task<int> RunAsync(string databasePath, DatabaseUpgrader upgrader, TextWriter output)
    {
        InstanceLock? instanceLock;
        try
        {
            instanceLock = InstanceLock.TryAcquire(InstanceLock.PathFor(databasePath));
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Refused(StartupMessages.For(StartupFailureReason.FolderNotWritable), output);
        }

        if (instanceLock == null)
        {
            return Refused(StartupMessages.For(StartupFailureReason.AlreadyRunning), output);
        }

        using (instanceLock)
        {
            try
            {
                var backupPath = await upgrader.RemoveMigrationLockAsync();
                output.WriteLine(backupPath == null
                    ? "Databasen har ingen migreringslås. Ingenting er endret."
                    : $"Migreringslåsen er fjernet. En sikkerhetskopi fra før fjerningen er lagret her: {backupPath}. Start SameieHub på vanlig måte.");

                return 0;
            }
            catch (DatabaseUpgradeException exception)
            {
                return Refused(StartupMessages.For(exception), output);
            }
        }
    }

    private static int Refused(StartupFailure failure, TextWriter output)
    {
        output.WriteLine(failure.Message);

        return 1;
    }
}
