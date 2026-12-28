using Avalonia;
using Avalonia.Controls;
using Avalonia.VisualTree;
using Killendar.Controls;
using Killendar.Services;
using Xunit;
using PasswordBox = KillerFamily.Compat.PasswordBox;

namespace Killendar.Linux.Tests
{
    /// <summary>The boxes in the password prompt are as tall as the app's text boxes and have their fill.</summary>
    public sealed class PasswordBoxLookTests
    {
        [Fact]
        public Task APasswordBoxLooksLikeATextBox() => RealWindow.Run(async _ =>
        {
            var before = ThemeManager.Current;
            string wrong = "";
            try
            {
                foreach (var theme in new[] { Theme.Dark, Theme.Light, Theme.SE98 })
                {
                    ThemeManager.Apply(theme);
                    var dialog = new PasswordDialog("Set a password for Family", "Killendar asks for it when you open the calendar.", "Set password", showConfirm: true);
                    dialog.Show();
                    var boxes = dialog.GetVisualDescendants().OfType<PasswordBox>().ToList();
                    foreach (var box in boxes) box.Password = "opensesame";
                    await RealWindow.Until(() => dialog.Opacity == 1, "the prompt to be there");
                    RealWindow.Shoot(dialog, "password-" + theme);
                    Assert.Equal(2, boxes.Count);
                    foreach (var box in boxes)
                    {
                        // In 98SE the fill has film grain, so it's a picture there and not a color.
                        object? fill = Application.Current!.FindResource("TextFieldBrush"), its = box.Background;
                        if (box.Bounds.Height != (theme == Theme.SE98 ? 22 : 26) || its != fill) wrong += $"{theme}: {box.Bounds.Height} px and {its}, not {fill}\n";
                    }
                    dialog.Close();
                }
                Assert.True(wrong == "", wrong);
            }
            finally { ThemeManager.Apply(before); }
        });
    }
}
