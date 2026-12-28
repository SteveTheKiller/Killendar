using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Markup.Xaml;
using Killendar.Controls;
using Killendar.Services;

namespace Killendar;

public partial class App : Application
{
    private const string AppName = "Killendar";
    internal static string[] Args = [];
    internal static string? Option(string name) { int i = Array.IndexOf(Args, "--" + name); return i >= 0 && i + 1 < Args.Length ? Args[i + 1] : null; }
    /// <summary>Whether the windows are Wayland's own. Set once at startup.</summary>
    internal static bool OnWayland;
    internal static bool IsPortable() => false;
    internal static bool IsDemo { get; private set; }
    /// <summary>A calendar or .ics named on the command line, waiting for the window to finish opening.</summary>
    internal static string? PendingOpenFile;
    internal static readonly OneInstance Instance = new("Killendar");

    internal static string? CalendarPathFrom(string[] args) => args.FirstOrDefault(a => !a.StartsWith('-') && File.Exists(a)
        && (Path.GetExtension(a).Equals(".kcal", StringComparison.OrdinalIgnoreCase) || Shell.PendingOpenPolicy.IsIcs(a))) is { } path ? Path.GetFullPath(path) : null;

    /// <summary>Killendar --lang-file &lt;path&gt; [calendar]: translator test mode (Services/LangFileSwitch.cs). Gives the
    /// arguments left over, so a calendar named after it still opens.</summary>
    internal static string[] TakeLangFile(string[] args)
    {
        var (path, remaining) = LangFileSwitch.Take(args);
        if (path != null)
            try { LocaleManager.ExternalFile = Path.GetFullPath(path); }
            catch (Exception ex) when (ex is ArgumentException or NotSupportedException or PathTooLongException) { }   // bad path: normal locale
        return remaining;
    }

    public override void Initialize() => AvaloniaXamlLoader.Load(this);
    public override void OnFrameworkInitializationCompleted()
    {
        HookCrashLogging();
        AppTheme.Configure();
        LayoutDirection.Install();
        ThemeManager.GetSetting = Settings.Get;
        ThemeManager.SetSetting = Settings.Set;
        Controls.AnimationSwitch.Start();
        ThemeManager.Initialize();
        if (Option("theme") is { } name)
        {
            var theme = name == "98SE" ? Theme.SE98 : Enum.Parse<Theme>(name);
            ThemeManager.Apply(theme);
            if (Option("accent") is { } accent) ThemeManager.ApplyAccent(theme, Enum.Parse<Accent>(accent));
        }
        FollowThemeVariant();
        ThemeManager.ThemeChanged += FollowThemeVariant;
        KillerFamily.Compat.TreeExtensions.TrackInput();
        KillerFamily.Compat.SelectedText.Track();
        if (OnWayland)
        {
            KillerFamily.Accessibility.ScreenReader.StartOnWayland();
            KillerFamily.Compat.WaylandPointer.Start();
        }
        AltDrag.Register();        // Alt+drag moves and sizes any window, as on Windows
        TextInputMenu.Register();   // family menu on every text box
        KillerFamily.Controls.WheelNotch.Register();   // the wheel moves every view as far as on Windows
        // An AppImage copy updates itself from this release asset; build/package-linux.ps1 gives it that name.
        LinuxUpdate.AppImageAsset = "Killendar-x86_64.AppImage";
        Features.IdleClock.Watch();
        // A tooltip sits inside a margin that holds its shadow, so it moves back by that margin.
        ToolTip.HorizontalOffsetProperty.OverrideDefaultValue<Control>(-8);
        ToolTip.VerticalOffsetProperty.OverrideDefaultValue<Control>(14);
        ContentControl.ContentProperty.Changed.AddClassHandler<ToolTip>((tip, _) => KillerFamily.Layout.TooltipTextConverter.SetWrapContent(tip, true));
        KillerFamily.Accessibility.AccessibleControls.Initialize();
        KillerFamily.Theming.AccentShadow.Initialize();
        ThemeManager.ThemeChanged += KillerFamily.Theming.AccentShadow.Refresh;
        KillerFamily.Layout.ShortcutHints.Initialize(Settings.Get, Settings.Set);
        Resources.MergedDictionaries.Add(System.Windows.ResourceDictionary.Load("Controls/Controls.xaml"));
        Resources.MergedDictionaries.Add(System.Windows.ResourceDictionary.Load("Controls/AppStyles.xaml"));
        Resources.MergedDictionaries.Add(new System.Windows.ResourceDictionary { Source = new Uri("pack://application:,,,/Strings/en-US.xaml") });
        FilmGrain.Initialize();
        // Linux desktops give no contrast palette, so while the desktop asks for high contrast the app shows Black with
        // no grain and saves neither, and goes back to the saved theme the moment it stops asking.
        KillerFamily.Accessibility.DesktopContrast.Changed += () =>
        {
            System.Windows.SystemParameters.Changed(nameof(System.Windows.SystemParameters.HighContrast));
            ThemeManager.StandIn(KillerFamily.Accessibility.DesktopContrast.High ? Theme.Black : null);
        };
        KillerFamily.Accessibility.DesktopContrast.Watch();
        IconTheme.Watch();
        CursorTheme.PlaceTips();

        // The region's week start, read before the interface language changes the culture.
        DayOfWeek regionFirstDay = System.Globalization.CultureInfo.CurrentCulture.DateTimeFormat.FirstDayOfWeek;
        if (Option("lang") is { } lang) Settings.Set("Locale", Enum.GetValues<Locale>().First(l => (LocaleManager.FileFor(l) ?? "en-US") == lang).ToString());
        LocaleManager.Initialize();
        DateFormatManager.GetSetting = Settings.Get;
        DateFormatManager.SetSetting = Settings.Set;
        DateFormatManager.Initialize();
        WeekStartManager.GetSetting = Settings.Get;
        WeekStartManager.SetSetting = Settings.Set;
        WeekStartManager.Initialize(regionFirstDay);
        GrainTexture.Publish();
        if (Args.Contains("--demo")) { IsDemo = true; DemoData.Build(); }

        var window = new Shell.MainWindow();
        // File window icons are read for the screen's own pixels, as Windows hands them out for its scale.
        window.Opened += (_, _) => IconTheme.Scale = window.RenderScaling;
        window.ScalingChanged += (_, _) => IconTheme.Scale = window.RenderScaling;
        if (Args.Contains(KillerFamily.Deployment.StartupRegistration.MinimizedArgument)) StartMinimized(window);
        Instance.Forwarded += path => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            if (path == Program.Exit) { window.ExitForGood(); return; }
            if (DockList.From([path]) is { } action) { window.RunDockAction(action); return; }
            window.ShowFromTray();
            if (CalendarPathFrom([path]) is not { } file) return;
            PendingOpenFile = file;
            window.HandlePendingOpenFile();
        });
        CalendarCommandPipe.Start(Avalonia.Threading.Dispatcher.UIThread, window.HandleCalendarCommand);
        if (ApplicationLifetime is IClassicDesktopStyleApplicationLifetime desktop) desktop.MainWindow = window;
        base.OnFrameworkInitializationCompleted();
    }

    /// <summary>Starts the window minimized without showing it first. Wayland has no window to put away before it is
    /// shown, so there it is asked once more after opening. A window last closed maximized is maximized again at its
    /// first restore.</summary>
    internal static void StartMinimized(Avalonia.Controls.Window window)
    {
        bool maximized = window.WindowState == WindowState.Maximized, restored = false, opening = OnWayland;
        window.WindowState = WindowState.Minimized;
        window.Opened += (_, _) => Avalonia.Threading.Dispatcher.UIThread.Post(() =>
        {
            opening = false;
            if (window.WindowState != WindowState.Minimized && !restored) window.WindowState = WindowState.Minimized;
        });
        void Changed(object? sender, AvaloniaPropertyChangedEventArgs e)
        {
            if (e.Property != Avalonia.Controls.Window.WindowStateProperty || window.WindowState == WindowState.Minimized) return;
            if (!window.IsVisible || opening) return;   // the desktop's own first show, or its maximizing under Wayland, not a restore
            restored = true;
            window.PropertyChanged -= Changed;
            if (maximized && window.WindowState == WindowState.Normal) window.WindowState = WindowState.Maximized;
        }
        window.PropertyChanged += Changed;
    }

    /// <summary>Does something once, when the window has been in front for half a second. A window that starts minimized on
    /// Wayland can be active for a moment before it is put away.</summary>
    internal static void OnceSeen(Avalonia.Controls.Window window, Action then)
    {
        var wait = new Avalonia.Threading.DispatcherTimer { Interval = TimeSpan.FromSeconds(0.5) };
        void Came(object? sender, EventArgs e) { wait.Stop(); wait.Start(); }
        window.Activated += Came;
        window.Closed += (_, _) => wait.Stop();
        wait.Tick += (_, _) =>
        {
            wait.Stop();
            if (!window.IsVisible || !window.IsActive) return;   // put away again, so the next time
            window.Activated -= Came;
            then();
        };
        if (window.IsActive) wait.Start();   // the desktop opened it in front although it was asked for minimized
    }

    private void FollowThemeVariant() =>
        RequestedThemeVariant = ThemeManager.Current is Theme.SE98 or Theme.Light ? Avalonia.Styling.ThemeVariant.Light : Avalonia.Styling.ThemeVariant.Dark;
}

static class Program
{
    /// <summary>What the launcher entry's Exit starts the app with. It ends the one that is running, which a desktop without a tray has no icon for.</summary>
    internal const string Exit = "--exit";

    /// <summary>
    /// Settings, reminders and calendars without a password are plain files, and new files get the
    /// account's umask, which lets other accounts read them on most systems. The folders Killendar
    /// keeps them in are closed to everyone but their owner instead, whatever each file's mode.
    /// </summary>
    private static void OwnerOnly(params string[] folders)
    {
        foreach (string folder in folders)
            try
            {
                Directory.CreateDirectory(folder);
                if (!OperatingSystem.IsWindows()) File.SetUnixFileMode(folder, UnixFileMode.UserRead | UnixFileMode.UserWrite | UnixFileMode.UserExecute);
            }
            catch (Exception ex) when (ex is IOException or UnauthorizedAccessException) { }
    }

    internal static FontManagerOptions Fonts
    {
        get
        {
            var faces = new Dictionary<string, FontFamily>
            {
                ["Segoe MDL2 Assets"] = new("avares://Killendar/Fonts/#Killer Icons"),
                ["Marlett"] = new("avares://Killendar/Fonts/#Killer Icons"),
            };
            // The Windows faces the themes name, as their closest faces here. One that is installed keeps its name: the system also
            // picks it for scripts the app's own faces lack, and a stand-in without those letters would leave the text blank.
            var installed = SkiaSharp.SKFontManager.Default.GetFontFamilies().ToHashSet(StringComparer.OrdinalIgnoreCase);
            string code = KillerFamily.Controls.CodeFont.Pick(installed);
            foreach (var (name, face) in new[]
            {
                ("Segoe UI", "avares://Killendar/Fonts/#Killer Sans UI"),
                ("Microsoft Sans Serif", "Liberation Sans"), ("Consolas", code), ("Courier New", code),
            })
                if (!installed.Contains(name)) faces[name] = new(face);
            return new() { DefaultFamilyName = "avares://Killendar/Fonts/#Killer Sans UI", FontFamilyMappings = faces };
        }
    }

    [System.Runtime.InteropServices.DllImport("libc.so.6", EntryPoint = "dlopen")]
    private static extern nint OpenLibrary(string path, int flags);

    /// <summary>Ties the text shaper that ships with the app to its own code. FreeType 2.14 loads the system's HarfBuzz for the whole process
    /// while fontconfig reads a font that isn't in its cache yet. A shaper still looking for its functions after that finds the system's, and the app crashes.</summary>
    private static void BindTextShaper()
    {
        const int now = 2;
        try { OpenLibrary(Path.Combine(AppContext.BaseDirectory, "libHarfBuzzSharp.so"), now); }
        catch (EntryPointNotFoundException) { }   // a C library from before 2.34, older than any FreeType that does this
    }

    /// <summary>What WPF does by itself and the shared files count on. Set once, before the app is built.</summary>
    internal static void Defaults()
    {
        // WPF lets a button draw outside its own box; Avalonia cuts it off there (theme radios sit 8 px to the left).
        Visual.ClipToBoundsProperty.OverrideDefaultValue<Avalonia.Controls.Button>(false);
        // The same for Month, Week and Day, whose card casts its shadow on the sidebar and the footer.
        Visual.ClipToBoundsProperty.OverrideDefaultValue<Views.MonthView>(false);
        Visual.ClipToBoundsProperty.OverrideDefaultValue<Views.TimeGridView>(false);
        // A WPF list takes the keyboard itself, so a dialog can open with its results ready for the arrows and Enter.
        InputElement.FocusableProperty.OverrideDefaultValue<Avalonia.Controls.ListBox>(true);
        // WPF registers pack: addresses; the shared files name their theme files and fonts with them.
        if (!UriParser.IsKnownScheme("pack")) UriParser.Register(new GenericUriParser(GenericUriParserOptions.GenericAuthority), "pack", -1);
        // Card header lines fade and scroll like a tab title, as App.xaml.cs sets them on Windows.
        KillerFamily.Controls.CardBuilder.LineScroll = clip => { TabTitleScroll.SetHoverSource(clip, clip); TabTitleScroll.PlayWhenShown(clip); };
        // The file window has plain icons for pictures too.
        PickerEntry.ShowThumbnails = false;
    }

    [STAThread]
    public static int Main(string[] args)
    {
        KillerFamily.Localization.RegionFormats.Apply();   // the region's clock and week, before anything reads them
        if (KillerFamily.CommandLine.CommandLineEntry.GetArguments(args, ["agenda", "create"]) is { } command) return Cli.Program.Main(command);
        if (args is [Exit])
        {
            if (App.Instance.Claim(Exit)) { App.Instance.Dispose(); return 0; }   // nothing was running
            return App.Instance.HandedOver ? 0 : 1;
        }
        args = App.TakeLangFile(args);
        App.Args = args;
        App.PendingOpenFile = App.CalendarPathFrom(args);
        // Two programs on one calendar file are two writers, so a second launch hands over and leaves.
        if (!App.Instance.Claim(DockList.From(args) ?? App.PendingOpenFile)) return App.Instance.HandedOver ? 0 : 1;
        if (OperatingSystem.IsLinux())
        {
            MenuEntry.Keep();   // before the window, so the desktop knows its icon and list
            // Start at login (About card): the entry follows a copy that was moved. A look at the demo leaves it alone.
            if (!args.Contains("--demo")) KillerFamily.Deployment.StartupRegistration.Refresh(AppInfo.DisplayName);
        }
        BindTextShaper();   // before anything looks for a font
        OwnerOnly(Path.Combine(AppPaths.LocalData, "Killendar"), EventStore.DefaultDataDir);
        Defaults();
        var app = AppBuilder.Configure<App>().UsePlatformDetect().With(Fonts).LogToTrace(Avalonia.Logging.LogEventLevel.Warning);
        System.Diagnostics.Trace.Listeners.Add(new System.Diagnostics.TextWriterTraceListener(Console.Error));
        App.OnWayland = OperatingSystem.IsLinux() && Environment.GetEnvironmentVariable("WAYLAND_DISPLAY") is { Length: > 0 } && !args.Contains("--x11");
        if (OperatingSystem.IsLinux())
            app = App.OnWayland
#pragma warning disable AVALONIA_WAYLAND_FORCE_CSD   // Avalonia may still rename it. A build with a newer Avalonia says so.
                ? app.With(new WaylandPlatformOptions { GlProfiles = [], ForceDrawnDecorations = true, AppId = "Killendar" }).UseWayland()
#pragma warning restore AVALONIA_WAYLAND_FORCE_CSD
                : app.With(new X11PlatformOptions { RenderingMode = [X11RenderingMode.Software] });
        int exit = app.StartWithClassicDesktopLifetime(args);
        App.Instance.Dispose();
        return exit;
    }
}
