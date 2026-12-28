using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using Killendar.Controls;

// APP-OWNED: the App Settings window (Controls/AppSettingsDialog.xaml), opened by Ctrl+, or the
// gear under Theme on the rail. It holds every app-wide choice the About card used to carry: the
// startup update check, Start with Windows, What's new after updates, Close to tray, shortcuts in
// menus, address suggestions and animations.
namespace Killendar.Shell
{
    public partial class MainWindow
    {
        /// <summary>The open window, null while it is closed. One at a time.</summary>
        private AppSettingsDialog? _appSettings;

        // The kit's Shell/About.cs and Shell/WhatsNew.cs still write these two by their old About
        // card names, and LocationLookup.cs reads the address suggestions value the same way. They
        // are detached boxes that only hold the value; the window's own boxes bind to them, so the
        // startup prompt's "Always check" box and the What's new card's box stay in step with App
        // Settings without either kit file changing.
        private readonly CheckBox AboutStartupUpdateCheck = new();
        private readonly CheckBox AboutWhatsNewCheck = new();
        private readonly CheckBox PhotonLookupToggle = new();

        private void SettingsButton_Click(object sender, RoutedEventArgs e) => ShowAppSettings();

        internal void ShowAppSettings()
        {
            if (_appSettings != null) { _appSettings.Activate(); return; }
            if (_security.IsLocked) return;

            // One card at a time: the About card and the shortcut list step aside first.
            if (AboutOverlay.Visibility == Visibility.Visible) AboutClose_Click(this, new RoutedEventArgs());
            if (ShortcutsOverlay.Visibility == Visibility.Visible) FadeOverlayOut(ShortcutsOverlay);

            var dlg = new AppSettingsDialog { Owner = this };
            Bind(dlg.StartupUpdateCheckBox, AboutStartupUpdateCheck);
            Bind(dlg.WhatsNewBox, AboutWhatsNewCheck);
            Bind(dlg.PhotonLookupBox, PhotonLookupToggle);   // its Checked and Unchecked save it (LocationLookup.cs)
            dlg.StartupUpdateCheckBox.Click += AboutStartupUpdateCheck_Click;   // Shell/About.cs
            dlg.WhatsNewBox.Click += AboutWhatsNewCheck_Click;                 // Shell/WhatsNew.cs
            dlg.StartWithWindowsBox.Click += (_, _) => _about.SetStartWithWindows(dlg.StartWithWindowsBox.IsChecked == true);
            dlg.CloseToTrayBox.Click += (_, _) => _about.SetCloseToTray(dlg.CloseToTrayBox.IsChecked == true);

            dlg.AnimationsBox.IsChecked = AnimationSwitch.On;
            dlg.AnimationsBox.Click += (_, _) => AnimationSwitch.On = dlg.AnimationsBox.IsChecked == true;

            _appSettings = dlg;
            try
            {
                FillAppSettings();
                KillerFamily.Windowing.DialogScale.Apply(dlg);
                dlg.ShowDialog();
            }
            finally { _appSettings = null; }
        }

        private static void Bind(CheckBox shown, CheckBox value)
            => shown.SetBinding(ToggleButton.IsCheckedProperty,
                new Binding(nameof(CheckBox.IsChecked)) { Source = value, Mode = BindingMode.TwoWay });

        /// <summary>Reads every value fresh: the startup prompt, the What's new card and Windows
        /// itself can all change one while this window is shut.</summary>
        private void FillAppSettings()
        {
            if (_appSettings is null) return;
            _about.ShowSettings();                        // Features/About/AboutController.Extras.cs
            SyncWhatsNewChecks();                         // Shell/WhatsNew.cs
            PhotonLookupToggle.IsChecked = _photonEnabled;   // Shell/LocationLookup.cs
        }
    }
}
