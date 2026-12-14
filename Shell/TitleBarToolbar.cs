using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

// ============================================================
// The view tabs in the title bar, as KillerScan's title bar tabs (Shell/TitleBarTabs.cs there). On every
// theme but 98SE the five tabs ride in the title bar, right-aligned before the file actions and window
// buttons, with their feet tucked into the calendar card's top edge, and the toolbar (New, the file
// buttons, the date, and the arrows at its right end) sits in the card's own top row under them, so the open view's tab
// runs down through the toolbar and on into its view. Month, Week and Day paint their own surface and the
// card turns clear for them (CalendarHost.cs), so the toolbar's row then wears ToolbarBand, the same
// surface, ink, grain and shadow.
// When the bar has no room for the tabs and TitleTabGrab of empty caption to drag the window by, they move
// to their own row over the card instead (ToolbarOverflow.cs), and come back once the window is wide
// enough again.
// A navy Win98 caption carries no tabs, so on 98SE the toolbar keeps its row under the caption, with the
// tabs at its right end standing on the card, or in their own row when that row is full.
// A tab is 27px tall in the 29px bar at 100%, 2px clear of its top, as KillerScan's is, and as tall in its
// own row; both grow with the app size.
// ============================================================
namespace Killendar.Shell
{
    public partial class MainWindow
    {
        /// <summary>Empty title bar left to drag the window by while the tabs ride in it, as KillerScan keeps.</summary>
        private const double TitleTabGrab = 120;

        /// <summary>Title bar left clear over a tab, as KillerScan's TitleTabClear.</summary>
        private const double TitleTabClear = 2;

        /// <summary>True on every theme but 98SE: the tabs ride the title bar and the toolbar tops the card.</summary>
        private bool _toolbarInTitle;
        private bool _tabsOnBar = true;
        private double _titleBarHeight;
        private bool _titleBarSizeQueued;
        /// <summary>Month, Week and Day paint their own surface, so the toolbar's row needs ToolbarBand.</summary>
        private bool _viewOwnsSurface;

        /// <summary>Called once from the ctor, before InitToolbarOverflow.</summary>
        private void InitTitleBarToolbar()
        {
            // The tabs are clickable inside the caption; the empty stretch beside them stays the window's to drag.
            // The property is inherited, so every tab carries it.
            System.Windows.Shell.WindowChrome.SetIsHitTestVisibleInChrome(ViewTabBand, true);
            // The date's color: HeadingAccent gives it the wordmark accent, and AppTheme.cs's PeriodLabelBrush
            // swaps that for white on Trash Polka, where red ink runs under the toolbar. The bevel follows it.
            PeriodLabel.SetResourceReference(TextBlock.ForegroundProperty, "PeriodLabelBrush");
            ViewTabRow.SizeChanged += (_, e) => { if (e.WidthChanged) FitViewTabs(); };
            // The room the tabs have in the bar decides whether they stay there (ToolbarOverflow.cs).
            TitleToolbarHost.SizeChanged += (_, _) => QueueToolbarOverflowUpdate();
            ToolbarBand.SizeChanged += (_, _) => ClipToolbarBand();
            ViewHost.SizeChanged += (_, _) => ClipToolbarBand();
            // On the bar the tabs move with the window's width, so the card's corners follow them.
            SizeChanged += (_, _) => QueueCardCorners();
            PlaceToolbar();
            UpdateCardCorners();
            Services.ThemeManager.ThemeChanged += OnThemePlaceToolbar;
            Closed += (_, _) => Services.ThemeManager.ThemeChanged -= OnThemePlaceToolbar;
        }

        private void OnThemePlaceToolbar()
        {
            PlaceToolbar();
            QueueCardCorners();
            // A theme sets every width again, so the bar measures its items afresh.
            InvalidateToolbarOverflow();
        }

        /// <summary>The toolbar in the card's top row, or on 98SE in its own row under the caption.</summary>
        private void PlaceToolbar()
        {
            bool inCard = Services.ThemeManager.Current != Services.Theme.SE98;
            Panel target = inCard ? CardGrid : CalendarArea;
            if (!ReferenceEquals(ToolbarGrid.Parent, target))
            {
                (ToolbarGrid.Parent as Panel)?.Children.Remove(ToolbarGrid);
                target.Children.Add(ToolbarGrid);
            }
            _toolbarInTitle = inCard;
            Grid.SetRow(ToolbarGrid, 0);
            InsetToolbarRows();
            ToolbarGrid.MinHeight = 34;
            // In 98SE's row the overflow button and the tabs measure from the card's top edge; on the card the
            // overflow button sits level with the other buttons.
            ToolbarRight.VerticalAlignment = inCard ? VerticalAlignment.Center : VerticalAlignment.Bottom;
            ToolbarRight.Margin = new Thickness(0, 0, 0, inCard ? 0 : -ToolbarGrid.Margin.Bottom);
            ViewOverflowBtn.VerticalAlignment = ToolbarRight.VerticalAlignment;
            // With the tabs in the title bar, the arrows and Today take the toolbar's right end. They go after the
            // overflow button, so Next stays put under the pointer when a longer date sheds a button. 98SE's right
            // end holds the tabs, so there they stay before the date.
            Panel navHost = inCard ? ToolbarRight : ToolbarLeft;
            if (!ReferenceEquals(NavGroup.Parent, navHost))
            {
                (NavGroup.Parent as Panel)?.Children.Remove(NavGroup);
                navHost.Children.Add(NavGroup);
            }
            PlaceViewTabs(_tabsOnBar);
            UpdateToolbarBand();
            SizeTitleBar();
        }

        /// <summary>The side insets of the toolbar and the tab row. The wider one is on the window's side, so a
        /// panel docked on the right (SidebarDock.cs) trades them, as it does the card's own.</summary>
        private void InsetToolbarRows()
        {
            // On the card: 8 in from its sides, 4 over and under the buttons. In 98SE's row: the 2 and 6 the row
            // always had, and its window end 10 inside the card's 4px inset.
            ToolbarGrid.Margin = _toolbarInTitle ? new Thickness(8, 4, 8, 4)
                : _sidebarRight ? new Thickness(14, 2, 10, 6) : new Thickness(10, 2, 14, 6);
            // Under the title bar, the tab row rises by one pixel, so the open tab's face starts TitleTabClear under
            // the bar, as it does in the bar. 98SE's row sits under the toolbar's row.
            var pane = TryFindResource("ContentPaneMargin") is Thickness m ? m : new Thickness(0);
            ViewTabRow.Margin = new Thickness(_sidebarRight ? pane.Right : pane.Left, _toolbarInTitle ? -1 : 0,
                _sidebarRight ? pane.Left : pane.Right, pane.Bottom);
        }

        /// <summary>The tabs and the Month mode arrow on the bar, or in their own row over the card.</summary>
        private void PlaceViewTabs(bool onBar)
        {
            _tabsOnBar = onBar;
            Panel target = !onBar ? ViewTabRow : _toolbarInTitle ? TitleToolbarHost : ToolbarRight;
            if (!ReferenceEquals(ViewTabBand.Parent, target))
            {
                (ViewTabBand.Parent as Panel)?.Children.Remove(ViewTabBand);
                target.Children.Add(ViewTabBand);
                // Trash Polka pins its ink to the window, and a surface repaints only when its size changes. The tab row
                // coming or going moves the toolbar's band without resizing it, which left its ink off the view's below.
                if (IsLoaded) Dispatcher.BeginInvoke(new Action(Controls.ThemeMotif.Retune), DispatcherPriority.Loaded);
            }
            // In the title bar they sit at its right end, before the file actions. In their own row they start at the
            // card's left edge, as KillerScan's do, so an open Month tab runs straight down into the card's side.
            ViewTabBand.HorizontalAlignment = !onBar ? HorizontalAlignment.Left
                : _toolbarInTitle ? HorizontalAlignment.Right : HorizontalAlignment.Stretch;
            ViewTabBand.VerticalAlignment = VerticalAlignment.Bottom;
            ViewTabBand.Margin = new Thickness(0, 0, 0, -2);
            FitViewTabs();
            QueueTitleBarSize();
        }

        /// <summary>
        /// ToolbarBand shows while the open view paints its own surface and the toolbar is on the card. Called from
        /// CalendarHost.HighlightTab and PlaceToolbar.
        /// </summary>
        private void UpdateToolbarBand()
        {
            ToolbarBand.Visibility = _viewOwnsSurface && _toolbarInTitle ? Visibility.Visible : Visibility.Collapsed;
            ClipToolbarBand();
        }

        /// <summary>
        /// The band and the view each cast the card's shadow, but neither may cast it on the other: the band's would
        /// lie across the view's top and the view's across the band's foot. So the band's shadow stops at its foot and
        /// the view's at its top, except beside them, where the two halos meet down the card's sides.
        /// </summary>
        private void ClipToolbarBand()
        {
            if (ToolbarBand.Visibility != Visibility.Visible || ToolbarBand.ActualWidth <= 0)
            {
                ToolbarBand.Clip = null;
                ViewHost.Clip = null;
                return;
            }
            const double reach = 40;
            double w = ToolbarBand.ActualWidth, h = ToolbarBand.ActualHeight;
            ToolbarBand.Clip = SideClip(new Rect(-reach, -reach, w + reach * 2, h + reach), w, h, reach);
            double vw = ViewHost.ActualWidth, vh = ViewHost.ActualHeight;
            ViewHost.Clip = SideClip(new Rect(-reach, 0, vw + reach * 2, vh + reach), vw, -reach, reach);
        }

        /// <summary>The main clip rectangle plus the two side strips from y, reach tall, outside a width w.</summary>
        private static Geometry SideClip(Rect main, double w, double y, double reach)
        {
            var group = new GeometryGroup { FillRule = FillRule.Nonzero };
            group.Children.Add(new RectangleGeometry(main));
            group.Children.Add(new RectangleGeometry(new Rect(-reach, y, reach, reach)));
            group.Children.Add(new RectangleGeometry(new Rect(w, y, reach, reach)));
            group.Freeze();
            return group;
        }

        private bool _cardCornersQueued;

        private void QueueCardCorners()
        {
            if (_cardCornersQueued) return;
            _cardCornersQueued = true;
            Dispatcher.BeginInvoke(new Action(() => { _cardCornersQueued = false; UpdateCardCorners(); }), DispatcherPriority.Loaded);
        }

        /// <summary>
        /// The calendar card's corners. A top corner the open tab stands on is square, so the tab's side runs straight
        /// down into the card's; every other corner takes the pane's radius. The card reads CalendarCardCornerRadius.
        /// With the toolbar on the card, the toolbar's band takes the card's top corners (CalendarBandCornerRadius) and
        /// Month, Week and Day, which start under it, take only the bottom ones (CalendarBodyCornerRadius); on 98SE
        /// they take the card's. A tab on the card's edge also drops its foot's outward curve on that side, which
        /// would otherwise hang past the card.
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
                // Right to left needs no swap: these points and CornerRadius.TopLeft are both in the mirrored
                // layout's own terms, so the leading corner is TopLeft either way.
                left = Math.Abs(tabLeft - cardLeft) < 1;
                right = Math.Abs(tabRight - cardRight) < 1;
            }
            var corners = new CornerRadius(left ? 0 : r, right ? 0 : r, r, r);
            SetCorners("CalendarCardCornerRadius", corners);
            SetCorners("CalendarBandCornerRadius", new CornerRadius(corners.TopLeft, corners.TopRight, 0, 0));
            SetCorners("CalendarBodyCornerRadius", _toolbarInTitle ? new CornerRadius(0, 0, r, r) : corners);
            // The first tab's left foot and the last tab's right foot stay straight while they sit on the card's edges.
            bool rowStart = !_tabsOnBar, rowEnd = !_tabsOnBar && StripReachesCardEnd();
            for (int i = 0; i < ViewTabs.Children.Count; i++)
            {
                if (ViewTabs.Children[i] is not Button tab || tab.Template?.FindName("tabBd", tab) is not Controls.TabSurfaceBorder face) continue;
                face.FlareLeft = !(rowStart && i == 0);
                face.FlareRight = !(rowEnd && i == ViewTabs.Children.Count - 1);
            }
        }

        private void SetCorners(string key, CornerRadius corners)
        {
            if (!(Resources[key] is CornerRadius now && now == corners)) Resources[key] = corners;
        }

        /// <summary>True when the row's tabs run the card's whole width, so the last one ends on its right edge.</summary>
        private bool StripReachesCardEnd() =>
            ViewTabRow.ActualWidth > 0 && ViewTabBand.ActualWidth >= ViewTabRow.ActualWidth - 0.5;

        /// <summary>Widest a view tab grows in its own row, KillerScan's ViewTabMaxWidth.</summary>
        private const double ViewTabMaxWidth = 200;

        /// <summary>A tab's own edges and padding differ by up to this much open and closed, so the names need it spare:
        /// stepping through the views never turns them on and off.</summary>
        private const double ViewTabNameSlack = 4;

        /// <summary>True when the widest tab, name and all, fits in an equal share of the row. Wider than its share, a tab
        /// pushes the strip past the card's edge and the last one is cut off.</summary>
        private bool ViewTabNamesFit(double share)
        {
            foreach (var child in ViewTabs.Children)
            {
                if (child is not Button tab) continue;
                tab.MinWidth = 0;
                // A name just shown again only marks itself and its row as changed, and the tab would answer with the
                // width it had as an icon alone.
                if (tab.Content is Grid row && row.Children.Count > 1)
                    for (DependencyObject? d = row.Children[1]; d != null && !ReferenceEquals(d, tab); d = VisualTreeHelper.GetParent(d))
                        (d as UIElement)?.InvalidateMeasure();
                tab.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                if (tab.DesiredSize.Width + ViewTabNameSlack > share) return false;
            }
            return true;
        }

        /// <summary>The tab's name beside its icon at the left, or the icon alone in the middle.</summary>
        private void ShowViewTabName(Button tab, bool show, bool evenMargins)
        {
            if (tab.Content is not Grid row || row.Children.Count < 2 || row.Children[0] is not FrameworkElement icon
                || row.Children[1] is not FrameworkElement label) return;
            icon.HorizontalAlignment = show ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            label.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            // On the bar the name keeps to the icon's right, with room for the Month arrow after it.
            bool arrow = ReferenceEquals(tab, TabMonth);
            label.Margin = new Thickness(ViewTabLabelInset, 0, evenMargins || arrow ? ViewTabLabelInset : 0, 0);
        }

        /// <summary>
        /// In their own row the tabs take equal shares of the card's width, as KillerScan's do, up to
        /// ViewTabMaxWidth each, with the icon at the left and the name centered. When the shares are too
        /// narrow for the names, every tab shows its icon alone. On the bar they keep
        /// to their names, so the title bar keeps its room to drag by. The Month tab's mode arrow sits
        /// inside it at the right, in the space the centered name leaves on that side. Outside 98SE every
        /// tab is the title bar's height less TitleTabClear, on the bar and in the row alike.
        /// </summary>
        private void FitViewTabs()
        {
            double share = 0;
            if (!_tabsOnBar && ViewTabRow.ActualWidth > 0 && ViewTabs.Children.Count > 0)
            {
                // The share is whole pixels, and the last tab takes the remainder, so the strip ends on the card's edge.
                share = Math.Max(0, Math.Min(ViewTabMaxWidth, Math.Floor(ViewTabRow.ActualWidth / ViewTabs.Children.Count)));
            }
            double height = ViewTabHeight();
            int count = ViewTabs.Children.Count;
            foreach (var child in ViewTabs.Children)
                if (child is Button named) ShowViewTabName(named, show: true, evenMargins: share > 0);
            if (share > 0 && !ViewTabNamesFit(share))
                foreach (var child in ViewTabs.Children)
                    if (child is Button bare) ShowViewTabName(bare, show: false, evenMargins: true);
            for (int i = 0; i < count; i++)
            {
                if (ViewTabs.Children[i] is not Button tab) continue;
                double width = share;
                if (share > 0 && i == count - 1 && share < ViewTabMaxWidth) width = ViewTabRow.ActualWidth - share * (count - 1);
                tab.MinWidth = width;
                if (height > 0) tab.Height = height;
                else tab.ClearValue(HeightProperty);
            }
            QueueCardCorners();
        }

        /// <summary>
        /// A tab's height in its own units, or 0 on 98SE, whose Win98 tabs keep the family padding's height. The open
        /// tab's face starts 3px down the button (TabActiveMargin) and its foot reaches 2px into the card
        /// (ViewTabBand's margin), so a button of the bar's height plus 3 has its face TitleTabClear under the bar's
        /// top: 27px over the card at 100%. The bar and the row both carry the app size, so the bar's screen height
        /// comes back to the tabs' units.
        /// </summary>
        private double ViewTabHeight()
        {
            if (!_toolbarInTitle) return 0;
            double scale = _appScale > 0 ? _appScale : 1;
            double bar = _titleBarHeight > 0 ? _titleBarHeight : TitleBarBaseHeight() * scale;
            return Math.Round(bar / scale - TitleTabClear + 2 + 3, 2);
        }

        private double TitleBarBaseHeight() => TryFindResource("TitleBarHeight") is double b && b > 0 ? b : 29;

        private void QueueTitleBarSize()
        {
            if (_titleBarSizeQueued) return;
            _titleBarSizeQueued = true;
            Dispatcher.BeginInvoke(new Action(() => { _titleBarSizeQueued = false; SizeTitleBar(); }), DispatcherPriority.Loaded);
        }

        /// <summary>
        /// The bar's height: the theme's, or outside 98SE the family's 29px grown with the app size to whole pixels, as
        /// KillerScan's is, since the tabs in it grow too. The row and WindowChrome's drag band move together, or the
        /// strip you can drag stops matching the bar you can see.
        /// </summary>
        private void SizeTitleBar()
        {
            double h = 0;
            if (_toolbarInTitle)
            {
                double scale = _appScale > 0 ? _appScale : 1;
                h = Math.Round(TitleBarBaseHeight() * scale);
            }
            if (h == _titleBarHeight) return;
            _titleBarHeight = h;
            var row = RootGrid.RowDefinitions[0];
            if (h > 0) row.Height = new GridLength(h);
#if NET48
            else row.SetResourceReference(RowDefinition.HeightProperty, "TitleBarGridLength");
#else
            else row.Height = TryFindResource("TitleBarGridLength") is GridLength themed ? themed : row.Height;
#endif
            SyncCaptionHeight();
            // The tabs are sized from the bar.
            FitViewTabs();
            // Trash Polka pins its ink to the window: a taller bar moves the surfaces under it, so they repaint.
            if (IsLoaded) Dispatcher.BeginInvoke(new Action(Controls.ThemeMotif.Retune), DispatcherPriority.Loaded);
        }
    }
}
