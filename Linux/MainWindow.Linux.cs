// The window's own Linux half: its frame, and what the shared shell files call that is not part of this port.
using System.Windows.Input;
using Avalonia.Markup.Xaml;
using Avalonia.VisualTree;
using KillerFamily.Compat;
using KillerFamily.Controls;
using Killendar.Controls;
using Killendar.Services;

namespace Killendar.Shell;

// ---- Window frame: Chrome.cs, rewritten (its Windows version is Win32 calls) ----
public partial class MainWindow : Features.About.IAboutDraftGuard
{
    private void InitializeLinux()
    {
        WindowDecorations = Avalonia.Controls.WindowDecorations.None;
        WindowShadow.Give(this);
        // The edges size the window, as wide as in MainWindow.xaml, whose own line for it isn't translated.
        System.Windows.Shell.WindowChrome.SetWindowChrome(this, new System.Windows.Shell.WindowChrome { ResizeBorderThickness = new Thickness(8) });
        TextOptions.SetTextRenderingMode(this, TextRenderingMode.Antialias);   // gray smoothing, as the Windows app draws
        HookEvents();
        _ = (SidebarCol, RailCol);
        // Avalonia measures nothing again when rounding comes back on. A name laid out at another app size kept its fraction
        // of a pixel at 100%, and moved everything beside it off the pixels.
        TitleBarParts.PropertyChanged += (_, e) =>
        {
            if (e.Property != Avalonia.Layout.Layoutable.UseLayoutRoundingProperty) return;
            foreach (var part in Avalonia.VisualTree.VisualExtensions.GetVisualDescendants(TitleBarParts)) (part as Avalonia.Layout.Layoutable)?.InvalidateMeasure();
        };
        foreach (var icon in new[] { WordmarkTitleIcon, PlainTitleIcon, WhatsNewTitleIcon }) icon.Source = AppIcon.Main;
        using (var icon = Avalonia.Platform.AssetLoader.Open(new Uri("avares://Killendar/Resources/kd-icon.ico"))) Icon = new WindowIcon(icon);
        ViewHost.ClipToBounds = false;   // the calendar's shadow falls outside it (Program.Defaults)
        TitleBarGrid.Background = Brushes.Transparent;   // so its empty parts take the pointer
        TitleBarGrid.PointerPressed += (_, e) =>
        {
            if (!e.GetCurrentPoint(this).Properties.IsLeftButtonPressed || InChrome(e.Source as Visual)) return;
            if (e.ClickCount == 2) MaximizeBtn_Click(this, new RoutedEventArgs());
            else BeginMoveDrag(e);
        };
        // The grip changes its corner with the language, and its pointer shows that corner's diagonal.
        foreach (var grip in new[] { ResizeGripDots, ResizeGripLines })
        {
            grip.Cursor = LayoutDirection.GripCursor(grip.FlowDirection);
            grip.PropertyChanged += (_, e) => { if (e.Property == FlowDirectionProperty) grip.Cursor = LayoutDirection.GripCursor(grip.FlowDirection); };
        }
        InitializeSystemMenu();
        InitializeDockList();
        Loaded += (_, _) => StartOptions();
    }

    /// <summary>After an update that couldn't put the new AppImage in place, the old one says so as it opens, as the Windows app does
    /// (Features/About/UpdateResult.cs).</summary>
    private void TellFailedUpdate()
    {
        if (!LinuxUpdate.TakeFailedSwap(out string? version)) return;
        LinuxUpdate.FailedSwapTold = true;
        string still = string.Format(Loc("Str_UpdateResult_StillOn"), "v" + AppInfo.Version), page = Loc("Str_UpdateResult_Page"), close = Loc("Str_Sys_Close");
        var dialog = version == null ? new ConfirmDialog(still, "", page, close) : new ConfirmDialog(string.Format(Loc("Str_UpdateResult_Failed"), "v" + version), still, page, close);
        dialog.Owner = this;
        dialog.ShowDialog();
        if (dialog.Confirmed) WebLink.Open(UpdateService.ReleasesUrl);
    }

    private static bool InChrome(Visual? at)
    {
        for (; at != null; at = at.GetVisualParent())
            if (at is StyledElement e && Wpf.GetInChrome(e)) return true;
        return false;
    }
    private void MainWindow_SourceInitialized(object? sender, EventArgs e) { }
    private void InitChromeExtras() { }
    private void RestoreWindowPlacement()
    {
        WindowPlacement.Restore(this, ThemeManager.GetSetting);
        if (App.OnWayland && ThemeManager.GetSetting("WindowPlacement")?.EndsWith(",1", StringComparison.Ordinal) == true) _normalPlace = RestoreBounds;
    }

    // ---- Maximized, over a time in the tray ----
    /// <summary>Where a window that hid while it was maximized goes back to once it isn't maximized anymore.</summary>
    private Rect? _normalPlace;

    /// <summary>Hidden, the window can be ended without showing again, so its place is saved here.</summary>
    public override void Hide()
    {
        if (IsVisible)
        {
            SavePlacement();
            _normalPlace = WindowPlacement.IsMaximized(this) ? _normalPlace ?? RestoreBounds : null;
        }
        base.Hide();
    }

    /// <summary>Shown again, the window is maximized if it was. An X11 desktop forgets that as the window hides, and reads it
    /// again as the window appears. Under Wayland the window that appears is a new one, also the first time, and can only ask
    /// once it is there.</summary>
    public override void Show()
    {
        if (IsVisible || _normalPlace is not { } normal) { base.Show(); return; }
        if (!App.OnWayland)
        {
            // It keeps the size it hid with. One that asks for its normal size just then is drawn smaller than the desktop makes it.
            WindowState = WindowState.Maximized;
            base.Show();
            return;
        }
        _normalPlace = null;
        (Width, Height) = (normal.Width, normal.Height);
        base.Show();
        WindowState = WindowState.Maximized;
    }

    /// <summary>Puts the window in its normal place, which an X11 desktop no longer knows once it was hidden. It moves while it
    /// is hidden, and gets its size back when it stops being maximized.</summary>
    private void TakeNormalPlace()
    {
        if (_normalPlace is not { } normal) return;
        if (!IsVisible) { Position = new((int)normal.X, (int)normal.Y); return; }
        _normalPlace = null;
        (Width, Height) = (normal.Width, normal.Height);
    }

    // Maximized ever since it hid, the window still has the place that was saved then.
    private void SavePlacement() { if (IsVisible && _normalPlace == null) WindowPlacement.Save(this, ThemeManager.SetSetting); }

    private void MinimizeBtn_Click(object? sender, RoutedEventArgs e) => WindowState = WindowState.Minimized;
    private void MaximizeBtn_Click(object? sender, RoutedEventArgs e) => WindowState = WindowState == WindowState.Maximized ? WindowState.Normal : WindowState.Maximized;
    private void CloseBtn_Click(object? sender, RoutedEventArgs e) => Close();
    // A window minimized from maximized comes back maximized, as Chrome.Extras.cs does it on Windows.
    private WindowState _stateBeforeMinimize = WindowState.Normal;
    private bool _restoringFromMinimize;
    protected override void OnStateChanged(EventArgs e)
    {
        base.OnStateChanged(e);   // locking on minimize listens for it
        if (WindowState == WindowState.Minimized) { _restoringFromMinimize = true; return; }
        bool unmaximized = WindowState == WindowState.Normal && _stateBeforeMinimize == WindowState.Maximized;
        bool maximizeAgain = _restoringFromMinimize && unmaximized && IsVisible;
        _restoringFromMinimize = false;
        if (maximizeAgain) { WindowState = WindowState.Maximized; return; }
        _stateBeforeMinimize = WindowState;
        if (unmaximized) TakeNormalPlace();
        if (MaximizeBtn == null) return;   // a saved maximized state arrives while the window is still being made
        MaximizeBtn.Content = WindowState == WindowState.Maximized ? "" : "";
    }
    private void Hyperlink_RequestNavigate(object? sender, System.Windows.Navigation.RequestNavigateEventArgs e)
    {
        try { System.Diagnostics.Process.Start(new System.Diagnostics.ProcessStartInfo(e.Uri.AbsoluteUri) { UseShellExecute = true }); }
        catch (Exception error) when (error is System.ComponentModel.Win32Exception or InvalidOperationException) { }
        e.Handled = true;
    }
    private void ResizeGrip_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (WindowState != WindowState.Normal || e.Pressed == null) return;
        e.Handled = true;
        BeginResizeDrag(FlowDirection == FlowDirection.RightToLeft ? WindowEdge.SouthWest : WindowEdge.SouthEast, e.Pressed);
    }
    private void Toolbar_MouseDown(object sender, MouseButtonEventArgs e)
    {
        if (e.ChangedButton != MouseButton.Left || e.Pressed == null) return;
        e.Handled = true;
        BeginMoveDrag(e.Pressed);
    }
    private void FadeInContent() => Anim.FadeIn(RootGrid);
    private void ApplyGrainTexture() => GrainTexture.Apply(this, "GrainBrush", "TitleGrainBrush", "ToolbarGrainBrush", "StatusGrainBrush", "FlyoutGrainBrush");

    // Closing asks about an open draft, as Chrome.Extras.cs does on Windows.
    internal bool ConfirmDraftBeforeExit() => _security.IsLocked ? DiscardLockedDraft() : _appointments.ConfirmReplace();
    bool Features.About.IAboutDraftGuard.ConfirmDraftBeforeExit() => ConfirmDraftBeforeExit();
    /// <summary>Set once the draft and the tray are settled and only the fade is left. The close that ends the fade then
    /// goes straight through, so it neither asks again nor turns an Exit into a trip to the tray.</summary>
    private bool _closeFaded;
    protected override void OnClosing(System.ComponentModel.CancelEventArgs e)
    {
        // Signing out and Shutdown end the program whatever is answered, so they ask nothing and wait for no fade.
        bool ending = e is WindowClosingEventArgs { CloseReason: WindowCloseReason.ApplicationShutdown or WindowCloseReason.OSShutdown };
        if (!ending && !_closeFaded)
        {
            // A desktop can close the window behind a dialog, which then gets its answer first.
            if (_tray.AskingDialog() is { } dialog) { e.Cancel = true; dialog.Activate(); return; }
            // Asked before the tray hides the window: a hidden one is ended without a question, so it never holds a draft.
            if (!ConfirmDraftBeforeExit()) { e.Cancel = true; return; }
            if (_tray.KeepRunning(e)) return;
            if (Anim.FadeOutAndClose(this, ref _closeFaded)) { e.Cancel = true; return; }
        }
        base.OnClosing(e);
        // Saved here, because a closed window no longer knows where it was.
        if (!e.Cancel) SavePlacement();
    }

    // ---- Start options for the render checks ----
    private void StartOptions()
    {
        if (App.Args.Contains("--max")) WindowState = WindowState.Maximized;
        if (App.Option("scale") is { } scale) ApplyAppScale(double.Parse(scale, System.Globalization.CultureInfo.InvariantCulture));
    }
}

// ---- Not part of this port: each says so in the status line rather than doing nothing ----
public partial class MainWindow
{
    private readonly bool _installing = false;
    // Avalonia gives no field to a named column; the dock moves these about, so they are taken once, in the XAML's order.
    private ColumnDefinition SidebarCol => field ??= ScaleHost.ColumnDefinitions[0];
    private ColumnDefinition RailCol => field ??= ScaleHost.ColumnDefinitions[1];
    private void SyncCaptionHeight() { }   // the title bar handles its own presses here
    private void RefreshPortableBadge() => PortableBadge.Visibility = System.Windows.Visibility.Collapsed;
    private void Later(string what) => StatusText.Text = what + " is not in this build yet.";
    private void Install_Click(object sender, RoutedEventArgs e) => Later("Installing");
}
