#!/usr/bin/env python3
"""Prepare a reviewable release section from the unpublished changelog entries."""

from __future__ import annotations

import argparse
import os
import re
import stat
import sys
import tempfile
from datetime import date
from pathlib import Path
from collections.abc import Sequence

from check_release_changelog import OPENING_FENCE, RELEASE_URL_PREFIX
from resolve_container_version import parse_semver


def headings(content: str):
    """Yield unfenced, uncommented level-two headings and their byte-independent offsets."""
    offset = 0
    fence = None
    in_comment = False
    for line in content.splitlines(keepends=True):
        plain = line.rstrip('\r\n')
        if fence is not None:
            if fence.fullmatch(plain):
                fence = None
        elif in_comment:
            in_comment = '-->' not in plain
        elif plain.lstrip(' ').startswith('<!--'):
            in_comment = '-->' not in plain
        else:
            opening = OPENING_FENCE.fullmatch(plain)
            if opening and (opening[1][0] == '~' or '`' not in opening[2]):
                marker = opening[1]
                fence = re.compile(rf' {{0,3}}{marker[0]}{{{len(marker)},}}[ \t]*')
            else:
                heading = re.fullmatch(r'##[ \t]+(.+?)[ \t]*', plain)
                if heading:
                    yield offset, offset + len(line), heading[1]
        offset += len(line)


def prepare(content: str, version: str, day: str) -> str:
    parse_semver(version, label='version')
    if not re.fullmatch(r'[0-9]{4}-[0-9]{2}-[0-9]{2}', day):
        raise ValueError('date must be YYYY-MM-DD')
    date.fromisoformat(day)
    sections = list(headings(content))
    unpublished = [i for i, (_, _, title) in enumerate(sections) if title == 'Não publicado']
    if len(unpublished) != 1:
        raise ValueError('expected exactly one Não publicado heading')
    version_match = re.compile(rf'(?<![\w.+-]){re.escape(version)}(?![\w.+-])')
    for _, _, title in sections:
        title_without_links = re.sub(r'(?<=\])\([^)]*\)', '', title)
        if re.match(r'\[?v?[0-9]+\.[0-9]+\.[0-9]+', title) and version_match.search(title_without_links):
            raise ValueError('version already exists or conflicts with another heading')
    index = unpublished[0]
    start = sections[index][1]
    end = sections[index + 1][0] if index + 1 < len(sections) else len(content)
    entries = content[start:end]
    meaningful = re.sub(r'<!--.*?-->', '', entries, flags=re.DOTALL).strip()
    if not meaningful:
        raise ValueError('Não publicado has no content')
    newline = '\r\n' if '\r\n' in content else '\n'
    release = f'## [{version}]({RELEASE_URL_PREFIX}{version}) — {day}'
    # Preserve all entry bytes and their ordering; insert the new heading before them.
    separator = '' if entries.startswith(newline) else newline
    return content[:start] + newline + release + newline + separator + entries + content[end:]


def main(argv: Sequence[str] | None = None) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument('--changelog', required=True, type=Path)
    parser.add_argument('--version', required=True)
    parser.add_argument('--date', required=True, help='release date, YYYY-MM-DD')
    args = parser.parse_args(argv)
    temporary = None
    try:
        raw = args.changelog.read_bytes()
        content = raw.decode('utf-8')
        result = prepare(content, args.version, args.date).encode('utf-8')
        mode = stat.S_IMODE(args.changelog.stat().st_mode)
        with tempfile.NamedTemporaryFile(dir=args.changelog.parent, delete=False) as file:
            temporary = Path(file.name)
            file.write(result)
            file.flush()
            os.fsync(file.fileno())
        os.chmod(temporary, mode)
        os.replace(temporary, args.changelog)
        temporary = None
    except (OSError, UnicodeError, ValueError) as error:
        print(f'Cannot prepare changelog: {error}', file=sys.stderr)
        return 1
    finally:
        if temporary is not None:
            temporary.unlink(missing_ok=True)
    print(f'Prepared {args.version} in {args.changelog}; review before publishing.')
    return 0


if __name__ == '__main__':
    raise SystemExit(main())
