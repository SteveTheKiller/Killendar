using System;
using System.IO;
using System.Linq;
using System.Xml.Linq;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>A button face never carries a drop shadow: no button style may put an Effect on a
    /// Border in its template, directly or through a trigger. The selected view button once did,
    /// which is the family rule broken.</summary>
    public sealed class ButtonFaceShadowTests
    {
        [Theory]
        [InlineData("Controls.xaml")]
        [InlineData("AppStyles.xaml")]
        public void NoButtonStyleShadowsItsFace(string file)
        {
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            var xaml = XDocument.Load(Path.Combine(Root(), "Controls", file));
            var offenders = xaml.Descendants().Where(e => e.Name.LocalName == "Style")
                .Where(s => ((string?)s.Attribute("TargetType") ?? "").EndsWith("Button", StringComparison.Ordinal))
                .SelectMany(style =>
                {
                    var borders = style.Descendants().Where(e => e.Name.LocalName == "Border")
                        .Select(e => (string?)e.Attribute(x + "Name")).Where(n => n != null).ToHashSet();
                    string key = (string?)style.Attribute(x + "Key") ?? "(implicit)";
                    var viaSetter = style.Descendants().Where(e => e.Name.LocalName == "Setter"
                            && (string?)e.Attribute("Property") == "Effect"
                            && borders.Contains((string?)e.Attribute("TargetName")))
                        .Select(_ => key);
                    var inline = style.Descendants().Where(e => e.Name.LocalName == "Border.Effect").Select(_ => key);
                    return viaSetter.Concat(inline);
                })
                .Distinct().ToList();
            Assert.Empty(offenders);
        }

        /// <summary>No shadow anywhere on a button: not under the face, not behind the caption, not
        /// behind an icon, and not only on hover or press. Every Button, ToggleButton, RadioButton,
        /// CheckBox and RepeatButton style is read with its triggers, so a kit sync can't bring one back.</summary>
        [Theory]
        [InlineData("Controls", "Controls.xaml")]
        [InlineData("Controls", "AppStyles.xaml")]
        [InlineData("Shell", "MainWindow.xaml")]
        public void NoButtonStyleCastsAShadowAnywhere(string folder, string file)
        {
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            var doc = XDocument.Load(Path.Combine(Root(), folder, file));
            var types = new[] { "Button", "ToggleButton", "RadioButton", "CheckBox", "RepeatButton" };
            var shadowed = doc.Descendants()
                .Where(e => e.Name.LocalName == "Style" && types.Contains(((string?)e.Attribute("TargetType") ?? "").Split(':').Last()))
                .Where(st => st.Descendants().Any(d => d.Name.LocalName is "DropShadowEffect" or "BlurEffect"
                    || d.Attributes().Any(at => ((string)at).Contains("TextStroke") || ((string)at).Contains("IconShadowOpacity"))))
                .Select(st => (string?)st.Attribute(x + "Key") ?? "(implicit)")
                .ToList();
            Assert.Empty(shadowed);
        }

        /// <summary>GI-007: every picker list selects with the same gradient as the places list,
        /// folder tree and combo items, so the file list's rows and their text never use the
        /// accent fill.</summary>
        [Fact]
        public void PickerRowsSelectWithTheSharedGradient()
        {
            XNamespace x = "http://schemas.microsoft.com/winfx/2006/xaml";
            var xaml = XDocument.Load(Path.Combine(Root(), "Controls", "Controls.xaml"));
            // The file's own styles. A template can hold a style of its own, and two templates can use one name for it.
            var styles = xaml.Root!.Elements().Where(e => e.Name.LocalName == "Style")
                .Where(s => s.Attribute(x + "Key") != null)
                .GroupBy(s => (string)s.Attribute(x + "Key")!).ToDictionary(g => g.Key, g => g.Single());
            foreach (string key in new[] { "PickerRow", "PickerGlyph", "PickerName", "PickerMeta" })
            {
                string text = styles[key].ToString();
                Assert.DoesNotContain("PrimaryFillBrush", text);
                Assert.DoesNotContain("OnPrimaryBrush", text);
            }
            string row = styles["PickerRow"].ToString();
            Assert.Contains("{DynamicResource SelectionBg}", row);
            Assert.Contains("{DynamicResource SelectionFg}", row);
        }

        /// <summary>The theme picker's accent dots are toggle button faces; hover may grow them
        /// but never puts a drop shadow under them.</summary>
        [Fact]
        public void ThemePickerDotsNeverGetAShadow()
        {
            string source = File.ReadAllText(Path.Combine(Root(), "Controls", "ThemePicker.cs"));
            Assert.DoesNotContain("DropShadowEffect", source);
        }

        private static string Root()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "Killendar.csproj"))) return dir.FullName;
            throw new InvalidOperationException("Killendar.csproj was not found above the test output.");
        }
    }
}
