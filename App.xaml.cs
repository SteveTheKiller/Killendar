using System;
using System.Collections.Generic;
using System.Diagnostics;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Text.Json;
using System.Windows;
using Killendar.Services;
using Killendar.Shell;
using Microsoft.Win32;

// Application entry point and install system. The exe installs itself, per-user by default or
// machine-wide via /silent, and uninstalls itself from Add/Remove Programs. There is no separate
// installer package to keep in sync with the app.
namespace Killendar
{
    public partial class App : Application
    {
        // Card header lines too long for the card fade, scroll once after the card opens and again under the
        // pointer, like a tab title; set here so the tests get it too.
        static App()
        {
            KillerFamily.Controls.SelectedWords.DrawOverSelection();
            Controls.SharpEdges.Install();
            KillerFamily.Controls.CardBuilder.LineScroll = clip =>
            {
                Controls.TabTitleScroll.SetHoverSource(clip, clip);
                Controls.TabTitleScroll.PlayWhenShown(clip);
            };
        }

        private const string RegKey = @"Software\Killendar";
        private const string UninstallKey =
            @"Software\Microsoft\Windows\CurrentVersion\Uninstall\Killendar";

        private static readonly string AppName = "Killendar";
        private static readonly string ExeName = "Killendar.exe";

        private static readonly string InstallDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.LocalApplicationData),
            "Programs", AppName);
        private static readonly string InstallExe = Path.Combine(InstallDir, ExeName);

        // Machine-wide ("all users") target. Used by the /silent path that winget, choco and RMMs
        // call, and by the Install for all users option on the install prompt.
        private static readonly string MachineInstallDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.ProgramFiles), AppName);
        private static readonly string MachineInstallExe = Path.Combine(MachineInstallDir, ExeName);

        private static readonly string StartMenuDir = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.Programs), AppName);
        private static readonly string StartMenuLnk = Path.Combine(StartMenuDir, AppName + ".lnk");
        private static readonly string DesktopLnk = Path.Combine(
            Environment.GetFolderPath(Environment.SpecialFolder.DesktopDirectory), AppName + ".lnk");

        // ============================================================
        // Shell integration
        // ============================================================

        private SingleInstanceGuard? _instance;

        /// <summary>The switches of a start that opens the window. Every other one is an update, an installation or a command.</summary>
        internal static string[] WindowSwitches =>
            [KillerFamily.Deployment.StartupRegistration.MinimizedArgument, "--demo", "--lang-file", FinishUpdate.FailedArgument];

        /// <summary>Path of a shell-opened .kcal or .ics, waiting for the window to finish opening.
        /// Internal so MainWindow can drain it, and so a forwarded second launch can refill it.</summary>
        internal static string? PendingOpenFile;

        private static void CaptureOpenFileArgument(string[] args)
        {
            var path = FileAssociations.CalendarPathFrom(args);
            if (path != null) PendingOpenFile = path;
        }

        /// <summary>A second launch was blocked and forwarded its command line here: bring the window
        /// forward, then route the file through the same path as a first-launch shell open.</summary>
        private void OnForwardedLaunch(string? path)
        {
            if (MainWindow is not MainWindow win) return;

            // Also brings it back from the notification area (Close to system tray).
            win.ShowFromTray();
            win.Topmost = true; win.Topmost = false;   // foreground nudge past the focus rules

            if (string.IsNullOrEmpty(path)) return;
            CaptureOpenFileArgument([path!]);
            if (PendingOpenFile != null) win.HandlePendingOpenFile();
        }

        private string OnCalendarCommand(string request)
        {
            return MainWindow is MainWindow win
                ? win.HandleCalendarCommand(request)
                : "{\"error\":\"Killendar is still opening its calendar. Try again shortly.\"}";
        }

        // ============================================================
        // Startup
        // ============================================================

        protected override void OnStartup(StartupEventArgs e)
        {
            HookCrashLogging();   // CrashLog.cs - first, so it covers startup itself
            // Next, so every path below (helpers, setup prompts, the CLI) builds the family
            // theme engine with Killendar's defaults and tokens (Services/AppTheme.cs).
            Services.AppTheme.Configure();
            // Right-to-left languages turn every window, menu and tooltip around (LayoutDirection.cs).
            // Before the helpers below, so the uninstall and install prompts turn too.
            Services.LayoutDirection.Install();
            Controls.ContextMenuFlip.Register();   // a card that flips at a screen edge keeps the 5px gap
            KillerFamily.Controls.WheelScroll.Register();   // the family wheel step; only the window's own thread may set it up
            // Killendar's file picker keeps plain shell icons for pictures in the icon grid.
            Controls.PickerEntry.ShowThumbnails = false;
            if (Array.Exists(e.Args, a => string.Equals(a, TrustedUpdate.HelperArgument, StringComparison.OrdinalIgnoreCase)))
            {
                Shutdown(TrustedUpdate.Apply(e.Args));
                return;
            }
            // This exe can be the new version's copy, started by the old version to put the update in place.
            if (FinishUpdate.Run(e.Args, new UpdateComputer()) is int updated)
            {
                Shutdown(updated);
                return;
            }
            if (DeferredUninstall.IsHelperRequest(e.Args, Process.GetCurrentProcess().MainModule?.FileName ?? "",
                MachineInstallDir, UninstallStagingRoot(false)))
            {
                Shutdown(e.Args.Length > 0 && e.Args[0] == DeferredUninstall.HelperArgument
                    ? RunUninstallHelper(e.Args) : KillerFamily.Deployment.InstallerExitCodes.SecurityRejected);
                return;
            }
            var installRelaunch = new InstallRelaunch();
            if (installRelaunch.TryRunHelper(e.Args, Process.GetCurrentProcess().MainModule?.FileName ?? "", out int helperExit))
            {
                Shutdown(helperExit);
                return;
            }

            // Killendar.exe --lang-file <path> [calendar]: translator test mode (Services/LangFileSwitch.cs).
            // Taken out after the helper checks above, which match their exact argument lists, and
            // before the command-line routing and file capture below, so a calendar after it still opens.
            var (langFile, args) = LangFileSwitch.Take(e.Args);
            if (langFile != null)
            {
                try { LocaleManager.ExternalFile = Path.GetFullPath(langFile); }
                catch (Exception ex) when (ex is ArgumentException || ex is NotSupportedException
                    || ex is PathTooLongException || ex is System.Security.SecurityException) { /* bad path: normal locale */ }
            }

            KillerFamily.Accessibility.AccessibleControls.Initialize();
            KillerFamily.Theming.AccentShadow.Initialize();
            Services.ThemeManager.ThemeChanged += KillerFamily.Theming.AccentShadow.Refresh;
            Controls.TextInputMenu.Register();   // family menu on every text box (Controls/TextInputMenu.cs)
            Controls.AltDrag.Register();   // Alt+drag moves any window (Controls/AltDrag.cs)
            // The motif cache builder: a windowless child the main window starts at idle priority
            // (Controls/ThemeMotif.cs). It exits here, before the single-instance claim and before any
            // calendar opens, so a prewarm never starts a second Killendar. Nobody would end one that a hung
            // graphics driver keeps from drawing, so it tries that out first.
            if (e.Args.Length > 0 && e.Args[0] == Controls.ThemeMotif.CacheBuilderArgument) KillerFamily.Shell.DrawingGuard.TryOut();
            if (Controls.ThemeMotif.TryRunCacheBuilder(e.Args, Services.AppInfo.DisplayName) is int builderExit)
            {
                Shutdown(builderExit);
                return;
            }
            var cliArgs = KillerFamily.CommandLine.CommandLineEntry.GetArguments(args, ["agenda", "create"]);
            if (cliArgs != null)
            {
                Services.CliConsole.AttachToParent();
                using var output = new StreamWriter(Console.OpenStandardOutput()) { AutoFlush = true };
                using var error = new StreamWriter(Console.OpenStandardError()) { AutoFlush = true };
                Console.SetOut(output);
                Console.SetError(error);
                Shutdown(Killendar.Cli.Program.Main(cliArgs));
                return;
            }

            base.OnStartup(e);
            // Every window (dialogs, pickers) takes the family UI face from the active theme unless it
            // sets its own, so no dialog falls back to the system Segoe UI.
            EventManager.RegisterClassHandler(typeof(Window), FrameworkElement.LoadedEvent, new RoutedEventHandler((s, _) =>
            {
                if (s is Window w && DependencyPropertyHelper.GetValueSource(w, System.Windows.Controls.Control.FontFamilyProperty).BaseValueSource == BaseValueSource.Default)
                    w.SetResourceReference(System.Windows.Controls.Control.FontFamilyProperty, "UiFont");
            }));
            ShutdownMode = ShutdownMode.OnExplicitShutdown;
            // The first drawing. A start that a hung graphics driver keeps from it ends and is tried once more without the
            // graphics card (Shell/DrawingGuard.cs). The second one waits here until the first is gone, before the claim below.
            KillerFamily.Shell.DrawingGuard.Watch(e.Args, WindowSwitches);
            Controls.GrainTexture.Publish();   // install and uninstall dialogs open before any main window

            // Render on the CPU only when a console-session screen-sharing tool (ScreenConnect,
            // Kaseya LiveConnect, VNC, TeamViewer) would show the window black; the GPU draws otherwise.
            Services.RenderModeService.Apply();

            // Silent install: Killendar.exe /silent
            // No UI. With admin rights (winget/choco/RMM) it installs machine-wide to Program
            // Files; without them (the Microsoft Store) it installs for the current user.
            if (e.Args.Length > 0 &&
                string.Equals(e.Args[0], "/silent", StringComparison.OrdinalIgnoreCase))
            {
                Shutdown(DoSilentInstall());
                return;
            }

            // Uninstall flags. Add/Remove Programs runs /uninstall; package managers run
            // /uninstall-silent, the registered QuietUninstallString, which shows no UI.
            if (e.Args.Length > 0 &&
                (string.Equals(e.Args[0], "/uninstall", StringComparison.OrdinalIgnoreCase) ||
                 string.Equals(e.Args[0], "/uninstall-silent", StringComparison.OrdinalIgnoreCase)))
            {
                bool silent = string.Equals(e.Args[0], "/uninstall-silent", StringComparison.OrdinalIgnoreCase);
                if (!silent)
                {
                    ThemeManager.Initialize();
                    SetupLocale.Apply(LocaleManager.Initialize);   // the prompt in the saved language
                }
                Controls.TaskbarIdentity.UseUninstall();
                Shutdown(e.Args.Length <= 2 ? Uninstall(silent, e.Args.Length == 2 ? e.Args[1] : null)
                    : KillerFamily.Deployment.InstallerExitCodes.SecurityRejected);
                return;
            }

            if (e.Args.Length > 0 && string.Equals(e.Args[0], "/remove-machine-conflict", StringComparison.OrdinalIgnoreCase))
            {
                Shutdown(RemoveMachineInstallConflict());
                return;
            }

            // A shell-opened .kcal or .ics arrives as argv[0]. Captured before the single-instance check
            // so a blocked second launch can forward it to the running window.
            CaptureOpenFileArgument(args);

            // One Killendar per desktop session. Must come AFTER the /silent and /uninstall paths
            // above: those are meant to run alongside a live instance.
            _instance = new SingleInstanceGuard(AppName, Dispatcher, OnForwardedLaunch);
            if (!_instance.Claim(PendingOpenFile))
            {
                Shutdown(_instance.ForwardingSucceeded ? 0 : 1);
                return;
            }
            CalendarCommandPipe.Start(Dispatcher, OnCalendarCommand);

            string runningExe = Process.GetCurrentProcess().MainModule?.FileName ?? "";
            if (!string.Equals(runningExe, MachineInstallExe, StringComparison.OrdinalIgnoreCase))
                FileAssociations.Register();   // portable/per-user: HKCU, best-effort, idempotent
            else
                FileAssociations.ClearUserShadow(Registry.CurrentUser);   // machine copy: HKLM serves every account
            // Start with Windows (About card): keep the Run value pointing at this exe.
            KillerFamily.Deployment.StartupRegistration.Refresh(Services.AppInfo.DisplayName);
            // Complete the shipped Dark/Red palette before standalone setup prompts.
            // Persistence hooks are not connected until the normal app starts below.
            ThemeManager.Initialize();
            OfferInstallConflictRepair();

            // Persistence hooks. ThemeManager uses these for theme and accent; the window chrome
            // uses the same pair for size, position and maximized state.
            Services.ThemeManager.GetSetting = Settings.Get;
            Services.ThemeManager.SetSetting = Settings.Set;
            Controls.AnimationSwitch.Start();
            KillerFamily.Layout.ShortcutHints.Initialize(Settings.Get, Settings.Set);

            // Restores the saved theme before the window is built, so there is no flash of the
            // default palette. With nothing saved this lands on Dark + Red.
            Services.ThemeManager.Initialize();
            Services.FilmGrain.Initialize();   // the Film Grain choice, which outranks the theme
            Shell.RailSizes.Init();

            // Capture the regional week start before the selected interface locale changes the
            // process culture used for generated month and weekday names.
            DayOfWeek windowsFirstDay = System.Globalization.CultureInfo.CurrentCulture
                .DateTimeFormat.FirstDayOfWeek;

            // Locale after the theme, and still before the window: the string dictionary has to be
            // in place before any {DynamicResource Str_*} in MainWindow.xaml is first resolved.
            // The family LocaleManager reads and writes "Locale" through the ThemeManager hooks wired
            // above. The kit maps Killendar's older "Cs" and "It" names itself.
            Services.LocaleManager.Initialize();

            Services.DateFormatManager.GetSetting = Settings.Get;
            Services.DateFormatManager.SetSetting = Settings.Set;
            Services.DateFormatManager.Initialize();

            Services.WeekStartManager.GetSetting = Settings.Get;
            Services.WeekStartManager.SetSetting = Settings.Set;
            Services.WeekStartManager.Initialize(windowsFirstDay);

            // Killendar.exe --demo
            // Rebuilds Demo.kcal with a full test calendar and switches to it, so the views can be
            // judged against real content instead of an empty grid. Deliberately AFTER the theme and
            // locale setup (the window is about to open on it) and after the single-instance claim
            // (rebuilding the file under a running instance would pull the rug out). Never touches
            // Default.kcal. Debug-only guard is intentionally absent - it is handy on a release
            // build too, and it cannot destroy real data.
            if (args.Any(a => string.Equals(a, "--demo", StringComparison.OrdinalIgnoreCase)))
            {
                IsDemo = true;
                try { Services.DemoData.Build(); }
                catch (Exception ex)
                {
                    MessageBox.Show("Could not build the demo Killendar: " + ex.Message,
                        AppName, MessageBoxButton.OK, MessageBoxImage.Warning);
                }
            }

            // What the last update has to tell, if it didn't go through, and the cleanup after it.
            var update = IsDemo ? null : Features.About.UpdateResult.Take(e.Args);

            var window = new MainWindow();
            if (update != null) window.AfterStartup = () => Features.About.UpdateResult.Tell(update, window);
            MainWindow = window;
            ShutdownMode = ShutdownMode.OnLastWindowClose;
            // Started from the Run value: open minimized on the taskbar.
            if (KillerFamily.Deployment.StartupRegistration.HasMinimizedArgument(args))
                KillerFamily.Deployment.StartupRegistration.StartMinimized(MainWindow);
            MainWindow.Show();
            // Fills the motif disk cache in the background so a first switch to Trash Polka decodes
            // instead of rendering.
            Controls.ThemeMotif.PrewarmWhenIdle(MainWindow);
        }

        protected override void OnExit(ExitEventArgs e)
        {
            // Exit handlers run first. Then the single-instance slot is given up, so a launch made
            // from here on starts a new instance instead of forwarding to this departing one.
            base.OnExit(e);
            _instance?.Dispose();
            _instance = null;
        }

        /// <summary>True when launched with --demo. Read by the shell to keep marketing
        /// screenshots clean - the portable badge is suppressed in demo mode.</summary>
        internal static bool IsDemo { get; private set; }
    }
}
