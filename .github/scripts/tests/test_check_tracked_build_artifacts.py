from __future__ import annotations

import os
from pathlib import Path
import subprocess
import sys
import tempfile
import unittest


SCRIPT = Path(__file__).parents[1] / "check_tracked_build_artifacts.py"
REPOSITORY_ROOT = Path(__file__).resolve().parents[3]


def git(repository: Path, *arguments: str) -> None:
    subprocess.run(
        ["git", "-c", "init.defaultBranch=main", "-C", str(repository), *arguments],
        check=True,
        capture_output=True,
        env={**os.environ, "GIT_CONFIG_GLOBAL": os.devnull, "GIT_CONFIG_NOSYSTEM": "1"},
    )


class TrackedBuildArtifactsTests(unittest.TestCase):
    def setUp(self) -> None:
        self.temporary = tempfile.TemporaryDirectory()
        self.addCleanup(self.temporary.cleanup)
        self.repository = Path(self.temporary.name)
        git(self.repository, "init", "--quiet")

    def track(self, *paths: str) -> None:
        for relative in paths:
            target = self.repository / relative
            target.parent.mkdir(parents=True, exist_ok=True)
            target.write_text("conteúdo\n", encoding="utf-8")
        git(self.repository, "add", "--force", "--", *paths)

    def run_script(self, repository: Path | None = None) -> subprocess.CompletedProcess[str]:
        return subprocess.run(
            [
                sys.executable,
                "-B",
                str(SCRIPT),
                "--repository",
                str(repository or self.repository),
            ],
            capture_output=True,
            text=True,
            encoding="utf-8",
            env={**os.environ, "PYTHONIOENCODING": "utf-8"},
            check=False,
        )

    def test_fails_listing_a_tracked_file_under_backend_tests_bin(self) -> None:
        self.track("backend/Tests/bin/a.dll", "backend/Tests/Tests.csproj")

        result = self.run_script()

        self.assertEqual(result.returncode, 1, result.stderr)
        self.assertIn("backend/Tests/bin/a.dll", result.stderr)
        self.assertNotIn("backend/Tests/Tests.csproj", result.stderr)

    def test_lists_every_tracked_bin_and_obj_path_in_any_project(self) -> None:
        artifacts = (
            "backend/Tests/obj/project.assets.json",
            "backend/LabSolos-Server-DotNet8/bin/Release/net8.0/app.dll",
            "outro/projeto/obj/Debug/arquivo com espaço.cache",
        )
        self.track(*artifacts, "README.md")

        result = self.run_script()

        self.assertEqual(result.returncode, 1, result.stderr)
        for artifact in artifacts:
            with self.subTest(artifact=artifact):
                self.assertIn(artifact, result.stderr)
        self.assertIn("3", result.stderr)
        self.assertIn("git rm -r --cached", result.stderr)

    def test_passes_when_no_build_artifact_is_tracked(self) -> None:
        self.track(
            "backend/Tests/Tests.csproj",
            "backend/binary/Program.cs",
            "backend/objects/Model.cs",
            "docs/bin.md",
            "frontend/src/obj.ts",
            "cabinet/robj/nota.txt",
        )

        result = self.run_script()

        self.assertEqual(result.returncode, 0, result.stderr)
        self.assertEqual(result.stderr, "")

    def test_passes_for_an_empty_index(self) -> None:
        result = self.run_script()

        self.assertEqual(result.returncode, 0, result.stderr)

    def test_returns_two_when_the_directory_is_not_a_git_repository(self) -> None:
        with tempfile.TemporaryDirectory() as outside:
            missing = Path(outside) / "inexistente"

            result = self.run_script(missing)

        self.assertEqual(result.returncode, 2)
        self.assertIn("git ls-files", result.stderr)


class RepositoryBuildArtifactsPolicyTests(unittest.TestCase):
    def test_root_gitignore_ignores_backend_bin_and_obj(self) -> None:
        lines = (REPOSITORY_ROOT / ".gitignore").read_text(encoding="utf-8").splitlines()

        self.assertIn("backend/**/bin/", lines)
        self.assertIn("backend/**/obj/", lines)


if __name__ == "__main__":
    unittest.main()
