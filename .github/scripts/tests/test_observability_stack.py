from pathlib import Path
import unittest

import yaml


ROOT = Path(__file__).resolve().parents[3]
STACK = ROOT / "infra" / "observability"
COMPOSE = STACK / "compose.yml"


class ObservabilityStackContractTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.compose = yaml.safe_load(COMPOSE.read_text(encoding="utf-8"))
        cls.services = cls.compose["services"]

    def test_images_are_fixed_by_manifest_digest(self):
        for name, service in self.services.items():
            if name == "backend":
                continue  # This service is a Compose override for docker-compose-prod.yml.
            with self.subTest(service=name):
                self.assertRegex(service["image"], r"@sha256:[0-9a-f]{64}$")

    def test_only_grafana_is_published_and_only_on_loopback(self):
        self.assertEqual({"grafana"}, {name for name, service in self.services.items() if "ports" in service})
        grafana_port = self.services["grafana"]["ports"][0]
        self.assertEqual("127.0.0.1", grafana_port["host_ip"])
        self.assertEqual("3000", grafana_port["published"])
        self.assertEqual(3000, grafana_port["target"])
        self.assertEqual("tcp", grafana_port["protocol"])
        self.assertEqual("host", grafana_port["mode"])
        for name, service in self.services.items():
            if name != "grafana":
                self.assertNotIn("ports", service)

    def test_operational_interfaces_are_not_published(self):
        serialized = COMPOSE.read_text(encoding="utf-8")
        for port in ("4317", "4318", "9100", "9090", "3200", "9464", "13133"):
            self.assertNotRegex(serialized, rf"(?m)^\s*-\s*['\"]?(?:127\.0\.0\.1:)?{port}:")

    def test_grafana_requires_file_backed_password_and_disables_anonymous_access(self):
        grafana = self.services["grafana"]
        env = grafana["environment"]
        self.assertEqual("/run/secrets/grafana_admin_password", env["GF_SECURITY_ADMIN_PASSWORD__FILE"])
        self.assertNotIn("GF_SECURITY_ADMIN_PASSWORD", env)
        self.assertEqual("false", str(env["GF_AUTH_ANONYMOUS_ENABLED"]).lower())
        self.assertEqual("false", str(env["GF_USERS_ALLOW_SIGN_UP"]).lower())
        self.assertEqual("false", str(env["GF_ANALYTICS_REPORTING_ENABLED"]).lower())
        self.assertEqual("false", str(env["GF_ANALYTICS_CHECK_FOR_UPDATES"]).lower())
        self.assertEqual("false", str(env["GF_ANALYTICS_CHECK_FOR_PLUGIN_UPDATES"]).lower())
        self.assertIn("grafana_admin_password", grafana["secrets"])
        secret = self.compose["secrets"]["grafana_admin_password"]
        self.assertRegex(secret["file"], r"\$\{GRAFANA_ADMIN_PASSWORD_FILE:\?[^}]+\}")

    def test_telemetry_and_host_exporter_are_private_and_bounded(self):
        self.assertTrue(self.compose["networks"]["observability"]["internal"])
        self.assertEqual("${LABON_PRIVATE_NETWORK:-labon_private_network}", self.compose["networks"]["observability_backend"]["name"])
        self.assertTrue(self.compose["networks"]["observability_backend"]["external"])
        for name in ("otel-collector", "prometheus", "tempo", "node-exporter", "grafana"):
            service = self.services[name]
            self.assertIn("mem_limit", service)
            self.assertIn("cpus", service)
        node = self.services["node-exporter"]
        self.assertNotIn("privileged", node)
        self.assertTrue(node["read_only"])
        self.assertIn("ALL", node["cap_drop"])
        self.assertFalse(any("docker.sock" in str(volume) for volume in node.get("volumes", [])))
        self.assertIn("/proc:/host/proc:ro", node["volumes"])

    def test_retention_and_sensitive_attribute_filters_are_explicit(self):
        prometheus = (STACK / "prometheus.yml").read_text(encoding="utf-8")
        tempo = yaml.safe_load((STACK / "tempo.yml").read_text(encoding="utf-8"))
        collector = yaml.safe_load((STACK / "otel-collector.yml").read_text(encoding="utf-8"))
        self.assertIn("--storage.tsdb.retention.time=7d", self.services["prometheus"]["command"])
        self.assertIn("--storage.tsdb.retention.size=1GB", self.services["prometheus"]["command"])
        self.assertEqual("5m", tempo["live_store"]["max_block_duration"])
        compaction = tempo["backend_scheduler"]["provider"]["compaction"]["compaction"]
        self.assertEqual("168h", compaction["block_retention"])
        self.assertEqual("1h", compaction["compacted_block_retention"])
        self.assertNotIn("ingester", tempo)
        self.assertNotIn("compactor", tempo)
        actions = collector["processors"]["attributes/sanitize"]["actions"]
        deleted = {action["key"] for action in actions if action["action"] == "delete"}
        for key in ("url.full", "url.path", "url.query", "http.target", "client.address",
                    "user.id", "enduser.id", "db.statement", "exception.message"):
            self.assertIn(key, deleted)
        self.assertIn("otel-collector:9464", prometheus)
        self.assertIn("node-exporter:9100", prometheus)

    def test_grafana_alerting_provisioning_path_exists_without_rules(self):
        alerting = STACK / "grafana" / "provisioning" / "alerting"
        self.assertTrue(alerting.is_dir())
        self.assertTrue((alerting / "README.md").is_file())

    def test_grafana_plugins_provisioning_path_exists_without_plugins(self):
        plugins = STACK / "grafana" / "provisioning" / "plugins"
        self.assertTrue(plugins.is_dir())
        self.assertTrue((plugins / "README.md").is_file())

    def test_collector_receives_otlp_internally_and_exports_to_private_stores(self):
        collector = yaml.safe_load((STACK / "otel-collector.yml").read_text(encoding="utf-8"))
        self.assertEqual("0.0.0.0:4317", collector["receivers"]["otlp"]["protocols"]["grpc"]["endpoint"])
        self.assertEqual("0.0.0.0:4318", collector["receivers"]["otlp"]["protocols"]["http"]["endpoint"])
        pipelines = collector["service"]["pipelines"]
        self.assertIn("prometheus", pipelines["metrics"]["exporters"])
        self.assertIn("otlphttp/tempo", pipelines["traces"]["exporters"])
        self.assertEqual("http://tempo:4318", collector["exporters"]["otlphttp/tempo"]["endpoint"])
        self.assertIn("attributes/sanitize", pipelines["metrics"]["processors"])
        self.assertIn("attributes/sanitize", pipelines["traces"]["processors"])

    def test_application_is_enabled_only_by_compose_override_on_private_network(self):
        backend = self.services["backend"]
        self.assertEqual("true", backend["environment"]["Observability__Enabled"])
        self.assertEqual("http://otel-collector:4318", backend["environment"]["Observability__OtlpEndpoint"])
        self.assertEqual("${LABON_PRIVATE_NETWORK:-labon_private_network}", self.compose["networks"]["observability_backend"]["name"])


if __name__ == "__main__":
    unittest.main()
