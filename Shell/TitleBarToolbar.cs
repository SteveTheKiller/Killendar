using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;

// ============================================================
// The toolbar in the title bar, KillerScan's layout (Shell/TitleBarTabs.cs there). On every theme but
// 98SE, ToolbarGrid moves out of its row over the calendar and into the title bar after the wordmark,
// and the view tabs ride at its right end with their feet tucked into the calendar card's top edge, so
// the open view's tab runs into its card. The card then starts right under the title bar.
// When the bar has no room for the tabs and TitleTabGrab of empty caption to drag the window by, they
// move to their own row over the card instead (ToolbarOverflow.cs sheds them first), and come back
// once the window is wide enough again.
// A navy Win98 caption carries no toolbar, so on 98SE the toolbar keeps its row under the caption, with
// the tabs at its right end standing on the card, or in their own row when that row is full.
// The bar grows to fit the toolbar: its buttons are 32, 42 or 52px tall by display mode (ToolbarStyle.cs),
// and the date is 26px type.
// ============================================================
namespace Killendar.Shell
{
    public partial class MainWindow
    {
        /// <summary>Empty title bar left to drag the window by while the tabs ride in it, as KillerScan keeps.</summary>
        private const double TitleTabGrab = 120;

        private bool _toolbarInTitle;
        private bool _tabsOnBar = true;
        private double _titleBarHeight;
        private bool _titleBarSizeQueued;

        /// <summary>Called once from the ctor, before InitToolbarOverflow.</summary>
        private void InitTitleBarToolbar()
        {
            // The toolbar's buttons and tabs are clickable inside the caption; the date and the empty
            // stretches stay the window's to drag. The property is inherited, so the groups carry it.
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(ToolbarLeft, true);
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(ToolbarRight, true);
            ToolbarLeft.SizeChanged += (_, e) => { if (e.HeightChanged) QueueTitleBarSize(); };
            PeriodLabel.SizeChanged += (_, e) => { if (e.HeightChanged) QueueTitleBarSize(); };
            ViewTabBand.SizeChanged += (_, e) => { if (e.HeightChanged) QueueTitleBarSize(); };
            ViewTabRow.SizeChanged += (_, e) => { if (e.WidthChanged) FitViewTabs(); };
            PlaceToolbar();
            SetViewTabHoverLine();
            Services.ThemeManager.ThemeChanged += OnThemePlaceToolbar;
            Closed += (_, _) => Services.ThemeManager.ThemeChanged -= OnThemePlaceToolbar;
        }

        private void OnThemePlaceToolbar()
        {
            SetViewTabHoverLine();
            PlaceToolbar();
            // A theme sets every width again, so the bar measures its items afresh.
            InvalidateToolbarOverflow();
        }

        /// <summary>The toolbar in the title bar, or on 98SE in its own row under the caption.</summary>
        private void PlaceToolbar()
        {
            bool title = Services.ThemeManager.Current != Services.Theme.SE98;
            Panel target = title ? TitleToolbarHost : CalendarArea;
            if (!ReferenceEquals(ToolbarGrid.Parent, target))
            {
                (ToolbarGrid.Parent as Panel)?.Children.Remove(ToolbarGrid);
                target.Children.Add(ToolbarGrid);
            }
            _toolbarInTitle = title;
            Grid.SetRow(ToolbarGrid, 0);
            // In the bar: 10 after the wordmark, 6 before the file actions, and the bar's full height, so
            // its foot is the card's top edge. In the row: the 2 and 6 the row always had, and its right
            // end 10 inside the card's 4px inset.
            ToolbarGrid.Margin = title ? new Thickness(10, 0, 6, 0) : new Thickness(10, 2, 14, 6);
            ToolbarGrid.MinHeight = title ? 0 : 34;
            ToolbarRight.Margin = new Thickness(0, 0, 0, -ToolbarGrid.Margin.Bottom);
            SizeTitleBar();
        }

        /// <summary>The tabs and the Month mode arrow on the bar's right end, or in their own row over the card.</summary>
        private void PlaceViewTabs(bool onBar)
        {
            _tabsOnBar = onBar;
            Panel target = onBar ? ToolbarRight : ViewTabRow;
            if (!ReferenceEquals(ViewTabBand.Parent, target))
            {
                (ViewTabBand.Parent as Panel)?.Children.Remove(ViewTabBand);
                target.Children.Add(ViewTabBand);
            }
            // In their own row they end where they end on the row's bar: 10 inside the card's right edge.
            ViewTabBand.HorizontalAlignment = onBar ? HorizontalAlignment.Stretch : HorizontalAlignment.Right;
            ViewTabBand.Margin = new Thickness(0, 0, onBar ? 0 : 10, -2);
            FitViewTabs();
            QueueTitleBarSize();
        }

        /// <summary>Widest a view tab grows in its own row, KillerScan's ViewTabMaxWidth.</summary>
        private const double ViewTabMaxWidth = 200;

        /// <summary>
        /// In their own row the tabs take equal shares of the card's width, as KillerScan's do, up to
        /// ViewTabMaxWidth each, with the icon at the left and the name centered. On the bar they keep
        /// to their names, so the title bar keeps its room to drag by. The Month mode arrow's 20px
        /// is always set aside, so the widths never change between views.
        /// </summary>
        private void FitViewTabs()
        {
            double share = 0;
            if (!_tabsOnBar && ViewTabRow.ActualWidth > 0 && ViewTabs.Children.Count > 0)
            {
                double room = ViewTabRow.ActualWidth - 2 * 10 - (MonthModeBtn.Width + MonthModeBtn.Margin.Right);
                share = Math.Max(0, Math.Min(ViewTabMaxWidth, Math.Floor(room / ViewTabs.Children.Count)));
            }
            foreach (var child in ViewTabs.Children)
            {
                if (child is not Button tab) continue;
                // MinWidth, so a tab never drops below its own name in a very narrow window.
                tab.MinWidth = share;
                if (tab.Content is Grid row && row.Children.Count > 1 && row.Children[1] is FrameworkElement label)
                    label.Margin = new Thickness(ViewTabLabelInset, 0, share > 0 ? ViewTabLabelInset : 0, 0);
            }
        }

        /// <summary>
        /// The hover line on a view tab that isn't open: the open tab's accent line, faded and drained of its
        /// color, so a hover reads as the same mark the click will give without looking like a second open tab.
        /// </summary>
        private void SetViewTabHoverLine()
        {
            var accent = (TryFindResource("TabActiveRingBrush") as System.Windows.Media.SolidColorBrush)?.Color
                         ?? (TryFindResource("PrimaryBrush") as System.Windows.Media.SolidColorBrush)?.Color
                         ?? System.Windows.Media.Colors.Gray;
            // HSL lightness, the accent with its saturation taken to zero. Luminance would turn a strong red
            // into near black, which vanishes on the dark themes.
            byte gray = (byte)Math.Round((Math.Max(accent.R, Math.Max(accent.G, accent.B)) + Math.Min(accent.R, Math.Min(accent.G, accent.B))) / 2.0);
            var brush = new System.Windows.Media.SolidColorBrush(System.Windows.Media.Color.FromArgb(accent.A, gray, gray, gray)) { Opacity = 0.75 };
            brush.Freeze();
            Resources["ViewTabHoverLineBrush"] = brush;
        }

        private void QueueTitleBarSize()
        {
            if (_titleBarSizeQueued) return;
            _titleBarSizeQueued = true;
            Dispatcher.BeginInvoke(new Action(() => { _titleBarSizeQueued = false; SizeTitleBar(); }), DispatcherPriority.Loaded);
        }

        /// <summary>
        /// The bar's height: the theme's, or with the toolbar in it, the toolbar's tallest part with two pixels
        /// over and under it. The row and WindowChrome's drag band move together, or the strip you can drag stops
        /// matching the bar you can see.
        /// </summary>
        private void SizeTitleBar()
        {
            double h = 0;
            if (_toolbarInTitle)
            {
                double bar = TryFindResource("TitleBarHeight") is double b && b > 0 ? b : 29;
                double content = Math.Max(ToolbarLeft.ActualHeight, PeriodLabel.ActualHeight);
                // The band hangs 2px into the card, so its top needs only its height less those.
                if (_tabsOnBar) content = Math.Max(content, ViewTabBand.ActualHeight - 2);
                // The toolbar's host carries the app size (AppScale.Extras.cs), and its parts report unscaled sizes.
                double scale = _appScale > 0 ? _appScale : 1;
                h = Math.Max(bar, Math.Ceiling(content * scale - 0.01) + 4);
            }
            if (h == _titleBarHeight) return;
            _titleBarHeight = h;
            var row = RootGrid.RowDefinitions[0];
            if (h > 0) row.Height = new GridLength(h);
            else row.SetResourceReference(RowDefinition.HeightProperty, "TitleBarGridLength");
            SyncCaptionHeight();
            // Trash Polka pins its ink to the window: a taller bar moves the surfaces under it, so they repaint.
            if (IsLoaded) Dispatcher.BeginInvoke(new Action(Controls.ThemeMotif.Retune), DispatcherPriority.Loaded);
        }
    }
}
