using System;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Data;
using Killendar.Controls;
using Killendar.Services;
using KillerFamily.Controls;

// The toolbar's Deleted button: a card of what was deleted in the last 30 days, newest first. Each
// entry is laid out like a card header, its title over a smaller dim line with its date and time.
// Clicking an entry puts it back (EventStore.Deleted.cs), and Ctrl+Z takes a restore away again.
namespace Killendar.Shell
{
    public partial class MainWindow
    {
        /// <summary>The Deleted card's width without an entry's icon, and what is left of it for the entry's two lines.</summary>
        private const double DeletedCardWidth = 214, DeletedTextWidth = 176;

        private ContextMenu? _deletedMenu;

        private void DeletedBtn_Click(object sender, RoutedEventArgs e)
        {
            _deletedMenu ??= CardBuilder.Menu(DeletedCardWidth);
            // The Killer icons take more room than 98SE's, and 44 is the shadow around the card.
            _deletedMenu.MinWidth = _deletedMenu.MaxWidth = DeletedCardWidth + (TryFindResource("MenuIconColumn") is GridLength icon ? icon.Value : 16) + 44;
            _deletedMenu.Items.Clear();
            var items = _store.ListDeleted();
            var (since, how) = items.Count == 0 ? (Loc("Str_Del_Empty"), null) : TwoLines(Loc("Str_Del_Header"));
            _deletedMenu.Items.Add(KillendarCards.Header(_deletedMenu, since, how));
            foreach (var item in items) _deletedMenu.Items.Add(DeletedEntry(item));
            if (DeletedBtn.IsVisible)
            {
                // Straight down from the button, which sits at the left of the toolbar.
                _deletedMenu.PlacementTarget = DeletedBtn;
                _deletedMenu.Placement = System.Windows.Controls.Primitives.PlacementMode.Bottom;
                _deletedMenu.HorizontalOffset = 0;
                _deletedMenu.VerticalOffset = 4;
            }
            else FlyoutPlacement.Attach(_deletedMenu, null);   // shed into "...": the pane corner
            _deletedMenu.IsOpen = true;
            Anim.FadeIn(_deletedMenu);
        }

        private MenuItem DeletedEntry(DeletedItem item)
        {
            string title = string.IsNullOrWhiteSpace(item.Title) ? Loc("Str_Cal_NoTitle") : item.Title;
            string when = DateFormatManager.Format(item.Start) + (item.AllDay ? "" : "  ·  " + DateFormatManager.Time(item.Start));
            var entry = new MenuItem
            {
                Icon = char.ConvertFromUtf32(0xE7A7),   // Undo: a click restores it
                ToolTip = string.Format(Loc("Str_Del_DeletedOn"),
                    DateFormatManager.Format(item.DeletedUtc.ToLocalTime()) + " " + DateFormatManager.Time(item.DeletedUtc.ToLocalTime())),
            };
            AutomationProperties.SetName(entry, title + ", " + when);
            var lines = new StackPanel { Width = DeletedTextWidth, Margin = new Thickness(6, 0, 0, 0) };
            lines.Children.Add(CardBuilder.HeaderLine(title, 13, FontWeights.SemiBold, "TextBrush", 0));
            lines.Children.Add(CardBuilder.HeaderLine(when, 11, FontWeights.Normal, "DimTextBrush", 1));
            // Both lines take the highlighted row's own text color, so they stay readable on 98SE's solid highlight.
            foreach (var (line, brush) in lines.Children.Cast<FrameworkElement>().Zip(new[] { "TextBrush", "DimTextBrush" }, (l, b) => (l, b)))
            {
                var text = line as TextBlock ?? (line is Border { Child: Panel inside } ? inside.Children.OfType<TextBlock>().FirstOrDefault() : null);
                if (text == null) continue;
#if NET48
                var look = new Style(typeof(TextBlock));
                look.Setters.Add(new Setter(TextBlock.ForegroundProperty, new DynamicResourceExtension(brush)));
                var lit = new DataTrigger { Binding = new Binding(nameof(MenuItem.IsHighlighted)) { Source = entry }, Value = true };
                lit.Setters.Add(new Setter(TextBlock.ForegroundProperty, new DynamicResourceExtension("MenuHoverTextBrush")));
                look.Triggers.Add(lit);
                text.ClearValue(TextBlock.ForegroundProperty);
                text.Style = look;
#else
                KillerFamily.Compat.RowInk.Follow(text, entry, brush, "MenuHoverTextBrush");
#endif
            }
            entry.Header = lines;
            var id = item.Id;
            entry.Click += (_, _) =>
            {
                bool restored = _store.RestoreDeleted(id);
                if (_agendaDay != null) BuildDayAgendaRows();
                StatusText.Text = restored
                    ? string.Format(Loc("Str_Status_Restored"), title)
                    : string.Format(Loc("Str_Status_RestoreFailed"), title);
            };
            return entry;
        }

        /// <summary>The card's two sentences, "Deleted in the last 30 days. Click one to restore it.", as the header's
        /// title and the dim line under it, without their full stops. One sentence alone stays one line.</summary>
        internal static (string First, string? Second) TwoLines(string text)
        {
            char[] stops = ['.', '。', '।', '۔'];
            int end = text.IndexOfAny(stops);
            string rest = end < 0 ? "" : text.Substring(end + 1).Trim().TrimEnd(stops);
            return rest.Length == 0 ? (text.TrimEnd(stops), null) : (text.Substring(0, end), rest);
        }
    }
}
