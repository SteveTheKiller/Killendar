using Avalonia;
using Avalonia.Automation;
using Avalonia.Automation.Peers;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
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
            const string text = "© 2027 Steve the Killer";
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

        // Where the kit's theme card reads and keeps what was chosen.
        private static string? Kept(AppView app, string setting) => Palette.Saved(setting);
        private static void Keep(AppView app, string setting, string value) => Palette.Save(setting, value);
    }
}
