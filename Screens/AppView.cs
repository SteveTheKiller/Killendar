using System.Diagnostics;
using System.Globalization;
using Avalonia;
using Avalonia.Animation;
using Avalonia.Animation.Easings;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Platform;
using Avalonia.Input;
using Avalonia.Interactivity;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.Styling;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Killendar.Services;

namespace Killendar.Screens
{
    /// <summary>
    /// The whole app: the calendar over all of the screen, the panel that a swipe brings out, and whatever
    /// page or question is in front of them. On a tablet the panel stands beside the calendar.
    /// </summary>
    internal sealed partial class AppView : UserControl
    {
        /// <summary>From this size on there is room for the panel beside the calendar.</summary>
        private const double TabletWidth = 700, TabletHeight = 560, PanelWidth = 350;

        private readonly Grid _root = new() { ColumnDefinitions = new("Auto,*") };
        private readonly Panel _grain = new(), _calendarHost = new(), _beside = new(), _over = new(), _front = new();
        private readonly Border _scrim = new() { Background = new SolidColorBrush(Colors.Black, 0.66), IsVisible = false, Opacity = 0 };
        private readonly TranslateTransform _slide = new();
        private readonly List<Layer> _layers = [];
        private readonly Func<DateTimeOffset> _now;
        private readonly LockRules _locks;
        private Border? _toast;
        private DispatcherTimer? _toastEnds;
        private readonly Task _mayOpen;
        private bool _panelOpen, _started, _ended;

        private sealed record Layer(Control View, Action? Closed, bool CanBack);

        internal AppView(Host host, Func<DateTimeOffset>? now = null)
        {
            Host = host;
            _now = now ?? (() => DateTimeOffset.Now);
            // A Killendar being unlocked has a password too, though it is not open yet.
            _locks = new LockRules(() => Store.HasPassword || _unlocking, _now);
            Kit = MakeKit();
            _mayOpen = Checks.Open(this);
            Serving.Start(() => Kit.W, host);
            HtmlExport.ThemeKey = () => Kit.P.Theme == "98SE" ? "se98" : Kit.P.Theme.ToLowerInvariant();
            Calendar = new CalendarPane(this);
            Side = new SidePanel(this);
            Store.Changed += PlanChanged;
            ReminderBook.Answered += PlanReminders;

            Grid.SetColumn(_calendarHost, 1);
            foreach (var layer in new Control[] { _scrim, _over, _front }) Grid.SetColumnSpan(layer, 2);
            _root.Children.AddRange([_beside, _calendarHost, _scrim, _over, _front]);
            _over.HorizontalAlignment = HorizontalAlignment.Left;
            _over.RenderTransform = _slide;
            _scrim.Tapped += (_, _) => ClosePanel();
            Content = new Panel { Children = { _grain, _root } };
            AddHandler(PointerPressedEvent, SwipePressed, RoutingStrategies.Tunnel, true);
            AddHandler(PointerMovedEvent, SwipeMoved, RoutingStrategies.Tunnel, true);
            AddHandler(PointerReleasedEvent, SwipeReleased, RoutingStrategies.Tunnel, true);
            StartSync();
            Build();
        }

        internal Host Host { get; }
        internal EventStore Store { get; } = new();
        internal Kit Kit { get; private set; }
        internal CalendarPane Calendar { get; }
        internal SidePanel Side { get; }

        internal DateTime Today => _now().Date;

        /// <summary>Off in tests, which look at the app between two frames.</summary>
        internal static bool Moves = true;

        // ---- Start, theme and language ----

        private Kit MakeKit()
        {
            string theme = Settings.Get("Theme") ?? "Dark";
            var palette = new Palette(theme, Settings.Get(Palette.AccentSetting(theme)) ?? Palette.FirstAccent(theme));
            if (_ink?.IsFor(palette) != true)
            {
                _ink?.Stop();
                _ink = Ink.Has(palette) ? new Ink(palette, Host.Log) : null;
                DrawInk();
            }
            Grain.IsOn = Options.Is(Grain.Setting, true);
            return new Kit(palette, new Words(Settings.Get("Locale") ?? Words.For(Host.Region)), _ink) { Failed = Failed, Told = Toast };
        }

        private void Failed(Exception problem)
        {
            Host.Log(problem);
            Toast(problem.Message);
        }

        /// <summary>The phone's own settings may have changed while the app was out of sight.</summary>
        internal void FollowPhone()
        {
            Serving.SetCulture(Kit.W, Host);
            if (Store.IsOpen) Calendar.Refresh();
            PlanReminders();
        }

        private Ink? _ink;

        private void DrawInk()
        {
            if (TopLevel.GetTopLevel(this) is { } top) _ink?.Draw(Bounds.Size, top.RenderScaling);
        }

        /// <summary>Draws everything again after a change of theme, accent or language.</summary>
        internal void Restyle()
        {
            Kit = MakeKit();
            Serving.SetCulture(Kit.W, Host);
            Build();
            PlanReminders();
        }

        private void Build()
        {
            FontFamily = Kit.Sans;
            Foreground = Kit.P.Flat("TextBrush");
            Background = Kit.HasInk ? Kit.Ground("PaneBrush") : Kit.P.Flat("PaneBrush");
            _grain.Children.Clear();
            _grain.Children.Add(new Grain(Kit.P));
            FlowDirection = Kit.W.IsRightToLeft ? FlowDirection.RightToLeft : FlowDirection.LeftToRight;
            if (Application.Current is { } app) app.RequestedThemeVariant = Kit.P.IsDark ? ThemeVariant.Dark : ThemeVariant.Light;
            Calendar.Build();
            Side.Build();
            if (_calendarHost.Children.Count == 0) _calendarHost.Children.Add(Calendar);
            PlacePanel();
            ApplyFullScreen();
        }

        protected override void OnAttachedToVisualTree(VisualTreeAttachmentEventArgs e)
        {
            base.OnAttachedToVisualTree(e);
            if (TopLevel.GetTopLevel(this) is not { } top) return;
            top.ScalingChanged += (_, _) => DrawInk();
            TopLevel.SetAutoSafeAreaPadding(this, false);
            if (top.InsetsManager is { } insets)
            {
                insets.DisplayEdgeToEdgePreference = true;
                // This comes after every layout. The keyboard's own event does not come when another app
                // covers this one and takes the keyboard away with it.
                var hideAgain = new DispatcherTimer { Interval = TimeSpan.FromSeconds(2.5) };
                hideAgain.Tick += (_, _) => { hideAgain.Stop(); if (Options.Is("FullScreen")) ApplyFullScreen(); };
                insets.SafeAreaChanged += (_, _) =>
                {
                    PlaceAgain();
                    // A swipe from the edge brought the bars out, and where it also goes back they would stay.
                    if (Options.Is("FullScreen") && Host.CanHideNavigation && insets.IsSystemBarVisible == true) hideAgain.Start();
                };
                // Android tells how high its bars are before the window knows its scale, and not again after.
                top.ScalingChanged += (_, _) => PlaceAgain();
            }
            void PlaceAgain() => PlaceKeyboard(top.InputPane?.State == InputPaneState.Open, top.InputPane?.OccludedRect ?? default);
            if (top.InputPane is { } keyboard) keyboard.StateChanged += (_, change) => PlaceKeyboard(change.NewState == InputPaneState.Open, change.EndRect);
            top.KeyDown += KeyPressed;
            top.BackRequested += (_, back) => back.Handled = Back();
            PlaceSafely();
            ApplyFullScreen();
            if (_started) return;
            _started = true;
            // After the first picture, so the app shows up before it asks for a password.
            Dispatcher.UIThread.Post(async () =>
            {
                await _mayOpen;
                if (_ended) return;
                try { Erasing.Finish(Host); }
                catch (Exception ex) when (ex is not OutOfMemoryException) { Host.Log(ex); }
                OpenCalendar();
            }, DispatcherPriority.Background);
        }

        private double _keyboard;

        /// <summary>The parts of the screen that the system draws over: the status bar, the navigation bar and the camera. Left is
        /// where the text begins, which is the right side of the phone in a language that runs from right to left.</summary>
        internal Thickness Safe { get; private set; }

        internal bool IsKeyboardOpen => _keyboard > 0;

        internal void PlaceKeyboard(bool open, Rect keyboard)
        {
            double before = _keyboard;
            _keyboard = open && keyboard.Height > 0 && TopLevel.GetTopLevel(this) is { } top ? Math.Max(0, top.ClientSize.Height - keyboard.Top) : 0;
            PlaceSafely();
            LetIn(before > 0 && _keyboard == 0 && Editors.Any());
            // The field was in sight when it was tapped, and may be behind the keyboard that came for it.
            if (_keyboard > before) Dispatcher.UIThread.Post(() =>
            {
                if (TopLevel.GetTopLevel(this)?.FocusManager?.GetFocusedElement() is not TextBox box) return;
                var field = box.Parent?.Parent as Control ?? box;   // with its frame (Kit.Field)
                field.BringIntoView(new Rect(field.Bounds.Size).Inflate(10));
            }, DispatcherPriority.Background);
        }

        private void PlaceSafely()
        {
            var top = TopLevel.GetTopLevel(this);
            Safe = (Options.Is("FullScreen") ? Host.FullScreenEdges(top?.RenderScaling ?? 1) : null) ?? top?.InsetsManager?.SafeAreaPadding ?? default;
            // Android means the left of the phone. Here left is where the text begins.
            if (FlowDirection == FlowDirection.RightToLeft) Safe = new(Safe.Right, Safe.Top, Safe.Left, Safe.Bottom);
            Hole = FindHole(top);
            if (IsKeyboardOpen) Safe = new(Safe.Left, Safe.Top, Safe.Right, 0);
            _root.Margin = new(0, 0, 0, _keyboard);
            Calendar.Place();
            Side.Place();
            foreach (var layer in _layers) if (layer.View is Page page) page.Place();
        }

        /// <summary>The camera that the line at the top goes around in full screen, measured from where the
        /// text begins. Null where that line stays under whatever is at the top.</summary>
        internal Rect? Hole { get; private set; }

        /// <summary>How far something between these two heights has to stay from the edge where the text begins. Nothing
        /// where only a camera above or below it covers that side, as on a phone on its side.</summary>
        internal double StartBeside(double top, double bottom)
        {
            bool right = FlowDirection == FlowDirection.RightToLeft;
            if (Safe.Left <= 0 || Host.SideCamera(TopLevel.GetTopLevel(this)?.RenderScaling ?? 1, right) is not { } camera) return Safe.Left;
            double strip = right ? Bounds.Width - camera.Left : camera.Right;
            return (camera.Top >= bottom || camera.Bottom <= top) && strip >= Safe.Left - 1 ? 0 : Safe.Left;   // a wider strip has navigation buttons in it
        }

        /// <summary>Where the line at the top begins.</summary>
        internal double HeadTop => Hole == null ? Safe.Top : 0;

        // Android counts the whole strip beside a camera as covered, as high as the status bar, also while
        // that is hidden. A small camera near the middle leaves room for buttons and a title on both sides.
        private Rect? FindHole(TopLevel? top)
        {
            if (!Options.Is("FullScreen") || IsWide || Safe.Top <= 0 || Safe.Left + Safe.Right > 0) return null;
            if (Host.CanHideNavigation && top?.InsetsManager?.IsSystemBarVisible == true) return null;
            if (Host.CameraHole(top?.RenderScaling ?? 1) is not { } hole || hole.Bottom > 58 || hole.Width > 70) return null;
            if (hole.Left < 140 || Bounds.Width - hole.Right < 140) return null;
            return FlowDirection == FlowDirection.RightToLeft ? new(Bounds.Width - hole.Right, hole.Y, hole.Width, hole.Height) : hole;
        }

        internal void ApplyFullScreen()
        {
            bool full = Options.Is("FullScreen");
            if (TopLevel.GetTopLevel(this)?.InsetsManager is { } insets) insets.IsSystemBarVisible = !(full && Host.CanHideNavigation);
            Host.FullScreenSet(full);   // after Avalonia, which has its own idea of what a swipe does then
            PlaceSafely();
        }

        internal void Browse(string address) => TopLevel.GetTopLevel(this)?.Launcher.LaunchUriAsync(new Uri("https://" + address));

        /// <summary>For work that nobody waits for, or nobody would hear what went wrong with it.</summary>
        internal async void Watch(Task work)
        {
            try { await work; }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Host.Log(ex); Toast(ex.Message); }
        }

        /// <summary>Shows one of the system's own pickers. It covers the app like any other app would, and whatever is picked there
        /// has to find the calendar still open.</summary>
        internal async Task<T> Pick<T>(Func<Task<T>> picker)
        {
            _locks.IsPicking = true;
            try { return await picker(); }
            finally { _locks.IsPicking = false; }
        }

        // ---- The open Killendar ----

        /// <summary>Opens the Killendar in use, or asks for its password first.</summary>
        internal void OpenCalendar()
        {
            try
            {
                Store.Prepare();
                // Opening a file that is gone would make an empty one under its name.
                if (!File.Exists(EventStore.ActivePath))
                {
                    if (EventStore.ListKillendars() is not [var first, ..]) { ForgetReminders(); Show(new WelcomePage(this), canBack: false); TellRemoved(); LinkLater(); return; }
                    EventStore.SetActive(first);
                }
                if (EventStore.ActiveIsEncrypted()) { Show(new UnlockPage(this), canBack: false); TellRemoved(); return; }
                Store.Open(EventStore.ActivePath);
                Opened();
            }
            catch (Exception ex) when (ex is not OutOfMemoryException)
            {
                Host.Log(ex);
                // The file is there and stays as it is. Another one can be chosen.
                Show(new FilesPage(this), canBack: false);
                Toast(Kit.W.Of("Status_LoadError", ex.Message));
            }
        }

        /// <summary>A Killendar has just been opened.</summary>
        internal void Opened()
        {
            CloseAll();
            Reopened();
            if (!IsWide) ClosePanel(atOnce: true);
            if (_unfinished.Remove(EventStore.ActiveFile, out var draft)) Show(new EditorPage(this, draft));
            _ = Backup();
            ShowReminder();
            TellRemoved();
            // After the work that opened it, if there was any, is over.
            Dispatcher.UIThread.Post(() => _ = Transfer.TakeWaiting(this), DispatcherPriority.Background);
        }

        /// <summary>It was closed and opened again, such as for another password. Whatever is in front of it stays.</summary>
        internal void Reopened()
        {
            Host.HideFromSwitcher(Store.HasPassword);
            ShownCalendars.Reload(EventStore.ActiveFile);
            Holidays.Load(Store, EventStore.ActiveFile);
            Side.Build();
            Calendar.Refresh();
            PlanReminders();
        }

        // ---- Reminders ----

        private bool _planning, _planWaits;
        private long _planned;
        private TimeSpan _planTook;

        /// <summary>A plan is done. With thousands of appointments it can take most of a second.</summary>
        internal void Planned(TimeSpan took) => (_planned, _planTook) = (Stopwatch.GetTimestamp(), took);

        /// <summary>What other devices have changed comes in many small pieces, hundreds of them in a first sync. So for these,
        /// planning takes a tenth of the time at most. Once the app is out of sight nothing may wait, because the phone can stop
        /// it at any moment.</summary>
        private void PlanChanged()
        {
            // The phone may have slept in the middle of the last one, so that number has a limit.
            var wait = TimeSpan.FromSeconds(Math.Min(9 * _planTook.TotalSeconds, 20)) - Stopwatch.GetElapsedTime(_planned);
            if (Sync?.IsArriving != true || IsAway && !_looking || wait <= TimeSpan.Zero) { PlanReminders(); return; }
            if (_planWaits) return;
            _planWaits = true;
            DispatcherTimer.RunOnce(PlanWhatWaits, wait);
        }

        private void PlanWhatWaits() { if (_planWaits) PlanReminders(); }

        /// <summary>Tells the phone what to remind of, once after however many changes. The calendar may be
        /// changed on another thread.</summary>
        internal void PlanReminders()
        {
            if (_planning) return;
            _planning = true;
            Dispatcher.UIThread.Post(() =>
            {
                _planning = false;
                if (_working) return;   // asked for again when the work is done
                long since = Stopwatch.GetTimestamp();
                try
                {
                    // What is closed keeps its last plan.
                    if (Store.IsOpen) { Plan(); PlanChecks(); }
                    Host.Remind();
                    Planned(Stopwatch.GetElapsedTime(since));
                    if (!Store.IsOpen || IsAway || Host.MayRemind != false || Options.Is("AskedToRemind") || !Store.Events.Any(e => e.ReminderMinutes != null)) return;
                    Options.Set("AskedToRemind", true);
                    Host.AskToRemind();
                }
                catch (Exception ex) when (ex is not OutOfMemoryException) { Host.Log(ex); }
            }, DispatcherPriority.Background);
        }

        /// <summary>Whether the phone can look for what other devices change while this one is locked.</summary>
        private bool _hearsLocked;

        private void Plan()
        {
            _planWaits = false;
            if (WhileLocked.Plan(Store, Sync, Kit.W, _now(), Host) is { } hears) _hearsLocked = hears;
        }

        /// <summary>The last moment to do it. Something may have changed just now, and what syncs has moved on too.</summary>
        private void PlanBeforeItCloses()
        {
            if (!Store.IsOpen || _working) return;
            try { Plan(); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Host.Log(ex); }   // it closes in any case
        }

        /// <summary>The calendar that the plan was made from is gone.</summary>
        internal void ForgetReminders()
        {
            ReminderBook.Clear();
            Host.Remind();
        }

        private (Guid Id, DateTime Start)? _toShow;

        /// <summary>A notification was tapped: its day, after the password if there is one. It has been seen then.</summary>
        internal void OpenReminder(string key)
        {
            string[] parts = key.Split('|');
            if (parts.Length != 2 || !Guid.TryParse(parts[0], out var id) || !long.TryParse(parts[1], NumberStyles.None, CultureInfo.InvariantCulture, out long ticks) || ticks > DateTime.MaxValue.Ticks) return;
            _toShow = (id, new DateTime(ticks, DateTimeKind.Utc));
            ReminderBook.Dismiss(key);
            if (Store.IsOpen) ShowReminder();
        }

        private void ShowReminder()
        {
            if (_toShow is not { } which) return;
            _toShow = null;
            if (Store.Events.FirstOrDefault(e => e.Id == which.Id) is not { } one) return;
            // Not over something that is being written or done.
            if (_layers.Any(l => l.View is EditorPage || !l.CanBack)) return;
            CloseAll();
            if (!IsWide) ClosePanel(atOnce: true);
            Calendar.Show(ViewKind.Day, one.AllDay ? which.Start : which.Start.ToLocalTime());
        }

        // What was being written when its Killendar closed, by file. The lock cannot wait for an answer, so
        // the question whether to save comes after the password.
        private readonly Dictionary<string, Draft> _unfinished = [];

        private void KeepUnfinished()
        {
            if (Store.IsOpen && _layers.Select(l => l.View).OfType<EditorPage>().FirstOrDefault() is { Draft: { HasChanges: true } draft }) _unfinished[EventStore.ActiveFile] = draft;
        }

        private async Task Backup()
        {
            var (_, error) = await Store.BackupIfDueWithErrorAsync(_now().DateTime);
            if (error != null) Toast(Kit.W.Of("Status_BackupFailed", error));
        }

        /// <summary>Closes the Killendar. Nothing of it stays on the screen. In memory there is only an
        /// appointment that was still being written.</summary>
        internal void PutAway()
        {
            KeepUnfinished();
            PlanBeforeItCloses();
            Store.Close();
            Holidays.Close();
            ShownCalendars.CloseAll();
            Calendar.Refresh();
        }

        private bool _working, _lockAfterwards;

        internal bool IsWorking => _working;

        /// <summary>Calendar files that have arrived and are not taken in yet (<see cref="Transfer"/>).</summary>
        internal Queue<(string Path, string Kind)> Waiting { get; } = [];
        internal bool IsImporting { get; set; }

        /// <summary>Does something slow with the file off the screen's own thread. Until it is done,
        /// nothing else can be touched and the app does not lock itself.</summary>
        internal async Task Work(Action work, Action done, Action<Exception> failed)
        {
            var card = Kit.Card(Kit.Text(Kit.W["Phone_Working"], 17));
            (card.HorizontalAlignment, card.VerticalAlignment) = (HorizontalAlignment.Center, VerticalAlignment.Center);
            var wait = new Border { Background = new SolidColorBrush(Colors.Black, 0.6), Child = card };
            _working = true;
            Show(wait, canBack: false);
            Exception? problem = null;
            try { await Task.Run(work); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Host.Log(ex); problem = ex; }
            _working = false;
            PlanReminders();
            Close(wait);
            try { if (problem == null) done(); else failed(problem); }
            // Nobody waits for this task, so nobody else would hear of it.
            catch (Exception ex) when (ex is not OutOfMemoryException) { Host.Log(ex); Toast(ex.Message); }
            if (!_lockAfterwards)
            {
                Dispatcher.UIThread.Post(() => _ = Transfer.TakeWaiting(this), DispatcherPriority.Background);
                LinkLater();
                EraseIfRemoved();
                return;
            }
            _lockAfterwards = false;
            Lock();
        }

        // ---- Locking ----

        private bool _unlocking;

        /// <summary>Opens a locked Killendar off the screen's thread, since making the key takes a phone a
        /// moment. False when the app was locked again meanwhile: the calendar is closed and stays behind
        /// the password.</summary>
        internal async Task<bool> Unlock(string path, string password)
        {
            _unlocking = true;
            try { await Task.Run(() => Store.Open(path, password)); }
            finally { _unlocking = false; }
            if (!_lockAfterwards) return true;
            _lockAfterwards = false;
            PutAway();
            return false;
        }

        /// <summary>Puts the app behind its password.</summary>
        internal void Lock()
        {
            if (_working || _unlocking) { _lockAfterwards = true; return; }
            if (!Store.HasPassword) return;
            PutAway();
            CloseAll();
            ClosePanel(atOnce: true);
            Show(new UnlockPage(this), canBack: false);
        }

        /// <summary>The app went out of sight. The system may end it at any time from here on.</summary>
        internal void Left()
        {
            IsAway = true;
            // Before locking: the backup takes its copy of the calendar at once.
            _ = BackupsPage.IfDue(this);
            if (_locks.Left()) { Lock(); return; }
            PlanBeforeItCloses();
            Sync?.Host.Hurry();   // the system stops the app in a moment
        }

        /// <summary>The window is going away for good. Another one may follow in the same process.</summary>
        internal void Ended()
        {
            _ended = true;
            ReminderBook.Answered -= PlanReminders;
            PutAway();
            EndSync();
            Checks.Close(this);
        }

        /// <summary>Nobody is looking at the app, so it asks for nothing.</summary>
        internal bool IsAway { get; private set; }

        internal void Returned()
        {
            IsAway = false;
            if (_locks.Returned()) Lock();
            else
            {
                (Front as UnlockPage)?.Greet();
                Sync?.Host.Hurry();
            }
            Store.FollowClock();   // the phone can be in another time zone by now
            Calendar.NewDay();
        }

        internal void ScreenLocked()
        {
            IsAway = true;
            if (_locks.ScreenLocked()) Lock();
        }

        // ---- Pages and questions in front ----

        internal void Show(Control view, Action? closed = null, bool canBack = true)
        {
            if (view is Page page) page.Place();
            _layers.Add(new(view, closed, canBack));
            _front.Children.Add(view);
        }

        internal void Close(Control view)
        {
            int at = _layers.FindIndex(l => ReferenceEquals(l.View, view));
            if (at < 0) return;
            var layer = _layers[at];
            bool wasEditing = Editors.Any();
            _layers.RemoveAt(at);
            _front.Children.Remove(view);
            LetIn(wasEditing);
            layer.Closed?.Invoke();
        }

        /// <summary>The same page anew, with what is true now, scrolled to where it was.</summary>
        internal void Replace(Page old, Page page)
        {
            int at = _layers.FindIndex(l => ReferenceEquals(l.View, old));
            if (at < 0) return;
            double down = old.ScrolledTo;
            page.Place();
            _layers[at] = _layers[at] with { View = page };
            _front.Children[_front.Children.IndexOf(old)] = page;
            page.ScrolledTo = down;
        }

        internal void CloseAll()
        {
            while (_layers.Count > 0) Close(_layers[^1].View);
        }

        internal Control? Front => _layers.Count > 0 ? _layers[^1].View : null;

        /// <summary>Back, from the button or the gesture. False leaves it to the system, which leaves the app.</summary>
        internal bool Back()
        {
            if (_layers.Count > 0)
            {
                if (!_layers[^1].CanBack) return false;
                if (_layers[^1].View is Page page) page.Leave(); else Close(_layers[^1].View);
                return true;
            }
            if (!_panelOpen || IsWide) return false;
            ClosePanel();
            return true;
        }

        /// <summary>A line that says what happened and goes away by itself.</summary>
        internal void Toast(string text)
        {
            if (_toast != null) _root.Children.Remove(_toast);
            _toastEnds?.Stop();
            var toast = new Surface
            {
                Child = Kit.Text(text, 14.5, "MenuTextBrush"),
                Background = Kit.Ground("MenuBackgroundBrush"),
                BorderBrush = Kit.P["MenuBorderBrush"],
                BorderThickness = new(1),
                Padding = new(16, 10),
                Margin = new(24, 0, 24, 24 + Safe.Bottom),
                MaxWidth = 480,
                HorizontalAlignment = HorizontalAlignment.Center,
                VerticalAlignment = VerticalAlignment.Bottom,
                IsHitTestVisible = false,
            };
            toast.Cover(Kit.P);
            if (Kit.P.Theme != "98SE") toast.Raise(Kit.P["MenuBackgroundBrush"]);
            _toast = toast;
            AutomationProperties.SetLiveSetting(_toast, AutomationLiveSetting.Polite);
            AutomationProperties.SetName(_toast, text);
            Grid.SetColumnSpan(_toast, 2);
            _root.Children.Add(_toast);
            _toastEnds = new DispatcherTimer(TimeSpan.FromSeconds(Math.Clamp(text.Length / 14.0, 3, 9)), DispatcherPriority.Background, (timer, _) =>
            {
                ((DispatcherTimer)timer!).Stop();
                if (_toast != null) _root.Children.Remove(_toast);
                _toast = null;
            });
            _toastEnds.Start();
        }

        // ---- The panel ----

        internal bool IsWide => Bounds.Width >= TabletWidth && Bounds.Height + _keyboard >= TabletHeight;
        /// <summary>A phone on its side, or half of a screen.</summary>
        internal bool IsLow => Room < TabletHeight;
        /// <summary>The height of the screen, also while a keyboard covers a part of it.</summary>
        internal double Room => Bounds.Height + _keyboard;
        internal bool IsPanelOpen => _panelOpen;

        private double Wide => Math.Min(Math.Min(PanelWidth + Safe.Left, Math.Max(300, Bounds.Width * 0.85)), Math.Max(0, Bounds.Width - 44));

        private bool _wasWide;
        private Size _measuredFor;

        // With the screen off, Android leaves a surface one pixel wide to measure for and the app is still
        // placed on the whole screen. Once the right size is back, everything has its right size again, but
        // a control that is given the same place as before does not place what is in it again.
        protected override Size MeasureOverride(Size available)
        {
            var size = base.MeasureOverride(available);
            if (available != _measuredFor)
            {
                _measuredFor = available;
                foreach (var inside in this.GetSelfAndVisualDescendants().OfType<Layoutable>()) inside.InvalidateArrange();
            }
            return size;
        }

        protected override void OnPropertyChanged(AvaloniaPropertyChangedEventArgs change)
        {
            base.OnPropertyChanged(change);
            if (change.Property != BoundsProperty || Side == null) return;
            if (IsWide != _wasWide && Bounds.Width > 0)
            {
                _wasWide = IsWide;
                // Beside the calendar it is where it was last left, and over it it starts out of the way.
                _panelOpen = IsWide && Options.Is("PanelBeside", true);
            }
            PlacePanel();
            PlaceSafely();
            DrawInk();
        }

        private void PlacePanel()
        {
            var home = IsWide ? _beside : _over;
            if (Side.Parent is Panel other && !ReferenceEquals(other, home)) other.Children.Remove(Side);
            if (Side.Parent == null) home.Children.Add(Side);
            Side.Width = IsWide ? PanelWidth + Safe.Left : Wide;
            _over.Width = Wide;
            Settle(animate: false);
        }

        internal void OpenPanel()
        {
            if (!Store.IsOpen) return;
            _panelOpen = true;
            if (IsWide) Options.Set("PanelBeside", true);
            Settle();
        }

        internal void ClosePanel(bool atOnce = false)
        {
            _panelOpen = false;
            if (IsWide && !atOnce) Options.Set("PanelBeside", false);
            Settle(!atOnce);
        }

        private void Settle(bool animate = true)
        {
            _beside.IsVisible = IsWide && _panelOpen;
            Slide(_panelOpen ? 0 : -Wide, animate);
            Calendar.Place();
        }

        // Where text runs from right to left the whole app is mirrored, and so is this.
        private void Slide(double to, bool animate)
        {
            bool shown = !IsWide && (to > -Wide || _swiping);
            bool slides = animate && Moves;
            _slide.Transitions = slides ? [new DoubleTransition { Property = TranslateTransform.XProperty, Duration = TimeSpan.FromMilliseconds(190), Easing = new CubicEaseOut() }] : null;
            _scrim.Transitions = slides ? [new DoubleTransition { Property = OpacityProperty, Duration = TimeSpan.FromMilliseconds(190) }] : null;
            if (shown) _over.IsVisible = _scrim.IsVisible = true;
            _slide.X = IsWide ? 0 : to;
            _scrim.Opacity = IsWide || Wide == 0 ? 0 : 1 + to / Wide;
            if (shown) return;
            // Out of sight it must also be out of the way of keys and screen readers.
            void Hide() { if (!_panelOpen && !_swiping || IsWide) _over.IsVisible = _scrim.IsVisible = false; }
            if (slides) DispatcherTimer.RunOnce(Hide, TimeSpan.FromMilliseconds(210)); else Hide();
        }

        // ---- The swipe ----

        private Point _swipeFrom;
        private ulong _swipeSince;
        private bool _swipeMayStart, _swiping;
        private double _swipeStartX;

        private void SwipePressed(object? sender, PointerPressedEventArgs e)
        {
            _swipeMayStart = e.Pointer.Type == PointerType.Touch && e.Pointer.IsPrimary && !IsWide && Store.IsOpen && _layers.Count == 0;
            (_swipeFrom, _swipeSince) = (e.GetPosition(this), e.Timestamp);
        }

        private void SwipeMoved(object? sender, PointerEventArgs e)
        {
            if (!_swipeMayStart && !_swiping) return;
            var moved = e.GetPosition(this) - _swipeFrom;
            if (!_swiping)
            {
                // Up and down is for the months and for scrolling.
                if (Math.Abs(moved.Y) > 14) { _swipeMayStart = false; return; }
                if (Math.Abs(moved.X) < 14 || Math.Abs(moved.X) < Math.Abs(moved.Y) * 1.5) return;
                if (moved.X > 0 == _panelOpen) { _swipeMayStart = false; return; }
                _swiping = true;
                _swipeStartX = moved.X;
                e.Pointer.Capture(this);
            }
            double x = (_panelOpen ? 0 : -Wide) + moved.X - _swipeStartX;
            Slide(Math.Clamp(x, -Wide, 0), animate: false);
            e.Handled = true;
        }

        private void SwipeReleased(object? sender, PointerReleasedEventArgs e)
        {
            _swipeMayStart = false;
            if (!_swiping) return;
            _swiping = false;
            e.Pointer.Capture(null);
            e.Handled = true;
            double moved = e.GetPosition(this).X - _swipeFrom.X, speed = moved / Math.Max(1, e.Timestamp - _swipeSince);
            // A flick is enough. A slow drag has to pass the middle.
            bool open = Math.Abs(speed) > 0.45 ? speed > 0 : _slide.X > -Wide / 2;
            if (open) OpenPanel(); else ClosePanel();
        }

        protected override void OnPointerCaptureLost(PointerCaptureLostEventArgs e)
        {
            base.OnPointerCaptureLost(e);
            if (!_swiping) return;
            _swiping = false;
            Settle();
        }

        // ---- Keys of a real keyboard ----

        // From the window, because nothing in the app may have the focus.
        private void KeyPressed(object? sender, KeyEventArgs e)
        {
            if (e.Handled) return;
            if (e.Key == Key.Escape) { e.Handled = Back(); return; }
            if (_layers.Count > 0 || !Store.IsOpen || e.KeyModifiers != KeyModifiers.None) return;
            switch (e.Key)
            {
                case Key.F9: if (_panelOpen) ClosePanel(); else OpenPanel(); break;
                case Key.N: Calendar.New(); break;
                case Key.T: Calendar.GoTo(Today); break;
                case Key.M: Calendar.Show(ViewKind.Month); break;
                case Key.W: Calendar.Show(ViewKind.Week); break;
                case Key.D: Calendar.Show(ViewKind.Day); break;
                case Key.A: Calendar.Show(ViewKind.Agenda); break;
                case Key.Y: Calendar.Show(ViewKind.Year); break;
                default: return;
            }
            e.Handled = true;
        }
    }
}
