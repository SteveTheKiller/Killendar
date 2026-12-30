# killendar-landing

The killendar.net site. There is no build step: the folder is deployed as it stands.

## What is here

| File | What it is |
| --- | --- |
| `index.html` | Hero with the crossfading screenshots, and the features in three tabs. Theme and accent are applied before first paint by the inline script in `<head>`, or the browser's white flashes through. |
| `technical.html` | The `.kcal` format, time handling, encryption and what it does NOT protect, iCalendar, the keyboard map and shortcut tables, running it, signing, and a glossary. |
| `about.html` | Why it exists, what it will never do, GPLv3, Killer Tools. |
| `mcp.html` | Killendar through KillerMCP. |
| `kd.css`, `kd.js` | This site's styles and script. `SHOTS` in `kd.js` holds the English screenshot captions. |
| `kd-i18n.js` | Every string in 28 languages, including the captions as `kd_shot_<n>`. Later blocks win over earlier ones. |
| `kd-i18n-nl.js`, `kd-i18n-th.js` | Dutch and Thai, each with every string in one file. |
| `landing-tabs.css`, `landing-tabs.js` | The tabs and hero. Family files, identical in every site that has them. |
| `trash-polka.js` | Draws the Trash Polka ink. Its pictures are `blob:` URLs, so `img-src` in `_headers` has to allow `blob:`. |
| `screenshots/` | `01.png` to `16.png`. The front page picks one with `data-idx`, and its `width` and `height` must match the file. |
| `_headers` | Cloudflare security headers, including the CSP. |
| `brand/` | Icons, the wordmark fonts with their licenses, and the wordmark SVGs. Regenerate the SVGs rather than hand-editing them. |

## Keeping it true

- The shortcut table and keyboard map in `technical.html` are written by hand from the table in
  `Shell/ShortcutsOverlay.cs`. A changed key has to be changed in both places.
- The screenshots are drawn by `Killendar.Tests/WebsiteScreenshotTests.cs`. Six of them are also
  in the repository's `docs/` folder for the README.
- Version, date, size and SHA-256 in `index.html` describe the released build.
