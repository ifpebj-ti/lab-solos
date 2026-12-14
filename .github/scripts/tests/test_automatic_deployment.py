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
        return None  # inalcançável: self.fail lança AssertionError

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


    # --- Sincronização de infra/observability e infra/management ---------

    SYNC_BEGIN = "# --- infra sync begin ---"
    SYNC_END = "# --- infra sync end ---"

    @staticmethod
    def _build_release_archive(path, members, top="lab-solos-2.13.0"):
        import io
        import tarfile

        with tarfile.open(path, "w:gz") as archive:
            for name, content in members.items():
                data = content.encode("utf-8")
                info = tarfile.TarInfo(f"{top}/{name}")
                info.size = len(data)
                info.mode = 0o644
                archive.addfile(info, io.BytesIO(data))

    def _run_sync(self, deploy_dir, archive=None, action="sync_infra", env=None):
        text = DEPLOY.read_text(encoding="utf-8")
        self.assertIn(self.SYNC_BEGIN, text)
        self.assertIn(self.SYNC_END, text)
        helper = text[text.index(self.SYNC_BEGIN):text.index(self.SYNC_END)]
        source = f"""set -Eeuo pipefail
deploy_dir={shlex.quote(self._bash_path(deploy_dir))}
target_version=2.13.0
log() {{ printf '[labon-deploy] %s\\n' "$*"; }}
fail() {{ printf 'fail: %s\\n' "$*" >&2; exit 1; }}
curl() {{
  local out=""
  while [[ $# -gt 0 ]]; do
    case "$1" in --output) out="$2"; shift 2 ;; *) shift ;; esac
  done
  printf 'curl\\n' >> "$STUB_CURL_CALLS"
  [[ -z "${{STUB_CURL_FAIL:-}}" ]] || return 22
  cp -- "$STUB_ARCHIVE" "$out"
}}
{helper}
{action}
"""
        environment = os.environ.copy()
        environment.pop("LABON_SYNC_INFRA", None)
        environment["STUB_CURL_CALLS"] = self._bash_path(deploy_dir.parent / "curl-calls.log")
        if archive is not None:
            environment["STUB_ARCHIVE"] = self._bash_path(archive)
        environment.update(env or {})
        return subprocess.run(
            [self._bash_executable(), "-c", source],
            capture_output=True,
            check=False,
            text=True,
            env=environment,
        )

    def _prepare_deploy_dir(self, root):
        deploy_dir = root / "labon"
        for name in ("observability", "management"):
            directory = deploy_dir / "infra" / name
            directory.mkdir(parents=True)
            (directory / "compose.yml").write_text(f"old-{name}\n", encoding="utf-8")
            (directory / ".env").write_text(f"SECRET_{name}=keep-me\n", encoding="utf-8")
            (directory / "local-only.txt").write_text("local\n", encoding="utf-8")
        (deploy_dir / "infra" / "oci").mkdir()
        (deploy_dir / "infra" / "oci" / "marker.txt").write_text("oci\n", encoding="utf-8")
        return deploy_dir

    def _release_members(self, **overrides):
        members = {
            "docker-compose-prod.yml": "top-level\n",
            "infra/oci/marker.txt": "from-release\n",
            "infra/observability/compose.yml": "new-observability\n",
            "infra/observability/.env.example": "EXAMPLE=1\n",
            "infra/observability/grafana/dashboard.json": "{}\n",
            "infra/management/compose.yml": "new-management\n",
            "infra/management/.env.example": "EXAMPLE=1\n",
        }
        members.update(overrides)
        return {key: value for key, value in members.items() if value is not None}

    def test_deploy_syncs_infra_after_image_validation_and_before_containers(self):
        text = DEPLOY.read_text(encoding="utf-8")
        manifest = text.index('docker manifest inspect "${backend_image}:${target_version}"')
        call = text.index("\nsync_infra ")
        first_up = text.index("compose up -d")
        self.assertLess(manifest, call)
        self.assertLess(call, first_up)
        self.assertIn("restore_infra_backup", text[text.index("rollback() {"):text.index("trap rollback ERR")])
        revalidation = text.index("compose config --quiet", call)
        self.assertLess(revalidation, first_up)

    def test_sync_helper_does_not_name_services_or_prune_orphans(self):
        text = DEPLOY.read_text(encoding="utf-8")
        helper = text[text.index(self.SYNC_BEGIN):text.index(self.SYNC_END)]
        self.assertNotIn("--remove-orphans", helper)
        self.assertNotIn("docker", helper)
        self.assertIn("--same-permissions", helper)
        self.assertIn("--no-same-owner", helper)

    def test_sync_copies_release_files_preserving_env_and_local_files(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            deploy_dir = self._prepare_deploy_dir(root)
            archive = root / "release.tar.gz"
            self._build_release_archive(
                archive,
                self._release_members(
                    **{"infra/observability/.env": "SECRET_observability=from-archive\n"}
                ),
            )

            result = self._run_sync(deploy_dir, archive)

            self.assertEqual(result.returncode, 0, result.stderr)
            observability = deploy_dir / "infra" / "observability"
            management = deploy_dir / "infra" / "management"
            self.assertEqual((observability / "compose.yml").read_text(), "new-observability\n")
            self.assertEqual((management / "compose.yml").read_text(), "new-management\n")
            self.assertEqual((observability / "grafana" / "dashboard.json").read_text(), "{}\n")
            self.assertEqual((observability / ".env.example").read_text(), "EXAMPLE=1\n")
            self.assertEqual((observability / ".env").read_text(), "SECRET_observability=keep-me\n")
            self.assertEqual((management / ".env").read_text(), "SECRET_management=keep-me\n")
            self.assertEqual((observability / "local-only.txt").read_text(), "local\n")
            self.assertEqual(
                (deploy_dir / "infra" / "oci" / "marker.txt").read_text(), "oci\n"
            )
            self.assertFalse((deploy_dir / "docker-compose-prod.yml").exists())
            self.assertEqual(
                [path.name for path in deploy_dir.iterdir() if path.name.startswith(".infra-sync")],
                [],
            )

    def test_sync_backs_up_current_infra_before_copying(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            deploy_dir = self._prepare_deploy_dir(root)
            archive = root / "release.tar.gz"
            self._build_release_archive(archive, self._release_members())

            result = self._run_sync(deploy_dir, archive)

            self.assertEqual(result.returncode, 0, result.stderr)
            backups = list((deploy_dir / ".infra-backups").iterdir())
            self.assertEqual(len(backups), 1)
            self.assertTrue(backups[0].name.endswith("-2.13.0"))
            self.assertEqual(
                (backups[0] / "observability" / "compose.yml").read_text(), "old-observability\n"
            )
            self.assertEqual(
                (backups[0] / "management" / "compose.yml").read_text(), "old-management\n"
            )
            self.assertEqual(
                (backups[0] / "observability" / ".env").read_text(),
                "SECRET_observability=keep-me\n",
            )

    def test_restore_infra_backup_returns_the_previous_files(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            deploy_dir = self._prepare_deploy_dir(root)
            archive = root / "release.tar.gz"
            self._build_release_archive(archive, self._release_members())

            result = self._run_sync(
                deploy_dir, archive, action="sync_infra\nrestore_infra_backup"
            )

            self.assertEqual(result.returncode, 0, result.stderr)
            for name in ("observability", "management"):
                directory = deploy_dir / "infra" / name
                self.assertEqual((directory / "compose.yml").read_text(), f"old-{name}\n")
                self.assertEqual((directory / ".env").read_text(), f"SECRET_{name}=keep-me\n")

    def test_sync_download_failure_changes_nothing(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            deploy_dir = self._prepare_deploy_dir(root)
            archive = root / "release.tar.gz"
            self._build_release_archive(archive, self._release_members())

            result = self._run_sync(deploy_dir, archive, env={"STUB_CURL_FAIL": "1"})

            self.assertNotEqual(result.returncode, 0)
            self.assertEqual(
                (deploy_dir / "infra" / "observability" / "compose.yml").read_text(),
                "old-observability\n",
            )
            self.assertFalse((deploy_dir / ".infra-backups").exists())
            self.assertEqual(
                [path.name for path in deploy_dir.iterdir() if path.name.startswith(".infra-sync")],
                [],
            )

    def test_sync_with_invalid_archive_changes_nothing(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            deploy_dir = self._prepare_deploy_dir(root)
            archive = root / "release.tar.gz"
            archive.write_bytes(b"not a tarball")

            result = self._run_sync(deploy_dir, archive)

            self.assertNotEqual(result.returncode, 0)
            self.assertEqual(
                (deploy_dir / "infra" / "management" / "compose.yml").read_text(),
                "old-management\n",
            )
            self.assertFalse((deploy_dir / ".infra-backups").exists())

    def test_sync_keeps_directory_absent_from_the_release(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            deploy_dir = self._prepare_deploy_dir(root)
            archive = root / "release.tar.gz"
            self._build_release_archive(
                archive,
                self._release_members(
                    **{
                        "infra/management/compose.yml": None,
                        "infra/management/.env.example": None,
                    }
                ),
            )

            result = self._run_sync(deploy_dir, archive)

            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertEqual(
                (deploy_dir / "infra" / "observability" / "compose.yml").read_text(),
                "new-observability\n",
            )
            self.assertEqual(
                (deploy_dir / "infra" / "management" / "compose.yml").read_text(),
                "old-management\n",
            )
            self.assertFalse((deploy_dir / ".infra-backups").exists() and any(
                (deploy_dir / ".infra-backups").glob("*/management")
            ))

    def test_sync_creates_directories_on_hosts_that_never_had_them(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            deploy_dir = root / "labon"
            deploy_dir.mkdir()
            archive = root / "release.tar.gz"
            self._build_release_archive(archive, self._release_members())

            result = self._run_sync(deploy_dir, archive)

            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertEqual(
                (deploy_dir / "infra" / "observability" / "compose.yml").read_text(),
                "new-observability\n",
            )
            self.assertEqual(
                (deploy_dir / "infra" / "management" / "compose.yml").read_text(),
                "new-management\n",
            )

    def test_sync_can_be_disabled_without_contacting_github(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            deploy_dir = self._prepare_deploy_dir(root)
            archive = root / "release.tar.gz"
            self._build_release_archive(archive, self._release_members())

            result = self._run_sync(deploy_dir, archive, env={"LABON_SYNC_INFRA": "0"})

            self.assertEqual(result.returncode, 0, result.stderr)
            self.assertFalse((root / "curl-calls.log").exists())
            self.assertEqual(
                (deploy_dir / "infra" / "observability" / "compose.yml").read_text(),
                "old-observability\n",
            )

    def test_sync_downloads_the_tag_of_the_deployed_release(self):
        text = DEPLOY.read_text(encoding="utf-8")
        self.assertIn(
            "https://github.com/${repository}/archive/refs/tags/${target_version}.tar.gz",
            text,
        )

    def test_sync_prunes_old_backups_beyond_the_limit(self):
        with tempfile.TemporaryDirectory() as temporary:
            root = Path(temporary)
            deploy_dir = self._prepare_deploy_dir(root)
            backups = deploy_dir / ".infra-backups"
            for name in ("20260101T000000Z-2.1.0", "20260102T000000Z-2.2.0", "20260103T000000Z-2.3.0"):
                (backups / name).mkdir(parents=True)
            archive = root / "release.tar.gz"
            self._build_release_archive(archive, self._release_members())

            result = self._run_sync(
                deploy_dir, archive, env={"LABON_INFRA_BACKUPS_KEEP": "2"}
            )

            self.assertEqual(result.returncode, 0, result.stderr)
            names = sorted(path.name for path in backups.iterdir())
            self.assertEqual(len(names), 2)
            self.assertTrue(names[-1].endswith("-2.13.0"))
            self.assertNotIn("20260101T000000Z-2.1.0", names)
            self.assertNotIn("20260102T000000Z-2.2.0", names)


if __name__ == "__main__":
    unittest.main()
