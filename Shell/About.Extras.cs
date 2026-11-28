using System.Windows;
using Killendar.Features.About;

namespace Killendar.Shell
{
    /// <summary>
    /// APP-OWNED: what Killendar adds to the shared About core (Shell/About.cs): Copy diagnostics,
    /// the Start with Windows and Close to tray values for App Settings (Shell/AppSettings.cs),
    /// the frame dimming behind an open overlay and the What's new card's hooks.
    /// Kept out of the kit drift check (KillerHarness family/kit-owned.json).
    /// </summary>
    public partial class MainWindow : IAboutStartup, IAboutTray
    {
        // AboutController reports what the registry and the settings actually hold through these,
        // so a refused write unchecks the box again. With App Settings shut there is nothing to show.
        bool IAboutStartup.StartWithWindows { set { if (_appSettings is { } s) s.StartWithWindowsBox.IsChecked = value; } }
        bool IAboutTray.CloseToTray         { set { if (_appSettings is { } s) s.CloseToTrayBox.IsChecked = value; } }

        // The version line is a hyperlink here, so a click, Enter or a screen reader's Invoke
        // all open the release notes.
        private void AboutVersionLink_Click(object sender, RoutedEventArgs e) => _about.OpenReleaseNotes();

        private void AboutDiagnostics_Click(object sender, RoutedEventArgs e)
        {
            try
            {
                Clipboard.SetText(Services.Diagnostics.Build(_store));
                StatusText.Text = Loc("Str_About_DiagnosticsCopied");
            }
            catch (System.Runtime.InteropServices.ExternalException)
            {
                StatusText.Text = Loc("Str_About_DiagnosticsFailed");   // another program is holding the clipboard
            }
        }

        // The What's new card (Shell/WhatsNew.cs) waits for an open calendar. A canceled unlock
        // prompt shuts the app down but returns into the startup code, and a skipped run records
        // nothing, so the card still shows on the next start. Demo screenshots stay clean.
        partial void SkipWhatsNew(ref bool skip) => skip |= App.IsDemo || !_store.IsOpen;

        // One overlay at a time: the shortcuts and About cards step aside for What's new. They
        // collapse at once, as the footer version does it, so a fade landing later never brightens
        // the classic frame behind the new card.
        partial void ShowingWhatsNew()
        {
            ShortcutsOverlay.Visibility = Visibility.Collapsed;
            AboutOverlay.Visibility = Visibility.Collapsed;
            if (!_whatsNewClipFollowsTheme)
            {
                // The clip is a local value cut to one theme's corner, so a theme change cuts it again.
                _whatsNewClipFollowsTheme = true;
                Services.ThemeManager.ThemeChanged += () => Dispatcher.BeginInvoke(new System.Action(ClipWhatsNewNotes),
                    System.Windows.Threading.DispatcherPriority.Background);
            }
            ClipWhatsNewNotes();
        }

        private bool _whatsNewClipFollowsTheme;

        private void WhatsNewNotesClip_SizeChanged(object sender, SizeChangedEventArgs e) => ClipWhatsNewNotes();

        /// <summary>A Border's CornerRadius never clips its children, and the notes' ScrollViewer
        /// clips square, so lines scrolling under the top and bottom edges painted over the rounded
        /// corners. The clip follows the pane's inner edge: the theme's corner less the 1px border.</summary>
        private void ClipWhatsNewNotes()
        {
            double width = WhatsNewNotesClip.ActualWidth, height = WhatsNewNotesClip.ActualHeight;
            if (width <= 0 || height <= 0) return;
            double corner = TryFindResource("ControlCornerRadius") is CornerRadius r ? r.TopLeft : 0;
            double radius = System.Math.Max(0, corner - 1);
            WhatsNewNotesClip.Clip = new System.Windows.Media.RectangleGeometry(new Rect(0, 0, width, height), radius, radius);
        }

        // The classic frame dims behind an open overlay and comes back when it closes.
        partial void OnOverlayShowing(UIElement overlay) => ClassicFrameChrome.Opacity = 0.42;
        partial void OnOverlayHidden(UIElement overlay) => ClassicFrameChrome.Opacity = 1;
    }
}
