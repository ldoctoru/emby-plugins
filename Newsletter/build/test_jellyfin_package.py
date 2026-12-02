"""Tests for jellyfin_package.py (run: python3 -m unittest discover -s Newsletter/build)."""
import hashlib
import json
import os
import tempfile
import unittest
import zipfile

import jellyfin_package as jp


class PackageTests(unittest.TestCase):
    def setUp(self):
        self.dir = tempfile.mkdtemp()
        self.dll = os.path.join(self.dir, "JellyfinNewsletter.dll")
        self.png = os.path.join(self.dir, "thumb.png")
        open(self.dll, "wb").write(b"MZ fake dll")
        open(self.png, "wb").write(b"\x89PNG fake")

    def test_zip_has_dll_image_and_meta(self):
        path, digest = jp.package(self.dll, self.png, "0.2.0.0", os.path.join(self.dir, "out"), "first", "2026-12-02T00:00:00Z")
        self.assertEqual(digest, hashlib.md5(open(path, "rb").read()).hexdigest())
        with zipfile.ZipFile(path) as z:
            self.assertEqual(sorted(z.namelist()), ["JellyfinNewsletter.dll", "meta.json", "newsletter.png"])
            meta = json.loads(z.read("meta.json"))
        self.assertEqual(meta["guid"], jp.GUID)
        self.assertEqual(meta["version"], "0.2.0.0")
        self.assertEqual(meta["targetAbi"], "12.4.0.0")
        self.assertEqual(meta["imagePath"], "newsletter.png")
        self.assertEqual(meta["owner"], "ldoctoru")

    def test_same_input_same_checksum(self):
        a = jp.package(self.dll, self.png, "0.2.0.0", os.path.join(self.dir, "a"), "x", "2026-12-02T00:00:00Z")[1]
        b = jp.package(self.dll, self.png, "0.2.0.0", os.path.join(self.dir, "b"), "x", "2026-12-02T00:00:00Z")[1]
        self.assertEqual(a, b)

    def test_rejects_three_part_version(self):
        with self.assertRaises(SystemExit):
            jp.package(self.dll, self.png, "0.2.0", self.dir)

    def test_manifest_adds_newest_first_and_replaces_same_version(self):
        m = os.path.join(self.dir, "manifest.json")
        jp.update_manifest(m, "0.2.0.0", "a" * 32, "https://x/0.2.zip", "two", "2026-12-02T00:00:00Z")
        jp.update_manifest(m, "0.10.0.0", "b" * 32, "https://x/0.10.zip", "ten", "2026-12-03T00:00:00Z")
        jp.update_manifest(m, "0.2.0.0", "c" * 32, "https://x/0.2b.zip", "two again", "2026-12-04T00:00:00Z")
        data = json.load(open(m))
        self.assertEqual(len(data), 1)
        p = data[0]
        self.assertEqual(p["guid"], jp.GUID)
        self.assertEqual(p["name"], "Newsletter")
        self.assertTrue(p["imageUrl"].startswith("https://raw.githubusercontent.com/ldoctoru/media-server-plugins/main/Newsletter/jellyfin/"))
        self.assertEqual([v["version"] for v in p["versions"]], ["0.10.0.0", "0.2.0.0"])
        self.assertEqual(p["versions"][1]["checksum"], "c" * 32)
        self.assertEqual(p["versions"][1]["targetAbi"], "12.4.0.0")

    def test_manifest_keeps_other_plugins(self):
        m = os.path.join(self.dir, "manifest.json")
        json.dump([{"guid": "00000000-0000-0000-0000-000000000001", "name": "Other", "versions": []}], open(m, "w"))
        jp.update_manifest(m, "0.2.0.0", "a" * 32, "https://x/z.zip", "", "2026-12-02T00:00:00Z")
        self.assertEqual([p["name"] for p in json.load(open(m))], ["Other", "Newsletter"])

    def test_rejects_bad_checksum(self):
        with self.assertRaises(SystemExit):
            jp.update_manifest(os.path.join(self.dir, "m.json"), "0.2.0.0", "nothex", "https://x", "")


if __name__ == "__main__":
    unittest.main()
