using System.Windows;
using System.Windows.Controls;

namespace Killendar.Shell
{
    // Autohide rail (RailAutohide.cs) in this window: with the setting on, a closed panel's rail leaves the window,
    // and comes back over the calendar when the mouse rests at that edge.
    public partial class MainWindow
    {
        private const string RailAutohideKey = "SidebarRailAutohide";

        /// <summary>The rail's width, in the units of ScaleHost, which the app size scales as a whole.</summary>
        private static double RailWidth => RailSizes.Width;

        private RailAutohide? _railAutohide;
        private RailAutohide Autohide => _railAutohide ??=
            new RailAutohide(ScaleHost, ContentPane, () => RailWidth, RailHost) { Ground = ContentChrome };

        private RailToggle _railToggle = null!;

        /// <summary>The free part of the rail opens and closes the panel, as its chevron does.</summary>
        private void InitRailToggle() => _railToggle = new RailToggle(RailGrid, SidebarToggleBtn, () => RailStack)
        {
            JustOut = () => _railAutohide?.JustOut == true,
        };

        private static bool RailAutohides => Settings.Get(RailAutohideKey) == "1";
        private bool RailAway => _railAutohide?.Away == true;

        /// <summary>Takes a closed panel's rail off the calendar when the setting is on. shown: it stays out until the
        /// mouse has left it.</summary>
        private void HideRail(bool shown)
        {
            if (_sidebarOpen || !RailAutohides) return;
            RailCol.Width = new GridLength(0);
            Autohide.Fold(_sidebarRight ? SidebarSide.Right : SidebarSide.Left, shown);
            InsetCalendar();
        }

        /// <summary>Puts the rail back beside the calendar.</summary>
        private void ShowRail()
        {
            if (!RailAway) return;
            Autohide.Release();
            RailCol.Width = new GridLength(RailWidth);
            InsetCalendar();
        }

        private void ToggleRailAutohide()
        {
            Settings.Set(RailAutohideKey, RailAutohides ? "0" : "1");
            if (RailAutohides) HideRail(shown: true);
            else ShowRail();
        }

        private void InitRailSize()
        {
            if (!RailAway) RailCol.Width = new GridLength(RailWidth);
            RailSizes.Changed += ResizeRail;
            Closed += (_, _) => RailSizes.Changed -= ResizeRail;
        }

        /// <summary>Another size was picked on the rail's menu. The panel keeps its width, and the calendar gives or takes the
        /// difference.</summary>
        private void ResizeRail()
        {
            bool away = RailAway;
            if (away) Autohide.Release();   // it took the old width when it folded
            RailCol.Width = new GridLength(RailWidth);
            if (away) HideRail(shown: true);
            SizeWindowMinimum();
        }

        private void InsetCalendar()
        {
            InsetToolbarRows();   // TitleBarToolbar.cs
            ApplyCalendarInset();
        }

        /// <summary>The theme's inset of the calendar card. It is on the window's side, so a panel on the right trades the
        /// two, and with the rail away both sides are the window's.</summary>
        private Thickness CalendarInset()
        {
            var inset = TryFindResource("ContentPaneMargin") is Thickness t ? t : new Thickness(0, 0, 4, 0);
            if (RailAway) return new Thickness(inset.Right, inset.Top, inset.Right, inset.Bottom);
            return _sidebarRight ? new Thickness(inset.Right, inset.Top, inset.Left, inset.Bottom) : inset;
        }
    }
}
