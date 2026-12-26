using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Runtime.InteropServices;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using System.Windows.Data;
using System.Windows.Input;
using System.Windows.Media;
using System.Windows.Media.Effects;
using System.Windows.Shapes;

namespace Killendar.Controls
{
    /// <summary>
    /// KillerUI kit. A small themed RGB color picker ported from KillerNotes (which took it from
    /// KillerPDF): saturation/value square + hue strip, RGB and HTML-hex inputs, a desktop-wide
    /// crosshair eyedropper, and a row of 9 user swatches persisted app-wide ("UserSwatches"
    /// setting). Replace overwrites one slot with the current color; Reset restores defaults.
    /// Opaque RGB only. Used by CategoriesDialog to pick a category's color. The layout and the
    /// wordmark caption follow KillerPDF 1.9.7's ColorPDF picker; Killendar's caption reads
    /// ColorPicker.
    ///
    /// Built in code rather than XAML because it is kit furniture: it carries its own templates
    /// so it drops into any app in the family without needing entries in that app's Controls.xaml.
    /// </summary>
    internal sealed class ColorPickerDialog : Window
    {
        public Color SelectedColor { get; private set; }

        /// <summary>Fires on every color change (SV/hue drag, RGB/hex, eyedropper, swatch)
        /// so a caller can preview the color live. Not fired for the initial value set in
        /// the constructor (no subscriber is attached yet at that point).</summary>
        public event Action<Color>? ColorChanged;
        private double _h, _s = 1, _v = 1;     // HSV state (h 0..360, s/v 0..1)

        private bool _updating;                // guards the field<->thumb<->preview sync from feedback loops
        private Border _svArea = null!;
        private Grid _svGrid = null!;
        private Canvas _svThumb = null!;
        private FrameworkElement _hueThumb = null!;
        private Rectangle _svHue = null!;
        private TextBox _rBox = null!, _gBox = null!, _bBox = null!, _hexBox = null!;
        private Border _newSwatch = null!;
        private UniformGrid _savedRow = null!;
        private Border _replaceBtn = null!;
        private bool _replaceArmed;            // when on, the next swatch click is overwritten, not selected

        // SvW is only the fallback before layout; the square takes whatever width the strip leaves.
        private const int SvW = 220, SvH = 170, HueW = 18;
        private const double HueThumbH = 12;
        private const int SwatchCols = 9, SwatchMax = 9;   // one clean row of 9 fixed slots
        // KillerPDF's values block: 24px fields with a 6px gap, a 44px preview and eyedropper row.
        private const double FieldHeight = 24, InputGap = 6, SwatchRowHeight = 44, SwatchGap = 6;
        private const string SavedKey = "UserSwatches";

        /// <summary>The caption, in the wordmark style KillerPDF's ColorPDF picker uses.</summary>
        internal const string CaptionTitle = "ColorPicker";
        // Assembly-qualified so it resolves from a test host too, where the entry assembly differs.
        private static readonly Uri ColorIconUri = new("pack://application:,,,/Killendar;component/Resources/color-icon.ico");

        // First-run / Reset palette: the family accent hexes plus useful extras, white last. The
        // first six are the same values EventStore seeds the default categories with.
        private static readonly Color[] DefaultSwatches =
        [
            (Color)ColorConverter.ConvertFromString("#DD504B"),
            (Color)ColorConverter.ConvertFromString("#E8962C"),
            (Color)ColorConverter.ConvertFromString("#E8D44B"),
            (Color)ColorConverter.ConvertFromString("#1EA54C"),
            (Color)ColorConverter.ConvertFromString("#50AEE8"),
            (Color)ColorConverter.ConvertFromString("#9A6AE8"),
            (Color)ColorConverter.ConvertFromString("#E85CA8"),
            (Color)ColorConverter.ConvertFromString("#9A9A9A"),
            Colors.White,
        ];

        // Brush, not SolidColorBrush: eight themes paint surfaces or panes with gradients, and the
        // old hard cast threw the moment the picker opened under them.
        private static Brush R(string key) => Application.Current.TryFindResource(key) as Brush ?? Brushes.Transparent;
        private static string L(string key, string fallback) =>
            Application.Current.TryFindResource(key) as string ?? fallback;

        public ColorPickerDialog(Window? owner, Color initial)
        {
            Title = CaptionTitle;
            System.Windows.Automation.AutomationProperties.SetAutomationId(this, "ColorPickerDialog");
            // The caption is a wordmark, so a screen reader still hears what the window is for.
            System.Windows.Automation.AutomationProperties.SetName(this, L("Str_Dlg_PickColor", "Pick a color"));
            Width = 300;
            SizeToContent = SizeToContent.Height;
            WindowStyle = WindowStyle.None;
            AllowsTransparency = true;
            Background = Brushes.Transparent;
            ResizeMode = ResizeMode.NoResize;
            ShowInTaskbar = false;
            Owner = owner;
            WindowStartupLocation = owner != null
                ? WindowStartupLocation.CenterOwner : WindowStartupLocation.CenterScreen;
            UseLayoutRounding = true;
            SelectedColor = initial;
            (_h, _s, _v) = RgbToHsv(initial);
            BuildUi();
            SyncFromHsv();
            KeyDown += (_, e) => { if (e.Key == Key.Escape) { DialogResult = false; Close(); } else if (e.Key == Key.Enter) Accept(); };
        }

        // ---- UI ----

        private void BuildUi()
        {
            var card = new PickerBorder
            {
                Background = R("SurfaceBrush"),
                BorderBrush = R("AppBorderBrush"),
                BorderThickness = new Thickness(1),
                Margin = new Thickness(14),
            };
            card.SetResourceReference(Border.CornerRadiusProperty, "PanelCornerRadius");
            double shadowOpacity = Application.Current.TryFindResource("FlyoutShadowOpacity") is double opacity ? opacity : 0.55;
            if (shadowOpacity > 0)
            {
                card.Effect = new DropShadowEffect
                { Color = Colors.Black, BlurRadius = 18, ShadowDepth = 3, Direction = 270, Opacity = shadowOpacity };
            }
            // Top 4: the square sits as close under the caption band as KillerPDF's does.
            var panel = new StackPanel { Margin = new Thickness(18, 4, 18, 16) };
            // Film grain over the card, same treatment as ConfirmDialog.
            var root = new Grid();
            if (Application.Current.TryFindResource("GrainTileBrush") is Brush grain)
            {
                double grainOp = Application.Current.TryFindResource("GrainOpacity") is double go ? go : 0.12;
                var grainLayer = new Border { Background = grain, Opacity = grainOp, IsHitTestVisible = false };
                grainLayer.SetResourceReference(Border.CornerRadiusProperty, "PanelCornerRadius");
                root.Children.Add(grainLayer);
            }
            card.Child = root;
            Content = card;
            Opacity = 0;
            Loaded += (_, _) => Anim.FadeIn(this);

            // A real caption band across the top of the card, draggable like the family dialog
            // title bars, carrying the ColorPicker wordmark and the family close X.
            var titleBand = new Border { Padding = new Thickness(14, 0, 0, 0), Cursor = DragCursors.Open };
            titleBand.SetResourceReference(Border.BackgroundProperty, "DialogTitleBarBrush");
            titleBand.SetResourceReference(FrameworkElement.HeightProperty, "DialogTitleBarHeight");
            titleBand.MouseLeftButtonDown += (_, e) =>
            {
                if (e.ButtonState != MouseButtonState.Pressed) return;
                DragCursors.BeginDrag();
                try { DragMove(); } catch { } finally { DragCursors.EndDrag(); }
            };
            // Color in the neutral run and Picker in the accent, with the color wheel icon.
            var caption = DialogChrome.Wordmark("", CaptionTitle, 5, ColorIconUri);
            var close = DialogChrome.CloseGlyph(L("Str_Btn_Cancel", "Cancel"), () => { DialogResult = false; Close(); });
            var bandGrid = new Grid();
            bandGrid.Children.Add(caption);
            bandGrid.Children.Add(close);
            titleBand.Child = bandGrid;

            var cardRows = new Grid();
            cardRows.RowDefinitions.Add(new RowDefinition { Height = GridLength.Auto });
            cardRows.RowDefinitions.Add(new RowDefinition { Height = new GridLength(1, GridUnitType.Star) });
            Grid.SetRow(titleBand, 0);
            cardRows.Children.Add(titleBand);
            Grid.SetRow(panel, 1);
            cardRows.Children.Add(panel);
            root.Children.Add(cardRows);

            // SV square + hue strip. The strip docks right and the square fills the rest, so the
            // strip always meets the right margin whatever width the card leaves (KillerPDF's layout).
            var pickRow = new DockPanel { LastChildFill = true };
            _svHue = new Rectangle { Height = SvH };
            var svWhite = new Rectangle { Height = SvH, IsHitTestVisible = false,
                Fill = Ramp(Color.FromArgb(255, 255, 255, 255), Color.FromArgb(0, 255, 255, 255), down: false) };
            var svBlack = new Rectangle { Height = SvH, IsHitTestVisible = false,
                Fill = Ramp(Color.FromArgb(0, 0, 0, 0), Color.FromArgb(255, 0, 0, 0), down: true) };
            _svThumb = new Canvas { Height = SvH, IsHitTestVisible = false };
            var svDot = new Ellipse { Width = 12, Height = 12, Stroke = Brushes.White, StrokeThickness = 2, Fill = Brushes.Transparent,
                Effect = new DropShadowEffect { Color = Colors.Black, BlurRadius = 2, ShadowDepth = 0, Opacity = 0.8 } };
            _svThumb.Children.Add(svDot);
            _svGrid = new Grid { Height = SvH };
            var svGrid = _svGrid;
            svGrid.Children.Add(_svHue); svGrid.Children.Add(svWhite); svGrid.Children.Add(svBlack); svGrid.Children.Add(_svThumb);
            svGrid.SizeChanged += (_, _) => SyncFromHsv();
            // ClipToBounds off so the indicator dot shows fully when it sits at an edge/corner.
            _svArea = new Border { Height = SvH + 2, CornerRadius = new CornerRadius(3), ClipToBounds = false,
                BorderBrush = R("InputBorderBrush"), BorderThickness = new Thickness(1), Child = svGrid, Cursor = Cursors.Cross };
            _svArea.MouseLeftButtonDown += (s, e) => { _svArea.Focus(); _svArea.CaptureMouse(); SvPick(e.GetPosition(svGrid)); };
            _svArea.MouseMove += (s, e) => { if (e.LeftButton == MouseButtonState.Pressed) SvPick(e.GetPosition(svGrid)); };
            _svArea.MouseLeftButtonUp += (s, e) => _svArea.ReleaseMouseCapture();
            KeyStop(_svArea, L("Str_Color_SatValue", "Saturation and brightness"), null);
            _svArea.KeyDown += (_, e) =>
            {
                // The square is mirrored with the window, so Left and Right trade places with it.
                if (ColorPickerKeys.NudgeSv(Services.MirroredKeys.Logical(e.Key, _svArea.FlowDirection), Keyboard.Modifiers.HasFlag(ModifierKeys.Shift), _s, _v) is not { } sv) return;
                (_s, _v) = sv;
                SyncFromHsv();
                e.Handled = true;
            };

            var hueRect = new Rectangle { Width = HueW, Height = SvH, Fill = HueStripBrush() };
            // KillerPDF's handle: the theme's slider thumb turned on its side, overhanging 3px each side.
            _hueThumb = SliderThumbHandle(HueW + 6, HueThumbH);
            var hueCanvas = new Canvas { Width = HueW, Height = SvH };
            Canvas.SetLeft(_hueThumb, -3);
            hueCanvas.Children.Add(_hueThumb);
            var hueGrid = new Grid();
            hueGrid.Children.Add(hueRect); hueGrid.Children.Add(hueCanvas);
            // The gap sits outside the border so the outline hugs the strip.
            var hueArea = new Border { Child = hueGrid, Cursor = Cursors.SizeNS, CornerRadius = new CornerRadius(3),
                BorderBrush = R("InputBorderBrush"), BorderThickness = new Thickness(1), Margin = new Thickness(8, 0, 0, 0) };
            hueArea.MouseLeftButtonDown += (s, e) => { hueArea.Focus(); hueArea.CaptureMouse(); HuePick(e.GetPosition(hueRect)); };
            hueArea.MouseMove += (s, e) => { if (e.LeftButton == MouseButtonState.Pressed) HuePick(e.GetPosition(hueRect)); };
            hueArea.MouseLeftButtonUp += (s, e) => hueArea.ReleaseMouseCapture();
            KeyStop(hueArea, L("Str_Color_Hue", "Hue"), null);
            hueArea.KeyDown += (_, e) =>
            {
                if (ColorPickerKeys.NudgeHue(e.Key, Keyboard.Modifiers.HasFlag(ModifierKeys.Shift), _h) is not { } hue) return;
                _h = hue;
                SyncFromHsv();
                e.Handled = true;
            };
            DockPanel.SetDock(hueArea, Dock.Right);
            pickRow.Children.Add(hueArea);
            pickRow.Children.Add(_svArea);
            panel.Children.Add(pickRow);

            // Values in two even rows under the square, as KillerPDF lays them out: the preview and a
            // wide eyedropper side by side, then Hex, R, G and B with small captions over the boxes.
            var topRow = new Grid { Margin = new Thickness(0, 12, 0, 0) };
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(InputGap) });
            topRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _newSwatch = new Border { Height = SwatchRowHeight, CornerRadius = new CornerRadius(3),
                BorderBrush = R("InputBorderBrush"), BorderThickness = new Thickness(1) };
            topRow.Children.Add(_newSwatch);
            var eyedrop = new Button
            {
                Height = SwatchRowHeight, HorizontalAlignment = HorizontalAlignment.Stretch,
                Background = R("BackgroundBrush"), BorderBrush = R("InputBorderBrush"), BorderThickness = new Thickness(1),
                // No Cursor here: the crosshair belongs to the capture window that opens on click.
                Content = CrosshairIcon(), ToolTip = L("Str_TT_Eyedropper", "Pick a color from anywhere on screen"),
#if NET48
                Template = MakeBtnTemplate()
#else
                Template = KillerFamily.Compat.EyedropperLook.Template(R("InputBorderBrush"))
#endif
            };
            System.Windows.Automation.AutomationProperties.SetName(eyedrop, L("Str_TT_Eyedropper", "Pick a color from anywhere on screen"));
            eyedrop.Click += (_, _) => RunEyedropper();
            Grid.SetColumn(eyedrop, 2);
            topRow.Children.Add(eyedrop);
#if !NET48
            OfferEyedropper(eyedrop);
#endif
            panel.Children.Add(topRow);

            var fieldRow = new Grid { Margin = new Thickness(0, 8, 0, 0) };
            fieldRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(2, GridUnitType.Star) });
            for (int i = 0; i < 3; i++)
            {
                fieldRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(InputGap) });
                fieldRow.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            }
            _hexBox = MakeTextBox(double.NaN);
            _hexBox.MaxLength = 7;
            _hexBox.LostFocus += (_, _) => CommitHex();
            _hexBox.KeyDown += (_, e) => { if (e.Key == Key.Enter) CommitHex(); };
            fieldRow.Children.Add(FieldGroup("Hex", _hexBox, L("Str_Color_Hex", "Hex color")));
            _rBox = NumBox(); _gBox = NumBox(); _bBox = NumBox();
            var rgb = new[]
            {
                FieldGroup("R", _rBox, L("Str_Color_Red", "Red")),
                FieldGroup("G", _gBox, L("Str_Color_Green", "Green")),
                FieldGroup("B", _bBox, L("Str_Color_Blue", "Blue")),
            };
            for (int i = 0; i < rgb.Length; i++)
            {
                Grid.SetColumn(rgb[i], 2 + i * 2);
                fieldRow.Children.Add(rgb[i]);
            }
            panel.Children.Add(fieldRow);

            // Saved swatches: nine even cells across the full width, then Replace and Reset as an
            // even pair under them, the same height as the fields above.
            _savedRow = new UniformGrid { Columns = SwatchCols, Rows = 1,
                Margin = new Thickness(-SwatchGap / 2, 12, -SwatchGap / 2, 0) };
            panel.Children.Add(_savedRow);
            var swActions = new Grid { Margin = new Thickness(0, InputGap, 0, 0) };
            swActions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            swActions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(InputGap) });
            swActions.ColumnDefinitions.Add(new ColumnDefinition { Width = new GridLength(1, GridUnitType.Star) });
            _replaceBtn = Chip(L("Str_Btn_Replace", "Replace"), L("Str_TT_ReplaceSwatch", "Click, then click a swatch to set it to the current color"),
                () => { _replaceArmed = !_replaceArmed; UpdateReplaceChip(); RebuildSavedRow(); });
            var resetBtn = Chip(L("Str_Btn_Reset", "Reset"), L("Str_TT_ResetSwatches", "Reset swatches to defaults"),
                () => { StoreSaved([.. DefaultSwatches]); _replaceArmed = false; UpdateReplaceChip(); RebuildSavedRow(); });
            Grid.SetColumn(resetBtn, 2);
            swActions.Children.Add(_replaceBtn);
            swActions.Children.Add(resetBtn);
            panel.Children.Add(swActions);
            UpdateReplaceChip();
            RebuildSavedRow();

            // OK / Cancel - the shared family button styles (OutlineButton = primary).
            var btnRow = new StackPanel { Orientation = Orientation.Horizontal, HorizontalAlignment = HorizontalAlignment.Right, Margin = new Thickness(0, 16, 0, 0) };
            var cancel = new Button { Content = L("Str_Btn_Cancel", "Cancel"), Width = 74, IsCancel = true,
                Style = Application.Current.TryFindResource("SurfaceButton") as Style };
            cancel.Click += (_, _) => { DialogResult = false; Close(); };
            var ok = new Button { Content = "OK", Width = 74, Margin = new Thickness(8, 0, 0, 0), IsDefault = true,
                Style = Application.Current.TryFindResource("OutlineButton") as Style };
            System.Windows.Automation.AutomationProperties.SetAutomationId(cancel, "PickerCancel");
            System.Windows.Automation.AutomationProperties.SetAutomationId(ok, "PickerOK");
            ok.Click += (_, _) => Accept();
            btnRow.Children.Add(cancel); btnRow.Children.Add(ok);
            panel.Children.Add(btnRow);
        }

        private void Accept() { SelectedColor = HsvToRgb(_h, _s, _v); DialogResult = true; Close(); }

        // ---- Interaction ----

        private double SvWidth => _svGrid.ActualWidth > 0 ? _svGrid.ActualWidth : SvW;
        private void SvPick(Point p) { _s = Clamp01(p.X / SvWidth); _v = Clamp01(1 - p.Y / SvH); SyncFromHsv(); }
        private void HuePick(Point p) { _h = Clamp01(p.Y / SvH) * 360; SyncFromHsv(); }
        private void CommitHex() { if (TryParseHex(_hexBox.Text, out Color c)) SetFromColor(c); else SyncFromHsv(); }
        private void CommitRgb()
        {
            if (byte.TryParse(_rBox.Text, out byte r) && byte.TryParse(_gBox.Text, out byte g) && byte.TryParse(_bBox.Text, out byte b))
                SetFromColor(Color.FromRgb(r, g, b));
            else SyncFromHsv();
        }
        private void SetFromColor(Color c) { (_h, _s, _v) = RgbToHsv(c); SyncFromHsv(); }

        // Push current HSV out to every control (hue background, thumbs, RGB, hex, preview).
        private void SyncFromHsv()
        {
            if (_updating) return;
            _updating = true;
            var c = HsvToRgb(_h, _s, _v);
            _svHue.Fill = new SolidColorBrush(HsvToRgb(_h, 1, 1));
            Canvas.SetLeft((UIElement)_svThumb.Children[0], _s * SvWidth - 6);
            Canvas.SetTop((UIElement)_svThumb.Children[0], (1 - _v) * SvH - 6);
            Canvas.SetTop(_hueThumb, Math.Max(0, Math.Min(SvH - HueThumbH, _h / 360.0 * SvH - HueThumbH / 2)));   // keep the handle inside the strip
            _rBox.Text = c.R.ToString(); _gBox.Text = c.G.ToString(); _bBox.Text = c.B.ToString();
            _hexBox.Text = $"#{c.R:X2}{c.G:X2}{c.B:X2}";
            _newSwatch.Background = new SolidColorBrush(c);
            _updating = false;
            ColorChanged?.Invoke(c);
        }

        // ---- Eyedropper (desktop-wide) ----

#if !NET48
        /// <summary>The preview has the whole row until the desktop says that it can pick a color.</summary>
        private async void OfferEyedropper(Button eyedrop)
        {
            eyedrop.Visibility = Visibility.Collapsed;
            Grid.SetColumnSpan(_newSwatch, 3);
            if (!await KillerFamily.Compat.ScreenColor.Offered) return;
            Grid.SetColumnSpan(_newSwatch, 1);
            eyedrop.Visibility = Visibility.Visible;
        }

        private async void RunEyedropper() { if (await KillerFamily.Compat.ScreenColor.Pick() is { } picked) SetFromColor(picked); }
#else
        private void RunEyedropper()
        {
            var capture = new Window
            {
                WindowStyle = WindowStyle.None, AllowsTransparency = true, Background = new SolidColorBrush(Color.FromArgb(1, 0, 0, 0)),
                ResizeMode = ResizeMode.NoResize, ShowInTaskbar = false, Topmost = true, Cursor = Cursors.Cross,
                Left = SystemParameters.VirtualScreenLeft, Top = SystemParameters.VirtualScreenTop,
                Width = SystemParameters.VirtualScreenWidth, Height = SystemParameters.VirtualScreenHeight, Owner = this
            };
            capture.MouseLeftButtonDown += (_, _) =>
            {
                // GetCursorPos returns physical screen pixels; the desktop DC's GetPixel uses the same
                // space, so this is correct regardless of per-monitor DPI scaling.
                if (GetCursorPos(out POINT pt))
                {
                    IntPtr dc = GetDC(IntPtr.Zero);
                    uint cref = GetPixel(dc, pt.X, pt.Y);
                    ReleaseDC(IntPtr.Zero, dc);
                    capture.DialogResult = true; capture.Close();
                    SetFromColor(Color.FromRgb((byte)(cref & 0xFF), (byte)((cref >> 8) & 0xFF), (byte)((cref >> 16) & 0xFF)));
                    return;
                }
                capture.DialogResult = false; capture.Close();
            };
            capture.KeyDown += (_, e) => { if (e.Key == Key.Escape) { capture.DialogResult = false; capture.Close(); } };
            capture.ShowDialog();
        }
#endif

        // ---- Saved swatches ----

        /// <summary>The user's 9 swatch slots, app-wide rather than per-Killendar: they are a
        /// preference, not calendar data, so they live in settings.json and not in the .kcal.</summary>
        public static List<Color> UserSwatches()
        {
            var raw = Settings.Get(SavedKey);
            if (string.IsNullOrWhiteSpace(raw)) return [.. DefaultSwatches];   // first run = defaults
            var list = new List<Color>();
            foreach (var part in raw!.Split(','))
                if (TryParseHex(part.Trim(), out Color c)) list.Add(c);
            return list.Count > 0 ? list : [.. DefaultSwatches];
        }

        private List<Color> LoadSaved() => UserSwatches();

        private void StoreSaved(List<Color> list) =>
            Settings.Set(SavedKey, string.Join(",", list.Take(SwatchMax).Select(c => $"#{c.R:X2}{c.G:X2}{c.B:X2}")));

        private void UpdateReplaceChip()
        {
            if (_replaceBtn is null) return;
            _replaceBtn.Background = _replaceArmed ? R("RowSelectedBrush") : R("ChipFaceBrush");
            _replaceBtn.SetResourceReference(Border.BorderBrushProperty, _replaceArmed ? "PrimaryBrush" : "InputBorderBrush");
        }

        private void RebuildSavedRow()
        {
            _savedRow.Children.Clear();
            var saved = LoadSaved().Take(SwatchMax).ToList();
            for (int i = 0; i < saved.Count; i++)
            {
                var c = saved[i];
                int idx = i;
                // Each swatch fills its ninth of the row, as KillerPDF's do.
                var sw = new Border { Height = 22, CornerRadius = new CornerRadius(3), Margin = new Thickness(SwatchGap / 2, 0, SwatchGap / 2, 0),
                    Background = new SolidColorBrush(c), BorderThickness = new Thickness(_replaceArmed ? 2 : 1), Cursor = Cursors.Hand,
                    ToolTip = _replaceArmed
                        ? L("Str_TT_SwatchReplace", "Click to set this swatch to the current color")
                        : L("Str_TT_SwatchUse", "Click to use this color") };
                if (_replaceArmed) sw.SetResourceReference(Border.BorderBrushProperty, "PrimaryBrush"); else sw.BorderBrush = R("InputBorderBrush");
                void Use(bool fromKey)
                {
                    if (_replaceArmed)
                    {
                        var list = LoadSaved();
                        if (idx < list.Count) { list[idx] = HsvToRgb(_h, _s, _v); StoreSaved(list); }
                        _replaceArmed = false; UpdateReplaceChip(); RebuildSavedRow();
                        // The row was rebuilt, so the keyboard stays on the slot it just set.
                        if (fromKey && idx < _savedRow.Children.Count) _savedRow.Children[idx].Focus();
                    }
                    else SetFromColor(c);
                }
                sw.MouseLeftButtonUp += (_, _) => Use(false);
                // The hex is the swatch's name in every language; the tooltip says what it does.
                KeyStop(sw, $"#{c.R:X2}{c.G:X2}{c.B:X2}", sw.ToolTip as string, () => Use(true));
                _savedRow.Children.Add(sw);
            }
        }

        // ---- Small themed control builders ----

        /// <summary>A short caption over the box; screen readers get the full name.</summary>
        private StackPanel FieldGroup(string label, TextBox box, string name)
        {
            System.Windows.Automation.AutomationProperties.SetName(box, name);
            var sp = new StackPanel();
            sp.Children.Add(new TextBlock { Text = label, Foreground = R("MutedTextBrush"), FontSize = 11, Margin = new Thickness(1, 0, 0, 3),
                TextTrimming = TextTrimming.CharacterEllipsis });
            sp.Children.Add(box);
            return sp;
        }

        private TextBox NumBox()
        {
            var b = MakeTextBox(double.NaN);
            b.MaxLength = 3;
            b.TextAlignment = TextAlignment.Center;
            b.LostFocus += (_, _) => CommitRgb();
            b.KeyDown += (_, e) => { if (e.Key == Key.Enter) CommitRgb(); };
            return b;
        }

        // NaN stretches the box across its grid cell.
        private TextBox MakeTextBox(double width) => new()
        {
            Width = width, HorizontalAlignment = double.IsNaN(width) ? HorizontalAlignment.Stretch : HorizontalAlignment.Left,
            Height = FieldHeight, VerticalContentAlignment = VerticalAlignment.Center,
            Background = R("BackgroundBrush"), Foreground = R("TextBrush"),
            BorderBrush = R("InputBorderBrush"), BorderThickness = new Thickness(1),
            CaretBrush = R("TextBrush"), SelectionBrush = R("PrimaryBrush"),
            Padding = new Thickness(4, 0, 4, 0),
#if NET48
            Template = MakeTextBoxTemplate(),
#endif
            // The framework's stock Cut/Copy/Paste menu ignores app-level styling, so these
            // inputs take the app's themed one like every other text box in the family.
            ContextMenu = Application.Current.TryFindResource("TextInputContextMenu") as ContextMenu
        };

        /// <summary>
        /// KillerPDF's DarkSliderThumb, drawn here because the kit's slider thumb is inline in
        /// ThinSlider and has no key: an accent frame around the scroll thumb gray, and the raised
        /// Win98 knob on a theme that draws the classic caption.
        /// </summary>
        private static FrameworkElement SliderThumbHandle(double width, double height)
        {
            var handle = new Grid { Width = width, Height = height, IsHitTestVisible = false };
            var modern = new Border { Padding = new Thickness(1.5), CornerRadius = new CornerRadius(2) };
            modern.SetResourceReference(Border.BackgroundProperty, "RadioAccent");
            var inner = new Border { CornerRadius = new CornerRadius(0.5) };
            inner.SetResourceReference(Border.BackgroundProperty, "ScrollThumbHoverBrush");
            modern.Child = inner;
            var classic = new Grid();
            var face = new Border();
            face.SetResourceReference(Border.BackgroundProperty, "SurfaceBrush");
            classic.Children.Add(face);
            foreach (var (key, edge, inset) in new[]
                     {
                         ("BevelLightBrush", new Thickness(1, 1, 0, 0), 0.0), ("BevelOuterDarkBrush", new Thickness(0, 0, 1, 1), 0.0),
                         ("BevelInnerLightBrush", new Thickness(1, 1, 0, 0), 1.0), ("BevelDarkBrush", new Thickness(0, 0, 1, 1), 1.0),
                     })
            {
                var ring = new Border { BorderThickness = edge, Margin = new Thickness(inset) };
                ring.SetResourceReference(Border.BorderBrushProperty, key);
                classic.Children.Add(ring);
            }
            bool se98 = Application.Current.TryFindResource("UseDialogCaption") is true;
            modern.Visibility = se98 ? Visibility.Collapsed : Visibility.Visible;
            classic.Visibility = se98 ? Visibility.Visible : Visibility.Collapsed;
            handle.Children.Add(modern);
            handle.Children.Add(classic);
            return handle;
        }

        // A crosshair/target glyph drawn in vectors, big enough to read as a tool on the wide button.
        private UIElement CrosshairIcon()
        {
            var g = new Grid { Width = 26, Height = 26 };
            var vertical = new Rectangle { Width = 2, HorizontalAlignment = HorizontalAlignment.Center };
            var horizontal = new Rectangle { Height = 2, VerticalAlignment = VerticalAlignment.Center };
            var ring = new Ellipse { Width = 15, Height = 15, StrokeThickness = 2,
                HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center,
                Fill = Brushes.Transparent };
            foreach (var shape in new FrameworkElement[] { vertical, horizontal, ring })
#if !NET48
                shape.SetResourceReference(shape is Ellipse ? Shape.StrokeProperty : Shape.FillProperty, "PrimaryBrush");   // the button's resting color
#else
                shape.SetBinding(shape is Ellipse ? Shape.StrokeProperty : Shape.FillProperty,
                    new Binding("Foreground") { RelativeSource = new RelativeSource(RelativeSourceMode.FindAncestor, typeof(Button), 1) });
#endif
            g.Children.Add(vertical);
            g.Children.Add(horizontal);
            g.Children.Add(ring);
            return g;
        }

        /// <summary>Makes a drawn element a keyboard stop with a spoken name. With an action, Enter
        /// or Space runs it, as a click does.</summary>
        private static void KeyStop(FrameworkElement element, string name, string? help, Action? invoke = null)
        {
            element.Focusable = true;
            KeyboardNavigation.SetIsTabStop(element, true);
            System.Windows.Automation.AutomationProperties.SetName(element, name);
            if (help != null) System.Windows.Automation.AutomationProperties.SetHelpText(element, help);
            if (invoke == null) return;
            element.KeyDown += (_, e) =>
            {
                if (!ColorPickerKeys.Activates(e.Key)) return;
                invoke();
                e.Handled = true;   // not the window's Enter, which accepts the dialog
            };
        }

        /// <summary>A swatch action chip, stretched to its half of the even pair under the
        /// swatches and as tall as the fields above. ChipFaceBrush is the gray button's own fill, lighter
        /// than the card and without the film grain that 98SE puts on its white panes.</summary>
        private Border Chip(string text, string tip, Action invoke)
        {
            var b = new Border { Height = FieldHeight, CornerRadius = new CornerRadius(3), Cursor = Cursors.Hand,
                BorderBrush = R("InputBorderBrush"), BorderThickness = new Thickness(1), Background = R("ChipFaceBrush"),
                Padding = new Thickness(6, 0, 6, 0), ToolTip = tip,
                Child = new TextBlock { Text = text, Foreground = R("TextBrush"), FontSize = 11,
                    TextTrimming = TextTrimming.CharacterEllipsis,
                    HorizontalAlignment = HorizontalAlignment.Center, VerticalAlignment = VerticalAlignment.Center } };
            // Unified hover, respecting Replace's armed highlight.
            b.MouseEnter += (_, _) => { if (b != _replaceBtn || !_replaceArmed) b.Background = R("ChipHoverBrush"); };
            b.MouseLeave += (_, _) => { b.Background = (b == _replaceBtn && _replaceArmed) ? R("RowSelectedBrush") : R("ChipFaceBrush"); };
            b.MouseLeftButtonUp += (_, _) => invoke();
            KeyStop(b, text, tip, invoke);
            return b;
        }

#if NET48
        private static ControlTemplate MakeTextBoxTemplate()
        {
            var b = new FrameworkElementFactory(typeof(Border));
            foreach (var pair in new[] { (Border.BackgroundProperty, "Background"), (Border.BorderBrushProperty, "BorderBrush"), (Border.BorderThicknessProperty, "BorderThickness") })
                b.SetBinding(pair.Item1, new Binding(pair.Item2) { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
            b.SetValue(Border.CornerRadiusProperty, new CornerRadius(3));
            var sv = new FrameworkElementFactory(typeof(ScrollViewer)) { Name = "PART_ContentHost" };
            sv.SetValue(ScrollViewer.VerticalAlignmentProperty, VerticalAlignment.Center);
            b.AppendChild(sv);
            return new ControlTemplate(typeof(TextBox)) { VisualTree = b };
        }

        private static ControlTemplate MakeBtnTemplate()
        {
            var bf = new FrameworkElementFactory(typeof(Border), "face");
            foreach (var pair in new[] { (Border.BackgroundProperty, "Background"), (Border.BorderBrushProperty, "BorderBrush"), (Border.BorderThicknessProperty, "BorderThickness") })
                bf.SetBinding(pair.Item1, new Binding(pair.Item2) { RelativeSource = new RelativeSource(RelativeSourceMode.TemplatedParent) });
            bf.SetValue(Border.CornerRadiusProperty, new CornerRadius(4));
            var cp = new FrameworkElementFactory(typeof(ContentPresenter));
            cp.SetValue(ContentPresenter.HorizontalAlignmentProperty, HorizontalAlignment.Center);
            cp.SetValue(ContentPresenter.VerticalAlignmentProperty, VerticalAlignment.Center);
            bf.AppendChild(cp);
            var t = new ControlTemplate(typeof(Button)) { VisualTree = bf };
            // The crosshair rests in the accent, as KillerPDF's does, so the eyedropper reads as a tool.
            var normal = new Trigger { Property = ButtonBase.IsPressedProperty, Value = false };
            normal.Setters.Add(new Setter(Control.ForegroundProperty, R("PrimaryBrush")));
            t.Triggers.Add(normal);
            var hover = new Trigger { Property = UIElement.IsMouseOverProperty, Value = true };
            hover.Setters.Add(new Setter(Border.BackgroundProperty, R("InputBorderBrush"), "face"));
            t.Triggers.Add(hover);
            return t;
        }
#endif

        private static LinearGradientBrush HueStripBrush()
        {
            var g = new LinearGradientBrush { StartPoint = Services.GradientPoint.At(0, 0), EndPoint = Services.GradientPoint.At(0, 1) };
            for (int i = 0; i <= 6; i++) g.GradientStops.Add(new GradientStop(HsvToRgb(i * 60, 1, 1), i / 6.0));
            return g;
        }

        /// <summary>One color running into another, to the right or down.</summary>
        private static LinearGradientBrush Ramp(Color from, Color to, bool down)
        {
            var g = new LinearGradientBrush { StartPoint = Services.GradientPoint.At(0, 0), EndPoint = Services.GradientPoint.At(down ? 0 : 1, down ? 1 : 0) };
            g.GradientStops.Add(new GradientStop(from, 0));
            g.GradientStops.Add(new GradientStop(to, 1));
            return g;
        }

        // ---- Color math / parsing ----

        private static double Clamp01(double v) => Math.Max(0, Math.Min(1, v));

        internal static bool TryParseHex(string? s, out Color c)
        {
            c = Colors.Black;
            if (string.IsNullOrWhiteSpace(s)) return false;
            s = s!.Trim().TrimStart('#');
            if (s.Length == 3) s = string.Concat(s.Select(ch => $"{ch}{ch}"));
            if (s.Length != 6) return false;
            if (!int.TryParse(s, NumberStyles.HexNumber, CultureInfo.InvariantCulture, out int v)) return false;
            c = Color.FromRgb((byte)((v >> 16) & 0xFF), (byte)((v >> 8) & 0xFF), (byte)(v & 0xFF));
            return true;
        }

        private static (double h, double s, double v) RgbToHsv(Color c)
        {
            double r = c.R / 255.0, g = c.G / 255.0, b = c.B / 255.0;
            double max = Math.Max(r, Math.Max(g, b)), min = Math.Min(r, Math.Min(g, b)), d = max - min;
            double h = 0;
            if (d > 0.00001)
            {
                if (max == r) h = 60 * (((g - b) / d) % 6);
                else if (max == g) h = 60 * (((b - r) / d) + 2);
                else h = 60 * (((r - g) / d) + 4);
            }
            if (h < 0) h += 360;
            double s = max <= 0 ? 0 : d / max;
            return (h, s, max);
        }

        private static Color HsvToRgb(double h, double s, double v)
        {
            h = ((h % 360) + 360) % 360;
            double c = v * s, x = c * (1 - Math.Abs((h / 60.0 % 2) - 1)), m = v - c;
            double r, g, b;
            if (h < 60) { r = c; g = x; b = 0; }
            else if (h < 120) { r = x; g = c; b = 0; }
            else if (h < 180) { r = 0; g = c; b = x; }
            else if (h < 240) { r = 0; g = x; b = c; }
            else if (h < 300) { r = x; g = 0; b = c; }
            else { r = c; g = 0; b = x; }
            return Color.FromRgb((byte)Math.Round((r + m) * 255), (byte)Math.Round((g + m) * 255), (byte)Math.Round((b + m) * 255));
        }

#if NET48
        [StructLayout(LayoutKind.Sequential)] private struct POINT { public int X; public int Y; }
        [DllImport("user32.dll")] private static extern bool GetCursorPos(out POINT p);
        [DllImport("user32.dll")] private static extern IntPtr GetDC(IntPtr hwnd);
        [DllImport("user32.dll")] private static extern int ReleaseDC(IntPtr hwnd, IntPtr hdc);
        [DllImport("gdi32.dll")] private static extern uint GetPixel(IntPtr hdc, int x, int y);
#endif
    }

    /// <summary>The picker's keyboard rules, kept free of the window: Enter or Space invokes a
    /// swatch or chip, the arrows move the saturation and brightness square (left and right for
    /// saturation, up and down for brightness) and the hue strip (up and down, as it is drawn).
    /// Steps are 1 percent and 1 degree, ten times that with Shift.</summary>
    internal static class ColorPickerKeys
    {
        internal static bool Activates(Key key) => key is Key.Enter or Key.Space;

        internal static (double S, double V)? NudgeSv(Key key, bool coarse, double s, double v)
        {
            double step = coarse ? 0.1 : 0.01;
            return key switch
            {
                Key.Left => (Clamp(s - step, 1), v),
                Key.Right => (Clamp(s + step, 1), v),
                Key.Up => (s, Clamp(v + step, 1)),
                Key.Down => (s, Clamp(v - step, 1)),
                _ => null,
            };
        }

        internal static double? NudgeHue(Key key, bool coarse, double hue)
        {
            double step = coarse ? 10 : 1;
            return key switch
            {
                Key.Up => Clamp(hue - step, 360),     // red sits at the top of the strip
                Key.Down => Clamp(hue + step, 360),
                _ => null,
            };
        }

        private static double Clamp(double value, double max) => Math.Max(0, Math.Min(max, value));
    }
}
