using System.Windows;
using System.Windows.Input;

namespace Killendar.Controls
{
    /// <summary>
    /// App Settings, opened by Ctrl+, or the gear under Theme on the rail. The window holds the
    /// controls and nothing else: Shell/AppSettings.cs fills them each time it opens and acts on
    /// every click, because the settings themselves belong to the main window.
    /// </summary>
    public partial class AppSettingsDialog : Window
    {
        private static string Loc(string key) =>
            Application.Current.TryFindResource(key) as string ?? key;

        public AppSettingsDialog()
        {
            InitializeComponent();
            Title = Services.AppInfo.DisplayName + " - " + Loc("Str_Settings_Title");
            TaskbarIdentity.Track(this);
            DialogFade.Attach(this);
            Loaded += (_, _) =>
            {
                Anim.FadeIn(RootBorder);
                CloseToTrayBox.Focus();
            };
        }

        // Escape closes the window, and so does Ctrl+, the key that opened it.
        protected override void OnPreviewKeyDown(KeyEventArgs e)
        {
            if (e.Key == Key.Escape || (e.Key == Key.OemComma && Keyboard.Modifiers == ModifierKeys.Control))
            {
                Close();
                e.Handled = true;
                return;
            }
            base.OnPreviewKeyDown(e);
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
