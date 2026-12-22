using Tmds.DBus.Protocol;

namespace Killendar;

/// <summary>Opens folders in the desktop's own file manager, asked over the session bus so it can select a file.</summary>
internal static class FolderView
{
    /// <summary>Opens a folder, or the folder a file is in with the file selected. With no file manager on the bus, the
    /// desktop's own program for folders opens it without the selection. The window does not wait: a file manager can
    /// take seconds to start.</summary>
    internal static void Show(string path) => Task.Run(() =>
    {
        try
        {
            var (method, folder) = Request(path);
            if (Ask(method, path)) return;
            System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(folder) { UseShellExecute = true })?.Dispose();
        }
        catch { }   // nothing on this desktop opens folders
    });

    /// <summary>What to ask the file manager for, and the folder to open when it isn't there.</summary>
    internal static (string Method, string Folder) Request(string path) =>
        Directory.Exists(path) ? ("ShowFolders", path) : ("ShowItems", Path.GetDirectoryName(Path.GetFullPath(path)) ?? "/");

    private static bool Ask(string method, string path)
    {
        try
        {
            string uri = new Uri(Path.GetFullPath(path)).AbsoluteUri;
            // One that has not answered yet is still starting and has the request. One that is not there answers with an error at once.
            Task.Run(async () =>
            {
                var bus = DBusConnection.Session;
                await bus.ConnectAsync().ConfigureAwait(false);
                await bus.CallMethodAsync(Message(bus, method, uri)).ConfigureAwait(false);
            }).Wait(TimeSpan.FromSeconds(3));
            return true;
        }
        catch { return false; }
    }

    private static MessageBuffer Message(DBusConnection bus, string method, string uri)
    {
        using var w = bus.GetMessageWriter();
        w.WriteMethodCallHeader("org.freedesktop.FileManager1", "/org/freedesktop/FileManager1", "org.freedesktop.FileManager1", method, "ass", MessageFlags.None);
        w.WriteArray(new[] { uri });
        w.WriteString("");
        return w.CreateMessage();
    }
}
