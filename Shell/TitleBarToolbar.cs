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
            // On the bar the tabs move with the window's width, so the card's corners follow them.
            SizeChanged += (_, _) => QueueCardCorners();
            PlaceToolbar();
            SetViewTabHoverLine();
            UpdateCardCorners();
            Services.ThemeManager.ThemeChanged += OnThemePlaceToolbar;
            Closed += (_, _) => Services.ThemeManager.ThemeChanged -= OnThemePlaceToolbar;
        }

        private void OnThemePlaceToolbar()
        {
            SetViewTabHoverLine();
            PlaceToolbar();
            QueueCardCorners();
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
            // Under the title bar, the tab row rises by the tabs' own 3px top margin (TabMargin), so the open tab
            // starts right under the bar with no empty band between them. 98SE's row sits under the toolbar's row.
            var pane = TryFindResource("ContentPaneMargin") is Thickness m ? m : new Thickness(0);
            ViewTabRow.Margin = new Thickness(pane.Left, title ? -3 : 0, pane.Right, pane.Bottom);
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
            // In their own row they start at the card's left edge, as KillerScan's do, so an open Month tab
            // runs straight down into the card's side.
            ViewTabBand.HorizontalAlignment = onBar ? HorizontalAlignment.Stretch : HorizontalAlignment.Left;
            ViewTabBand.Margin = new Thickness(0, 0, 0, -2);
            FitViewTabs();
            QueueTitleBarSize();
        }

        private bool _cardCornersQueued;

        private void QueueCardCorners()
        {
            if (_cardCornersQueued) return;
            _cardCornersQueued = true;
            Dispatcher.BeginInvoke(new Action(() => { _cardCornersQueued = false; UpdateCardCorners(); }), DispatcherPriority.Loaded);
        }

        /// <summary>
        /// The calendar card's top corners. A corner the open tab stands on is square, so the tab's side runs
        /// straight down into the card's; every other top corner takes the pane's radius. Month, Week, Day and
        /// the card itself all read CalendarCardCornerRadius. A tab on the card's edge also drops its foot's
        /// outward curve on that side, which would otherwise hang past the card.
        /// </summary>
        private void UpdateCardCorners()
        {
            double r = TryFindResource("PanelCornerRadius") is CornerRadius pane ? pane.TopLeft : 0;
            bool left = false, right = false;
            Button? open = null;
            foreach (var child in ViewTabs.Children)
                if (child is Button b && Equals(b.CommandParameter, "selected")) open = b;
            if (open != null && open.IsLoaded && ContentPane.IsLoaded && ContentPane.ActualWidth > 0)
            {
                var root = (UIElement)Content;
                double cardLeft = ContentPane.TranslatePoint(new Point(0, 0), root).X;
                double cardRight = ContentPane.TranslatePoint(new Point(ContentPane.ActualWidth, 0), root).X;
                double tabLeft = open.TranslatePoint(new Point(0, 0), root).X;
                double tabRight = open.TranslatePoint(new Point(open.ActualWidth, 0), root).X;
                if (FlowDirection == FlowDirection.RightToLeft) (tabLeft, tabRight, cardLeft, cardRight) = (tabRight, tabLeft, cardRight, cardLeft);
                left = Math.Abs(tabLeft - cardLeft) < 1;
                right = Math.Abs(tabRight - cardRight) < 1;
            }
            var corners = new CornerRadius(left ? 0 : r, right ? 0 : r, r, r);
            if (!(Resources["CalendarCardCornerRadius"] is CornerRadius now && now == corners))
                Resources["CalendarCardCornerRadius"] = corners;
            // The first tab's left foot and the last tab's right foot stay straight while they sit on the card's edges.
            bool rowStart = !_tabsOnBar, rowEnd = !_tabsOnBar && StripReachesCardEnd();
            for (int i = 0; i < ViewTabs.Children.Count; i++)
            {
                if (ViewTabs.Children[i] is not Button tab || tab.Template?.FindName("tabBd", tab) is not Controls.TabSurfaceBorder face) continue;
                face.FlareLeft = !(rowStart && i == 0);
                face.FlareRight = !(rowEnd && i == ViewTabs.Children.Count - 1);
            }
        }

        /// <summary>True when the row's tabs run the card's whole width, so the last one ends on its right edge.</summary>
        private bool StripReachesCardEnd() =>
            ViewTabRow.ActualWidth > 0 && ViewTabBand.ActualWidth >= ViewTabRow.ActualWidth - 0.5;

        /// <summary>Widest a view tab grows in its own row, KillerScan's ViewTabMaxWidth.</summary>
        private const double ViewTabMaxWidth = 200;

        /// <summary>
        /// In their own row the tabs take equal shares of the card's width, as KillerScan's do, up to
        /// ViewTabMaxWidth each, with the icon at the left and the name centered. On the bar they keep
        /// to their names, so the title bar keeps its room to drag by. The Month tab's mode arrow sits
        /// inside it at the right, in the space the centered name leaves on that side.
        /// </summary>
        private void FitViewTabs()
        {
            double share = 0;
            if (!_tabsOnBar && ViewTabRow.ActualWidth > 0 && ViewTabs.Children.Count > 0)
            {
                // The share is whole pixels, and the last tab takes the remainder, so the strip ends on the card's edge.
                share = Math.Max(0, Math.Min(ViewTabMaxWidth, Math.Floor(ViewTabRow.ActualWidth / ViewTabs.Children.Count)));
            }
            int count = ViewTabs.Children.Count;
            for (int i = 0; i < count; i++)
            {
                if (ViewTabs.Children[i] is not Button tab) continue;
                double width = share;
                if (share > 0 && i == count - 1 && share < ViewTabMaxWidth) width = ViewTabRow.ActualWidth - share * (count - 1);
                // MinWidth, so a tab never drops below its own name in a very narrow window.
                tab.MinWidth = width;
                // On the bar the name keeps to the icon's right, with room for the Month arrow after it.
                bool arrow = ReferenceEquals(tab, TabMonth);
                if (tab.Content is Grid row && row.Children.Count > 1 && row.Children[1] is FrameworkElement label)
                    label.Margin = new Thickness(ViewTabLabelInset, 0, share > 0 || arrow ? ViewTabLabelInset : 0, 0);
            }
            QueueCardCorners();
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
                // No band of its own over or under the toolbar: the buttons carry their own padding, so the bar
                // ends where they do, as KillerPDF's ends where its drip meets the toolbar.
                h = Math.Max(bar, Math.Ceiling(content * scale - 0.01));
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
