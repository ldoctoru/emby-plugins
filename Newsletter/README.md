# Newsletter for Emby

Emails your users what was added to Emby: films one by one, new episodes grouped by series and season ("Severance · Season 2 · 2 new episodes (E5–E6)"), a brand-new series as one entry. Inspired by [jellyfin-newsletter](https://github.com/SeaweedbrainCY/jellyfin-newsletter) (written from scratch for Emby, no code shared).

It runs inside Emby: no API key, no TMDB key, no extra container. Plots, genres, ratings and runtimes come from your library.

## Features
- Schedule on the settings page: weekly, every two weeks or monthly, day and hour; or off and send by hand (Scheduled Tasks → Newsletter → Send Newsletter Now).
- Only what's new since the last issue; nothing is sent when nothing was added.
- English or Romanian.
- HTML email built with tables and inline styles (Gmail, Apple Mail, Outlook), plus a plain-text version; titles link to your Emby web app.
- Theme: Automatic (light, dark in mail apps set to dark mode), Light or Dark; the colour schemes are declared so mail apps don't re-colour it.
- Posters on every entry: embedded in the email (resized by Emby to 180 px), loaded from the server, or off.
- A new or changed schedule starts with its next time: a time that already passed isn't sent.
- Library filter, films / series switches, maximum entries ("…and 12 more"), plots hidden on long issues.
- Send a test email from the settings page.

## Install
1. Download `EmbyNewsletter.dll` from the latest release (or the `EmbyNewsletter` build artifact).
2. Copy it into Emby's `plugins` folder (on Unraid: `appdata/emby/plugins`) and restart Emby.
3. Dashboard → Plugins → Newsletter → Settings.

## Gmail
Use `smtp.gmail.com`, port 587, STARTTLS on, your Gmail address as SMTP User, and an **app password** (Google Account → Security → 2-Step Verification → App passwords) as SMTP Password. Your normal Google password won't work.

## Build
```
dotnet test tests/EmbyNewsletter.Tests
dotnet build src/EmbyNewsletter -c Release
```
Built against the Emby plugin kit `MediaBrowser.Server.Core` 4.9.1.90, for Emby 4.9 and 4.10.
