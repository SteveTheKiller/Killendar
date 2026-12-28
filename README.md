<p align="center">
  <a href="https://killendar.net"><picture>
    <source media="(prefers-color-scheme: light)" srcset="docs/wordmark-light.png">
    <img src="docs/wordmark.png" height="180" alt="The Killendar: Free Encrypted Calendar with Sync for Windows, Linux, and Android">
  </picture></a>
</p>

Free and open-source calendar for Windows, Linux, and Android, with encryption and encrypted sync when you want them.

- **Views:** month, week, day, agenda and year, with repeating appointments and color categories.
- **One file you own:** your appointments live in a single `.kcal` file on your own machine. It is an ordinary SQLite database until you put a password on it, and then the whole file is encrypted with AES-256.
- **Sync:** pair your devices with a code. Everything is encrypted before it leaves the device.
- **Import and export:** iCalendar, both ways.
- **Install or run portable:** on Windows it is a single EXE, about 6.7 MB, that brings everything it needs.

How importing, repeats, reminders, backups, privacy and the command line work is in the [guide](docs/guide.md). Internals, formats, storage details, and limits live on the [technical page](https://killendar.net/technical.html).

## Features

- Five views - month, week, day, agenda and year - with one shared previous / next / today control; Month zooms from one to six visible weeks and draws multi-day appointments as continuous runs, and Year shades each day by how busy it is
- A hand tool in every view: hold Space and drag, or drag with the middle mouse button, to move through the months, weeks, days or years
- Type a sentence like "lunch with Dave fri 12:30 at Mel's" to start an appointment, with no AI involved, just rules that read days, dates, times, lengths, places and #categories in all 28 languages
- Find open time across your calendars: pick a length and a range, keep it to work hours, and click a gap to book it
- Appointments edited in a slide-out sidebar panel, not a dialog: title, start and end, all-day, location, description and attendees; the panel docks left or right, and Autohide rail slides its icons out of the window while it is closed
- Repeating appointments - daily, weekly on the days you tick, monthly on a date or on the first to fourth or last weekday, or yearly, every N of those, ending never, after a count, or on a date - with per-date exceptions; editing or deleting one date offers just that date, this and following, or the whole series, also when the series is kept in another time zone
- Reminders with snooze and dismiss, shown when they come due and caught up after Killendar was closed, with a tray notification while it sits in the tray
- Search, undo, a Recently deleted list kept for 30 days, and verified daily backups going back about five weeks that restore as a new Killendar
- Duplicate an appointment, save templates, set your work days and hours, see when appointments overlap, and move them by keyboard
- A work-hours button in Week and Day trims the grid to the hours you set, such as 8-5, and still shows anything that falls outside them
- Optional time zones per appointment, with a second zone's hours beside your own in Week and Day
- Drag to move appointments across times and days; overlapping appointments sit side by side instead of hiding one behind the other
- Color categories you define, painting every view; a work week from your own work days, with time off shaded, and a grid density control down to quarter hours
- Import and export in the formats people actually hand you: iCalendar (.ics, RFC 5545) both ways, CSV in Outlook's column format both ways, saved email invites (.eml) in, and a themed web page out in Month, Week, Day or Agenda layout with a print stylesheet
- Optional encryption: the lock button puts a password on a Killendar and it is encrypted at rest with SQLCipher (AES-256, per-page HMAC-SHA512); opt-in, so no password means a plain readable SQLite file
- Sync between your computers and phones, off until you turn it on: paired by a code, encrypted before anything leaves the device, and brought back with a recovery code
- As many Killendars as you like - work, on-call, family - each its own `.kcal` file with its own password or none; keep them in the default profile folder, another folder you choose, or beside the portable executable; show others beside the open one, each in its own color and read only
- Fourteen themes - Dark, Light, Black, 98SE, Trash Polka, Blood, Greed, Cyanotic, Ectoplasm, Decay, Mourning, Sepulchre, Delirium and Malaise - five of them (Dark, Light, Black, 98SE and Trash Polka) take eight accent hues each, so 49 looks in all; the file picker has Killer icons, or your system's own if you switch them off; 28 languages switchable without a restart, with Arabic, Hebrew, Persian and Urdu laid out right to left (contribute via `TRANSLATING.md`)
- Keyboard driven with single-key shortcuts; full keyboard shortcut overlay on F1 with list and visual keyboard views
- Runs portable, or self-installs per-user (no UAC) or machine-wide (`/silent` for scripted deployment); uninstalls cleanly and never deletes your appointments
- Verified code signing shown in the About card, checked with WinVerifyTrust rather than just read off the file
- Without sync, the only connection it makes on its own is a check for updates at startup on Windows and Linux, which you can turn off in App Settings (Ctrl+,)
- Copy diagnostics in About gives you a support report to paste where you choose: the version, your settings and how many appointments there are, never what is in them

## Screenshots

| | |
| --- | --- |
| ![Killendar month view with holidays named and a second calendar shown beside the open one](docs/month-view.png)<br>**Month view** - Holidays named on their day, and a Family calendar shown beside the open one in its own color, on the Dark theme with the red accent. | ![Killendar week view with Tokyo hours beside local hours](docs/week-view.png)<br>**Week view** - A second time zone's hours beside your own, and Thanksgiving named in the day header, on the Decay theme. |
| ![Killendar day view editing a monthly repeat](docs/day-view-editor.png)<br>**Repeats** - A monthly repeat on the second Tuesday that moves to the next workday, plus one extra date, on the 98SE theme. | ![Killendar reminders card with snooze and dismiss](docs/reminders.png)<br>**Reminders** - Snooze or dismiss each one as it comes due, on the Mourning theme. |
| ![Killendar list of calendar files with the last automatic backup](docs/killendars-backups.png)<br>**Killendars** - Every calendar file in the folder, with its last automatic backup, on the Sepulchre theme. | ![A printed Killendar month with category colors and a color key](docs/printed-month.png)<br>**Printing** - A printed month, appointments in their category colors with the color key at the top. |

## Requirements

- Windows 10 or 11 (x64). No runtime install: everything needed is inside the EXE (targets .NET Framework 4.8, which ships with every supported Windows release).
- Linux: 64-bit Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 and newer. No .NET install needed.
- Android 10 or newer, on a 64-bit phone.

## Download

WinGet:

```powershell
winget install killendar
```

Chocolatey:

```powershell
choco install killendar
```

- Prebuilt binary: <https://github.com/SteveTheKiller/Killendar/releases/latest/download/Killendar.exe>
- Source (GPL3 corresponding source for this release): <https://github.com/SteveTheKiller/Killendar/releases/download/v2.0.1/Killendar-2.0.1-src.zip>

### Linux

64-bit only, for Ubuntu 22.04, Debian 12, Fedora, openSUSE Leap 16 and newer. Add the Killer Tools repository once, and Killendar installs and updates with the rest of your system.

On Ubuntu and Debian, with apt:

```sh
sudo wget -nv -NP /usr/share/keyrings https://packages.killertools.net/killertools.gpg
sudo wget -nv -NP /etc/apt/sources.list.d https://packages.killertools.net/killertools.sources
sudo apt update
sudo apt install killendar
```

On Fedora, with dnf:

```sh
sudo curl -fsSL -o /etc/yum.repos.d/killertools.repo https://packages.killertools.net/killertools.repo
sudo dnf install killendar
```

On openSUSE Leap 16 or Tumbleweed, with zypper:

```sh
sudo zypper addrepo -f https://packages.killertools.net/killertools.repo
sudo zypper --gpg-auto-import-keys refresh killertools
sudo zypper install killendar
```

You can also download a package and install it from the folder you saved it in. Use the [.deb](https://github.com/SteveTheKiller/Killendar/releases/latest/download/Killendar-linux-amd64.deb) with `sudo apt install ./Killendar-linux-amd64.deb`, or the [.rpm](https://github.com/SteveTheKiller/Killendar/releases/latest/download/Killendar-linux-x86_64.rpm) on Fedora with `sudo dnf install ./Killendar-linux-x86_64.rpm` and on openSUSE with `sudo zypper install --allow-unsigned-rpm ./Killendar-linux-x86_64.rpm`. On any other distribution, unpack [Killendar-linux-x86_64.tar.gz](https://github.com/SteveTheKiller/Killendar/releases/latest/download/Killendar-linux-x86_64.tar.gz) and run `Killendar` from its folder.

To run it without installing anything, download [Killendar-x86_64.AppImage](https://github.com/SteveTheKiller/Killendar/releases/latest/download/Killendar-x86_64.AppImage), make it executable with `chmod +x Killendar-x86_64.AppImage`, and start it. It's the same app in one file.

Either package installs in `/opt/Killendar`, adds the `killendar` command and a menu entry, and needs no .NET install. Remove one with `sudo apt remove killendar`, `sudo dnf remove killendar` or `sudo zypper remove killendar`.

Killendar checks GitHub for a new version as it does on Windows. The AppImage downloads the new one, checks it against the release's signed SHA256SUMS.txt, and swaps itself. A .deb or .rpm shows the one command that upgrades it and adds the repository if it isn't set up yet, after which it updates with the rest of the system. The .tar.gz opens the release page.

### Android

Download [Killendar.apk](https://github.com/SteveTheKiller/Killendar/releases/latest/download/Killendar.apk) on the phone and open it. Android asks once to allow installs from the app you downloaded it with. Install a newer .apk over the old one to update; your Killendars stay.

## Build from source

```powershell
git clone https://github.com/SteveTheKiller/Killendar.git
cd Killendar
dotnet build Killendar.csproj -c Release
```

Requires the .NET 10 SDK and the .NET Framework 4.8 developer pack.

Before releasing, run `./test.ps1` and resolve any failures. It builds and runs the Release test suite and saves TRX results outside the checkout. Run `./release.ps1` afterward; it performs release preflight, packaging and publication without repeating the tests. Rerun `test.ps1` if the tested code changes.

Scripted deployment and uninstall completion are described in [Deployment and uninstall results](docs/deployment.md), including pending exit code `997` and the final status receipt.

`brand/` holds the working artwork and is not tracked. Everything the app consumes is generated out of it into `Resources/`, which is tracked, so a fresh clone builds without it.

## Changelog

See [CHANGELOG.md](CHANGELOG.md).

## License

GPLv3. See [LICENSE](LICENSE). If you fork, modify, or redistribute Killendar, your version must also be released under GPLv3 with source available. No exceptions for commercial rebrands.
