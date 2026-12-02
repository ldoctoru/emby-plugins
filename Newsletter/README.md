# Newsletter for Emby and Jellyfin

Emails your users what was added to the server: films one by one, new episodes grouped by series and season ("Severance · Season 2 · 2 new episodes (E5–E6)"), a brand-new series as one entry. Inspired by [jellyfin-newsletter](https://github.com/SeaweedbrainCY/jellyfin-newsletter) (written from scratch, no code shared).

It runs inside the server: no API key, no TMDB key, no extra container. Plots, genres, ratings and runtimes come from your library. There are two builds of the same plugin, one for **Emby** and one for **Jellyfin**, with the same settings and the same email.

## Features
- Schedule on the settings page: weekly, every two weeks or monthly, day and hour; or off and send by hand (Send Now).
- Only what's new since the last issue; nothing is sent when nothing was added.
- English or Romanian.
- HTML email built with tables and inline styles (Gmail, Apple Mail, Outlook), plus a plain-text version; titles link to your server's web app.
- Theme: Automatic (light, dark in mail apps set to dark mode), Light or Dark; the colour schemes are declared so mail apps don't re-colour it.
- Posters on every entry: embedded in the email (resized by the server to 180 px), loaded from the server, or off.
- **Telegram** (optional): the same issue posted to one or more chats by your own bot — the list with links, then the posters as albums of up to 10.
- A new or changed schedule starts with its next time: a time that already passed isn't sent.
- Library filter, films / series switches, maximum entries ("…and 12 more"), plots hidden on long issues.
- Test email from the settings page.

## Install on Emby (4.9, 4.10)
1. Download [`dist/EmbyNewsletter.dll`](dist/EmbyNewsletter.dll) (or the `EmbyNewsletter` build artifact).
2. Copy it into Emby's `plugins` folder (on Unraid: `appdata/emby/plugins`) and restart Emby.
3. Dashboard → Plugins → Newsletter → Settings. Send a test by ticking **Send a Test Email When I Save** and saving.

## Install on Jellyfin (12.x) from the Catalog
1. Dashboard → Plugins → **Manage Repositories** → **+**: name `ldoctoru`, URL
   `https://raw.githubusercontent.com/ldoctoru/media-server-plugins/main/Newsletter/jellyfin/manifest.json`
2. Plugins → Catalog (or **Available**) → **Newsletter** → **Install**, then restart Jellyfin. Updates appear in the same place (and install themselves when auto-update is on). A copy installed by hand is updated in place; its settings are kept.
3. Dashboard → Plugins → Newsletter → **Settings**. Fill **Server Address for Links** (your Jellyfin address), the email settings and the recipients, **Save**, then press **Save and Send Test**.
4. **Preview** opens the next issue in a new tab (allow pop-ups); **Send Now** sends it to every recipient at once.

By hand instead: put `JellyfinNewsletter.dll` (the `JellyfinNewsletter` build artifact) in a folder `Newsletter_<version>` inside Jellyfin's `plugins` folder and restart.

The Jellyfin page shows live status boxes (next issue with counts, last sent, last test, libraries found / not found). Its schedule checker and a **Send Newsletter Now** task appear under Scheduled Tasks → Newsletter.

## Gmail
Use `smtp.gmail.com`, port 587, STARTTLS on, your Gmail address as SMTP User, and an **app password** (Google Account → Security → 2-Step Verification → App passwords) as SMTP Password. Your normal Google password won't work.

## Telegram
1. Create a bot with [@BotFather](https://t.me/BotFather) (`/newbot`) and copy its token.
2. Add the bot to your group or channel (as an admin for a channel), or start a chat with it yourself.
3. Settings → **Also Send to Telegram**, paste the **Bot Token**, and list the **Telegram Chats** (a person's id, a group id such as `-1001234567890`, or `@channelname`).
4. Send a test (Emby: tick **Send a Test Email When I Save** and save; Jellyfin: **Save and Send Test**): it goes to the email test address and to the chats.

## Layout
- `Shared/Core/` — server-independent code used by both plugins: grouping, the email template, strings, schedule maths, Telegram.
- `src/EmbyNewsletter/` — Emby glue (netstandard2.0, Emby kit `MediaBrowser.Server.Core` 4.9.1.90).
- `src/JellyfinNewsletter/` — Jellyfin glue (net10.0, `Jellyfin.Controller` 12.4.0): settings page, API for the page's buttons, tasks.
- `tests/Newsletter.Tests/` (shared code) and `tests/JellyfinNewsletter.Tests/` (Jellyfin settings page and helpers).

## Releasing the Jellyfin plugin (catalog)
1. Bump `<Version>` in `src/JellyfinNewsletter/JellyfinNewsletter.csproj`, merge into `Development`, then the release PR into `main`.
2. Tag `main` with an annotated tag; its message becomes the changelog shown in Jellyfin:
   `git tag -a jellyfin-newsletter-v0.2.0 -m "What changed" origin/main && git push origin jellyfin-newsletter-v0.2.0`
3. The `jellyfin-newsletter-release` workflow tests, builds `newsletter_<version>.zip` (DLL + meta.json + image), creates the GitHub release and adds the version with its MD5 checksum to `Newsletter/jellyfin/manifest.json` on `main`.

## Build
```
dotnet test tests/Newsletter.Tests
dotnet test tests/JellyfinNewsletter.Tests
dotnet build src/EmbyNewsletter -c Release
dotnet build src/JellyfinNewsletter -c Release
python3 -m unittest discover -s build
```
Needs the .NET 8 and .NET 10 SDKs.
