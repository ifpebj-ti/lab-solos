import os
import shlex
import shutil
import subprocess
import tempfile
import unittest
from pathlib import Path

import yaml


ROOT = Path(__file__).resolve().parents[3]
COMPOSE = ROOT / "docker-compose-prod.yml"
DEPLOY = ROOT / "infra" / "oci" / "scripts" / "deploy-release.sh"
UPDATER = ROOT / "infra" / "oci" / "scripts" / "update-from-github.sh"
SERVICE = ROOT / "infra" / "oci" / "systemd" / "labon-update.service"
TIMER = ROOT / "infra" / "oci" / "systemd" / "labon-update.timer"


class AutomaticDeploymentTests(unittest.TestCase):
    def _bash_executable(self):
        candidates = []
        if os.name == "nt":
            candidates.extend(
                [
                    Path(r"C:\Program Files\Git\bin\bash.exe"),
                    Path(r"C:\Program Files\Git\usr\bin\bash.exe"),
                ]
            )
        else:
            bash = shutil.which("bash")
            if bash:
                candidates.append(Path(bash))
        for candidate in candidates:
            if candidate.is_file():
                return str(candidate)
        self.fail("Bash is required to exercise the deploy Compose helper")

    def _bash_path(self, path):
        if os.name != "nt":
            return str(path)
        cygpath = Path(r"C:\Program Files\Git\usr\bin\cygpath.exe")
        self.assertTrue(cygpath.is_file(), "Git Bash cygpath is required on Windows")
        result = subprocess.run(
            [str(cygpath), "-u", str(path)],
            check=True,
            capture_output=True,
            text=True,
        )
        return result.stdout.strip()

    def _run_compose_helper(
        self, compose_file, env_file, overlay_compose, overlay_env
    ):
        text = DEPLOY.read_text(encoding="utf-8")
        marker = "# Configure Compose from the base and optional observability overlay."
        self.assertIn(marker, text)
        start = text.index(marker)
        end = text.index("\n\nwait_until_healthy", start)
        helper = text[start:end]
        source = f"""set -Eeuo pipefail
compose_file={shlex.quote(self._bash_path(compose_file))}
env_file={shlex.quote(self._bash_path(env_file))}
observability_compose_file={shlex.quote(self._bash_path(overlay_compose))}
observability_env_file={shlex.quote(self._bash_path(overlay_env))}
fail() {{ printf 'fail: %s\\n' "$*" >&2; exit 1; }}
docker() {{ printf '%s\\0' "$@" '__CALL_END__'; }}
{helper}
compose config --quiet
compose pull frontend backend
compose up -d db frontend backend proxy
compose pull frontend backend
compose up -d db frontend backend proxy
"""
        return subprocess.run(
            [self._bash_executable(), "-c", source],
            capture_output=True,
            check=False,
            text=False,
        )

    @staticmethod
    def _decode_docker_calls(output):
        calls = []
        current = []
        for value in output.decode().split("\0"):
            if value == "__CALL_END__":
                calls.append(current)
                current = []
            elif value:
                current.append(value)
        return calls

    def test_compose_uses_versioned_ghcr_images_without_local_builds(self):
        text = COMPOSE.read_text(encoding="utf-8")
        self.assertIn("ghcr.io/ifpebj-ti/lab-solos-frontend", text)
        self.assertIn("ghcr.io/ifpebj-ti/lab-solos-backend", text)
        self.assertEqual(text.count("LABON_IMAGE_VERSION:?"), 2)
        self.assertNotIn("build:", text)
        self.assertIn("pg_data:/var/lib/postgresql/data", text)

    def test_deploy_validates_both_images_before_changing_containers(self):
        text = DEPLOY.read_text(encoding="utf-8")
        first_up = text.index("compose up -d")
        self.assertLess(text.index('docker manifest inspect "${frontend_image}:${target_version}"'), first_up)
        self.assertLess(text.index('docker manifest inspect "${backend_image}:${target_version}"'), first_up)
        self.assertIn("flock -n 9", text)

    def test_deploy_has_health_gate_and_rollback(self):
        text = DEPLOY.read_text(encoding="utf-8")
        self.assertIn("wait_until_healthy", text)
        self.assertIn("/api/System/health", text)
        self.assertIn("trap rollback ERR", text)
        self.assertIn('export LABON_IMAGE_VERSION="$previous_version"', text)
        health_gate = text.rindex("wait_until_healthy")
        state_write = text.rindex("printf '%s\\n' \"$target_version\" > \"$state_file\"")
        self.assertLess(health_gate, state_write)

    def test_deploy_and_rollback_preserve_overlay_services(self):
        commands = [
            line.strip()
            for line in DEPLOY.read_text(encoding="utf-8").splitlines()
            if line.strip().startswith("compose up -d ")
        ]
        self.assertEqual(len(commands), 2)
        for command in commands:
            with self.subTest(command=command):
                self.assertNotIn("--remove-orphans", command)
                self.assertTrue(command.endswith("db frontend backend proxy"))

    def test_deploy_never_names_management_or_loki_services(self):
        text = DEPLOY.read_text(encoding="utf-8").lower()
        for name in ("loki", "portainer"):
            with self.subTest(service=name):
                self.assertNotIn(name, text)

    def test_observability_overlay_is_optional_and_fails_closed(self):
        text = DEPLOY.read_text(encoding="utf-8")
        self.assertIn(
            'observability_env_file="${LABON_OBSERVABILITY_ENV_FILE:-'
            '${deploy_dir}/infra/observability/.env}"',
            text,
        )
        self.assertIn(
            'observability_compose_file="${LABON_OBSERVABILITY_COMPOSE_FILE:-'
            '${deploy_dir}/infra/observability/compose.yml}"',
            text,
        )
        self.assertIn('if [[ -f "$observability_env_file" ]]; then', text)
        self.assertIn(
            '[[ -f "$observability_compose_file" ]] \\',
            text,
        )
        self.assertIn(
            '|| fail "Compose de observabilidade não encontrado:',
            text,
        )
        self.assertIn(
            'compose_env_args+=(--env-file "$observability_env_file")',
            text,
        )
        self.assertIn(
            'compose_file_args+=(-f "$observability_compose_file")',
            text,
        )

    def test_compose_helper_merges_base_and_observability_files_in_order(self):
        text = DEPLOY.read_text(encoding="utf-8")
        base_env = 'compose_env_args=(--env-file "$env_file")'
        base_compose = 'compose_file_args=(-f "$compose_file")'
        overlay_env = 'compose_env_args+=(--env-file "$observability_env_file")'
        overlay_compose = 'compose_file_args+=(-f "$observability_compose_file")'
        self.assertIn(base_env, text)
        self.assertIn(base_compose, text)
        self.assertIn(overlay_env, text)
        self.assertIn(overlay_compose, text)
        self.assertLess(text.index(base_env), text.index(overlay_env))
        self.assertLess(text.index(base_compose), text.index(overlay_compose))
        self.assertIn(
            'docker compose "${compose_env_args[@]}" "${compose_file_args[@]}" "$@"',
            text,
        )

    def test_deploy_and_rollback_use_the_shared_overlay_compose_helper(self):
        commands = [
            line.strip()
            for line in DEPLOY.read_text(encoding="utf-8").splitlines()
            if line.strip().startswith(("compose pull ", "compose up "))
        ]
        self.assertEqual(commands.count("compose pull frontend backend"), 2)
        self.assertEqual(commands.count("compose up -d db frontend backend proxy"), 2)
        compose_invocations = [
            line.strip()
            for line in DEPLOY.read_text(encoding="utf-8").splitlines()
            if line.strip().startswith("docker compose ")
        ]
        self.assertEqual(len(compose_invocations), 2)

    def test_compose_helper_exercises_optional_and_overlay_paths(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            compose_file = root / "docker-compose-prod.yml"
            env_file = root / ".env"
            overlay_compose = root / "infra" / "observability" / "compose.yml"
            overlay_env = root / "infra" / "observability" / ".env"
            for path in (compose_file, env_file):
                path.parent.mkdir(parents=True, exist_ok=True)
                path.touch()

            base_env_args = [
                "compose",
                "--env-file",
                self._bash_path(env_file),
            ]
            base_file_args = [
                "-f",
                self._bash_path(compose_file),
            ]
            operations = [
                ["config", "--quiet"],
                ["pull", "frontend", "backend"],
                ["up", "-d", "db", "frontend", "backend", "proxy"],
                ["pull", "frontend", "backend"],
                ["up", "-d", "db", "frontend", "backend", "proxy"],
            ]

            with self.subTest(overlay="absent"):
                result = self._run_compose_helper(
                    compose_file, env_file, overlay_compose, overlay_env
                )
                self.assertEqual(result.returncode, 0, result.stderr.decode())
                self.assertEqual(
                    self._decode_docker_calls(result.stdout),
                    [
                        base_env_args + base_file_args + operation
                        for operation in operations
                    ],
                )

            overlay_compose.parent.mkdir(parents=True, exist_ok=True)
            overlay_compose.touch()
            overlay_env.touch()
            overlay_env_args = [
                "--env-file",
                self._bash_path(overlay_env),
            ]
            overlay_file_args = [
                "-f",
                self._bash_path(overlay_compose),
            ]
            with self.subTest(overlay="present"):
                result = self._run_compose_helper(
                    compose_file, env_file, overlay_compose, overlay_env
                )
                self.assertEqual(result.returncode, 0, result.stderr.decode())
                self.assertEqual(
                    self._decode_docker_calls(result.stdout),
                    [
                        base_env_args
                        + overlay_env_args
                        + base_file_args
                        + overlay_file_args
                        + operation
                        for operation in operations
                    ],
                )

            overlay_compose.unlink()
            with self.subTest(overlay="env_without_compose"):
                result = self._run_compose_helper(
                    compose_file, env_file, overlay_compose, overlay_env
                )
                self.assertNotEqual(result.returncode, 0)
                self.assertEqual(result.stdout, b"")

    def test_updater_only_consumes_latest_stable_release(self):
        text = UPDATER.read_text(encoding="utf-8")
        self.assertIn("/releases/latest", text)
        self.assertIn(".tag_name", text)
        self.assertIn('exec "$deploy_script" "$latest_version"', text)
        self.assertNotIn(":latest", text)

    def test_systemd_runs_as_unprivileged_user_on_a_timer(self):
        service = SERVICE.read_text(encoding="utf-8")
        timer = TIMER.read_text(encoding="utf-8")
        self.assertIn("User=ubuntu", service)
        self.assertIn("SupplementaryGroups=docker", service)
        self.assertIn("NoNewPrivileges=true", service)
        self.assertIn("OnUnitActiveSec=5min", timer)
        self.assertIn("Persistent=true", timer)

    def test_docker_config_is_accessible_with_home_protection(self):
        settings = {}
        environment = {}
        for line in SERVICE.read_text(encoding="utf-8").splitlines():
            if "=" not in line or line.startswith("#"):
                continue
            key, value = line.split("=", 1)
            settings[key] = value
            if key == "Environment":
                environment.update(item.split("=", 1) for item in shlex.split(value))
        self.assertEqual(settings["ProtectHome"], "true")
        self.assertEqual(settings["StateDirectoryMode"], "0700")
        self.assertEqual(environment["DOCKER_CONFIG"], "/var/lib/" + settings["StateDirectory"])

    def test_every_production_service_has_bounded_logs(self):
        services = yaml.safe_load(COMPOSE.read_text(encoding="utf-8"))["services"]
        self.assertEqual(set(services), {"proxy", "frontend", "backend", "db"})
        for name, service in services.items():
            with self.subTest(service=name):
                logging = service["logging"]
                self.assertEqual(logging["driver"], "json-file")
                self.assertEqual(logging["options"], {"max-size": "10m", "max-file": "3"})


if __name__ == "__main__":
    unittest.main()
