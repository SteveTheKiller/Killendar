using System.Windows;
using System.Windows.Input;
using System.Windows.Threading;
using Killendar.Features;
using Killendar.Features.About;

// The main window's constructor and the handlers that belong to no feature. The rest of MainWindow
// is split by surface: Chrome.cs (caption buttons, placement, grain), ThemeFlyout.cs (theme and
// accent swatches), About.cs (the About overlay), CalendarHost.cs (the calendar surface and the
// composition root), plus the host halves of the other features.
namespace Killendar.Shell
{
    public partial class MainWindow : Window
    {
        /// <summary>Close to system tray (Shell/CloseToTray.cs): hides the window to the notification
        /// area from the first line of OnClosing when the About option is on.</summary>
        private readonly KillerFamily.Shell.CloseToTray _tray;

        /// <summary>A second launch brings the window back, from the notification area too.</summary>
        internal void ShowFromTray() => _tray.ShowWindow();

        /// <summary>What the app has to say once startup is over. Set it before the window is shown.</summary>
        internal System.Action? AfterStartup { get; set; }

        /// <summary>Runs <paramref name="open"/> once the window has painted, then <paramref name="then"/>. The second is
        /// queued only after the first is over: the unlock prompt runs its own message loop, and anything already waiting
        /// would come up over it. It isn't run inline, so a canceled unlock closes the app first.</summary>
        internal static void QueueStartup(Dispatcher dispatcher,System.Action open, System.Action then) =>
            dispatcher.BeginInvoke(new System.Action(() =>
            {
                open();
                dispatcher.BeginInvoke(then, System.Windows.Threading.DispatcherPriority.ApplicationIdle);
            }), System.Windows.Threading.DispatcherPriority.Background);

        /// <summary>Linux can put off opening the calendar until its password prompt would be seen (Linux/DockList.cs).</summary>
        partial void HoldStartup(ref System.Action start);

        public MainWindow()
        {
            InitializeComponent();
            Controls.ScrollFade.SetEdges(EditorScroll, Controls.FadeEdges.Top | Controls.FadeEdges.Bottom);
            Controls.ScrollFade.SetEdges(AgendaScroll, Controls.FadeEdges.Top | Controls.FadeEdges.Bottom);
            _tray = KillerFamily.Shell.CloseToTray.Attach(this, Services.AppInfo.DisplayName, Loc, () => AboutController.CloseToTrayEnabled,
                brand: () => KillerFamily.Shell.CloseToTray.Brand(new Controls.AppIcon { Source = WordmarkTitleIcon.Source }, "The ", "Killendar"));
            new KillerFamily.Accessibility.OverlayFocus(this).Track(ShortcutsOverlay, AboutOverlay, WhatsNewOverlay);
#if NET48
            var titleFrames = System.Windows.Media.Imaging.BitmapDecoder.Create(
                new System.Uri("pack://application:,,,/Resources/kd-icon.ico"),
                System.Windows.Media.Imaging.BitmapCreateOptions.None,
                System.Windows.Media.Imaging.BitmapCacheOption.OnLoad).Frames;
            // The What's new card's header copies the title bar, so its icon is the same frame.
            foreach (var icon in new[] { WordmarkTitleIcon, PlainTitleIcon, WhatsNewTitleIcon })
            {
                icon.Source = titleFrames[0];
            }
#else
            InitializeLinux();
#endif
            InitSidebarResize();
            InitSidebarSide();   // SidebarDock.cs - left or right of the calendar
            InitRailToggle();   // SidebarAutohide.cs
            InitRailSize();
            InitRailOrder();
            AttachAutoLock();   // Lock.cs - idle and Windows locks
            InitReminderField();   // ReminderField.cs
            InitZoneField();       // ZoneField.cs
            InitRepeatExtras();    // RepeatPanel.cs
            InitShownCalendars();  // ShownCalendarsMenu.cs
            InitTemplateMenu();    // Templates.cs

            RestoreWindowPlacement();
            InitAppScale();
            InitAppScaleExtras();   // AppScale.Extras.cs
            SourceInitialized += MainWindow_SourceInitialized;
            InitChromeExtras();   // Chrome.Extras.cs
            ApplyGrainTexture();
            Loaded += (_, _) =>
            {
                FadeInContent();
                RefreshPortableBadge();   // Install.cs - footer badge when not running installed
                // Deferred, NOT called inline: Loaded fires synchronously inside Show(), and the
                // unlock prompt both needs an already-shown Owner and may Close() the window on
                // cancel - a reentrant Close() during Show() throws. Dispatching lets Show()
                // finish first, so the prompt appears right after the first paint.
                System.Action start = () => QueueStartup(Dispatcher, () =>
                {
                    OpenCalendarData();       // opens, unlocks if needed, paints
                    HandlePendingOpenFile();   // a shell-opened .kcal or .ics, if any
                    StartReminders();          // ReminderAlerts.cs - shows what was missed while closed
                    if (string.Equals(Settings.Get("AppointmentSidebarOpen"), "1",
                                      System.StringComparison.Ordinal))
                        RestoreSidebarPanel();
                    // Once after an update, the new version's changelog (Shell/WhatsNew.cs). The
                    // unlock prompt above is modal, so the calendar is open by now. This runs ahead
                    // of the update check, so an update offer never covers it.
                    ShowWhatsNewAfterUpdate();
                    // After the unlock prompt, so an update offer never stacks on it (About.cs).
                    _about.CheckOnStartup();
                }, () => AfterStartup?.Invoke());
                HoldStartup(ref start);
                start();
            };

            // Rail flyouts open in the content pane beside the rail: inside the window, above the
            // footer, clear of the rail. Set before the flyouts are built (Shell/FlyoutPlacement.cs);
            // the side set by InitSidebarSide is kept.
            Controls.FlyoutPlacement.UsePane(ContentPane);
            // An autohide rail starts away, unless the panel is about to open again.
            if (Settings.Get("AppointmentSidebarOpen") != "1") HideRail(shown: false);

            InitThemePicker();
            ConfigureThemePicker();   // ThemeFlyout.Extras.cs
            InitLanguageMenu();
            InitDateSettingsMenu();   // Language.Extras.cs
            // After InitLanguageMenu: the toolbar captions are read through Loc(), so the locale
            // has to be settled before they are built. (ToolbarStyle.cs)
            InitToolbarStyle();
            // The toolbar into the title bar, or 98SE's row, before the overflow measures it. (TitleBarToolbar.cs)
            InitTitleBarToolbar();
            // After InitToolbarStyle: the overflow measurement depends on the button widths that
            // the display mode sets. (ToolbarOverflow.cs)
            InitToolbarOverflow();

            // Before InitCalendar: the views read CalendarChrome.HourHeight while they build, so the
            // saved density has to be in place or the first paint uses the default and then jumps.
            InitDensity();
            InitWorkWeek();
            InitLocationLookup();

            _about = new AboutController(this);
            InitFooter();   // Footer.cs

            InitCalendar();   // store, the four views, navigation, ICS
            ApplyShortcutTooltips();   // ShortcutsOverlay.cs - the keys on every bound button
        }

        /// <summary>The family rail order (RailOrder.cs): the settings gear, theme, language and
        /// shortcuts hold the rail's corner, gear outermost, and the other rail buttons can be
        /// dragged into any order.</summary>
        private void InitRailOrder()
        {
            Controls.FlyoutPlacement.CloseOnSecondRightClick(RailHost);
            RailOrder.Attach(RailStack,
                new FrameworkElement[] { SettingsButton, ThemeButton, LangButton, ShortcutsButton },
                new FrameworkElement[] { CategoriesButton, DensityBtn, DateSettingsButton },
                Settings.Get("RailOrder"), value => Settings.Set("RailOrder", value));
        }
    }
}
