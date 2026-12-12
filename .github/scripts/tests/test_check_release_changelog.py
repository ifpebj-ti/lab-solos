import re
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path


SCRIPT = Path(__file__).parents[1] / "check_release_changelog.py"
REPOSITORY_CHANGELOG = Path(__file__).parents[3] / "CHANGELOG.md"
FIXTURES = Path(__file__).with_name("fixtures") / "release_changelog"
VERSION = "2.7.5"
SHA = "0123456789abcdef0123456789abcdef01234567"
RELEASE_URL_PREFIX = "https://github.com/ifpebj-ti/lab-solos/releases/tag/"
RELEASE_URL = f"{RELEASE_URL_PREFIX}{VERSION}"
HEADING = f"## [{VERSION}]({RELEASE_URL}) — 2026-11-10"
EXCEPTIONS_HEADING = "## Exceções históricas"
# Tags without a published release when the matrix was reconciled (issue #562).
TAGS_WITHOUT_PUBLISHED_RELEASE = ("1.0.1", "v1.0.0")
HISTORICAL_EXCEPTIONS = f"""{EXCEPTIONS_HEADING}

Tags anteriores ao fluxo atual, fora do formato das seções de release.

| Tag ou versão | Situação | Tratamento |
| --- | --- | --- |
| `1.0.1` | Tag sem release; imagem fora do GHCR. | Release histórica [1.0.1]({RELEASE_URL_PREFIX}1.0.1). |
| `v1.0.0` | Release em rascunho. | Rascunho removido; tag preservada. |
| `2.1.0` | Imagens GHCR sem tag. | Somente documentadas. |

### `{VERSION}` citada em uma exceção

- Menção a [{VERSION}]({RELEASE_URL}) fora das seções de release.
"""


def section_bodies(content):
    """Map each level-two heading title to the text up to the next one."""
    parts = re.split(r"^## (.+)$", content, flags=re.MULTILINE)
    return dict(zip(parts[1::2], parts[2::2]))


class CheckReleaseChangelogTests(unittest.TestCase):
    def run_cli(self, changelog, version=VERSION):
        return subprocess.run(
            [
                sys.executable,
                str(SCRIPT),
                "--version",
                version,
                "--sha",
                SHA,
                "--changelog",
                str(changelog),
            ],
            check=False,
            capture_output=True,
            encoding="utf-8",
        )

    def run_content(self, content):
        with tempfile.TemporaryDirectory() as directory:
            changelog = Path(directory) / "CHANGELOG.md"
            changelog.write_text(content, encoding="utf-8")
            return self.run_cli(changelog)

    def assert_rejected(self, result, message, version=VERSION):
        self.assertEqual(1, result.returncode, result.stderr)
        self.assertIn(version, result.stderr)
        self.assertIn(SHA, result.stderr)
        self.assertIn(message, result.stderr)

    def test_approves_exact_release_heading(self):
        result = self.run_cli(FIXTURES / "valid.md")
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertIn(VERSION, result.stdout)
        self.assertIn(SHA, result.stdout)

    def test_rejects_heading_without_iso_format(self):
        result = self.run_cli(FIXTURES / "invalid_format.md")
        self.assert_rejected(result, "invalid release heading")

    def test_rejects_impossible_date_and_mismatched_release_url(self):
        for heading in (
            HEADING.replace("2026-11-10", "2026-02-30"),
            HEADING.replace(RELEASE_URL, f"{RELEASE_URL_PREFIX}2.7.4"),
            HEADING.replace(RELEASE_URL, RELEASE_URL.replace("/lab-solos/", "/other/")),
        ):
            with self.subTest(heading=heading):
                self.assert_rejected(self.run_content(heading), "invalid release heading")

    def test_rejects_duplicate_release_headings(self):
        result = self.run_cli(FIXTURES / "duplicate.md")
        self.assert_rejected(result, "multiple release headings")

    def test_rejects_valid_heading_accompanied_by_an_ambiguous_heading(self):
        for ambiguous in (
            f"## [{VERSION} / 2.7.6]",
            f"## [2.7.6 / {VERSION}]",
            f"## [2.7.6]({RELEASE_URL_PREFIX}2.7.6) / [{VERSION}]({RELEASE_URL})",
        ):
            with self.subTest(ambiguous=ambiguous):
                result = self.run_content(f"{HEADING}\n\n{ambiguous}\n")
                self.assert_rejected(result, "multiple release headings")

    def test_ignores_mentions_in_body_and_markdown_examples(self):
        result = self.run_cli(FIXTURES / "examples.md")
        self.assert_rejected(result, "no release heading")

    def test_ignores_similar_versions(self):
        result = self.run_cli(FIXTURES / "similar_versions.md")
        self.assert_rejected(result, "no release heading")

    def test_rejects_unreleased_section_only(self):
        result = self.run_cli(FIXTURES / "unreleased.md")
        self.assert_rejected(result, "no release heading")

    def test_rejects_noncanonical_requested_version(self):
        version = "v2.7.5"
        result = self.run_cli(FIXTURES / "valid.md", version)
        self.assert_rejected(result, "canonical SemVer", version)

    def test_reports_file_read_failure_with_release_context(self):
        result = self.run_cli(FIXTURES / "missing.md")
        self.assert_rejected(result, "could not read changelog")

    def test_accepts_historical_exceptions_section_after_release_sections(self):
        valid = (FIXTURES / "valid.md").read_text(encoding="utf-8")
        result = self.run_content(f"{valid}\n{HISTORICAL_EXCEPTIONS}")
        self.assertEqual(0, result.returncode, result.stderr)
        self.assertIn("changelog release heading verified", result.stdout)

    def test_historical_exceptions_section_keeps_release_rules(self):
        unreleased = "# Changelog\n\n## Não publicado\n\n"
        scenarios = (
            (f"{unreleased}{HISTORICAL_EXCEPTIONS}", "no release heading"),
            (f"{HEADING.replace('2026-11-10', '10/11/2026')}\n\n{HISTORICAL_EXCEPTIONS}", "invalid release heading"),
            (f"{HEADING}\n\n{HEADING}\n\n{HISTORICAL_EXCEPTIONS}", "multiple release headings"),
            (f"{HEADING}\n\n{HISTORICAL_EXCEPTIONS}\n{HEADING}\n", "multiple release headings"),
        )
        for content, message in scenarios:
            with self.subTest(message=message, content=content):
                self.assert_rejected(self.run_content(content), message)

    def test_repository_changelog_publishes_historical_exceptions(self):
        content = REPOSITORY_CHANGELOG.read_text(encoding="utf-8-sig")
        sections = section_bodies(content)
        titles = list(sections)
        self.assertIn("Não publicado", titles)
        self.assertIn("Exceções históricas", titles)
        # The release preparation inserts new versions right after "Não publicado",
        # so the exceptions must stay after every release section.
        self.assertEqual("Exceções históricas", titles[-1])
        for tag in TAGS_WITHOUT_PUBLISHED_RELEASE:
            with self.subTest(tag=tag):
                self.assertRegex(
                    sections["Exceções históricas"],
                    rf"(?m)^\| `{re.escape(tag)}` \|",
                )

        latest = re.search(r"(?m)^## \[([0-9]+\.[0-9]+\.[0-9]+)\]\(", content)
        self.assertIsNotNone(latest, "repository changelog has no release section")
        result = self.run_cli(REPOSITORY_CHANGELOG, latest[1])
        self.assertEqual(0, result.returncode, result.stderr)


if __name__ == "__main__":
    unittest.main()
