using System;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Threading;
using Killendar.Controls;
using KillerFamily.Controls;

namespace Killendar.Shell
{
    /// <summary>The footer: its size, and the kit's FooterCorner at its right end, with what the three texts in it do here.</summary>
    public partial class MainWindow
    {
        private TextBlock VersionLabel => FooterCell.VersionText;
        private TextBlock PortableBadge => FooterCell.PortableText;

        private void InitFooter()
        {
            VersionLabel.Text = "v" + Services.AppInfo.Version;
            // Not FooterCorner's own VersionClick: that one is only the mouse, and Enter and Space open About too.
            FooterLink.AddClickHandler(VersionLabel, VersionLabel_Click);
            FooterLink.AddClickHandler(PortableBadge, Install_Click);
            PortableBadge.SetResourceReference(FrameworkElement.ToolTipProperty, "Str_Btn_Install");
        }

        /// <summary>The footer is outside ScaleHost, as the title bar is, and takes the app's size the same way.</summary>
        private void SizeFooter()
        {
            double tall = KillerFamily.Windowing.TitleBarSize.Footer(24, _appScale, FooterParts, FooterGrip);
            RowDefinition row = RootGrid.RowDefinitions[2];
            if (row.Height.Value == tall) return;
            row.Height = new GridLength(tall);
            // Trash Polka pins its ink to the window: a taller footer moves the surfaces over it, so they repaint.
            if (IsLoaded) Dispatcher.BeginInvoke(new Action(ThemeMotif.Retune), DispatcherPriority.Loaded);
        }
    }
}
