using Android.App;
using Android.Content;
using Android.OS;
using Killendar.Screens;

namespace Killendar.Phone
{
    /// <summary>
    /// Shows the reminders of <see cref="ReminderBook"/> and has the phone wake the app for the next one, or to look for what
    /// other devices have changed (<see cref="CheckTimes"/>). Only one alarm is ever set. Whatever happens calls Update, which
    /// puts everything right again.
    /// </summary>
    internal static class ReminderAlarms
    {
        internal const string Key = "reminder", Minutes = "minutes";
        private const string Channel = "reminders";
        private const int One = 1;   // the tag tells notifications apart
        private const int All = 2;   // what holds them together

        internal static void Update(Context context)
        {
            try
            {
                var now = DateTime.UtcNow;
                Show(context, ReminderBook.Due(now));
                Wake(context, CheckBook.Next(now));
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Android.Util.Log.Error("Killendar", ex.ToString()); }
        }

        /// <summary>Asks the other devices what is new, then puts the reminders right again. Android keeps the phone awake until
        /// the end of this, but lets an app that it has just woken use the internet for no more than about ten seconds.</summary>
        internal static async void Look(Context context, BroadcastReceiver.PendingResult? awake, int seconds)
        {
            try
            {
                await Checks.Run(new QuietHost(context.ApplicationContext!), TimeSpan.FromSeconds(seconds));
                Update(context);
            }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Android.Util.Log.Error("Killendar", ex.ToString()); }
            finally { awake?.Finish(); }
        }

        private static NotificationManager Manager(Context context) => (NotificationManager)context.GetSystemService(Context.NotificationService)!;

        internal static bool MayShow(Context context) => Manager(context).AreNotificationsEnabled();

        private static void Show(Context context, List<PlannedReminder> due)
        {
            var manager = Manager(context);
            var active = manager.GetActiveNotifications() ?? [];
            var there = active.Where(n => n.Id == One && n.Tag != null).Select(n => n.Tag!).ToHashSet();
            foreach (string gone in there.Except(due.Select(d => d.Key))) manager.Cancel(gone, One);
            // Shown and not there anymore: it was answered, and the answer is on its way.
            var show = due.Where(d => !d.Shown || there.Contains(d.Key)).ToList();
            if (show.Count == 0) manager.Cancel(All);
            if (due.Count == 0 || !manager.AreNotificationsEnabled()) return;

            var words = ReminderBook.Words;
            manager.CreateNotificationChannel(new NotificationChannel(Channel, words.Channel, NotificationImportance.High));
            // Android 16 puts the notifications of an app together by itself, from the second one on, and takes that one's sound
            // away. Not if the app has done it already. This one makes no sound and isn't seen while there's only one reminder.
            if (show.Count > 0 && !active.Any(n => n.Id == All))
            {
                using var all = new Notification.Builder(context, Channel);
                all.SetSmallIcon(Resource.Drawable.reminder).SetGroup(Channel).SetGroupSummary(true).SetGroupAlertBehavior(NotificationGroupAlertBehavior.Children)
                    .SetCategory(Notification.CategoryReminder).SetAutoCancel(true);
                manager.Notify(All, all.Build());
            }
            foreach (var one in show)
            {
                using var builder = new Notification.Builder(context, Channel);
                builder.SetSmallIcon(Resource.Drawable.reminder).SetGroup(Channel).SetContentTitle(one.Title).SetContentText(one.Text.Replace('\n', ' '))
                    .SetStyle(new Notification.BigTextStyle().BigText(one.Text))
                    .SetCategory(Notification.CategoryReminder).SetOnlyAlertOnce(one.Shown).SetAutoCancel(true)
                    .SetWhen(new DateTimeOffset(one.StartUtc).ToUnixTimeMilliseconds()).SetShowWhen(true)
                    .SetContentIntent(Open(context, one.Key)).SetDeleteIntent(Answer(context, one.Key, 0));
                foreach (var (text, minutes) in new[] { (words.SnoozeShort, ReminderBook.ShortSnooze), (words.SnoozeLong, ReminderBook.LongSnooze), (words.Dismiss, 0) })
                    builder.AddAction(new Notification.Action.Builder(null, text, Answer(context, one.Key, minutes)).Build());
                manager.Notify(one.Key, One, builder.Build());
            }
            ReminderBook.MarkShown(due.Select(d => d.Key));
        }

        private static PendingIntent Open(Context context, string key)
        {
            var open = new Intent(context, typeof(MainActivity)).SetAction(Key + "|" + key).PutExtra(Key, key).AddFlags(ActivityFlags.NewTask);
            return PendingIntent.GetActivity(context, 0, open, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;
        }

        // The action makes each one another intent for Android, which does not look at the extras.
        private static PendingIntent Answer(Context context, string key, int minutes)
        {
            var answer = new Intent(context, typeof(ReminderAnswered)).SetAction(minutes + "|" + key).PutExtra(Key, key).PutExtra(Minutes, minutes);
            return PendingIntent.GetBroadcast(context, 0, answer, PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;
        }

        private static void Wake(Context context, DateTime? next)
        {
            var alarms = (AlarmManager)context.GetSystemService(Context.AlarmService)!;
            var wake = PendingIntent.GetBroadcast(context, 0, new Intent(context, typeof(ReminderDue)), PendingIntentFlags.Immutable | PendingIntentFlags.UpdateCurrent)!;
            if (next is not { } time) { alarms.Cancel(wake); return; }
            long at = new DateTimeOffset(time).ToUnixTimeMilliseconds();
            // On Android 12 the person can take the permission away. The reminder then comes some minutes late.
            if (!OperatingSystem.IsAndroidVersionAtLeast(31) || alarms.CanScheduleExactAlarms()) alarms.SetExactAndAllowWhileIdle(AlarmType.RtcWakeup, at, wake);
            else alarms.SetAndAllowWhileIdle(AlarmType.RtcWakeup, at, wake);
        }
    }

    /// <summary>The time of the next reminder has come, or the time to look for changes. The reminders go first.</summary>
    [BroadcastReceiver(Name = "net.killendar.ReminderDue", Exported = false)]
    public sealed class ReminderDue : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent)
        {
            bool look = false;
            try { look = CheckBook.Rang(DateTime.UtcNow); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Android.Util.Log.Error("Killendar", ex.ToString()); }
            ReminderAlarms.Update(context!);
            if (look) ReminderAlarms.Look(context!, GoAsync(), 8);
        }
    }

    /// <summary>A button on a notification, or the swipe that takes one away.</summary>
    [BroadcastReceiver(Name = "net.killendar.ReminderAnswered", Exported = false)]
    public sealed class ReminderAnswered : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent)
        {
            if (intent?.GetStringExtra(ReminderAlarms.Key) is not { } key) return;
            int minutes = intent.GetIntExtra(ReminderAlarms.Minutes, 0);
            try { if (minutes > 0) ReminderBook.Snooze(key, minutes, DateTime.UtcNow); else ReminderBook.Dismiss(key); }
            catch (Exception ex) when (ex is not OutOfMemoryException) { Android.Util.Log.Error("Killendar", ex.ToString()); }
            ReminderAlarms.Update(context!);
            // The other devices show the same reminder right now. Android calls an app hung that takes ten seconds for a button.
            if (CheckBook.IsWanted) ReminderAlarms.Look(context!, GoAsync(), 6);
        }
    }

    /// <summary>Android has forgotten the alarm, or the clock is another one. A restart and an update of the app also take away what
    /// was shown, and nobody has answered that.</summary>
    [BroadcastReceiver(Name = "net.killendar.RemindersAgain", Exported = true)]
    [IntentFilter([Intent.ActionBootCompleted, Intent.ActionMyPackageReplaced, Intent.ActionTimeChanged, Intent.ActionTimezoneChanged, AlarmManager.ActionScheduleExactAlarmPermissionStateChanged])]
    public sealed class RemindersAgain : BroadcastReceiver
    {
        public override void OnReceive(Context? context, Intent? intent)
        {
            // .NET goes on with the time zone it started in.
            TimeZoneInfo.ClearCachedData();
            if (intent?.Action is Intent.ActionBootCompleted or Intent.ActionMyPackageReplaced) ReminderBook.ForgetShown();
            ReminderAlarms.Update(context!);
        }
    }
}
