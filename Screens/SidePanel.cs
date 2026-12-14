using System.Globalization;
using Avalonia;
using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Layout;
using Avalonia.Media;

namespace Killendar.Screens
{
    /// <summary>The app's name, the file, the views and the icon rail on the inner edge.</summary>
    internal sealed class SidePanel(AppView app) : Surface
    {
        private const double RailWidth = 50, Tool = 46;
        private Tap? _books;

        private Kit K => app.Kit;
        private Words W => app.Kit.W;

        internal void Build()
        {
            Background = K.Ground("BackgroundBrush");
            BorderBrush = K.P.Flat("PaneBorderBrush");
            BorderThickness = new(0, 0, 1, 0);
            Cover(K.P);

            // On a narrow screen it gets smaller, never cut off.
            var brand = new Viewbox
            {
                StretchDirection = StretchDirection.DownOnly,
                Child = new StackPanel { Orientation = Orientation.Horizontal, Spacing = 9, Children = { Kit.AppIcon(32), K.Wordmark(20) } },
            };
            var about = K.Button(brand, W["TT_About"], () => app.Show(new AboutPage(app)));
            about.HorizontalAlignment = HorizontalAlignment.Left;
            about.Padding = new(2, 0);
            bool has = app.Store.HasPassword;
            var head = new DockPanel { Margin = new(10, 0, 0, 0) };
            foreach (var tool in new[]
            {
                K.IconButton(has ? "lock" : "unlock", W[has ? "Lock_Change" : "Pw_SetHead"], () => app.Show(new PasswordPage(app)), 19, Tool),
                _books = K.IconButton("books", W["TT_Killendars"], () => app.Show(new FilesPage(app)), 19, Tool),
            }) { DockPanel.SetDock(tool, Dock.Right); head.Children.Add(tool); }
            head.Children.Add(about);

            var file = K.Text(app.Store.DisplayName, 14, "MutedTextBrush", TextWrapping.NoWrap);
            file.Margin = new(8, 4, 8, 8);
            var list = new StackPanel { Margin = new(12, 0, 4, 0), Spacing = 2, Children = { file } };
            var add = K.Primary("plus", W["Side_New"], () =>
            {
                if (!app.IsWide) app.ClosePanel();
                app.Calendar.New();
            });
            add.Margin = new(0, 0, 0, 10);
            list.Children.Add(add);
            foreach (var kind in Enum.GetValues<ViewKind>()) list.Children.Add(View(kind));

            var rail = new StackPanel { VerticalAlignment = VerticalAlignment.Bottom };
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
            }) rail.Children.Add(K.IconButton(icon, name, action, 21, 46));

            var all = new Grid { ColumnDefinitions = new("*," + RailWidth.ToString(CultureInfo.InvariantCulture)), RowDefinitions = new("52,*") };
            void Put(Control control, int row, int column) { Grid.SetRow(control, row); Grid.SetColumn(control, column); all.Children.Add(control); }
            Put(head, 0, 0);
            Put(K.IconButton("left", W["TT_PanelHide"], () => app.ClosePanel(), 15), 0, 1);
            Put(Dialogs.Scroll(list), 1, 0);
            Put(Dialogs.Scroll(rail), 1, 1);
            ((ScrollViewer)all.Children[^1]).VerticalAlignment = VerticalAlignment.Bottom;
            Child = all;
            Place();
        }

        // The one that is shown has the solid selection of the Windows app.
        private Tap View(ViewKind kind)
        {
            bool isShown = kind == app.Calendar.Kind;
            var row = Row(kind.ToString().ToLowerInvariant(), W["View_" + kind], () => app.Calendar.Show(kind), isShown ? "SelectionFg" : "TextBrush");
            if (isShown) { row.Colors(K.P["SelectionBg"], K.P["SelectionBg"]); AutomationProperties.SetItemStatus(row, W["Kc_FlagActive"]); }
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
            // A camera in the line goes between its two tools.
            if (_books != null) _books.Margin = new(0, 0, app.Hole is { } hole ? Math.Max(0, Width - RailWidth - Tool - hole.Left) : 0, 0);
        }
    }
}
