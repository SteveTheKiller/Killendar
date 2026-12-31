using System.Windows.Media;
using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Media.Imaging;
using Killendar.Services;

namespace Killendar.Controls
{
    /// <summary>The due reminders, each with Snooze and Dismiss, or, while the calendar is locked,
    /// only how many there are. The window decides nothing: the shell stores what was chosen and
    /// calls ShowReminders again with what is still due.</summary>
    public partial class RemindersWindow : Window
    {
        public event Action<DueReminder>? Dismissed;
        public event Action<IReadOnlyList<DueReminder>>? DismissedAll;
        public event Action<DueReminder, int>? Snoozed;
        /// <summary>Open Killendar, at the reminder's day when one was clicked.</summary>
        public event Action<DueReminder?>? OpenRequested;

        private IReadOnlyList<DueReminder> _due = [];

        private static string Loc(string key) =>
            Application.Current.TryFindResource(key) as string ?? key;

        public RemindersWindow()
        {
            InitializeComponent();
            Loaded += (_, _) => Anim.FadeIn(RootBorder);
            DialogFade.Attach(this);
            SizeChanged += (_, _) => PlaceInCorner();
        }

        /// <summary>Bottom right of the work area, where notifications appear.</summary>
        private void PlaceInCorner()
        {
            var area = SystemParameters.WorkArea;
            double left = area.Right - ActualWidth - 8, top = area.Bottom - ActualHeight - 8;
#if NET48
            Left = left;
            Top = top;
#else
            // Linux places windows in screen pixels. The work area is that of the main window's screen, so its scale
            // counts, and not that of a screen this window may be on now.
            double scale = (Application.Current.MainWindow ?? this).DesktopScaling;
            Position = new((int)Math.Round(left * scale), (int)Math.Round(top * scale));
#endif
        }

        public void ShowReminders(IReadOnlyList<DueReminder> due, Func<DueReminder, string> describe)
        {
            _due = due;
            Rows.Children.Clear();
            DismissAllButton.Visibility = due.Count > 1 ? Visibility.Visible : Visibility.Collapsed;
            foreach (var reminder in due) Rows.Children.Add(Row(reminder, describe(reminder)));
        }

        /// <summary>Locked: nothing from the calendar, only the count.</summary>
        public void ShowLockedCount(int count)
        {
            _due = [];
            Rows.Children.Clear();
            DismissAllButton.Visibility = Visibility.Collapsed;
            var message = new TextBlock
            {
                Text = string.Format(Loc("Str_Rem_Locked"), count),
                TextWrapping = TextWrapping.Wrap, FontSize = 12, Margin = new Thickness(0, 4, 0, 8),
            };
            message.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            Rows.Children.Add(message);
        }

        private FrameworkElement Row(DueReminder reminder, string when)
        {
            var row = new Grid { Margin = new Thickness(0, 4, 0, 8) };
            row.ColumnDefinitions.Add(new ColumnDefinition());
            row.ColumnDefinitions.Add(new ColumnDefinition { Width = GridLength.Auto });

            var text = new PressablePanel { Cursor = Cursors.Hand, Background = Brushes.Transparent };
            string title = string.IsNullOrWhiteSpace(reminder.Title) ? Loc("Str_Cal_NoTitle") : reminder.Title;
            // Brushes set explicitly: a TextBlock built in code inherits black, not the theme.
            var heading = new TextBlock { Text = title, FontSize = 13, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            heading.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            text.Children.Add(heading);
            var detail = new TextBlock { Text = when, FontSize = 11, TextTrimming = TextTrimming.CharacterEllipsis };
            detail.SetResourceReference(TextBlock.ForegroundProperty, "MutedTextBrush");
            text.Children.Add(detail);
            PressActivation.Attach(text, () => OpenRequested?.Invoke(reminder));
            AutomationPropertiesName(text, title + ", " + when);
            row.Children.Add(text);

            var buttons = new StackPanel { Orientation = Orientation.Horizontal, VerticalAlignment = VerticalAlignment.Center };
            var snooze = new Button { Content = Loc("Str_Rem_Snooze"), Height = 26, Padding = new Thickness(10, 0, 10, 0), Margin = new Thickness(8, 0, 6, 0) };
            snooze.SetResourceReference(StyleProperty, "SurfaceButton");
            snooze.Click += (_, _) => SnoozeMenu(snooze, reminder).IsOpen = true;
            var dismiss = new Button { Content = Loc("Str_Rem_Dismiss"), Height = 26, Padding = new Thickness(10, 0, 10, 0) };
            dismiss.SetResourceReference(StyleProperty, "SurfaceButton");   // Dismiss all is the window's main button
            dismiss.Click += (_, _) => Dismissed?.Invoke(reminder);
            buttons.Children.Add(snooze);
            buttons.Children.Add(dismiss);
            Grid.SetColumn(buttons, 1);
            row.Children.Add(buttons);
            return row;
        }

        private ContextMenu SnoozeMenu(Button anchor, DueReminder reminder)
        {
            // A family card named Snooze, one row per delay.
            var menu = KillerFamily.Controls.CardBuilder.Menu(220);
            menu.PlacementTarget = anchor;
            menu.Placement = PlacementMode.Bottom;
            menu.Items.Add(KillerFamily.Controls.CardBuilder.Header(Loc("Str_Rem_Snooze")));
            foreach (int minutes in Reminders.SnoozeChoices)
            {
                int chosen = minutes;
                var row = KillerFamily.Controls.CardBuilder.Row(
                    minutes == 60 ? Loc("Str_Rem_SnoozeHour") : string.Format(Loc("Str_Rem_SnoozeFor"), minutes),
                    null, char.ConvertFromUtf32(0xE916), () => Snoozed?.Invoke(reminder, chosen));
                KillerFamily.Controls.CutIcon.SetNamed(row, "alarm");
                menu.Items.Add(row);
            }
            return menu;
        }

        private static void AutomationPropertiesName(FrameworkElement element, string name) =>
            System.Windows.Automation.AutomationProperties.SetName(element, name);

        private void Open_Click(object sender, RoutedEventArgs e) => OpenRequested?.Invoke(_due.FirstOrDefault());

        private void DismissAll_Click(object sender, RoutedEventArgs e) => DismissedAll?.Invoke(_due);

        // The window never takes the keyboard by itself, so this is an Escape meant for it.
        protected override void OnKeyDown(KeyEventArgs e)
        {
            base.OnKeyDown(e);
            if (e.Handled || e.Key != Key.Escape) return;
            e.Handled = true;
            Close();
        }

        private void Close_Click(object sender, RoutedEventArgs e) => Close();
    }
}
