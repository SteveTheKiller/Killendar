using System;
using System.IO;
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
}
