#!/usr/bin/env python3
import argparse
import re
import subprocess
from pathlib import Path


def check(condition, message):
    if not condition:
        raise SystemExit(message)


def pinvoke_symbols(path):
    source = path.read_text()
    imports = re.findall(r'\[\s*DllImport\s*\(\s*"mujoco"[^]]*\]', source)
    # Match each attribute with its own declaration; an unparsed attribute must fail the check.
    declarations = re.findall(
        r'\[\s*DllImport\s*\(\s*"mujoco"([^]]*)\)\s*\]\s*'
        r'public\s+static\s+(?:unsafe\s+)?extern\s+[\w.*]+\s+(\w+)\s*\(', source
    )
    check(len(declarations) == len(imports) and len(declarations) >= 300,
          f"{path}: parsed {len(declarations)} of {len(imports)} MuJoCo imports; expected at least 300")
    symbols = set()
    for attributes, method in declarations:
        entry_point = re.search(r'\bEntryPoint\s*=\s*"(\w+)"', attributes)
        check(entry_point or not re.search(r"\bEntryPoint\b", attributes),
              f"{path}: could not parse EntryPoint for {method}")
        symbols.add(entry_point.group(1) if entry_point else method)
    check(len(symbols) >= 300, f"{path}: only {len(symbols)} distinct required exports")
    return symbols


def run(tool_dir, tool, *args):
    return subprocess.check_output([tool_dir / tool, *args], text=True)


def check_binary(tool_dir, path, required):
    elf = run(tool_dir, "llvm-readelf", "--file-header", "--program-headers", "--wide", "--notes", path)
    for pattern in (r"Class:\s+ELF64", r"Machine:\s+AArch64", r"Type:\s+DYN\b"):
        check(re.search(pattern, elf), f"{path}: not an ARM64 ELF shared object ({pattern})")
    loads = [line.split() for line in elf.splitlines() if re.match(r"^\s+LOAD\s", line)]
    check(loads, f"{path}: no PT_LOAD segments")
    for fields in loads:
        check(int(fields[-1], 16) == 0x4000, f"{path}: PT_LOAD alignment {fields[-1]}, expected 0x4000")
        check((int(fields[1], 16) - int(fields[2], 16)) % 0x4000 == 0,
              f"{path}: PT_LOAD offset and virtual address are not congruent modulo 0x4000")

    android = re.search(r"NT_ANDROID_TYPE_IDENT\s+description data: ([0-9a-f ]+)", elf)
    check(android, f"{path}: missing Android NDK identification note")
    note = bytes.fromhex(android.group(1))
    check(len(note) == 132 and int.from_bytes(note[:4], "little") == 29 and
          note[4:68].rstrip(b"\0") == b"r27c" and note[68:132].rstrip(b"\0") == b"12479018",
          f"{path}: expected native Android API 29, built with r27c (12479018)")

    defined = set()
    for line in run(tool_dir, "llvm-nm", "--dynamic", "--defined-only", "--format=posix", path).splitlines():
        if line:
            defined.add(line.split()[0].split("@", 1)[0])
    missing = required - defined
    check(not missing, f"{path}: {len(missing)} missing defined dynamic exports: {', '.join(sorted(missing))}")
    print(f"{path}: ARM64, native API 29 / NDK r27c, {len(loads)} PT_LOAD segments at 0x4000, "
          f"{len(required)} required dynamic exports")


def main():
    parser = argparse.ArgumentParser(description="Check MuJoCo Android ELF files against pinned Unity P/Invokes.")
    parser.add_argument("--tools", required=True, type=Path)
    parser.add_argument("--bindings", required=True, type=Path)
    parser.add_argument("libraries", nargs="+", type=Path)
    args = parser.parse_args()
    required = pinvoke_symbols(args.bindings)
    for library in args.libraries:
        check_binary(args.tools, library, required)


if __name__ == "__main__":
    main()
