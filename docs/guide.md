# Using Killendar

A plain guide to what Killendar does with your calendar: what it can import, how repeats work, how reminders behave, how backups and restore work, what stays private, and the command line.

## Your calendar file

Each Killendar is one `.kcal` file. It is an ordinary SQLite database until you give it a password; then it is encrypted with SQLCipher (AES-256). You can keep as many as you like (work, family, on call), each with its own password or none. The Killendars button in the title bar lists them, opens one, renames, deletes, and restores backups.

Right-click the Killendars button to show other Killendars beside the open one. Each one shows in its own color and is read only: new appointments, changes, drags and imports always go to the open one. An encrypted one stays locked until you type its own password, which is never saved. One that is missing or cannot be read is marked as such and does not stop the others. Locking the app locks the encrypted ones again; when the open Killendar has no password of its own, Ctrl+L, the idle lock and the Windows lock still lock them. A shown Killendar can be renamed or deleted in the Killendars window while it is shown.

## Importing and exporting

**iCalendar (.ics), in and out.** Appointments (VEVENT) are imported. Tasks and notes are skipped and counted. Killendar keeps:

- title, start and end, all-day, location, description, attendees and categories
- the organizer and each attendee's reply, and whether the appointment shows as busy or free
- reminders: the first pop-up or sound alarm set some time before the start (an email alarm, or one at a fixed clock time, is kept in the file but not used as the reminder)
- time zones (TZID), including the ones Outlook writes and ones a file defines for itself. A file's own zone that Windows also has is used under its Windows name; one Windows does not have still places each appointment at the right moment, and a repeat on it keeps its first date's times (the import says how many). A zone name with no definition anywhere stops the import with a message rather than guessing a time.
- repeats Killendar can draw (see below), with skipped dates and single-date edits

Properties Killendar does not edit (conference details, for example) are kept as they came and written back out on export, unless an edit made them stale.

**CSV, in and out,** uses Outlook's column names, including the reminder columns.

**Saved email invites (.eml)** can be imported.

**Web page out.** Export a month, week, day or agenda page with a key to the category colors. You choose whether locations, descriptions and attendees go on the page; descriptions and attendees are left off unless you ask for them. The page prints cleanly.

**Updated and canceled invites.** Importing a meeting that is already here again: a newer invite (one the organizer changed, which raises its revision number) updates it, keeping the categories and reminder you chose; the same or an older one is skipped. A cancellation removes the meeting to Recently deleted, or just the canceled date of a series. Killendar asks before it changes or removes anything, and one undo puts it all back.

**Limits.** A file over 50 MB or with more than 100,000 appointments is refused before anything is added. Appointments already in the Killendar are skipped, not duplicated; the import preview says how many.

## Repeating appointments

Killendar draws these repeats:

- daily, every N days
- weekly on the days you tick, every N weeks
- monthly on the same date (a 31st is skipped in shorter months), or on the first, second, third, fourth or last weekday of the month
- yearly

Each can end never, after a number of times, or on a date. You can skip single dates and change single dates, and add extra dates outside the pattern with **Also on**. An extra date keeps the series' time of day, and it is not counted toward "ends after" a number of times.

**Days off and holidays.** Your work days and hours are in the date settings (the calendar button on the rail). To add holidays, import a holiday calendar (your government or employer usually publishes one as an .ics file) into a Killendar of its own, then choose it under **Holidays from**. Its all-day appointments are holidays: they are shaded like days off, and Month names them on their day (screen readers hear the name with the date). An encrypted one asks for its password when you choose it, for that session only.

Each repeat has **On a day off**: keep the date, move to the next workday, or move to the workday before. A moved date keeps its place in the series, so skipping or changing it works as usual. Weekly repeats also have **Every workday**, which ticks your work days. Other calendars do not know your days off, so an exported file lists each moved date, two years ahead, as that one date changed. Unlock an encrypted holiday calendar before exporting, or its holidays are not moved for.

When you change or delete one date of a series, you choose **just this date**, **this and following** (the series ends the day before and the rest becomes a new series, keeping its single-date edits and skipped dates), or **the whole series**. One undo puts any of these back.

Extra dates in calendar files (RDATE) come in and go out as extra dates; one at a different time of day keeps its date at the series' time, and the import says so. A rule from another calendar that Killendar cannot draw (for example "every weekday except the second Monday") imports as its first date only, and the import says how many did.
## Time zones

Off until you tick **Show time zones** in the date settings (the calendar button on the rail). Then:

- an appointment can have a time zone; its times are typed on that zone's clock, and it keeps that clock when either place changes its clocks
- a repeating appointment keeps the zone it was made in
- Week and Day can show a second zone's hours beside your own

Times that happen twice when the clocks go back are read as the first one. Times the clock skips when it goes forward are read as an hour later.

## Reminders

Give an appointment a reminder in the editor, or set a default for new ones in the date settings. All-day appointments are reminded at 9:00 the day before.

When a reminder is due, Killendar shows it with **Snooze** (5, 10, 15 or 60 minutes) and **Dismiss**. If Killendar is closed to the tray, a notification says so; click it to open the window. For an encrypted Killendar the notification says only how many are due, because Windows keeps notifications outside the encrypted file. Reminders that came due while Killendar was not running are shown when it next opens, until a day after the appointment ends. A locked Killendar says how many reminders are waiting without showing what they are.

Killendar does not send reminders by email, and on Windows and Linux it cannot remind you while it is not running. With sync on, your phone reminds you of the same appointments, and one you dismiss on one device goes away on the others.

## Sync

Sync keeps a Killendar the same on your Windows and Linux computers and Android phones. You pair them with a code, and everything is encrypted before it leaves the device. It is off until you turn it on, for each Killendar by itself.

- **Turn it on** with the button beside the lock, or beside the calendar's name on a phone.
- **Add a device.** Scan the code with the phone's camera, or open Sync on the other device and type the code. A code works once and for 10 minutes, and you confirm the new device on the first one.
- **Save the recovery code.** It brings everything back if you lose all your devices. Without a device or this code nobody can recover the copy on the server, and neither can I.
- **When two devices change the same thing** before they have synced, nothing is thrown away. If two different texts can't be put together, you get both.
- **Remove a device** in the same window. It gets nothing new from then on, and a phone deletes its copy the next time it syncs. What is already on a computer can't be taken back from there.
- **Turn it off** in the same window. Your appointments stay on the device, and you can also delete the copy on the server.

Everything is encrypted on your device before it is sent, and only your devices and the recovery code have the key. If none of your devices syncs for 12 months, the copy on the server is deleted.

## Undo, Recently deleted, backups and restore

- **Undo** (Ctrl+Z) takes back the last changes, one step at a time.
- **Recently deleted** keeps what you deleted for 30 days. Click one to restore it.
- **Backups.** Each day you open a Killendar, a copy is saved in a `Backups` folder beside its file, in the background so opening never waits. Killendar keeps every backup from the latest day, the newest from each of the six days before that, and the newest from each of the four weeks before those. A backup is checked after it is written. Backups of an encrypted Killendar are encrypted with the same password, and changing the password re-encrypts them (Killendar tells you if one could not be).
- **Restore.** In the Killendars window, right-click a Killendar and choose **Restore a backup**. The backup is restored as a new Killendar beside the original, so nothing is overwritten.

## Privacy

- Your appointments stay on your computer until you export them or turn on sync, and sync encrypts them first.
- Without sync, the only connection Killendar makes on its own is a check for updates at startup. You can turn it off in App Settings (Ctrl+,).
- **Address suggestions** in the location box use the Photon service from Komoot and are off until you turn them on in App Settings (Ctrl+,). When on, what you type in the location box is sent to Photon.
- **Copy diagnostics** in About copies a short report for a support request: the version, Windows, your settings and how many appointments, repeats, reminders and backups there are. It contains no appointment text, names, attendee addresses, passwords, file or folder paths, or links, and Killendar sends nothing. You paste it where you choose.
- Opening a meeting link from an appointment is always your click, and only web (http and https) links open.

## Command line

```
killendar agenda <yyyy-MM-dd> <days 1..31> [--limit 1..100] [--database absolute.kcal]
killendar create <json>
killendar --help
```

- `agenda` lists the appointments from a date for 1 to 31 days, as JSON. It reads the Killendar that is open and unlocked in the running app, encrypted or not, without changing it. With `--database` it reads the file you name instead, and the app does not have to be running; an encrypted file cannot be read that way.
- `create` adds an appointment to the Killendar that is open and unlocked in the running app.
- Output is JSON; an optional trailing `--json` is accepted.

Scripted install, uninstall and their exit codes are in [Deployment and uninstall results](deployment.md).
