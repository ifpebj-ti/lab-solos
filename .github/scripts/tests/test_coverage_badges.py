from __future__ import annotations

import importlib.util
import json
import sys
import tempfile
import unittest
from pathlib import Path
from types import ModuleType


REPOSITORY_ROOT = Path(__file__).resolve().parents[3]
SCRIPTS_DIRECTORY = REPOSITORY_ROOT / ".github" / "scripts"
PUBLISHER_PATH = SCRIPTS_DIRECTORY / "publish_coverage_badges.py"
VERSIONED_POLICY = REPOSITORY_ROOT / ".github" / "quality" / "coverage-policy.json"
GREEN = "#2e7d32"
RED = "#b91c1c"
GATE_PERCENT = 80

if str(SCRIPTS_DIRECTORY) not in sys.path:
    sys.path.insert(0, str(SCRIPTS_DIRECTORY))


def load_publisher() -> ModuleType:
    if not PUBLISHER_PATH.is_file():
        raise AssertionError(f"coverage badge publisher is missing: {PUBLISHER_PATH}")
    spec = importlib.util.spec_from_file_location("publish_coverage_badges", PUBLISHER_PATH)
    if spec is None or spec.loader is None:
        raise AssertionError("coverage badge publisher could not be loaded")
    module = importlib.util.module_from_spec(spec)
    spec.loader.exec_module(module)
    return module


def policy(branches: object = GATE_PERCENT, **overrides: object) -> dict:
    return {
        "schemaVersion": 1,
        "branchesMinimumPercent": branches,
        "criticalBranchesMinimumPercent": 90,
        **overrides,
    }


def report(module: str, lines: tuple[int, int], branches: tuple[int, int], sha: str = "a" * 40) -> dict:
    return {
        "schemaVersion": 2,
        "module": module,
        "sha": sha,
        "run_id": "12345",
        "run_attempt": 2,
        "metrics": {
            "lines": {"covered": lines[0], "total": lines[1]},
            "branches": {"covered": branches[0], "total": branches[1]},
        },
    }


class CoverageBadgeTests(unittest.TestCase):
    def setUp(self) -> None:
        self.publisher = load_publisher()

    def invoke(
        self,
        directory: Path,
        frontend: dict | None,
        backend: dict | None,
        coverage_policy: dict | str | None = None,
        *,
        use_default_policy: bool = False,
        expected_status: int = 0,
    ) -> tuple[Path, Path, Path]:
        frontend_path = directory / "frontend.json"
        backend_path = directory / "backend.json"
        if frontend is not None:
            frontend_path.write_text(json.dumps(frontend), encoding="utf-8")
        if backend is not None:
            backend_path.write_text(json.dumps(backend), encoding="utf-8")
        output = directory / "badges"
        arguments = [
            "--frontend", str(frontend_path),
            "--backend", str(backend_path),
            "--output-directory", str(output),
            "--sha", "a" * 40,
            "--run-id", "12345",
            "--run-attempt", "2",
        ]
        if not use_default_policy:
            policy_path = directory / "coverage-policy.json"
            value = policy() if coverage_policy is None else coverage_policy
            policy_path.write_text(
                value if isinstance(value, str) else json.dumps(value), encoding="utf-8"
            )
            arguments += ["--policy", str(policy_path)]
        result = self.publisher.main(arguments)
        self.assertEqual(result, expected_status)
        return (
            output / "coverage-lines.svg",
            output / "coverage-branches.svg",
            output / "coverage-summary.json",
        )

    def test_badges_show_the_lower_module_and_summary_identity(self) -> None:
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            lines, branches, summary_path = self.invoke(
                root,
                report("frontend", (80, 100), (80, 100)),
                report("backend", (61, 100), (92, 100)),
            )

            lines_svg = lines.read_text(encoding="utf-8")
            branches_svg = branches.read_text(encoding="utf-8")
            self.assertIn("coverage-lines", lines_svg)
            self.assertIn("61.00%", lines_svg)
            self.assertNotIn("80.00%", lines_svg)
            self.assertIn("coverage-branches", branches_svg)
            self.assertIn("80.00%", branches_svg)
            self.assertIn(GREEN, branches_svg)

            summary = json.loads(summary_path.read_text(encoding="utf-8"))
            self.assertEqual(summary["sha"], "a" * 40)
            self.assertEqual(summary["run_id"], "12345")
            self.assertEqual(summary["run_attempt"], 2)
            self.assertEqual(summary["metrics"]["lines"]["percent"], 61.0)
            self.assertEqual(summary["metrics"]["branches"]["percent"], 80.0)

    def test_lines_are_informative_and_below_threshold_branches_are_red(self) -> None:
        with tempfile.TemporaryDirectory() as temporary:
            lines, branches, _summary = self.invoke(
                Path(temporary),
                report("frontend", (40, 100), (79, 100)),
                report("backend", (75, 100), (90, 100)),
            )
            lines_svg = lines.read_text(encoding="utf-8")
            branches_svg = branches.read_text(encoding="utf-8")
            self.assertIn("40.00%", lines_svg)
            self.assertIn("#2563eb", lines_svg)
            self.assertIn("79.00%", branches_svg)
            self.assertIn(RED, branches_svg)

    def test_unrounded_branch_ratio_below_threshold_remains_red(self) -> None:
        with tempfile.TemporaryDirectory() as temporary:
            _lines, branches, _summary = self.invoke(
                Path(temporary),
                report("frontend", (80, 100), (79_999, 100_000)),
                report("backend", (80, 100), (80, 100)),
            )
            svg = branches.read_text(encoding="utf-8")
            self.assertIn("80.00%", svg)
            self.assertIn(RED, svg)

    def test_branch_badge_color_follows_the_policy_threshold(self) -> None:
        cases = (
            (80, (79_99, 100_00), RED),
            (80, (80, 100), GREEN),
            (90, (89_99, 100_00), RED),
            (90, (90, 100), GREEN),
            (90, (85, 100), RED),
        )
        for minimum, branches, color in cases:
            with self.subTest(minimum=minimum, branches=branches):
                with tempfile.TemporaryDirectory() as temporary:
                    _lines, badge, _summary = self.invoke(
                        Path(temporary),
                        report("frontend", (80, 100), branches),
                        report("backend", (80, 100), (99, 100)),
                        policy(minimum),
                    )
                    self.assertIn(color, badge.read_text(encoding="utf-8"))

    def test_default_policy_is_the_versioned_policy_file(self) -> None:
        minimum = json.loads(VERSIONED_POLICY.read_text(encoding="utf-8"))[
            "branchesMinimumPercent"
        ]
        for branches, color in (
            ((minimum * 100 - 1, 10_000), RED),
            ((minimum, 100), GREEN),
        ):
            with self.subTest(branches=branches):
                with tempfile.TemporaryDirectory() as temporary:
                    _lines, badge, _summary = self.invoke(
                        Path(temporary),
                        report("frontend", (80, 100), branches),
                        report("backend", (80, 100), (100, 100)),
                        use_default_policy=True,
                    )
                    self.assertIn(color, badge.read_text(encoding="utf-8"))

    def test_invalid_policy_fails_without_publishing_badges(self) -> None:
        for name, value in (
            ("malformed", "{"),
            ("out-of-range", policy(101)),
            ("not-integer", policy(80.5)),
        ):
            with self.subTest(case=name):
                with tempfile.TemporaryDirectory() as temporary:
                    lines, branches, summary = self.invoke(
                        Path(temporary),
                        report("frontend", (80, 100), (80, 100)),
                        report("backend", (80, 100), (80, 100)),
                        value,
                        expected_status=2,
                    )
                    for path in (lines, branches, summary):
                        self.assertFalse(path.exists(), path)

    def test_missing_input_overwrites_stale_badges_with_unavailable_state(self) -> None:
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            output = root / "badges"
            output.mkdir()
            for name in ("coverage-lines.svg", "coverage-branches.svg"):
                (output / name).write_text("99.99%", encoding="utf-8")

            lines, branches, summary_path = self.invoke(
                root, report("frontend", (99, 100), (99, 100)), None
            )
            for path in (lines, branches):
                svg = path.read_text(encoding="utf-8")
                self.assertIn("indisponível", svg)
                self.assertIn("#9ca3af", svg)
                self.assertNotIn("99.99%", svg)
            summary = json.loads(summary_path.read_text(encoding="utf-8"))
            self.assertEqual(summary["status"], "unavailable")

    def test_identity_mismatch_invalidates_badges_instead_of_reusing_values(self) -> None:
        with tempfile.TemporaryDirectory() as temporary:
            bad_backend = report("backend", (95, 100), (95, 100), sha="b" * 40)
            lines, branches, summary_path = self.invoke(
                Path(temporary),
                report("frontend", (95, 100), (95, 100)),
                bad_backend,
            )
            self.assertIn("indisponível", lines.read_text(encoding="utf-8"))
            self.assertIn("indisponível", branches.read_text(encoding="utf-8"))
            summary = json.loads(summary_path.read_text(encoding="utf-8"))
            self.assertIn("identity", summary["reason"])

    def test_invalid_branches_only_make_the_branch_badge_unavailable(self) -> None:
        with tempfile.TemporaryDirectory() as temporary:
            invalid = report("frontend", (80, 100), (0, 0))
            lines, branches, summary_path = self.invoke(
                Path(temporary),
                invalid,
                report("backend", (75, 100), (80, 100)),
            )
            self.assertIn("75.00%", lines.read_text(encoding="utf-8"))
            self.assertIn("indisponível", branches.read_text(encoding="utf-8"))
            summary = json.loads(summary_path.read_text(encoding="utf-8"))
            self.assertEqual(summary["metrics"]["lines"]["status"], "available")
            self.assertEqual(summary["metrics"]["branches"]["status"], "unavailable")


if __name__ == "__main__":
    unittest.main()
