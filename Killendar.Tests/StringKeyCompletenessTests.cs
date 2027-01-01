using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>Every Str_ key the code asks Loc() or FindResource for exists in every locale file,
    /// so no language ever shows a raw key or an English fallback. Keys built by concatenation (a prefix plus a number or name) are left
    /// out; the scan only reads whole literals, including both arms of a conditional.</summary>
    public sealed class StringKeyCompletenessTests
    {
        private static readonly string[] SkippedFolders = { "obj", "bin", "Killendar.Tests", "tests", "third_party", "killendar-landing" };

        [Fact]
        public void EveryLocKeyExistsInEveryLocale()
        {
            string root = Root();
            var keys = LocKeys(root);
            Assert.NotEmpty(keys);
            var locales = Directory.GetFiles(Path.Combine(root, "Strings"), "*.xaml");
            Assert.Equal(30, locales.Length);
            var missing = new List<string>();
            foreach (string locale in locales)
            {
                var defined = new HashSet<string>(Regex.Matches(File.ReadAllText(locale), @"x:Key=""(Str_\w+)""")
                    .Cast<Match>().Select(m => m.Groups[1].Value));
                foreach (var key in keys.Where(k => !defined.Contains(k.Key)))
                    missing.Add($"{Path.GetFileName(locale)} lacks {key.Key} ({key.Value})");
            }
            Assert.True(missing.Count == 0, string.Join(Environment.NewLine, missing));
        }

        // XAML turns a line break into a space, &#10; too, unless the text says xml:space="preserve".
        [Fact]
        public void EveryTextWithALineBreakKeepsIt()
        {
            string[] lost = Texts("Strings").Concat(Texts("Screens", "Strings"))
                .Where(t => t.Text.Value.Trim().Contains("\n") && !IsKept(t.Text))
                .Select(t => $"{t.File}: {Key(t.Text)}").ToArray();
            Assert.True(lost.Length == 0, $"{lost.Length} texts lose their line breaks:\n" + string.Join("\n", lost));
        }

        // About puts the Killer Tools link right after this text, so the space between them is in the text.
        [Fact]
        public void TheAboutSentenceHasASpaceBeforeItsLink()
        {
            var sentences = Texts("Strings").Where(t => Key(t.Text) == "Str_About_DescA").ToArray();
            Assert.Equal(30, sentences.Length);
            Assert.Empty(sentences.Where(t => !t.Text.Value.EndsWith(" ") || !IsKept(t.Text)).Select(t => t.File));
        }

        // Some names are the same word in another language (Delirium, Malaise), but no language takes all of them from English.
        [Fact]
        public void ThemeNamesAreInTheLanguageOfTheFile()
        {
            string[] themes = ["Dark", "Light", "Black", "Blood", "Greed", "Decay", "Mourning", "TrashPolka", "Exposure"];
            var names = Texts("Strings").Where(t => themes.Any(theme => Key(t.Text) == "Str_Theme_" + theme)).ToArray();
            Assert.Equal(30 * themes.Length, names.Length);
            var english = names.Where(t => t.File == "en-US.xaml").ToDictionary(t => Key(t.Text)!, t => t.Text.Value);
            Assert.Empty(names.Where(t => t.File != "en-US.xaml" && t.Text.Value == english[Key(t.Text)!]).Select(t => $"{t.File}: {t.Text.Value}"));
        }

        private static IEnumerable<(string File, XElement Text)> Texts(params string[] folder) =>
            Directory.GetFiles(Path.Combine(Root(), Path.Combine(folder)), "*.xaml")
                .SelectMany(file => XDocument.Load(file, LoadOptions.PreserveWhitespace).Root!.Elements().Select(text => (Path.GetFileName(file), text)));

        private static string? Key(XElement text) => (string?)text.Attribute(XName.Get("Key", "http://schemas.microsoft.com/winfx/2006/xaml"));

        private static bool IsKept(XElement text) => (string?)text.Attribute(XNamespace.Xml + "space") == "preserve";

        // Key to the first file that asks for it.
        private static Dictionary<string, string> LocKeys(string root)
        {
            var keys = new Dictionary<string, string>();
            foreach (string file in Directory.GetFiles(root, "*.cs", SearchOption.AllDirectories))
            {
                string relative = file.Substring(root.Length).TrimStart(Path.DirectorySeparatorChar);
                if (SkippedFolders.Any(f => relative.Split(Path.DirectorySeparatorChar).Contains(f))) continue;
                string text = File.ReadAllText(file);
                foreach (Match call in Regex.Matches(text, @"\b(?:[Ll]oc|TryFindResource|FindResource)\("))
                {
                    string argument = Argument(text, call.Index + call.Length);
                    foreach (Match literal in Regex.Matches(argument, @"(?<!\+\s*)""(Str_\w+)""(?!\s*\+)"))
                        if (!keys.ContainsKey(literal.Groups[1].Value)) keys[literal.Groups[1].Value] = relative;
                }
            }
            return keys;
        }

        // The text up to the parenthesis that closes the call opened just before start.
        private static string Argument(string text, int start)
        {
            int depth = 1;
            for (int i = start; i < text.Length; i++)
            {
                if (text[i] == '(') depth++;
                else if (text[i] == ')' && --depth == 0) return text.Substring(start, i - start);
            }
            return "";
        }

        // From this file's own path, so the check works wherever the test build lands.
        private static string Root([System.Runtime.CompilerServices.CallerFilePath] string source = "")
        {
            string root = Path.GetDirectoryName(Path.GetDirectoryName(source))!;
            if (!Directory.Exists(Path.Combine(root, "Strings")))
                throw new InvalidOperationException("Strings/ was not found beside the test project.");
            return root;
        }
    }
}
