using System;
using System.IO;
using System.Threading;
using System.Windows;
using System.Windows.Controls;
using System.Windows.Media;
using System.Windows.Media.Imaging;
using Killendar.Controls;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>The boxes in the password prompt are as tall as the app's text boxes and have their fill. The prompt is never shown.</summary>
    [Collection("Calendar settings")]
    public sealed class PasswordBoxLookTests
    {
        [Fact]
        public void APasswordBoxLooksLikeATextBox() => ScratchUiProcess.Run(typeof(PasswordBoxLookFixture));
    }

    public sealed class PasswordBoxLookFixture
    {
        public void Run()
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    System.IO.Packaging.PackUriHelper.Create(new Uri("file:///password.html"));
                    Check();
                }
                catch (Exception ex) { failure = ex; }
                finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.True(thread.Join(60000), "The password box check exceeded its deadline.");
            if (failure != null) throw new InvalidOperationException(failure.ToString());
        }

        private static void Check()
        {
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            foreach (string resource in new[] { "Themes/Dark.xaml", "Controls/Controls.xaml", "Controls/AppStyles.xaml", "Strings/en-US.xaml" })
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/Killendar;component/" + resource, UriKind.Relative) });
            AppTheme.Configure();
            string wrong = "";
            foreach (Theme theme in new[] { Theme.Dark, Theme.Light, Theme.SE98 })
            {
                ThemeManager.Apply(theme);
                var dialog = new PasswordDialog("Set a password for Family", "Killendar asks for it when you open the calendar.", "Set password", showConfirm: true);
                var root = (ContentControl)dialog.FindName("RootBorder");
                root.Opacity = 1;
                foreach (string name in new[] { "PwBox", "PwConfirmBox" }) ((PasswordBox)dialog.FindName(name)).Password = "opensesame";
                var text = new TextBox { Text = "opensesame", Style = (Style)app.FindResource("DarkTextBox") };
                text.Measure(new Size(300, 300));
                root.Measure(new Size(372, 1000));
                root.Arrange(new Rect(root.DesiredSize));
                root.UpdateLayout();
                if (Environment.GetEnvironmentVariable("KILLENDAR_SNAPSHOTS") is { Length: > 0 } folder)
                {
                    var shot = new RenderTargetBitmap((int)root.ActualWidth, (int)root.ActualHeight, 96, 96, PixelFormats.Pbgra32);
                    shot.Render(root);
                    var png = new PngBitmapEncoder { Frames = { BitmapFrame.Create(shot) } };
                    using var file = File.Create(Path.Combine(folder, "password-" + theme + ".png"));
                    png.Save(file);
                }
                foreach (string name in new[] { "PwBox", "PwConfirmBox" })
                {
                    var box = (PasswordBox)dialog.FindName(name);
                    Color fill = ((SolidColorBrush)app.FindResource("TextFieldBrush")).Color, its = ((SolidColorBrush)box.Background).Color;
                    if (box.ActualHeight != text.DesiredSize.Height || its != fill)
                        wrong += $"{theme}: {box.ActualHeight} px and {its}, not {text.DesiredSize.Height} px and {fill}\n";
                }
            }
            app.Shutdown();
            Assert.True(wrong == "", wrong);
        }
    }
}
