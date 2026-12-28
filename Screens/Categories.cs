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
            var ready = Palette.Accents.Select(a => (Name: a, Color: new Palette("Dark", a).Color("PrimaryBrush"))).ToList();
            var picked = old?.Color ?? ready[0].Color;
            Dialog dialog = null!;

            var tiles = ColorTiles.Make(app, 3, ready.Select(r => (w["Color_" + r.Name], r.Color)), () => picked, color => { picked = color ?? picked; Paint(); }, w["Dlg_PickColor"]);
            void Paint()
            {
                var ink = new SolidColorBrush(Palette.On(picked));
                label.Background = label.BorderBrush = new SolidColorBrush(picked);
                name.Foreground = name.CaretBrush = name.PlaceholderForeground = ink;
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
