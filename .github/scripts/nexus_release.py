# Copyright (C) 2026 MasterPlanner contributors.
# SPDX-License-Identifier: GPL-3.0-or-later

"""Read-only GitHub and Nexus checks for the release distribution workflow."""

import base64
import hashlib
import io
import json
import os
import re
import subprocess
import sys
import uuid
import xml.etree.ElementTree as ET
import zipfile
from decimal import Decimal
from pathlib import Path
from urllib.request import HTTPRedirectHandler, Request, build_opener


REPOSITORY = "CallThatReal/MasterPlanner"
REPOSITORY_ID = 1482651771
MOD_ID = "47910360186968"
FILE_ID = "8516979"
TAG = r"v((?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*)\.(?:0|[1-9][0-9]*))(?:-[0-9A-Za-z-]+(?:\.[0-9A-Za-z-]+)*)?"
GITHUB = f"repos/{REPOSITORY}"
ENTRY_PREFIX = "mods/MasterPlanner/"
ASSEMBLIES = ("MasterPlanner", "MasterPlanner.Core")
LICENSES = ("LICENSE", "LICENSE-EXCEPTION")
RECOVERY = ("Inspect Nexus Manage Files and the changelog before any further distribution. "
            "If the version exists, repair only missing metadata. Upload reruns are blocked.")


class CheckFailed(Exception):
    pass


def require(condition, message):
    if not condition:
        raise CheckFailed(message)


def github(path, media="application/vnd.github+json"):
    result = subprocess.run(
        ["gh", "api", "--hostname", "github.com", "--method", "GET", "-H", f"Accept: {media}", path],
        stdout=subprocess.PIPE, stderr=subprocess.DEVNULL, timeout=120, check=False,
        env={**{key: value for key, value in os.environ.items() if key != "NEXUSMODS_API_KEY"}, "GH_DEBUG": ""},
    )
    require(result.returncode == 0, "A GitHub read failed. Check the release, tag and asset access.")
    return result.stdout


def github_json(path):
    return json.loads(github(path))


class NoRedirect(HTTPRedirectHandler):
    def redirect_request(self, req, fp, code, msg, headers, newurl):
        return None


def nexus(path):
    key = os.environ.get("NEXUSMODS_API_KEY", "")
    require(key.strip(), "NEXUSMODS_API_KEY is required for the read-only Nexus checks.")
    request = Request("https://api.nexusmods.com/v3" + path, method="GET",
                      headers={"apikey": key, "Accept": "application/json",
                               "User-Agent": "MasterPlanner-release-validation"})
    try:
        with build_opener(NoRedirect).open(request, timeout=30) as response:
            return json.load(response)
    except (OSError, ValueError):
        raise CheckFailed("A Nexus read failed. Check API access and response availability.") from None


def read_tag(tag):
    match = re.fullmatch(TAG, tag)
    require(match and len(tag[1:]) <= 36, "Provide a valid vX.Y.Z release tag, optionally with a prerelease suffix.")
    return tag[1:], match[1]


def tag_commit(tag):
    ref = github_json(f"{GITHUB}/git/ref/tags/{tag}")
    require(ref["ref"] == f"refs/tags/{tag}", "GitHub returned a different tag.")
    obj = ref["object"]
    for _ in range(8):
        sha = obj["sha"]
        require(re.fullmatch(r"[0-9a-f]{40}", sha), "Invalid GitHub tag object SHA.")
        if obj["type"] == "commit":
            return sha
        require(obj["type"] == "tag", "The release tag does not point to a commit.")
        obj = github_json(f"{GITHUB}/git/tags/{sha}")["object"]
    raise CheckFailed("Too many nested GitHub tag objects.")


def plain_changelog(markdown, version):
    """Convert the project's release-note conventions without altering literal code text."""
    lines = []
    source = markdown.splitlines()
    for index, line in enumerate(source):
        line = line.strip()
        if re.fullmatch(r"=+|-+", line) and index > 0 and source[index - 1].strip():
            continue
        heading = re.fullmatch(r"#{1,6}\s+(.+?)(?:\s+#+)?", line)
        setext = bool(line and index + 1 < len(source) and re.fullmatch(r"=+|-+", source[index + 1].strip()))
        if heading:
            line = heading[1]
        else:
            line = re.sub(r"^[-+*]\s+", "", line)
        # Keep both link labels and destinations. Protect inline code from emphasis removal.
        parts = re.split(r"`([^`]+)`", line)
        for index in range(0, len(parts), 2):
            text = re.sub(r"\[([^\]]+)\]\(([^\s)]+)\)", r"\1 (\2)", parts[index])
            for marker in ("**", "__", "~~", "*", "_"):
                token = re.escape(marker)
                text = re.sub(r"(?<!\w)" + token + r"(\S(?:.*?\S)?)" + token + r"(?!\w)", r"\1", text)
            parts[index] = text
        line = "".join(parts)
        title = re.fullmatch(r"(?:release|master\s*planner(?:\s+release)?)(?:\s+v?" +
                             re.escape(version) + r")?", line, re.IGNORECASE)
        if not any(lines) and title:
            continue
        if line or (lines and lines[-1]):
            lines.append(line.upper() if heading or setext else line)
    return "\n".join(lines).strip()


def release_identity(tag, event, event_sha):
    version, _ = read_tag(tag)
    repo = github_json(GITHUB)
    require(repo["id"] == REPOSITORY_ID and repo["full_name"] == REPOSITORY, "GitHub repository identity mismatch.")
    release = github_json(f"{GITHUB}/releases/tags/{tag}")
    commit = tag_commit(tag)
    require(release["tag_name"] == tag and release["draft"] is False and release["published_at"] and
            type(release["id"]) is int and release["id"] > 0, "The requested release is not published.")
    require(release["target_commitish"] == commit, "The release target must be the exact commit named by its tag.")
    if event is not None:
        require(event["action"] == "published" and event["release"]["id"] == release["id"] and
                event["release"]["tag_name"] == tag and event_sha == commit, "GitHub release event identity mismatch.")
    body = release["body"]
    require(isinstance(body, str), "Release notes are missing.")
    changelog = plain_changelog(body, version)
    require(0 < len(changelog) <= 65535, "Converted release notes are empty or too long for Nexus.")
    name = f"MasterPlanner-{version}.zip"
    assets = [asset for asset in release["assets"] if asset["name"] == name]
    require(len(assets) == 1, "Expected exactly one asset with the versioned MasterPlanner ZIP name.")
    asset = assets[0]
    require(asset["state"] == "uploaded" and type(asset["id"]) is int and asset["id"] > 0 and
            type(asset["size"]) is int and asset["size"] > 0 and
            re.fullmatch(r"sha256:[0-9a-f]{64}", asset.get("digest") or ""), "Invalid asset metadata or missing GitHub SHA-256.")
    return {"version": version, "commit": commit, "release": release["id"], "changelog": changelog,
            "notes_digest": hashlib.sha256(body.encode("utf-8")).hexdigest(),
            "asset": {key: asset[key] for key in ("id", "name", "size", "digest")}}


def source_file(name, commit):
    content = github_json(f"{GITHUB}/contents/{name}?ref={commit}")
    require(content["encoding"] == "base64" and content["path"] == name, "Unexpected GitHub source file response.")
    return base64.b64decode(content["content"])


def verify_archive(data, release, tagged_files, inspect_assemblies):
    asset = release["asset"]
    require(len(data) == asset["size"] and "sha256:" + hashlib.sha256(data).hexdigest() == asset["digest"],
            "Downloaded ZIP size or SHA-256 differs from GitHub asset metadata.")
    _, assembly_version = read_tag("v" + release["version"])
    version_source = ET.fromstring(tagged_files["Directory.Build.props"])
    require([element.text for element in version_source.iter("Version")] == [release["version"]],
            "The tagged source version differs from the release version.")
    with zipfile.ZipFile(io.BytesIO(data)) as archive:
        names = set(LICENSES) | {name + ".dll" for name in ASSEMBLIES}
        entries = archive.infolist()
        require(len(entries) == len(names) and {entry.filename for entry in entries} ==
                {ENTRY_PREFIX + name for name in names}, "Unexpected ZIP entries.")
        require(all(0 < entry.file_size <= 32 * 1024 * 1024 and
                    ((entry.external_attr >> 16) & 0o170000) in (0, 0o100000) for entry in entries),
                "ZIP entries must be nonempty regular files within the supported size.")
        for name in LICENSES:
            require(archive.read(ENTRY_PREFIX + name) == tagged_files[name], f"{name} differs from tagged source.")
        for name in ASSEMBLIES:
            inspect_assemblies(name, archive.read(f"{ENTRY_PREFIX}{name}.dll"), assembly_version, release["version"])


def inspect_assembly(name, data, version, product_version, folder):
    path = folder / f"{name}.dll"
    path.write_bytes(data)
    # Inspect metadata only. Do not load or run the uploaded assemblies.
    script = """
        $ErrorActionPreference = 'Stop'
        $identity = [Reflection.AssemblyName]::GetAssemblyName($env:NEXUS_DLL_PATH)
        $file = [Diagnostics.FileVersionInfo]::GetVersionInfo($env:NEXUS_DLL_PATH)
        if ($identity.Name -cne $env:NEXUS_DLL_NAME -or
            $identity.Version.ToString() -cne $env:NEXUS_DLL_VERSION -or
            $file.FileVersion -cne $env:NEXUS_DLL_VERSION -or
            $file.ProductVersion -cnotmatch ('\\A' + [regex]::Escape($env:NEXUS_PRODUCT_VERSION) + '(?:\\+[^\\s]+)?\\z')) {
            exit 1
        }
    """
    # Use -EncodedCommand so PowerShell receives identical script text across runners.
    encoded = base64.b64encode(script.encode("utf-16-le")).decode("ascii")
    result = subprocess.run(["pwsh", "-NoLogo", "-NoProfile", "-NonInteractive", "-EncodedCommand", encoded],
                            stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL, timeout=30, check=False,
                            env={**{key: value for key, value in os.environ.items()
                                    if key not in ("NEXUSMODS_API_KEY", "GH_TOKEN")},
                                 "NEXUS_DLL_PATH": str(path), "NEXUS_DLL_NAME": name,
                                 "NEXUS_DLL_VERSION": version + ".0", "NEXUS_PRODUCT_VERSION": product_version})
    require(result.returncode == 0, f"Unexpected assembly identity or version in {name}.dll.")


def mod_history():
    mod = nexus(f"/mods/{MOD_ID}")["data"]
    require(str(mod["id"]) == MOD_ID and mod["status"], "Nexus mod identity or visibility state could not be verified.")
    groups = nexus(f"/mods/{MOD_ID}/files")["data"]["mod_files"]
    history = {}
    for group in groups:
        group_id = str(group["id"])
        require(re.fullmatch(r"[0-9]+", group_id) and group_id not in history, "Invalid Nexus file identity.")
        versions = nexus(f"/mod-files/{group_id}/versions")["data"]["versions"]
        require(len(versions) == group["versions_count"] and
                all(str(item["file"]["id"]) == group_id for item in versions) and
                len({item["id"] for item in versions}) == len(versions), "Nexus file history is incomplete or inconsistent.")
        history[group_id] = versions
    require(history.get(FILE_ID), "Nexus file ID is not an existing version chain on the configured mod.")
    return mod, history


def changelogs():
    entries = []
    for page in range(1, 101):
        response = nexus(f"/mods/{MOD_ID}/changelogs?page={page}&page_size=100")
        meta = response["meta"]
        require(meta["page"] == page and meta["page_size"] == 100, "Unexpected Nexus changelog pagination.")
        entries.extend(response["data"])
        if meta["total_count"] == len(entries):
            require(len({version_key(entry["version"]) for entry in entries}) == len(entries),
                    "Nexus changelog pagination returned duplicate versions.")
            return entries
        require(len(entries) == page * 100 and len(entries) < meta["total_count"], "Incomplete Nexus changelog history.")
    raise CheckFailed("Nexus changelog history exceeded its pagination limit.")


def version_key(version):
    return re.sub(r"^v(?=[0-9])", "", version.strip().lower())


def version_order(version):
    normalized = version_key(version)
    require(re.fullmatch(TAG, "v" + normalized), "Nexus version is not comparable to the release tag.")
    core, separator, suffix = normalized.partition("-")
    prerelease = tuple((0, int(part)) if part.isdecimal() else (1, part) for part in suffix.split(".")) if separator else ()
    return tuple(map(int, core.split("."))), not separator, prerelease


def dependencies(version_id):
    require(re.fullmatch(r"[A-Za-z0-9-]+", version_id), "Malformed Nexus version ID.")
    data = nexus(f"/mod-file-versions/{version_id}/dependencies")
    # Ignore IDs assigned to the definitions themselves, which can change after inheritance.
    ranges = [sorted([str(row["target_mod_file"]["id"]), str(row["min_version"]["id"]),
                      "" if row["max_version"] is None else str(row["max_version"]["id"])]
                     for row in definition["ranges"]) for definition in data["dependency_definitions"]]
    dlcs = [sorted(str(row["dlc_id"]) for row in definition["dlc_targets"])
            for definition in data["dlc_dependency_definitions"]]
    return [sorted(ranges), sorted(dlcs)]



def nexus_preflight(version, uploading):
    mod, history = mod_history()
    key = version_key(version)
    recorded = (key == version_key(mod["version"]) or any(
        key == version_key(item["version"]) for chain in history.values() for item in chain
    ) or any(key == version_key(item["version"]) for item in changelogs()))
    if not uploading:
        print(f"Read-only validation passed. Version already recorded on Nexus: {'yes' if recorded else 'no'}.")
        return None

    require(version_order(version)[0] > (0, 4, 0), "V0.4.0 is ineligible for upload.")
    require(not recorded, "Nexus already records this file, version or changelog. " + RECOVERY)
    previous = max(history[FILE_ID], key=lambda item: Decimal(item["position"]))
    require(version_order(version) > max(version_order(mod["version"]), version_order(previous["version"])),
            "The release would move the Nexus file or mod version backwards.")
    primary, manager = previous.get("is_primary", False), previous["supports_mod_managers"]
    effective = mod["main_file_version"]
    require(previous["category"] == "main" and type(primary) is bool and type(manager) is bool and
            (not primary or (effective and effective["id"] == previous["id"] and effective["is_primary"] is True)),
            "The Nexus predecessor or its primary and download preferences could not be verified.")
    return {"primary": primary, "manager": manager, "visibility": mod["status"],
            "dependencies": dependencies(previous["id"])}


def upload_enabled():
    return os.environ["GITHUB_EVENT_NAME"] == "release" and os.environ.get("NEXUS_UPLOAD_ENABLED") == "true"


def prepare(folder):
    event_name = os.environ["GITHUB_EVENT_NAME"]
    tag = os.environ["RELEASE_TAG"]
    event = (json.loads(Path(os.environ["GITHUB_EVENT_PATH"]).read_text(encoding="utf-8"))
             if event_name == "release" else None)
    sha = os.environ.get("GITHUB_SHA")
    release = release_identity(tag, event, sha)
    asset = release["asset"]
    path = folder / asset["name"]
    folder.mkdir(exist_ok=False)
    data = github(f"{GITHUB}/releases/assets/{asset['id']}", "application/octet-stream")
    tagged = {name: source_file(name, release["commit"]) for name in ("Directory.Build.props", *LICENSES)}
    verify_archive(data, release, tagged, lambda *args: inspect_assembly(*args, folder=folder))
    print(f"Verified release {release['release']} at {release['commit']}, {asset['name']} ({asset['digest']}).")
    uploading = upload_enabled()
    previous = nexus_preflight(release["version"], uploading)
    if not uploading:
        return

    popup = os.environ.get("NEXUS_REQUIREMENTS_POPUP")
    require(popup in ("true", "false"), "Set NEXUS_REQUIREMENTS_POPUP to the verified Nexus setting.")
    require(os.environ.get("GITHUB_RUN_ATTEMPT") == "1", "Upload reruns are blocked. " + RECOVERY)
    require(os.environ.get("RUNNER_DEBUG") != "1" and os.environ.get("ACTIONS_STEP_DEBUG", "").lower() != "true",
            "Disable Actions debug logging before running the Nexus upload.")
    require(release_identity(tag, event, sha) == release, "The GitHub release changed during validation.")
    path.write_bytes(data)
    (folder / "upload.json").write_text(json.dumps({"version": release["version"], **previous}), encoding="utf-8")
    outputs = {"upload": "true", "archive": path, "version": release["version"], "requirements_popup": popup,
               "primary": str(previous["primary"]).lower(), "manager": str(previous["manager"]).lower(),
               "changelog": release["changelog"]}
    with Path(os.environ["GITHUB_OUTPUT"]).open("a", encoding="utf-8") as handle:
        for key, value in outputs.items():
            boundary = uuid.uuid4().hex
            handle.write(f"{key}<<{boundary}\n{value}\n{boundary}\n")


def verify(expected, outcome, version_id):
    versions = nexus(f"/mod-files/{FILE_ID}/versions")["data"]["versions"]
    matches = [entry for entry in versions if version_key(entry["version"]) == version_key(expected["version"])]
    print(f"Nexus inspection found {len(matches)} matching version(s) for {expected['version']}.")
    require(outcome == "success", "The Nexus action reported failure. File creation and changelog posting can fail separately.")
    require(len(matches) == 1 and version_id and matches[0]["id"] == version_id and
            str(matches[0]["file"]["id"]) == FILE_ID, "Could not confirm the new Nexus file version uniquely.")
    entry = matches[0]
    require(entry["category"] == "main" and entry.get("is_primary", False) is expected["primary"] and
            entry["supports_mod_managers"] is expected["manager"], "New Nexus file category, primary or download preference differs.")
    require(dependencies(version_id) == expected["dependencies"], "Nexus dependency requirements were not inherited.")
    mod = nexus(f"/mods/{MOD_ID}")["data"]
    require(str(mod["id"]) == MOD_ID and mod["status"] == expected["visibility"] and
            mod["version"] == expected["version"], "Nexus mod version or visibility differs from expectations.")
    print(f"Confirmed Nexus version {expected['version']} and inherited dependencies.")


if __name__ == "__main__":
    stage = sys.argv[1]
    folder = Path(os.environ["RUNNER_TEMP"]) / "masterplanner-nexus"
    try:
        if stage == "prepare":
            prepare(folder)
        else:
            require(stage == "verify", "Unknown distribution stage.")
            expected = json.loads((folder / "upload.json").read_text(encoding="utf-8"))
            verify(expected, os.environ["NEXUS_RESULT"], os.environ["NEXUS_VERSION_ID"])
    except Exception as error:
        message = str(error) if isinstance(error, CheckFailed) else "Unexpected response or local validation error."
        print(f"Nexus distribution stopped during {stage}: {message}", file=sys.stderr)
        if stage == "verify":
            print(RECOVERY, file=sys.stderr)
        sys.exit(1)
