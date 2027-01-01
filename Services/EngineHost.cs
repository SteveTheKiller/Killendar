using System.Runtime.CompilerServices;
using System.Windows;

namespace Killendar.Services
{
    /// <summary>
    /// Connects Killendar.Engine to the app's translations, theme and reading direction. It runs
    /// when this assembly loads, so the engine has the app's answers before any startup path, a
    /// command line switch or the uninstall prompt included, can ask for them.
    /// </summary>
    internal static class EngineHost
    {
        [ModuleInitializer]
        internal static void Connect()
        {
            UiText.Lookup = key => Application.Current?.TryFindResource(key) as string;
            HtmlExport.ThemeKey = () => HtmlExport.KeyOf(ThemeManager.Current.ToString(), ThemeManager.AccentChoiceFor(ThemeManager.Current).ToString());
            DateFormatManager.InterfaceIsRightToLeft = () => LayoutDirection.Current == FlowDirection.RightToLeft;
        }
    }
}
