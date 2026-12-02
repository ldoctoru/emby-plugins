# Media server plugins

Server plugins for Emby and Jellyfin (C# / .NET).

| Plugin | Emby | Jellyfin | What it does |
|---|---|---|---|
| [Newsletter](Newsletter/) | ✓ (4.9, 4.10) | ✓ (12.x) | Emails your users the films and episodes added to the server, on a schedule. Telegram too. |

Each plugin has its own folder, a settings page in Dashboard → Plugins, unit tests and a CI build that produces the plugin DLLs. Code that doesn't depend on the server (grouping, the email template, schedules, Telegram) is shared by the Emby and Jellyfin versions.

## Install
- **Emby:** copy the plugin's Emby `.dll` into Emby's `plugins` folder (on Unraid: `appdata/emby/plugins`) and restart Emby. Emby has no third-party plugin catalogs.
- **Jellyfin:** copy the Jellyfin `.dll` into a folder of its own under Jellyfin's `plugins` folder (e.g. `plugins/Newsletter_0.1.0.0/`) and restart Jellyfin. A plugin catalog (repository URL) is coming, so Jellyfin can install and update it from Dashboard → Plugins → Catalog.

## Licence
MIT
