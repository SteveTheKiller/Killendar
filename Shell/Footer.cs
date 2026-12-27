using System.Windows;
using System.Windows.Controls;
using KillerFamily.Controls;

namespace Killendar.Shell
{
    /// <summary>The right end of the footer: the kit's FooterCorner, with what its three texts do here.</summary>
    public partial class MainWindow
    {
        private TextBlock VersionLabel => FooterCell.VersionText;
        private TextBlock PortableBadge => FooterCell.PortableText;

        private void InitFooter()
        {
            VersionLabel.Text = "v" + Services.AppInfo.Version;
            VersionLabel.Opacity = 1;
            // Not FooterCorner's own VersionClick: that one is only the mouse, and Enter and Space open About too.
            FooterLink.AddClickHandler(VersionLabel, VersionLabel_Click);
            FooterLink.AddClickHandler(PortableBadge, Install_Click);
            PortableBadge.SetResourceReference(FrameworkElement.ToolTipProperty, "Str_Btn_Install");
        }
    }
}
