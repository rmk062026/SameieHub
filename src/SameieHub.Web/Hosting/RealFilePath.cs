using System.Runtime.InteropServices;
using System.Text;
using Microsoft.Win32.SafeHandles;

namespace SameieHub.Web.Hosting;

/// <summary>
/// Asks Windows where a path really leads, so that a junction, a symbolic link, a short (8.3) name or a substituted drive cannot
/// make one file look like another. It only reads names and attributes: nothing is created, opened for reading or changed.
/// </summary>
internal static class RealFilePath
{
    /// <summary>
    /// The real path of a full path. The part that does not exist yet is added unchanged to the real path of the part that does.
    /// Null when Windows cannot tell, for example for a broken link or a drive that is not there.
    /// </summary>
    public static string? TryResolve(string fullPath)
    {
        var missing = new Stack<string>();
        var existing = fullPath;
        while (!EntryExists(existing))
        {
            var parent = Path.GetDirectoryName(existing);
            if (parent == null)
            {
                return null;
            }

            missing.Push(Path.GetFileName(existing));
            existing = parent;
        }

        var real = TryGetFinalPath(existing);
        if (real == null)
        {
            return null;
        }

        while (missing.Count > 0)
        {
            real = Path.Combine(real, missing.Pop());
        }

        return real;
    }

    /// <summary>True when the file exists under more than one name (a hard link), so its path does not tell which data it holds.</summary>
    public static bool HasSeveralNames(string fullPath)
    {
        if (!File.Exists(fullPath))
        {
            return false;
        }

        using var handle = Open(fullPath);

        return handle.IsInvalid || !GetFileInformationByHandle(handle, out var information) || information.NumberOfLinks > 1;
    }

    // A link counts as existing even when its target is gone, because the attributes read here are those of the link itself.
    private static bool EntryExists(string path)
    {
        try
        {
            File.GetAttributes(path);

            return true;
        }
        catch (Exception exception) when (exception is FileNotFoundException or DirectoryNotFoundException)
        {
            return false;
        }
        catch (Exception exception) when (exception is IOException or UnauthorizedAccessException)
        {
            // Something is there that cannot be looked at. Opening it fails as well, and the path is then not accepted.
            return true;
        }
    }

    private static string? TryGetFinalPath(string path)
    {
        using var handle = Open(path);
        if (handle.IsInvalid)
        {
            return null;
        }

        var buffer = new StringBuilder(1024);
        var length = GetFinalPathNameByHandleW(handle, buffer, buffer.Capacity, 0);
        if (length == 0 || length >= buffer.Capacity)
        {
            return null;
        }

        return RemoveDevicePrefix(buffer.ToString());
    }

    /// <summary>Turns the form Windows answers with (<c>\\?\C:\...</c> or <c>\\?\UNC\server\...</c>) into an ordinary path.</summary>
    public static string RemoveDevicePrefix(string path)
    {
        if (path.StartsWith(@"\\?\UNC\", StringComparison.OrdinalIgnoreCase))
        {
            return @"\\" + path[8..];
        }

        return path.StartsWith(@"\\?\", StringComparison.Ordinal) ? path[4..] : path;
    }

    // No access rights are asked for, so this also works for a database that a running program has open.
    private static SafeFileHandle Open(string path)
    {
        const uint shareReadWriteDelete = 0x7;
        const uint openExisting = 3;
        const uint allowFolders = 0x02000000;

        return CreateFileW(path, 0, shareReadWriteDelete, IntPtr.Zero, openExisting, allowFolders, IntPtr.Zero);
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FileInformation
    {
        public uint FileAttributes;
        public System.Runtime.InteropServices.ComTypes.FILETIME CreationTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastAccessTime;
        public System.Runtime.InteropServices.ComTypes.FILETIME LastWriteTime;
        public uint VolumeSerialNumber;
        public uint FileSizeHigh;
        public uint FileSizeLow;
        public uint NumberOfLinks;
        public uint FileIndexHigh;
        public uint FileIndexLow;
    }

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern SafeFileHandle CreateFileW(string path, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [DllImport("kernel32.dll", CharSet = CharSet.Unicode, SetLastError = true)]
    private static extern int GetFinalPathNameByHandleW(SafeFileHandle handle, StringBuilder path, int length, uint flags);

    [DllImport("kernel32.dll", SetLastError = true)]
    private static extern bool GetFileInformationByHandle(SafeFileHandle handle, out FileInformation information);
}
