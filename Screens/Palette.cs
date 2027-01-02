using System.Globalization;
using System.Xml.Linq;
using Avalonia;
using Avalonia.Media;
using Avalonia.Media.Immutable;

namespace Killendar.Screens
{
    /// <summary>The colors of one of the Windows app's themes, read from its own .xaml files. A brush is
    /// asked for by the name it has there.</summary>
    internal sealed class Palette
    {
        /// <summary>In the order of the Windows app's list.</summary>
        internal static readonly string[] Themes =
            ["Dark", "Light", "Black", "98SE", "TrashPolka", "Exposure", "Bruised", "Mourning", "Delirium", "Sepulchre", "Decay"];

        internal static readonly string[] Accents = ["Red", "Orange", "Yellow", "Green", "Teal", "Blue", "Purple", "Magenta"];

        private static readonly XNamespace X = "http://schemas.microsoft.com/winfx/2006/xaml";

        private readonly Dictionary<string, IImmutableBrush> _brushes = [];

        internal Palette(string theme, string accent) : this(theme, accent, false) { }

        private Palette(string theme, string accent, bool isPane)
        {
            Theme = Themes.Contains(theme) ? theme : "Dark";
            Read("Themes/" + Theme + ".xaml");
            Accent = HasAccents(Theme) && Accents.Contains(accent) ? accent : BuiltInAccent(Theme);
            if (HasAccents(Theme)) Read($"{(isPane ? "Panes" : "Accents")}/{Theme}/{Accent}.xaml");   // the built-in accent has no file of its own
            // Killendar's own values over the family's, in the order of the Windows app (Services/AppTheme.cs).
            Read($"App/{Theme}.xaml");
            if (HasAccents(Theme)) Read($"App/Accents/{Theme}/{Accent}.xaml");
            Derive();
        }

        // What the Windows app works out from the theme's colors (AppDerivedTokens in Services/AppTheme.cs).
        private void Derive()
        {
            bool se98 = Theme == "98SE";
            void Set(string name, Color color) => _brushes[name] = new ImmutableSolidColorBrush(color);
            static Color Each(Color of, Func<byte, double> channel) =>
                Avalonia.Media.Color.FromRgb((byte)channel(of.R), (byte)channel(of.G), (byte)channel(of.B));
            if (!_brushes.ContainsKey("InputFieldBrush")) Set("InputFieldBrush", Color("SurfaceBrush"));
            if (se98) Set("ChipBrush", Each(Color("PrimaryBrush"), v => 255 * 0.84 + v * 0.16));
            else if (!_brushes.ContainsKey("ChipBrush")) Set("ChipBrush", Color("RowHoverBrush"));
            Set("CalendarWeekendBrush", new Color((byte)(se98 ? 24 : 56), 0, 0, 0));
            Set("CalendarOutsideMonthBrush", Each(Color("PaneBrush"), v => v * (se98 ? 0.48 : 0.38)));
            // The Windows app dims these dates until some themes hide them. Here they can be tapped, so they stay readable.
            var outside = Color("CalendarOutsideMonthBrush");
            var faint = Color("DimTextBrush");
            for (double part = 0.5; Contrast(faint, outside) < 3 && part <= 1; part += 0.1) faint = Mix(outside, On(outside), part);
            Set("OutsideMonthTextBrush", faint);
            Set("PeriodLabelBrush",Color(Theme == "TrashPolka" ? "TextBrush" : "AccentLogo"));
            if (se98) return;
            // The card behind a month, and the stroke behind the current one's name (TabStroke in Controls/ButtonColors.cs).
            var page = Color("PaneBrush");
            double luma = 0.299 * page.R + 0.587 * page.G + 0.114 * page.B;
            // Exposure's card is the kit's: nearly black with a hint of the accent (FilmMotif in Services/ThemeManager.cs).
            Set("MonthCardBrush", luma > 128 ? Mix(page, Colors.White, 0.75) : Theme == "Exposure" ? Mix(Colors.Black, Color("SurfaceBrush"), 0.22) : Each(page, v => v * (luma < 32 ? 0 : 0.62)));
            Set("DayHeadBrush", Mix(page, Colors.White, luma > 128 ? 0.75 : 0.12));   // the piece behind a day's name
            // Today's number is the accent, lighter only where it would read worse on the piece than on the page.
            Color accent = Color("PrimaryBrush"), today = accent, piece = Color("DayHeadBrush");
            for (double part = 0.05; Contrast(today, piece) < Math.Min(3, Contrast(accent, page)) && part < 1; part += 0.05) today = Mix(accent, On(piece), part);
            Set("DayHeadTodayBrush", today);
            if (_brushes.ContainsKey("TabMarkerBrush"))   // Exposure names its paper and the letters on it
            {
                Set("TabMarkerTextBrush", Color("TabMarkerLetterBrush"));
                return;
            }
            var stroke = Color(HasInk ? "MarkerBrush" : _brushes.ContainsKey("HeadingMarkerBrush") ? "HeadingMarkerBrush" : "PrimaryBrush");
            Set("TabMarkerBrush", stroke);
            Set("TabMarkerTextBrush", HasInk ? Color("TextBrush") : Contrast(Colors.Black, stroke) >= Contrast(Colors.White, stroke) ? Colors.Black : Colors.White);
        }

        /// <summary>Whether what lies on the page is cut from paper: in every theme but 98SE.</summary>
        internal bool IsCut => Theme != "98SE";

        internal string Theme { get; }
        internal string Accent { get; }

        /// <summary>The colors of everything on a pane, the app's main page. A theme whose panes have colors of their own says so
        /// in the file of its accent, and every other one has the same colors there.</summary>
        internal Palette Pane => _pane ??= _hasPane ? new(Theme, Accent, true) : this;
        private Palette? _pane;
        private bool _hasPane;

        /// <summary>How strong the film grain is. 98SE has none, and Black only its bright specks.</summary>
        internal double GrainOpacity { get; private set; }
        internal bool GrainHighlightsOnly { get; private set; }

        internal static bool HasAccents(string theme) => theme != "Decay";

        private static string BuiltInAccent(string theme) => theme switch { "TrashPolka" or "Bruised" or "Delirium" => "Red", "Exposure" => "Orange", "Sepulchre" => "Teal", "Mourning" => "Purple", _ => "Green" };

        /// <summary>What the Windows app starts with before anything is chosen (Services/AppTheme.cs).</summary>
        internal static string FirstAccent(string theme) => theme switch { "Dark" or "Black" => "Red", "98SE" => "Blue", _ => BuiltInAccent(theme) };

        /// <summary>Where the accent of a theme is kept: each family of themes remembers its own.</summary>
        internal static string AccentSetting(string theme) => theme + "Accent";

        // Three colors of Bruised and two of Delirium were themes of their own once.
        private static (string Theme, string Color)? Old(string? theme) => theme switch
        {
            "Blood" => ("Bruised", "Red"), "Greed" => ("Bruised", "Green"), "Cyanotic" => ("Bruised", "Blue"),
            "Malaise" => ("Delirium", "Teal"), "Ectoplasm" => ("Delirium", "Purple"), _ => null,
        };

        /// <summary>A saved theme or accent. An old theme is the one it belongs to now, in its color, each time it's read.</summary>
        internal static string? Saved(string setting)
        {
            string? theme = Settings.Get("Theme");
            if (Old(theme) is not { } old) return setting == "Theme" ? theme : Settings.Get(setting);
            return setting == "Theme" ? old.Theme : setting == AccentSetting(old.Theme) ? old.Color : Settings.Get(setting);
        }

        /// <summary>Saves a theme or accent. Before an old theme's name is gone, its color is saved for the theme it belongs to now.</summary>
        internal static void Save(string setting, string value)
        {
            var was = Old(Settings.Get("Theme"));
            if (setting == "Theme" && was is { } before) Settings.Set(AccentSetting(before.Theme), before.Color);
            Settings.Set(setting, value);
            if (was is { } old && setting == AccentSetting(old.Theme)) Settings.Set("Theme", old.Theme);
        }

        internal IBrush this[string name] => Brush(name);

        /// <summary>Whether the theme names that color.</summary>
        internal bool Has(string name) => _brushes.ContainsKey(name);

        internal Color Color(string name) => Brush(name) switch
        {
            ISolidColorBrush solid => solid.Color,
            IGradientBrush { GradientStops.Count: > 0 } ramp => ramp.GradientStops[0].Color,
            _ => Colors.Gray,
        };

        /// <summary>One plain color, also where the theme has a gradient for a whole window.</summary>
        internal IBrush Flat(string name) => new ImmutableSolidColorBrush(Color(name));

        /// <summary>Whether the theme writes its accents in highlighter ink, as Light does: things are filled with the ink, and
        /// thin things and words are dark.</summary>
        internal bool HasInk => _brushes.ContainsKey("MarkerBrush");

        /// <summary>The accent where it fills something, and what is behind OnPrimaryBrush.</summary>
        internal IBrush Fill => Brush(HasInk ? "AccentFillBrush" : "PrimaryBrush");
        internal Color FillColor => Color(HasInk ? "AccentFillBrush" : "PrimaryBrush");

        /// <summary>The red words are in, on a pane.</summary>
        internal Color DangerWords => _brushes.ContainsKey("DangerRed") ? Color("DangerRed") : Avalonia.Media.Color.FromRgb(0xE0, 0x44, 0x44);

        internal bool IsDark => Luminance(Color("PaneBrush")) < 0.4;

        /// <summary>Black or white, whichever can be read on a color.</summary>
        internal static Color On(Color ground) => Contrast(ground, Ink) >= Contrast(ground, Colors.White) ? Ink : Colors.White;

        private static readonly Color Ink = Avalonia.Media.Color.FromRgb(0x11, 0x11, 0x11);

        internal static Color Mix(Color from, Color to, double part)
        {
            byte One(byte a, byte b) => (byte)Math.Round(a + (b - a) * part);
            return Avalonia.Media.Color.FromRgb(One(from.R, to.R), One(from.G, to.G), One(from.B, to.B));
        }

        internal static double Luminance(Color c)
        {
            static double One(byte v) { double s = v / 255.0; return s <= 0.04045 ? s / 12.92 : Math.Pow((s + 0.055) / 1.055, 2.4); }
            return 0.2126 * One(c.R) + 0.7152 * One(c.G) + 0.0722 * One(c.B);
        }

        internal static double Contrast(Color a, Color b)
        {
            double x = Luminance(a) + 0.05, y = Luminance(b) + 0.05;
            return Math.Max(x, y) / Math.Min(x, y);
        }

        private IImmutableBrush Brush(string name) =>
            _brushes.TryGetValue(name, out var brush) ? brush : throw new KeyNotFoundException(Theme + " has no " + name);

        private void Read(string file)
        {
            using var stream = typeof(Palette).Assembly.GetManifestResourceStream(file);
            if (stream == null) return;
            foreach (var element in XDocument.Load(stream).Root!.Elements())
            {
                if ((string?)element.Attribute(X + "Key") is not { } key) continue;
                switch (element.Name.LocalName)
                {
                    case "SolidColorBrush" when (string?)element.Attribute("Color") is { } color:
                        _brushes[key] = new ImmutableSolidColorBrush(Avalonia.Media.Color.Parse(color), Number(element, "Opacity", 1));
                        break;
                    case "LinearGradientBrush":
                        var stops = element.Descendants().Where(e => e.Name.LocalName == "GradientStop")
                            .Select(e => new ImmutableGradientStop(Number(e, "Offset", 0), Avalonia.Media.Color.Parse((string)e.Attribute("Color")!))).ToList();
                        _brushes[key] = new ImmutableLinearGradientBrush(stops, startPoint: Place(element, "StartPoint", "0,0"), endPoint: Place(element, "EndPoint", "1,1"));
                        break;
                    case "Double" when key == "GrainOpacity":
                        GrainOpacity = double.Parse(element.Value, CultureInfo.InvariantCulture);
                        break;
                    case "Boolean" when key == "PaneColors":
                        _hasPane = bool.Parse(element.Value);
                        break;
                    case "Boolean" when key == "GrainHighlightsOnly":
                        GrainHighlightsOnly = bool.Parse(element.Value);
                        break;
                }
            }
        }

        private static double Number(XElement element, string name, double otherwise) =>
            double.TryParse((string?)element.Attribute(name), NumberStyles.Float, CultureInfo.InvariantCulture, out double value) ? value : otherwise;

        private static RelativePoint Place(XElement element, string name, string otherwise)
        {
            var parts = ((string?)element.Attribute(name) ?? otherwise).Split(',').Select(p => double.Parse(p, CultureInfo.InvariantCulture)).ToArray();
            return new(parts[0], parts[1], RelativeUnit.Relative);
        }
    }
}
