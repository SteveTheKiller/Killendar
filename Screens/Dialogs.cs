using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Controls.Shapes;
using Avalonia.Layout;
using Avalonia.Media;
using Avalonia.VisualTree;
using Killendar.Services;

// The app's half of the kit's Kit/Dialogs.cs.
namespace Killendar.Screens
{
    /// <summary>Something that covers the whole screen, with a title and a way back at the top.</summary>
    internal partial class Page : Surface
    {
        protected AppView App { get; }
        protected Kit K => App.Kit;
        protected Words W => App.Kit.W;

        protected Page(AppView app)
        {
            App = app;
            Background = app.Kit.Ground("BackgroundBrush");
            Cover(app.Kit.P);
        }

        /// <summary>Back was asked for. A page with something to lose asks first.</summary>
        internal virtual void Leave() => App.Close(this);

        private Control? _copyright;

        /// <summary>The line at the bottom of the first screens and of About. Nothing else has room for it.</summary>
        protected Control Copyright()
        {
            const string text = "© 2026 Steve the Killer";
            var line = K.Text(text, 13, "MutedTextBrush", TextWrapping.NoWrap);
            (line.Opacity, line.FlowDirection) = (0.8, FlowDirection.LeftToRight);
            var site = K.Button(line, text, () => App.Browse("thekiller.net"), 0);
            (site.Height, site.HorizontalAlignment) = (28, HorizontalAlignment.Stretch);
            AutomationProperties.SetControlTypeOverride(site, AutomationControlType.Hyperlink);
            DockPanel.SetDock(site, Dock.Bottom);
            return _copyright = site;
        }

        /// <summary>Keeps clear of what the system draws over. The keyboard needs the copyright's room.</summary>
        internal void Place()
        {
            Padding = _title == null ? App.Safe : new(App.Safe.Left, App.HeadTop, App.Safe.Right, App.Safe.Bottom);
            _copyright?.IsVisible = !App.IsKeyboardOpen;
            if (_title is not { Child: { } heading }) return;
            _title.Margin = new(TitleGap, 0, 0, 0);
            if (App.Hole is not { } hole) return;
            // Before the camera if it fits there, and otherwise behind it, where there is more room.
            const double start = 6 + Kit.Finger;
            heading.Measure(Size.Infinity);
            if (start + TitleGap + heading.DesiredSize.Width <= hole.Left) return;
            _title.Margin = new(hole.Right + TitleGap - start, 0, 0, 0);
        }

        private const double TitleGap = 6;
        private Viewbox? _title;

        /// <summary>The title row with what the page is for at its end and, below it, whatever scrolls. What is
        /// under the title stays in sight.</summary>
        protected Control Titled(string title, Control content, Control? action = null, Control? under = null)
        {
            var top = new DockPanel { Height = 56, Margin = new(6, 0, 6, 0) };
            var back = K.IconButton("back", W["Phone_Back"], Leave, 18);
            DockPanel.SetDock(back, Dock.Left);
            top.Children.Add(back);
            if (action != null) { DockPanel.SetDock(action, Dock.Right); top.Children.Add(action); }
            var heading = K.Text(title, 20, wrap: TextWrapping.NoWrap);
            AutomationProperties.SetHeadingLevel(heading, 1);
            _title = new Viewbox { StretchDirection = StretchDirection.DownOnly, HorizontalAlignment = HorizontalAlignment.Left, Margin = new(TitleGap, 0, 0, 0), Child = heading };
            top.Children.Add(_title);
            DockPanel.SetDock(top, Dock.Top);
            var scroll = Dialogs.Scroll(new Border { Child = content, MaxWidth = 640, Padding = new(18, 0, 18, 24) });
            if (under == null) return new DockPanel { Children = { top, scroll } };
            DockPanel.SetDock(under, Dock.Top);
            return new DockPanel { Children = { top, under, scroll } };
        }

        /// <summary>How far down it is scrolled. A page that is filled again goes on where it was.</summary>
        internal double ScrolledTo
        {
            get => Scrolled()?.Offset.Y ?? 0;
            set
            {
                if (value == 0) return;
                UpdateLayout();
                Scrolled()?.Offset = new(0, value);
            }
        }

        protected ScrollViewer? Scrolled() => (Child as Panel)?.Children.OfType<ScrollViewer>().FirstOrDefault();
    }

    internal static partial class Dialogs
    {
        /// <summary>The languages by the names they call themselves, with the round flags of the Windows app.</summary>
        internal static void Language(AppView app)
        {
            var k = app.Kit;
            Dialog dialog = null!;
            var all = new StackPanel();
            foreach (var (name, file) in Words.Languages)
            {
                var row = k.Row(Words.NameOf(file), () => { app.Close(dialog); Settings.Set("Locale", name); app.Restyle(); }, isChosen: name == k.W.Language, after: new Flag(k, name, 28));
                if (name == k.W.Language) row.Loaded += (_, _) => row.BringIntoView();
                all.Children.Add(row);
            }
            dialog = Custom(app, k.W["TT_Language"], all);
        }

        /// <summary>The themes by name and, for those that have them, the accents as pills below each other
        /// at the end, as in the Windows app.</summary>
        internal static void Theme(AppView app)
        {
            var (k, w) = (app.Kit, app.Kit.W);
            Dialog dialog = null!;
            void Again(string theme, string? accent)
            {
                Settings.Set("Theme", theme);
                if (accent != null) Settings.Set(Palette.AccentSetting(theme), accent);
                app.Close(dialog);
                app.Restyle();
                if (Palette.HasAccents(theme)) Theme(app);
            }
            UniformGrid? pills = null;
            if (Palette.HasAccents(k.P.Theme))
            {
                pills = new UniformGrid { Columns = 1, RowSpacing = 8, Width = 42 };
                foreach (string accent in Palette.Accents)
                {
                    bool chosen = accent == k.P.Accent;
                    // Each shows its accent the way a selection does.
                    var face = new Palette(k.P.Theme, accent)["SelectionBg"];
                    var pill = k.Button(new Control(), w["Color_" + accent], () => Again(k.P.Theme, accent), 42);
                    (pill.HorizontalAlignment, pill.VerticalAlignment) = (HorizontalAlignment.Stretch, VerticalAlignment.Stretch);
                    (pill.CornerRadius, pill.BorderThickness) = (new(k.P.Theme == "98SE" ? 0 : 14), new(3));
                    pill.BorderBrush = chosen ? k.P.Flat("TextBrush") : Brushes.Transparent;
                    pill.Colors(face, face);
                    if (chosen) AutomationProperties.SetItemStatus(pill, w["Kc_FlagActive"]);
                    pills.Children.Add(pill);
                }
                // They fill the height of the card, and scroll where that is too low for them.
                pills.Loaded += (_, _) =>
                {
                    if (pills.FindAncestorOfType<Scroller>() is not { } scroll) return;
                    void Fit() => pills.MinHeight = Math.Max(0, scroll.Viewport.Height - scroll.Room);
                    scroll.SizeChanged += (_, _) => Fit();
                    Fit();
                };
            }
            var all = new StackPanel();
            foreach (string theme in Palette.Themes)
            {
                var colors = new Palette(theme, Settings.Get(Palette.AccentSetting(theme)) ?? Palette.FirstAccent(theme));
                var sample = new Border
                {
                    Width = 28, Height = 28, CornerRadius = new(14), Background = colors.Flat("PaneBrush"), BorderBrush = k.P.Flat("DimTextBrush"), BorderThickness = new(1),
                    Child = new Ellipse { Width = 12, Height = 12, Fill = colors.Fill },
                };
                var row = k.Row(w["Theme_" + theme], () => Again(theme, null), isChosen: theme == k.P.Theme, before: sample);
                row.Padding = new(8, 4, 28, 4);   // a little room between the names and the accents
                if (theme == k.P.Theme) row.Loaded += (_, _) => row.BringIntoView();
                all.Children.Add(row);
            }
            string name = w["Theme_FilmGrain"];
            var grain = k.Switch(Grain.IsOn, name, on => { Options.Set(Grain.Setting, on); Grain.Turn(app, on); });
            Grid.SetColumn(grain, 1);
            var line = new Grid { ColumnDefinitions = new("*,Auto"), ColumnSpacing = 14, Margin = new(8, 0, 4, 0), Children = { k.Text(name), grain } };
            dialog = Custom(app, w["TT_Theme"], all, beside: pills, below: line);
            // Only as wide as the names and accents need, with no empty middle.
            dialog.Card.HorizontalAlignment = HorizontalAlignment.Center;
        }
    }
}
