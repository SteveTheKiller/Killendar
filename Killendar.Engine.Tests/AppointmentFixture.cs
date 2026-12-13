using System;
using System.IO;
using System.Runtime.CompilerServices;
using Killendar.Services;

namespace Killendar.Tests
{
    /// <summary>A scratch calendar. Killendar.Tests has its own, which adds the app's editor.</summary>
    internal sealed class AppointmentFixture : IDisposable
    {
        private readonly string _root = Path.Combine(TestScratch.Root, Guid.NewGuid().ToString("N"));
        internal readonly EventStore Store = new();

        internal AppointmentFixture()
        {
            Directory.CreateDirectory(_root);
            Store.Open(Path.Combine(_root, "calendar.kcal"));
        }

        public void Dispose() { Store.Close(); Directory.Delete(_root, true); }
    }

    internal static class EngineStart
    {
        /// <summary>A test may ask .NET for a Windows code page before it calls the engine, whose
        /// own start registers them.</summary>
        [ModuleInitializer]
        internal static void Run() =>
            RuntimeHelpers.RunModuleConstructor(typeof(EventStore).Module.ModuleHandle);
    }
}
