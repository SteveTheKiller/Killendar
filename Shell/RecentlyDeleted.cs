using System.Windows;
using System.Windows.Controls;
using Killendar.Controls;
using Killendar.Services;

// The toolbar's Deleted button: a flyout of what was deleted in the last 30 days, newest first.
// Clicking an entry puts it back (EventStore.Deleted.cs), and Ctrl+Z takes a restore away again.
namespace Killendar.Shell
{
    public partial class MainWindow
    {
        private ContextMenu? _deletedMenu;

        private void DeletedBtn_Click(object sender, RoutedEventArgs e)
        {
            _deletedMenu ??= KillerFamily.Controls.CardBuilder.Menu(320);
            _deletedMenu.Items.Clear();
            var items = _store.ListDeleted();
            // Wrapped, because the sentence is longer than the menu is wide in most languages.
            string intro = Loc(items.Count == 0 ? "Str_Del_Empty" : "Str_Del_Header");
            var head = new MenuItem
            {
                Header = new TextBlock { Text = intro, TextWrapping = TextWrapping.Wrap, MaxWidth = 250, HorizontalAlignment = HorizontalAlignment.Left },
                IsEnabled = false,
            };
            System.Windows.Automation.AutomationProperties.SetName(head, intro);
            _deletedMenu.Items.Add(head);
            foreach (var item in items)
            {
                string title = string.IsNullOrWhiteSpace(item.Title) ? Loc("Str_Cal_NoTitle") : item.Title;
                var entry = new MenuItem
                {
                    Icon = char.ConvertFromUtf32(0xE7A7),   // Undo: a click restores it
                    Header = title + "    " + DateFormatManager.MonthDay(item.Start)
                             + (item.AllDay ? "" : " " + DateFormatManager.Time(item.Start)),
                    ToolTip = string.Format(Loc("Str_Del_DeletedOn"),
                        DateFormatManager.Format(item.DeletedUtc.ToLocalTime()) + " " + DateFormatManager.Time(item.DeletedUtc.ToLocalTime())),
                };
                var id = item.Id;
                entry.Click += (_, _) =>
                {
                    bool restored = _store.RestoreDeleted(id);
                    if (_agendaDay != null) BuildDayAgendaRows();
                    StatusText.Text = restored
                        ? string.Format(Loc("Str_Status_Restored"), title)
                        : string.Format(Loc("Str_Status_RestoreFailed"), title);
                };
                _deletedMenu.Items.Add(entry);
            }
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
    }
}
