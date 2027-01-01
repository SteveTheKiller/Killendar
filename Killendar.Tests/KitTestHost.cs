using System;
using System.IO;
using System.Reflection;
using System.Runtime.CompilerServices;
using System.Threading;
using System.Windows;
using Killendar.Services;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>Shared plumbing for the kit regression tests: a one-shot STA thread with an
    /// Application, source readers, and reflection helpers for internal kit members.</summary>
    internal static class KitTestHost
    {
        private static readonly object Gate = new object();

        public static void Sta(Action body, bool needApp = false, int seconds = 30)
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    if (needApp) TestApplication.Ensure();
                    body();
                }
                catch (Exception ex) { failure = ex; }
                finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(seconds)), "The kit test hung.");
            if (failure != null) throw new InvalidOperationException(failure.ToString());
        }

        /// <summary>Runs a body under an Application with Killendar's theme engine and styles, saving nothing. A process
        /// can do this once, so it is for the fixtures that ScratchUiProcess starts.</summary>
        public static void Themed(Action<Application> body, int seconds = 30) => Sta(() =>
        {
            // Creating the Application makes pack: addresses readable, and ThemeManager's static fields need that. A
            // Release build can fill those fields as soon as a method that uses ThemeManager starts, before the
            // method's first line, so this method never names ThemeManager and calls the ones that do afterward.
            var app = new Application { ShutdownMode = ShutdownMode.OnExplicitShutdown };
            // Asked of the app's own type, which loads Killendar.exe: the resources are looked up by its name.
            string killendar = typeof(App).Assembly.GetName().Name!;
            foreach (string resource in new[] { "Themes/Dark.xaml", "Controls/Controls.xaml", "Controls/AppStyles.xaml", "Strings/en-US.xaml" })
                app.Resources.MergedDictionaries.Add(new ResourceDictionary { Source = new Uri("/" + killendar + ";component/" + resource, UriKind.Relative) });
            ConfigureTheme();
            body(app);
        }, seconds: seconds);

        [MethodImpl(MethodImplOptions.NoInlining)]
        private static void ConfigureTheme()
        {
            AppTheme.Configure();
            ThemeManager.GetSetting = _ => null!;
            ThemeManager.SetSetting = (_, _) => { };
        }

        public static string Root()
        {
            for (var dir = new DirectoryInfo(AppContext.BaseDirectory); dir != null; dir = dir.Parent)
                if (File.Exists(Path.Combine(dir.FullName, "Killendar.csproj"))) return dir.FullName;
            throw new InvalidOperationException("Killendar.csproj was not found above the test output.");
        }

        public static string Source(string relative) => File.ReadAllText(Path.Combine(Root(), relative));

        public static Type AppType(string fullName) =>
            typeof(App).Assembly.GetType(fullName, throwOnError: false)
            ?? throw new InvalidOperationException("Type not found: " + fullName);

        /// <summary>Invokes a static method of a kit type, asserting it exists.</summary>
        public static object? CallStatic(Type type, string name, params object?[] args)
        {
            var method = Array.Find(type.GetMethods(BindingFlags.Static | BindingFlags.Public | BindingFlags.NonPublic),
                one => one.Name == name && one.GetParameters().Length == args.Length);   // some have a second form with more of them
            Assert.True(method != null, type.Name + "." + name + " does not exist.");
            return method!.Invoke(null, args);
        }
    }
}
