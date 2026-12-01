import unittest
import sys
import json
import subprocess
import tempfile
from pathlib import Path
from zipfile import ZipFile

import yaml

sys.path.insert(0, str(Path(__file__).parents[1]))
import release_publication_sequence as sequence
from release_publication_sequence import plan_publication


SHA = "a" * 40
OTHER_SHA = "b" * 40
INDEX = "sha256:" + "1" * 64
PLATFORMS = {
    "linux/amd64": "sha256:" + "2" * 64,
    "linux/arm64": "sha256:" + "3" * 64,
}
WORKFLOW = Path(__file__).parents[3] / ".github" / "workflows" / "container-release.yml"


def intent(*, run_id="100", version="1.2.3", sha=SHA, release="true"):
    return {
        "repository": "ifpebj-ti/lab-solos",
        "run_id": run_id,
        "event": "workflow_dispatch",
        "sha": sha,
        "release": release,
        "version": version if release == "true" else "",
        "change_type": "dispatch" if release == "true" else "outros",
    }


def proof(identity):
    return {
        "repository": identity["repository"],
        "run_id": identity["run_id"],
        "event": identity["event"],
        "version": identity["version"],
        "sha": identity["sha"],
        "change_type": identity["change_type"],
        "release": identity["release"],
        "images": {
            component: {"index_digest": INDEX, "platforms": PLATFORMS}
            for component in ("frontend", "backend")
        },
    }


def channels(git="missing", release="missing", frontend="missing", backend="missing"):
    return {
        "git": {"status": git},
        "release": {"status": release},
        "frontend": {"status": frontend},
        "backend": {"status": backend},
    }


def latest(status="missing", *, matches_target=False):
    return {
        component: {
            "status": status,
            "index_digest": INDEX if matches_target else "sha256:" + "4" * 64,
        }
        for component in ("frontend", "backend")
    }



class ReleaseArtifactSelectionTests(unittest.TestCase):
    def select(self, artifacts, kind="intent", attempt=2):
        self.assertTrue(hasattr(sequence, "select_artifact_id"), "artifact recovery selection is not implemented")
        return sequence.select_artifact_id([{"artifacts": artifacts}], kind, attempt)

    def test_reused_producers_are_selected_from_prior_attempt(self):
        artifacts = [{"id": 11, "name": "release-intent-1", "expired": False},
                     {"id": 12, "name": "release-proof-1", "expired": False}]
        self.assertEqual(self.select(artifacts), 11)
        self.assertEqual(self.select(artifacts, "proof"), 12)

    def test_producer_from_current_attempt_takes_precedence(self):
        artifacts = [{"id": 11, "name": "release-intent-1", "expired": False},
                     {"id": 21, "name": "release-intent-2", "expired": False},
                     {"id": 31, "name": "release-intent-3", "expired": False}]
        self.assertEqual(self.select(artifacts), 21)

    def test_optional_proof_absent_is_not_an_error_but_expired_is(self):
        self.assertIsNone(sequence.select_artifact_id([{"artifacts": []}], "proof", 2, allow_missing=True))
        with self.assertRaises(sequence.PlanError):
            sequence.select_artifact_id([{"artifacts": [
                {"id": 1, "name": "release-proof-1", "expired": True}
            ]}], "proof", 2, allow_missing=True)

    def test_extract_refuses_nested_extra_or_wrong_entries(self):
        with tempfile.TemporaryDirectory() as directory:
            archive = Path(directory) / "artifact.zip"
            output = Path(directory) / "output.json"
            for entries in (["../release-intent.json"], ["release-proof.json"],
                            ["release-intent.json", "other.txt"]):
                with self.subTest(entries=entries):
                    with ZipFile(archive, "w") as zipped:
                        for name in entries:
                            zipped.writestr(name, "{}")
                    with self.assertRaises(sequence.PlanError):
                        sequence.extract_artifact(archive, "intent", output)
                    self.assertFalse(output.exists())
            with ZipFile(archive, "w") as zipped:
                zipped.writestr("release-intent.json", "[]")
            sequence.extract_artifact(archive, "intent", output)
            self.assertEqual(output.read_text(encoding="utf-8"), "[]")

    def test_cli_selects_run_artifact_and_refuses_missing(self):
        script = Path(__file__).resolve().parents[1] / "release_publication_sequence.py"
        with tempfile.TemporaryDirectory() as directory:
            listing = Path(directory) / "artifacts.json"
            listing.write_text(json.dumps([{"artifacts": [
                {"id": 42, "name": "release-intent-1", "expired": False}
            ]}]), encoding="utf-8")
            args = [sys.executable, str(script), "--artifact-list", str(listing),
                    "--run-attempt", "2", "--artifact-kind"]
            result = subprocess.run(args + ["intent"], capture_output=True, text=True)
            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertEqual(result.stdout.strip(), "42")
            missing = subprocess.run(args + ["proof"], capture_output=True, text=True)
            self.assertNotEqual(missing.returncode, 0)
            optional = subprocess.run(args + ["proof", "--allow-missing-artifact"], capture_output=True, text=True)
            self.assertEqual(optional.returncode, 0, optional.stderr)
            self.assertEqual(optional.stdout.strip(), "")

    def test_restored_intent_and_proof_must_match_producer_identity(self):
        identity = intent()
        expected = dict(identity)
        self.assertEqual(sequence.validate_run_state([identity], expected, proof(identity)), identity)
        mismatched = dict(expected, sha=OTHER_SHA)
        with self.assertRaises(sequence.PlanError):
            sequence.validate_run_state([identity], mismatched, proof(identity))
        corrupted = proof(identity)
        corrupted["run_id"] = "101"
        with self.assertRaises(sequence.PlanError):
            sequence.validate_run_state([identity], expected, corrupted)
        with self.assertRaises(sequence.PlanError):
            sequence.validate_run_state([identity, identity], expected, proof(identity))
        with self.assertRaises(sequence.PlanError):
            sequence.validate_run_state([identity], expected, None, require_proof=True)

    def test_full_rerun_restores_optional_proof_and_required_intent_fail_closed(self):
        prepare = yaml.safe_load(WORKFLOW.read_text(encoding="utf-8"))["jobs"]["prepare"]
        restore = next(step for step in prepare["steps"] if step.get("name") == "Restore the original release intent")
        script = restore["run"]
        self.assertIn("--artifact-list", script)
        self.assertIn("--allow-missing-artifact", script)
        self.assertNotIn("sed -n '1p'", script)

    def test_missing_expired_ambiguous_or_invalid_artifact_fails_closed(self):
        examples = [[],
                    [{"id": 1, "name": "release-proof-1", "expired": False}],
                    [{"id": 1, "name": "release-intent-1", "expired": False},
                     {"id": 2, "name": "release-intent-2", "expired": True}],
                    [{"id": 1, "name": "release-intent-1", "expired": False},
                     {"id": 2, "name": "release-intent-1", "expired": False}],
                    [{"id": "not-an-id", "name": "release-intent-1", "expired": False}]]
        for artifacts in examples:
            with self.subTest(artifacts=artifacts), self.assertRaises(sequence.PlanError):
                self.select(artifacts)

    def test_workflow_uses_selected_artifacts_before_release_writes(self):
        jobs = yaml.safe_load(WORKFLOW.read_text(encoding="utf-8"))["jobs"]
        for job_name in ("finalize-release", "promote-version"):
            with self.subTest(job=job_name):
                job = jobs[job_name]
                self.assertEqual(job["permissions"].get("actions"), "read")
                steps = job["steps"]
                selected = [step for step in steps if "--artifact-list" in step.get("run", "")]
                self.assertEqual(len(selected), 1)
                self.assertIn("actions/runs/${RUN_ID}/artifacts", selected[0]["run"])
                self.assertIn("validate_run_state(records, expected, proof, require_proof=", selected[0]["run"])
                if job_name == "finalize-release":
                    self.assertIn('python - proof', selected[0]["run"])
                self.assertNotIn("release-intent-${{ github.run_attempt }}", str(steps))
                self.assertNotIn("release-proof-${{ github.run_attempt }}",
                                 str(steps) if job_name == "finalize-release" else "")
                write_name = "Recover only proven missing version channels" if job_name == "finalize-release" else "Create missing version tags"
                self.assertLess(steps.index(selected[0]), next(i for i, step in enumerate(steps) if step.get("name") == write_name))


class ReleasePublicationSequenceTests(unittest.TestCase):
    def plan(self, identity, observations, manifest=None):
        return plan_publication(identity, observations, manifest)

    def test_initial_publication_allows_only_the_missing_channels_and_latest_tags(self):
        result = self.plan(
            intent(),
            {
                "channels": channels(),
                "latest_version": None,
                "latest": latest(),
            },
        )

        self.assertEqual("publish", result["mode"])
        self.assertEqual([], result["recover_channels"])
        self.assertEqual("promote", result["latest_action"])
        self.assertEqual(["frontend", "backend"], result["promote_latest"])

    def test_other_change_type_skips_without_channel_writes(self):
        result = self.plan(
            intent(release="false"),
            {"channels": channels(), "latest_version": None, "latest": latest()},
        )

        self.assertEqual("skip", result["mode"])
        self.assertEqual([], result["recover_channels"])
        self.assertEqual("none", result["latest_action"])

    def test_repeated_identical_publication_is_read_only(self):
        identity = intent()
        result = self.plan(
            identity,
            {
                "channels": channels("consistent", "consistent", "consistent", "consistent"),
                "latest_version": "1.2.3",
                "latest": latest("present", matches_target=True),
            },
            proof(identity),
        )

        self.assertEqual("verify", result["mode"])
        self.assertEqual([], result["recover_channels"])
        self.assertEqual("verify", result["latest_action"])
        self.assertEqual([], result["promote_latest"])

    def test_old_release_reexecution_preserves_a_newer_latest(self):
        identity = intent(version="1.2.3")
        result = self.plan(
            identity,
            {
                "channels": channels("consistent", "consistent", "consistent", "consistent"),
                "latest_version": "1.3.0",
                "latest": latest("present"),
            },
            proof(identity),
        )

        self.assertEqual("verify", result["mode"])
        self.assertEqual("preserve-newer", result["latest_action"])
        self.assertEqual([], result["promote_latest"])

    def test_partial_publication_recovers_only_missing_channels_from_matching_proof(self):
        identity = intent()
        result = self.plan(
            identity,
            {
                "channels": channels("consistent", "draft", "consistent", "missing"),
                "latest_version": "1.2.2",
                "latest": {
                    "frontend": {"status": "present", "index_digest": "sha256:" + "4" * 64},
                    "backend": {"status": "present", "index_digest": "sha256:" + "5" * 64},
                },
            },
            proof(identity),
        )

        self.assertEqual("resume", result["mode"])
        self.assertEqual(["backend"], result["recover_channels"])
        self.assertEqual("promote", result["latest_action"])
        self.assertEqual(["frontend", "backend"], result["promote_latest"])

    def test_conflicting_channel_stops_before_any_write(self):
        identity = intent()
        result = self.plan(
            identity,
            {
                "channels": channels("consistent", "consistent", "conflict", "missing"),
                "latest_version": "1.2.2",
                "latest": latest("present"),
            },
            proof(identity),
        )

        self.assertEqual("stop", result["mode"])
        self.assertEqual([], result["recover_channels"])
        self.assertEqual("none", result["latest_action"])

    def test_incomplete_query_and_ambiguous_write_stop_without_retry(self):
        identity = intent()
        result = self.plan(
            identity,
            {
                "channels": channels("consistent", "inconclusive", "consistent", "consistent"),
                "latest_version": "1.2.2",
                "latest": latest("present"),
            },
            proof(identity),
        )

        self.assertEqual("stop", result["mode"])
        self.assertEqual("none", result["latest_action"])
        self.assertIn("inconclusive", result["reason"])

    def test_wrong_proof_identity_stops_recovery(self):
        identity = intent()
        manifest = proof(identity)
        manifest["sha"] = OTHER_SHA
        result = self.plan(
            identity,
            {
                "channels": channels("consistent", "draft", "consistent", "missing"),
                "latest_version": "1.2.2",
                "latest": latest("present"),
            },
            manifest,
        )

        self.assertEqual("stop", result["mode"])
        self.assertEqual([], result["recover_channels"])

    def test_same_version_with_divergent_latest_is_a_collision(self):
        identity = intent()
        result = self.plan(
            identity,
            {
                "channels": channels("consistent", "consistent", "consistent", "consistent"),
                "latest_version": "1.2.3",
                "latest": latest("present"),
            },
            proof(identity),
        )

        self.assertEqual("stop", result["mode"])
        self.assertIn("latest", result["reason"])


class ReleasePublicationWorkflowTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.text = WORKFLOW.read_text(encoding="utf-8")
        cls.jobs = yaml.safe_load(cls.text)["jobs"]

    @staticmethod
    def step(job, fragment):
        matches = [
            step for step in job["steps"]
            if fragment in step.get("name", "")
            or fragment in step.get("run", "")
            or fragment in step.get("with", {}).get("name", "")
        ]
        if len(matches) != 1:
            raise AssertionError(f"expected one step matching {fragment!r}, got {len(matches)}")
        return matches[0]

    def test_release_intent_uses_the_original_run_and_attempt_and_is_retained(self):
        prepare = self.jobs["prepare"]
        resolve = self.step(prepare, "resolve_container_version.py")
        script = resolve["run"]
        for argument in ("--repository", "--run-id", "--run-attempt", "--sha", "--intent-file"):
            with self.subTest(argument=argument):
                self.assertIn(argument, script)
        self.assertIn("release-intent-", self.text)
        self.assertRegex(self.text, r"(?s)release-intent-.*?retention-days:\s*90")
        self.assertIn("Restore the original release intent", self.text)
        restore = self.step(prepare, "Restore the original release intent")["run"]
        self.assertIn("previous_attempt=$((RUN_ATTEMPT - 1))", restore)
        self.assertIn("for kind in intent proof", restore)
        self.assertIn("--allow-missing-artifact", restore)

    def test_verified_image_digests_are_persisted_as_a_release_proof(self):
        promote = self.jobs["promote-version"]
        verify = self.step(promote, "Verify both version manifests")
        upload = self.step(promote, "Persist the release proof")
        self.assertLess(promote["steps"].index(verify), promote["steps"].index(upload))
        self.assertIn("release-proof.json", upload.get("with", {}).get("path", ""))
        self.assertEqual(90, upload.get("with", {}).get("retention-days"))
        self.assertIn("release-proof", self.text.split("  finalize-release:", 1)[1])

    def test_publication_planner_runs_after_observations_and_before_any_write(self):
        finalize = self.jobs["finalize-release"]
        run = self.step(finalize, "Inspect channels and plan safe publication writes")
        script = run["run"]
        self.assertIn("--input", script)
        self.assertIn("--output", script)
        self.assertIn("--proof .tmp/release-proof.json", script)
        self.assertIn('plan["mode"] == "stop"', script)
        planner_index = finalize["steps"].index(run)
        recovery = self.step(finalize, "Recover only proven missing version channels")
        execution = self.step(finalize, "Plan and execute the verified sequence")
        self.assertLess(planner_index, finalize["steps"].index(recovery))
        self.assertLess(finalize["steps"].index(recovery), finalize["steps"].index(execution))
        self.assertIn("digests['linux/amd64']", recovery["run"])
        self.assertIn("gh release create", recovery["run"])
        self.assertIn("Git tag changed after planning", recovery["run"])
        self.assertIn("version tag changed after planning", recovery["run"])
        first_write = finalize["steps"].index(recovery)
        self.assertLess(planner_index, first_write)
        self.assertIn("frontend", script)
        self.assertIn("backend", script)
        self.assertIn("git", script)
        self.assertIn("release", script)

    def test_release_proof_asset_precedes_latest_and_stable_release_is_last_write(self):
        finalize = self.jobs["finalize-release"]
        recovery = self.step(finalize, "Recover only proven missing version channels")
        script = self.step(finalize, "Plan and execute the verified sequence")["run"]
        publish = self.step(finalize, "Verify release draft and version channels before stable publication")
        publish_script = publish["run"]
        self.assertIn("--draft", recovery["run"])
        self.assertIn("gh release upload", recovery["run"])
        self.assertIn('imagetools create --tag "$FRONTEND_LATEST"', script)
        self.assertNotIn("PATCH", script)
        check = publish_script.index("check_release_channels.py")
        publish_write = publish_script.index("--method PATCH")
        self.assertLess(check, publish_write)
        self.assertIn('"git", "frontend", "backend"', publish_script)
        verify = self.step(finalize, "Verify all four release channels after publication")
        self.assertLess(finalize["steps"].index(recovery), finalize["steps"].index(verify))
        self.assertLess(finalize["steps"].index(self.step(finalize, "Plan and execute the verified sequence")),
                        finalize["steps"].index(publish))
        self.assertLess(finalize["steps"].index(publish), finalize["steps"].index(verify))
        self.assertIn("release-proof.json", recovery["run"])

    def test_draft_release_publication_resolves_id_from_release_view(self):
        finalize = self.jobs["finalize-release"]
        script = self.step(
            finalize, "Verify release draft and version channels before stable publication"
        )["run"]
        self.assertIn(
            "gh release view \"$VERSION\" --json databaseId --jq '.databaseId'",
            script,
        )
        patch_reference = (
            "gh api --method PATCH \"repos/" + chr(36)
            + "{REPOSITORY}/releases/" + chr(36) + "{RELEASE_ID}\""
        )
        self.assertIn(patch_reference, script)
        self.assertNotIn("releases/tags/" + chr(36) + "{VERSION}", script)

    def test_preserve_newer_plan_cannot_execute_a_latest_write(self):
        finalize = self.jobs["finalize-release"]
        script = self.step(finalize, "Plan and execute the verified sequence")["run"]
        self.assertEqual('${{ steps.plan.outputs.latest_action }}',
                         self.step(finalize, "Plan and execute the verified sequence")["env"]["LATEST_ACTION"])
        self.assertIn('if [[ "$LATEST_ACTION" == "preserve-newer" ]]; then', script)
        self.assertIn('"$FRONTEND_STATE" == needs-promotion && "$PROMOTE_FRONTEND" == true', script)
        self.assertIn('"$BACKEND_STATE" == needs-promotion && "$PROMOTE_BACKEND" == true', script)
        self.assertIn("STABLE_LATEST_VERSION", script)
        self.assertIn("A newer stable release appeared after planning", script)
        self.assertIn("PROMOTE_FRONTEND=false", script)
        self.assertIn("PROMOTE_BACKEND=false", script)


if __name__ == "__main__":
    unittest.main()
