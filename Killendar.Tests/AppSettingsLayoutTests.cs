using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>App Settings holds every app-wide choice and the About card keeps only who made the
    /// app, its signature, the update button and Copy diagnostics. These read the XAML and source
    /// only, so no window opens.</summary>
    public sealed class AppSettingsLayoutTests
    {
        private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

        private static readonly string[] MovedFromAbout =
        {
            "AboutStartupUpdateCheck", "AboutStartWithWindows", "AboutWhatsNewCheck",
            "AboutShowShortcutsInMenus", "PhotonLookupToggle", "AboutCloseToTray",
        };

        [Fact]
        public void AboutCarriesNoAppWideSettings()
        {
            var xaml = XDocument.Load(Path.Combine(Root(), "Shell", "MainWindow.xaml"));
            var about = Assert.Single(xaml.Descendants(), e => (string?)e.Attribute(X + "Name") == "AboutOverlay");
            foreach (string name in MovedFromAbout)
                Assert.DoesNotContain(xaml.Descendants(), e => (string?)e.Attribute(X + "Name") == name);
            Assert.DoesNotContain(about.Descendants(), e => e.Name.LocalName == "CheckBox");
            Assert.Contains(about.Descendants(), e => (string?)e.Attribute("Click") == "AboutDiagnostics_Click");
            Assert.Contains(about.Descendants(), e => (string?)e.Attribute(X + "Name") == "AboutUpdateButton");
        }

        [Fact]
        public void EverySettingIsInTheWindow()
        {
            var xaml = XDocument.Load(Path.Combine(Root(), "Controls", "AppSettingsDialog.xaml"));
            string[] boxes = { "StartupUpdateCheckBox", "StartWithWindowsBox", "WhatsNewBox",
                "CloseToTrayBox", "ShowShortcutsBox", "PhotonLookupBox", "AnimationsBox" };
            foreach (string name in boxes)
            {
                var box = Assert.Single(xaml.Descendants(), e => (string?)e.Attribute(X + "Name") == name);
                Assert.Equal("CheckBox", box.Name.LocalName);
            }
            var close = Assert.Single(xaml.Descendants(), e => (string?)e.Attribute(X + "Name") == "CloseButton");
            Assert.Equal("True", (string?)close.Attribute("IsCancel"));
            Assert.Equal("Right", (string?)close.Attribute("HorizontalAlignment"));
        }

        [Fact]
        public void TheWindowFollowsTheDialogSpacing()
        {
            var xaml = XDocument.Load(Path.Combine(Root(), "Controls", "AppSettingsDialog.xaml"));
            Assert.Contains(xaml.Descendants(), e => e.Name.LocalName == "StackPanel"
                && (string?)e.Attribute("Margin") == "8,8,8,8");
            var columns = xaml.Descendants().Where(e => e.Name.LocalName == "ColumnDefinition")
                .Select(e => (string?)e.Attribute("Width")).ToArray();
            Assert.Equal(new[] { "*", "16", "*" }, columns);
            // A plain window: no boxes around the settings.
            Assert.DoesNotContain(xaml.Descendants(), e => e.Name.LocalName == "Style"
                && (string?)e.Attribute(X + "Key") == "SettingsBox");
            var heading = Assert.Single(xaml.Descendants(), e => e.Name.LocalName == "Style"
                && (string?)e.Attribute(X + "Key") == "SettingsHeading");
            Assert.Contains(heading.Elements(), s => (string?)s.Attribute("Property") == "Margin" && (string?)s.Attribute("Value") == "0,0,0,6");
            // Every option is a SettingsCheck row, the ThemeCheck row that lights up under the pointer;
            // its own padding spaces the rows.
            var check = Assert.Single(xaml.Descendants(), e => e.Name.LocalName == "Style"
                && (string?)e.Attribute(X + "Key") == "SettingsCheck");
            Assert.Equal("{StaticResource ThemeCheck}", (string?)check.Attribute("BasedOn"));
            var rows = xaml.Descendants().Where(e => e.Name.LocalName == "CheckBox").ToArray();
            Assert.Equal(7, rows.Length);
            Assert.All(rows, r => Assert.Equal("{StaticResource SettingsCheck}", (string?)r.Attribute("Style")));
            Assert.All(rows, r => Assert.Null(r.Attribute("Margin")));
            // Behavior is the left column; Close sits at the foot of the Startup column.
            var headings = xaml.Descendants().Where(e => (string?)e.Attribute("Style") == "{StaticResource SettingsHeading}").ToArray();
            Assert.Equal("{DynamicResource Str_Settings_Behavior}", (string?)headings[0].Attribute("Text"));
            var close = Assert.Single(xaml.Descendants(), e => (string?)e.Attribute(X + "Name") == "CloseButton");
            Assert.Equal("Bottom", (string?)close.Attribute("DockPanel.Dock"));
            Assert.Equal("2", (string?)close.Parent!.Attribute("Grid.Column"));
        }

        [Fact]
        public void TheGearSitsDirectlyBelowTheme()
        {
            var xaml = XDocument.Load(Path.Combine(Root(), "Shell", "MainWindow.xaml"));
            var theme = Assert.Single(xaml.Descendants(), e => (string?)e.Attribute(X + "Name") == "ThemeButton");
            var gear = theme.ElementsAfterSelf().First();
            Assert.Equal("SettingsButton", (string?)gear.Attribute(X + "Name"));
            Assert.Equal("SettingsButton_Click", (string?)gear.Attribute("Click"));
            Assert.Equal("&#xE713;", ContentAttribute(Path.Combine(Root(), "Shell", "MainWindow.xaml"), "SettingsButton"));
            Assert.Equal((string?)theme.Attribute("Style"), (string?)gear.Attribute("Style"));
            Assert.False(gear.ElementsAfterSelf().Any(), "The gear is the last rail button.");

            string code = File.ReadAllText(Path.Combine(Root(), "Shell", "MainWindow.xaml.cs"));
            Assert.Contains("{ SettingsButton, ThemeButton,", code, StringComparison.Ordinal);
        }

        [Fact]
        public void CtrlCommaOpensTheWindowAndIsListed()
        {
            string shortcuts = File.ReadAllText(Path.Combine(Root(), "Shell", "Shortcuts.cs"));
            Assert.Contains("case Key.OemComma: ShowAppSettings();", shortcuts, StringComparison.Ordinal);
            Assert.Contains("if (ctrlShortcut && e.Key == Key.OemComma)", shortcuts, StringComparison.Ordinal);

            string overlay = File.ReadAllText(Path.Combine(Root(), "Shell", "ShortcutsOverlay.cs"));
            Assert.Contains("new(\"Ctrl+,\",   \"Str_Settings_Title\"", overlay, StringComparison.Ordinal);
            Assert.Contains("SettingsButton.ToolTip = WithShortcut(Loc(\"Str_Settings_Title\"), \"Str_Settings_Title\");", overlay, StringComparison.Ordinal);
        }

        [Fact]
        public void EveryBoxIsWiredToItsSetting()
        {
            string code = File.ReadAllText(Path.Combine(Root(), "Shell", "AppSettings.cs"));
            foreach (string line in new[]
            {
                "Bind(dlg.StartupUpdateCheckBox, AboutStartupUpdateCheck);",
                "Bind(dlg.WhatsNewBox, AboutWhatsNewCheck);",
                "Bind(dlg.PhotonLookupBox, PhotonLookupToggle);",
                "dlg.StartupUpdateCheckBox.Click += AboutStartupUpdateCheck_Click;",
                "dlg.WhatsNewBox.Click += AboutWhatsNewCheck_Click;",
                "_about.SetStartWithWindows(dlg.StartWithWindowsBox.IsChecked == true)",
                "_about.SetCloseToTray(dlg.CloseToTrayBox.IsChecked == true)",
                "AnimationSwitch.On = dlg.AnimationsBox.IsChecked == true",
            })
                Assert.Contains(line, code, StringComparison.Ordinal);

            string dialog = File.ReadAllText(Path.Combine(Root(), "Controls", "AppSettingsDialog.xaml"));
            Assert.Contains("Source={x:Static kl:ShortcutHints.Current}, Path=Enabled, Mode=TwoWay", dialog, StringComparison.Ordinal);
            string title = File.ReadAllText(Path.Combine(Root(), "Controls", "AppSettingsDialog.xaml.cs"));
            Assert.Contains("AppInfo.DisplayName + \" - \" + Loc(\"Str_Settings_Title\")", title, StringComparison.Ordinal);
        }

        [Fact]
        public void EveryLanguageHasTheSettingsStrings()
        {
            string[] keys = { "Str_Settings_Title", "Str_Settings_Startup", "Str_Settings_Behavior", "Str_Settings_Animations" };
            var files = Directory.GetFiles(Path.Combine(Root(), "Strings"), "*.xaml");
            Assert.NotEmpty(files);
            foreach (string file in files)
            {
                var doc = XDocument.Load(file);
                foreach (string key in keys)
                {
                    var entry = doc.Descendants().SingleOrDefault(e => (string?)e.Attribute(X + "Key") == key);
                    Assert.True(entry != null, $"{Path.GetFileName(file)} lacks {key}");
                    Assert.False(string.IsNullOrWhiteSpace(entry!.Value), $"{Path.GetFileName(file)} has an empty {key}");
                }
            }
        }

        /// <summary>XDocument turns the glyph entity into its character, so the raw text is read
        /// for the one attribute where the entity itself is what matters.</summary>
        private static string ContentAttribute(string path, string name)
        {
            string text = File.ReadAllText(path);
            int at = text.IndexOf($"x:Name=\"{name}\"", StringComparison.Ordinal);
            Assert.True(at >= 0, $"{name} is missing");
            int start = text.IndexOf("Content=\"", at, StringComparison.Ordinal) + "Content=\"".Length;
            return text.Substring(start, text.IndexOf('"', start) - start);
        }

        private static string Root([CallerFilePath] string here = "")
            => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, ".."));
    }
}
