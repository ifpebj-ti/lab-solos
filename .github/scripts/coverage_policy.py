"""Read the versioned branch coverage policy shared by the coverage gates.

The policy lives in .github/quality/coverage-policy.json and has exactly:
schemaVersion (integer 1), branchesMinimumPercent and
criticalBranchesMinimumPercent (integers from 70 to 100). Any other shape
raises CoveragePolicyError, which callers report with exit code 2.
"""

from __future__ import annotations

import json
from dataclasses import dataclass
from pathlib import Path
from typing import NoReturn


DEFAULT_POLICY_PATH = Path(__file__).resolve().parents[1] / "quality" / "coverage-policy.json"
SCHEMA_VERSION = 1
LOWEST_ALLOWED_PERCENT = 70
HIGHEST_ALLOWED_PERCENT = 100
PERCENT_FIELDS = ("branchesMinimumPercent", "criticalBranchesMinimumPercent")
FIELDS = frozenset(("schemaVersion", *PERCENT_FIELDS))


class CoveragePolicyError(ValueError):
    """The coverage policy file is missing, unreadable or invalid."""


@dataclass(frozen=True)
class CoveragePolicy:
    branches_minimum_percent: int
    critical_branches_minimum_percent: int


def _unique_fields(pairs: list[tuple[str, object]]) -> dict[str, object]:
    fields: dict[str, object] = {}
    for key, value in pairs:
        if key in fields:
            raise CoveragePolicyError(f"duplicate JSON field {ascii(key)}")
        fields[key] = value
    return fields


def _reject_nonfinite(constant: str) -> NoReturn:
    raise CoveragePolicyError(f"invalid JSON number {constant}")


def _read_policy(path: Path) -> dict[str, object]:
    try:
        content = path.read_text(encoding="utf-8")
    except FileNotFoundError as error:
        raise CoveragePolicyError(f"policy file is missing: {path}") from error
    except (OSError, UnicodeError) as error:
        raise CoveragePolicyError(f"cannot read policy: {path}") from error
    if not content.strip():
        raise CoveragePolicyError(f"policy is empty: {path}")
    try:
        policy = json.loads(
            content,
            object_pairs_hook=_unique_fields,
            parse_constant=_reject_nonfinite,
        )
    except CoveragePolicyError:
        raise
    except (ValueError, RecursionError) as error:
        raise CoveragePolicyError(f"invalid JSON in {path}: {error}") from error
    if not isinstance(policy, dict):
        raise CoveragePolicyError(f"expected a JSON object: {path}")
    return policy


def _percent(policy: dict[str, object], field: str) -> int:
    value = policy[field]
    if type(value) is not int or not LOWEST_ALLOWED_PERCENT <= value <= HIGHEST_ALLOWED_PERCENT:
        raise CoveragePolicyError(
            f"{field} must be an integer from {LOWEST_ALLOWED_PERCENT} to "
            f"{HIGHEST_ALLOWED_PERCENT}, found {value!r}"
        )
    return value


def load_coverage_policy(path: Path = DEFAULT_POLICY_PATH) -> CoveragePolicy:
    policy = _read_policy(path)
    missing = sorted(FIELDS - policy.keys())
    if missing:
        raise CoveragePolicyError(f"missing field {', '.join(missing)}")
    unexpected = sorted(policy.keys() - FIELDS)
    if unexpected:
        raise CoveragePolicyError(f"unexpected field {', '.join(unexpected)}")
    schema_version = policy["schemaVersion"]
    if type(schema_version) is not int or schema_version != SCHEMA_VERSION:
        raise CoveragePolicyError(
            f"schemaVersion must be integer {SCHEMA_VERSION}, found {schema_version!r}"
        )
    return CoveragePolicy(
        branches_minimum_percent=_percent(policy, "branchesMinimumPercent"),
        critical_branches_minimum_percent=_percent(policy, "criticalBranchesMinimumPercent"),
    )


def meets_minimum(covered: int, total: int, minimum_percent: int) -> bool:
    """Compare the exact ratio, without rounding, against the minimum percent."""
    return covered * 100 >= total * minimum_percent
