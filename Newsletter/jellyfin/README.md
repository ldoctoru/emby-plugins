# Jellyfin plugin catalog

Add this repository in Jellyfin: **Dashboard → Plugins → Repositories (or Catalog → ⚙) → +**

- Name: `ldoctoru`
- URL: `https://raw.githubusercontent.com/ldoctoru/media-server-plugins/main/Newsletter/jellyfin/manifest.json`

Then **Catalog → Newsletter → Install**, and restart Jellyfin. Updates show up in the Catalog (and install by themselves when auto-update is on for the plugin).

`manifest.json` is written by the `jellyfin-newsletter-release` workflow when a `jellyfin-newsletter-v*` tag is pushed on `main`; don't edit it by hand.
