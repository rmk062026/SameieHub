using System.Diagnostics;
using SameieHub.Infrastructure.Persistence;
using SameieHub.Infrastructure.Restore;

namespace SameieHub.Web.Hosting;

internal enum StartupFailureReason
{
    AlreadyRunning,
    FolderNotWritable,
    RestoreUnresolved,
    DatabaseNewerThanProgram,
    DatabaseNotSameieHub,
    DatabaseDamaged,
    DatabaseFileEmpty,
    BackupBeforeUpgradeFailed,
    MigrationFailed,
    DemoDatabaseNotAllowed,
    ServerCouldNotStart,
    UnexpectedError,
    SetupInProgress,
    UnsafeNetworkBinding,
    RestartFailed,
    OrdinaryDatabaseInDevelopment,
    OrdinaryDatabaseInPreviewVersion,
    DatabasePathNotAFile,
    DatabasePathCannotBeVerified,
    OtherProgramMigrating,
    MigrationLockOfUnknownOrigin,
    DatabaseInUseDuringUpgrade,
    MigrationTimedOut,
    InvalidMigrationTimeout
}

/// <param name="Reason">What stopped the start. Only this is logged, never the message, which can contain a path.</param>
/// <param name="Message">What the person is told, in Norwegian.</param>
internal sealed record StartupFailure(StartupFailureReason Reason, string Message);

/// <summary>Either the lock the program must hold while it runs, or the reason it cannot start.</summary>
internal sealed class StartupResult : IDisposable
{
    public StartupResult(InstanceLock? instanceLock, StartupFailure? failure, bool activatedRunningInstance = false)
    {
        Lock = instanceLock;
        Failure = failure;
        ActivatedRunningInstance = activatedRunningInstance;
    }

    /// <summary>The program was already running and was asked to open the browser. This start has nothing more to do.</summary>
    public bool ActivatedRunningInstance { get; }

    public InstanceLock? Lock { get; }

    public StartupFailure? Failure { get; }

    public void Dispose()
    {
        Lock?.Dispose();
    }
}

/// <summary>
/// The steps before the web server starts, in the order that protects the data: take the instance lock, carry out a
/// prepared restore (before any database connection is opened), then check the database version, back up and migrate.
/// </summary>
internal static class WindowsStartup
{
    private static readonly TimeSpan LockPollInterval = TimeSpan.FromMilliseconds(100);

    public static async Task<StartupResult> PrepareAsync(
        string databasePath,
        IDatabaseRestore restore,
        Func<Task> upgradeDatabase,
        ILogger logger,
        Func<Task<bool>>? activateRunningInstance = null,
        TimeSpan? waitForLock = null)
    {
        InstanceLock? instanceLock;
        try
        {
            instanceLock = await AcquireLockAsync(InstanceLock.PathFor(databasePath), waitForLock ?? TimeSpan.Zero);
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            return Failed(StartupFailureReason.FolderNotWritable, logger);
        }

        if (instanceLock == null)
        {
            // Another instance holds the lock. It is asked to open the browser; nothing here touches the database or starts a server.
            if (activateRunningInstance != null && await activateRunningInstance())
            {
                logger.LogInformation("The running program was asked to open the browser.");

                return new StartupResult(null, null, activatedRunningInstance: true);
            }

            return Failed(StartupFailureReason.AlreadyRunning, logger);
        }

        // From here on the lock is held, so every way out except success must release it.
        var failure = await RunStepsAsync(restore, upgradeDatabase, logger);
        if (failure != null)
        {
            instanceLock.Dispose();

            return new StartupResult(null, failure);
        }

        return new StartupResult(instanceLock, null);
    }

    /// <summary>
    /// A program that was started by the one that is stopping waits a little for the lock, because the old program may still be on its way
    /// out. An ordinary start does not wait: a lock that is held then means another program really is running.
    /// </summary>
    private static async Task<InstanceLock?> AcquireLockAsync(string lockFilePath, TimeSpan wait)
    {
        var waited = Stopwatch.StartNew();
        while (true)
        {
            var instanceLock = InstanceLock.TryAcquire(lockFilePath);
            if (instanceLock != null || waited.Elapsed >= wait)
            {
                return instanceLock;
            }

            await Task.Delay(LockPollInterval);
        }
    }

    private static async Task<StartupFailure?> RunStepsAsync(IDatabaseRestore restore, Func<Task> upgradeDatabase, ILogger logger)
    {
        RestoreOutcome restoreOutcome;
        try
        {
            restoreOutcome = restore.ApplyPendingRestore();
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // The restore engine is not meant to throw. If it does, the state of the database files is uncertain, so the program
            // stops before it migrates, which could create a new, empty database.
            logger.LogError("The restore at startup failed unexpectedly ({ExceptionType}).", exception.GetType().Name);

            return Report(StartupMessages.For(StartupFailureReason.RestoreUnresolved), logger);
        }

        if (restoreOutcome.Kind != RestoreOutcomeKind.NothingPending)
        {
            logger.LogWarning("Database restore at startup: {Result}.", restoreOutcome.Kind);
        }

        if (restoreOutcome.Kind == RestoreOutcomeKind.Unresolved)
        {
            return Report(StartupMessages.For(StartupFailureReason.RestoreUnresolved), logger);
        }

        try
        {
            await upgradeDatabase();
        }
        catch (DatabaseUpgradeException exception)
        {
            return Report(StartupMessages.For(exception), logger);
        }
        catch (Exception exception) when (exception is not OperationCanceledException)
        {
            // Anything else (a locked file, a full disk) must still end in a readable message, not a crash with a stack trace.
            logger.LogError("The database could not be prepared ({ExceptionType}).", exception.GetType().Name);

            return Report(StartupMessages.For(StartupFailureReason.UnexpectedError), logger);
        }

        return null;
    }

    private static StartupResult Failed(StartupFailureReason reason, ILogger logger)
    {
        return new StartupResult(null, Report(StartupMessages.For(reason), logger));
    }

    private static StartupFailure Report(StartupFailure failure, ILogger logger)
    {
        logger.LogError("SameieHub could not start: {Reason}.", failure.Reason);

        return failure;
    }
}

/// <summary>The Norwegian messages. They are written for a person who is not a developer: what happened, what is safe, and what to do.</summary>
internal static class StartupMessages
{
    public static StartupFailure For(StartupFailureReason reason)
    {
        return new StartupFailure(reason, reason switch
        {
            StartupFailureReason.AlreadyRunning =>
                "SameieHub kjører allerede. Se etter vinduet «SameieHub» i oppgavelinjen. Lukk det vinduet hvis du vil starte på nytt.",
            StartupFailureReason.FolderNotWritable =>
                "SameieHub fikk ikke skrive til mappen der dataene ligger. Kontroller at mappen finnes og at du har tillatelse til å skrive til den.",
            StartupFailureReason.RestoreUnresolved =>
                "SameieHub kunne ikke starte, fordi en gjenoppretting ble avbrutt og ikke kunne fullføres trygt. Ingenting er slettet, og ingen ny database er laget. "
                + "Den gamle og den klargjorte databasen ligger i mappen «restore» ved siden av databasefilen. Se veiledningen «Hvis gjenopprettingen står uavklart» i dokumentasjonen før du starter på nytt.",
            StartupFailureReason.DatabaseNewerThanProgram =>
                "Databasen er laget av en nyere versjon av SameieHub enn denne. Programmet har ikke åpnet databasen og ikke endret den. Installer den nyeste versjonen av SameieHub.",
            StartupFailureReason.DatabaseNotSameieHub =>
                "Filen som skal være SameieHub-databasen, er ikke en SameieHub-database. Programmet har ikke endret den. Kontroller at riktig database er valgt.",
            StartupFailureReason.DatabaseFileEmpty =>
                "Databasefilen er tom (0 byte). Programmet har ikke endret eller erstattet den. Hvis du vet at dette er en ny installasjon, kan du flytte filen til side og starte på nytt. Ellers: gjenopprett fra en sikkerhetskopi, eller få hjelp.",
            StartupFailureReason.DatabaseDamaged =>
                "Databasefilen er skadet eller kan ikke leses. Programmet har ikke endret den. Gjenopprett fra en sikkerhetskopi, eller få hjelp.",
            StartupFailureReason.BackupBeforeUpgradeFailed =>
                "SameieHub kunne ikke lage en sikkerhetskopi før databasen skulle oppgraderes, og stoppet derfor uten å oppgradere. Kontroller at det er ledig plass og at mappen med databasen kan skrives til.",
            StartupFailureReason.MigrationFailed =>
                "Databasen kunne ikke oppgraderes. Programmet er stoppet.",
            StartupFailureReason.DemoDatabaseNotAllowed =>
                "Demodatabasen kan ikke brukes i Windows-modus. Start demoen med Start-demo.cmd.",
            StartupFailureReason.UnexpectedError =>
                "SameieHub kunne ikke starte på grunn av en uventet feil. Programmet har ikke gjort flere endringer i databasen. Se loggfilen i mappen «logs» ved siden av databasen.",
            StartupFailureReason.SetupInProgress =>
                "En installasjon eller avinstallasjon av SameieHub pågår. Vent til den er ferdig, og start SameieHub på nytt.",
            StartupFailureReason.UnsafeNetworkBinding =>
                "SameieHub ble stoppet fordi serveren lyttet på en annen adresse enn 127.0.0.1 (en innstilling la til en nettverksadresse). Ingenting er endret. Fjern innstillingen og start på nytt.",
            StartupFailureReason.RestartFailed =>
                "SameieHub er avsluttet, men kunne ikke starte på nytt av seg selv. Start SameieHub fra Start-menyen. Hvis du hadde klargjort en gjenoppretting, gjennomføres den da.",
            StartupFailureReason.ServerCouldNotStart =>
                "SameieHub kunne ikke starte den lokale serveren. Start programmet på nytt. Hvis det skjer igjen, se loggfilen i mappen «logs».",
            StartupFailureReason.OrdinaryDatabaseInDevelopment =>
                "SameieHub startet ikke: utviklingsstarten peker på mappen til den ordinære databasen, der dine egne data ligger. Ingenting er åpnet eller endret. "
                + "Fjern innstillingen Database__Path for å bruke utviklingsdatabasen. Skal den ordinære virkelig brukes, må du ta en sikkerhetskopi og i tillegg gi valget "
                + DatabaseSelection.AllowOrdinarySwitchName + ".",
            StartupFailureReason.OrdinaryDatabaseInPreviewVersion =>
                "Dette er en testversjon av SameieHub. Den bruker ikke den ordinære databasen, og har ikke åpnet eller endret den. Bruk den vanlige versjonen av SameieHub til dine egne data. "
                + "Skal testversjonen prøves, må den startes med en egen databasefil (innstillingen Database__Path).",
            StartupFailureReason.DatabasePathNotAFile =>
                "SameieHub startet ikke: Database__Path må være banen til en vanlig fil på denne maskinen. Ingenting er åpnet eller endret.",
            StartupFailureReason.DatabasePathCannotBeVerified =>
                "SameieHub startet ikke: det kan ikke kontrolleres hvor databasebanen fører, for eksempel på grunn av en brutt lenke, en stasjon som ikke er tilgjengelig "
                + "eller en databasefil som har flere navn (hard lenke). Ingenting er åpnet eller endret. Velg en vanlig databasefil i en vanlig mappe.",
            StartupFailureReason.OtherProgramMigrating =>
                "En annen utgave av SameieHub holder på å oppgradere databasen. Denne starten har ikke endret den. Vent til den andre er ferdig, og start SameieHub på nytt.",
            StartupFailureReason.MigrationLockOfUnknownOrigin =>
                "SameieHub startet ikke: databasen har en lås etter en databaseoppgradering, og SameieHub kan ikke bevise at den er etterlatt. "
                + "En eldre utgave av SameieHub eller et utviklerverktøy kan fortsatt arbeide med databasen, så låsen er ikke fjernet og dataene er ikke endret. "
                + "Start PC-en på nytt, og følg deretter «Fjerne en etterlatt migreringslås» i brukerveiledningen.",
            StartupFailureReason.DatabaseInUseDuringUpgrade =>
                "Databasen har en lås etter en oppgradering som ikke ble avsluttet, men den er i bruk av et annet program. Låsen er ikke fjernet, og dataene er ikke endret. "
                + "Lukk andre programmer som bruker databasen (også andre vinduer med SameieHub), eller start PC-en på nytt, og prøv igjen.",
            StartupFailureReason.MigrationTimedOut =>
                "Oppgraderingen av databasen ble ikke ferdig innen tidsgrensen og er avbrutt. Lukk andre programmer som bruker databasen, og start SameieHub på nytt. "
                + $"Trenger oppgraderingen mer enn {MigrationLimits.DefaultMigrationMinutes} minutter, kan grensen økes med innstillingen {MigrationTimeoutSetting.Name} (se brukerveiledningen).",
            StartupFailureReason.InvalidMigrationTimeout =>
                $"SameieHub startet ikke: innstillingen {MigrationTimeoutSetting.Name} må være et helt tall fra 1 til {MigrationLimits.LongestMigrationMinutes} (minutter). "
                + "Ingenting er åpnet eller endret. Rett eller fjern innstillingen, og start på nytt.",
            _ => "SameieHub kunne ikke starte."
        });
    }

    public static StartupFailure For(DatabaseRefusal refusal)
    {
        return refusal switch
        {
            DatabaseRefusal.OrdinaryDatabaseInDevelopment => For(StartupFailureReason.OrdinaryDatabaseInDevelopment),
            DatabaseRefusal.OrdinaryDatabaseInPreviewVersion => For(StartupFailureReason.OrdinaryDatabaseInPreviewVersion),
            DatabaseRefusal.PathCannotBeVerified => For(StartupFailureReason.DatabasePathCannotBeVerified),
            _ => For(StartupFailureReason.DatabasePathNotAFile)
        };
    }

    public static StartupFailure For(MigrationBlockedException exception)
    {
        return exception.Reason switch
        {
            MigrationBlock.OtherProgramMigrating => For(StartupFailureReason.OtherProgramMigrating),
            MigrationBlock.LockOfUnknownOrigin => For(StartupFailureReason.MigrationLockOfUnknownOrigin),
            MigrationBlock.DatabaseInUse => For(StartupFailureReason.DatabaseInUseDuringUpgrade),
            _ => For(StartupFailureReason.MigrationTimedOut)
        };
    }

    public static StartupFailure For(DatabaseUpgradeException exception)
    {
        switch (exception.Reason)
        {
            case DatabaseUpgradeFailure.NewerThanProgram:
                return For(StartupFailureReason.DatabaseNewerThanProgram);
            case DatabaseUpgradeFailure.NotSameieHubDatabase:
                return For(StartupFailureReason.DatabaseNotSameieHub);
            case DatabaseUpgradeFailure.EmptyDatabaseFile:
                return For(StartupFailureReason.DatabaseFileEmpty);
            case DatabaseUpgradeFailure.DamagedDatabase:
                return For(StartupFailureReason.DatabaseDamaged);
            case DatabaseUpgradeFailure.BackupFailed:
                return For(StartupFailureReason.BackupBeforeUpgradeFailed);
            case DatabaseUpgradeFailure.OtherProgramMigrating:
                return For(StartupFailureReason.OtherProgramMigrating);
            case DatabaseUpgradeFailure.LockOfUnknownOrigin:
                return WithBackup(For(StartupFailureReason.MigrationLockOfUnknownOrigin), exception.BackupPath);
            case DatabaseUpgradeFailure.DatabaseInUse:
                return WithBackup(For(StartupFailureReason.DatabaseInUseDuringUpgrade), exception.BackupPath);
            case DatabaseUpgradeFailure.MigrationTimedOut:
                return WithBackup(For(StartupFailureReason.MigrationTimedOut), exception.BackupPath);
            default:
                return MigrationFailed(exception);
        }
    }

    private static StartupFailure WithBackup(StartupFailure failure, string? backupPath)
    {
        return backupPath == null
            ? failure
            : failure with { Message = failure.Message + $" En sikkerhetskopi av databasen er lagret her: {backupPath}. Ikke slett den." };
    }

    private static StartupFailure MigrationFailed(DatabaseUpgradeException exception)
    {
        var message = For(StartupFailureReason.MigrationFailed).Message;
        message += exception.LiveDatabaseVerified
            ? " Databasen er kontrollert etter feilen: den består SQLites egne kontroller og har samme versjon som før. Innholdet er ikke sammenlignet rad for rad."
            : " Databasen kunne ikke bekreftes uendret etter feilen.";
        message += exception.BackupPath != null
            ? $" En sikkerhetskopi av databasen er lagret her: {exception.BackupPath} (mappen «{DatabaseUpgrader.BackupFolderName}»). Ikke slett den. Programmet gjenoppretter ikke noe automatisk."
            : " Det finnes ingen sikkerhetskopi fra før oppgraderingen.";

        return new StartupFailure(StartupFailureReason.MigrationFailed, message);
    }
}
