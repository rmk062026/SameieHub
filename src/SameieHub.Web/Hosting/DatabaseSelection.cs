using System.Text.RegularExpressions;
using SameieHub.Infrastructure.Demo;
using SameieHub.Infrastructure.Persistence;

namespace SameieHub.Web.Hosting;

/// <summary>What kind of program is running. Only a finished Windows version may use the ordinary database on its own.</summary>
internal enum ProgramBuild
{
    /// <summary>Everything that is not the published Windows program: <c>dotnet run</c>, the demo scripts and the tests.</summary>
    Development,

    /// <summary>A published Windows program with a pre-release version, such as <c>2.0.0-alpha.3</c>.</summary>
    PreviewWindows,

    /// <summary>A published Windows program with a finished version, such as <c>2.0.0</c>.</summary>
    ReleaseWindows
}

internal enum DatabaseKind
{
    Ordinary,
    Development,
    Demo,
    Other
}

internal enum DatabaseRefusal
{
    None,
    OrdinaryDatabaseInDevelopment,
    OrdinaryDatabaseInPreviewVersion,
    NotALocalFilePath,
    PathCannotBeVerified
}

/// <summary>The fixed database locations of this Windows user. Tests give their own, so they never point at real data.</summary>
internal sealed record DatabasePaths(string Ordinary, string Development, string Demo)
{
    public static DatabasePaths ForThisUser()
    {
        return new DatabasePaths(DatabaseLocation.GetDefaultPath(), DatabaseLocation.GetDevelopmentPath(), DemoDatabaseLocation.GetPath());
    }
}

/// <summary>
/// Decides which database the program uses, before anything is created, opened or migrated. The ordinary database holds the
/// user's real data and belongs to finished Windows versions. A development start or a preview version that points at it,
/// or at another file in its folder (which would share the restore and log folders), is refused.
/// </summary>
/// <remarks>
/// Both the path as written and the place Windows says it leads to are compared (<see cref="RealFilePath"/>). The check is made
/// once, at start-up: it guards against mistakes, not against someone who changes links while the program runs.
/// </remarks>
internal sealed record DatabaseSelection(string Path, DatabaseKind Kind, DatabaseRefusal Refusal)
{
    /// <summary>The deliberate choice that lets a development start use the ordinary database. It is never read from the environment.</summary>
    public const string AllowOrdinarySwitchName = "--allow-ordinary-database";

    /// <summary>Writes which database a start would use, and ends without creating or opening anything.</summary>
    public const string ShowSwitchName = "--show-database";

    public bool IsAllowed => Refusal == DatabaseRefusal.None;

    public static DatabaseSelection ForThisProgram(IConfiguration configuration, string[] args)
    {
        var assembly = typeof(DatabaseSelection).Assembly;
        var build = BuildOf(WindowsHost.IsPublishedWindowsBuild(assembly), AppVersion.Describe(assembly));

        return Choose(configuration["Database:Path"], build, args.Contains(AllowOrdinarySwitchName), DatabasePaths.ForThisUser());
    }

    /// <summary>A published program is only a release when its version is three numbers. Anything else is a preview.</summary>
    public static ProgramBuild BuildOf(bool isPublishedWindowsBuild, string version)
    {
        if (!isPublishedWindowsBuild)
        {
            return ProgramBuild.Development;
        }

        return Regex.IsMatch(version, @"^\d+\.\d+\.\d+$") ? ProgramBuild.ReleaseWindows : ProgramBuild.PreviewWindows;
    }

    /// <param name="configuredPath">The setting <c>Database:Path</c> (or the environment variable <c>Database__Path</c>), if given.</param>
    /// <param name="build">The kind of program that is starting.</param>
    /// <param name="allowOrdinary">True when <see cref="AllowOrdinarySwitchName"/> was given. Only a development start can use it.</param>
    /// <param name="paths">The fixed database locations.</param>
    public static DatabaseSelection Choose(string? configuredPath, ProgramBuild build, bool allowOrdinary, DatabasePaths paths)
    {
        var path = configuredPath;
        if (string.IsNullOrWhiteSpace(path))
        {
            path = build == ProgramBuild.Development ? paths.Development : paths.Ordinary;
        }

        // A finished Windows version behaves exactly as before: the path is used as it is written.
        if (build == ProgramBuild.ReleaseWindows)
        {
            return new DatabaseSelection(path, KindOf(path, paths), DatabaseRefusal.None);
        }

        // Only a plain path can be checked. SQLite would also accept forms that lead somewhere else than they seem to.
        if (!IsPlainLocalFilePath(path))
        {
            return new DatabaseSelection(path, DatabaseKind.Other, DatabaseRefusal.NotALocalFilePath);
        }

        return CheckWhereItLeads(System.IO.Path.GetFullPath(path), build, allowOrdinary, paths);
    }

    private static DatabaseSelection CheckWhereItLeads(string fullPath, ProgramBuild build, bool allowOrdinary, DatabasePaths paths)
    {
        // Checked again, because some written forms only show what they are after being made full. A colon after the drive
        // letter names a hidden stream of a file or folder, which would not compare as the folder it belongs to.
        if (!IsPlainLocalFilePath(fullPath) || fullPath.IndexOf(':', 2) >= 0)
        {
            return new DatabaseSelection(fullPath, DatabaseKind.Other, DatabaseRefusal.NotALocalFilePath);
        }

        var kind = KindOf(fullPath, paths);
        var realPath = RealFilePath.TryResolve(fullPath);
        var leadsToOrdinary = LeadsToOrdinary(realPath, paths);
        if (kind == DatabaseKind.Ordinary || leadsToOrdinary == true)
        {
            return new DatabaseSelection(fullPath, DatabaseKind.Ordinary, RefusalForOrdinary(build, allowOrdinary));
        }

        if (realPath == null || leadsToOrdinary == null || RealFilePath.HasSeveralNames(realPath))
        {
            return new DatabaseSelection(fullPath, kind, DatabaseRefusal.PathCannotBeVerified);
        }

        // A drive letter can stand for a network folder, which cannot be compared with a local one.
        var refusal = IsPlainLocalFilePath(realPath) ? DatabaseRefusal.None : DatabaseRefusal.NotALocalFilePath;

        return new DatabaseSelection(fullPath, kind, refusal);
    }

    /// <summary>Null when Windows cannot tell where the path or the ordinary database really is.</summary>
    private static bool? LeadsToOrdinary(string? realPath, DatabasePaths paths)
    {
        var ordinary = System.IO.Path.GetFullPath(paths.Ordinary);
        var realFolder = RealFilePath.TryResolve(System.IO.Path.GetDirectoryName(ordinary)!);
        var realDatabase = RealFilePath.TryResolve(ordinary);
        if (realPath == null || realFolder == null || realDatabase == null)
        {
            return null;
        }

        return IsInFolder(realPath, realFolder) || IsSamePath(realPath, realDatabase);
    }

    /// <summary>One line for the console. It contains the full path, so it is not written to the log file.</summary>
    public string Describe()
    {
        var name = Kind switch
        {
            DatabaseKind.Ordinary => "den ordinære databasen",
            DatabaseKind.Development => "utviklingsdatabasen",
            DatabaseKind.Demo => "demodatabasen",
            _ => "en egen databasefil"
        };

        return $"Database: {name} ({Path})";
    }

    private static DatabaseRefusal RefusalForOrdinary(ProgramBuild build, bool allowOrdinary)
    {
        if (build == ProgramBuild.PreviewWindows)
        {
            return DatabaseRefusal.OrdinaryDatabaseInPreviewVersion;
        }

        return allowOrdinary ? DatabaseRefusal.None : DatabaseRefusal.OrdinaryDatabaseInDevelopment;
    }

    private static bool IsPlainLocalFilePath(string path)
    {
        var isNetworkOrDevicePath = path.StartsWith(@"\\", StringComparison.Ordinal) || path.StartsWith("//", StringComparison.Ordinal);
        var isSqliteAddress = path.StartsWith("file:", StringComparison.OrdinalIgnoreCase) || path.StartsWith(':');

        return !isNetworkOrDevicePath && !isSqliteAddress && !path.Contains(';') && !path.Contains('|');
    }

    private static DatabaseKind KindOf(string path, DatabasePaths paths)
    {
        var fullPath = System.IO.Path.GetFullPath(path);
        if (IsInFolderOf(fullPath, paths.Ordinary))
        {
            return DatabaseKind.Ordinary;
        }

        if (IsSamePath(fullPath, paths.Demo))
        {
            return DatabaseKind.Demo;
        }

        return IsSamePath(fullPath, paths.Development) ? DatabaseKind.Development : DatabaseKind.Other;
    }

    private static bool IsInFolderOf(string fullPath, string databasePath)
    {
        return IsInFolder(fullPath, System.IO.Path.GetDirectoryName(System.IO.Path.GetFullPath(databasePath))!);
    }

    private static bool IsInFolder(string fullPath, string folder)
    {
        return IsSamePath(fullPath, folder)
            || fullPath.StartsWith(folder + System.IO.Path.DirectorySeparatorChar, StringComparison.OrdinalIgnoreCase);
    }

    private static bool IsSamePath(string fullPath, string other)
    {
        return string.Equals(fullPath, System.IO.Path.GetFullPath(other), StringComparison.OrdinalIgnoreCase);
    }
}
