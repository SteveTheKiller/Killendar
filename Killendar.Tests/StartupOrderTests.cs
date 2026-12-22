using System;
using System.Collections.Generic;
using System.Threading;
using System.Windows.Threading;
using Killendar.Shell;
using Xunit;

namespace Killendar.Tests
{
    public sealed class StartupOrderTests
    {
        /// <summary>The unlock prompt is modal, so it runs its own message loop while the calendar opens. What the last
        /// update has to tell must not come up over it.</summary>
        [Fact]
        public void TheUpdateMessageWaitsForTheUnlockPrompt()
        {
            var order = new List<string>();
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    var dispatcher = Dispatcher.CurrentDispatcher;
                    var loop = new DispatcherFrame();
                    MainWindow.QueueStartup(dispatcher, () =>
                    {
                        order.Add("prompt opens");
                        var prompt = new DispatcherFrame();
                        var typed = new DispatcherTimer(TimeSpan.FromMilliseconds(200), DispatcherPriority.Normal,
                            (_, _) => prompt.Continue = false, dispatcher);
                        Dispatcher.PushFrame(prompt);
                        typed.Stop();
                        order.Add("prompt closes");
                    }, () => { order.Add("message"); loop.Continue = false; });
                    Dispatcher.PushFrame(loop);
                }
                catch (Exception error) { failure = error; }
            }) { IsBackground = true };
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.True(thread.Join(10000), "The startup steps didn't finish.");
            Assert.Null(failure);
            Assert.Equal(new[] { "prompt opens", "prompt closes", "message" }, order);
        }
    }
}
