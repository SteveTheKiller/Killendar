using System.Globalization;
using System.Text.RegularExpressions;
using System.Xml.Linq;
using Killendar.Services;

namespace Killendar.Screens
{
    /// <summary>The app's texts in one language: the Windows app's own, then those only a phone needs.
    /// What a language leaves out is in English.</summary>
    internal sealed partial class Words
    {
        /// <summary>The name a language is saved under (the Windows app's Locale), and its file.</summary>
        internal static readonly (string Name, string File)[] Languages =
        [
            ("EnUS", "en-US"), ("Ar", "ar"), ("Bn", "bn"), ("CsCZ", "cs-CZ"), ("De", "de-DE"), ("Es", "es"), ("FaIR", "fa-IR"), ("Fr", "fr-FR"),
            ("HeIL", "he-IL"), ("HiIN", "hi-IN"), ("HuHU", "hu-HU"), ("IdID", "id-ID"), ("ItIT", "it-IT"), ("JaJP", "ja-JP"), ("KkKZ", "kk-KZ"),
            ("KoKR", "ko-KR"), ("NbNO", "nb-NO"), ("NlNL", "nl-NL"), ("PlPL", "pl-PL"), ("PtBR", "pt-BR"), ("RuRU", "ru-RU"), ("SlSI", "sl-SI"), ("SvSE", "sv-SE"),
            ("ThTH", "th-TH"), ("TrTR", "tr-TR"), ("UkUA", "uk-UA"), ("UrPK", "ur-PK"), ("ViVN", "vi-VN"), ("ZhCN", "zh-CN"), ("ZhTW", "zh-TW"),
        ];

        private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";
        private readonly Dictionary<string, string> _texts = [];
        private readonly Dictionary<string, string> _computer = [];
        private readonly List<string> _missing = [];

        internal Words(string language)
        {
            var (name, file) = Languages.FirstOrDefault(l => l.Name == language, Languages[0]);
            (Language, Tag) = (name, file);
            foreach (string one in file == "en-US" ? [file] : new[] { "en-US", file })
            {
                Read("Strings/" + one + ".xaml", _computer);
                foreach (var (key, text) in _computer) _texts[key] = text;
                Read("PhoneStrings/" + one + ".xaml", _texts);
            }
        }

        internal string Language { get; }

        /// <summary>The language as the system knows it, such as de-DE.</summary>
        internal string Tag { get; }

        internal bool IsRightToLeft => Tag is "ar" or "he-IL" or "fa-IR" or "ur-PK";

        internal string this[string key]
        {
            get
            {
                if (Find("Str_" + key) is { } text) return text;
                if (!_missing.Contains(key)) _missing.Add(key);
                return key;
            }
        }

        /// <summary>What the Windows app says there, where a phone has words of its own.</summary>
        internal string OnAComputer(string key) => _computer.GetValueOrDefault("Str_" + key) ?? this[key];

        /// <summary>A text by its whole name, which is how the engine asks for one (UiText).</summary>
        internal string? Find(string name) => _texts.GetValueOrDefault(name);

        /// <summary>The same, and one that is missing counts as such. The shared sync core asks this way.</summary>
        internal string Whole(string name) => this[name["Str_".Length..]];

        /// <summary>What was asked for and no file has.</summary>
        internal IReadOnlyList<string> Missing => _missing;

        internal string Of(string key, params object[] values) => string.Format(CultureInfo.InvariantCulture, this[key], values);

        /// <summary>A tool's name without the desktop's shortcut and whatever explains the mouse after it:
        /// "Duplicate (Ctrl+D)" is "Duplicate".</summary>
        internal string Name(string key) => Regex.Replace(this[key], @"\s*[(（].*$", "", RegexOptions.Singleline);

        /// <summary>What a language calls itself.</summary>
        internal static string NameOf(string file)
        {
            string name = CultureInfo.GetCultureInfo(file).NativeName;
            return name.Length == 0 ? file : char.ToUpper(name[0], CultureInfo.GetCultureInfo(file)) + name[1..];
        }

        /// <summary>The language to start in: the phone's own, or English.</summary>
        internal static string For(CultureInfo culture)
        {
            string two = culture.TwoLetterISOLanguageName;
            if (two == "zh")
                return culture.Name.Contains("Hant", StringComparison.OrdinalIgnoreCase) || culture.Name.EndsWith("-TW", StringComparison.OrdinalIgnoreCase)
                    || culture.Name.EndsWith("-HK", StringComparison.OrdinalIgnoreCase) || culture.Name.EndsWith("-MO", StringComparison.OrdinalIgnoreCase) ? "ZhTW" : "ZhCN";
            two = two switch { "iw" => "he", "in" => "id", "no" or "nn" => "nb", _ => two };   // older codes some systems still report
            return Languages.FirstOrDefault(l => l.File.Split('-')[0] == two, Languages[0]).Name;
        }

        private static void Read(string file, Dictionary<string, string> to)
        {
            using var stream = typeof(Words).Assembly.GetManifestResourceStream(file);
            if (stream == null) return;
            foreach (var element in XDocument.Load(stream, LoadOptions.PreserveWhitespace).Root!.Elements())
            {
                if ((string?)element.Attribute(X + "Key") is not { } key || element.Name.LocalName != "String") continue;
                bool whole = (string?)element.Attribute(XNamespace.Xml + "space") == "preserve";
                string text = whole ? element.Value : Regex.Replace(element.Value.Trim(), @"[ \t\r\n]*\r?\n[ \t\r\n]*", " ");
                to[key] = string.Join('\n', text.Split('\n').Select(Ended));
            }
        }

        /// <summary>
        /// Avalonia puts the sign that ends a right-to-left line on the right of a name or a number that's filled in. A mark in front of
        /// it that nobody sees brings it to the left. The Linux app does the same (Ended in Linux/Kit/Compat/SystemWindows.cs).
        /// </summary>
        private static string Ended(string line)
        {
            int end = line.TrimEnd('.', '\u2026', ':', ';', ',', '!', '?', '"', '\'', '\u201D', '\u2019', '\u00BB').Length, last = end - 1;
            while (last >= 0 && line[last] != '}' && char.IsPunctuation(line[last])) last--;
            return last >= 0 && end < line.Length && (line[last] == '}' || char.IsAsciiLetterOrDigit(line[last])) && RightToLeft().IsMatch(line) ? line.Insert(end, "\u200F") : line;
        }
        /// <summary>A Hebrew or Arabic letter, or the mark that stands for one.</summary>
        [GeneratedRegex("[\u0590-\u08FF\u200F\uFB1D-\uFDFF\uFE70-\uFEFC]")]
        private static partial Regex RightToLeft();

        /// <summary>
        /// A date, a time or a size without a Hebrew or Arabic letter, such as 2026-12-30 or 4:26 AM. In a right-to-left text its parts
        /// would change places, so two signs that nobody sees keep it in one piece.
        /// </summary>
        internal string InOrder(string text) => IsRightToLeft && !RightToLeft().IsMatch(text) ? "\u2066" + text + "\u2069" : text;

        /// <summary>A date in the chosen style, inside of a text.</summary>
        internal string Day(DateTime day) => InOrder(DateFormatManager.Format(day));

        /// <summary>The same with the time. An Arabic one follows the date from right to left, and an English one stays in one piece with it.</summary>
        internal string DayAndTime(DateTime at)
        {
            string time = DateFormatManager.Time(at);
            return RightToLeft().IsMatch(time) ? Day(at) + " " + time : InOrder(DateFormatManager.Format(at) + " " + time);
        }
    }
}
