using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;
using KillerFamily.Sync;

namespace Killendar.Screens
{
    /// <summary>The app's name, the file, the views and the icon rail on the inner edge.</summary>
    internal sealed class SidePanel(AppView app) : Surface
    {
        private const double RailWidth = 50, HeadHeight = 52;
        // The Killer icons fill their box alike. Of 98SE's line icons some leave more of it empty, a chevron most, so those are
        // made larger, to look like its gear at 40.
        private const double RailIcon = 40;
        private double BooksIcon => K.P.Theme == "98SE" ? 44 : RailIcon;
        private double Arrow => K.P.Theme == "98SE" ? 50 : RailIcon;
        private const double Apart = 60, Together = 46;
        private Tap? _sign, _about, _close;
        private StackPanel? _rail;
        private Border? _head;
        private Control? _line, _list, _railView;
        private (string, SyncTone)? _signed;

        private Kit K => app.Kit;
        private Words W => app.Kit.W;

        internal void Build()
        {
            Background = K.Ground("BackgroundBrush");
            BorderBrush = K.P.Flat("PaneBorderBrush");
            BorderThickness = new(0, 0, 1, 0);
            Cover(K.P);
            Cut.SetIsOn(this, K.P.Theme != "98SE");

            // The name has the line at the top to itself, so that it keeps its full size. On a narrow screen, or where a
            // camera limits its width, it gets smaller, never cut off.
            var brand = new Viewbox
            {
                StretchDirection = StretchDirection.DownOnly,
                HorizontalAlignment = HorizontalAlignment.Left,
                Child = K.Brand(48, 20, 9),
            };
            var about = _about = K.Button(brand, W["TT_About"], () => app.Show(new AboutPage(app)));
            (about.HorizontalAlignment, about.HorizontalContentAlignment) = (HorizontalAlignment.Left, HorizontalAlignment.Left);
            (about.Padding, about.Margin) = (new(2, 0), new(0, 0, 6, 0));
            _head = new Border { Child = about };

            // Under it the calendar that is open.
            _signed = null;
            _sign = K.IconButton("sync", "", () => SyncingPage.Show(app), 17, 44);
            var line = new DockPanel { Height = 34 };
            _sign.Margin = new(0, -5);   // more for the finger, and the line stays as high as it is
            DockPanel.SetDock(_sign, Dock.Right);
            line.Children.Add(_sign);
            var file = K.Text(app.Store.DisplayName, 15, "MutedTextBrush", TextWrapping.NoWrap);
            (file.Margin, file.VerticalAlignment) = (new(14, 0, 4, 0), VerticalAlignment.Center);
            line.Children.Add(file);
            _line = line;
            ShowSync();
            var list = new StackPanel { Margin = new(12, 4, 4, 0), Spacing = Cut.GetIsOn(this) ? 6 : 2 };
            var add = K.Primary("plus", W["Side_New"], () =>
            {
                if (!app.IsWide) app.ClosePanel();
                app.Calendar.New();
            });
            add.Margin = new(0, 0, 0, 10);
            list.Children.Add(add);
            foreach (var kind in Enum.GetValues<ViewKind>()) list.Children.Add(View(kind));

            bool has = app.Store.HasPassword;
            var rail = _rail = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
            foreach (var (icon, name, action) in new (string, string, Action)[]
            {
                ("books", W["TT_Killendars"], () => app.Show(new FilesPage(app))),
                (has ? "lock" : "unlock", W[has ? "Lock_Change" : "Pw_SetHead"], () => app.Show(new PasswordPage(app))),
                ("import", W["Dlg_ImportTitle"], () => _ = Transfer.Pick(app)),
                ("out", W["Dlg_ExportTitle"], () =>
                {
                    if (app.Store.Events.Count == 0) { app.Toast(W["Status_NothingToExport"]); return; }
                    if (!app.IsWide) app.ClosePanel();
                    app.Show(new ExportPage(app));
                }),
                ("label", W["Cat_Title"], () => app.Show(new CategoriesPage(app))),
                ("language", W["TT_Language"], () => Dialogs.Language(app)),
                ("theme", W["TT_Theme"], () => Dialogs.Theme(app)),
                ("settings", W["Settings_Title"], () => app.Show(new SettingsPage(app))),
            }) rail.Children.Add(K.IconButton(icon, name, action, icon == "books" ? BooksIcon : RailIcon, Together));

            var all = new Grid { ColumnDefinitions = new("*," + RailWidth.ToString(CultureInfo.InvariantCulture)), RowDefinitions = new("Auto,Auto,*") };
            void Put(Control control, int row, int column, int rows = 1) { Grid.SetRow(control, row); Grid.SetColumn(control, column); Grid.SetRowSpan(control, rows); all.Children.Add(control); }
            Put(_head, 0, 0);
            Put(line, 1, 0);
            var close = _close = K.IconButton("left", W["TT_PanelHide"], () => app.ClosePanel(), Arrow);
            close.VerticalAlignment = VerticalAlignment.Top;
            foreach (Control edge in new Control[] { close, rail, line }) Cut.SetInset(edge, new(3));   // at the panel's edge, or touching each other
            Put(close, 0, 1);
            Put(_list = Dialogs.Scroll(list), 2, 0);
            Put(_railView = new Scroller(rail) { Fades = true, VerticalAlignment = VerticalAlignment.Bottom }, 0, 1, 3);
            Child = all;
            Place();
        }

        /// <summary>The small sign beside the calendar's name, as in the title bar of the desktop app. None for one that does not sync.</summary>
        internal void ShowSync()
        {
            if (_sign == null) return;
            var says = app.SyncSign();
            _sign.IsVisible = says != null;
            if (says is not var (text, tone) || says == _signed) return;
            _signed = says;
            var icon = tone == SyncTone.Asks ? K.Icon("warn", 18, "WarnBrush") : K.Icon("sync", 17, "DimTextBrush");
            icon.Opacity = tone == SyncTone.Waits ? 0.45 : 1;
            _sign.Content = icon;
            AutomationProperties.SetName(_sign, W["Sync_Title"] + ". " + text.Replace("\n", " ", StringComparison.Ordinal));
        }

        // The one that is shown has the solid selection of the Windows app.
        private Tap View(ViewKind kind)
        {
            bool isShown = kind == app.Calendar.Kind;
            var row = Row(kind.ToString().ToLowerInvariant(), W["View_" + kind], () => app.Calendar.Show(kind), isShown ? "SelectionFg" : "TextBrush");
            if (isShown) { row.Colors(K.P["SelectionBg"], Cut.GetIsOn(this) ? K.Pressed(K.P["SelectionBg"]) : K.P["SelectionBg"]); AutomationProperties.SetItemStatus(row, W["Kc_FlagActive"]); }
            return row;
        }

        private Tap Row(string icon, string name, Action action, string color = "TextBrush")
        {
            var row = K.Button(new StackPanel { Orientation = Orientation.Horizontal, Spacing = 12, Children = { K.Icon(icon, 20, color), K.Text(name, 16, color) } }, name, () =>
            {
                if (!app.IsWide) app.ClosePanel();
                action();
            });
            Kit.Stretch(row);
            return row;
        }

        internal void Place()
        {
            if (_head == null) return;
            var safe = app.Safe;
            Padding = new(0, 0, 0, safe.Bottom);
            // In full screen the name goes up beside the camera and ends before it. A camera over the arrow leaves no room, so
            // the line stays down. What a camera takes at the side of a phone on its side comes on top of the panel's own width.
            double end = Width - 1 - RailWidth, top = app.HeadTop;
            if (app.Hole is { } hole && hole.Left < end + RailWidth && hole.Right > end) top = safe.Top;
            _head.Height = Math.Max(HeadHeight, top == safe.Top ? 0 : app.Hole?.Bottom ?? 0);
            // At the very top of the screen it keeps clear of the round corner.
            double start = app.StartBeside(0, top + _head.Height) + (top < 8 ? 20 : 12);
            _head.Margin = new(start, top, 0, 0);
            _about!.MaxWidth = top != safe.Top && app.Hole is { } camera ? Math.Max(0, camera.Left - start - 4) : double.PositiveInfinity;
            _close!.Margin = new(0, top + 3, 0, 0);
            _line!.Margin = _list!.Margin = new(safe.Left, 0, 0, 0);
            // The 12 keep the uppermost icon as far from the arrow as from the next one, also where the rail scrolls.
            double over = top + _head.Height + 12;
            _railView!.Margin = new(0, over, 0, 0);
            // The buttons grow and not the gaps, so that a finger never lands between two of them.
            var tools = _rail!.Children;
            double tall = tools.Count * Apart + over + safe.Bottom <= app.Room ? Apart : Together;
            foreach (var tool in tools) tool.MinHeight = tall;
        }
    }
}
