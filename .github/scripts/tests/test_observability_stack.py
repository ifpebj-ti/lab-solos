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
        for name, service in self.services.items():
            if name != "grafana":
                self.assertNotIn("ports", service)

    def test_operational_interfaces_are_not_published(self):
        serialized = COMPOSE.read_text(encoding="utf-8")
        for port in ("4317", "4318", "9100", "9090", "3200", "9464", "13133", "3100"):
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
        for name in ("otel-collector", "prometheus", "tempo", "node-exporter", "grafana", "loki"):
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
        self.assertIn("otlp_http/tempo", pipelines["traces"]["exporters"])
        self.assertEqual("http://tempo:4318", collector["exporters"]["otlp_http/tempo"]["endpoint"])
        self.assertIn("attributes/sanitize", pipelines["metrics"]["processors"])
        self.assertIn("attributes/sanitize", pipelines["traces"]["processors"])

    def test_application_is_enabled_only_by_compose_override_on_private_network(self):
        backend = self.services["backend"]
        self.assertEqual("true", backend["environment"]["Observability__Enabled"])
        self.assertEqual("http://otel-collector:4318", backend["environment"]["Observability__OtlpEndpoint"])
        self.assertEqual("${LABON_PRIVATE_NETWORK:-labon_private_network}", self.compose["networks"]["observability_backend"]["name"])

    def test_loki_is_pinned_private_bounded_and_retained_for_seven_days(self):
        loki = self.services["loki"]
        self.assertRegex(loki["image"], r"^grafana/loki:3\.\d+\.\d+@sha256:[0-9a-f]{64}$")
        self.assertNotIn("ports", loki)
        self.assertEqual(["observability"], list(loki["networks"]))
        self.assertEqual("256m", loki["mem_limit"])
        self.assertEqual(0.5, float(loki["cpus"]))
        self.assertTrue(any(str(v).startswith("loki_data:") for v in loki["volumes"]))
        self.assertIn("loki_data", self.compose["volumes"])
        config = yaml.safe_load((STACK / "loki.yml").read_text(encoding="utf-8"))
        schema = config["schema_config"]["configs"][0]
        self.assertEqual("tsdb", schema["store"])
        self.assertEqual("v13", schema["schema"])
        self.assertEqual("filesystem", schema["object_store"])
        self.assertIn("filesystem", config["common"]["storage"])
        limits = config["limits_config"]
        self.assertTrue(limits["allow_structured_metadata"])
        self.assertEqual("168h", limits["retention_period"])
        self.assertTrue(config["compactor"]["retention_enabled"])
        self.assertEqual("filesystem", config["compactor"]["delete_request_store"])
        self.assertFalse(config["auth_enabled"])

    def test_collector_has_logs_pipeline_with_redaction_before_loki(self):
        collector = yaml.safe_load((STACK / "otel-collector.yml").read_text(encoding="utf-8"))
        logs = collector["service"]["pipelines"]["logs"]
        self.assertEqual(["otlp"], logs["receivers"])
        self.assertEqual(
            ["memory_limiter", "attributes/sanitize", "transform/redact-logs", "batch"], logs["processors"])
        self.assertEqual(["otlp_http/loki"], logs["exporters"])
        self.assertEqual("http://loki:3100/otlp", collector["exporters"]["otlp_http/loki"]["endpoint"])
        transform = collector["processors"]["transform/redact-logs"]
        statements = [
            statement
            for block in transform["log_statements"]
            for statement in block["statements"]
        ]
        for block in transform["log_statements"]:
            self.assertEqual("log", block["context"])
        self.assertTrue(statements)
        for statement in statements:
            self.assertIn("replace_pattern(body", statement)
            self.assertIn("[redigido]", statement)
        joined = "\n".join(statements)
        for marker in ("@", "Bearer", "eyJ", ":"):
            self.assertIn(marker, joined)
        self.assertIn("\\d{1,3}", joined)

    def test_httpcheck_probes_backend_health_with_allowed_host_and_single_series(self):
        collector = yaml.safe_load((STACK / "otel-collector.yml").read_text(encoding="utf-8"))
        httpcheck = collector["receivers"]["http_check"]
        self.assertEqual("30s", httpcheck["collection_interval"])
        target = httpcheck["targets"][0]
        self.assertEqual("http://backend:8080/health", target["endpoint"])
        self.assertEqual("GET", target["method"])
        self.assertEqual("labon.nmvr.me", target["headers"]["Host"])
        pipeline = collector["service"]["pipelines"]["metrics/httpcheck"]
        self.assertEqual(["http_check"], pipeline["receivers"])
        self.assertEqual(["attributes/httpcheck"], pipeline["processors"])
        self.assertEqual(["prometheus"], pipeline["exporters"])
        actions = collector["processors"]["attributes/httpcheck"]["actions"]
        self.assertIn({"key": "http.status_code", "action": "delete"}, actions)
        self.assertEqual("5m", collector["exporters"]["prometheus"]["metric_expiration"])

    def test_collector_and_grafana_memory_limits_leave_headroom(self):
        # Issue #576: Grafana encostava no limite ao carregar plugins; o Collector chegou a 108/128 MiB.
        self.assertEqual("192m", self.services["otel-collector"]["mem_limit"])
        self.assertEqual("384m", self.services["grafana"]["mem_limit"])
        limiter = yaml.safe_load((STACK / "otel-collector.yml").read_text(encoding="utf-8"))["processors"]["memory_limiter"]
        self.assertEqual("5s", limiter["check_interval"])
        self.assertEqual(144, limiter["limit_mib"])
        self.assertEqual(36, limiter["spike_limit_mib"])
        # Margem para o runtime Go: o limite do processador fica abaixo do mem_limit do contêiner.
        self.assertLess(limiter["limit_mib"] + limiter["spike_limit_mib"], 192)

    def test_collector_uses_current_component_type_names_not_deprecated_aliases(self):
        collector = yaml.safe_load((STACK / "otel-collector.yml").read_text(encoding="utf-8"))
        pipelines = collector["service"]["pipelines"]
        types = set()
        for section in ("receivers", "processors", "exporters"):
            types.update(name.split("/")[0] for name in collector[section])
        for pipeline in pipelines.values():
            for section in ("receivers", "processors", "exporters"):
                types.update(name.split("/")[0] for name in pipeline[section])
        self.assertFalse(types & {"otlphttp", "httpcheck"}, types)
        self.assertLessEqual({"otlp_http", "http_check"}, types)

    def test_backend_log_export_flag_defaults_to_false_in_override(self):
        env = self.services["backend"]["environment"]
        self.assertEqual("${OBSERVABILITY_LOGS_ENABLED:-false}", env["Observability__Logs__Enabled"])
        example = (STACK / ".env.example").read_text(encoding="utf-8")
        self.assertRegex(example, r"(?m)^OBSERVABILITY_LOGS_ENABLED=false$")

    def test_grafana_datasources_link_logs_and_traces(self):
        config = yaml.safe_load(
            (STACK / "grafana" / "provisioning" / "datasources" / "datasources.yml").read_text(encoding="utf-8"))
        by_uid = {source["uid"]: source for source in config["datasources"]}
        loki = by_uid["labon-loki"]
        self.assertEqual("loki", loki["type"])
        self.assertEqual("http://loki:3100", loki["url"])
        field = loki["jsonData"]["derivedFields"][0]
        self.assertEqual("label", field["matcherType"])
        self.assertEqual("trace_id", field["matcherRegex"])
        self.assertEqual("labon-tempo", field["datasourceUid"])
        tempo = by_uid["labon-tempo"]["jsonData"]["tracesToLogsV2"]
        self.assertEqual("labon-loki", tempo["datasourceUid"])
        self.assertTrue(tempo["filterByTraceID"])
        self.assertIn({"key": "service.name", "value": "service_name"}, tempo["tags"])

    def test_container_logs_are_rotated_for_every_overlay_service_except_backend(self):
        for name, service in self.services.items():
            if name == "backend":
                continue
            with self.subTest(service=name):
                logging = service["logging"]
                self.assertEqual("json-file", logging["driver"])
                self.assertEqual("10m", logging["options"]["max-size"])
                self.assertEqual("3", str(logging["options"]["max-file"]))
        self.assertNotIn("logging", self.services["backend"])


if __name__ == "__main__":
    unittest.main()
