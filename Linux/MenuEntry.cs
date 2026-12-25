using System.ComponentModel;
using System.Diagnostics;
using System.Security.Cryptography;
using System.Text;
using Killendar.Services;

namespace Killendar;

/// <summary>
/// The menu entry a copy run from a folder or an AppImage keeps in the person's applications folder. The desktop knows a program
/// by such an entry, and the right-click list on the dock or taskbar icon is in it. The entry is hidden from the menu and starts
/// this copy, also for a double-click on a calendar. The list is the one in the packages' own entry, Linux/Package/Killendar.desktop.
/// </summary>
internal static class MenuEntry
{
    private const string Name = "Killendar.desktop", Packaged = "/opt/Killendar/Killendar", Check = "X-Killendar-Check=", Ics = "text/calendar";

    /// <summary>What lies beside the entry: the icon it names, what a .kcal file is, and the icon of such a file. Only a package puts
    /// these among the system's own.</summary>
    internal sealed record Files(byte[] Icon, byte[] Types, byte[] Page)
    {
        // The entry names the sum of each, so a later start knows what Killendar has put there.
        internal IEnumerable<(string Key, string Path, byte[] Content)> In(string home) =>
        [
            ("X-Killendar-Icon=", Path.Combine(home, "icons", "hicolor", "128x128", "apps", "killendar.png"), Icon),
            ("X-Killendar-Page=", Path.Combine(home, "icons", "hicolor", "256x256", "mimetypes", "application-x-killendar.png"), Page),
            ("X-Killendar-Types=", Path.Combine(home, "mime", "packages", "killendar.xml"), Types),
        ];
    }

    /// <param name="Home">The person's data folder.</param>
    /// <param name="Shared">The system's data folders.</param>
    /// <param name="Lists">Where the person, the desktop and the system say which app opens what.</param>
    /// <param name="Read">Runs a program that reads a folder again.</param>
    internal sealed record Desktop(string Home, string[] Shared, string[] Lists, Action<string, string> Read);

    /// <summary>Brings this copy's entry up to date. A packaged copy only takes away one that an earlier folder copy left.</summary>
    internal static void Keep()
    {
        try
        {
            // An AppImage runs from a folder that is gone when it ends, so the command is the AppImage file.
            if ((LinuxUpdate.AppImage() ?? Environment.ProcessPath) is not { } program || Path.GetFileName(program) == "dotnet") return;
            static string Own(string name, params string[] usual) => Environment.GetEnvironmentVariable(name) is { Length: > 0 } set ? set
                : Path.Combine([Environment.GetFolderPath(Environment.SpecialFolder.UserProfile), .. usual]);
            string home = Own("XDG_DATA_HOME", ".local", "share");
            string[] shared = [.. Shared(Environment.GetEnvironmentVariable("XDG_DATA_DIRS"), home)];
            string[] lists = [.. Lists(Environment.GetEnvironmentVariable("XDG_CURRENT_DESKTOP"), Own("XDG_CONFIG_HOME", ".config"), Environment.GetEnvironmentVariable("XDG_CONFIG_DIRS"), [home, .. shared])];
            var (packaged, carried) = Carried();
            if (Keep(new(home, shared, lists, Read), packaged, Quote(program), carried))
                _ = Task.Delay(GnomeKnows).ContinueWith(_ => Again(home), TaskScheduler.Default);
        }
        catch (Exception error) { Trace.WriteLine("Killendar: the menu entry wasn't written. " + error.Message); }
    }

    // Nobody waits for it. A desktop that doesn't have the program looks at the folders by itself, or doesn't know the files.
    private static void Read(string program, string folder)
    {
        try { Process.Start(new ProcessStartInfo("sh", ["-c", "\"$0\" \"$1\" > /dev/null 2>&1", program, folder]))?.Dispose(); }
        catch (Exception error) when (error is Win32Exception or InvalidOperationException) { }
    }

    // GNOME reads a new entry five seconds after it is written.
    private static readonly TimeSpan GnomeKnows = TimeSpan.FromSeconds(12);

    /// <summary>Writes the entry once more as it is, after GNOME has read it. GNOME then goes over the windows that opened before
    /// it knew the program, the newest first. A dialog takes the icon of the window it belongs to, which is still a gear at that
    /// moment, and would keep it until it closes. The second time, the window has its own.</summary>
    internal static void Again(string home)
    {
        string own = Path.Combine(home, "applications", Name);
        try { if (File.ReadAllText(own) is var written && Ours(written)) Put(own, Encoding.UTF8.GetBytes(written)); }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
    }

    /// <summary>The folders a package can have its entry in. Some terminals leave the system's own out of XDG_DATA_DIRS.</summary>
    internal static IEnumerable<string> Shared(string? dirs, string home) =>
        $"{dirs}:/usr/local/share:/usr/share".Split(':', StringSplitOptions.RemoveEmptyEntries)
            // Some desktops search the person's own folder here too, and the file in it is no package's.
            .Where(dir => Path.TrimEndingDirectorySeparator(dir) != Path.TrimEndingDirectorySeparator(home));

    /// <summary>The lists that say which app opens what, the ones that count more first. Each desktop can have one of its own beside the common one.</summary>
    internal static IEnumerable<string> Lists(string? desktop, string config, string? configs, IEnumerable<string> data)
    {
        string[] names = [.. (desktop ?? "").Split(':', StringSplitOptions.RemoveEmptyEntries).Select(d => d.ToLowerInvariant() + "-mimeapps.list"), "mimeapps.list"];
        return ((string[])[config, .. (configs is { Length: > 0 } ? configs : "/etc/xdg").Split(':', StringSplitOptions.RemoveEmptyEntries), .. data.Select(Applications)])
            .SelectMany(folder => names.Select(name => Path.Combine(folder, name)));
    }

    private static string Applications(string data) => Path.Combine(data, "applications");

    /// <summary>The packages' entry and what they put beside it, which the app has in it.</summary>
    internal static (string Packaged, Files Beside) Carried()
    {
        static byte[] Bytes(string name)
        {
            using var stream = typeof(MenuEntry).Assembly.GetManifestResourceStream(name)!;
            using var bytes = new MemoryStream();
            stream.CopyTo(bytes);
            return bytes.ToArray();
        }
        return (Encoding.UTF8.GetString(Bytes(Name)), new(Bytes("killendar.png"), Bytes("killendar-mime.xml"), Bytes("application-x-killendar.png")));
    }

    /// <summary>
    /// Whether the entry may name .ics files. They belong to every calendar app, so on Windows Killendar only offers itself for them.
    /// Here an entry among the person's own comes before the system's. So it can only do that if no other app is there for them, or if
    /// somebody has chosen the one that opens them.
    /// </summary>
    private static bool MayOfferIcs(Desktop desktop)
    {
        string[] folders = [.. desktop.Shared.Append(desktop.Home).Select(Applications)];
        return folders.All(folder => Apps(Path.Combine(folder, "mimeinfo.cache"), "[MIME Cache]").All(app => app == Name))
            || desktop.Lists.Any(list => Apps(list, "[Default Applications]").Any(app => folders.Any(folder => File.Exists(Path.Combine(folder, app)))));
    }

    // Which apps a list names for .ics files in one of its groups.
    private static IEnumerable<string> Apps(string list, string group) => !File.Exists(list) ? [] :
        File.ReadLines(list).SkipWhile(line => line.Trim() != group).Skip(1).TakeWhile(line => !line.StartsWith('['))
            .Where(line => line.StartsWith(Ics + "=", StringComparison.Ordinal))
            .SelectMany(line => line[(Ics.Length + 1)..].Split(';', StringSplitOptions.RemoveEmptyEntries | StringSplitOptions.TrimEntries));

    /// <summary>A path of plain characters needs no quotes. Inside quotes these four still mean something.</summary>
    internal static string Quote(string path) => path.All(c => char.IsLetterOrDigit(c) || "/._-+,:@%".Contains(c)) ? path
        : "\"" + string.Concat(path.Select(c => c is '\\' or '"' or '`' or '$' ? "\\" + c : c.ToString())) + "\"";

    private static string Text(string packaged, string command, bool offersIcs, string sums)
    {
        // The file format reads each backslash twice, and % starts a field.
        string exec = command.Replace("\\", "\\\\").Replace("%", "%%");
        packaged = packaged.Replace("\r\n", "\n");
        string actions = packaged.Split('\n').First(line => line.StartsWith("Actions=", StringComparison.Ordinal));
        string list = packaged[packaged.IndexOf("\n[Desktop Action ", StringComparison.Ordinal)..].Replace("Exec=" + Packaged, "Exec=" + exec);
        string text = "[Desktop Entry]\nType=Application\nName=Killendar\nComment=A calendar with no account, kept on this computer\n" +
            $"Exec={exec} %f\nIcon=killendar\nCategories=Office;Calendar;\nMimeType=application/x-killendar;{(offersIcs ? Ics + ";" : "")}\n" +
            $"StartupWMClass=Killendar\nNoDisplay=true\n{actions}\n{sums}";
        return $"{text}{Check}{Sum(text + list)}\n{list}";
    }

    /// <summary>Writes this copy's entry and what lies beside it, or brings them up to date after the copy moved or was updated. The entry
    /// goes once a package has its own, whose place in the menu it would take. One the person changed is left alone.</summary>
    /// <param name="packaged">The packages' entry.</param>
    /// <param name="command">What starts this copy, as a shell reads it.</param>
    /// <returns>Whether the desktop had no entry for this program until now.</returns>
    internal static bool Keep(Desktop desktop, string packaged, string command, Files beside)
    {
        string home = desktop.Home, folder = Applications(home), own = Path.Combine(folder, Name);
        try
        {
            string? written = File.Exists(own) ? File.ReadAllText(own) : null;
            if (written != null && !Ours(written)) return false;
            if (desktop.Shared.Any(dir => File.Exists(Path.Combine(Applications(dir), Name))))
            {
                if (written == null) return false;
                // The icon goes first, so the desktop finds the package's when it sees the entry go.
                foreach (var one in beside.In(home))
                    try { if (Wrote(one, written)) { File.Delete(one.Path); Tell(home); } }
                    catch (Exception error) when (error is IOException or UnauthorizedAccessException) { }
                File.Delete(own);
                ReadAgain();
                return false;
            }
            // The icon goes first, so it's there when the desktop reads the entry.
            bool isNew = false;
            string sums = "";
            foreach (var one in beside.In(home)) sums += one.Key + Sum(Place(home, one, written, ref isNew)) + "\n";
            string entry = Text(packaged, command, MayOfferIcs(desktop), sums);
            if (written != entry)
            {
                Directory.CreateDirectory(folder);
                Put(own, Encoding.UTF8.GetBytes(entry));
                isNew = true;
            }
            if (isNew) ReadAgain();
            return written == null;
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { return false; }

        // Which app opens a file is in a list that these two make of all entries and types.
        void ReadAgain()
        {
            desktop.Read("update-mime-database", Path.Combine(home, "mime"));
            desktop.Read("update-desktop-database", folder);
        }
    }

    /// <summary>Puts one of the files beside the entry, unless the person has one of their own there.</summary>
    /// <returns>What the entry says is there. An older one that can't be replaced is named as it is, so a later start still knows it.</returns>
    private static byte[] Place(string home, (string Key, string Path, byte[] Content) one, string? written, ref bool isNew)
    {
        byte[] there = one.Content;
        try
        {
            if (!File.Exists(one.Path)) Directory.CreateDirectory(Path.GetDirectoryName(one.Path)!);
            else if (!Wrote(one, written) || (there = File.ReadAllBytes(one.Path)).AsSpan().SequenceEqual(one.Content)) return there;
            Put(one.Path, one.Content);
            there = one.Content;
            isNew = true;
            Tell(home);
        }
        catch (Exception error) when (error is IOException or UnauthorizedAccessException) { /* The list works without it. */ }
        return there;
    }

    // GNOME reads its icons again only once the date of this folder changes, and a file further down leaves it alone.
    private static void Tell(string home) => Directory.SetLastWriteTimeUtc(Path.Combine(home, "icons", "hicolor"), DateTime.UtcNow);

    // A disk that fills up leaves no half-written file, which a later start would take for the person's own.
    private static void Put(string file, byte[] content)
    {
        string part = file + ".part";
        try
        {
            File.WriteAllBytes(part, content);
            File.Move(part, file, overwrite: true);
        }
        catch { File.Delete(part); throw; }
    }

    // Whether the file is one Killendar put there: this version's, or the one the entry was written with.
    private static bool Wrote((string Key, string Path, byte[] Content) one, string? written) => File.Exists(one.Path) && Sum(File.ReadAllBytes(one.Path)) is var sum
        && (sum == Sum(one.Content) || written?.Contains($"\n{one.Key}{sum}\n") == true);

    // An entry carries the sum of its own text, so one the person changed, or wrote, doesn't match.
    private static bool Ours(string written) =>
        written.Split('\n').FirstOrDefault(line => line.StartsWith(Check, StringComparison.Ordinal)) is { } check
            && check == Check + Sum(written.Replace(check + "\n", ""));

    private static string Sum(string text) => Sum(Encoding.UTF8.GetBytes(text));
    private static string Sum(byte[] bytes) => Convert.ToHexStringLower(SHA256.HashData(bytes))[..16];
}
