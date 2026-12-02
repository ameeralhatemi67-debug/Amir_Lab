using System.Runtime.InteropServices;
using Microsoft.Win32.SafeHandles;
using Toolbox.Core.Holder;

namespace Toolbox.Windows.Holder;

/// <summary>
/// File identity from Windows: the volume serial and the 128-bit file ID (GetFileInformationByHandleEx,
/// FileIdInfo), and the way back from an ID to the file's current path (OpenFileById, then
/// GetFinalPathNameByHandle). File systems without IDs (some network shares, exFAT) answer null,
/// and the Holder follows those by path only.
/// </summary>
internal sealed partial class WindowsFileIdentity : IFileIdentity
{
    private const uint FILE_READ_ATTRIBUTES = 0x80;
    private const uint SHARE_ALL = 7;
    private const uint OPEN_EXISTING = 3;
    private const uint FILE_FLAG_BACKUP_SEMANTICS = 0x02000000;
    private const int FileIdInfo = 18;
    private const int ExtendedFileIdType = 2;

    [StructLayout(LayoutKind.Sequential)]
    private struct FILE_ID_INFO
    {
        public ulong VolumeSerialNumber;
        public ulong FileIdLow;
        public ulong FileIdHigh;
    }

    [StructLayout(LayoutKind.Sequential)]
    private struct FILE_ID_DESCRIPTOR
    {
        public uint dwSize;
        public int Type;
        public ulong IdLow;
        public ulong IdHigh;
    }

    [LibraryImport("kernel32.dll", EntryPoint = "CreateFileW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial SafeFileHandle CreateFile(string name, uint access, uint share, IntPtr security, uint disposition, uint flags, IntPtr template);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    [return: MarshalAs(UnmanagedType.Bool)]
    private static partial bool GetFileInformationByHandleEx(SafeFileHandle file, int infoClass, out FILE_ID_INFO info, uint size);

    [LibraryImport("kernel32.dll", SetLastError = true)]
    private static partial SafeFileHandle OpenFileById(SafeFileHandle volumeHint, ref FILE_ID_DESCRIPTOR id, uint access, uint share, IntPtr security, uint flags);

    [LibraryImport("kernel32.dll", EntryPoint = "GetFinalPathNameByHandleW", StringMarshalling = StringMarshalling.Utf16, SetLastError = true)]
    private static partial uint GetFinalPathNameByHandle(SafeFileHandle file, [Out] char[] path, uint length, uint flags);

    public FileIdentity? Read(string path)
    {
        try
        {
            using var handle = Open(path);
            if (handle.IsInvalid) return null;
            if (!GetFileInformationByHandleEx(handle, FileIdInfo, out var info, (uint)Marshal.SizeOf<FILE_ID_INFO>())) return null;
            if (info.FileIdLow == 0 && info.FileIdHigh == 0) return null;
            return new FileIdentity(info.VolumeSerialNumber.ToString("X16"), info.FileIdHigh.ToString("X16") + info.FileIdLow.ToString("X16"));
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    public string? PathFor(FileIdentity id, string hintPath)
    {
        try
        {
            var root = IOPath.GetPathRoot(hintPath);
            if (string.IsNullOrEmpty(root) || id.FileId.Length != 32) return null;
            if (!ulong.TryParse(id.FileId.AsSpan(0, 16), System.Globalization.NumberStyles.HexNumber, null, out var high)
                || !ulong.TryParse(id.FileId.AsSpan(16, 16), System.Globalization.NumberStyles.HexNumber, null, out var low)) return null;
            using var volume = Open(root);
            if (volume.IsInvalid) return null;
            var descriptor = new FILE_ID_DESCRIPTOR { dwSize = (uint)Marshal.SizeOf<FILE_ID_DESCRIPTOR>(), Type = ExtendedFileIdType, IdLow = low, IdHigh = high };
            using var file = OpenFileById(volume, ref descriptor, FILE_READ_ATTRIBUTES, SHARE_ALL, IntPtr.Zero, FILE_FLAG_BACKUP_SEMANTICS);
            if (file.IsInvalid) return null;
            var buffer = new char[1024];
            uint length = GetFinalPathNameByHandle(file, buffer, (uint)buffer.Length, 0);
            if (length == 0) return null;
            if (length >= buffer.Length)
            {
                buffer = new char[length + 1];
                length = GetFinalPathNameByHandle(file, buffer, (uint)buffer.Length, 0);
                if (length == 0 || length >= buffer.Length) return null;
            }
            var path = new string(buffer, 0, (int)length);
            if (path.StartsWith(@"\\?\UNC\", StringComparison.Ordinal)) path = @"\\" + path[8..];
            else if (path.StartsWith(@"\\?\", StringComparison.Ordinal)) path = path[4..];
            // Only the same file counts (an ID can be re-used by a different file after a delete).
            return Read(path) is { } now && now == id ? path : null;
        }
        catch (Exception ex) when (ex is ArgumentException or IOException or UnauthorizedAccessException)
        {
            return null;
        }
    }

    /// <summary>A handle that reads no data and locks nothing (works for folders too).</summary>
    private static SafeFileHandle Open(string path) =>
        CreateFile(path, FILE_READ_ATTRIBUTES, SHARE_ALL, IntPtr.Zero, OPEN_EXISTING, FILE_FLAG_BACKUP_SEMANTICS, IntPtr.Zero);
}
