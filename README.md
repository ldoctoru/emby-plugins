# Emby plugins

Server plugins for Emby (C# / .NET, Emby plugin kit).

| Plugin | What it does |
|---|---|
| [Newsletter](Newsletter/) | Emails your users the films and episodes added to Emby, on a schedule. |

Each plugin will get its own folder, a settings page in Dashboard → Plugins, unit tests and a CI build that produces the plugin DLL.

## Install (for any plugin here)
Copy the plugin's `.dll` into Emby's `plugins` folder (on Unraid: `appdata/emby/plugins`) and restart Emby.

## Licence
MIT
