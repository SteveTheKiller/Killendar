using System.Windows.Input;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Effects;
using Killendar.Features;
using Killendar.Services;
using Killendar.Views;

// MainWindow's side of the calendar surface: it satisfies ICalendarHost, wires the toolbar, and
// composes the feature objects. The behavior lives in Features/Calendar/.
namespace Killendar.Shell
{
    public partial class MainWindow : ICalendarHost
    {
        private EventStore _store = null!;
        private CalendarController _calendar = null!;
        private IcsTransfer _ics = null!;

        // ---- composition root ----

        /// <summary>Called from the constructor once the XAML tree exists. Builds the store and the
        /// features and hands each the seams it needs. Deliberately the only place in the app that
        /// knows how the pieces fit together.</summary>
        private void InitCalendar()
        {
            _store = new EventStore();

            _appointments = new AppointmentEditor(this, _store);
            _security     = new SecurityController(this, _store);
            _calendar     = new CalendarController(this, _store, _appointments);
            _ics          = new IcsTransfer(this, _store);

            // Holidays kept in the open Killendar change with it: forgotten first, so the one
            // repaint below reads them fresh.
            _store.Changed += Holidays.Refresh;
            _store.Changed += () => _calendar.Refresh();
            // The sidebar day list holds the rows it was built from, so it rebuilds too while showing.
            _store.Changed += () => { if (_agendaDay != null && AgendaScroll.Visibility == Visibility.Visible) BuildDayAgendaRows(); };
            // A color picker previewing a category repaints the calendar without writing, so it
            // cannot come through _store.Changed.
            Services.CategoryDefinitions.Previewed += () =>
            {
                _calendar.Refresh();
                RefreshCategoryChips();
            };
            // Tag colors are theme-aware on the single-hue themes (CategoryManager.Displayed),
            // and chips carry literal brushes, so a theme switch must drop the brush cache and
            // repaint - in that order, or the repaint would rebuild from the stale cache.
            Services.ThemeManager.ThemeChanged += () =>
            {
                Services.CategoryManager.OnThemeChanged();
                _calendar.Refresh();
                RefreshCategoryChips();
                // The sidebar's day list carries the same literal category brushes, so it must
                // rebuild too - _calendar.Refresh only repaints the views.
                if (_agendaDay != null) BuildDayAgendaRows();
            };

            _calendar.Initialize();         // builds the views, shows Month
            _security.RefreshLockState();   // so the title-bar lock is never blank before the open
            InitSync();                     // Syncing.cs
        }

        /// <summary>
        /// Opens the active Killendar and repaints. Deliberately NOT called from the constructor: an
        /// encrypted Killendar prompts for its password, and a modal dialog needs an Owner that has
        /// already been shown, or it throws "Cannot set Owner property to a Window that has not been
        /// shown previously". Canceling the prompt also calls Close(), and a reentrant Close()
        /// inside Show() throws as well - which is why MainWindow dispatches this at Background
        /// priority from Loaded rather than calling it inline.
        /// </summary>
        private void OpenCalendarData()
        {
            _security.Open(exitOnCancel: true);
            _calendar.Refresh();

            // Precedence: a message the security controller parked (the fresh-Killendar escape
            // hatch), then whatever state the store came up in.
            StatusText.Text = _security.TakePendingStatus()
                              ?? _calendar.OpenStatus()
                              ?? StatusText.Text;
        }

        internal string HandleCalendarCommand(string request)
        {
            if (_security.IsLocked) return "{\"error\":\"Open and unlock Killendar before using calendar commands.\"}";
            var response = CalendarCommands.Create(_store, request);
            if (_agendaDay != null && !CalendarCommands.IsAgenda(request)) BuildDayAgendaRows();
            return response;
        }

        // ---- ICalendarHost ----

        string ICalendarHost.PeriodLabel { set => PeriodLabel.Text = value; }

        void ICalendarHost.ShowView(object view)
        {
            ViewHost.Content = view;
            // Month view owns a stepped silhouette: its spillover days and weekday axis are
            // deliberately transparent. The generic pane frame boxed those hollow regions back
            // in, while Week/Day/Agenda still need the normal full-rectangle outline.
            ContentPaneOutline.Visibility = view is MonthView
                ? Visibility.Collapsed
                : Visibility.Visible;
        }

        void ICalendarHost.StepDensity(int direction) => DensityStepped(direction);   // Density.cs

        bool ICalendarHost.ConfirmImport(string heading, string detail)
        {
            var dlg = new Controls.ConfirmDialog(heading, detail, Loc("Str_Btn_Import"), Loc("Str_Btn_Cancel")) { Owner = this };
            dlg.ShowDialog();
            return dlg.Confirmed;
        }

        /// <summary>
        /// Half a second of plain waiting first: most imports end inside it and never flash a card.
        /// Past that, the themed notice card with a single Cancel button stands in for a progress
        /// dialog; it runs its own message loop, so the window keeps painting, and it closes itself
        /// when the work ends. Dismissing the card any other way while the work is still running
        /// also counts as Cancel, so the window is never left blocked behind a closed card.
        /// </summary>
        bool ICalendarHost.WaitOrCancel(string message, System.Threading.Tasks.Task work)
        {
            try { if (work.Wait(500)) return false; }
            catch (System.AggregateException) { return false; }

            var card = new Controls.ConfirmDialog(message, Loc("Str_Imp_ProgressHint"), Loc("Str_Btn_Cancel"), "") { Owner = this };
            work.ContinueWith(_ => card.Dispatcher.BeginInvoke(new System.Action(() =>
            {
                if (card.IsVisible) card.Close();
                else card.Loaded += (_, _) => card.Close();
            }), System.Windows.Threading.DispatcherPriority.Background), System.Threading.Tasks.TaskScheduler.Default);
            card.ShowDialog();
            return card.Confirmed || !work.IsCompleted;
        }

        /// <summary>The card's shadow, kept while a view that draws its own has the card go without.</summary>
        private DropShadowEffect? _cardShadow;

        /// <summary>
        /// The open view's tab stands on the calendar card (Controls/AppStyles.xaml ViewTab).
        /// </summary>
        void ICalendarHost.HighlightTab(string which)
        {
            foreach (var (btn, tag) in new[]
                     {
                         (TabMonth, "Month"), (TabWeek, "Week"), (TabDay, "Day"), (TabAgenda, "Agenda"), (TabYear, "Year")
                     })
            {
                // The ViewTab style draws the open tab on the card from this mark alone.
                btn.CommandParameter = tag == which ? "selected" : null;
                MarkViewTab(btn);
            }
            // The card's corner under the open tab goes square when the tab stands on it (TitleBarToolbar.cs).
            QueueCardCorners();

            // Month and the time grids own their actual calendar surfaces. This leaves Month's
            // weekday axis and Week's day labels directly on the window background instead of
            // trapping them in a second full-size card. Agenda still uses the ordinary card.
            bool ownsSurface = which is "Month" or "Week" or "Day";
            // The toolbar's row on the card then needs a surface of its own (TitleBarToolbar.cs ToolbarBand).
            _viewOwnsSurface = ownsSurface;
            UpdateToolbarBand();
            // Trash Polka: the card carries the pane ink only while it is the card. Month, Week and
            // Day paint their own body surface, which carries the ink instead (MonthView,
            // TimeGridView), so the card steps aside before it turns transparent.
            if (ownsSurface)
            {
                Controls.ThemeMotif.SetPart(ContentPane, Controls.MotifPart.None);
                ContentPane.Background = Brushes.Transparent;
                ContentPane.BorderThickness = new Thickness(0);
                ContentPaneGrain.Visibility = Visibility.Collapsed;
            }
            else
            {
                ContentPane.SetResourceReference(Border.BackgroundProperty, "ContentPaneBrush");
                Controls.ThemeMotif.SetBaseBrush(ContentPane, "ContentPaneBrush");
                Controls.ThemeMotif.SetPart(ContentPane, Controls.MotifPart.Window);
                // The theme's own base border, 0 on every theme: ContentPaneOutline draws the card's 1px edge, and
                // a 1px border here drew a second one beside it.
                ContentPane.SetResourceReference(Border.BorderThicknessProperty, "ContentPaneBaseBorderThickness");
                ContentPaneGrain.SetResourceReference(VisibilityProperty, "FilmGrainVisibility");   // the switch still hides it
            }

            // Taken off, not faded out: at no opacity it still has WPF measure and draw the whole calendar
            // through it, which made every move of a drag several times slower.
            _cardShadow ??= ContentPane.Effect as DropShadowEffect;
            if (!ownsSurface && _cardShadow != null)
                _cardShadow.Opacity = TryFindResource("PaneShadowOpacity") is double opacity ? opacity : 0.6;
            ContentPane.Effect = ownsSurface ? null : _cardShadow;

            var bevelVisibility = ownsSurface ? Visibility.Collapsed : Visibility.Visible;
            ContentPaneBevel1.Visibility = bevelVisibility;
            ContentPaneBevel2.Visibility = bevelVisibility;
            ContentPaneBevel3.Visibility = bevelVisibility;
            ContentPaneBevel4.Visibility = bevelVisibility;
            RefreshDensityTooltip();
        }

        /// <summary>The window turns around when its language's reading direction does, and the arrows follow.</summary>
        protected override void OnPropertyChanged(DependencyPropertyChangedEventArgs e)
        {
            base.OnPropertyChanged(e);
            if (e.Property != FlowDirectionProperty || !IsInitialized) return;
            ((ICalendarHost)this).ShowFineMonthNavigation(PrevWeekBtn.Visibility == Visibility.Visible);
            SidebarToggleBtn.Content = _sidebarOpen ? ChevronClose : ChevronOpen;
            // A typed time carries no direction mark, so the boxes themselves read the way the clock is written.
            bool clockReadsRightToLeft = System.Globalization.CultureInfo.CurrentCulture.TextInfo.IsRightToLeft;
            foreach (var box in new[] { FieldStartTime, FieldEndTime })
            {
                box.FlowDirection = TimeBoxDirection(FlowDirection, clockReadsRightToLeft);
                box.TextAlignment = box.FlowDirection == FlowDirection ? TextAlignment.Left : TextAlignment.Right;
            }
        }

        /// <summary>An English "8:00 AM" in a right-to-left window reads left to right, or it shows as "AM 8:00".</summary>
        internal static FlowDirection TimeBoxDirection(FlowDirection window, bool clockReadsRightToLeft) =>
            clockReadsRightToLeft ? window : FlowDirection.LeftToRight;

        void ICalendarHost.ShowFineMonthNavigation(bool visible)
        {
            var state = visible ? Visibility.Visible : Visibility.Collapsed;
            PrevWeekBtn.Visibility = state;
            NextWeekBtn.Visibility = state;
            // The quotation marks turn with the window by themselves; the icon font's chevrons do not.
            PrevBtn.Content = visible ? "«" : SideChevrons.Back(FlowDirection);
            NextBtn.Content = visible ? "»" : SideChevrons.Forward(FlowDirection);
            PrevBtn.FontFamily = visible ? SystemFonts.MessageFontFamily : new FontFamily("Segoe MDL2 Assets");
            NextBtn.FontFamily = visible ? SystemFonts.MessageFontFamily : new FontFamily("Segoe MDL2 Assets");
            PrevBtn.FontSize = NextBtn.FontSize = visible ? 18 : 10;
            RefreshNavigationTooltips();
        }

        // ---- toolbar ----

        private void ViewTab_Click(object sender, RoutedEventArgs e)
        {
            if (sender is Button b && b.Tag is string tag) _calendar.SelectView(tag);
        }

        /// <summary>The Month mode card: Calendar month and Rolling weeks as checked tiles. R switches
        /// to whichever mode is not active, so that is the tile that shows it.</summary>
        private void BuildMonthModeMenu()
        {
            var menu = Controls.KillendarCards.Prepare(MonthModeMenu);
            menu.Items.Add(Controls.KillendarCards.Header(menu, Loc("Str_KS_Month")));
            bool rolling = _calendar.MonthRollingMode;
            menu.Items.Add(Controls.KillendarCards.Grid(menu, new[]
            {
                new KillerFamily.Controls.CardTile("\uE787", Loc("Str_MonthMode_Calendar"), rolling ? "R" : null,
                    () => _calendar.SetMonthRollingMode(false)) { Checked = !rolling },
                new KillerFamily.Controls.CardTile("\uE8FD", Loc("Str_MonthMode_Rolling"), rolling ? null : "R",
                    () => _calendar.SetMonthRollingMode(true)) { Checked = rolling },
            }));
            Controls.KillendarCards.Keys(menu, (Key.R, ModifierKeys.None,
                () => _calendar.SetMonthRollingMode(!rolling)));
        }

        private void MonthModeBtn_Click(object sender, RoutedEventArgs e)
        {
            BuildMonthModeMenu();
            Controls.FlyoutPlacement.AttachBelowRight(MonthModeMenu, MonthModeBtn);
            MonthModeMenu.IsOpen = true;
        }

        /// <summary>Right-clicking the Month button opens the same menu in the same place, under
        /// the arrow, instead of at the pointer where it could run off the window.</summary>
        private void TabMonth_ContextMenuOpening(object sender, ContextMenuEventArgs e)
        {
            e.Handled = true;
            MonthModeBtn_Click(MonthModeBtn, new RoutedEventArgs());
        }

        /// <summary>The R key: show Month view and flip it between calendar month and rolling weeks.</summary>
        private void ToggleMonthMode()
        {
            _calendar.SelectView("Month");
            _calendar.SetMonthRollingMode(!_calendar.MonthRollingMode);
        }

        private void PrevBtn_Click(object sender, RoutedEventArgs e) => _calendar.Move(-1);

        private void PrevWeekBtn_Click(object sender, RoutedEventArgs e) => _calendar.MoveOneWeek(-1);

        private void NextBtn_Click(object sender, RoutedEventArgs e) => _calendar.Move(1);

        private void NextWeekBtn_Click(object sender, RoutedEventArgs e) => _calendar.MoveOneWeek(1);

        private void TodayBtn_Click(object sender, RoutedEventArgs e) => _calendar.GoToday();

        private void NewEventBtn_Click(object sender, RoutedEventArgs e) => _calendar.NewAtAnchor();

        private void ImportBtn_Click(object sender, RoutedEventArgs e) => _ics.Import();

        private void ExportBtn_Click(object sender, RoutedEventArgs e) => _ics.Export();
    }
}
