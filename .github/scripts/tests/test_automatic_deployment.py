import unittest
import shlex
from pathlib import Path

import yaml


ROOT = Path(__file__).resolve().parents[3]
COMPOSE = ROOT / "docker-compose-prod.yml"
DEPLOY = ROOT / "infra" / "oci" / "scripts" / "deploy-release.sh"
UPDATER = ROOT / "infra" / "oci" / "scripts" / "update-from-github.sh"
SERVICE = ROOT / "infra" / "oci" / "systemd" / "labon-update.service"
TIMER = ROOT / "infra" / "oci" / "systemd" / "labon-update.timer"


class AutomaticDeploymentTests(unittest.TestCase):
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
