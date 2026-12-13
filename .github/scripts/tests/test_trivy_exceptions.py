from __future__ import annotations

import datetime as dt
import re
import unittest
from pathlib import Path


REPOSITORY_ROOT = Path(__file__).resolve().parents[3]
IGNORE_PATH = REPOSITORY_ROOT / ".trivyignore"
SECURITY_DOCS = REPOSITORY_ROOT / "docs" / "security"
ENTRY = re.compile(r"^(CVE-\d{4}-\d{4,}|GHSA(?:-[0-9a-z]{4}){3}) exp:(\d{4}-\d{2}-\d{2})$")
MAX_DAYS = 45


def _entries() -> list[str]:
    if not IGNORE_PATH.is_file():
        return []
    return [
        line.strip()
        for line in IGNORE_PATH.read_text(encoding="utf-8").splitlines()
        if line.strip() and not line.lstrip().startswith("#")
    ]


class TrivyExceptionTests(unittest.TestCase):
    def test_every_exception_is_a_single_id_with_expiration(self) -> None:
        for entry in _entries():
            with self.subTest(entry=entry):
                self.assertRegex(entry, ENTRY)

    def test_every_exception_is_documented_with_a_short_window(self) -> None:
        documents = {
            path: path.read_text(encoding="utf-8")
            for path in SECURITY_DOCS.glob("*.md")
        }
        for entry in _entries():
            match = ENTRY.match(entry)
            self.assertIsNotNone(match, entry)
            identifier, expiration = match.group(1), match.group(2)
            with self.subTest(identifier=identifier):
                registros = [
                    path
                    for path, text in documents.items()
                    if identifier in text and re.fullmatch(r"\d{4}-\d{2}-\d{2}\.md", path.name)
                ]
                self.assertTrue(registros, f"{identifier} sem registro em docs/security/")
                registered = min(dt.date.fromisoformat(path.stem) for path in registros)
                window = dt.date.fromisoformat(expiration) - registered
                self.assertGreater(window.days, 0)
                self.assertLessEqual(window.days, MAX_DAYS)


if __name__ == "__main__":
    unittest.main()
