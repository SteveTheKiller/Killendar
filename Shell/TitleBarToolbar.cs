using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Threading;

// ============================================================
// The view tabs in the title bar, as KillerScan's title bar tabs (Shell/TitleBarTabs.cs there). The five
// tabs ride in the title bar, right-aligned before the file actions and window buttons, with their feet
// tucked into the calendar card's top edge, and the toolbar (New, the file buttons, the date, and the
// arrows at its right end) sits in the card's own top row under them, so the open view's tab
// runs down through the toolbar and on into its view. They share the bar's room, all one width up to
// ViewTabMaxWidth, and keep none of it empty: the app's icon and name are there to drag the window by.
// Month, Week and Day paint their own surface and the card turns clear for them (CalendarHost.cs), so the
// toolbar's row then wears ToolbarBand, the same surface, ink and grain.
// As the bar gets narrower they shrink together and fill it. When an equal share no longer holds the longest
// name, they move to their own row over the card instead (ToolbarOverflow.cs), and come back once the window
// is wide enough again.
// A tab is 27px tall in the 29px bar at 100%, 2px clear of its top, as KillerScan's is, and as tall in its
// own row; both grow with the app size. On 98SE the bar is 27px and the tab 25px. Everything in the bar grows
// with it in every theme, its icon, its name and its buttons too (KillerUI TitleTabs.BarScale).
// ============================================================
namespace Killendar.Shell
{
    public partial class MainWindow
    {
        /// <summary>The space between the app's name and the tabs in the title bar.</summary>
        private const double TitleTabGrab = KillerFamily.Windowing.TitleTabs.Grab;

        /// <summary>Title bar left clear over a tab, as KillerScan's TitleTabClear.</summary>
        private const double TitleTabClear = 2;

        /// <summary>98SE's bar at 100%, as tall as KillerScan's there. Windows 98's 22px cut the feet off a closed tab's g and y.</summary>
        private const double RetroBarHeight = 27;

        private bool _tabsOnBar = true;
        private double _titleBarHeight;
        private bool _titleBarSizeQueued;
        /// <summary>Month, Week and Day paint their own surface, so the toolbar's row needs ToolbarBand.</summary>
        private bool _viewOwnsSurface;
        /// <summary>Month's shadow follows its days, so the card's ends at the toolbar's foot.</summary>
        private bool _daysCastShadow;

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
            ToolbarBand.SizeChanged += (_, _) => ClipCardShade();
            ViewHost.SizeChanged += (_, _) => ClipCardShade();
            // The tabs go along with the page's edge while the panel slides.
            ContentPane.SizeChanged += (_, e) => { if (e.WidthChanged) { QueueToolbarOverflowUpdate(); if (_tabsOnBar) FitViewTabs(); } };
            // On the bar the tabs move with the window's width, so the card's corners follow them.
            SizeChanged += (_, _) => QueueCardCorners();
            // 98SE's lines and buttons are whole pixels, and another screen has others.
            DpiChanged += (_, _) => QueueTitleBarSize();
            Loaded += (_, _) => QueueTitleBarSize();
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

        /// <summary>The toolbar in the card's top row.</summary>
        private void PlaceToolbar()
        {
            if (!ReferenceEquals(ToolbarGrid.Parent, CardGrid))
            {
                (ToolbarGrid.Parent as Panel)?.Children.Remove(ToolbarGrid);
                CardGrid.Children.Add(ToolbarGrid);
            }
            Grid.SetRow(ToolbarGrid, 0);
            InsetToolbarRows();
            ToolbarGrid.MinHeight = 34;
            // The overflow button sits level with the other buttons.
            ToolbarRight.VerticalAlignment = ViewOverflowBtn.VerticalAlignment = VerticalAlignment.Center;
            // With the tabs in the title bar, the arrows and Today take the toolbar's right end. They go after the
            // overflow button, so Next stays put under the pointer when a longer date sheds a button.
            if (!ReferenceEquals(NavGroup.Parent, ToolbarRight))
            {
                (NavGroup.Parent as Panel)?.Children.Remove(NavGroup);
                ToolbarRight.Children.Add(NavGroup);
            }
            // Windows 98's small window buttons stand in the middle of the bar. The others keep the corner.
            CaptionButtons.VerticalAlignment = IsRetro ? VerticalAlignment.Center : VerticalAlignment.Top;
            GrowTitleBar();
            PlaceViewTabs(_tabsOnBar);
            UpdateToolbarBand();
            SizeTitleBar();
        }

        private static bool IsRetro => Services.ThemeManager.Current == Services.Theme.SE98;

        /// <summary>The size of the title bar and the tabs in it.</summary>
        private double BarScale => KillerFamily.Windowing.TitleTabs.BarScale(_appScale, IsRetro);

        /// <summary>The side insets of the toolbar and the tab row. The tab row's wider one is on the window's side, so a
        /// panel docked on the right (SidebarDock.cs) trades them, as it does the card's own.</summary>
        private void InsetToolbarRows()
        {
            // 8 in from the card's sides, 4 over and under the buttons.
            ToolbarGrid.Margin = new Thickness(8, 4, 8, 4);
            // Under the title bar, the tab row rises by one pixel, so the open tab's face starts TitleTabClear under
            // the bar, as it does in the bar.
            var pane = CalendarInset();   // SidebarAutohide.cs
            ViewTabRow.Margin = new Thickness(pane.Left, -1, pane.Right, pane.Bottom);
        }

        /// <summary>The tabs and the Month mode arrow on the bar, or in their own row over the card.</summary>
        private void PlaceViewTabs(bool onBar)
        {
            _tabsOnBar = onBar;
            Panel target = onBar ? TitleToolbarHost : ViewTabRow;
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
            ViewTabBand.HorizontalAlignment = onBar ? HorizontalAlignment.Right : HorizontalAlignment.Left;
            ViewTabBand.VerticalAlignment = VerticalAlignment.Bottom;
            ReachIntoCard();
            FitViewTabs();
            QueueTitleBarSize();
        }

        /// <summary>Windows 98's toolbar is gray, and an open tab is the color of what it opens into. So in 98SE
        /// the open tab and the toolbar's row are the window's gray, one surface, and the page with its sunken edge starts
        /// under them. In the other themes both are the page's own color.</summary>
        private void DressToolbar()
        {
            bool gray = IsRetro;
            // The tab's style and the band both paint with ContentPaneBrush, so here that name means the gray.
            foreach (var part in new FrameworkElement[] { ViewTabBand, ToolbarBand })
            {
                if (!gray) part.Resources.Remove("ContentPaneBrush");
                else if (TryFindResource("BackgroundBrush") is Brush face && !ReferenceEquals(part.Resources["ContentPaneBrush"], face))
                    part.Resources["ContentPaneBrush"] = face;
            }
            ToolbarBand.Visibility = gray || _viewOwnsSurface ? Visibility.Visible : Visibility.Collapsed;
            ToolbarBand.Margin = new Thickness(0, 0, 0, gray ? 0 : -1);
            ToolbarEdge.Visibility = gray ? Visibility.Visible : Visibility.Collapsed;
            SizeToolbarEdge();
            foreach (var edge in new[] { ContentPaneBevel1, ContentPaneBevel2, ContentPaneBevel3, ContentPaneBevel4 })
            {
                Grid.SetRow(edge, gray ? 1 : 0);
                Grid.SetRowSpan(edge, gray ? 1 : 2);
            }
            ClipCardShade();
        }

        /// <summary>Each of the toolbar's two raised rows is a whole number of pixels, as the kit's TabSurfaceBorder counts a
        /// page's edge lines (DrawRetroTopEdges). A row and a quarter would show faintly under the open tab.</summary>
        private void SizeToolbarEdge()
        {
            double unit = (_appScale > 0 ? _appScale : 1) * VisualTreeHelper.GetDpi(this).DpiScaleY;
            double line = Math.Max(1, Math.Round(unit)) / unit;
            ToolbarEdgeTop.BorderThickness = ToolbarEdgeUnder.BorderThickness = new Thickness(0, line, 0, 0);
            ToolbarEdgeUnder.Margin = new Thickness(0, line, 0, 0);
        }

        /// <summary>How far the open tab's foot reaches into the card, over its edge rows.</summary>
        private const double TabReach = 2;

        private void ReachIntoCard()
        {
            DressToolbar();
            // A tab is taller than its face by the 3px over it (ViewTabHeight), and on the bar only TitleTabClear of them are
            // there. Without the rest WPF cuts the tab to its own box, and with it the feet's curves, the shadow and
            // 98SE's right edge beside it. A pixel more is for rounding. The band stands on its foot, so nothing moves.
            // The bar also keeps room over and under its parts (KillerUI TitleBarSize), and the tabs reach through both.
            Thickness around = TitleBarParts.Margin;
            double over = _tabsOnBar ? around.Top / BarScale : 0, under = _tabsOnBar ? around.Bottom / BarScale : 0;
            ViewTabBand.Margin = new Thickness(0, _tabsOnBar ? TitleTabClear - 4 - over : 0, 0, -TabReach - under);
            // The ViewTab style reads both. A closed tab ends where the card begins, and every name is on one line.
            Resources["ViewTabCardClear"] = new Thickness(0, 0, 0, TabReach);
            if (IsRetro) Resources["ViewTabOpenContentMargin"] = new Thickness(8, 2, 6, 0);
            else Resources.Remove("ViewTabOpenContentMargin");
            StandOnTheNamesLine();
        }

        /// <summary>The bar has more room under the app's name than over it (KillerUI TitleBarSize). As much more goes under what is
        /// in the tabs while they are on the bar, and under the open Killendar's name, the sync button and the lock, so all of it is on the name's line.</summary>
        private void StandOnTheNamesLine()
        {
            bool room = TitleBarParts.Margin.Bottom > 0;
            double more = room ? KillerFamily.Windowing.TitleBarSize.Below - KillerFamily.Windowing.TitleBarSize.Above : 0;
            foreach (string key in new[] { "ViewTabContentMargin", "ViewTabOpenContentMargin", "ViewTabStrokeMargin" })
            {
                if (room && _tabsOnBar && Application.Current?.TryFindResource(key) is Thickness t)
                    ViewTabBand.Resources[key] = new Thickness(t.Left, t.Top, t.Right, t.Bottom + more);
                else ViewTabBand.Resources.Remove(key);
            }
            foreach (var button in new[] { KillendarsButton, SyncButton, LockButton })
            {
                if (room && TitleBarParts.TryFindResource("CaptionButtonHeight") is double tall)
                {
                    button.Height = tall - more;
                    button.VerticalAlignment = VerticalAlignment.Top;
                }
                else
                {
                    button.ClearValue(HeightProperty);
                    button.ClearValue(VerticalAlignmentProperty);
                }
            }
        }

        /// <summary>The open tab's own edges are the line beside it, so the tab just left of it drops its divider
        /// (KillerPDF's BeforeActive). 98SE's tabs have frames instead, and keep them.</summary>
        private void MarkTabBeforeOpen()
        {
            Button? before = null;
            foreach (var child in ViewTabs.Children)
            {
                if (child is not Button tab) continue;
                bool open = Equals(tab.CommandParameter, "selected");
                if (open && !IsRetro) before?.CommandParameter = "beforeOpen";
                if (!open) tab.CommandParameter = null;
                before = tab;
            }
        }

        /// <summary>
        /// ToolbarBand shows while the open view paints its own surface, and as 98SE's gray toolbar (DressToolbar). Called
        /// from CalendarHost.HighlightTab and PlaceToolbar.
        /// </summary>
        private void UpdateToolbarBand()
        {
            MarkTabBeforeOpen();
            ReachIntoCard();
            FitViewTabs();
        }

        /// <summary>
        /// In Month the card's shadow stops at the toolbar's foot, and that of the days starts there. The days cast
        /// theirs from a shape that goes on above their top (MonthView.xaml.cs), so the two meet at full strength.
        /// </summary>
        private void ClipCardShade()
        {
            double row = CardGrid.RowDefinitions[0].ActualHeight, w = ViewHost.ActualWidth, h = ViewHost.ActualHeight;
            bool band = ToolbarBand.Visibility == Visibility.Visible && row > 0 && w > 0;
            const double beyond = 40, tab = 200;   // the shadow's reach, and that of the tab over the card with the tab's own height
            CardShade.Clip = band && _daysCastShadow ? new RectangleGeometry(new Rect(-tab, -tab, w + tab * 2, row + tab)) : null;
            // The band and every view under it end where they meet, or off 100% that row changes its shade.
            ViewHost.Clip = band ? new RectangleGeometry(new Rect(-beyond, 0, w + beyond * 2, h + beyond)) : null;
            ToolbarBand.Clip = band ? new RectangleGeometry(new Rect(-beyond, -beyond, w + beyond * 2, ToolbarBand.ActualHeight + beyond)) : null;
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
        /// The toolbar's band takes the card's top corners (CalendarBandCornerRadius) and Month, Week and Day, which
        /// start under it, take only the bottom ones (CalendarBodyCornerRadius). A tab on the card's edge also drops its
        /// foot's outward curve on that side, which would otherwise hang past the card.
        /// </summary>
        private void UpdateCardCorners()
        {
            double r = TryFindResource("PanelCornerRadius") is CornerRadius pane ? pane.TopLeft : 0;
            bool left = false, right = false;
            Button? open = null;
            foreach (var child in ViewTabs.Children)
                if (child is Button b && Equals(b.CommandParameter, "selected")) open = b;
            if (open != null && open.IsLoaded && ContentPane.IsLoaded && ContentPane.ActualWidth > 0 && Content is UIElement root)
            {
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
            SetCorners("CalendarBodyCornerRadius", new CornerRadius(0, 0, r, r));
            // The first tab's left foot and the last tab's right foot stay straight while they sit on the card's edges.
            bool rowStart = !_tabsOnBar, rowEnd = !_tabsOnBar && StripReachesCardEnd();
            for (int i = 0; i < ViewTabs.Children.Count; i++)
            {
                if (ViewTabs.Children[i] is not Button tab || tab.Template?.FindName("tabBd", tab) is not Controls.TabSurfaceBorder face) continue;
                // 98SE's tab ends exactly where the toolbar's raised edge begins.
                face.FootEdge = IsRetro ? ContentPane : null;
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

        /// <summary>Widest a view tab grows, on the bar and in its own row, KillerScan's ViewTabMaxWidth.</summary>
        private const double ViewTabMaxWidth = 200;

        /// <summary>A tab's own edges and padding differ by up to this much open and closed, so the names need it spare:
        /// stepping through the views never turns them on and off.</summary>
        private const double ViewTabNameSlack = 4;

        /// <summary>The width a tab takes for its icon and name alone.</summary>
        private static double OwnWidth(Button tab)
        {
            tab.MinWidth = 0;
            // A name just shown again only marks itself and its row as changed, and the tab would answer with the
            // width it had as an icon alone.
            if (tab.Content is Grid row && row.Children.Count > 1)
                for (DependencyObject? d = row.Children[1]; d != null && !ReferenceEquals(d, tab); d = VisualTreeHelper.GetParent(d))
                    (d as UIElement)?.InvalidateMeasure();
            tab.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
            return tab.DesiredSize.Width;
        }

        /// <summary>What the widest tab takes on the bar for its name alone, and what Month does. Kept until a language, a theme or the
        /// app size changes them (InvalidateToolbarOverflow), so a window that is being resized measures nothing.</summary>
        private (double Widest, double Month)? _tabNames;

        private (double Widest, double Month) TabNames()
        {
            if (_tabNames is { } known) return known;
            PlaceMonthArrow();
            double widest = 0, month = 0;
            foreach (var child in ViewTabs.Children)
            {
                if (child is not Button tab) continue;
                ShowViewTabName(tab, show: true, evenMargins: false);
                double own = OwnWidth(tab);
                widest = Math.Max(widest, own);
                if (ReferenceEquals(tab, TabMonth)) month = own;
            }
            _tabNames = (widest, month);
            return (widest, month);
        }

        /// <summary>The least room the tabs need to stay on the bar: all as wide as the longest name asks for.</summary>
        private double BarNeeds() => ViewTabs.Children.Count * Math.Ceiling(TabNames().Widest + ViewTabNameSlack) + TitleTabGrab / BarScale;

        /// <summary>
        /// Each tab's equal share of the bar after the app's name. Zero when that is too narrow for the longest name, and then
        /// the tabs are about to move to their row (BarNeeds).
        /// </summary>
        private double BarShare(out bool evenMargins)
        {
            evenMargins = false;
            double room = BarRoom() - TitleTabGrab / BarScale;
            if (room <= 0 || ViewTabs.Children.Count == 0) return 0;
            double widest = TabNames().Widest + ViewTabNameSlack;
            double share = Math.Floor(Math.Min(Math.Max(ViewTabMaxWidth, widest), room / ViewTabs.Children.Count));
            // The name stands in the tab's middle once there is room for the icon's width on its other side too.
            evenMargins = share >= widest + ViewTabLabelInset;
            return share >= widest ? share : 0;
        }

        /// <summary>The tab's name beside its icon at the left, or the icon alone in the middle.</summary>
        /// <param name="monthSpare">What the Month tab has beyond its own width.</param>
        private void ShowViewTabName(Button tab, bool show, bool evenMargins, double monthSpare = 0)
        {
            if (tab.Content is not Grid row || row.Children.Count < 2 || row.Children[0] is not FrameworkElement icon
                || row.Children[1] is not FrameworkElement label) return;
            icon.HorizontalAlignment = show ? HorizontalAlignment.Left : HorizontalAlignment.Center;
            label.Visibility = show ? Visibility.Visible : Visibility.Collapsed;
            // On a narrow bar the name is centered in what the icon leaves. Month's is too, as long as it stays clear of its arrow.
            double after = evenMargins ? ViewTabLabelInset : ReferenceEquals(tab, TabMonth) ? Math.Max(0, MonthArrowRoom - monthSpare) : 0;
            label.Margin = new Thickness(ViewTabLabelInset, 0, after, 0);
        }

        /// <summary>What the Month arrow and a gap before it take of the tab's body. In 98SE the body ends farther from the tab's side.</summary>
        private static double MonthArrowRoom => IsRetro ? 16 : 13;

        /// <summary>In 98SE the Month arrow ends as far from the tab's side as the icon starts from the other one. Elsewhere it stands
        /// 3 further in, on the open tab's stroke and clear of its frayed end.</summary>
        private void PlaceMonthArrow()
        {
            var margin = new Thickness(0, -4, IsRetro ? 0 : -3, -4);
            if (MonthModeBtn.Margin != margin) MonthModeBtn.Margin = margin;
        }

        /// <summary>
        /// In their own row the tabs take equal shares of the card's width, as KillerScan's do, up to
        /// ViewTabMaxWidth each, with the icon at the left and the name centered. When the shares are too
        /// narrow for the names, every tab shows its icon alone. On the bar they share its room the same way
        /// (BarShare), and move to their row before a name is hidden. The Month tab's mode arrow sits
        /// inside it at the right, in the space the centered name leaves on that side. Every tab is the
        /// title bar's height less TitleTabClear, on the bar and in the row alike.
        /// </summary>
        private void FitViewTabs()
        {
            double share = 0;
            if (!_tabsOnBar && ViewTabRow.ActualWidth > 0 && ViewTabs.Children.Count > 0)
            {
                // The share is whole pixels, and the last tab takes the remainder, so the strip ends on the card's edge.
                share = Math.Max(0, Math.Min(ViewTabMaxWidth, Math.Floor(ViewTabRow.ActualWidth / ViewTabs.Children.Count)));
            }
            PlaceMonthArrow();
            double height = ViewTabHeight();
            int count = ViewTabs.Children.Count;
            bool even = false, show = true;
            if (_tabsOnBar) share = BarShare(out even);
            else if (share > 0)
            {
                // Wider than its share, a tab pushes the strip past the card's edge and the last one is cut off.
                double widest = TabNames().Widest + ViewTabNameSlack;
                show = share >= widest;
                even = !show || share >= widest + ViewTabLabelInset;
            }
            foreach (var child in ViewTabs.Children)
                if (child is Button named) ShowViewTabName(named, show, evenMargins: even, monthSpare: share > 0 ? share - TabNames().Month : 0);
            for (int i = 0; i < count; i++)
            {
                if (ViewTabs.Children[i] is not Button tab) continue;
                double width = share;
                if (!_tabsOnBar && share > 0 && i == count - 1 && share < ViewTabMaxWidth) width = ViewTabRow.ActualWidth - share * (count - 1);
                tab.MinWidth = width;
                tab.Height = height;
            }
            LeanViewTabs();
            QueueCardCorners();
        }

        /// <summary>
        /// A tab's height in its own units. The open tab's face starts 3px down the button (TabActiveMargin) and its foot reaches into the card
        /// (ReachIntoCard), so a button of the bar's height plus 3 has its face TitleTabClear under the bar's
        /// top: 32px over the card at 100%, 25 in 98SE. The bar and the tabs in it are at one size (BarScale), so the bar's screen height
        /// comes back to the tabs' units, and a tab in the row is as tall in its own.
        /// </summary>
        private double ViewTabHeight()
        {
            double scale = BarScale;
            double bar = _titleBarHeight > 0 ? _titleBarHeight : TitleBarBaseHeight() * scale;
            double height = bar / scale - TitleTabClear + TabReach + 3;
            // 98SE's tabs are drawn to their edges, and a fraction would be rounded up, a row over the page.
            return IsRetro ? Math.Floor(height + 0.01) : Math.Round(height, 2);
        }

        private double TitleBarBaseHeight() => IsRetro ? RetroBarHeight : TryFindResource("TitleBarHeight") is double b && b > 0 ? b : 29;

        private void QueueTitleBarSize()
        {
            if (_titleBarSizeQueued) return;
            _titleBarSizeQueued = true;
            Dispatcher.BeginInvoke(new Action(() => { _titleBarSizeQueued = false; SizeTitleBar(); }), DispatcherPriority.Loaded);
        }

        /// <summary>
        /// The bar is outside ScaleHost, so it takes the app's size itself, all of it as one piece (KillerUI TitleBarSize).
        /// Its height is the answer.
        /// </summary>
        private double GrowTitleBar() => KillerFamily.Windowing.TitleBarSize.Grow(TitleBarParts, TitleBarBaseHeight(), _appScale, IsRetro);

        /// <summary>
        /// The row and WindowChrome's drag band move together, or the strip you can drag stops matching the bar you can see.
        /// </summary>
        private void SizeTitleBar()
        {
            SizeToolbarEdge();
            SizeFooter();   // Footer.cs
            Thickness around = TitleBarParts.Margin;
            double h = GrowTitleBar();
            if (h != _titleBarHeight || TitleBarParts.Margin != around) ReachIntoCard();
            if (h == _titleBarHeight) return;
            _titleBarHeight = h;
            RootGrid.RowDefinitions[0].Height = new GridLength(h);
            SyncCaptionHeight();
            // The tabs are sized from the bar.
            FitViewTabs();
            // Trash Polka pins its ink to the window: a taller bar moves the surfaces under it, so they repaint.
            if (IsLoaded) Dispatcher.BeginInvoke(new Action(Controls.ThemeMotif.Retune), DispatcherPriority.Loaded);
        }

        // ---- the tabs over an open side panel ----

        /// <summary>98SE and a Windows contrast theme have upright tabs, which begin where the page does.</summary>
        private bool TabsLean => TryFindResource("CutPaper") is true && !SystemParameters.HighContrast;

        /// <summary>The page's two sides in the tab host's units, or nothing before there is a page.</summary>
        private (double From, double To) PageOnBar()
        {
            if (!ContentPane.IsLoaded || !(ContentPane.ActualWidth > 0) || !TitleToolbarHost.IsLoaded) return (double.NaN, double.NaN);
            try { return (ContentPane.TranslatePoint(new Point(0, 0), TitleToolbarHost).X, ContentPane.TranslatePoint(new Point(ContentPane.ActualWidth, 0), TitleToolbarHost).X); }
            catch (InvalidOperationException) { return (double.NaN, double.NaN); }   // not in the same tree yet
        }

        /// <summary>The room for the tabs on the bar, with the space before them. Leaning tabs have all of it, and keep a name's room themselves.</summary>
        private double BarRoom()
        {
            double host = TitleToolbarHost.ActualWidth, before = TitleTabGrab / BarScale;
            if (!(host > before)) return host;
            // Names that don't fit leave no room, and that isn't 0, which is a bar nobody has measured yet.
            if (TabsLean) return LeaningTabs(out bool fits).Length == 0 || fits ? host : 1;
            var page = PageOnBar();
            var (from, to) = KillerFamily.Windowing.TitleTabs.OverPage(before, host, page.From, page.To);
            return to - from + before;
        }

        /// <summary>The row as it is with the panel shut, leaned after the page (KillerUI TitleTabs.Lean). Empty when the page reaches past it.</summary>
        private KillerFamily.Windowing.LeaningTab[] LeaningTabs(out bool fits)
        {
            fits = true;
            int count = ViewTabs.Children.Count, open = 0;
            double host = TitleToolbarHost.ActualWidth, room = host - TitleTabGrab / BarScale;
            if (count == 0 || !(room > 0)) return Array.Empty<KillerFamily.Windowing.LeaningTab>();
            double share = Math.Floor(Math.Min(ViewTabMaxWidth, room / count));
            var page = PageOnBar();
            for (int i = 0; i < count; i++) if (ViewTabs.Children[i] is Button { CommandParameter: "selected" }) open = i;
            return KillerFamily.Windowing.TitleTabs.Lean(host - share * count, host, page.From, page.To, open, LeanNames(), out fits);
        }

        private double[]? _leanNames;

        /// <summary>What icon and name take side by side, and in Month its arrow too. Kept once all of them could be measured.</summary>
        private double[] LeanNames()
        {
            if (_leanNames is { } known) return known;
            var names = new double[ViewTabs.Children.Count];
            for (int i = 0; i < names.Length; i++)
                if (ViewTabs.Children[i] is Button { Content: Grid { Children.Count: > 1 } row } tab && row.Children[1] is FrameworkElement label)
                {
                    Thickness was = label.Margin;
                    label.Margin = new Thickness(ViewTabLabelInset, 0, LeanAfter(tab), 0);
                    row.InvalidateMeasure();
                    row.Measure(new Size(double.PositiveInfinity, double.PositiveInfinity));
                    names[i] = Math.Ceiling(row.DesiredSize.Width);
                    label.Margin = was;
                    row.InvalidateMeasure();
                }
            if (Array.TrueForAll(names, one => one > 0)) _leanNames = names;
            return names;
        }

        private double LeanAfter(Button tab) => ReferenceEquals(tab, TabMonth) ? MonthArrowRoom + 5 : 0;

        /// <summary>From an upright tab's side to its icon.</summary>
        private const double UprightInset = 9;

        /// <summary>Gives each tab its place in the leaning row, or stands them upright again.</summary>
        private void LeanViewTabs()
        {
            bool onBar = _tabsOnBar && TitleToolbarHost.ActualWidth > 0;
            var row = onBar && TabsLean ? LeaningTabs(out _) : Array.Empty<KillerFamily.Windowing.LeaningTab>();
            double host = TitleToolbarHost.ActualWidth, right = 0;
            if (onBar && !TabsLean)
            {
                // Upright, over the page: the first tab takes what the whole shares leave, so the row begins where the page does.
                var page = PageOnBar();
                var (from, to) = KillerFamily.Windowing.TitleTabs.OverPage(TitleTabGrab / BarScale, host, page.From, page.To);
                right = host - to;
                double all = 0;
                foreach (var child in ViewTabs.Children) all += child is Button one ? one.MinWidth : 0;
                if (from > TitleTabGrab / BarScale && ViewTabs.Children.Count > 0 && ViewTabs.Children[0] is Button first && to - from - all is > 0 and < 12) first.MinWidth += to - from - all;
            }
            if (row.Length > 0) right = host - (row[row.Length - 1].Left + row[row.Length - 1].Width);
            Thickness m = ViewTabBand.Margin;
            if (Math.Abs(m.Right - right) > 0.001) ViewTabBand.Margin = new Thickness(m.Left, m.Top, right, m.Bottom);
            for (int i = 0; i < ViewTabs.Children.Count; i++)
            {
                if (ViewTabs.Children[i] is not Button tab) continue;
                var name = tab.Template?.FindName("tabName", tab) as ContentPresenter;
                if (i >= row.Length)
                {
                    if (Controls.CutTab.GetLean(tab) is null) continue;
                    Controls.CutTab.SetLean(tab, null);
                    tab.ClearValue(WidthProperty);
                    if (name is null) continue;
                    name.ClearValue(WidthProperty);
                    name.ClearValue(MarginProperty);
                    name.ClearValue(HorizontalAlignmentProperty);
                    name.RenderTransform = Transform.Identity;
                    continue;
                }
                var lean = row[i];
                double own = LeanNames()[i], after = LeanAfter(tab), upright = Math.Max(own, lean.Width - 2 * UprightInset), wide = upright + (own - upright) * lean.Amount;
                Controls.CutTab.SetLean(tab, lean);
                tab.MinWidth = 0;
                tab.Width = lean.Width;
                if (name is null || tab.Content is not Grid { Children.Count: > 1 } content || content.Children[1] is not FrameworkElement label) continue;
                // Spread over the tab while it is upright, and side by side once it leans.
                label.Margin = new Thickness(ViewTabLabelInset, 0, label.Margin.Right + (after - label.Margin.Right) * lean.Amount, 0);
                // The row has kept the name's room clear of the tab's edges already, and the tab's own space beside it would cut a letter off.
                if (TryFindResource("ViewTabContentMargin") is Thickness space) name.Margin = new Thickness(space.Left - 24, space.Top, space.Right - 24, space.Bottom);
                name.Width = wide;
                name.HorizontalAlignment = HorizontalAlignment.Center;
                name.RenderTransform = new TranslateTransform(lean.Center(own) - lean.Left - lean.Width / 2, 0);
            }
        }
    }
}
