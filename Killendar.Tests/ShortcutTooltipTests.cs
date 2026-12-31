using Killendar.Shell;
using Xunit;

namespace Killendar.Tests
{
    public sealed class ShortcutTooltipTests
    {
        [Theory]
        [InlineData("Str_KS_Import", "Ctrl+I")]
        [InlineData("Str_KS_Today", "T")]
        [InlineData("Str_KS_Month", "M or 1")]
        [InlineData("Str_KS_New", "N / Ctrl+N")]
        [InlineData("Str_KS_DeleteAppt", "Ctrl+Delete")]
        // The ones every Killer app shares.
        [InlineData("Str_TT_Theme", "Alt+Shift+K")]
        [InlineData("Str_TT_Language", "Alt+Shift+J")]
        [InlineData("Str_Tray_Exit", "Ctrl+Q")]
        [InlineData("Str_KS_SidebarSide", "Alt+Shift+Left / Right")]
        [InlineData("Str_KS_Redo", "Ctrl+Y / Ctrl+Shift+Z")]
        [InlineData("Str_Sync_Title", "Alt+Shift+Y")]
        [InlineData("Str_KS_ReleaseNotes", "Shift+F12")]
        [InlineData("Str_KS_Lock", "Ctrl+L / Ctrl+Shift+U")]
        public void KeysComeFromTheShortcutTable(string labelKey, string keys)
        {
            Assert.Equal(keys, MainWindow.ShortcutKeys(labelKey));
        }

        [Fact]
        public void UnboundActionHasNoKeys()
        {
            Assert.Null(MainWindow.ShortcutKeys("Str_KS_NotABinding"));
            Assert.Equal("Categories", MainWindow.WithShortcut("Categories", "Str_KS_NotABinding"));
        }

        [Fact]
        public void TooltipEndsWithTheKeysInParentheses()
        {
            // An invisible marker sits before the bracket, so hiding hints works in any language.
            Assert.Equal("Import ​(Ctrl+I)", MainWindow.WithShortcut("Import", "Str_KS_Import"));
        }

        [Fact]
        public void HiddenHintsDropSingleKeyAndTranslatedSuffixes()
        {
            var converter = new KillerFamily.Layout.TooltipTextConverter();
            bool was = KillerFamily.Layout.ShortcutHints.Current.Enabled;
            try
            {
                KillerFamily.Layout.ShortcutHints.Current.Enabled = false;
                foreach (var (text, bare) in new[] { (KillerFamily.Layout.ShortcutHints.WithHint("Today", "T"), "Today"),
                                                     (KillerFamily.Layout.ShortcutHints.WithHint("Duplizieren", "Strg+D"), "Duplizieren") })
                    Assert.Equal(bare, converter.Convert(text, typeof(object), null!, System.Globalization.CultureInfo.InvariantCulture));
            }
            finally { KillerFamily.Layout.ShortcutHints.Current.Enabled = was; }
        }
    }
}
