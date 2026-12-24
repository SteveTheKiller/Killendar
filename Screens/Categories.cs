using Avalonia.Automation;
using Avalonia.Controls;
using Avalonia.Controls.Primitives;
using Avalonia.Input;
using Avalonia.Layout;
using Avalonia.Media;
using Killendar.Services;

namespace Killendar.Screens
{
    /// <summary>The categories of the open Killendar, each in its color. A tap changes one.</summary>
    internal sealed class CategoriesPage : Page
    {
        internal CategoriesPage(AppView app) : base(app) => Fill();

        internal void Fill()
        {
            double at = ScrolledTo;
            var all = new StackPanel { Spacing = 6 };
            var hint = K.Text(W["Cat_Hint"], 14, "MutedTextBrush");
            hint.Margin = new(0, 0, 0, 10);
            all.Children.Add(hint);
            foreach (var (name, hex) in App.Store.ListCategories())
            {
                var color = Color.Parse(hex);
                var words = K.Text(name);
                words.Foreground = new SolidColorBrush(Palette.On(color));
                var row = K.Button(words, name, () => CategoryCard.Show(App, (name, color), _ => { App.Calendar.Refresh(); Fill(); }), 50);
                Kit.Stretch(row);
                row.Padding = new(14, 4);
                row.Colors(new SolidColorBrush(color), new SolidColorBrush(color, 0.7));
                all.Children.Add(row);
            }
            Child = Titled(W["Cat_Title"], all, K.IconButton("plus", W["Phone_NewCategory"], () => CategoryCard.Show(App, null, _ => Fill())));
            ScrolledTo = at;
        }
    }

    /// <summary>Makes a category or changes one. Its name is written in the color it is going to have.</summary>
    internal static class CategoryCard
    {
        internal static void Show(AppView app, (string Name, Color Color)? old, Action<string> done)
        {
            var (k, w) = (app.Kit, app.Kit.W);
            var name = k.Box(w["Phone_Name"]);
            name.Text = old?.Name;
            var wrong = Dialogs.Wrong(k);
            var label = k.Field(name);
            var tiles = new UniformGrid { Columns = app.Bounds.Width > app.Bounds.Height ? 5 : 3,ColumnSpacing = 6, RowSpacing = 6 };
            var ready = Palette.Accents.Select(a => (Name: a, Color: new Palette("Dark", a).Color("PrimaryBrush"))).ToList();
            var picked = old?.Color ?? ready[0].Color;
            Dialog dialog = null!;

            void Tile(string heard, IBrush face, IBrush pressed, Control? sign, bool chosen, Action action)
            {
                var tap = k.Button(sign ?? new Control(), heard, action);
                tap.HorizontalAlignment = HorizontalAlignment.Stretch;
                tap.Colors(face, pressed);
                if (chosen) AutomationProperties.SetItemStatus(tap, w["Kc_FlagActive"]);
                tiles.Children.Add(tap);
            }
            Control Sign(string icon, Color ground)
            {
                var sign = (Viewbox)k.Icon(icon, 22);
                var line = (Avalonia.Controls.Shapes.Path)((Canvas)sign.Child!).Children[0];
                (line.Stroke, line.StrokeThickness) = (new SolidColorBrush(Palette.On(ground)), icon == "tick" ? 2.6 : 1.6);
                return sign;
            }
            void Paint()
            {
                var ink = new SolidColorBrush(Palette.On(picked));
                label.Background = label.BorderBrush = new SolidColorBrush(picked);
                name.Foreground = name.CaretBrush = name.PlaceholderForeground = ink;
                tiles.Children.Clear();
                foreach (var (accent, color) in ready)
                    Tile(w["Color_" + accent], new SolidColorBrush(color), new SolidColorBrush(color, 0.7), color == picked ? Sign("tick", color) : null, color == picked, () => { picked = color; Paint(); });
                // The last tile is every other color, and the one that was picked there.
                bool own = ready.All(r => r.Color != picked);
                var rainbow = new LinearGradientBrush { StartPoint = new(0, 0, Avalonia.RelativeUnit.Relative), EndPoint = new(1, 0, Avalonia.RelativeUnit.Relative) };
                for (int i = 0; i <= 6; i++) rainbow.GradientStops.Add(new(new HsvColor(1, i * 60 % 360, 0.62, 0.95).ToRgb(), i / 6.0));
                IBrush face = own ? new SolidColorBrush(picked) : rainbow;
                Tile(w["Dlg_PickColor"], face, face, Sign(own ? "tick" : "theme", own ? picked : Colors.White), own, () => ColorPicker.Show(app, picked, color => { picked = color; Paint(); }));
            }

            void Accept()
            {
                // A comma separates the names in an appointment, so none can have one.
                string text = (name.Text ?? "").Replace(",", "", StringComparison.Ordinal).Trim();
                if (text.Length == 0) { wrong.Say(w["Cat_NeedName"]); return; }
                if (app.Store.ListCategories().Any(c => string.Equals(c.Name, text, StringComparison.OrdinalIgnoreCase) && !string.Equals(c.Name, old?.Name, StringComparison.OrdinalIgnoreCase)))
                {
                    wrong.Say(w["Cat_Exists"]);
                    return;
                }
                string hex = ColorPicker.Hex(picked);
                if (old is not { } was)
                {
                    if (!app.Store.AddCategory(text, hex)) { wrong.Say(app.Store.LoadError ?? ""); return; }
                }
                else
                {
                    if (text != was.Name)
                    {
                        app.Store.RenameCategory(was.Name, text);
                        if (app.Store.LoadError is { } problem) { wrong.Say(problem); return; }
                        old = (text, was.Color);
                    }
                    if (picked != was.Color && !app.Store.SetCategoryColor(text, hex)) { wrong.Say(app.Store.LoadError ?? ""); return; }
                }
                app.Close(dialog);
                done(text);
            }
            async Task Delete(string gone)
            {
                if (!await Dialogs.Ask(app, w.Of("Cat_DeleteHead", gone), w["Cat_DeleteBody"], "trash", w["Btn_Delete"])) return;
                app.Store.DeleteCategory(gone);
                if (app.Store.LoadError is { } problem) { wrong.Say(problem); return; }
                app.Close(dialog);
                done(gone);
            }

            name.KeyDown += (_, e) => { if (e.Key == Key.Enter) { e.Handled = true; Accept(); } };
            name.TextChanged += (_, _) => wrong.IsVisible = false;
            Paint();
            var accept = k.Primary(old == null ? "plus" : "tick", w[old == null ? "Btn_CatAdd" : "Btn_Save"], Accept);
            Control bottom = accept;
            if (old != null)
            {
                Grid.SetColumn(accept, 1);
                bottom = new Grid { ColumnDefinitions = new("Auto,*"), ColumnSpacing = 8, Children = { k.Act("trash", w["Btn_Delete"], () => _ = Delete(old.Value.Name),"WarnBrush"), accept } };
            }
            dialog = Dialogs.Custom(app, w[old == null ? "Phone_NewCategory" : "Phone_Category"], new StackPanel { Spacing = 10, Children = { label, tiles, wrong, bottom } });
            if (old == null) Kit.Focus(name);   // a change is more often one of the color, without the keyboard
        }
    }
}
