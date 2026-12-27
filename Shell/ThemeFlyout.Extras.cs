using System.Windows;
using Killendar.Controls;
using Killendar.Services;

namespace Killendar.Shell
{
    /// <summary>Killendar's setting for the kit theme picker (Shell/ThemeFlyout.cs): the window corners follow the theme
    /// (square on 98SE).</summary>
    public partial class MainWindow
    {
        /// <summary>Call from the constructor right after InitThemePicker.</summary>
        private void ConfigureThemePicker()
        {
            _themePicker.ThemeApplied = () =>
                DwmChrome.SetRoundedCorners(this, rounded: ThemeManager.Current != Services.Theme.SE98
                                                           && WindowState == WindowState.Normal);
        }
    }
}
