using System.Windows;
using System.Windows.Media;
using Killendar.Features.About;

namespace Killendar.Shell
{
    /// <summary>
    /// APP-OWNED: what Killendar adds to the shared About core (Shell/About.cs): Copy diagnostics,
    /// the Start with Windows and Close to tray values for App Settings (Shell/AppSettings.cs),
    /// the frame dimming behind an open overlay and the What's new card's hooks.
    /// Not compared with the kit's file of the same name, because all of it is Killendar's own.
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
#if NET48
                Clipboard.SetText(Services.Diagnostics.Build(_store));
#else
                KillerFamily.Compat.Clipboard.SetText(Services.Diagnostics.Build(_store));
#endif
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
        partial void SkipWhatsNew(ref bool skip)
        {
            skip |= App.IsDemo || !_store.IsOpen;
            HoldWhatsNew(ref skip);
        }
        /// <summary>The dock's list on Linux (Linux/DockList.cs) started the app to do something else.</summary>
        partial void HoldWhatsNew(ref bool skip);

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
                Services.ThemeManager.ThemeChanged += () => Dispatcher.BeginInvoke(new System.Action(() => { SpaceWhatsNewNotes(); ClipWhatsNewNotes(); }),
                    System.Windows.Threading.DispatcherPriority.Background);
            }
            SpaceWhatsNewNotes();
            ClipWhatsNewNotes();
        }

        private bool _whatsNewClipFollowsTheme;

        /// <summary>KillerPDF's header: it copies the title bar, whose 27px icon sits 4px down and hangs
        /// past the 29px bar into the toolbar. The card has no toolbar, so the notes pane drops to leave
        /// the same gap under the icon as over it. 98SE names the card in its caption band, so the row
        /// under it drops the icon and wordmark (WordmarkVisibility) and the pane needs no drop.</summary>
        private void SpaceWhatsNewNotes()
        {
            bool flat = Services.ThemeManager.Current == Services.Theme.SE98;
            double top = 0;
            if (!flat)
            {
                double bar = TryFindResource("TitleBarHeight") is double b ? b : 29;
                double icon = TryFindResource("TitleIconSize") is double i ? i : 27;
                double shift = TryFindResource("TitleLogoTransform") is TranslateTransform t ? t.Y : 0;
                double above = (bar - icon) / 2 + shift;
                top = System.Math.Max(0, System.Math.Round(above + icon + above - bar));
            }
            WhatsNewNotes.Margin = new Thickness(4, top, 4, 4);
            // The choice and Got it center on the whole band down to the notes, not on the bar alone.
            WhatsNewActions.Margin = new Thickness(0, 0, 0, -top);
        }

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
            WhatsNewNotesClip.Clip = new RectangleGeometry(new Rect(0, 0, width, height), radius, radius);
        }

        // The classic frame dims behind an open overlay and comes back when it closes.
        partial void OnOverlayShowing(UIElement overlay)
        {
            ClassicFrameChrome.Opacity = 0.42;
#if !NET48
            // A Linux program carries no signature inside it; the checksum is what there is to compare.
            foreach (var value in new[] { AboutPublisherBlock, AboutThumbprintBlock })
                if (value.Parent is Panel row) row.IsVisible = false;
#endif
        }
        partial void OnOverlayHidden(UIElement overlay) => ClassicFrameChrome.Opacity = 1;
    }
}
