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
        private const double RailWidth = 50, Tool = 46;
        // A chevron leaves a third of its box empty and a gear a sixth, so it takes more to look as large.
        private const double RailIcon = 40, HeadIcon = 36, Arrow = 48;
        private const double Apart = 60, Together = 46;
        private Tap? _lock, _books, _sign;
        private StackPanel? _rail;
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

            // On a narrow screen it gets smaller, never cut off.
            var brand = new Viewbox
            {
                StretchDirection = StretchDirection.DownOnly,
                Child = K.Brand(40, 20, 9),
            };
            var about = K.Button(brand, W["TT_About"], () => app.Show(new AboutPage(app)));
            about.HorizontalAlignment = HorizontalAlignment.Left;
            about.Padding = new(2, 0);
            bool has = app.Store.HasPassword;
            var head = new DockPanel { Margin = new(10, 0, 0, 0) };
            foreach (var tool in new[]
            {
                _lock = K.IconButton(has ? "lock" : "unlock", W[has ? "Lock_Change" : "Pw_SetHead"], () => app.Show(new PasswordPage(app)), HeadIcon, Tool),
                _books = K.IconButton("books", W["TT_Killendars"], () => app.Show(new FilesPage(app)), HeadIcon, Tool),
            }) { DockPanel.SetDock(tool, Dock.Right); head.Children.Add(tool); }
            head.Children.Add(about);

            var file = K.Text(app.Store.DisplayName, 14, "MutedTextBrush", TextWrapping.NoWrap);
            file.Margin = new(8, 4, 8, 8);
            _signed = null;
            _sign = K.IconButton("sync", "", () => SyncingPage.Show(app), 17, 44);
            _sign.Margin = new(0, -10, 0, -8);   // more for the finger, and the line stays as high as it is
            DockPanel.SetDock(_sign, Dock.Right);
            ShowSync();
            var list = new StackPanel { Margin = new(12, 0, 4, 0), Spacing = Cut.GetIsOn(this) ? 6 : 2, Children = { new DockPanel { Children = { _sign, file } } } };
            var add = K.Primary("plus", W["Side_New"], () =>
            {
                if (!app.IsWide) app.ClosePanel();
                app.Calendar.New();
            });
            add.Margin = new(0, 0, 0, 10);
            list.Children.Add(add);
            foreach (var kind in Enum.GetValues<ViewKind>()) list.Children.Add(View(kind));

            var rail = _rail = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
            foreach (var (icon, name, action) in new (string, string, Action)[]
            {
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
            }) rail.Children.Add(K.IconButton(icon, name, action, RailIcon, Together));

            var all = new Grid { ColumnDefinitions = new("*," + RailWidth.ToString(CultureInfo.InvariantCulture)), RowDefinitions = new("52,*") };
            void Put(Control control, int row, int column) { Grid.SetRow(control, row); Grid.SetColumn(control, column); all.Children.Add(control); }
            Put(head, 0, 0);
            var close = K.IconButton("left", W["TT_PanelHide"], () => app.ClosePanel(), Arrow);
            foreach (Control edge in new Control[] { close, rail }) Cut.SetInset(edge, new(3));   // at the panel's edge
            Put(close, 0, 1);
            Put(Dialogs.Scroll(list), 1, 0);
            Put(new Scroller(rail) { Fades = true, VerticalAlignment = VerticalAlignment.Bottom }, 1, 1);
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
            Padding = new(app.Safe.Left, app.HeadTop, 0, app.Safe.Bottom);
            // The buttons grow and not the gaps, so that a finger never lands between two of them.
            foreach (var tool in _rail?.Children ?? []) tool.MinHeight = app.IsLow ? Together : Apart;
            // A camera in the line goes between its two tools.
            if (_books != null) _books.Margin = new(0, 0, app.Hole is { } hole ? Math.Max(0, Width - RailWidth - Tool - hole.Left) : 0, 0);
            // The lock is drawn further from it where it would touch it, as far as the arrow leaves room.
            if (_lock?.Content is Control sign) sign.RenderTransform = new TranslateTransform(app.Hole is { } camera ? Math.Clamp(camera.Right - (Width - RailWidth - Tool), 0, 10) : 0, 0);
        }
    }
}
