using Avalonia;
using Avalonia.Controls;
using Avalonia.Controls.ApplicationLifetimes;
using Avalonia.Headless;
using Avalonia.Threading;
using Avalonia.VisualTree;
using Killendar.Shell;
using Xunit;

[assembly: CollectionBehavior(DisableTestParallelization = true)]

namespace Killendar.Linux.Tests
{
    /// <summary>The app itself, started as --demo starts it. TestScratch gives it a profile of its own.</summary>
    internal sealed class RealApp : App
    {
        public static AppBuilder BuildAvaloniaApp()
        {
            Args = ["--demo"];
            Program.Defaults();
            var builder = AppBuilder.Configure<RealApp>().UseSkia().With(Program.Fonts)
                .UseHeadless(new AvaloniaHeadlessPlatformOptions { UseHeadlessDrawing = false });
            // The test session sets the app up itself and leaves it without a lifetime, which is what holds the main window.
            typeof(AppBuilder).GetField("_lifetime", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!
                .SetValue(builder, new ClassicDesktopStyleApplicationLifetime());
            return builder;
        }
    }

    /// <summary>The main window on the demo calendar. The app starts once in a process, so all tests share it.</summary>
    internal sealed class RealWindow
    {
        private static readonly HeadlessUnitTestSession Session = HeadlessUnitTestSession.StartNew(typeof(RealApp), AvaloniaTestIsolationLevel.PerAssembly);
        private static RealWindow? _shared;

        internal MainWindow Window { get; } = Application.Current?.ApplicationLifetime is IClassicDesktopStyleApplicationLifetime { MainWindow: MainWindow window }
            ? window : throw new InvalidOperationException("The app started without its main window.");

        internal static Task Run(Action<RealWindow> test) => Run(real => { test(real); return Task.CompletedTask; });

        internal static Task Run(Func<RealWindow, Task> test) => Session.Dispatch(async () =>
        {
            if (_shared is not { } real)
            {
                real = new RealWindow();
                (real.Window.Width, real.Window.Height) = (1200, 800);
                real.Window.Show();
                Settle();
                _shared = real;
            }
            // A dialog without an owner takes the size the app said last, which can be from the test before.
            KillerFamily.Windowing.DialogScale.SetAppSize(real.Window, 1);
            // The day's panel may be open from the start or from the test before, and a window with it is laid out differently.
            if (typeof(MainWindow).GetField("_sidebarOpen", System.Reflection.BindingFlags.Instance | System.Reflection.BindingFlags.NonPublic)!.GetValue(real.Window) is true)
            {
                ((Killendar.Features.ISecurityHost)real.Window).CloseSidebar();
                await Task.Delay(900);   // it slides, and the window shrinks with it
                Settle();
            }
            await test(real);
            return true;
        }, CancellationToken.None);

        internal T Named<T>(string name) where T : Control => Window.GetVisualDescendants().OfType<T>().First(c => c.Name == name);

        internal static void Settle()
        {
            Dispatcher.UIThread.RunJobs();
            AvaloniaHeadlessPlatform.ForceRenderTimerTick();
            Dispatcher.UIThread.RunJobs();
        }

        /// <summary>Lets the window work until something is so.</summary>
        internal static async Task Until(Func<bool> so, string what)
        {
            for (int i = 0; i < 250; i++)
            {
                Settle();
                if (so()) return;
                await Task.Delay(20);
            }
            throw new TimeoutException($"Waited 5 seconds for {what}.");
        }

        /// <summary>Saves what the window shows, to look at, when KILLENDAR_LINUX_SHOTS names a folder.</summary>
        internal void Shoot(string name) => Shoot(Window, name);
        internal static void Shoot(TopLevel shown, string name)
        {
            Settle();
            if (Environment.GetEnvironmentVariable("KILLENDAR_LINUX_SHOTS") is { Length: > 0 } folder)
                shown.CaptureRenderedFrame()?.Save(Path.Combine(folder, name + ".png"), Avalonia.Media.Imaging.PngBitmapEncoderOptions.Default);
        }
    }
}
