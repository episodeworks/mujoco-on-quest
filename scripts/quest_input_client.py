#!/usr/bin/env python3
"""Call the opt-in Unity Editor Quest input API once."""

import argparse
import json
import socket
import sys
from pathlib import Path

VERSION = 1
MAX_LINE_BYTES = 8192


def exchange(discovery, op, fields):
    if discovery["version"] != VERSION:
        raise ValueError("unsupported discovery version")
    request = dict(version=VERSION, token=discovery["token"], op=op, **fields)
    line = json.dumps(request, allow_nan=False, separators=(",", ":")).encode("utf-8")
    if len(line) > MAX_LINE_BYTES:
        raise ValueError("request is larger than 8192 bytes")
    with socket.create_connection(("127.0.0.1", discovery["port"]), timeout=8) as conn:
        conn.sendall(line + b"\n")
        with conn.makefile("rb") as stream:
            reply = stream.readline(MAX_LINE_BYTES + 2)
    if not reply.endswith(b"\n") or len(reply) > MAX_LINE_BYTES + 1:
        raise ValueError("no complete bounded response")
    result = json.loads(reply)
    if result.get("version") != VERSION or result.get("source") != "program_api":
        raise ValueError("unexpected response envelope")
    return result


def main():
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument("discovery", type=Path)
    commands = parser.add_subparsers(dest="op", required=True)
    for name in ("describe", "set_input", "observe", "disable"):
        commands.add_parser(name)
    commands.add_parser("advance").add_argument("steps", type=int)
    args = parser.parse_args()

    try:
        fields = {}
        if args.op == "set_input":
            line = sys.stdin.buffer.read(MAX_LINE_BYTES + 1)
            if len(line) > MAX_LINE_BYTES:
                raise ValueError("input is larger than 8192 bytes")
            fields["input"] = json.loads(line)
        elif args.op == "advance":
            fields["steps"] = args.steps
        discovery = json.loads(args.discovery.read_text(encoding="utf-8"))
        result = exchange(discovery, args.op, fields)
    except (KeyError, OSError, TypeError, ValueError):
        print("Could not complete the request. Check the discovery file, Editor, and input.", file=sys.stderr)
        return 1
    print(json.dumps(result, indent=2))
    return 0 if result.get("ok") is True else 1


if __name__ == "__main__":
    raise SystemExit(main())
