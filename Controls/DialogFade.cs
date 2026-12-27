using System.Windows;

namespace Killendar.Controls
{
    /// <summary>How Killendar's own dialogs leave. The shared ones (ConfirmDialog, SyncDialog, FileDialog) fade by themselves.</summary>
    internal static class DialogFade
    {
        /// <summary>The dialog fades out when it closes. Its answer is settled by then, so no key or click reaches it anymore.
        /// Call it from the constructor.</summary>
        internal static void Attach(Window dialog)
        {
            bool leaving = false;
            dialog.Closing += (_, e) =>
            {
                if (e.Cancel || !Anim.FadeOutAndClose(dialog, ref leaving)) return;
                e.Cancel = true;
                if (dialog.Content is UIElement page) page.IsHitTestVisible = false;
            };
            dialog.PreviewKeyDown += (_, e) => { if (leaving) e.Handled = true; };
        }

        /// <summary>Closes a window without its fade, for when what it shows has to be gone now.</summary>
        internal static void CloseAtOnce(Window window)
        {
            // A window that can't be seen has nothing to fade (Anim.FadeOutAndClose).
            window.BeginAnimation(UIElement.OpacityProperty, null);
            window.Opacity = 0;
            window.Close();
        }
    }
}
