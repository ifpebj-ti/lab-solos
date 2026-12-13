"""Generate the code quality and vulnerability badges for the coverage branch.

quality.svg shows the rating a maintainer registered from the GitHub Code
Quality panel in .github/quality/code-quality-rating.json. While that file does
not exist the badge reads "indisponível". An invalid file also produces the
"indisponível" badge, but the script exits with code 2 so the error is visible.

vulnerabilities.svg shows the number of open Dependabot and code scanning alerts,
queried with `gh api` and the token in GH_TOKEN. A failed query produces the
"indisponível" badge without failing the publication. Only counts are printed;
the token and the API error bodies never are.
"""

from __future__ import annotations

import argparse
import datetime as date
import json
import os
import re
import subprocess
import sys
from pathlib import Path, PurePosixPath
from typing import Callable, NoReturn

from publish_coverage_badges import COLORS, _svg_badge, _write_atomically


DEFAULT_RATING_PATH = Path(".github/quality/code-quality-rating.json")
EVIDENCE_DIRECTORY = PurePosixPath("docs/entregas/unidade-2/code-quality")
EVIDENCE_SUFFIXES = frozenset({".png", ".jpg", ".jpeg", ".webp"})
RATING_FIELDS = frozenset(
    {"schemaVersion", "rating", "capturedAt", "commit", "source", "categories", "evidence"}
)
# Only the labels at or above the "Good" target need an order: every other label
# (Fair, Poor or a future one) ranks below the target and turns the badge red.
RATING_RANKS = {"excellent": 2, "good": 1}
TARGET_RANK = RATING_RANKS["good"]
COMMIT_PATTERN = re.compile(r"^[0-9a-f]{40}$")
DATE_PATTERN = re.compile(r"^\d{4}-\d{2}-\d{2}$")
REPOSITORY_PATTERN = re.compile(r"^[A-Za-z0-9_.-]+/[A-Za-z0-9_.-]+$")
SOURCE_PREFIX = "https://github.com/"
MAX_LABEL_LENGTH = 40
UNAVAILABLE = "indisponível"
ALERT_ENDPOINTS = {
    "dependabot": "dependabot/alerts",
    "codeScanning": "code-scanning/alerts",
}
GH_TIMEOUT_SECONDS = 60
TOKEN_VARIABLES = ("GH_TOKEN", "GITHUB_TOKEN")

Runner = Callable[..., subprocess.CompletedProcess[str]]


class RatingError(ValueError):
    """The registered Code Quality rating does not follow the contract."""


class AlertQueryError(RuntimeError):
    """The open alert counts could not be obtained."""


def _unique_fields(pairs: list[tuple[str, object]]) -> dict[str, object]:
    fields: dict[str, object] = {}
    for key, value in pairs:
        if key in fields:
            raise RatingError(f"duplicate JSON field {ascii(key)}")
        fields[key] = value
    return fields


def _reject_nonfinite(constant: str) -> NoReturn:
    raise RatingError(f"invalid JSON number {constant}")


def _label(value: object, name: str) -> str:
    if not isinstance(value, str) or not value.strip():
        raise RatingError(f"{name} must be a non-empty string")
    if len(value) > MAX_LABEL_LENGTH or value != value.strip():
        raise RatingError(f"{name} must be a trimmed label up to {MAX_LABEL_LENGTH} characters")
    return value


def _captured_at(value: object) -> str:
    if not isinstance(value, str) or DATE_PATTERN.fullmatch(value) is None:
        raise RatingError("capturedAt must be a YYYY-MM-DD date")
    try:
        captured = date.date.fromisoformat(value)
    except ValueError as error:
        raise RatingError("capturedAt is not a valid date") from error
    if captured > date.date.today():
        raise RatingError("capturedAt cannot be in the future")
    return value


def _evidence(value: object) -> str:
    if not isinstance(value, str) or "\\" in value:
        raise RatingError("evidence must be a repository-relative POSIX path")
    path = PurePosixPath(value)
    if (
        path.is_absolute()
        or ".." in path.parts
        or path.parent != EVIDENCE_DIRECTORY
        or path.suffix.lower() not in EVIDENCE_SUFFIXES
    ):
        raise RatingError(f"evidence must be an image directly under {EVIDENCE_DIRECTORY}/")
    return value


def validate_rating(value: object) -> dict[str, object]:
    """Return the rating when it follows the contract, otherwise raise RatingError."""
    if not isinstance(value, dict):
        raise RatingError("rating must be a JSON object")
    unknown = sorted(set(value) - RATING_FIELDS)
    if unknown:
        raise RatingError(f"unknown fields: {', '.join(unknown)}")
    missing = sorted(RATING_FIELDS - set(value))
    if missing:
        raise RatingError(f"missing fields: {', '.join(missing)}")
    if type(value["schemaVersion"]) is not int or value["schemaVersion"] != 1:
        raise RatingError("schemaVersion must be integer 1")
    _label(value["rating"], "rating")
    _captured_at(value["capturedAt"])
    if not isinstance(value["commit"], str) or COMMIT_PATTERN.fullmatch(value["commit"]) is None:
        raise RatingError("commit must be a full lowercase 40-character SHA")
    source = value["source"]
    if not isinstance(source, str) or not source.startswith(SOURCE_PREFIX) or any(
        character.isspace() for character in source
    ):
        raise RatingError(f"source must be a {SOURCE_PREFIX} URL")
    categories = value["categories"]
    if not isinstance(categories, dict) or not categories:
        raise RatingError("categories must be a non-empty object")
    for category, category_rating in categories.items():
        _label(category, "category name")
        _label(category_rating, f"rating of category {category}")
    if _rank(value["rating"]) > min(_rank(label) for label in categories.values()):
        raise RatingError("rating cannot be better than the worst category")
    _evidence(value["evidence"])
    return value


def load_rating(path: Path) -> dict[str, object] | None:
    """Read the registered rating; None when it was not captured yet."""
    try:
        content = path.read_text(encoding="utf-8")
    except FileNotFoundError:
        return None
    except (OSError, UnicodeError) as error:
        raise RatingError("rating file cannot be read") from error
    try:
        parsed = json.loads(
            content, object_pairs_hook=_unique_fields, parse_constant=_reject_nonfinite
        )
    except RatingError:
        raise
    except (ValueError, RecursionError) as error:
        raise RatingError(f"rating file is not valid JSON: {error}") from error
    return validate_rating(parsed)


def _rank(label: object) -> int:
    return RATING_RANKS.get(str(label).casefold(), 0)


def quality_message(rating: dict[str, object] | None) -> tuple[str, str]:
    """Show the overall rating, colored by the worst of it and of every category."""
    if rating is None:
        return UNAVAILABLE, COLORS["unavailable"]
    categories = rating.get("categories")
    labels = [rating["rating"], *(categories.values() if isinstance(categories, dict) else ())]
    color = (
        COLORS["available-branches"]
        if min(_rank(label) for label in labels) >= TARGET_RANK
        else COLORS["below-threshold"]
    )
    return str(rating["rating"]), color


def _count_open_alerts(repository: str, endpoint: str, runner: Runner) -> int:
    command = [
        "gh",
        "api",
        "--paginate",
        "-H",
        "Accept: application/vnd.github+json",
        "-H",
        "X-GitHub-Api-Version: 2022-11-28",
        "--jq",
        "length",
        f"repos/{repository}/{endpoint}?state=open&per_page=100",
    ]
    try:
        completed = runner(
            command, capture_output=True, text=True, timeout=GH_TIMEOUT_SECONDS, check=False
        )
    except FileNotFoundError as error:
        raise AlertQueryError(f"{endpoint}: gh is not installed") from error
    except subprocess.TimeoutExpired as error:
        raise AlertQueryError(f"{endpoint}: query timed out") from error
    except OSError as error:
        raise AlertQueryError(f"{endpoint}: query could not start") from error
    if completed.returncode != 0:
        # stderr may echo request details; only the exit code is reported.
        raise AlertQueryError(f"{endpoint}: query failed with exit code {completed.returncode}")
    pages = completed.stdout.split()
    if not pages or not all(page.isdecimal() for page in pages):
        raise AlertQueryError(f"{endpoint}: unexpected response")
    return sum(int(page) for page in pages)


def fetch_open_alert_counts(repository: str, runner: Runner = subprocess.run) -> dict[str, int]:
    return {
        name: _count_open_alerts(repository, endpoint, runner)
        for name, endpoint in ALERT_ENDPOINTS.items()
    }


def vulnerability_message(counts: dict[str, int] | None) -> tuple[str, str]:
    if counts is None:
        return UNAVAILABLE, COLORS["unavailable"]
    total = sum(counts.values())
    if total == 0:
        return "0 abertas", COLORS["available-branches"]
    return f"{total} {'aberta' if total == 1 else 'abertas'}", COLORS["below-threshold"]


def _redact(text: str) -> str:
    for variable in TOKEN_VARIABLES:
        token = os.environ.get(variable)
        if token:
            text = text.replace(token, "***")
    return text


def _summary(
    rating: dict[str, object] | None,
    counts: dict[str, int] | None,
    reasons: list[str],
) -> dict[str, object]:
    quality: dict[str, object] = {"status": "unavailable"}
    if rating is not None:
        quality = {
            "status": "available",
            **{key: rating[key] for key in ("rating", "capturedAt", "commit", "source")},
        }
    vulnerabilities: dict[str, object] = {"status": "unavailable"}
    if counts is not None:
        vulnerabilities = {"status": "available", **counts, "total": sum(counts.values())}
    return {
        "schemaVersion": 1,
        "quality": quality,
        "vulnerabilities": vulnerabilities,
        "reason": _redact("; ".join(reasons)) or None,
    }


def main(argv: list[str] | None = None, runner: Runner = subprocess.run) -> int:
    parser = argparse.ArgumentParser(description=__doc__)
    parser.add_argument(
        "--rating",
        type=Path,
        default=DEFAULT_RATING_PATH,
        help="Code Quality rating JSON (default: .github/quality/code-quality-rating.json)",
    )
    parser.add_argument("--repository", required=True, help="owner/name of the repository")
    parser.add_argument("--output-directory", type=Path, required=True, help="badge directory")
    args = parser.parse_args(argv)
    if REPOSITORY_PATTERN.fullmatch(args.repository) is None or ".." in args.repository:
        parser.error("--repository must be owner/name")

    exit_code = 0
    reasons: list[str] = []
    try:
        rating = load_rating(args.rating)
        if rating is None:
            reasons.append("quality: rating not registered yet")
    except RatingError as error:
        rating = None
        exit_code = 2
        reasons.append(f"quality: {error}")
        print(_redact(f"code-quality-rating invalid: {error}"), file=sys.stderr)

    try:
        counts: dict[str, int] | None = fetch_open_alert_counts(args.repository, runner)
    except AlertQueryError as error:
        counts = None
        reasons.append(f"vulnerabilities: {error}")

    quality_text, quality_color = quality_message(rating)
    vulnerability_text, vulnerability_color = vulnerability_message(counts)
    summary = _summary(rating, counts, reasons)

    try:
        args.output_directory.mkdir(parents=True, exist_ok=True)
        _write_atomically(
            args.output_directory / "quality.svg",
            _svg_badge("code-quality", quality_text, quality_color),
        )
        _write_atomically(
            args.output_directory / "vulnerabilities.svg",
            _svg_badge("vulnerabilities", vulnerability_text, vulnerability_color),
        )
        _write_atomically(
            args.output_directory / "quality-summary.json",
            json.dumps(summary, ensure_ascii=False, indent=2) + "\n",
        )
    except OSError as error:
        print(_redact(f"quality badge generation failed: {error}"), file=sys.stderr)
        return 2

    counts_text = (
        f"dependabot={counts['dependabot']} code-scanning={counts['codeScanning']}"
        if counts is not None
        else "dependabot=? code-scanning=?"
    )
    print(
        _redact(
            f"quality badges: code-quality={quality_text}, "
            f"vulnerabilities={vulnerability_text} ({counts_text})"
        )
    )
    return exit_code


if __name__ == "__main__":
    raise SystemExit(main())
