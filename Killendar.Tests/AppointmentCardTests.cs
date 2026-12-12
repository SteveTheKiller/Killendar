using System;
using System.Linq;
using System.Threading;
using System.Windows;
using System.Windows.Automation;
using System.Windows.Controls;
using System.Windows.Controls.Primitives;
using Killendar.Controls;
using KillerFamily.Controls;
using Killendar.Models;
using Killendar.Views;
using Xunit;

namespace Killendar.Tests
{
    /// <summary>An appointment's right-click menu is a family card: the appointment's own title on
    /// top with Delete in the header, then tiles for Open, Edit and Duplicate. Another
    /// Killendar's appointment is read only, so only Open stays lit.</summary>
    [Collection("Calendar settings")]
    public sealed class AppointmentCardTests
    {
        private static CalendarEvent Appointment(string source = "", Guid? series = null) => new()
        {
            Title = "Dentist",
            Location = "Main St",
            Start = new DateTime(2026, 11, 16, 9, 0, 0),
            End = new DateTime(2026, 11, 16, 10, 0, 0),
            SourceCalendar = source,
            SourceColor = source.Length > 0 ? "#3366CC" : "",
            SeriesId = series,
        };

        [Fact]
        public void TheCardIsNamedForTheAppointmentAndOffersEveryAction() => OnSta(() =>
        {
            var card = CalendarChrome.AppointmentCard(Appointment(), other: false, _ => { });

            Assert.Equal("Dentist", AutomationProperties.GetName((MenuItem)card.Items[0]));
            Assert.Equal("Ctrl+Delete", AutomationProperties.GetAcceleratorKey(HeaderDelete(card)!));
            Assert.Equal(["Enter", "", "Ctrl+D"],
                Tiles(card).Select(b => AutomationProperties.GetAcceleratorKey(b)).ToArray());
            Assert.Contains("(Ctrl+D)", (string)Tiles(card)[2].ToolTip);
        });

        [Fact]
        public void AnotherKillendarsAppointmentOffersOpenAlone() => OnSta(() =>
        {
            var card = CalendarChrome.AppointmentCard(Appointment("Work"), other: true, _ => { });
            Assert.Single(Tiles(card), b => b.IsEnabled);
            Assert.True(Tiles(card)[0].IsEnabled);
            Assert.False(HeaderDelete(card)!.IsEnabled);
        });

        [Fact]
        public void OneDateOfASeriesAsksWhichToEdit() => OnSta(() =>
        {
            static CardTile[] Built(CalendarEvent ev, bool other = false)
            {
                CardTile[] tiles = [];
                CalendarChrome.AppointmentCard(ev, other, _ => { }, (_, list) => tiles = [.. list]);
                return tiles;
            }
            var plain = Appointment();
            var dated = Appointment(series: Guid.NewGuid());
            var ran = new System.Collections.Generic.List<(string Action, CalendarEvent Event)>();
            var keepEdit = CalendarChrome.EditRequested;
            var keepSeries = CalendarChrome.EditSeriesRequested;
            try
            {
                CalendarChrome.EditRequested = e => ran.Add(("once", e));
                CalendarChrome.EditSeriesRequested = e => ran.Add(("series", e));

                // An appointment that doesn't repeat has nothing to ask.
                Assert.Equal(3, Built(plain).Length);
                Assert.Null(Built(plain)[1].FlyoutTiles);
                Built(plain)[1].Run!();

                Assert.Equal(3, Built(dated).Length);
                var choices = Assert.Single(Built(dated)[1].FlyoutTiles!);
                Assert.Equal([Services.LocaleManager.Loc("Str_Ctx_EditOnce"), Services.LocaleManager.Loc("Str_Ctx_EditSeries")], choices.Select(t => t.Caption).ToArray());
                foreach (var choice in choices) choice.Run!();
                Assert.Equal([("once", plain), ("once", dated), ("series", dated)], ran);

                Assert.False(Built(dated, other: true)[1].Enabled);
            }
            finally
            {
                CalendarChrome.EditRequested = keepEdit;
                CalendarChrome.EditSeriesRequested = keepSeries;
            }
        });

        [Fact]
        public void TheTilesRunTheActionForThisAppointment() => OnSta(() =>
        {
            var ev = Appointment();
            CalendarEvent? opened = null, deleted = null, copied = null;
            var keepDelete = CalendarChrome.DeleteRequested;
            var keepDuplicate = CalendarChrome.DuplicateRequested;
            try
            {
                CalendarChrome.DeleteRequested = e => deleted = e;
                CalendarChrome.DuplicateRequested = e => copied = e;
                var card = CalendarChrome.AppointmentCard(ev, other: false, e => opened = e);
                Click(Tiles(card)[0]);
                Click(Tiles(card)[2]);
                Click(HeaderDelete(card)!);
            }
            finally
            {
                CalendarChrome.DeleteRequested = keepDelete;
                CalendarChrome.DuplicateRequested = keepDuplicate;
            }
            Assert.Same(ev, opened);
            Assert.Same(ev, copied);
            Assert.Same(ev, deleted);
        });

        [Fact]
        public void TheCardHoldsTilesAndNoTextRows() => OnSta(() =>
        {
            var card = CalendarChrome.AppointmentCard(Appointment(series: Guid.NewGuid()), other: false, _ => { });
            Assert.Equal(2, card.Items.Count);
            Assert.DoesNotContain(card.Items.OfType<object>(), i => i is Separator);
        });

        private static void Click(Button b) => b.RaiseEvent(new RoutedEventArgs(ButtonBase.ClickEvent));

        private static Button? HeaderDelete(ContextMenu card) =>
            KillendarCards.Buttons(card).FirstOrDefault(b => Equals(b.Tag, KillendarCards.HeaderDeleteTag));

        // The tiles leave out the header's Delete and the kit's customize pencil, which every editable card carries.
        private static Button[] Tiles(ContextMenu card) =>
            KillendarCards.Buttons(card).Where(b => !Equals(b.Tag, KillendarCards.HeaderDeleteTag)
                && !Equals(b.ToolTip, Killendar.Services.LocaleManager.Loc("Str_Card_Edit"))).ToArray();

        private static void OnSta(Action body)
        {
            Exception? failure = null;
            var thread = new Thread(() =>
            {
                try
                {
                    TestApplication.Ensure();
                    body();
                }
                catch (Exception ex) { failure = ex; }
                finally { System.Windows.Threading.Dispatcher.CurrentDispatcher.InvokeShutdown(); }
            });
            thread.SetApartmentState(ApartmentState.STA);
            thread.Start();
            Assert.True(thread.Join(TimeSpan.FromSeconds(20)), "The appointment card test hung.");
            if (failure != null) throw new InvalidOperationException(failure.ToString());
        }
    }
}
