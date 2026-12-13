"""Contract of .github/quality/code-quality-rating.json and of the quality badge."""

from __future__ import annotations

import contextlib
import datetime as date
import importlib.util
import io
import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path
from types import ModuleType


REPOSITORY_ROOT = Path(__file__).resolve().parents[3]
SCRIPTS_DIRECTORY = REPOSITORY_ROOT / ".github" / "scripts"
PUBLISHER_PATH = SCRIPTS_DIRECTORY / "publish_quality_badges.py"
VERSIONED_RATING = REPOSITORY_ROOT / ".github" / "quality" / "code-quality-rating.json"
GREEN = "#2e7d32"
RED = "#b91c1c"
GRAY = "#9ca3af"

if str(SCRIPTS_DIRECTORY) not in sys.path:
    sys.path.insert(0, str(SCRIPTS_DIRECTORY))


def load_publisher() -> ModuleType:
    if not PUBLISHER_PATH.is_file():
        raise AssertionError(f"quality badge publisher is missing: {PUBLISHER_PATH}")
    spec = importlib.util.spec_from_file_location("publish_quality_badges", PUBLISHER_PATH)
    if spec is None or spec.loader is None:
        raise AssertionError("quality badge publisher could not be loaded")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def rating(**overrides: object) -> dict[str, object]:
    value: dict[str, object] = {
        "schemaVersion": 1,
        "rating": "Good",
        "capturedAt": "2026-12-01",
        "commit": "0123456789abcdef0123456789abcdef01234567",
        "source": "https://github.com/ifpebj-ti/lab-solos/security/quality",
        "categories": {"Reliability": "Good", "Maintainability": "Excellent"},
        "evidence": "docs/entregas/unidade-2/code-quality/painel-2026-12-01.png",
    }
    value.update(overrides)
    return {key: item for key, item in value.items() if item is not None}


def offline_runner(command: list[str], **_: object) -> subprocess.CompletedProcess[str]:
    return subprocess.CompletedProcess(command, 0, stdout="0\n", stderr="")


class QualityRatingContractTests(unittest.TestCase):
    def setUp(self) -> None:
        self.publisher = load_publisher()

    def test_complete_rating_is_accepted(self) -> None:
        accepted = self.publisher.validate_rating(rating())

        self.assertEqual(accepted["rating"], "Good")
        self.assertEqual(accepted["capturedAt"], "2026-12-01")
        self.assertEqual(accepted["commit"], "0123456789abcdef0123456789abcdef01234567")

    def test_rating_without_date_or_commit_is_invalid(self) -> None:
        for missing in ("capturedAt", "commit", "rating", "source", "categories", "evidence"):
            with self.subTest(missing=missing):
                incomplete = rating()
                del incomplete[missing]
                with self.assertRaises(self.publisher.RatingError):
                    self.publisher.validate_rating(incomplete)

    def test_rejects_malformed_fields(self) -> None:
        tomorrow = (date.date.today() + date.timedelta(days=1)).isoformat()
        cases = {
            "schema version": rating(schemaVersion=2),
            "boolean schema version": rating(schemaVersion=True),
            "empty rating": rating(rating="  "),
            "date format": rating(capturedAt="01/12/2026"),
            "impossible date": rating(capturedAt="2026-02-30"),
            "future date": rating(capturedAt=tomorrow),
            "short commit": rating(commit="0123456"),
            "uppercase commit": rating(commit="0123456789ABCDEF0123456789ABCDEF01234567"),
            "source outside GitHub": rating(source="https://example.com/quality"),
            "plain http source": rating(source="http://github.com/ifpebj-ti/lab-solos"),
            "empty categories": rating(categories={}),
            "non-text category": rating(categories={"Reliability": 3}),
            "evidence outside the delivery folder": rating(evidence="README.md"),
            "evidence with traversal": rating(
                evidence="docs/entregas/unidade-2/code-quality/../../../../README.png"
            ),
            "evidence that is not an image": rating(
                evidence="docs/entregas/unidade-2/code-quality/painel.md"
            ),
            "unknown field": rating(note="Good"),
        }
        for name, value in cases.items():
            with self.subTest(name=name):
                with self.assertRaises(self.publisher.RatingError):
                    self.publisher.validate_rating(value)

    def test_overall_rating_cannot_be_better_than_the_worst_category(self) -> None:
        cases = {
            "good over a fair category": rating(
                rating="Good", categories={"Reliability": "Fair", "Maintainability": "Good"}
            ),
            "excellent over a good category": rating(
                rating="Excellent",
                categories={"Reliability": "Excellent", "Maintainability": "Good"},
            ),
            "good over an unknown label": rating(
                rating="Good", categories={"Reliability": "Needs work"}
            ),
        }
        for name, value in cases.items():
            with self.subTest(name=name):
                with self.assertRaisesRegex(self.publisher.RatingError, "worst category"):
                    self.publisher.validate_rating(value)

        for name, value in {
            "good with good categories": rating(
                categories={"Reliability": "Good", "Maintainability": "Good"}
            ),
            "good with an excellent category": rating(),
            "fair with good categories": rating(rating="Fair"),
        }.items():
            with self.subTest(name=name):
                self.assertIs(self.publisher.validate_rating(value), value)

    def test_badge_color_follows_the_worst_category(self) -> None:
        self.assertEqual(
            self.publisher.quality_message(
                {"rating": "Good", "categories": {"Reliability": "Fair"}}
            ),
            ("Good", RED),
        )
        self.assertEqual(
            self.publisher.quality_message(
                rating(categories={"Reliability": "Good", "Maintainability": "Good"})
            ),
            ("Good", GREEN),
        )

    def test_rating_must_be_a_json_object(self) -> None:
        for value in ([], "Good", None, 1):
            with self.subTest(value=value):
                with self.assertRaises(self.publisher.RatingError):
                    self.publisher.validate_rating(value)

    def test_quality_badge_reflects_the_registered_rating(self) -> None:
        self.assertEqual(
            self.publisher.quality_message(rating(rating="Excellent")), ("Excellent", GREEN)
        )
        self.assertEqual(self.publisher.quality_message(rating()), ("Good", GREEN))
        self.assertEqual(self.publisher.quality_message(rating(rating="Fair")), ("Fair", RED))
        self.assertEqual(self.publisher.quality_message(None), ("indisponível", GRAY))


class QualityRatingFileTests(unittest.TestCase):
    def setUp(self) -> None:
        self.publisher = load_publisher()
        self.directory = tempfile.TemporaryDirectory()
        self.root = Path(self.directory.name)
        self.output = self.root / "badges"

    def tearDown(self) -> None:
        self.directory.cleanup()

    def run_publisher(self, rating_path: Path) -> tuple[int, str]:
        stdout = io.StringIO()
        stderr = io.StringIO()
        with contextlib.redirect_stdout(stdout), contextlib.redirect_stderr(stderr):
            exit_code = self.publisher.main(
                [
                    "--rating",
                    str(rating_path),
                    "--repository",
                    "ifpebj-ti/lab-solos",
                    "--output-directory",
                    str(self.output),
                ],
                runner=offline_runner,
            )
        return exit_code, stdout.getvalue() + stderr.getvalue()

    def test_missing_rating_publishes_unavailable_quality_badge(self) -> None:
        exit_code, _ = self.run_publisher(self.root / "absent.json")

        self.assertEqual(exit_code, 0)
        badge = (self.output / "quality.svg").read_text(encoding="utf-8")
        self.assertIn("indisponível", badge)
        self.assertIn(GRAY, badge)
        self.assertTrue((self.output / "vulnerabilities.svg").is_file())

    def test_registered_rating_is_published_in_the_badge_and_summary(self) -> None:
        path = self.root / "rating.json"
        path.write_text(json.dumps(rating()), encoding="utf-8")

        exit_code, _ = self.run_publisher(path)

        self.assertEqual(exit_code, 0)
        badge = (self.output / "quality.svg").read_text(encoding="utf-8")
        self.assertIn("Good", badge)
        self.assertIn(GREEN, badge)
        summary = json.loads((self.output / "quality-summary.json").read_text(encoding="utf-8"))
        self.assertEqual(summary["quality"]["status"], "available")
        self.assertEqual(summary["quality"]["capturedAt"], "2026-12-01")
        self.assertEqual(
            summary["quality"]["commit"], "0123456789abcdef0123456789abcdef01234567"
        )

    def test_invalid_rating_json_exits_with_code_two(self) -> None:
        cases = {
            "syntax": "{not json",
            "duplicate field": '{"rating": "Good", "rating": "Poor"}',
            "without commit": json.dumps(rating(commit=None)),
            "without date": json.dumps(rating(capturedAt=None)),
        }
        for name, content in cases.items():
            with self.subTest(name=name):
                path = self.root / f"{name}.json"
                path.write_text(content, encoding="utf-8")

                exit_code, output = self.run_publisher(path)

                self.assertEqual(exit_code, 2)
                self.assertIn("code-quality-rating invalid", output)
                badge = (self.output / "quality.svg").read_text(encoding="utf-8")
                self.assertIn("indisponível", badge)

    def test_versioned_rating_is_valid_when_registered(self) -> None:
        if not VERSIONED_RATING.exists():
            self.skipTest(
                "code-quality-rating.json is created only after a maintainer captures the panel"
            )
        accepted = self.publisher.load_rating(VERSIONED_RATING)
        self.assertIsNotNone(accepted)
        self.assertTrue(
            (REPOSITORY_ROOT / str(accepted["evidence"])).is_file(),
            "the captured panel image referenced by the rating must be versioned",
        )


if __name__ == "__main__":
    unittest.main()
