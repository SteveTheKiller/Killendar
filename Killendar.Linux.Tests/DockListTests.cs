using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Xunit;

namespace Killendar.Linux.Tests
{
    /// <summary>The right-click list on the dock or taskbar icon, as the packages' menu entry has it.</summary>
    public sealed class DockListTests
    {
        internal static readonly string Packaged = File.ReadAllText(Path.Combine(Repository(), "Linux", "Package", "Killendar.desktop"));
        private static string Repository([CallerFilePath] string here = "") => Path.GetDirectoryName(Path.GetDirectoryName(here))!;

        /// <summary>Each action, the app's own words for it, and what it starts Killendar with.</summary>
        internal static readonly (string Id, string Text, string Argument)[] Actions =
        [
            ("new", "Str_Side_New", "--new-appointment"),
            ("today", "Str_KS_Today", "--today"),
            ("search", "Str_KS_Search", "--search"),
            ("exit", "Str_Tray_Exit", "--exit"),
        ];

        internal static Dictionary<string, Dictionary<string, string>> Groups(string text)
        {
            var groups = new Dictionary<string, Dictionary<string, string>>();
            Dictionary<string, string>? group = null;
            foreach (string line in text.Split('\n').Where(l => l.Length > 0))
                if (line[0] == '[') groups.Add(line[1..^1], group = []);
                else group!.Add(line[..line.IndexOf('=')], line[(line.IndexOf('=') + 1)..]);   // Add throws on a key written twice
            return groups;
        }

        // The language a desktop asks for. Killendar has one Portuguese and one Norwegian, and two kinds of Chinese.
        private static string NameKey(string file) => Path.GetFileNameWithoutExtension(file) switch
        {
            "en-US" => "Name",
            "zh-CN" => "Name[zh_CN]",
            "zh-TW" => "Name[zh_TW]",
            var tag => $"Name[{tag.Split('-')[0]}]",
        };

        private static string Words(string file, string key) =>
            XDocument.Load(file).Root!.Elements().Single(e => e.Attributes().Any(a => a.Name.LocalName == "Key" && a.Value == key)).Value;

        [Fact]
        public void EveryActionHasItsCommandItsIconAndTheAppsOwnWords()
        {
            var groups = Groups(Packaged);
            Assert.Equal("new;today;search;exit;", groups["Desktop Entry"]["Actions"]);
            Assert.Equal(Actions.Length + 1, groups.Count);
            string[] languages = Directory.GetFiles(Path.Combine(Repository(), "Strings"), "*.xaml");
            Assert.Equal(28, languages.Length);
            foreach (var (id, text, argument) in Actions)
            {
                var group = groups["Desktop Action " + id];
                Assert.Equal("/opt/Killendar/Killendar " + argument, group["Exec"]);
                Assert.NotEmpty(group["Icon"]);
                foreach (string file in languages) Assert.Equal((NameKey(file), Words(file, text)), (NameKey(file), group.GetValueOrDefault(NameKey(file))));
                Assert.Equal(languages.Length + 2, group.Count);
                if (argument != Program.Exit) Assert.Equal(argument, DockList.From([argument]));
            }
            Assert.Null(DockList.From(["work.kcal"]));
        }

        // ---- The entry a copy run from a folder or an AppImage keeps for itself (Linux/MenuEntry.cs) ----

        private static readonly byte[] Icon = [1, 2, 3], Newer = [6, 7, 8], Chosen = [4, 5], Kinds = [9, 9], Sheet = [10];

        /// <summary>A person's data folder and the system's, both empty.</summary>
        private sealed class Folders : IDisposable
        {
            private readonly string _work = Path.Combine(Path.GetTempPath(), "Killendar-dock-" + Guid.NewGuid().ToString("N"));
            private string System => Path.Combine(_work, "system");
            internal string Home => Path.Combine(_work, "home");
            internal string Entry => Path.Combine(Home, "applications", "Killendar.desktop");
            internal string Picture => Path.Combine(Home, "icons", "hicolor", "128x128", "apps", "killendar.png");
            internal string Text => File.ReadAllText(Entry);
            internal string Types => Path.Combine(Home, "mime", "packages", "killendar.xml");
            internal string Page => Path.Combine(Home, "icons", "hicolor", "256x256", "mimetypes", "application-x-killendar.png");
            internal string Opens => Groups(Text)["Desktop Entry"]["MimeType"];
            /// <summary>What the desktop was asked to read again.</summary>
            internal readonly List<string> Read = [];
            private string Lists => Path.Combine(_work, "mimeapps.list");
            internal bool Keep(string command = "/new/Killendar", byte[]? icon = null, string? packaged = null, byte[]? types = null) =>
                MenuEntry.Keep(new(Home, [System], [Lists], (program, folder) => Read.Add(program + " " + Path.GetRelativePath(Home, folder))), packaged ?? Packaged, command, new(icon ?? Icon, types ?? Kinds, Sheet));
            /// <summary>Another calendar app is there, or only its line in the list of what opens .ics files.</summary>
            internal void Other(bool isThere, bool isChosen)
            {
                Directory.CreateDirectory(Path.Combine(System, "applications"));
                if (isThere)
                {
                    File.WriteAllText(Path.Combine(System, "applications", "org.gnome.Calendar.desktop"), "[Desktop Entry]\n");
                    File.WriteAllText(Path.Combine(System, "applications", "mimeinfo.cache"), "[MIME Cache]\ntext/calendar=org.gnome.Calendar.desktop;\ntext/plain=editor.desktop;\n");
                }
                if (isChosen) File.WriteAllText(Lists, "[Added Associations]\ntext/calendar=editor.desktop;\n\n[Default Applications]\ntext/plain=editor.desktop\ntext/calendar=gone.desktop;org.gnome.Calendar.desktop;\n");
            }
            internal void Install()
            {
                Directory.CreateDirectory(Path.Combine(System, "applications"));
                File.WriteAllText(Path.Combine(System, "applications", "Killendar.desktop"), Packaged);
            }
            internal bool Has(byte[] icon) => File.Exists(Picture) && File.ReadAllBytes(Picture).SequenceEqual(icon);
            public void Dispose() { if (Directory.Exists(_work)) Directory.Delete(_work, true); }
        }

        [Fact]
        public void AFolderCopysEntryStartsThatCopyAndStaysOutOfTheMenu()
        {
            using var folders = new Folders();
            folders.Keep("/home/me/Killendar/Killendar");
            var packaged = Groups(Packaged);
            var own = Groups(folders.Text);
            var entry = own["Desktop Entry"];
            Assert.Equal("true", entry["NoDisplay"]);
            Assert.Equal("/home/me/Killendar/Killendar %f", entry["Exec"]);
            Assert.Equal(packaged["Desktop Entry"]["StartupWMClass"], entry["StartupWMClass"]);
            Assert.Equal(packaged["Desktop Entry"]["Actions"], entry["Actions"]);
            Assert.DoesNotContain("/opt/", folders.Text);
            foreach (var (id, _, argument) in Actions)
            {
                Assert.Equal("/home/me/Killendar/Killendar " + argument, own["Desktop Action " + id]["Exec"]);
                Assert.Equal(packaged["Desktop Action " + id]["Name[de]"], own["Desktop Action " + id]["Name[de]"]);
            }
            // The entry names its icon, and only a package puts that among the desktop's own.
            Assert.Equal(Path.GetFileNameWithoutExtension(folders.Picture), entry["Icon"]);
            Assert.True(folders.Has(Icon));
            Assert.Single(Directory.GetFileSystemEntries(Path.GetDirectoryName(folders.Picture)!));
        }

        /// <summary>A double-click on a calendar opens this copy, as it does on Windows. The desktop reads both folders again only when something is new.</summary>
        [Fact]
        public void AFolderCopyOpensCalendarFiles()
        {
            using var folders = new Folders();
            folders.Keep();
            Assert.StartsWith("application/x-killendar;", folders.Opens);
            Assert.Equal(Kinds, File.ReadAllBytes(folders.Types));
            Assert.Equal(Sheet, File.ReadAllBytes(folders.Page));
            string[] both = ["update-mime-database mime", "update-desktop-database applications"];
            Assert.Equal(both, folders.Read);
            folders.Read.Clear();
            folders.Keep();
            Assert.Empty(folders.Read);
            folders.Keep(types: Newer);
            Assert.Equal(Newer, File.ReadAllBytes(folders.Types));
            Assert.Equal(both, folders.Read);

            // One that the person changed stays, and so does everything else that isn't ours.
            File.WriteAllBytes(folders.Types, Chosen);
            folders.Keep();
            Assert.Equal(Chosen, File.ReadAllBytes(folders.Types));
            folders.Read.Clear();
            folders.Install();
            folders.Keep("/opt/Killendar/Killendar");
            Assert.Equal(Chosen, File.ReadAllBytes(folders.Types));
            Assert.False(File.Exists(folders.Page));
            Assert.Equal(both, folders.Read);
        }

        /// <summary>
        /// Every calendar app opens .ics files, and the one that does it now goes on. An entry among the person's own comes before the
        /// system's, so it would take them over, unless somebody or the desktop has chosen an app that's there.
        /// </summary>
        [Theory]
        [InlineData(false, false, true)]
        [InlineData(true, false, false)]
        [InlineData(true, true, true)]
        [InlineData(false, true, true)]
        public void IcsFilesStayWithTheAppThatOpensThem(bool isThere, bool isChosen, bool isOffered)
        {
            using var folders = new Folders();
            folders.Other(isThere, isChosen);
            folders.Keep();
            Assert.Equal("application/x-killendar;" + (isOffered ? "text/calendar;" : ""), folders.Opens);
        }

        [Fact]
        public void TheListsOfWhatOpensWhatAreReadInTheDesktopsOrder() => Assert.Equal(
            ["/c/gnome-mimeapps.list", "/c/mimeapps.list", "/etc/xdg/gnome-mimeapps.list", "/etc/xdg/mimeapps.list", "/d/applications/gnome-mimeapps.list", "/d/applications/mimeapps.list"],
            MenuEntry.Lists("ubuntu:GNOME", "/c", null, ["/d"]).Where(l => !l.Contains("ubuntu")).Select(l => l.Replace('\\', '/')));

        [Theory]
        [InlineData("/home/me/Killendar-x86_64.AppImage", "/home/me/Killendar-x86_64.AppImage")]
        [InlineData("/home/me/My apps/Killendar", "\"/home/me/My apps/Killendar\"")]
        [InlineData("/a\\b/100%/$k/Killendar", "\"/a\\\\\\\\b/100%%/\\\\$k/Killendar\"")]
        public void APathIsWrittenAsTheFormatReadsIt(string path, string exec)
        {
            using var folders = new Folders();
            folders.Keep(MenuEntry.Quote(path));
            Assert.Equal(exec + " --today", Groups(folders.Text)["Desktop Action today"]["Exec"]);
        }

        /// <summary>GNOME puts a dialog that is open while it reads a new entry with the right program only when it reads once more.</summary>
        [Fact]
        public void OnlyANewEntryIsWrittenAgainForGnome()
        {
            using var folders = new Folders();
            Assert.True(folders.Keep());
            Assert.False(folders.Keep());
            Assert.False(folders.Keep("/moved/Killendar"));

            string text = folders.Text;
            var before = new DateTime(2026, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            File.SetLastWriteTimeUtc(folders.Entry, before);
            MenuEntry.Again(folders.Home);
            Assert.True(File.GetLastWriteTimeUtc(folders.Entry) > before);
            Assert.Equal(text, folders.Text);

            // One the person changed meanwhile, or took away, stays that way.
            File.WriteAllText(folders.Entry, text + "X-Mine=1\n");
            File.SetLastWriteTimeUtc(folders.Entry, before);
            MenuEntry.Again(folders.Home);
            Assert.Equal(before, File.GetLastWriteTimeUtc(folders.Entry));
            File.Delete(folders.Entry);
            MenuEntry.Again(folders.Home);
            Assert.False(File.Exists(folders.Entry));
        }

        [Fact]
        public void ItFollowsAMovedCopyAndAnotherVersion()
        {
            using var folders = new Folders();
            folders.Keep();
            folders.Keep("/moved/Killendar");
            Assert.Equal("/moved/Killendar %f", Groups(folders.Text)["Desktop Entry"]["Exec"]);
            folders.Keep(icon: Newer, packaged: Packaged.Replace("Name[de]=Neuer Termin", "Name[de]=Anders"));
            Assert.Equal("Anders", Groups(folders.Text)["Desktop Action new"]["Name[de]"]);
            Assert.True(folders.Has(Newer));
            File.Delete(folders.Picture);
            folders.Keep();
            Assert.True(folders.Has(Icon));
        }

        [Theory]
        [InlineData("NoDisplay=true", "NoDisplay=false")]
        [InlineData("Killendar %f", "Killendar --x11 %f")]
        [InlineData("--today", "--search")]
        public void AnEntryThePersonChangedIsLeftAlone(string from, string to)
        {
            using var folders = new Folders();
            folders.Keep();
            string changed = folders.Text.Replace(from, to);
            Assert.NotEqual(changed, folders.Text);
            File.WriteAllText(folders.Entry, changed);
            folders.Keep("/other/Killendar");
            Assert.Equal(changed, folders.Text);
            folders.Install();
            folders.Keep("/opt/Killendar/Killendar");
            Assert.Equal(changed, folders.Text);
        }

        [Fact]
        public void AnIconThePersonChoseIsLeftAlone()
        {
            using var folders = new Folders();
            folders.Keep();
            File.WriteAllBytes(folders.Picture, Chosen);
            folders.Keep(icon: Newer);
            Assert.True(folders.Has(Chosen));
            folders.Install();
            folders.Keep();
            Assert.False(File.Exists(folders.Entry));
            Assert.True(folders.Has(Chosen));
        }

        [Fact]
        public void ItGoesWithItsIconOnceAPackageHasItsOwn()
        {
            using var folders = new Folders();
            folders.Keep();
            folders.Install();
            folders.Keep("/opt/Killendar/Killendar", Newer);   // the package can be another version
            Assert.False(File.Exists(folders.Entry));
            Assert.False(File.Exists(folders.Picture));
            folders.Keep("/opt/Killendar/Killendar");
            Assert.False(File.Exists(folders.Entry));
            Assert.False(File.Exists(folders.Picture));
        }

        /// <summary>GNOME reads its icons again only once the date of the hicolor folder itself changes, which a file further down leaves alone.
        /// It showed a gear for a new icon, and nothing at all for one that was gone.</summary>
        [Fact]
        public void TheDesktopIsToldWhenTheIconComesChangesOrGoes()
        {
            using var folders = new Folders();
            string theme = Path.Combine(folders.Home, "icons", "hicolor");
            Directory.CreateDirectory(Path.GetDirectoryName(folders.Picture)!);
            var old = new DateTime(2020, 1, 1, 0, 0, 0, DateTimeKind.Utc);
            bool Told(Action start)
            {
                Directory.SetLastWriteTimeUtc(theme, old);
                start();
                return Directory.GetLastWriteTimeUtc(theme) != old;
            }
            Assert.True(Told(() => folders.Keep()), "new");
            Assert.False(Told(() => folders.Keep("/moved/Killendar")), "the same");
            Assert.True(Told(() => folders.Keep(icon: Newer)), "changed");
            folders.Install();
            Assert.True(Told(() => folders.Keep("/opt/Killendar/Killendar", Newer)), "gone");
            Assert.False(File.Exists(folders.Picture));
        }

        /// <summary>Some terminals name only their own folders in XDG_DATA_DIRS, and an installed copy then wrote a hidden entry over its own.</summary>
        [Theory]
        [InlineData(null, "/usr/local/share|/usr/share")]
        [InlineData("/snap/share:/home/me/.local/share/", "/snap/share|/usr/local/share|/usr/share")]
        public void AnInstalledCopyIsFoundWhateverTheEnvironmentNames(string? dirs, string found) =>
            Assert.Equal(found, string.Join("|", MenuEntry.Shared(dirs, "/home/me/.local/share")));

        [Fact]
        public void AnIconThatCantBeReplacedIsReplacedAtALaterStart()
        {
            using var folders = new Folders();
            folders.Keep();
            void Locked(bool locked)
            {
                if (OperatingSystem.IsWindows()) File.SetAttributes(folders.Picture, locked ? FileAttributes.ReadOnly : FileAttributes.Normal);
                else File.SetUnixFileMode(Path.GetDirectoryName(folders.Picture)!, UnixFileMode.UserRead | UnixFileMode.UserExecute | (locked ? 0 : UnixFileMode.UserWrite));
            }
            Locked(true);
            folders.Keep("/moved/Killendar", Newer);
            bool kept = folders.Has(Icon);
            Locked(false);
            Assert.True(kept);
            Assert.Equal("/moved/Killendar %f", Groups(folders.Text)["Desktop Entry"]["Exec"]);
            folders.Keep("/moved/Killendar", Newer);
            Assert.True(folders.Has(Newer));
        }

        [Fact]
        public void AnIconThatCantBeWrittenDoesntCostTheEntry()
        {
            using var folders = new Folders();
            Directory.CreateDirectory(folders.Home);
            File.WriteAllText(Path.Combine(folders.Home, "icons"), "");   // a file where the folder would go
            folders.Keep();
            Assert.True(File.Exists(folders.Entry));
        }

        /// <summary>The app carries the packages' entry, icons and file type, which is what a folder copy writes its own from.</summary>
        [Fact]
        public void TheAppCarriesWhatThePackagesHave()
        {
            var (packaged, carried) = MenuEntry.Carried();
            Assert.Equal(Packaged.Replace("\r\n", "\n"), packaged.Replace("\r\n", "\n"));
            byte[] There(params string[] path) => File.ReadAllBytes(Path.Combine([Repository(), .. path]));
            Assert.Equal(There("Resources", "kd-icon.png"), carried.Icon);
            Assert.Equal(There("Linux", "Package", "killendar-mime.xml"), carried.Types);
            Assert.Equal(There("Linux", "Package", "application-x-killendar.png"), carried.Page);
        }
    }
}
