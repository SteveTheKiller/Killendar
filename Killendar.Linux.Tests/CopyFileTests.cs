using System.Reflection;
using Avalonia.Controls;
using Avalonia.Input.Platform;
using Avalonia.Platform.Storage;
using Avalonia.VisualTree;
using Killendar.Controls;
using Killendar.Services;
using Xunit;

namespace Killendar.Linux.Tests
{
    /// <summary>The right-click card in the Killendars window: what it calls a file manager, and what Copy file says afterwards.</summary>
    public sealed class CopyFileTests
    {
        private const BindingFlags Inside = BindingFlags.Instance | BindingFlags.NonPublic;

        [Fact]
        public Task ACopiedKillendarIsOnTheClipboard() => WithDialog(async (dialog, file) =>
        {
            Copy(dialog);
            await RealWindow.Until(() => Said(dialog).Length > 0, "an answer to Copy file");
            Assert.Equal(string.Format(LocaleManager.Loc("Str_Kc_Copied"), file), Said(dialog));
            var copied = await dialog.Clipboard!.TryGetFileAsync();
            Assert.Equal(Path.Combine(EventStore.DataDir, file), copied?.TryGetLocalPath());
        });

        [Fact]
        public Task AFileThatIsGoneIsNotCalledCopied() => WithDialog(async (dialog, file) =>
        {
            File.Delete(Path.Combine(EventStore.DataDir, file));
            Copy(dialog);
            await SaysItFailed(dialog);
        });

        [Fact]
        public Task WithoutAClipboardNothingIsCalledCopied() => WithDialog(async (dialog, _) =>
        {
            dialog.Close();   // a closed window has no clipboard
            await RealWindow.Until(() => dialog.Clipboard == null, "the window to lose its clipboard");
            Copy(dialog);
            await SaysItFailed(dialog);
        });

        [Fact]
        public Task TheCardNamesNoWindowsProgram() => WithDialog(async (dialog, _) =>
        {
            Assert.Equal("Show in folder", LocaleManager.Loc("Str_Ctx_Reveal"));
            Assert.Equal("Put the file on the clipboard, ready to paste into a folder or an email", LocaleManager.Loc("Str_TT_CopyFile"));
            Assert.Equal("Use the folder beside Killendar", LocaleManager.Loc("Str_Menu_PortableDataFolder"));   // the storage card's hint
            var list = dialog.GetVisualDescendants().OfType<ListBox>().First();
            var card = list.ContextMenu!;
            card.Open(list);
            try
            {
                await RealWindow.Until(() => card.Bounds.Width > 0 && card.GetVisualDescendants().OfType<TextBlock>().Any(), "the card");
                RealWindow.Shoot(TopLevel.GetTopLevel(card)!, "killendars-card");
                var shown = card.GetVisualDescendants().OfType<TextBlock>().Select(t => t.Text).ToList();
                Assert.Contains("Folder", shown);
                Assert.DoesNotContain(shown, text => text?.Contains("Explorer") == true);
            }
            finally { card.Close(); }
        });

        private static async Task SaysItFailed(KillendarsDialog dialog)
        {
            await RealWindow.Until(() => Said(dialog).Length > 0, "an answer to Copy file");
            string failed = LocaleManager.Loc("Str_Kc_CopyFailed");
            Assert.StartsWith(failed[..failed.IndexOf('{')], Said(dialog));
            Assert.True(Said(dialog).Length > failed.Length - 3, "it gives no reason");
        }

        private static string Said(KillendarsDialog dialog) => Status(dialog).Text ?? "";

        private static TextBlock Status(KillendarsDialog dialog) =>
            (TextBlock)typeof(KillendarsDialog).GetField("DlgStatus", Inside | BindingFlags.Public)!.GetValue(dialog)!;

        private static void Copy(KillendarsDialog dialog) =>
            typeof(KillendarsDialog).GetMethod("CopyFileMenu_Click", Inside)!.Invoke(dialog, [dialog, new Avalonia.Interactivity.RoutedEventArgs()]);

        private static Task WithDialog(Func<KillendarsDialog, string, Task> test) => RealWindow.Run(async _ =>
        {
            string file = EventStore.CreateKillendar("Copy test");
            var dialog = new KillendarsDialog();
            try
            {
                dialog.Show();
                RealWindow.Settle();
                var list = dialog.GetVisualDescendants().OfType<ListBox>().First();
                list.SelectedItem = list.Items.OfType<ListBoxItem>().Single(i => (string?)i.Tag == file);
                RealWindow.Settle();
                Status(dialog).Text = "";   // it names the folder until something is done
                await test(dialog, file);
            }
            finally
            {
                dialog.Close();
                if (EventStore.ListKillendars().Contains(file)) EventStore.DeleteKillendar(file);
            }
        });
    }
}
