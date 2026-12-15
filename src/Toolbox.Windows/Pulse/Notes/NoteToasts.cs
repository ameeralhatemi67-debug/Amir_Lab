using System.IO;
using System.Security;
using System.Text;
using Microsoft.Win32;
using Toolbox.Core.Diagnostics;
using Windows.Data.Xml.Dom;
using Windows.UI.Notifications;

namespace Toolbox.Windows.Pulse.Notes;

/// <summary>
/// Windows notifications for Pulse Notes, through Windows' own toast API (no extra package). An
/// unpackaged app needs an AppUserModelID: it is registered for this user only, under
/// HKCU\Software\Classes\AppUserModelId, with the app's name and icon. A click on a button reaches
/// the running app; a click after the app has closed does nothing. One toast per tag replaces the
/// one before it. If Windows refuses, <see cref="Show"/> returns false and the dock's glow and card
/// carry the nudge instead.
/// </summary>
internal sealed class NoteToasts
{
    public const string AppId = "ImpLab.PulseNotes";
    private const string Group = "pulse-notes";
    private readonly Dictionary<string, ToastNotification> _live = [];
    private ToastNotifier? _notifier;
    private bool _failed;

    /// <summary>A button (or the toast itself) was clicked: its argument and the tag of the toast.</summary>
    public event Action<string, string>? Clicked;

    private bool Ready()
    {
        if (_notifier is not null) return true;
        if (_failed) return false;
        try
        {
            Register();
            _notifier = ToastNotificationManager.CreateToastNotifier(AppId);
            return true;
        }
        catch (Exception ex)
        {
            _failed = true;
            Log.Warn($"Pulse Notes could not use Windows notifications: {ex.Message}");
            return false;
        }
    }

    /// <summary>Registers the app's name and icon for its notifications (this user only).</summary>
    private static void Register()
    {
        using var key = Registry.CurrentUser.CreateSubKey(@"Software\Classes\AppUserModelId\" + AppId);
        key.SetValue("DisplayName", "Imp Lab");
        if (IconPath() is { } icon) key.SetValue("IconUri", icon);
        key.SetValue("IconBackgroundColor", "FF6D5AE6");
    }

    /// <summary>The app's icon as a PNG next to its data (made once from the exe's icon).</summary>
    private static string? IconPath()
    {
        try
        {
            var path = Path.Combine(NotesService.DataFolder, "notes-icon.png");
            if (File.Exists(path)) return path;
            if (Environment.ProcessPath is not { } exe) return null;
            using var icon = System.Drawing.Icon.ExtractAssociatedIcon(exe);
            if (icon is null) return null;
            using var big = new System.Drawing.Icon(icon, 64, 64);
            using var bitmap = big.ToBitmap();
            Directory.CreateDirectory(Path.GetDirectoryName(path)!);
            bitmap.Save(path, System.Drawing.Imaging.ImageFormat.Png);
            return path;
        }
        catch (Exception ex) when (ex is IOException or UnauthorizedAccessException or ArgumentException or System.Runtime.InteropServices.ExternalException)
        {
            return null;
        }
    }

    /// <summary>Shows a toast (replacing the one with the same tag). Returns false when Windows refused.</summary>
    public bool Show(string tag, string title, string body, IReadOnlyList<(string Label, string Argument)> buttons, string open = "open")
    {
        if (!Ready()) return false;
        try
        {
            var xml = new StringBuilder();
            xml.Append("<toast launch=\"").Append(SecurityElement.Escape(open)).Append("\" activationType=\"foreground\">");
            xml.Append("<visual><binding template=\"ToastGeneric\">");
            xml.Append("<text>").Append(SecurityElement.Escape(title)).Append("</text>");
            xml.Append("<text>").Append(SecurityElement.Escape(body)).Append("</text>");
            xml.Append("</binding></visual>");
            if (buttons.Count > 0)
            {
                xml.Append("<actions>");
                foreach (var (label, argument) in buttons.Take(5))
                    xml.Append("<action content=\"").Append(SecurityElement.Escape(label)).Append("\" arguments=\"").Append(SecurityElement.Escape(argument)).Append("\" activationType=\"foreground\"/>");
                xml.Append("</actions>");
            }
            xml.Append("</toast>");
            var doc = new XmlDocument();
            doc.LoadXml(xml.ToString());
            var toast = new ToastNotification(doc) { Tag = tag, Group = Group, ExpirationTime = DateTimeOffset.Now.AddHours(8) };
            toast.Activated += (_, args) =>
            {
                var argument = args is ToastActivatedEventArgs a ? a.Arguments : open;
                Clicked?.Invoke(string.IsNullOrEmpty(argument) ? open : argument, tag);
            };
            Remove(tag);
            _live[tag] = toast;
            _notifier!.Show(toast);
            return true;
        }
        catch (Exception ex)
        {
            Log.Warn($"Pulse Notes could not show a notification: {ex.Message}");
            return false;
        }
    }

    /// <summary>Takes a toast off the screen and out of the notification centre.</summary>
    public void Remove(string tag)
    {
        _live.Remove(tag);
        if (_notifier is null) return;
        try { ToastNotificationManager.History.Remove(tag, Group, AppId); }
        catch (Exception ex) { Log.Warn($"Pulse Notes could not remove a notification: {ex.Message}"); }
    }
}
