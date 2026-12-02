#!/usr/bin/env python3
"""Packages the Jellyfin Newsletter plugin for the Jellyfin plugin catalog.

    jellyfin_package.py package  --dll <JellyfinNewsletter.dll> --image <png> --version 0.2.0.0 --out <dir>
        -> <dir>/newsletter_<version>.zip (DLL + meta.json + image) and prints its MD5
    jellyfin_package.py manifest --manifest <manifest.json> --version 0.2.0.0 --checksum <md5>
                                 --source-url <zip url> --changelog <text> [--timestamp <iso>]
        -> adds (or replaces) that version at the top of the Newsletter entry

Standard library only, so the release workflow needs no extra packages.
"""
import argparse
import datetime
import hashlib
import json
import os
import sys
import zipfile

GUID = "1dc06531-e99d-49ce-9e08-d58fac120e5f"
NAME = "Newsletter"
TARGET_ABI = "12.4.0.0"
OWNER = "ldoctoru"
# one of the Catalog filters in Jellyfin 12: Administration, General, Anime, Books, Live TV, Movies and Shows, Music, Subtitles, Other
CATEGORY = "General"
OVERVIEW = "Emails your users the films and episodes added to Jellyfin, on a schedule. Telegram too."
DESCRIPTION = (
    "A newsletter of what was added to Jellyfin: films one by one, new episodes grouped by series and season, "
    "with posters, in English or Romanian, light or dark. Sent by email (SMTP, e.g. Gmail with an app password) "
    "and optionally to Telegram chats, weekly / every two weeks / monthly, or with Send Now. "
    "Settings page with live status, Send Test and Preview."
)
IMAGE_URL = "https://raw.githubusercontent.com/ldoctoru/media-server-plugins/main/Newsletter/jellyfin/newsletter.png"
IMAGE_NAME = "newsletter.png"


def utc_now():
    return datetime.datetime.now(datetime.timezone.utc).strftime("%Y-%m-%dT%H:%M:%SZ")


def md5(path):
    h = hashlib.md5()
    with open(path, "rb") as f:
        for chunk in iter(lambda: f.read(65536), b""):
            h.update(chunk)
    return h.hexdigest()


def check_version(v):
    parts = v.split(".")
    if len(parts) != 4 or not all(p.isdigit() for p in parts):
        raise SystemExit(f"version must have 4 numbers (e.g. 0.2.0.0), got {v!r}")


def package(dll, image, version, out, changelog="", timestamp=None):
    check_version(version)
    os.makedirs(out, exist_ok=True)
    meta = {
        "category": CATEGORY,
        "changelog": changelog,
        "description": DESCRIPTION,
        "guid": GUID,
        "name": NAME,
        "overview": OVERVIEW,
        "owner": OWNER,
        "targetAbi": TARGET_ABI,
        "timestamp": timestamp or utc_now(),
        "version": version,
        "imagePath": IMAGE_NAME,
        "assemblies": [],
    }
    path = os.path.join(out, f"newsletter_{version}.zip")
    # fixed dates inside the zip, so the same input gives the same checksum
    stamp = (2026, 1, 1, 0, 0, 0)
    with zipfile.ZipFile(path, "w", zipfile.ZIP_DEFLATED) as z:
        for name, data in (
            ("JellyfinNewsletter.dll", open(dll, "rb").read()),
            (IMAGE_NAME, open(image, "rb").read()),
            ("meta.json", (json.dumps(meta, indent=2) + "\n").encode()),
        ):
            info = zipfile.ZipInfo(name, stamp)
            info.compress_type = zipfile.ZIP_DEFLATED
            info.external_attr = 0o644 << 16
            z.writestr(info, data)
    return path, md5(path)


def update_manifest(manifest_path, version, checksum, source_url, changelog, timestamp=None):
    check_version(version)
    if len(checksum) != 32 or any(c not in "0123456789abcdef" for c in checksum.lower()):
        raise SystemExit("checksum must be an MD5 hex digest")
    data = json.load(open(manifest_path)) if os.path.exists(manifest_path) else []
    entry = next((p for p in data if p.get("guid") == GUID), None)
    if entry is None:
        entry = {"guid": GUID, "versions": []}
        data.append(entry)
    entry.update({
        "name": NAME, "description": DESCRIPTION, "overview": OVERVIEW, "owner": OWNER,
        "category": CATEGORY, "imageUrl": IMAGE_URL,
    })
    versions = [v for v in entry.get("versions", []) if v.get("version") != version]
    versions.insert(0, {
        "version": version,
        "changelog": changelog,
        "targetAbi": TARGET_ABI,
        "sourceUrl": source_url,
        "checksum": checksum.lower(),
        "timestamp": timestamp or utc_now(),
    })
    versions.sort(key=lambda v: [int(x) for x in v["version"].split(".")], reverse=True)
    entry["versions"] = versions
    with open(manifest_path, "w") as f:
        json.dump(data, f, indent=2, ensure_ascii=False)
        f.write("\n")
    return data


def main(argv=None):
    ap = argparse.ArgumentParser(description=__doc__, formatter_class=argparse.RawDescriptionHelpFormatter)
    sub = ap.add_subparsers(dest="cmd", required=True)
    p = sub.add_parser("package")
    p.add_argument("--dll", required=True)
    p.add_argument("--image", required=True)
    p.add_argument("--version", required=True)
    p.add_argument("--out", required=True)
    p.add_argument("--changelog", default="")
    m = sub.add_parser("manifest")
    m.add_argument("--manifest", required=True)
    m.add_argument("--version", required=True)
    m.add_argument("--checksum", required=True)
    m.add_argument("--source-url", required=True)
    m.add_argument("--changelog", default="")
    m.add_argument("--timestamp")
    a = ap.parse_args(argv)
    if a.cmd == "package":
        path, digest = package(a.dll, a.image, a.version, a.out, a.changelog)
        print(f"{path} {digest}")
    else:
        update_manifest(a.manifest, a.version, a.checksum, a.source_url, a.changelog, a.timestamp)
        print(f"{a.manifest}: {NAME} {a.version}")


if __name__ == "__main__":
    sys.exit(main())
