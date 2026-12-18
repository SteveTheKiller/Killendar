using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using System.Windows.Threading;
using Killendar.Features;
using Killendar.Models;
using Killendar.Services;
using Killendar.Shell;
using Xunit;

namespace Killendar.Tests
{
    // Pictures of the main window for a person to look at, drawn off screen: no window is shown.
    // Runs only when KILLENDAR_SNAPSHOTS names a folder for the .png files; otherwise it does nothing.
    [Collection("Calendar settings")]
    public sealed class RenderedSnapshotTests
    {
        [Fact]
        public void DrawTheNewScreens()
        {
            string? folder = Environment.GetEnvironmentVariable("KILLENDAR_SNAPSHOTS");
            if (string.IsNullOrWhiteSpace(folder)) return;
            Directory.CreateDirectory(folder);
            // KILLENDAR_SNAPSHOT_SET picks what to draw: "themes" (every theme, English),
            // "languages" (Dark, in the longer languages), or by default Dark and Light.
            string set = Environment.GetEnvironmentVariable("KILLENDAR_SNAPSHOT_SET") ?? "";
            // KILLENDAR_SNAPSHOT_THEME draws that one theme instead, in English.
            var only = Environment.GetEnvironmentVariable("KILLENDAR_SNAPSHOT_THEME");
            var runs = !string.IsNullOrEmpty(only) ? new[] { (only!, "EnUS") }
                : set == "themes"
                ? Enum.GetNames(typeof(Theme)).Select(t => (t, "EnUS"))
                : set == "languages"
                    ? new[] { "De", "RuRU", "KkKZ", "HuHU", "UkUA", "PlPL", "PtBR", "Fr", "Ar" }.Select(l => ("Dark", l))
                    : new[] { ("Dark", "EnUS"), ("Light", "EnUS") };
            foreach (var (theme, locale) in runs)
                ScratchUiProcess.Run(typeof(RenderedSnapshotFixture), theme + "|" + locale + "|" + folder);
        }
    }

    public sealed class RenderedSnapshotFixture
    {
        public void Run(string scenario)
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    System.IO.Packaging.PackUriHelper.Create(new Uri("file:///calendar.html"));
                    var parts = scenario.Split('|');
                    Exercise(parts[0], parts[1], parts[2]);
                }
                catch (Exception ex) { failure = ex; }
                finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            if (!thread.Join(60000)) throw new TimeoutException("The snapshot fixture exceeded its deadline.");
            if (failure != null) throw new InvalidOperationException(failure.ToString());
        }

        private static bool Small => Environment.GetEnvironmentVariable("KILLENDAR_SNAPSHOT_SET") == "small";
        // KILLENDAR_SNAPSHOT_WIDTH draws the window wider or narrower, as for the title bar's view tabs.
        private static double Width => double.TryParse(Environment.GetEnvironmentVariable("KILLENDAR_SNAPSHOT_WIDTH"), out double w) && w > 0
            ? w : Small ? 1024 : 1400;
        private static double Height => Small ? 768 : 900;

        [System.Runtime.CompilerServices.MethodImpl(System.Runtime.CompilerServices.MethodImplOptions.NoInlining)]
        private static void Exercise(string theme, string locale, string folder)
        {
            using var profile = new SnapshotProfile(theme);
            Seed(profile.Calendars);
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            // The palette slot is filled by ThemeManager.Apply below; Dark only holds its place.
            foreach (string resource in new[] { "Themes/Dark.xaml", "Controls/Controls.xaml", "Controls/AppStyles.xaml", "Strings/en-US.xaml" })
                app.Resources.MergedDictionaries.Add(new ResourceDictionary
                {
                    Source = new Uri("/Killendar;component/" + resource, UriKind.Relative)
                });
            Killendar.Services.AppTheme.Configure();
            ThemeManager.GetSetting = Settings.Get;
            ThemeManager.SetSetting = Settings.Set;
            // The theme as the app builds it: the accent, the derived brushes (dropdowns among
            // them) and the title sizes come from here, not from the theme file alone.
            ThemeManager.Apply((Theme)Enum.Parse(typeof(Theme), theme));
            var language = (Locale)Enum.Parse(typeof(Locale), locale);
            if (language != Locale.EnUS) LocaleManager.Apply(language);
            WorkSchedule.Load(null, null);
            TimeZones.Load("1", "Tokyo Standard Time");
            var window = new MainWindow();
            try
            {
                // Loaded, so it lays out as it does for real, but far off every screen, with no
                // taskbar button and never taking focus: nothing on the desktop changes.
                window.ShowInTaskbar = false;
                window.ShowActivated = false;
                window.WindowStartupLocation = WindowStartupLocation.Manual;
                window.WindowState = WindowState.Normal;
                window.Left = -30000;
                window.Top = -30000;
                window.Width = Width;
                window.Height = Height;
                window.Show();
                window.Left = -30000;
                window.Top = -30000;
                for (int i = 0; i < 5; i++) Pump();
                var calendar = Field<CalendarController>(window, "_calendar");
                string tag = theme.ToLowerInvariant() + (language == Locale.EnUS ? "" : "-" + locale.ToLowerInvariant());
                string prefix = Path.Combine(folder, tag + "-");
                string report = Path.Combine(folder, "audit.txt");
                void Check(string where) => Audit((DependencyObject)window.Content, window.Background ?? Brushes.Black, tag + " " + where, report);

                calendar.GoTo(new DateTime(2026, 12, 15));
                calendar.SelectView("Month");
                Save(window, prefix + "1-month-holidays-and-shown-calendar.png");
                Check("month");

                calendar.SelectView("Week");
                calendar.GoTo(new DateTime(2026, 12, 21));
                Save(window, prefix + "2-week-second-time-zone.png");
                Check("week");

                var store = Field<EventStore>(window, "_store");
                var series = store.Events.Single(e => e.Title == "Market stall");
                var editor = Field<AppointmentEditor>(window, "_appointments");
                editor.Load(series);
                Save(window, prefix + "3-editor-repeat-section.png");
                Check("editor-repeat");

                var zoned = store.Events.Single(e => e.Title == "Call with Tokyo");
                editor.Load(zoned);
                Save(window, prefix + "4-editor-time-zone.png");
                Check("editor-zone");

                var menu = Field<Killendar.Controls.DateSettingsMenu>(window, "_dateSettingsMenu");
                SavePanel(window, menu, "_menu", prefix + "5-date-settings.png");

                Call(window, "BuildShownMenu");
                var shown = Field<ContextMenu>(window, "_shownMenu");
                SaveMenu(window, shown, prefix + "6-show-alongside.png");

                // A new appointment's sidebar heading, then the empty-day card (month cell, and a Day view
                // slot with its Day view tile dimmed) and the Sidebar card, each drawn as the whole card.
                calendar.SelectView("Month");
                editor.NewAt(new DateTime(2026, 12, 22, 9, 0, 0));
                Save(window, prefix + "7-new-appointment.png");
                Check("new-appointment");
                SaveCard(Killendar.Views.CalendarChrome.DayMenu(new DateTime(2026, 12, 22, 9, 0, 0), _ => { }), prefix + "8-day-card.png");
                SaveCard(Killendar.Views.CalendarChrome.DayMenu(new DateTime(2026, 12, 22, 14, 0, 0), _ => { }, timed: true, inDayView: true),
                    prefix + "9-day-slot-card-in-day-view.png");
                var dock = (ContextMenu)window.GetType().GetMethod("BuildSidebarDockMenu", BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(window, null)!;
                SaveCard(dock, prefix + "10-sidebar-card.png");

                // The open view tab standing on each view's card, then the "..." card with everything shed.
                calendar.SelectView("Agenda");
                Save(window, prefix + "11-agenda.png");
                calendar.SelectView("Year");
                Save(window, prefix + "12-year.png");
                calendar.SelectView("Day");
                Save(window, prefix + "13-day.png");
                // The work-hours button lit: Day and Week cut to the working day, the week stretched
                // around anything outside it.
                Killendar.Views.CalendarChrome.WorkHoursToggle!();
                for (int i = 0; i < 3; i++) Pump();
                Save(window, prefix + "13b-day-work-hours.png");
                calendar.SelectView("Week");
                for (int i = 0; i < 3; i++) Pump();
                Save(window, prefix + "13c-week-work-hours.png");
                Killendar.Views.CalendarChrome.WorkHoursToggle!();
                calendar.SelectView("Day");
                var shedList = (System.Collections.IList)window.GetType().GetField("_shed", BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(window)!;
                foreach (var item in shedList) item.GetType().GetField("Shed")!.SetValue(item, true);
                Call(window, "RebuildOverflowMenu");
                SaveCard(Field<ContextMenu>(window, "ViewOverflowMenu"), prefix + "14-overflow-card.png");

                // The hand tool holding Month two and a half weeks on (Views/MonthView.Pan.cs), in both modes.
                calendar.SelectView("Month");
                foreach (bool rolling in new[] { false, true })
                {
                    calendar.SetMonthRollingMode(rolling);
                    calendar.GoTo(new DateTime(2026, 12, 2));
                    for (int i = 0; i < 5; i++) Pump();
                    var month = Field<Killendar.Views.MonthView>(calendar, "_month");
                    month.Hand.Grab(new Point(0, 0));
                    var clip = (FrameworkElement)month.FindName("CalClip");
                    month.PanTo(-2.5 * clip.ActualHeight / (rolling ? 4 : 5));
                    Save(window, prefix + (rolling ? "16-month-dragged-rolling.png" : "15-month-dragged.png"));
                    month.Hand.LetGo(keep: false);
                    if (rolling) continue;
                    // Dragged down a little and let go: the month stays there.
                    month.Hand.Grab(new Point(0, 0));
                    month.PanTo(0.4 * clip.ActualHeight / 5);
                    month.Hand.LetGo(keep: true);
                    Save(window, prefix + "19-month-left.png");
                }

                // Week held part way into the week with the all-day holidays, and Year part way into the next one.
                calendar.SelectView("Week");
                calendar.GoTo(new DateTime(2026, 12, 15));
                for (int i = 0; i < 5; i++) Pump();
                var week = Field<Killendar.Views.WeekView>(calendar, "_week");
                week.Hand.Grab(new Point(0, 0));
                week.PanTo(new Vector(-0.4 * week.ActualWidth, 0));
                Save(window, prefix + "17-week-dragged.png");
                week.Hand.LetGo(keep: false);
                calendar.SelectView("Year");
                for (int i = 0; i < 5; i++) Pump();
                var year = Field<Killendar.Views.YearView>(calendar, "_year");
                year.Hand.Grab(new Point(0, 0));
                year.PanTo(-0.4 * year.ActualHeight);
                Save(window, prefix + "18-year-dragged.png");
                year.Hand.LetGo(keep: true);
                Save(window, prefix + "20-year-left.png");
                calendar.SelectView("Agenda");
                for (int i = 0; i < 5; i++) Pump();
                var agenda = Field<Killendar.Views.AgendaView>(calendar, "_agenda");
                agenda.Hand.Grab(new Point(0, 0));
                agenda.PanTo(new Vector(-0.4 * agenda.ActualWidth, 0));
                Save(window, prefix + "21-agenda-dragged.png");
                agenda.Hand.LetGo(keep: false);
            }
            finally { window.Close(); app.Shutdown(); }
        }

        private static void Seed(string folder)
        {
            var home = new EventStore();
            home.Open(Path.Combine(folder, "Home.kcal"));
            var day = new DateTime(2026, 12, 1);
            home.Add(new CalendarEvent { Title = "Dentist", Start = day.AddDays(2).AddHours(10), End = day.AddDays(2).AddHours(11), Categories = "Red", Location = "Main Street 4" });
            home.Add(new CalendarEvent
            {
                Title = "Market stall", Start = new DateTime(2026, 12, 5, 8, 0, 0), End = new DateTime(2026, 12, 5, 12, 0, 0),
                Repeat = RepeatFreq.Weekly, RepeatDays = [DayOfWeek.Saturday], RepeatShift = 1,
                ExtraDates = [new DateTime(2026, 12, 23), new DateTime(2026, 12, 30)],
            });
            home.Add(new CalendarEvent
            {
                Title = "Board review", Start = new DateTime(2026, 12, 8, 14, 0, 0), End = new DateTime(2026, 12, 8, 15, 0, 0),
                Repeat = RepeatFreq.Monthly, RepeatMonthWeek = 2,
            });
            var tokyo = TimeZoneInfo.FindSystemTimeZoneById("Tokyo Standard Time");
            var call = new CalendarEvent { Title = "Call with Tokyo", Start = TimeZones.FromZone(new DateTime(2026, 12, 22, 9, 0, 0), tokyo) };
            call.End = call.Start.AddHours(1);
            TimeZones.Apply(call, tokyo.Id);
            home.Add(call);
            home.Close();

            var holidays = new EventStore();
            holidays.Open(Path.Combine(folder, "Holidays.kcal"));
            holidays.Add(new CalendarEvent { Title = "Christmas Day", Start = new DateTime(2026, 12, 25), End = new DateTime(2026, 12, 26), AllDay = true });
            holidays.Add(new CalendarEvent { Title = "Boxing Day", Start = new DateTime(2026, 12, 26), End = new DateTime(2026, 12, 27), AllDay = true });
            holidays.Close();

            var work = new EventStore();
            work.Open(Path.Combine(folder, "Work.kcal"));
            work.Add(new CalendarEvent { Title = "Sprint planning", Start = new DateTime(2026, 12, 14, 9, 30, 0), End = new DateTime(2026, 12, 14, 11, 0, 0) });
            work.Add(new CalendarEvent { Title = "Team lunch", Start = new DateTime(2026, 12, 22, 12, 0, 0), End = new DateTime(2026, 12, 22, 13, 30, 0) });
            work.Close();
        }

        private static void Pump() =>
            Dispatcher.CurrentDispatcher.Invoke(() => { }, DispatcherPriority.ApplicationIdle);

        private static void Save(Window window, string path)
        {
            // Long enough for the sidebar's slide and the fades to finish.
            for (int i = 0; i < 20; i++) { Pump(); Thread.Sleep(50); }
            // KILLENDAR_SNAPSHOT_HOVER=Week draws that view tab with the pointer over it, since an off-screen
            // window never gets a real pointer: the hover trigger's two setters, set directly.
            if (Environment.GetEnvironmentVariable("KILLENDAR_SNAPSHOT_HOVER") is { Length: > 0 } hover
                && window.FindName("Tab" + hover) is Button hovered
                && hovered.Template?.FindName("tabHoverLine", hovered) is FrameworkElement line
                && !Equals(hovered.CommandParameter, "selected"))
            {
                line.SetResourceReference(UIElement.VisibilityProperty, "ViewTabAccentVisibility");
                hovered.SetResourceReference(Control.ForegroundProperty, "TextBrush");
            }
            var root = (FrameworkElement)window.Content;
            root.UpdateLayout();
            Pump();
            Write(root, window.Background ?? Brushes.Black, root.ActualWidth, root.ActualHeight, path);
        }

        private static void SavePanel(Window window, object owner, string menuField, string path)
        {
            Call(owner, "Build");
            var menu = Field<ContextMenu>(owner, menuField);
            SaveMenu(window, menu, path);
        }

        /// <summary>A flyout's panel, lifted out of its menu and drawn on the menu's own surface.</summary>
        private static void SaveMenu(Window window, ContextMenu menu, string path)
        {
            var item = (MenuItem)menu.Items[0];
            var panel = (UIElement)item.Header;
            item.Header = null;
            var surface = new Border
            {
                Child = panel,
                Padding = new Thickness(4),
                BorderThickness = new Thickness(1),
                Background = Application.Current.TryFindResource("MenuBackgroundBrush") as Brush ?? Brushes.Gray,
                BorderBrush = Application.Current.TryFindResource("MenuBorderBrush") as Brush ?? Brushes.Gray,
            };
            System.Windows.Documents.TextElement.SetForeground(surface, TextElement_Foreground());
            surface.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            var size = surface.DesiredSize;
            surface.Arrange(new Rect(size));
            surface.UpdateLayout();
            Pump();
            Write(surface, Brushes.Transparent, Math.Ceiling(size.Width), Math.Ceiling(size.Height), path);
            Audit(surface, surface.Background, Path.GetFileNameWithoutExtension(path), Path.Combine(Path.GetDirectoryName(path)!, "audit.txt"));
        }

        /// <summary>A whole card as it opens, template, grain and tiles, opened far off screen and drawn on transparency.</summary>
        private static void SaveCard(ContextMenu card, string path)
        {
            card.Placement = System.Windows.Controls.Primitives.PlacementMode.Absolute;
            card.HorizontalOffset = card.VerticalOffset = -20000;
            card.IsOpen = true;
            for (int i = 0; i < 20; i++) { Pump(); Thread.Sleep(50); }
            card.UpdateLayout();
            Pump();
            Write(card, Brushes.Transparent, Math.Ceiling(card.ActualWidth), Math.Ceiling(card.ActualHeight), path);
            card.IsOpen = false;
            Pump();
        }

        private static Brush TextElement_Foreground() =>
            Application.Current.TryFindResource("TextBrush") as Brush ?? Brushes.White;

        private static void Write(FrameworkElement element, Brush background, double width, double height, string path)
        {
            var back = new DrawingVisual();
            using (var dc = back.RenderOpen()) dc.DrawRectangle(background, null, new Rect(0, 0, width, height));
            var bitmap = new RenderTargetBitmap((int)width, (int)height, 96, 96, PixelFormats.Pbgra32);
            bitmap.Render(back);
            element.BeginAnimation(UIElement.OpacityProperty, null);
            element.Opacity = 1;
            bitmap.Render(element);
            var encoder = new PngBitmapEncoder();
            encoder.Frames.Add(BitmapFrame.Create(bitmap));
            using var file = File.Create(path);
            encoder.Save(file);
        }

        // ---- Audit: what a screen reader cannot name, and text that is hard to read ----

        /// <summary>Every enabled, focusable control a screen reader would announce with no name,
        /// and every visible piece of text below 4.5:1 (3:1 when large) against what is drawn
        /// behind it, written to a report beside the pictures.</summary>
        private static void Audit(DependencyObject root, Brush windowBackground, string where, string reportPath)
        {
            var lines = new List<string>();
            foreach (var element in Descendants(root).OfType<FrameworkElement>())
            {
                if (!element.IsVisible || element.ActualWidth < 1 || element.ActualHeight < 1) continue;
                if (element is Control control && control.Focusable && control.IsEnabled &&
                    !(element is ScrollViewer || element is System.Windows.Controls.Primitives.ScrollBar ||
                      element is System.Windows.Controls.Primitives.Thumb || element is System.Windows.Controls.Primitives.RepeatButton ||
                      element is ContextMenu || element is ToolTip || element is UserControl || element is Window))
                {
                    var peer = System.Windows.Automation.Peers.UIElementAutomationPeer.CreatePeerForElement(element);
                    if (peer != null && peer.IsControlElement() && string.IsNullOrWhiteSpace(peer.GetName()))
                        lines.Add($"NAME  unnamed {element.GetType().Name} {PathOf(element)}");
                }
                if (element is TextBlock text && !string.IsNullOrWhiteSpace(text.Text) && text.IsEnabled &&
                    text.Foreground is SolidColorBrush fore)
                {
                    var back = BackgroundOf(text, windowBackground);
                    double opacity = 1;
                    for (DependencyObject? d = text; d != null; d = VisualTreeHelper.GetParent(d))
                        if (d is UIElement u) opacity *= u.Opacity;
                    var fg = Blend(fore.Color, back, opacity * fore.Opacity);
                    double ratio = Contrast(fg, back);
                    bool large = text.FontSize >= 24 || (text.FontSize >= 18.66 && text.FontWeight.ToOpenTypeWeight() >= 700);
                    // An icon (a Segoe MDL2 glyph) is a graphic: 3:1, as WCAG 1.4.11 has it.
                    bool icon = text.FontFamily?.Source?.IndexOf("MDL2", StringComparison.OrdinalIgnoreCase) >= 0 ||
                                text.FontFamily?.Source?.IndexOf("Fluent", StringComparison.OrdinalIgnoreCase) >= 0;
                    double need = large || icon ? 3.0 : 4.5;
                    if (ratio < need)
                    {
                        string sample = text.Text.Length > 40 ? text.Text.Substring(0, 40) : text.Text;
                        lines.Add($"CONTRAST {ratio:0.00} (needs {need}) fg {Hex(fg)} bg {Hex(back)} {text.FontSize:0.#}px \"{sample.Replace('\n', ' ')}\" {PathOf(text)}");
                    }
                }
            }
            File.AppendAllLines(reportPath, lines.Distinct().Select(l => where + "  " + l));
        }

        private static IEnumerable<DependencyObject> Descendants(DependencyObject root)
        {
            var stack = new Stack<DependencyObject>();
            stack.Push(root);
            while (stack.Count > 0)
            {
                var node = stack.Pop();
                yield return node;
                int count = node is Visual || node is System.Windows.Media.Media3D.Visual3D ? VisualTreeHelper.GetChildrenCount(node) : 0;
                for (int i = count - 1; i >= 0; i--) stack.Push(VisualTreeHelper.GetChild(node, i));
            }
        }

        /// <summary>The nearest solid (or gradient, averaged) fill behind an element.</summary>
        private static Color BackgroundOf(DependencyObject element, Brush windowBackground)
        {
            for (DependencyObject? d = VisualTreeHelper.GetParent(element) ?? element; d != null; d = VisualTreeHelper.GetParent(d))
            {
                Brush? brush = d switch
                {
                    // Only what paints: a control's Background shows only where its template uses it.
                    Panel p => p.Background,
                    Border b => b.Background,
                    TextBlock t => t.Background,
                    _ => null,
                };
                var color = Solid(brush);
                if (color.HasValue) return color.Value;
            }
            return Solid(windowBackground) ?? Colors.Black;
        }

        private static Color? Solid(Brush? brush)
        {
            switch (brush)
            {
                case SolidColorBrush s when s.Color.A >= 200 && s.Opacity >= 0.8:
                    return s.Color;
                case GradientBrush g when g.GradientStops.Count > 0 && g.Opacity >= 0.8:
                    var stops = g.GradientStops;
                    if (stops.Any(x => x.Color.A < 200)) return null;
                    return Color.FromRgb((byte)stops.Average(x => x.Color.R), (byte)stops.Average(x => x.Color.G), (byte)stops.Average(x => x.Color.B));
                default:
                    return null;
            }
        }

        private static Color Blend(Color fg, Color bg, double alpha)
        {
            alpha *= fg.A / 255.0;
            byte Mix(byte f, byte b) => (byte)Math.Round(f * alpha + b * (1 - alpha));
            return Color.FromRgb(Mix(fg.R, bg.R), Mix(fg.G, bg.G), Mix(fg.B, bg.B));
        }

        private static double Contrast(Color a, Color b)
        {
            static double Channel(byte c) { double v = c / 255.0; return v <= 0.03928 ? v / 12.92 : Math.Pow((v + 0.055) / 1.055, 2.4); }
            static double Luma(Color c) => 0.2126 * Channel(c.R) + 0.7152 * Channel(c.G) + 0.0722 * Channel(c.B);
            double la = Luma(a), lb = Luma(b);
            return (Math.Max(la, lb) + 0.05) / (Math.Min(la, lb) + 0.05);
        }

        private static string Hex(Color c) => $"#{c.R:X2}{c.G:X2}{c.B:X2}";

        /// <summary>Where an element is: the x:Names of it and its named ancestors.</summary>
        private static string PathOf(DependencyObject element)
        {
            var names = new List<string>();
            for (DependencyObject? d = element; d != null && names.Count < 4; d = VisualTreeHelper.GetParent(d))
                if (d is FrameworkElement f && !string.IsNullOrEmpty(f.Name)) names.Add(f.Name);
            return names.Count == 0 ? "(unnamed)" : string.Join(" < ", names);
        }

        private static T Field<T>(object owner, string name) =>
            (T)owner.GetType().GetField(name, BindingFlags.NonPublic | BindingFlags.Instance)!.GetValue(owner)!;

        private static void Call(object owner, string name) =>
            owner.GetType().GetMethod(name, BindingFlags.NonPublic | BindingFlags.Instance)!.Invoke(owner, null);

        private sealed class SnapshotProfile : IDisposable
        {
            private readonly string _root = Path.Combine(TestScratch.Root + @"\snapshots", Guid.NewGuid().ToString("N"));
            private readonly FieldInfo _dir = typeof(Settings).GetField("Dir", BindingFlags.NonPublic | BindingFlags.Static)!;
            private readonly FieldInfo _path = typeof(Settings).GetField("FilePath", BindingFlags.NonPublic | BindingFlags.Static)!;
            private readonly FieldInfo _cache = typeof(Settings).GetField("_cache", BindingFlags.NonPublic | BindingFlags.Static)!;
            public string Calendars => Path.Combine(_root, "calendars");
            public SnapshotProfile(string theme)
            {
                Directory.CreateDirectory(Calendars);
                _dir.SetValue(null, _root);
                _path.SetValue(null, Path.Combine(_root, "settings.json"));
                _cache.SetValue(null, new Dictionary<string, string>
                {
                    ["KillendarDataDir"] = Calendars,
                    ["ActiveKillendar"] = "Home.kcal",
                    ["CheckForUpdatesOnStartup"] = "0",
                    ["CloseToTray"] = "0",
                    ["Theme"] = theme,
                    [ShownCalendars.Setting] = "Work.kcal|#8E6CC9",
                    [Holidays.Setting] = "Holidays.kcal",
                    [TimeZones.ShowSetting] = "1",
                    [TimeZones.SecondSetting] = "Tokyo Standard Time",
                    ["TimeGridDensity"] = "1",
                    // The What's new card's backdrop would dim every screen to about half strength.
                    [MainWindow.WhatsNewEnabledSetting] = "0",
                });
                // KILLENDAR_SNAPSHOT_SCALE draws at an app size such as 1.25, and KILLENDAR_SNAPSHOT_ICONS=small
                // draws the toolbar as small icons without labels, the bar's shortest mode.
                var settings = (Dictionary<string, string>)_cache.GetValue(null)!;
                if (Environment.GetEnvironmentVariable("KILLENDAR_SNAPSHOT_SCALE") is { Length: > 0 } scale) settings["AppScale"] = scale;
                if (Environment.GetEnvironmentVariable("KILLENDAR_SNAPSHOT_ICONS") == "small")
                {
                    settings["ToolbarIconSize"] = "Small";
                    settings["ToolbarLabels"] = "None";
                }
            }
            public void Dispose()
            {
                SqliteCleanup();
                try { Directory.Delete(_root, true); } catch (IOException) { }
            }
            private static void SqliteCleanup() => Microsoft.Data.Sqlite.SqliteConnection.ClearAllPools();
        }
    }
}
