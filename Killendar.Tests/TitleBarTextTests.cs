using System;
using System.IO;
using System.Linq;
using System.Runtime.CompilerServices;
using System.Xml.Linq;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>Title bar text draws with Ideal formatting and ClearType. Under the window's Display formatting,
    /// or under an Effect, Killer Sans draws thinner or in grayscale and reads as another font. A dialog's
    /// subtitle has the face, size and brush of KillerPDF's file name. The dialog subtitle used to sit
    /// inside the beveled wordmark, and Bevel is an Effect, so it now has its own TextBlock.</summary>
    public sealed class TitleBarTextTests
    {
        private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

        private static string Root([CallerFilePath] string here = "")
            => Path.GetFullPath(Path.Combine(Path.GetDirectoryName(here)!, ".."));

        private static XElement Named(XDocument document, string name)
            => document.Descendants().Single(e => (string?)e.Attribute(X + "Name") == name);

        private static void AssertFileNameFace(XElement text)
        {
            Assert.Equal("{DynamicResource FileNameFont}", (string?)text.Attribute("FontFamily"));
            Assert.Equal("{DynamicResource FileNameFontSize}", (string?)text.Attribute("FontSize"));
            Assert.Equal("{DynamicResource FilenameBrush}", (string?)text.Attribute("Foreground"));
        }

        private static void AssertClearType(XElement text)
        {
            Assert.Equal("Ideal", (string?)text.Attribute("TextOptions.TextFormattingMode"));
            Assert.Equal("ClearType", (string?)text.Attribute("TextOptions.TextRenderingMode"));
            Assert.Equal("Enabled", (string?)text.Attribute("RenderOptions.ClearTypeHint"));
            foreach (var element in text.AncestorsAndSelf())
            {
                Assert.Null(element.Attribute("Effect"));
                Assert.DoesNotContain(element.Elements(), e => e.Name.LocalName.EndsWith(".Effect", StringComparison.Ordinal));
                Assert.DoesNotContain(element.Attributes(), a => a.Name.LocalName == "Bevel.Enabled");
            }
        }

        /// <summary>The open Killendar's name is as large as the names on the view tabs, and in 98SE as its caption's text.</summary>
        [Fact]
        public void TheKillendarNameIsAsLargeAsTheTabNamesWithClearType()
        {
            var label = Named(XDocument.Load(Path.Combine(Root(), "Shell", "MainWindow.xaml")), "TitleKillendarLabel");

            Assert.Equal("{DynamicResource TitleNameFont}", (string?)label.Attribute("FontFamily"));
            Assert.Equal("{DynamicResource TitleNameFontSize}", (string?)label.Attribute("FontSize"));
            Assert.Null(label.Attribute("RenderTransform"));
            AssertClearType(label);

            var manager = File.ReadAllText(Path.Combine(Root(), "Services", "ThemeManager.cs"));
            Assert.Contains("SetIfAbsent(\"TitleNameFontSize\", flatTitle ? combined[\"FileNameFontSize\"] : 12.0);", manager);
        }

        /// <summary>The Killendars icon and the open Killendar's name are one button, in one color that follows its
        /// hover and press, so neither sets its own.</summary>
        [Fact]
        public void TheKillendarNameAndIconAreOneButton()
        {
            var window = XDocument.Load(Path.Combine(Root(), "Shell", "MainWindow.xaml"));
            var button = Named(window, "KillendarsButton");
            var parts = button.Elements().Single().Elements().ToList();

            Assert.Equal("{StaticResource TitleNameButton}", (string?)button.Attribute("Style"));
            Assert.Equal(2, parts.Count);
            Assert.Equal("CutIcon", parts[0].Name.LocalName);
            Assert.Equal("Glyph", parts[0].Elements().Single().Name.LocalName);
            Assert.Same(Named(window, "TitleKillendarLabel"), parts[1]);
            Assert.All(parts, part => Assert.Null(part.Attribute("Foreground")));
        }

        /// <summary>KillerPDF 1.9.7's title block on its 29px bar: logo margin 4,0 with a 3px logo shift,
        /// file name margin 16,3 and a 1px drop, so title text sits on the wordmark's baseline. Nothing
        /// else may set those keys; Killendar's own 0 shift and 4,4 logo were drift. The title row, the
        /// drag band and the card gutter follow the same bar, or the row stays 32 and the toolbar drops.</summary>
        [Fact]
        public void TheTitleBlockIsKillerPdfsWithNoOverrides()
        {
            var root = Root();
            var manager = File.ReadAllText(Path.Combine(root, "Services", "ThemeManager.cs"));
            Assert.Contains("SetIfAbsent(\"TitleBarHeight\", 29.0);", manager);
            Assert.Contains("? combined[\"TitleBarPadding\"] : new Thickness(4, 0, 0, 0));", manager);
            Assert.Contains("new TranslateTransform(0, captionLogo ? 0 : 3);", manager);
            Assert.Contains("new TranslateTransform(0, flatTitle ? 0 : 1);", manager);
            Assert.Contains("SetIfAbsent(\"FileNameMargin\", new Thickness(flatTitle ? 16 : 8, flatTitle ? 0 : 3, 12, 0));", manager);

            var window = XDocument.Load(Path.Combine(root, "Shell", "MainWindow.xaml"));
            Assert.Equal("{DynamicResource TitleLogoTransform}", (string?)Named(window, "LogoBar").Attribute("RenderTransform"));
            var defaults = XDocument.Load(Path.Combine(root, "Themes", "App", "Defaults.xaml"));
            string Key(string key) => defaults.Root!.Elements().Single(e => (string?)e.Attribute(X + "Key") == key).Value;
            Assert.Equal("29", Key("TitleBarGridLength"));
            Assert.Equal("0,0,4,0", Key("ContentPaneMargin"));
            Assert.Contains("chrome.CaptionHeight = Math.Max(0, frame + _titleBarHeight - chrome.ResizeBorderThickness.Top);", File.ReadAllText(Path.Combine(root, "Shell", "Chrome.Extras.cs")));
            foreach (var theme in Directory.GetFiles(Path.Combine(root, "Themes"), "*.xaml"))
            {
                var bar = System.Text.RegularExpressions.Regex.Match(File.ReadAllText(theme), "x:Key=\"TitleBarHeight\"[^>]*>([0-9.]+)<");
                if (bar.Success && !theme.EndsWith("98SE.xaml", StringComparison.Ordinal))
                    Assert.True(bar.Groups[1].Value == "29", theme + " sets TitleBarHeight " + bar.Groups[1].Value);
            }

            var others = Directory.GetFiles(Path.Combine(root, "Themes"), "*.xaml", SearchOption.AllDirectories)
                .Concat(Directory.GetFiles(Path.Combine(root, "Services"), "*.cs"))
                .Where(f => !f.EndsWith("ThemeManager.cs", StringComparison.Ordinal));
            foreach (var file in others)
            {
                var text = File.ReadAllText(file);
                foreach (var key in new[] { "FileNameTransform", "FileNameMargin" })
                    Assert.False(text.Contains("\"" + key + "\""), file + " sets " + key);
                if (!file.EndsWith("98SE.xaml", StringComparison.Ordinal))
                    Assert.False(text.Contains("\"TitleLogoMargin\""), file + " sets TitleLogoMargin");
            }
        }

        [Fact]
        public void TheDialogSubtitleDrawsLikeTheFileNameOutsideTheBevel()
        {
            var document = XDocument.Load(Path.Combine(Root(), "Controls", "DialogTitleBar.xaml"));
            foreach (var shadow in new[] { "Sub0", "Sub1" })
            {
                var run = Named(document, shadow);
                Assert.Equal("{DynamicResource FileNameFont}", (string?)run.Attribute("FontFamily"));
                Assert.Equal("{DynamicResource FileNameFontSize}", (string?)run.Attribute("FontSize"));
            }

            var sub = Named(document, "Sub2");
            AssertFileNameFace(sub);

            var block = sub.Parent!;
            AssertClearType(block);
            Assert.All(block.Elements().Where(e => e != sub), run => Assert.Equal("Transparent", (string?)run.Attribute("Foreground")));
            Assert.Equal(new[] { "WordLead3", "WordAccent3", "Sub2" }, block.Elements().Select(e => (string?)e.Attribute(X + "Name")));

            var code = File.ReadAllText(Path.Combine(Root(), "Controls", "DialogTitleBar.xaml.cs"));
            Assert.Contains("WordLead0, WordLead1, WordLead2, WordLead3", code);
            Assert.Contains("WordAccent0, WordAccent1, WordAccent2, WordAccent3", code);
        }
    }
}
