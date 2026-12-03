using System.Diagnostics;
using System.Net;
using System.Runtime.InteropServices;
using Microsoft.AspNetCore.Hosting.Server;
using Microsoft.AspNetCore.Hosting.Server.Features;
using Microsoft.Data.Sqlite;
using SameieHub.Infrastructure.Demo;
using SameieHub.Infrastructure.Persistence;

namespace SameieHub.Web.Hosting;

/// <summary>
/// The settings that make SameieHub behave as a program a person starts on Windows, as opposed to the development start
/// (<c>dotnet run</c>, the demo scripts). The Windows mode is only used when it is asked
/// for with <c>--windows-host</c> or the environment variable <c>SAMEIEHUB_WINDOWS_HOST=1</c>.
/// </summary>
internal static class WindowsHost
{
    public const string SwitchName = "--windows-host";
    public const string UnattendedSwitchName = "--unattended";
    public const string EnvironmentVariableName = "SAMEIEHUB_WINDOWS_HOST";

    /// <summary>Only these host names are answered. Everything else, such as a page on another site that points its own name at this computer, is refused.</summary>
    public const string AllowedHosts = "127.0.0.1;localhost";

    private static readonly TimeSpan ShutdownTimeout = TimeSpan.FromSeconds(3);

    private const string DefaultModeMetadataKey = "SameieHub.DefaultHostMode";
    private const string TestHooksMetadataKey = "SameieHub.TestHooks";

    public static bool IsRequested(string[] args)
    {
        return IsRequested(args, Environment.GetEnvironmentVariable(EnvironmentVariableName), IsPublishedWindowsBuild(typeof(WindowsHost).Assembly));
    }

    /// <summary>
    /// The published Windows program always uses the protected mode: no flag, environment variable or setting can switch it off. Only
    /// the development start (<c>dotnet run</c>, the tests) can choose, with <c>--windows-host</c> or <c>SAMEIEHUB_WINDOWS_HOST</c> set to 1 or 0.
    /// </summary>
    public static bool IsRequested(string[] args, string? environmentValue, bool isPublishedWindowsBuild)
    {
        if (isPublishedWindowsBuild || args.Contains(SwitchName))
        {
            return true;
        }

        return environmentValue == "1";
    }

    /// <summary>
    /// True for the self-contained Windows build only: the project file adds this marker to the assembly when it is built self-contained
    /// (<c>dotnet publish -r win-x64 --self-contained</c>), and never for <c>dotnet run</c> or the tests.
    /// </summary>
    public static bool IsPublishedWindowsBuild(System.Reflection.Assembly assembly)
    {
        return HasMetadata(assembly, DefaultModeMetadataKey, "Windows");
    }

    /// <summary>True only for a build made for the automatic checks (<c>-p:SameieHubTestHooks=true</c>), never for the installed program.</summary>
    public static bool HasTestHooksMarker(System.Reflection.Assembly assembly)
    {
        return HasMetadata(assembly, TestHooksMetadataKey, "true");
    }

    /// <summary>
    /// The test hook <c>Launch:UrlFile</c> (which writes a launch code to a file) works in development and in a build made for testing,
    /// but never in the published program that is installed.
    /// </summary>
    public static bool TestHooksAllowed()
    {
        var assembly = typeof(WindowsHost).Assembly;

        return TestHooksAllowed(IsPublishedWindowsBuild(assembly), HasTestHooksMarker(assembly));
    }

    public static bool TestHooksAllowed(bool isPublishedWindowsBuild, bool hasTestHooksMarker)
    {
        return !isPublishedWindowsBuild || hasTestHooksMarker;
    }

    private static bool HasMetadata(System.Reflection.Assembly assembly, string key, string value)
    {
        return System.Reflection.CustomAttributeExtensions.GetCustomAttributes<System.Reflection.AssemblyMetadataAttribute>(assembly)
            .Any(metadata => metadata.Key == key && metadata.Value == value);
    }

    public static bool IsUnattended(string[] args)
    {
        return args.Contains(UnattendedSwitchName);
    }

    /// <summary>
    /// The content root is the program's own folder, so <c>appsettings.json</c> and the web files are found no matter which
    /// folder the program was started from (a shortcut can start it anywhere). The server listens on 127.0.0.1 only, on a
    /// port the operating system chooses, so no other computer can reach it and the port can never be taken.
    /// </summary>
    public static WebApplicationBuilder CreateBuilder(string[] args, string contentRoot)
    {
        var builder = WebApplication.CreateBuilder(new WebApplicationOptions { Args = args, ContentRootPath = contentRoot });

        builder.Configuration["AllowedHosts"] = AllowedHosts;
        builder.WebHost.ConfigureKestrel(server => server.Listen(IPAddress.Loopback, 0));
        ConfigureLogging(builder, DatabaseSelection.ForThisProgram(builder.Configuration, args));

        // An open browser tab keeps its connection to the program, and the default is to wait 30 seconds for it. Windows only
        // gives a closed console window a few seconds, so the wait must be shorter than that.
        builder.Services.Configure<HostOptions>(options => options.ShutdownTimeout = ShutdownTimeout);

        return builder;
    }

    /// <summary>The address the server actually listens on. Only known after the server has started.</summary>
    public static string? GetAddress(WebApplication app)
    {
        return GetAddresses(app).FirstOrDefault();
    }

    public static IReadOnlyList<string> GetAddresses(WebApplication app)
    {
        return app.Services.GetRequiredService<IServer>().Features.Get<IServerAddressesFeature>()?.Addresses.ToList() ?? [];
    }

    /// <summary>
    /// True only when every address the server listens on is 127.0.0.1. Settings such as <c>Kestrel:Endpoints</c> can add more
    /// addresses to the one the program asks for; the program checks after the start and stops itself if one is not loopback.
    /// </summary>
    public static bool AreAllLoopback(IReadOnlyCollection<string> addresses)
    {
        return addresses.Count > 0
            && addresses.All(address => Uri.TryCreate(address, UriKind.Absolute, out var uri) && uri.Host == "127.0.0.1");
    }

    /// <summary>
    /// When the program stops, every database connection is closed. SQLite keeps connections in a pool, which would leave the
    /// database file locked and the WAL file unmerged after the program has ended.
    /// </summary>
    public static void RegisterShutdown(IHostApplicationLifetime lifetime, ILogger logger)
    {
        lifetime.ApplicationStopping.Register(() =>
        {
            logger.LogInformation("SameieHub is shutting down.");
            SqliteConnection.ClearAllPools();
        });
    }

    public static bool UsesDemoDatabase(string? databasePath)
    {
        return DemoDatabaseSeeder.IsDemoDatabasePath(databasePath, DemoDatabaseLocation.GetPath());
    }

    private static void ConfigureLogging(WebApplicationBuilder builder, DatabaseSelection database)
    {
        builder.Logging.ClearProviders();
        builder.Logging.AddProvider(new SafeLoggerProvider(Console.WriteLine, TimeProvider.System));

        // The log lies next to the database. A start that is refused its database writes nothing in that folder either.
        if (database.IsAllowed)
        {
            var logFolder = Path.Combine(Path.GetDirectoryName(Path.GetFullPath(database.Path))!, "logs");
            var fileSink = new FileLogSink(logFolder, TimeProvider.System);
            builder.Logging.AddProvider(new SafeLoggerProvider(fileSink.Write, TimeProvider.System));
        }

        // The framework's own messages are limited to warnings and errors: its startup messages contain full folder names
        // (which include the Windows user name), and the database commands contain SQL. SameieHub logs its own start and stop.
        builder.Logging.AddFilter("Microsoft", LogLevel.Warning);
        builder.Logging.AddFilter("System", LogLevel.Warning);
        builder.Logging.AddFilter("SameieHub", LogLevel.Information);
        builder.Logging.AddFilter("Microsoft.Hosting.Lifetime", LogLevel.Warning);
    }
}

/// <summary>What a person sees when the program cannot start, and the small things about the console window.</summary>
internal static class WindowsConsole
{
    private const uint MessageBoxIconError = 0x10;

    public static void SetTitle()
    {
        if (OperatingSystem.IsWindows() && !Console.IsOutputRedirected)
        {
            Console.Title = "SameieHub";
        }
    }

    public static void ShowRunningBanner()
    {
        Console.WriteLine();
        Console.WriteLine("SameieHub kjører.");
        Console.WriteLine("Nettleseren åpnes av seg selv. Lukket du den? Start SameieHub på nytt (SameieHub.exe): da åpnes en ny fane.");
        Console.WriteLine("Velg «Avslutt SameieHub» nederst i menyen i nettleseren, lukk dette vinduet eller trykk Ctrl+C for å avslutte. Å lukke nettleseren avslutter ikke programmet.");
        Console.WriteLine("Intern testversjon: tilgangen er beskyttet lokalt, men databasen er ikke kryptert. Bruk bare fiktive data.");
        Console.WriteLine();
    }

    /// <summary>Writes the message to the window, and also shows it in a message box so it is not lost when the window closes at once.</summary>
    public static void ShowFailure(StartupFailure failure, bool unattended)
    {
        Console.Error.WriteLine();
        Console.Error.WriteLine(failure.Message);
        Console.Error.WriteLine();

        if (unattended)
        {
            return;
        }

        if (OperatingSystem.IsWindows())
        {
            MessageBoxW(IntPtr.Zero, failure.Message, "SameieHub kunne ikke starte", MessageBoxIconError);
        }
        else if (!Console.IsInputRedirected)
        {
            Console.Error.WriteLine("Trykk en tast for å lukke.");
            Console.ReadKey(intercept: true);
        }
    }

    public static void OpenBrowser(string address, ILogger logger)
    {
        try
        {
            Process.Start(new ProcessStartInfo(address) { UseShellExecute = true });
        }
        catch (Exception exception) when (exception is System.ComponentModel.Win32Exception or InvalidOperationException)
        {
            logger.LogWarning("The browser could not be opened ({ExceptionType}). Start SameieHub again to try once more.", exception.GetType().Name);
        }
    }

    /// <summary>
    /// Closing the console window with the X button does not give the program a normal shutdown: .NET only stops the host for
    /// Ctrl+C and termination requests, so Windows ended the program at once and the shutdown code never ran (tested). This
    /// handler stops the host properly and waits for it, within the few seconds Windows allows.
    /// </summary>
    public static void RegisterCloseHandler(IHostApplicationLifetime lifetime, ILogger logger)
    {
        if (!OperatingSystem.IsWindows())
        {
            return;
        }

        var stopped = new ManualResetEventSlim();
        lifetime.ApplicationStopped.Register(stopped.Set);
        _closeHandler = controlType =>
        {
            if (controlType is not (CloseEvent or LogoffEvent or ShutdownEvent))
            {
                return false;
            }

            logger.LogInformation("The console window was closed or Windows is shutting down. Stopping SameieHub.");
            lifetime.StopApplication();
            stopped.Wait(TimeSpan.FromSeconds(CloseWaitSeconds));

            return true;
        };
        SetConsoleCtrlHandler(_closeHandler, true);
    }

    private const uint CloseEvent = 2;
    private const uint LogoffEvent = 5;
    private const uint ShutdownEvent = 6;
    private const int CloseWaitSeconds = 4;

    private delegate bool ConsoleControlHandler(uint controlType);

    // Kept in a field so the garbage collector cannot remove the handler while Windows still has a pointer to it.
    private static ConsoleControlHandler? _closeHandler;

    [DllImport("kernel32.dll")]
    private static extern bool SetConsoleCtrlHandler(ConsoleControlHandler handler, bool add);

    [DllImport("user32.dll", CharSet = CharSet.Unicode)]
    private static extern int MessageBoxW(IntPtr window, string text, string caption, uint type);
}

/// <summary>
/// Opens the browser with a new launch code: <c>http://127.0.0.1:port/start#code</c>. The code is only ever passed to the browser
/// (and, for tests, to a file), never logged or printed. With <c>--unattended</c> no browser is opened; when the setting
/// <c>Launch:UrlFile</c> is given, the address is written to that file instead, so a test can play the browser's part.
/// </summary>
internal sealed class BrowserLauncher
{
    private readonly WebApplication _app;
    private readonly bool _unattended;

    public BrowserLauncher(WebApplication app, bool unattended)
    {
        _app = app;
        _unattended = unattended;
    }

    public Task OpenAsync()
    {
        var address = WindowsHost.GetAddress(_app);
        if (address == null)
        {
            return Task.CompletedTask;
        }

        var url = $"{address}{StartPage.Path}#{_app.Services.GetRequiredService<AccessSession>().CreateLaunchCode()}";
        var urlFile = WindowsHost.TestHooksAllowed() ? _app.Configuration["Launch:UrlFile"] : null;
        if (_unattended)
        {
            if (!string.IsNullOrEmpty(urlFile))
            {
                File.WriteAllText(urlFile, url);
            }
        }
        else
        {
            WindowsConsole.OpenBrowser(url, _app.Logger);
        }

        _app.Logger.LogInformation("A launch code was made for the browser.");

        return Task.CompletedTask;
    }
}
