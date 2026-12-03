using System.Runtime.InteropServices;
using Toolbox.Core.Diagnostics;

namespace Toolbox.Windows.Holder;

/// <summary>
/// The files picked in the File Explorer window that is in front, read through Windows' own
/// Shell.Application (no new packages). Reads only; nothing in Explorer is changed.
/// </summary>
internal static partial class ExplorerSelection
{
    [LibraryImport("user32.dll")]
    private static partial IntPtr GetForegroundWindow();

    [LibraryImport("user32.dll", EntryPoint = "GetClassNameW", StringMarshalling = StringMarshalling.Utf16)]
    private static partial int GetClassName(IntPtr hwnd, [Out] char[] name, int max);

    /// <summary>The paths picked in the front window when it is an Explorer window; empty otherwise (or when nothing is picked).</summary>
    public static IReadOnlyList<string> Foreground() => Of(GetForegroundWindow());

    public static IReadOnlyList<string> Of(IntPtr hwnd)
    {
        if (hwnd == IntPtr.Zero || !IsExplorerWindow(hwnd)) return [];
        var paths = new List<string>();
        object? shell = null;
        try
        {
            var type = Type.GetTypeFromProgID("Shell.Application");
            if (type is null) return [];
            shell = Activator.CreateInstance(type);
            dynamic windows = ((dynamic)shell!).Windows();
            foreach (dynamic window in windows)
            {
                try
                {
                    if ((long)window.HWND != hwnd.ToInt64()) continue;
                    dynamic selected = window.Document.SelectedItems();
                    foreach (dynamic item in selected)
                    {
                        string path = item.Path;
                        if (!string.IsNullOrEmpty(path) && !paths.Contains(path, StringComparer.OrdinalIgnoreCase)) paths.Add(path);
                    }
                }
                catch (Exception ex) when (ex is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or InvalidCastException)
                {
                    // A tab or window that is not a file view (or closed meanwhile): skip it.
                }
                finally
                {
                    if (Marshal.IsComObject(window)) Marshal.ReleaseComObject(window);
                }
            }
        }
        catch (Exception ex) when (ex is COMException or Microsoft.CSharp.RuntimeBinder.RuntimeBinderException or InvalidCastException or NotSupportedException)
        {
            Log.Warn($"Holder: could not read Explorer's selection: {ex.Message}");
        }
        finally
        {
            if (shell is not null && Marshal.IsComObject(shell)) Marshal.FinalReleaseComObject(shell);
        }
        return paths;
    }

    private static bool IsExplorerWindow(IntPtr hwnd)
    {
        var name = new char[64];
        int n = GetClassName(hwnd, name, name.Length);
        return n > 0 && new string(name, 0, n) is "CabinetWClass" or "ExploreWClass";
    }
}
