#!/usr/bin/env python3
"""Run the EditMode and PlayMode Unity tests in batchmode."""
import argparse
import json
import os
from pathlib import Path
import re
import signal
import subprocess
import tempfile
import xml.etree.ElementTree as ET

ROOT = Path(__file__).resolve().parents[1]
TESTS = (("editmode", "EditMode"), ("playmode", "PlayMode"))
SAFE_LINE = re.compile(r"^\[MuJoCo\] .*")
LICENSE_FAILURE = re.compile(
    r"no valid unity editor license|no unity license found|failed to activate (?:the |a )?license|"
    r"no valid license found|failed to update license|license is not active", re.IGNORECASE)


def launch(command, env):
    with subprocess.Popen(command, cwd=ROOT, env=env, stdout=subprocess.DEVNULL, stderr=subprocess.DEVNULL,
                          start_new_session=True) as process:
        try:
            return process.wait(timeout=420)
        except subprocess.TimeoutExpired:
            try:
                os.killpg(process.pid, signal.SIGKILL)
            except ProcessLookupError:
                pass
            process.wait()
            return 124


def test_file(raw_xml, output, kind):
    if not raw_xml.exists():
        return False, "Unity did not produce test XML"
    root = ET.parse(raw_xml).getroot()
    # A test can log or echo arbitrary editor output. Keep result structure, not captured stdout.
    for element in root.iter():
        for child in list(element):
            if child.tag in ("output", "command-line", "environment"):
                element.remove(child)
    ET.ElementTree(root).write(output / f"{kind}.xml", encoding="utf-8", xml_declaration=True)
    passed = (root.tag == "test-run" and root.attrib.get("result") == "Passed" and
              int(root.attrib.get("total", "0")) > 0 and root.attrib.get("failed") == "0")
    return passed, f"test XML: {root.attrib.get('result', 'missing result')}; {root.attrib.get('total', '0')} tests"


def run(unity, output, raw, keep, env, name, arg):
    raw_log, raw_xml = raw / f"{name}.log", raw / f"{name}.xml"
    command = [str(unity), "-batchmode", "-nographics", "-projectPath", str(ROOT), "-logFile", str(raw_log)]
    command += ["-runTests", "-testPlatform", arg, "-testResults", str(raw_xml)]
    try:
        rc = launch(command, env)
    except OSError:
        rc = 125
    text = raw_log.read_text(encoding="utf-8", errors="replace") if raw_log.exists() else ""
    if keep and raw_log.exists():
        (keep / raw_log.name).write_text(text, encoding="utf-8")
    if keep and raw_xml.exists():
        (keep / raw_xml.name).write_bytes(raw_xml.read_bytes())

    try:
        result, evidence = test_file(raw_xml, output, name)
    except (ET.ParseError, ValueError):
        result, evidence = False, "Malformed test XML"
    if LICENSE_FAILURE.search(text) and (rc != 0 or not result):
        evidence = "Unity editor reported a license/activation failure"
    if rc == 124:
        evidence = "Unity timed out after 420 seconds"
    if rc == 125:
        evidence = "Cannot start the pinned Unity executable"
    passed = rc == 0 and result
    state = {"exit": rc, "passed": passed, "evidence": evidence}
    (output / f"{name}.json").write_text(json.dumps(state) + "\n")
    allowed = [line for line in text.splitlines() if SAFE_LINE.fullmatch(line)]
    (output / f"{name}.log").write_text("\n".join([f"Unity exit {rc}: {evidence}", *allowed]) + "\n")
    print(f"{name}: Unity exit {rc}; {evidence}", flush=True)
    return passed


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("--unity", type=Path, required=True)
    parser.add_argument("--output", type=Path, required=True)
    parser.add_argument("--keep-raw", type=Path)
    args = parser.parse_args()
    args.output.mkdir(parents=True, exist_ok=True)
    if args.keep_raw:
        args.keep_raw.mkdir(parents=True, exist_ok=True)
    env = os.environ.copy()
    revision = subprocess.check_output(["git", "rev-parse", "HEAD"], cwd=ROOT, text=True).strip()
    worktree = subprocess.check_output(["git", "status", "--porcelain"], cwd=ROOT, text=True)
    env.update(MUJOCO_QUEST_GIT_COMMIT=revision, MUJOCO_QUEST_GIT_WORKTREE="dirty" if worktree else "clean")
    with tempfile.TemporaryDirectory(prefix="mujoco-unity-quest-unity-") as tmp:
        raw = Path(tmp)
        results = [run(args.unity, args.output, raw, args.keep_raw, env, name, platform) for name, platform in TESTS]
    return 0 if all(results) else 1


if __name__ == "__main__":
    raise SystemExit(main())
