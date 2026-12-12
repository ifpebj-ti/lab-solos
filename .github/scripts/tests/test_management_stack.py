from pathlib import Path
import re
import unittest

import yaml


ROOT = Path(__file__).resolve().parents[3]
STACK = ROOT / "infra" / "management"
COMPOSE = STACK / "compose.yml"
README = STACK / "README.md"
ENV_EXAMPLE = STACK / ".env.example"
SECURITY = ROOT / "SECURITY.md"


class ManagementStackContractTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.compose = yaml.safe_load(COMPOSE.read_text(encoding="utf-8"))
        cls.portainer = cls.compose["services"]["portainer"]

    def test_only_portainer_service_and_image_pinned_by_version_and_digest(self):
        self.assertEqual({"portainer"}, set(self.compose["services"]))
        self.assertRegex(self.portainer["image"], r"^portainer/portainer-ce:\d+\.\d+\.\d+@sha256:[0-9a-f]{64}$")

    def test_no_ports_published_and_9443_only_exposed(self):
        self.assertNotIn("ports", self.portainer)
        self.assertEqual(["9443"], [str(p) for p in self.portainer["expose"]])
        self.assertNotRegex(COMPOSE.read_text(encoding="utf-8"), r"(?m)^\s*-\s*['\"]?(?:[\d.]+:)?9443:")

    def test_network_is_internal(self):
        self.assertTrue(self.compose["networks"]["management"]["internal"])
        self.assertEqual(["management"], self.portainer["networks"])

    def test_limits_and_hardening(self):
        self.assertEqual("192m", self.portainer["mem_limit"])
        self.assertEqual(0.25, float(self.portainer["cpus"]))
        self.assertIn("no-new-privileges:true", self.portainer["security_opt"])

    def test_docker_socket_and_data_volume(self):
        volumes = [str(v) if isinstance(v, str) else v.get("source") for v in self.portainer["volumes"]]
        self.assertIn("/var/run/docker.sock", " ".join(
            v if isinstance(v, str) else v["source"] for v in self.portainer["volumes"]))
        self.assertTrue(any("portainer_data" in str(v) for v in volumes))
        self.assertIn("portainer_data", self.compose["volumes"])

    def test_password_from_file_and_no_analytics(self):
        command = " ".join(self.portainer["command"])
        self.assertIn("--admin-password-file=/run/secrets/portainer_admin_password", command)
        self.assertIn("--no-analytics", command)
        self.assertNotIn("--admin-password=", command)
        self.assertIn("portainer_admin_password", self.portainer["secrets"])
        self.assertIn("PORTAINER_ADMIN_PASSWORD_FILE", self.compose["secrets"]["portainer_admin_password"]["file"])

    def test_log_rotation_with_local_anchor(self):
        self.assertIn("x-logging", self.compose)
        logging = self.portainer["logging"]
        self.assertEqual("json-file", logging["driver"])
        self.assertEqual({"max-size": "10m", "max-file": "3"}, {k: str(v) for k, v in logging["options"].items()})

    def test_env_example_has_secret_path_only(self):
        text = ENV_EXAMPLE.read_text(encoding="utf-8")
        self.assertIn("PORTAINER_ADMIN_PASSWORD_FILE=/opt/labon/secrets/portainer-admin-password", text)

    def test_readme_tunnel_runbook(self):
        text = README.read_text(encoding="utf-8")
        self.assertNotIn("create-port-forwarding", text)
        self.assertIn("create-managed-ssh", text)
        self.assertIn("docker inspect -f '{{range .NetworkSettings.Networks}}{{.IPAddress}} {{end}}'", text)
        self.assertIn("-L 9443:<ip-portainer>:9443", text)
        self.assertIn("-L 3000:<ip-grafana>:3000", text)
        self.assertIn("-f infra/management/compose.yml", text)
        self.assertIn("stop portainer", text)
        self.assertNotRegex(text, r"ocid1\.|BEGIN [A-Z ]*PRIVATE KEY|\b\d{1,3}(?:\.\d{1,3}){3}\b")

    def test_security_documents_accepted_docker_sock_risk(self):
        text = SECURITY.read_text(encoding="utf-8")
        self.assertIn("docker.sock", text)
        self.assertIn("Portainer", text)
        self.assertIn("--no-analytics", text)


if __name__ == "__main__":
    unittest.main()
