using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media;

// Which side of the calendar the appointment panel and its rail dock to: the left (the default)
// or the right. ScaleHost's three columns are put back in the other order, so SidebarCol keeps its
// identity and the slide, the resize grip and the window-width ride all keep working unchanged;
// everything that leans toward the panel or away from the window edge mirrors with it.
//
// Alt+Shift+Left or Right docks the panel to that side, the family keys for a movable pane, and
// the arrow of the side it is already on opens or closes it, as B does. The rail's right-click
// menu offers the two sides with those keys beside them.
namespace Killendar.Shell
{
    public partial class MainWindow
    {
        private const string SidebarSideKey = "SidebarSide";
        private bool _sidebarRight;
        private ColumnDefinition _calendarCol = null!;

        private void InitSidebarSide()
        {
            _sidebarRight = string.Equals(Settings.Get(SidebarSideKey), "Right", StringComparison.OrdinalIgnoreCase);
            _calendarCol = ScaleHost.ColumnDefinitions[2];
            // The card's inset comes from the theme; a right-hand panel mirrors it, so it is
            // worked out again when the theme changes.
            Services.ThemeManager.ThemeChanged += ApplyCalendarInset;
            SidebarSplitter.Loaded += (_, _) => ApplySplitterLineSide();
            if (_sidebarRight) ApplySidebarSide();
        }

        // The grab handle's line sits on the panel's inner edge, against the rail, so the rail's
        // glyphs have the same space to it as to the calendar card.
        private void ApplySplitterLineSide()
        {
            if (SidebarSplitter.Template?.FindName("line", SidebarSplitter) is FrameworkElement line)
                line.HorizontalAlignment = _sidebarRight ? HorizontalAlignment.Left : HorizontalAlignment.Right;
        }

        private void SelectSidebarSide(bool right)
        {
            if (right == _sidebarRight) return;
            _sidebarRight = right;
            Settings.Set(SidebarSideKey, right ? "Right" : "Left");
            ApplySidebarSide();
        }

        private void ApplySidebarSide()
        {
            // Panel | rail | calendar, or calendar | rail | panel. The rail stays in the middle.
            var cols = ScaleHost.ColumnDefinitions;
            cols.Clear();
            foreach (ColumnDefinition col in _sidebarRight
                         ? new[] { _calendarCol, RailCol, SidebarCol }
                         : new[] { SidebarCol, RailCol, _calendarCol })
                cols.Add(col);
            int panel = _sidebarRight ? 2 : 0;
            Grid.SetColumn(AppointmentSidebar, panel);
            Grid.SetColumn(SidebarSplitter, panel);
            Grid.SetColumn(CalendarArea, 2 - panel);

            // The panel's content is pinned to the rail side, so it slides out from under the rail
            // rather than crawling in from the window edge; the grip rides the same inner lip.
            SidebarContent.HorizontalAlignment = _sidebarRight ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            SidebarSplitter.HorizontalAlignment = _sidebarRight ? HorizontalAlignment.Left : HorizontalAlignment.Right;
            ApplySplitterLineSide();
            SidebarToggleBtn.Content = _sidebarOpen ? ChevronClose : ChevronOpen;
            // The toolbar's wider margin lines its right end up with the card's outer inset; that
            // edge is the window edge, which is now on the left.
            ToolbarGrid.Margin = _sidebarRight ? new Thickness(18, 2, 10, 6) : new Thickness(10, 2, 18, 6);
            ApplyCalendarInset();

            // The footer centers its badge over the calendar, so its columns mirror too.
            var footer = FooterCenterGrid.ColumnDefinitions;
            if (footer.Count == 3 && (footer[0].Width.IsStar != _sidebarRight))
            {
                var parts = new[] { footer[2], footer[1], footer[0] };
                footer.Clear();
                foreach (ColumnDefinition col in parts) footer.Add(col);
            }
            Grid.SetColumn(PortableBadgeHost, _sidebarRight ? 0 : 2);

            Controls.FlyoutPlacement.UsePane(ContentPane, _sidebarRight ? SidebarSide.Right : SidebarSide.Left);
        }

        // The calendar card butts against the rail and keeps the theme's inset on its window side.
        private void ApplyCalendarInset()
        {
            if (!_sidebarRight)
            {
                ContentPane.SetResourceReference(MarginProperty, "ContentPaneMargin");
                return;
            }
            Thickness inset = TryFindResource("ContentPaneMargin") is Thickness t ? t : new Thickness(0, 0, 4, 0);
            ContentPane.Margin = new Thickness(inset.Right, inset.Top, inset.Left, inset.Bottom);
        }

        // The rail's and panel's right-click menu selects the panel's docking side.
        private void SidebarArea_MouseRightButtonUp(object sender, MouseButtonEventArgs e)
        {
            if (!SidebarDockMenuApplies(e.OriginalSource as DependencyObject, sender)) return;

            var menu = Controls.KillendarCards.Menu();
            menu.Items.Add(Controls.KillendarCards.Header(menu, Loc("Str_Sidebar")));
            var tiles = new System.Collections.Generic.List<KillerFamily.Controls.CardTile>();
            foreach (bool right in new[] { false, true })
            {
                bool side = right;
                tiles.Add(new KillerFamily.Controls.CardTile(
                    (right ? SidebarSide.Right : SidebarSide.Left).TileGlyph(),
                    Loc(right ? "Str_Sidebar_Right" : "Str_Sidebar_Left"),
                    right ? "Alt+Shift+Right" : "Alt+Shift+Left",
                    () => SelectSidebarSide(side)) { Checked = right == _sidebarRight });
            }
            menu.Items.Add(Controls.KillendarCards.Grid(menu, tiles));
            var altShift = ModifierKeys.Alt | ModifierKeys.Shift;
            Controls.KillendarCards.Keys(menu,
                (Key.Left, altShift, () => SelectSidebarSide(false)),
                (Key.Right, altShift, () => SelectSidebarSide(true)));
            menu.PlacementTarget = (UIElement)sender;
            menu.IsOpen = true;
            e.Handled = true;
        }

        /// <summary>Whether a right-click at this element opens the sidebar's dock menu: fields,
        /// buttons and lists in the panel keep their own menus, and so does anything carrying its
        /// own ContextMenu, like a day agenda appointment and its card. Marking that click handled
        /// here stopped WPF from opening the closer menu.</summary>
        internal static bool SidebarDockMenuApplies(DependencyObject? source, object sender)
        {
            for (var node = source; node != null && !ReferenceEquals(node, sender);
                 node = node is Visual ? VisualTreeHelper.GetParent(node) : LogicalTreeHelper.GetParent(node))
                if (node is TextBox || node is ComboBox || node is ButtonBase || node is ListBox
                    || node is FrameworkElement { ContextMenu: not null })
                    return false;
            return true;
        }
    }
}
