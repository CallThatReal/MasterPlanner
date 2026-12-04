# Copyright (C) 2026 MasterPlanner contributors.
# SPDX-License-Identifier: GPL-3.0-or-later

import hashlib
import io
import json
import os
import tempfile
import unittest
import zipfile
from pathlib import Path
from unittest.mock import Mock, patch

import nexus_release as release


VERSION = "0.4.1-alpha.1"
SHA = "a" * 40
TAG_SHA = "b" * 40
NOTES = "# Release\n\n- Native planning updates."
TAGGED_FILES = {"Directory.Build.props": f"<Project><Version>{VERSION}</Version></Project>".encode(),
                "LICENSE": b"license", "LICENSE-EXCEPTION": b"exception"}
OLD = {"id": "100", "version": "0.4.0", "file": {"id": release.FILE_ID}, "position": "1",
       "category": "main", "is_primary": True, "supports_mod_managers": False,
       "size_in_bytes": 332192, "security_scan_status": "cleared"}
MOD = {"id": release.MOD_ID, "status": "hidden", "version": "0.4.0",
       "main_file_version": {"id": OLD["id"], "is_primary": True}}
DEPENDENCIES = {
    "dependency_definitions": [{"id": "one", "ranges": [
        {"target_mod_file": {"id": "900"}, "min_version": {"id": "901"}, "max_version": None}]}],
    "dlc_dependency_definitions": [{"id": "two", "dlc_targets": [{"dlc_id": "5"}]}],
}


def make_zip(extra=None, license_bytes=TAGGED_FILES["LICENSE"]):
    data = io.BytesIO()
    with zipfile.ZipFile(data, "w") as archive:
        for name in release.ASSEMBLIES:
            archive.writestr(f"{release.ENTRY_PREFIX}{name}.dll", b"mocked assembly")
        archive.writestr(release.ENTRY_PREFIX + "LICENSE", license_bytes)
        archive.writestr(release.ENTRY_PREFIX + "LICENSE-EXCEPTION", TAGGED_FILES["LICENSE-EXCEPTION"])
        if extra:
            archive.writestr(extra, b"unexpected")
    return data.getvalue()


def asset(data):
    return {"name": f"MasterPlanner-{VERSION}.zip", "size": len(data), "id": 456, "state": "uploaded",
            "digest": "sha256:" + hashlib.sha256(data).hexdigest()}


class ReleaseChecks(unittest.TestCase):
    def identity(self, **changes):
        metadata = {"id": 123, "draft": False, "prerelease": True, "tag_name": "v" + VERSION,
                    "target_commitish": SHA, "published_at": "2026-12-04", "body": NOTES,
                    "assets": [asset(make_zip())], **changes}
        root = release.GITHUB
        responses = {root: {"id": release.REPOSITORY_ID, "full_name": release.REPOSITORY},
                     f"{root}/releases/tags/v{VERSION}": metadata,
                     f"{root}/git/ref/tags/v{VERSION}": {"ref": f"refs/tags/v{VERSION}",
                                                       "object": {"type": "tag", "sha": TAG_SHA}},
                     f"{root}/git/tags/{TAG_SHA}": {"object": {"type": "commit", "sha": SHA}}}
        with patch.object(release, "github_json", side_effect=responses.__getitem__):
            return release.release_identity("v" + VERSION,
                                            {"action": "published", "release": {"id": 123, "tag_name": "v" + VERSION}},
                                            SHA)

    def test_published_prerelease_and_annotated_tag(self):
        result = self.identity()
        self.assertEqual((VERSION, SHA, "Native planning updates."),
                         (result["version"], result["commit"], result["changelog"]))

    def test_changelog_conversion_preserves_instructions_and_literal_content(self):
        markdown = ("## MasterPlanner V0.4.1\r\n\r\n### New Features\r\n"
                    "- **New routes** for _sticks_.\r\n+ See [the guide](https://example.com/help).\r\n"
                    "\r\n### Updating\r\n1. Close the game.\r\n2. Delete `mods/MasterPlanner_*`.")
        self.assertEqual("NEW FEATURES\nNew routes for sticks.\nSee the guide (https://example.com/help)."
                         "\n\nUPDATING\n1. Close the game.\n2. Delete mods/MasterPlanner_*.",
                         release.plain_changelog(markdown, "0.4.1"))

    def test_rejects_draft_moved_tag_wrong_identity_and_bad_digest(self):
        for changes in ({"draft": True}, {"target_commitish": "main"}, {"target_commitish": TAG_SHA},
                        {"id": 124}, {"assets": []}, {"assets": [dict(asset(make_zip()), digest=None)]}):
            with self.subTest(changes=changes), self.assertRaises(release.CheckFailed):
                self.identity(**changes)

    def test_known_distributed_release_tag_is_valid_for_inspection(self):
        self.assertEqual(("0.4.0", "0.4.0"), release.read_tag("v0.4.0"))

    def test_archive_integrity_and_assembly_callbacks(self):
        archive = make_zip()
        inspect = Mock()
        verified = {"version": VERSION, "asset": asset(archive)}
        release.verify_archive(archive, verified, TAGGED_FILES, inspect)
        self.assertEqual(2, inspect.call_count)
        inspect.assert_any_call("MasterPlanner", b"mocked assembly", "0.4.1", VERSION)
        for data, record, files, message in (
                (archive + b"x", verified, TAGGED_FILES, "SHA-256"),
                (make_zip(extra="unexpected"), None, TAGGED_FILES, "Unexpected ZIP"),
                (make_zip(license_bytes=b"changed"), None, TAGGED_FILES, "LICENSE differs"),
                (archive, verified, dict(TAGGED_FILES, **{"Directory.Build.props": b"<Project/>"}), "source version")):
            with self.subTest(message=message), self.assertRaisesRegex(release.CheckFailed, message):
                release.verify_archive(data, record or {**verified, "asset": asset(data)}, files, Mock())

class NexusChecks(unittest.TestCase):
    def mock_api(self, *, versions=(OLD,), logs=(), mod=MOD, dependencies=DEPENDENCIES,
                 additional_file=False):
        mid, fid = release.MOD_ID, release.FILE_ID
        groups = [{"id": fid, "versions_count": len(versions)}]
        responses = {f"/mods/{mid}": {"data": mod},
                     f"/mods/{mid}/files": {"data": {"mod_files": groups}},
                     f"/mod-files/{fid}/versions": {"data": {"versions": list(versions)}},
                     f"/mods/{mid}/changelogs?page=1&page_size=100": {
                         "data": list(logs), "meta": {"page": 1, "page_size": 100, "total_count": len(logs)}},
                     "/mod-file-versions/100/dependencies": dependencies,
                     "/mod-file-versions/101/dependencies": dependencies}
        if additional_file:
            groups.append({"id": "987", "versions_count": 1})
            responses["/mod-files/987/versions"] = {
                "data": {"versions": [dict(OLD, file={"id": "987"}, version=" V" + VERSION.upper())]}}
        return patch.object(release, "nexus", side_effect=responses.__getitem__)

    def test_duplicate_changelog_other_file_and_mod_version(self):
        for settings in ({"logs": [{"version": VERSION}]}, {"additional_file": True},
                         {"mod": dict(MOD, version=VERSION)}):
            with self.subTest(settings=settings), self.mock_api(**settings), self.assertRaisesRegex(release.CheckFailed, "already records"):
                release.nexus_preflight(VERSION, uploading=True)

    def test_preflight_preserves_primary_and_disabled_manager_downloads(self):
        with self.mock_api():
            previous = release.nexus_preflight(VERSION, uploading=True)
        self.assertTrue(previous["primary"])
        self.assertFalse(previous["manager"])
        self.assertEqual([[["900", "901", ""]]], previous["dependencies"][0])

    def test_preflight_rejects_older_release_after_a_newer_one(self):
        with self.mock_api(mod=dict(MOD, version="0.4.1")), self.assertRaisesRegex(release.CheckFailed, "backwards"):
            release.nexus_preflight(VERSION, uploading=True)

    def test_changelog_pagination_checks_the_last_page(self):
        first = [{"version": f"0.3.{number}"} for number in range(100)]
        last = {"version": VERSION}
        pages = [{"data": rows, "meta": {"page": index, "page_size": 100, "total_count": 101}}
                 for index, rows in enumerate([first, [last]], start=1)]
        with patch.object(release, "nexus", side_effect=pages):
            self.assertEqual(first + [last], release.changelogs())

    def test_nexus_transport_uses_authenticated_get(self):
        opener = Mock()
        opener.open.return_value = io.BytesIO(b'{"data": {}}')
        with patch.dict(os.environ, {"NEXUSMODS_API_KEY": "test-value"}), \
                patch.object(release, "build_opener", return_value=opener):
            self.assertEqual({"data": {}}, release.nexus(f"/mods/{release.MOD_ID}"))
        request = opener.open.call_args.args[0]
        self.assertEqual("GET", request.get_method())
        self.assertEqual("test-value", request.get_header("Apikey"))
        self.assertIsNone(request.data)


    def test_lightweight_confirmation_reports_partial_upload_and_inheritance_failure(self):
        with self.mock_api():
            state = {"version": VERSION, **release.nexus_preflight(VERSION, uploading=True)}
        new = dict(OLD, id="101", version=VERSION)
        mod = dict(MOD, version=VERSION)
        with self.mock_api(versions=(new,), mod=mod):
            release.verify(state, "success", "101")
            with self.assertRaisesRegex(release.CheckFailed, "File creation and changelog"):
                release.verify(state, "failure", "101")
            with self.assertRaisesRegex(release.CheckFailed, "uniquely"):
                release.verify(state, "success", "102")
        with self.mock_api(versions=(new,), mod=mod, dependencies=dict(DEPENDENCIES, dependency_definitions=[])):
            with self.assertRaisesRegex(release.CheckFailed, "not inherited"):
                release.verify(state, "success", "101")

    def test_disabled_and_manual_runs_cannot_authorize_upload(self):
        for event, enabled, expected in (("workflow_dispatch", "true", False), ("release", "", False),
                                         ("release", "TRUE", False), ("release", "true", True)):
            with self.subTest(event=event, enabled=enabled), patch.dict(os.environ, {
                    "GITHUB_EVENT_NAME": event, "NEXUS_UPLOAD_ENABLED": enabled}, clear=True):
                self.assertIs(release.upload_enabled(), expected)

    def test_prepare_preserves_exact_bytes_and_fails_closed_on_changes_or_reruns(self):
        archive = make_zip()
        identity = {"version": VERSION, "release": 123, "commit": SHA,
                    "asset": asset(archive), "changelog": "Native planning updates."}
        with tempfile.TemporaryDirectory() as root:
            output = Path(root) / "outputs"
            event_path = Path(root) / "event.json"
            event_path.write_text("{}", encoding="utf-8")
            env = {"GITHUB_EVENT_NAME": "release", "GITHUB_EVENT_PATH": str(event_path),
                   "RELEASE_TAG": "v" + VERSION, "NEXUS_UPLOAD_ENABLED": "true", "GITHUB_RUN_ATTEMPT": "1",
                   "NEXUS_REQUIREMENTS_POPUP": "false", "GITHUB_OUTPUT": str(output)}
            with patch.dict(os.environ, env, clear=True), self.mock_api(), \
                    patch.object(release, "github", return_value=archive), \
                    patch.object(release, "source_file", side_effect=lambda name, _: TAGGED_FILES[name]), \
                    patch.object(release, "inspect_assembly"), \
                    patch.object(release, "release_identity", return_value=identity) as lookup:
                os.environ["GITHUB_RUN_ATTEMPT"] = "2"
                with self.assertRaisesRegex(release.CheckFailed, "reruns are blocked"):
                    release.prepare(Path(root) / "retry")
                os.environ["GITHUB_RUN_ATTEMPT"] = "1"
                lookup.side_effect = [identity, dict(identity, commit=TAG_SHA)]
                with self.assertRaisesRegex(release.CheckFailed, "changed during validation"):
                    release.prepare(Path(root) / "moved")
                self.assertFalse(output.exists())
                lookup.side_effect = None
                with patch.dict(os.environ, {"GITHUB_EVENT_NAME": "workflow_dispatch"}):
                    read_only = Path(root) / "manual"
                    release.prepare(read_only)
                    self.assertFalse(output.exists())
                    self.assertFalse((read_only / "upload.json").exists())
                folder = Path(root) / "prepared"
                release.prepare(folder)
                self.assertEqual(archive, (folder / identity["asset"]["name"]).read_bytes())
                self.assertIn(identity["changelog"], output.read_text(encoding="utf-8"))


if __name__ == "__main__":
    unittest.main()
