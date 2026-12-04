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

    def test_recheck_rejects_changes_after_preflight(self):
        identity = self.identity()
        with tempfile.TemporaryDirectory() as root, patch.dict(os.environ, {
                "RUNNER_TEMP": root, "GITHUB_EVENT_NAME": "workflow_dispatch", "RELEASE_TAG": "v" + VERSION}):
            folder = Path(root) / "masterplanner-nexus"
            folder.mkdir()
            path = folder / identity["asset"]["name"]
            archive = make_zip()
            identity["asset"].update(asset(archive))
            (folder / "release.json").write_text(json.dumps(identity), encoding="utf-8")
            path.write_bytes(archive)
            with patch.object(release, "release_identity", return_value=identity):
                release.main("recheck")
                path.write_bytes(archive + b"changed")
                with self.assertRaisesRegex(release.CheckFailed, "changed during preflight"):
                    release.main("recheck")
            path.write_bytes(archive)
            with patch.object(release, "release_identity", return_value=dict(identity, release=124)):
                with self.assertRaisesRegex(release.CheckFailed, "changed during preflight"):
                    release.main("recheck")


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
                release.nexus_preflight(VERSION)

    def test_preflight_preserves_primary_and_disabled_manager_downloads(self):
        with self.mock_api():
            previous = release.nexus_preflight(VERSION)
        self.assertTrue(previous["primary"])
        self.assertFalse(previous["manager"])
        self.assertEqual([[["900", "901", ""]]], previous["dependencies"][0])

    def test_preflight_rejects_older_release_after_a_newer_one(self):
        with self.mock_api(mod=dict(MOD, version="0.4.1")), self.assertRaisesRegex(release.CheckFailed, "backwards"):
            release.nexus_preflight(VERSION)

    def test_changelog_pagination_checks_the_last_page(self):
        first = [{"version": f"0.3.{number}"} for number in range(100)]
        last = {"version": VERSION}
        pages = [{"data": rows, "meta": {"page": index, "page_size": 100, "total_count": 101}}
                 for index, rows in enumerate([first, [last]], start=1)]
        with patch.object(release, "nexus", side_effect=pages):
            self.assertEqual(first + [last], release.changelogs())

    def test_validation_only_and_upload_gate(self):
        with tempfile.TemporaryDirectory() as root:
            folder = Path(root) / "masterplanner-nexus"
            folder.mkdir()
            (folder / "release.json").write_text(json.dumps({"version": VERSION, "asset": asset(make_zip()),
                                                             "changelog": NOTES}), encoding="utf-8")
            with patch.dict(os.environ, {"RUNNER_TEMP": root, "VALIDATION_ONLY": "true",
                                         "GITHUB_RUN_ATTEMPT": "1", "NEXUS_UPLOAD_VERIFIED_REVISION": "",
                                         "NEXUS_REQUIREMENTS_POPUP": "true"}, clear=True), self.mock_api(), \
                    patch.object(release, "write_outputs") as outputs:
                release.main("preflight")
                outputs.assert_not_called()
                os.environ["VALIDATION_ONLY"] = "false"
                with self.assertRaisesRegex(release.CheckFailed, "uploads are disabled"):
                    release.main("preflight")
                os.environ["NEXUS_UPLOAD_VERIFIED_REVISION"] = release.UPLOAD_REVISION
                os.environ["RUNNER_DEBUG"] = "1"
                with self.assertRaisesRegex(release.CheckFailed, "debug logging"):
                    release.main("preflight")
                del os.environ["RUNNER_DEBUG"]
                os.environ["GITHUB_RUN_ATTEMPT"] = "2"
                with self.assertRaisesRegex(release.CheckFailed, "reruns are blocked"):
                    release.main("preflight")
                outputs.assert_not_called()
                os.environ["GITHUB_RUN_ATTEMPT"] = "1"
                release.main("preflight")
                self.assertEqual("true", outputs.call_args.args[0]["upload"])
                self.assertEqual(NOTES, outputs.call_args.args[0]["changelog"])

    def test_controlled_first_upload_requires_explicit_authorization_and_restricted_visibility(self):
        with tempfile.TemporaryDirectory() as root:
            folder = Path(root) / "masterplanner-nexus"
            folder.mkdir()
            manifest = folder / "release.json"
            record = {"version": "0.4.1", "private": True, "asset": asset(make_zip()), "changelog": NOTES}
            environment = {"RUNNER_TEMP": root, "VALIDATION_ONLY": "false", "GITHUB_RUN_ATTEMPT": "1",
                           "GITHUB_EVENT_NAME": "workflow_dispatch", "GITHUB_REF": "refs/heads/main",
                           "RELEASE_TAG": "v0.4.1", "NEXUS_REQUIREMENTS_POPUP": "false",
                           "CONTROLLED_UPLOAD_AUTHORIZATION": release.CONTROLLED_AUTHORIZATION}
            rejected = [
                ({}, {"CONTROLLED_UPLOAD_AUTHORIZATION": ""}, {}, OLD, "uploads are disabled"),
                ({}, {"CONTROLLED_UPLOAD_AUTHORIZATION": "yes"}, {}, OLD, "Explicit controlled upload"),
                ({}, {"GITHUB_EVENT_NAME": "release"}, {}, OLD, "manual upload dispatch"),
                ({}, {"GITHUB_REF": "refs/heads/dev"}, {}, OLD, "manual upload dispatch"),
                ({}, {"VALIDATION_ONLY": "true"}, {}, OLD, "manual upload dispatch"),
                ({"version": VERSION}, {"RELEASE_TAG": "v" + VERSION}, {}, OLD, "restricted to v0.4.1"),
                ({"private": False}, {}, {}, OLD, "repository to be private"),
                ({}, {}, {"status": "published"}, OLD, "page to be hidden"),
                ({}, {}, {"status": "not_published"}, OLD, "page to be hidden"),
                ({}, {}, {}, dict(OLD, version="0.4.0-alpha"), "primary V0.4.0"),
                ({}, {}, {}, dict(OLD, is_primary=False), "primary V0.4.0"),
                ({}, {"NEXUS_REQUIREMENTS_POPUP": ""}, {}, OLD, "verified current Nexus"),
                ({}, {"GITHUB_RUN_ATTEMPT": "2"}, {}, OLD, "reruns are blocked"),
            ]
            for changes, env, mod, old, message in rejected:
                manifest.write_text(json.dumps({**record, **changes}), encoding="utf-8")
                with self.subTest(message=message), patch.dict(os.environ, {**environment, **env}, clear=True), \
                        self.mock_api(versions=(old,), mod={**MOD, **mod}), patch.object(release, "write_outputs") as outputs:
                    with self.assertRaisesRegex(release.CheckFailed, message):
                        release.main("preflight")
                    outputs.assert_not_called()
                    self.assertFalse((folder / "predecessor.json").exists())

            manifest.write_text(json.dumps(record), encoding="utf-8")
            with patch.dict(os.environ, environment, clear=True), self.mock_api(), \
                    patch.object(release, "write_outputs") as outputs:
                release.main("preflight")
                self.assertEqual("true", outputs.call_args.args[0]["upload"])
                self.assertEqual("false", outputs.call_args.args[0]["requirements_popup"])
                previous = json.loads((folder / "predecessor.json").read_text(encoding="utf-8"))
                self.assertTrue(previous["controlled"])
                self.assertEqual("0.4.0", previous["version"])
                # Recheck uses the same release manifest, asset digest and live Nexus predecessor.
                archive = make_zip()
                record["asset"] = asset(archive)
                manifest.write_text(json.dumps(record), encoding="utf-8")
                (folder / record["asset"]["name"]).write_bytes(archive)
                with patch.object(release, "release_identity", return_value=record):
                    release.main("recheck")
                    with self.mock_api(mod=dict(MOD, status="published")), self.assertRaisesRegex(
                            release.CheckFailed, "page to be hidden"):
                        release.main("recheck")

    def test_distributed_baseline_completes_read_only_preflight(self):
        with tempfile.TemporaryDirectory() as root, patch.dict(os.environ, {
                "RUNNER_TEMP": root, "VALIDATION_ONLY": "true", "GITHUB_RUN_ATTEMPT": "1",
                "NEXUS_UPLOAD_VERIFIED_REVISION": release.UPLOAD_REVISION, "NEXUS_REQUIREMENTS_POPUP": "true"},
                clear=True), self.mock_api(logs=[{"version": "0.4.0", "entries": ["Existing notes"]}]) as reads, \
                patch.object(release, "write_outputs") as outputs:
            folder = Path(root) / "masterplanner-nexus"
            folder.mkdir()
            (folder / "release.json").write_text(json.dumps({"version": "0.4.0"}), encoding="utf-8")
            release.main("preflight")
            paths = [call.args[0] for call in reads.call_args_list]
            self.assertEqual([f"/mods/{release.MOD_ID}", f"/mods/{release.MOD_ID}/files",
                              f"/mod-files/{release.FILE_ID}/versions",
                              f"/mods/{release.MOD_ID}/changelogs?page=1&page_size=100",
                              "/mod-file-versions/100/dependencies"], paths)
            self.assertFalse((folder / "predecessor.json").exists())
            outputs.assert_not_called()
            reads.reset_mock()
            os.environ["VALIDATION_ONLY"] = "false"
            with self.assertRaisesRegex(release.CheckFailed, "already distributed"):
                release.main("preflight")
            outputs.assert_not_called()
            reads.assert_not_called()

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

    def test_post_upload_and_partial_failures(self):
        meta = {"version": VERSION, "asset": asset(make_zip()), "changelog": NOTES}
        new = dict(OLD, id="101", version=VERSION, position="2", size_in_bytes=meta["asset"]["size"])
        old = dict(OLD, is_primary=False, category="old_version")
        mod = dict(MOD, version=VERSION, main_file_version={
            "id": "101", "is_primary": True, "supports_mod_managers": False})
        logs = [{"version": VERSION, "entries": [NOTES]}]
        with self.mock_api():
            previous = release.nexus_preflight(VERSION)
        with self.mock_api(versions=(old, new), logs=logs, mod=mod):
            release.verify_nexus(meta, previous, "success", "101")
            release.verify_nexus(meta, {**previous, "controlled": True}, "success", "101")
            with self.assertRaisesRegex(release.CheckFailed, "did not confirm all writes"):
                release.verify_nexus(meta, previous, "failure", "101")
        with self.mock_api(versions=(dict(old, version="0.4.0-alpha"), new), logs=logs, mod=mod):
            with self.assertRaisesRegex(release.CheckFailed, "predecessor version changed"):
                release.verify_nexus(meta, {**previous, "controlled": True}, "success", "101")
        for changes, error in (
                ({"logs": []}, "single changelog"),
                ({"logs": [{"version": VERSION, "entries": [NOTES, NOTES]}]}, "single changelog"),
                ({"logs": [{"version": VERSION, "entries": ["Different notes"]}]}, "differs from the converted"),
                ({"versions": (dict(old, category="archived"), new)}, "neither Main nor retained Old"),
                ({"versions": (dict(old, category="removed"), new)}, "neither Main nor retained Old"),
                ({"versions": (dict(old, security_scan_status="quarantined"), new)}, "not cleared for download"),
                ({"versions": (dict(old, is_primary=True), new)}, "still marked primary"),
                ({"mod": dict(mod, main_file_version={"id": old["id"], "is_primary": False})}, "effective primary"),
                ({"versions": (old, dict(new, size_in_bytes=1))}, "archive size differs"),
                ({"versions": (old, dict(new, supports_mod_managers=True))}, "download preference differs"),
                ({"dependencies": dict(DEPENDENCIES, dependency_definitions=[])}, "not inherited"),
                ({"mod": dict(mod, status="published")}, "visibility")):
            state = {"versions": (old, new), "logs": logs, "mod": mod, **changes}
            with self.subTest(error=error), self.mock_api(**state), self.assertRaisesRegex(release.CheckFailed, error):
                release.verify_nexus(meta, previous, "success", "101")

    def test_historical_reconciliation_is_validation_only_and_never_authorizes_upload(self):
        with tempfile.TemporaryDirectory() as root:
            folder = Path(root) / "masterplanner-nexus"
            folder.mkdir()
            signed = {"version": "0.4.1", "asset": {"size": 349710}, "changelog": "Converted notes."}
            (folder / "release.json").write_text(json.dumps(signed), encoding="utf-8")
            new_id = "47910360187326"
            old = dict(OLD, category="old_version", is_primary=False)
            new = dict(OLD, id=new_id, version="0.4.1", size_in_bytes=349710)
            mod = dict(MOD, status="published", version="0.4.1",
                       main_file_version={"id": new_id, "is_primary": True, "supports_mod_managers": False})
            env = {"RUNNER_TEMP": root, "VALIDATION_ONLY": "true", "RECONCILE_V041": "true",
                   "GITHUB_EVENT_NAME": "workflow_dispatch", "GITHUB_REF": "refs/heads/main"}
            logs = [{"version": "0.4.1", "entries": ["Historically edited notes."]}]
            with patch.dict(os.environ, env, clear=True), self.mock_api(versions=(old, new), logs=logs, mod=mod) as api, \
                    patch.object(release, "write_outputs") as outputs:
                get = api.side_effect
                api.side_effect = lambda path: DEPENDENCIES if path.endswith(f"/{new_id}/dependencies") else get(path)
                release.main("preflight")
                outputs.assert_not_called()
                self.assertFalse((folder / "predecessor.json").exists())
                os.environ["VALIDATION_ONLY"] = "false"
                with self.assertRaisesRegex(release.CheckFailed, "validation-only manual dispatch"):
                    release.main("preflight")
                outputs.assert_not_called()


if __name__ == "__main__":
    unittest.main()
