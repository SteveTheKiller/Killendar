using System;
using System.Collections.Generic;
using System.Linq;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Input;
using System.Windows.Threading;
using KillerFamily.Controls;
using Killendar.Services;

namespace Killendar.Controls
{
    /// <summary>
    /// APP-OWNED. Killendar's family tile cards (KillerUI CardBuilder.TileGroups, KillerShot's ShotCards
    /// as the reference):
    /// 1. Three tiles across, every tile an MDL2 glyph over a short caption that wraps inside the tile.
    /// 2. Tiles run on in order, related ones side by side, so every row is full but the last.
    /// 3. Most used first, destructive last; Delete on a card for one thing sits in the header.
    /// 4. A tile that only sometimes applies stays in its place, dimmed, so the rows never shift.
    /// 5. No text rows: everything is a tile, or a flyout tile for a list such as the idle lock times.
    /// 6. The big action card (the appointment card) is customizable through the kit's CardEdit (EditableGrid): a
    /// pencil moves tiles between the card and its Hidden drawer, saved per card in settings. Pickers, one- to
    /// three-tile cards and cards refilled in place on every open stay fixed.
    /// </summary>
    internal static class KillendarCards
    {
        /// <summary>The card width for three tiles across (the menu adds its 22px halo on each side).</summary>
        public const double Width = 276;

        /// <summary>The tag on a card header's Delete button, for the tests and the focus guard.</summary>
        public const string HeaderDeleteTag = "carddelete";

        private static readonly DependencyProperty DeleteButtonProperty =
            DependencyProperty.RegisterAttached("DeleteButton", typeof(Button), typeof(KillendarCards));

        private static readonly DependencyProperty WatchedProperty =
            DependencyProperty.RegisterAttached("Watched", typeof(bool), typeof(KillendarCards), new PropertyMetadata(false));

        private static string Loc(string key) => LocaleManager.Loc(key);

        /// <summary>A new card at the three-across width.</summary>
        public static ContextMenu Menu() => CardBuilder.Menu(Width);

        /// <summary>Gives a menu made elsewhere (XAML, or a control's own ContextMenu) the card look and
        /// width, and empties it for a rebuild.</summary>
        public static ContextMenu Prepare(ContextMenu menu)
        {
            menu.Items.Clear();
            menu.SetResourceReference(FrameworkElement.StyleProperty, "CardMenu");
            menu.MinWidth = menu.MaxWidth = Width + 44;
            return menu;
        }

        /// <summary>
        /// The card's header: its title, an optional dim line under it, and, on a card for one thing, that
        /// thing's Delete as an icon button at the right end.
        /// </summary>
        public static MenuItem Header(ContextMenu card, string title, string? meta = null,
            string? deleteName = null, string? deleteKeys = null, Action? delete = null, bool deleteEnabled = true)
        {
            var text = new StackPanel { VerticalAlignment = VerticalAlignment.Center };
            var head = new TextBlock { Text = title, FontSize = 14, FontWeight = FontWeights.SemiBold, TextTrimming = TextTrimming.CharacterEllipsis };
            head.SetResourceReference(TextBlock.ForegroundProperty, "TextBrush");
            text.Children.Add(head);
            if (!string.IsNullOrEmpty(meta))
            {
                var sub = new TextBlock { Text = meta, FontSize = 11, Margin = new Thickness(0, 1, 0, 0), TextTrimming = TextTrimming.CharacterEllipsis };
                sub.SetResourceReference(TextBlock.ForegroundProperty, "DimTextBrush");
                text.Children.Add(sub);
            }
            var dock = new DockPanel { LastChildFill = true };
            if (delete != null && deleteName != null)
            {
                var button = new Button
                {
                    Content = "\uE74D", Tag = HeaderDeleteTag, IsEnabled = deleteEnabled,
                    ToolTip = CardBuilder.Tip(deleteName, deleteKeys),
                    VerticalAlignment = VerticalAlignment.Center, Margin = new Thickness(8, 0, 0, 0),
                    FontFamily = new System.Windows.Media.FontFamily("Segoe MDL2 Assets"), FontSize = 14,
                };
                button.SetResourceReference(FrameworkElement.StyleProperty, "ToolbarButton");
                AutomationProperties.SetName(button, deleteName);
                if (!string.IsNullOrEmpty(deleteKeys)) AutomationProperties.SetAcceleratorKey(button, deleteKeys);
                ToolTipService.SetShowOnDisabled(button, true);
                var run = delete;
                button.Click += (_, _) => { card.IsOpen = false; run(); };
                DockPanel.SetDock(button, Dock.Right);
                dock.Children.Add(button);
                card.SetValue(DeleteButtonProperty, button);
                if (!(bool)card.GetValue(WatchedProperty))
                {
                    // A card opened from the keyboard starts on its first tile, never on Delete: Enter there would delete.
                    card.SetValue(WatchedProperty, true);
                    card.Opened += (_, _) => card.Dispatcher.BeginInvoke(DispatcherPriority.Background, new Action(() =>
                    {
                        if (ReferenceEquals(Keyboard.FocusedElement, card.GetValue(DeleteButtonProperty))) FirstTile(card)?.Focus();
                    }));
                    // A card opened by the menu key can keep focus on the card itself, and the first arrow would
                    // then step onto Delete, the first control in it. That first step goes to the first tile instead.
                    card.PreviewKeyDown += (_, e) =>
                    {
                        if (!ReferenceEquals(Keyboard.FocusedElement, card)) return;
                        if (e.Key is not (Key.Down or Key.Up or Key.Left or Key.Right or Key.Tab or Key.Home)) return;
                        if (FirstTile(card) is { } first) { first.Focus(); e.Handled = true; }
                    };
                }
            }
            dock.Children.Add(text);
            var slot = CardBuilder.Slot(dock, new Thickness(4, 2, 4, 6));
            AutomationProperties.SetName(slot, title);
            return slot;
        }

        /// <summary>
        /// The card's tile grid: the tiles fill rows of three in order, so a group never leaves blank cells
        /// in the middle of a card. Empty groups are skipped. Put it on the card after the header.
        /// </summary>
        public static MenuItem Grid(ContextMenu card, params IEnumerable<CardTile>[] groups)
        {
            var tiles = groups.SelectMany(g => g).ToList();
            var strip = CardBuilder.TileGroups(card, Loc("Str_Card_Quick"),
                tiles.Count > 0 ? new[] { (IEnumerable<CardTile>)tiles } : Array.Empty<IEnumerable<CardTile>>());
            var slot = CardBuilder.Slot(strip, new Thickness(0));
            AutomationProperties.SetName(slot, Loc("Str_Card_Quick"));
            return slot;
        }

        /// <summary>
        /// A customizable tile grid (kit CardEdit): the tiles named in <paramref name="locked"/> always show, the ones
        /// in <paramref name="hiddenByDefault"/> start in the Hidden drawer, and the layout is saved under
        /// Card.<paramref name="name"/>.Layout. Tiles are named by Id when they have one, by glyph otherwise.
        /// Use it only on a card built fresh each time, since the kit hooks the card's own events.
        /// </summary>
        public static MenuItem EditableGrid(ContextMenu card, string name, string[] locked, string[] hiddenByDefault,
            params IEnumerable<CardTile>[] groups)
        {
            string setting = "Card." + name + ".Layout";
            var edit = new CardEdit(() => Settings.Get(setting) is { Length: > 0 } saved ? saved : null,
                value => Settings.Set(setting, value ?? ""))
            {
                Locked = t => locked.Contains(t.Id ?? t.Glyph),
                DefaultHidden = t => hiddenByDefault.Contains(t.Id ?? t.Glyph),
                EditTip = Loc("Str_Card_Edit"),
                DoneTip = Loc("Str_Btn_Done"),
                ResetTip = Loc("Str_Card_EditReset"),
                ResetLabel = Loc("Str_Card_EditResetShort"),
                HiddenLabel = Loc("Str_Card_Hidden"),
                HiddenHint = Loc("Str_Card_HiddenHint"),
                LockedTip = Loc("Str_Card_AlwaysShown"),
                MovedText = Loc("Str_Card_Moved"),
            };
            var tiles = groups.SelectMany(g => g).ToList();
            var strip = CardBuilder.TileGroups(card, Loc("Str_Card_Quick"),
                tiles.Count > 0 ? new[] { (IEnumerable<CardTile>)tiles } : Array.Empty<IEnumerable<CardTile>>(), edit);
            var slot = CardBuilder.Slot(strip, new Thickness(0));
            AutomationProperties.SetName(slot, Loc("Str_Card_Quick"));
            return slot;
        }

        /// <summary>Whether the card is in edit mode: the card's own shortcuts stand aside so Enter, Space, Delete and
        /// Alt+arrows reach the tiles being moved, and come back the moment Done ends editing.</summary>
        public static bool Editing(ContextMenu card) => CardBuilder.IsEditing(card);

        /// <summary>A tile that opens a list beside itself. The rows are taken out of whatever held them.</summary>
        public static CardTile Flyout(string glyph, string caption, string? keys, IEnumerable<object> rows, bool enabled = true)
        {
            var list = rows.ToList();
            return new CardTile(glyph, caption, keys, null, false, enabled && list.Count > 0) { Flyout = list };
        }

        private static readonly DependencyProperty KeysProperty =
            DependencyProperty.RegisterAttached("Keys", typeof((Key Key, ModifierKeys Mods, Action Run)[]), typeof(KillendarCards));

        /// <summary>
        /// The shortcuts a card's tiles show, answered while the card has focus: the card closes and
        /// the action runs. A card rebuilt in place keeps one handler and takes the newest keys.
        /// </summary>
        public static void Keys(ContextMenu card, params (Key Key, ModifierKeys Mods, Action Run)[] keys)
        {
            bool hooked = card.GetValue(KeysProperty) != null;
            card.SetValue(KeysProperty, keys);
            if (hooked) return;
            card.PreviewKeyDown += (_, e) =>
            {
                if (Editing(card)) return;
                var key = e.Key == Key.System ? e.SystemKey : e.Key;
                foreach (var (k, mods, run) in (((Key, ModifierKeys, Action)[]?)card.GetValue(KeysProperty)) ?? [])
                {
                    if (k != key || Keyboard.Modifiers != mods) continue;
                    e.Handled = true;
                    card.IsOpen = false;
                    run();
                    return;
                }
            };
        }

        /// <summary>Every tile and header button on a card, in order.</summary>
        public static IEnumerable<Button> Buttons(ItemsControl card) => card.Items.OfType<MenuItem>().SelectMany(ButtonsIn);

        /// <summary>The tiles or header buttons of one card item, in order.</summary>
        public static IEnumerable<Button> ButtonsIn(MenuItem item) => Descendants(item.Header as DependencyObject).OfType<Button>();

        /// <summary>The first tile that can be used.</summary>
        public static Button? FirstTile(ItemsControl card) =>
            Buttons(card).FirstOrDefault(b => !Equals(b.Tag, HeaderDeleteTag) && b.IsEnabled);

        private static IEnumerable<DependencyObject> Descendants(DependencyObject? root)
        {
            if (root == null || root is Popup || root is UIElement { Visibility: not Visibility.Visible }) yield break;
            yield return root;
            foreach (var child in LogicalTreeHelper.GetChildren(root).OfType<DependencyObject>())
                foreach (var d in Descendants(child)) yield return d;
        }
    }
}
