#!/usr/bin/env python3
"""No-license checks for a clean, full mujoco-unity-quest checkout."""
import json
from pathlib import Path, PurePosixPath
import re
import subprocess
import sys

ROOT = Path(__file__).resolve().parents[1]
PIN = "6000.3.30f1"
REVISION = "2fdaaa454674"


def git(*args):
    return subprocess.check_output(["git", *args], cwd=ROOT).decode()


def require(condition, message):
    if not condition:
        raise ValueError(message)


def assets():
    tracked = set(filter(None, git("ls-files", "-z", "--", "Assets").split("\0")))
    files = {p for p in tracked if not p.endswith(".meta")}
    folders = {str(parent) for p in files for parent in PurePosixPath(p).parents if str(parent) not in (".", "Assets")}
    expected = {p + ".meta" for p in files | folders}
    require(not expected - tracked, f"Missing Unity .meta: {sorted(expected - tracked)}")
    orphans = (tracked - files) - expected
    require(not orphans, f"Orphan Unity .meta: {sorted(orphans)}")
    print(f"Unity .meta: {len(files)} files, {len(folders)} folders")


def packages():
    manifest = json.loads((ROOT / "Packages/manifest.json").read_text())["dependencies"]
    lock = json.loads((ROOT / "Packages/packages-lock.json").read_text())["dependencies"]
    for name, version in manifest.items():
        is_mujoco_git = name == "org.mujoco" and version == "https://github.com/google-deepmind/mujoco.git?path=unity#4.1.0"
        require(is_mujoco_git or (type(version) is str and re.fullmatch(r"\d+\.\d+\.\d+(?:-[\w.-]+)?", version)),
                f"{name}: manifest version is not pinned")
        require(name in lock and lock[name]["version"] == version and lock[name]["depth"] == 0,
                f"{name}: manifest and lock disagree")
        if is_mujoco_git:
            require(lock[name].get("source") == "git" and
                    lock[name].get("hash") == "86d5b4407bb22242dfed458c1be8d7e0997ed492",
                    f"{name}: expected the locked MuJoCo 4.1.0 commit")
    for name, package in lock.items():
        require(type(package["depth"]) is int and package["depth"] >= 0 and type(package["version"]) is str,
                f"{name}: invalid lock entry")
        require((package["depth"] == 0) == (name in manifest), f"{name}: invalid direct dependency depth")
        require(set(package["dependencies"]) <= lock.keys(), f"{name}: unresolved dependency")
    version = (ROOT / "ProjectSettings/ProjectVersion.txt").read_text()
    require(version.splitlines() == [f"m_EditorVersion: {PIN}", f"m_EditorVersionWithRevision: {PIN} ({REVISION})"],
            f"Expected the pinned Unity version {PIN} and revision")
    print(f"Unity {PIN}; {len(manifest)} direct / {len(lock)} locked packages")


def main():
    require(not git("status", "--porcelain"), "Run static checks in a clean checkout.")
    require(git("rev-parse", "--is-shallow-repository").strip() == "false", "A full checkout is required.")
    git("lfs", "version")
    subprocess.run(["git", "lfs", "fetch", "--all", "origin"], check=True, cwd=ROOT)
    subprocess.run(["git", "lfs", "fsck", "--objects", "--pointers", "HEAD"], check=True, cwd=ROOT)
    assets()
    packages()


if __name__ == "__main__":
    try:
        main()
    except (ValueError, KeyError, TypeError, OSError, subprocess.CalledProcessError) as exc:
        sys.exit(f"Static checks failed: {exc}")
