"""Contracts for the isolated observability and load CI laboratory."""
from __future__ import annotations

import base64
import copy
import importlib.util
import json
from pathlib import Path
import socket
import subprocess
import tempfile
import threading
import unittest
from unittest import mock

import yaml

ROOT = Path(__file__).resolve().parents[3]
WORKFLOW = ROOT / ".github/workflows/observability-load-lab.yml"
COMPOSE = ROOT / "docker-compose-observability-lab.yml"
RUNNER = ROOT / ".github/scripts/run_observability_load_lab.py"
TEMPO_CONFIG = ROOT / "infra/observability/tempo.yml"


class ObservabilityLoadLabTests(unittest.TestCase):
    def required_yaml(self, path: Path):
        self.assertTrue(path.is_file(), f"required lab file is missing: {path.relative_to(ROOT)}")
        return yaml.load(path.read_text(encoding="utf-8"), Loader=yaml.BaseLoader)

    def test_workflow_runs_on_develop_pull_requests_with_read_only_permissions(self):
        workflow = self.required_yaml(WORKFLOW)
        self.assertNotIn("push", workflow["on"])
        trigger = workflow["on"]["pull_request"]
        self.assertEqual(["develop"], trigger["branches"])
        self.assertTrue({"opened", "synchronize", "reopened"} <= set(trigger["types"]))
        self.assertNotIn("paths", trigger)
        self.assertEqual({"contents": "read"}, workflow["permissions"])

        job = workflow["jobs"]["observability-load-lab"]
        self.assertEqual("ubuntu-latest", job["runs-on"])
        self.assertLessEqual(int(job["timeout-minutes"]), 30)
        steps = job["steps"]
        run_step = next(step for step in steps if step.get("run", "").strip() ==
                        "python -B .github/scripts/run_observability_load_lab.py")
        self.assertEqual("${{ runner.temp }}/labon-grafana-admin-password",
                         run_step["env"]["GRAFANA_ADMIN_PASSWORD_FILE"])
        self.assertEqual("${{ runner.temp }}/observability-load-summary.json",
                         run_step["env"]["OBSERVABILITY_LAB_REPORT"])
        self.assertNotIn("runner.temp", str(job.get("env", {})))
        self.assertNotIn("GITHUB_SHA", job.get("env", {}))
        k6_setup = next(step for step in steps
                        if step.get("uses", "").startswith("grafana/setup-k6-action@"))
        self.assertRegex(k6_setup["uses"], r"^grafana/setup-k6-action@[0-9a-f]{40}$")
        compose_setup = next(step for step in steps
                             if step.get("uses", "").startswith("docker/setup-compose-action@"))
        self.assertRegex(compose_setup["uses"], r"^docker/setup-compose-action@[0-9a-f]{40}$")
        self.assertEqual("v5.3.1", compose_setup["with"]["version"])
        for step in steps:
            uses = step.get("uses", "")
            if uses:
                self.assertRegex(uses, r"@[0-9a-f]{40}(?:\s|$)")
        self.assertNotRegex(WORKFLOW.read_text(encoding="utf-8"),
                            r"https?://(?!127\.0\.0\.1|localhost)[A-Za-z0-9.-]+")
        upload = next(step for step in steps if step.get("uses", "").startswith("actions/upload-artifact@"))
        self.assertEqual("${{ runner.temp }}/observability-load-summary.json", upload["with"]["path"])
        self.assertEqual("7", upload["with"]["retention-days"])
        cleanup = next(step for step in steps if step.get("name") == "Remove disposable Compose project")
        self.assertEqual("always()", cleanup["if"])
        self.assertIn("down --volumes --remove-orphans", cleanup["run"])

    def test_compose_lab_keeps_telemetry_ports_private_and_blocks_container_egress(self):
        compose = self.required_yaml(COMPOSE)
        services = compose["services"]
        for name in ("smtp", "backend", "frontend", "grafana"):
            self.assertEqual([], services[name].get("ports", []))
        for name in ("prometheus", "tempo"):
            self.assertNotIn(name, services)
        self.assertTrue(compose["networks"]["e2e_public"]["internal"])
        observability = yaml.safe_load(
            (ROOT / "infra/observability/compose.yml").read_text(encoding="utf-8"))
        grafana_port = observability["services"]["grafana"]["ports"][0]
        self.assertEqual("127.0.0.1", grafana_port["host_ip"])
        self.assertEqual("3000", grafana_port["published"])
        self.assertEqual(3000, grafana_port["target"])
        self.assertEqual("tcp", grafana_port["protocol"])
        self.assertIn("--internal", RUNNER.read_text(encoding="utf-8"))
        self.assertIn("_LoopbackForwardServer", RUNNER.read_text(encoding="utf-8"))
        self.assertIn('"network", "rm"', RUNNER.read_text(encoding="utf-8"))
        network_contract = compose["networks"]["e2e_private"]
        self.assertTrue(network_contract["external"])
        expected_limits = {
            "smtp-cert": ("64m", "0.10"),
            "smtp": ("64m", "0.10"),
            "db": ("512m", "0.25"),
            "backend": ("768m", "0.50"),
            "frontend": ("128m", "0.15"),
            "e2e-seed": ("128m", "0.25"),
            "grafana": ("384m", "0.50"),
        }
        for name, (memory, cpus) in expected_limits.items():
            with self.subTest(service=name):
                self.assertEqual(memory, services[name]["mem_limit"])
                self.assertEqual(cpus, services[name]["cpus"])
        grafana_healthcheck = compose["services"]["grafana"]["healthcheck"]
        self.assertIn("/api/health", grafana_healthcheck["test"][1])
        self.assertLessEqual(int(grafana_healthcheck["retries"]), 30)
        grafana_environment = yaml.safe_load(
            (ROOT / "infra/observability/compose.yml").read_text(encoding="utf-8"))[
                "services"]["grafana"]["environment"]
        for setting in ("GF_ANALYTICS_REPORTING_ENABLED", "GF_ANALYTICS_CHECK_FOR_UPDATES",
                        "GF_ANALYTICS_CHECK_FOR_PLUGIN_UPDATES"):
            self.assertEqual("false", str(grafana_environment[setting]).lower())

    def test_private_network_creation_is_internal_and_uses_unique_name(self):
        runner = self.load_runner()
        environment = runner._compose_environment(Path("/tmp/password"))
        network_name = environment["LABON_PRIVATE_NETWORK"]
        self.assertRegex(network_name, r"^labon-observability-lab_e2e_private_[0-9a-f]{12}$")
        with mock.patch.object(runner, "_run") as run:
            runner._create_private_network(environment)
        command = run.call_args.args[0]
        self.assertEqual(
            ["docker", "network", "create", "--driver", "bridge", "--internal", network_name],
            command,
        )

    def test_internal_container_ip_is_checked_against_an_internal_subnet(self):
        runner = self.load_runner()
        results = [
            subprocess.CompletedProcess([], 0,
                '[{"Internal":true,"IPAM":{"Config":[{"Subnet":"172.30.0.0/16"}]}}]', ""),
            subprocess.CompletedProcess([], 0, "container-id\n", ""),
            subprocess.CompletedProcess([], 0,
                '[{"NetworkSettings":{"Networks":{"labon-observability-lab_observability":'
                '{"IPAddress":"172.30.0.4"}}}}]', ""),
        ]
        with mock.patch.object(runner, "_run", side_effect=results):
            address = runner._internal_container_ip(
                "grafana", "labon-observability-lab_observability", {})
        self.assertEqual("172.30.0.4", address)

    def test_internal_container_ip_rejects_networks_with_egress(self):
        runner = self.load_runner()
        response = subprocess.CompletedProcess([], 0,
            '[{"Internal":false,"IPAM":{"Config":[{"Subnet":"172.30.0.0/16"}]}}]', "")
        with mock.patch.object(runner, "_run", return_value=response):
            with self.assertRaisesRegex(runner.LabError, "not on a validated internal network"):
                runner._internal_container_ip("grafana", "bridge", {})

    def test_grafana_password_file_matches_the_value_used_by_api_checks(self):
        runner = self.load_runner()
        with tempfile.TemporaryDirectory() as temporary_directory:
            password_path = Path(temporary_directory) / "grafana-password"
            with mock.patch.dict(runner.os.environ, {"GRAFANA_ADMIN_PASSWORD_FILE": str(password_path)}), \
                 mock.patch.object(runner.secrets, "token_urlsafe", return_value="synthetic-secret"), \
                 mock.patch.object(Path, "chmod") as chmod:
                actual_path, password = runner._create_password_file()
            self.assertEqual(password_path, actual_path)
            self.assertEqual("synthetic-secret", password)
            self.assertEqual(password, password_path.read_text(encoding="utf-8"))
            chmod.assert_called_once_with(0o444)

    def test_tcp_forwarder_relays_only_from_a_loopback_listener(self):
        runner = self.load_runner()
        target = socket.socket()
        target.bind(("127.0.0.1", 0))
        target.listen(1)
        target_port = target.getsockname()[1]

        def echo_once():
            connection, _ = target.accept()
            with connection:
                connection.sendall(connection.recv(64))

        target_thread = threading.Thread(target=echo_once, daemon=True)
        target_thread.start()
        forwarder = runner._LoopbackForwardServer("127.0.0.1", target_port, 0)
        forwarder_thread = threading.Thread(target=forwarder.serve_forever, daemon=True)
        forwarder_thread.start()
        try:
            self.assertEqual("127.0.0.1", forwarder.server_address[0])
            with socket.create_connection(forwarder.server_address, timeout=3) as client:
                client.sendall(b"synthetic")
                self.assertEqual(b"synthetic", client.recv(64))
        finally:
            forwarder.shutdown()
            forwarder.server_close()
            forwarder_thread.join(timeout=3)
            target.close()
            target_thread.join(timeout=3)

    def test_tempo_config_matches_monolithic_v3_schema_and_keeps_seven_day_retention(self):
        tempo = self.required_yaml(TEMPO_CONFIG)
        self.assertNotIn("ingester", tempo)
        self.assertNotIn("compactor", tempo)
        self.assertEqual("5m", tempo["live_store"]["max_block_duration"])
        compaction = tempo["backend_scheduler"]["provider"]["compaction"]["compaction"]
        self.assertEqual("168h", compaction["block_retention"])
        self.assertEqual("1h", compaction["compacted_block_retention"])

    def test_runner_is_local_only_runs_bounded_scenarios_and_tears_down(self):
        self.assertTrue(RUNNER.is_file(), "lab runner is missing")
        source = RUNNER.read_text(encoding="utf-8")
        for required in (
            "http://127.0.0.1:18080",
            "http://127.0.0.1:3000",
            "http://127.0.0.1:9090",
            "http://127.0.0.1:3200",
            'SCENARIOS = ("health", "products")',
            '"github-hosted-linux-runner": {"vus": 5, "duration_seconds": 30}',
            '"oci-recovery-vm-isolated-compose": {"vus": 1, "duration_seconds": 15}',
            "docker",
            "down",
            "--volumes",
        ):
            with self.subTest(required=required):
                self.assertIn(required, source)
        self.assertNotIn("ALLOW_REMOTE", source)

    def test_k6_uses_ci_profile_and_keeps_recovery_profile_unchanged(self):
        runner = self.load_runner()
        result = subprocess.CompletedProcess(args=["k6", "run"], returncode=0, stdout="", stderr="")
        summary = {"requests": 10.0, "p95_ms": 20.0, "error_rate": 0.0}
        profiles = (
            ("github-hosted-linux-runner", 5, 30),
            ("oci-recovery-vm-isolated-compose", 1, 15),
        )

        for environment, expected_vus, expected_duration in profiles:
            with self.subTest(environment=environment):
                with (
                    mock.patch.dict(runner.os.environ, {"OBSERVABILITY_LAB_ENVIRONMENT": environment}),
                    mock.patch.object(runner, "_run", return_value=result) as run,
                    mock.patch.object(runner, "_parse_k6_summary", return_value=summary),
                ):
                    scenario = runner._run_k6("health", None)

                safe_environment = run.call_args.kwargs["env"]
                self.assertEqual(str(expected_vus), safe_environment["VUS"])
                self.assertEqual(str(expected_duration), safe_environment["DURATION_SECONDS"])
                self.assertEqual("http://127.0.0.1:18080", safe_environment["BASE_URL"])
                self.assertEqual(120, run.call_args.kwargs["timeout"])
                self.assertEqual(expected_vus, scenario["vus"])
                self.assertEqual(expected_duration, scenario["duration_seconds"])

    def test_report_contract_allows_aggregates_but_not_credentials_or_raw_payloads(self):
        self.assertTrue(RUNNER.is_file(), "lab runner is missing")
        source = RUNNER.read_text(encoding="utf-8")
        runner = self.load_runner()
        report = {
            "schema_version": 2,
            "commit_sha": "a" * 40,
            "started_at_utc": "2026-12-01T00:00:00Z",
            "finished_at_utc": "2026-12-01T00:01:00Z",
            "environment": "github-hosted-linux-runner",
            "scenarios": [
                {"name": name, "started_at_utc": "2026-12-01T00:00:10Z",
                 "finished_at_utc": "2026-12-01T00:00:40Z", "vus": 5,
                 "duration_seconds": 30, "requests": 10, "p95_ms": 20.0, "error_rate": 0.0}
                for name in ("health", "products")
            ],
            "request_metrics": {"before": 1.0, "after_health": 10.0, "after_products": 20.0},
            "host_resources": {"cpu_count": 2.0, "load_1m_before": 0.1,
                                "load_1m_after_health": 0.2, "load_1m_after_products": 0.3,
                                "memory_total_bytes": 1000.0,
                                "memory_available_bytes_before": 500.0,
                                "memory_available_bytes_after_health": 450.0,
                                "memory_available_bytes_after_products": 400.0},
            "grafana_anonymous_access_denied": True,
            "trace_id": "b" * 32,
            "trace_found": True,
            "trace_duration_ms": 4.0,
            "trace_span_count": 2,
            "trace_stages": [
                {"name": "http.request", "kind": "server", "duration_ms": 4.0},
                {"name": "application.request", "kind": "internal", "duration_ms": 0.2},
            ],
            "log_correlation_found": True,
            "loki_log_count": 2,
            "alert_rules": {uid: "loaded" for uid in (
                "labon-api-indisponivel", "labon-taxa-5xx",
                "labon-latencia-p95", "labon-memoria-host")},
            "httpcheck_dropped_to_zero": True,
            "backend_healthy_with_loki_stopped": True,
            "oci_vm_measurement": False,
        }
        runner.validate_report(report)
        vm_report = copy.deepcopy(report)
        vm_report["environment"] = "oci-recovery-vm-isolated-compose"
        vm_report["oci_vm_measurement"] = True
        for scenario in vm_report["scenarios"]:
            scenario["vus"] = 1
            scenario["duration_seconds"] = 15
        runner.validate_report(vm_report)
        with self.assertRaises(ValueError):
            inconsistent_vm_report = copy.deepcopy(vm_report)
            inconsistent_vm_report["oci_vm_measurement"] = False
            runner.validate_report(inconsistent_vm_report)
        with self.assertRaises(ValueError):
            invalid_environment = copy.deepcopy(report)
            invalid_environment["environment"] = "arbitrary-host-with-sensitive-name"
            runner.validate_report(invalid_environment)
        with self.assertRaises(ValueError):
            unsafe_trace = copy.deepcopy(report)
            unsafe_trace["trace_stages"][0]["name"] = "GET /users/private@example.com"
            runner.validate_report(unsafe_trace)
        with self.assertRaises(ValueError):
            stale_ci_profile = copy.deepcopy(report)
            stale_ci_profile["scenarios"][0]["vus"] = 1
            stale_ci_profile["scenarios"][0]["duration_seconds"] = 15
            runner.validate_report(stale_ci_profile)
        with mock.patch.dict(runner.os.environ,
                             {"OBSERVABILITY_LAB_ENVIRONMENT": "oci-recovery-vm-isolated-compose"}):
            self.assertEqual("oci-recovery-vm-isolated-compose", runner._report_environment())
        with mock.patch.dict(runner.os.environ,
                             {"OBSERVABILITY_LAB_ENVIRONMENT": "untrusted-environment-value"}):
            with self.assertRaises(runner.LabError):
                runner._report_environment()
        self.assertEqual({"requests": 12.0, "p95_ms": 31.5, "error_rate": 0.0},
                         runner._parse_k6_summary('aggregate only\n{"requests":12,"p95_ms":31.5,"error_rate":0}\n'))
        self.assertEqual({"requests": 12.0, "p95_ms": 31.5, "error_rate": 0.0},
                         runner._parse_k6_summary('{"requests":12,"p95_ms":31.5,"p99_ms":40,"error_rate":0}'))
        with self.assertRaises(runner.LabError):
            runner._parse_k6_summary('{"requests":12,"p95_ms":31.5,"error_rate":0,"token":"secret"}')
        for field, bad in (("loki_log_count", 0), ("httpcheck_dropped_to_zero", False),
                           ("backend_healthy_with_loki_stopped", False),
                           ("alert_rules", {"labon-taxa-5xx": "loaded"})):
            with self.subTest(field=field), self.assertRaises(ValueError):
                invalid = copy.deepcopy(report)
                invalid[field] = bad
                runner.validate_report(invalid)
        with self.assertRaises(ValueError):
            unsafe = copy.deepcopy(report)
            unsafe["token"] = "synthetic-token"
            runner.validate_report(unsafe)
        with self.assertRaises(ValueError):
            unsafe = copy.deepcopy(report)
            unsafe["trace_payload"] = {"spans": []}
            runner.validate_report(unsafe)

    def test_compose_failure_diagnostic_keeps_only_allowlisted_service_state(self):
        runner = self.load_runner()
        docker_output = json.dumps([{
            "Service": "backend",
            "State": "exited",
            "Health": "unhealthy",
            "ExitCode": 1,
            "Name": "container-name-with-private-data",
            "Command": "echo secret",
        }])
        completed = subprocess.CompletedProcess([], 0, docker_output, "")
        with mock.patch.object(runner, "_run", return_value=completed):
            diagnostic = runner._compose_container_states({})
        self.assertEqual("backend:exited,health=unhealthy,exit=1", diagnostic)
        self.assertNotIn("private-data", diagnostic)
        self.assertNotIn("secret", diagnostic)

        grafana_output = json.dumps([{
            "Service": "grafana",
            "State": "running",
            "Health": "healthy",
            "ExitCode": 0,
            "Publishers": [{
                "URL": "127.0.0.1", "TargetPort": 3000,
                "PublishedPort": 3000, "Protocol": "tcp",
            }],
        }])
        with mock.patch.object(
            runner,
            "_run",
            return_value=subprocess.CompletedProcess([], 0, grafana_output, ""),
        ):
            diagnostic = runner._compose_container_states({})
        self.assertEqual("grafana:running,health=healthy,exit=0", diagnostic)

    def test_loopback_requests_bypass_ambient_proxies(self):
        runner = self.load_runner()
        response = mock.MagicMock()
        response.status = 200
        response.read.return_value = b"{}"
        response.headers = {}
        opener = mock.MagicMock()
        opener.open.return_value.__enter__.return_value = response
        with mock.patch.object(runner.urllib.request, "build_opener", return_value=opener) as build_opener:
            runner._loopback_request("http://127.0.0.1:3000/api/health")
        proxy = next(handler for handler in build_opener.call_args.args
                     if isinstance(handler, runner.urllib.request.ProxyHandler))
        self.assertEqual({}, proxy.proxies)

    def test_diagnostic_excerpt_redacts_credentials_and_opaque_ids(self):
        runner = self.load_runner()
        excerpt = runner._safe_diagnostic_excerpt(
            'level=error msg="invalid configuration" token=synthetic-token trace=abcdef0123456789abcdef0123456789 user=a@example.invalid',
            ["synthetic-token"],
        )
        self.assertIn("level=error", excerpt)
        self.assertIn("token=[redacted]", excerpt)
        self.assertIn("[opaque-id]", excerpt)
        self.assertIn("[email]", excerpt)
        self.assertNotIn("synthetic-token", excerpt)
        self.assertNotIn("abcdef0123456789abcdef0123456789", excerpt)
        self.assertNotIn("a@example.invalid", excerpt)

    def test_diagnostic_excerpt_keeps_a_sanitized_tail_without_error_markers(self):
        runner = self.load_runner()
        excerpt = runner._safe_diagnostic_excerpt(
            "service backend exited\nplain compose detail token=hidden-token\n",
            ["hidden-token"],
        )
        self.assertIn("plain compose detail", excerpt)
        self.assertIn("token=[redacted]", excerpt)
        self.assertNotIn("hidden-token", excerpt)

    def test_http_readiness_failure_preserves_last_safe_response(self):
        runner = self.load_runner()
        clock_values = iter((0.0, 0.0, 2.0))
        with mock.patch.object(runner.time, "monotonic", side_effect=lambda: next(clock_values)), \
             mock.patch.object(runner.time, "sleep"), \
             mock.patch.object(runner, "_loopback_request",
                               side_effect=runner.LabError("a loopback lab service returned unexpected status 302")):
            with self.assertRaisesRegex(runner.LabError, "last check: .*status 302"):
                runner._wait_for_http("http://127.0.0.1:3000/api/health", service="Grafana",
                                      timeout_seconds=2)

    def test_metrics_baseline_is_a_synthetic_loopback_health_request(self):
        runner = self.load_runner()
        with mock.patch.object(runner, "_loopback_request") as request:
            runner._request_metrics_baseline()
        request.assert_called_once_with("http://127.0.0.1:18080/api/System/health")

    def test_synthetic_trace_passes_isolated_compose_environment_to_log_reader(self):
        runner = self.load_runner()
        trace_id = "a" * 32
        environment = {
            "LABON_PRIVATE_NETWORK": "labon-observability-lab_e2e_private_123456abcdef",
            "GRAFANA_ADMIN_PASSWORD_FILE": "/tmp/synthetic-grafana-password",
        }
        response = mock.MagicMock()
        response.__enter__.return_value = response
        response.status = 200
        response.headers = {"X-Correlation-ID": trace_id}
        opener = mock.MagicMock()
        opener.open.return_value = response

        with (
            mock.patch.object(runner.urllib.request, "build_opener", return_value=opener),
            mock.patch.object(runner, "_loopback_request",
            return_value=(200, json.dumps({"resourceSpans": [{"scopeSpans": [{"spans": [
                {"traceId": trace_id, "name": "http.request", "kind": 2,
                 "startTimeUnixNano": "1000000", "endTimeUnixNano": "5000000"},
                {"traceId": trace_id, "name": "application.request", "kind": 1,
                 "startTimeUnixNano": "2000000", "endTimeUnixNano": "2200000"},
                {"traceId": "f" * 32, "name": "secret.path?token=private", "kind": 2,
                 "startTimeUnixNano": "1000000", "endTimeUnixNano": "9000000"},
            ]}]}]}).encode(), None)) as request,
            mock.patch.object(runner, "_run", return_value=subprocess.CompletedProcess(
                args=["docker", "compose", "logs"], returncode=0,
                stdout=f"API request correlation {trace_id} status 200", stderr="")) as run,
            mock.patch.object(runner.time, "monotonic", side_effect=(0.0, 1.0)),
        ):
            result = runner._synthetic_trace(environment)

        self.assertEqual((trace_id, {
            "trace_found": True,
            "trace_duration_ms": 4.0,
            "trace_span_count": 2,
            "trace_stages": [
                {"name": "http.request", "kind": "server", "duration_ms": 4.0},
                {"name": "application.request", "kind": "internal", "duration_ms": 0.2},
            ],
        }, True), result)
        self.assertNotIn("secret.path", json.dumps(result))
        self.assertEqual(environment, run.call_args.kwargs["env"])
        response.read.assert_called_once_with(1_000_000)
        log_command = run.call_args.args[0]
        self.assertIn("--since", log_command)
        self.assertRegex(log_command[log_command.index("--since") + 1], r"\+00:00$")
        self.assertIn("/api/v2/traces/", request.call_args.args[0])

    def test_trace_id_parser_accepts_tempo_v1_base64_response(self):
        runner = self.load_runner()
        trace_id = "0123456789abcdef0123456789abcdef"
        encoded_id = base64.b64encode(bytes.fromhex(trace_id)).decode("ascii")
        tempo_v1_response = {
            "traceID": encoded_id,
            "batches": [{"spans": [{"traceID": encoded_id}]}],
        }

        self.assertTrue(runner._contains_trace_id(tempo_v1_response, trace_id))

    def test_trace_id_parser_accepts_tempo_v2_otel_hex_response(self):
        runner = self.load_runner()
        trace_id = "0123456789abcdef0123456789abcdef"
        tempo_v2_response = {
            "resourceSpans": [{"scopeSpans": [{"spans": [{"traceId": trace_id.upper()}]}]}],
        }

        self.assertTrue(runner._contains_trace_id(tempo_v2_response, trace_id))

    def test_trace_id_parser_rejects_wrong_or_unrelated_identifiers(self):
        runner = self.load_runner()
        trace_id = "0123456789abcdef0123456789abcdef"
        other_id = base64.b64encode(bytes.fromhex("f" * 32)).decode("ascii")

        self.assertFalse(runner._contains_trace_id({"traceId": other_id}, trace_id))
        self.assertFalse(runner._contains_trace_id({"attribute": trace_id}, trace_id))

    def test_trace_summary_only_exposes_allowlisted_stages_for_matching_trace(self):
        runner = self.load_runner()
        trace_id = "0123456789abcdef0123456789abcdef"
        trace = {"resourceSpans": [{"scopeSpans": [{"spans": [
            {"traceId": trace_id, "name": "http.request", "kind": 2,
             "startTimeUnixNano": "1000000000", "endTimeUnixNano": "1006000000"},
            {"traceId": trace_id, "name": "application.request", "kind": 1,
             "startTimeUnixNano": "1001000000", "endTimeUnixNano": "1003000000"},
            {"traceId": trace_id, "name": "GET /private?email=user@example.com", "kind": 2,
             "startTimeUnixNano": "1000000000", "endTimeUnixNano": "1005000000"},
        ]}]}]}

        summary = runner._summarize_trace(trace, trace_id)

        self.assertEqual({
            "trace_found": True,
            "trace_duration_ms": 6.0,
            "trace_span_count": 3,
            "trace_stages": [
                {"name": "http.request", "kind": "server", "duration_ms": 6.0},
                {"name": "application.request", "kind": "internal", "duration_ms": 2.0},
            ],
        }, summary)
        self.assertNotIn("private", json.dumps(summary))

    def test_synthetic_trace_failure_reports_only_sanitized_statuses(self):
        runner = self.load_runner()
        trace_id = "b" * 32
        response = mock.MagicMock()
        response.__enter__.return_value = response
        response.status = 200
        response.headers = {"X-Correlation-ID": trace_id}
        opener = mock.MagicMock()
        opener.open.return_value = response
        with (
            mock.patch.object(runner.urllib.request, "build_opener", return_value=opener),
            mock.patch.object(runner, "_loopback_request",
                              return_value=(404, b"trace-not-found-private-body", None)),
            mock.patch.object(runner, "_run", return_value=subprocess.CompletedProcess(
                args=["docker", "compose", "logs"], returncode=1,
                stdout="API request correlation private-id", stderr="private-log-sentinel")),
            mock.patch.object(runner.time, "monotonic", side_effect=(0.0, 1.0, 121.0)),
            mock.patch.object(runner.time, "sleep"),
        ):
            with self.assertRaises(runner.LabError) as raised:
                runner._synthetic_trace({})

        message = str(raised.exception)
        self.assertIn("tempo_v2_http_status=404", message)
        self.assertIn("tempo_v1_http_status=404", message)
        self.assertIn("backend_log_query_ok=false", message)
        self.assertIn("backend_correlation_message_seen=true", message)
        self.assertNotIn(trace_id, message)
        self.assertNotIn("trace-not-found-private-body", message)
        self.assertNotIn("private-id", message)
        self.assertNotIn("private-log-sentinel", message)

    # ---- T005: Loki, httpcheck e regras de alerta ----

    @staticmethod
    def json_response(payload):
        return (200, json.dumps(payload).encode("utf-8"), {})

    @staticmethod
    def loki_payload(*lines):
        return {"status": "success", "data": {"resultType": "streams", "result": [
            {"stream": {"service_name": "labon-backend"},
             "values": [[str(1_000_000_000 + index), line] for index, line in enumerate(lines)]}
        ] if lines else []}}

    def test_lab_enables_backend_logs_and_restricts_allowed_hosts_like_production(self):
        runner = self.load_runner()
        environment = runner._compose_environment(Path("/tmp/password"))
        self.assertEqual("true", environment["OBSERVABILITY_LOGS_ENABLED"])
        backend = self.required_yaml(COMPOSE)["services"]["backend"]
        allowed_hosts = backend["environment"]["AllowedHosts"].split(";")
        self.assertIn("labon.nmvr.me", allowed_hosts)
        self.assertNotIn("*", allowed_hosts)
        self.assertIn("loki", runner.REQUIRED_COMPOSE_SERVICES)

    def test_runner_sends_the_production_host_header_to_the_backend_only(self):
        runner = self.load_runner()
        response = mock.MagicMock()
        response.status = 200
        response.read.return_value = b"{}"
        response.headers = {}
        opener = mock.MagicMock()
        opener.open.return_value.__enter__.return_value = response
        with mock.patch.object(runner.urllib.request, "build_opener", return_value=opener):
            runner._loopback_request("http://127.0.0.1:18080/health")
            backend_request = opener.open.call_args.args[0]
            runner._loopback_request("http://127.0.0.1:3000/api/health")
            grafana_request = opener.open.call_args.args[0]
        self.assertEqual("labon.nmvr.me", backend_request.get_header("Host"))
        self.assertIsNone(grafana_request.get_header("Host"))

    def test_loki_trace_logs_return_the_line_count_for_the_trace_query(self):
        runner = self.load_runner()
        trace_id = "c" * 32
        with mock.patch.object(runner, "_loopback_request", return_value=self.json_response(
                self.loki_payload("API request correlation [redigido]", "second line"))) as request:
            count = runner._loki_trace_logs(trace_id, ["synthetic-token"], timeout_seconds=5)
        self.assertEqual(2, count)
        url = request.call_args.args[0]
        self.assertTrue(url.startswith("http://127.0.0.1:3100/loki/api/v1/query_range?"))
        query = runner.urllib.parse.parse_qs(runner.urllib.parse.urlparse(url).query)["query"][0]
        self.assertEqual('{service_name="labon-backend"} | trace_id="' + trace_id + '"', query)

    def test_loki_trace_logs_fail_when_loki_returns_no_line(self):
        runner = self.load_runner()
        clock = iter((0.0, 0.0, 3.0, 6.0))
        with mock.patch.object(runner, "_loopback_request",
                               return_value=self.json_response(self.loki_payload())), \
             mock.patch.object(runner.time, "monotonic", side_effect=lambda: next(clock)), \
             mock.patch.object(runner.time, "sleep"):
            with self.assertRaisesRegex(runner.LabError, "no backend log line"):
                runner._loki_trace_logs("c" * 32, [], timeout_seconds=5)

    def test_loki_trace_logs_fail_on_synthetic_email_token_or_credential_shapes(self):
        runner = self.load_runner()
        leaks = (
            runner.SEED_ADMIN_EMAIL,
            "synthetic-token-value",
            "contact synthetic.person@example.invalid",
            "Authorization: Bearer abc.def.ghi",
            "jwt eyJhbGciOiJIUzI1NiJ9.eyJzdWIiOiIxIn0.c2lnbmF0dXJl",
        )
        for leak in leaks:
            with self.subTest(leak=leak[:12]):
                with mock.patch.object(runner, "_loopback_request", return_value=self.json_response(
                        self.loki_payload(f"API request correlation {leak}"))):
                    with self.assertRaises(runner.LabError) as raised:
                        runner._loki_trace_logs("c" * 32, ["synthetic-token-value"], timeout_seconds=5)
                self.assertNotIn("synthetic-token-value", str(raised.exception))
                self.assertNotIn("example.invalid", str(raised.exception))

    @staticmethod
    def httpcheck_series(value):
        return [{"metric": {"http_status_class": "2xx"}, "value": [1.0, str(value)]}]

    def run_failover(self, runner, series, *, restart_error=None):
        clock = iter(float(i * 20) for i in range(1000))
        with mock.patch.object(runner, "_prometheus_query", side_effect=series), \
             mock.patch.object(runner, "_run") as run, \
             mock.patch.object(runner, "_wait_for_http") as wait_for_http, \
             mock.patch.object(runner.time, "monotonic", side_effect=lambda: next(clock)), \
             mock.patch.object(runner.time, "sleep"):
            try:
                runner._verify_httpcheck_failover({})
                error = None
            except runner.LabError as raised:
                error = raised
        commands = [call.args[0][-2:] for call in run.call_args_list]
        return error, commands, wait_for_http

    def test_httpcheck_goes_to_zero_after_the_backend_stops_and_backend_is_restarted(self):
        runner = self.load_runner()
        series = [self.httpcheck_series(1), self.httpcheck_series(1), self.httpcheck_series(0)]
        error, commands, wait_for_http = self.run_failover(runner, series)
        self.assertIsNone(error)
        self.assertEqual([["stop", "backend"], ["start", "backend"]], commands)
        wait_for_http.assert_called_once()

    def test_httpcheck_missing_series_fails_the_lab(self):
        runner = self.load_runner()
        error, commands, _ = self.run_failover(runner, [[]] * 40)
        self.assertIsNotNone(error)
        self.assertRegex(str(error), "httpcheck_status")
        self.assertNotIn(["stop", "backend"], commands)

    def test_httpcheck_with_more_than_one_series_fails_the_lab(self):
        runner = self.load_runner()
        duplicated = self.httpcheck_series(1) * 2
        error, _, _ = self.run_failover(runner, [duplicated] * 5)
        self.assertRegex(str(error), "more than one series")

    def test_httpcheck_that_stays_up_with_the_backend_stopped_fails_and_restarts_backend(self):
        runner = self.load_runner()
        error, commands, wait_for_http = self.run_failover(
            runner, [self.httpcheck_series(1)] * 60)
        self.assertIsNotNone(error)
        self.assertRegex(str(error), "did not reach 0")
        self.assertEqual([["stop", "backend"], ["start", "backend"]], commands)
        wait_for_http.assert_called_once()

    def alert_rules_payload(self, *, missing=None, provenance="file"):
        uids = ("labon-api-indisponivel", "labon-taxa-5xx", "labon-latencia-p95", "labon-memoria-host")
        return [{"uid": uid, "title": uid, "provenance": provenance} for uid in uids if uid != missing]

    def test_alert_rules_are_loaded_from_files_without_error(self):
        runner = self.load_runner()
        with mock.patch.object(runner, "_loopback_request",
                               return_value=self.json_response(self.alert_rules_payload())) as request:
            states = runner._verify_alert_rules("synthetic-password")
        self.assertEqual({"labon-api-indisponivel": "loaded", "labon-taxa-5xx": "loaded",
                          "labon-latencia-p95": "loaded", "labon-memoria-host": "loaded"}, states)
        self.assertEqual("http://127.0.0.1:3000/api/v1/provisioning/alert-rules",
                         request.call_args.args[0])
        self.assertEqual(("admin", "synthetic-password"), request.call_args.kwargs["auth"])

    def test_alert_rule_that_failed_to_load_or_is_not_file_provisioned_fails_the_lab(self):
        runner = self.load_runner()
        for name, payload in (
            ("missing", self.alert_rules_payload(missing="labon-latencia-p95")),
            ("api-provenance", self.alert_rules_payload(provenance="api")),
            ("empty", []),
        ):
            with self.subTest(case=name):
                with mock.patch.object(runner, "_loopback_request",
                                       return_value=self.json_response(payload)):
                    with self.assertRaisesRegex(runner.LabError, "alert rule"):
                        runner._verify_alert_rules("synthetic-password")

    def test_backend_health_stays_200_with_loki_stopped(self):
        runner = self.load_runner()
        with mock.patch.object(runner, "_run") as run, \
             mock.patch.object(runner.time, "sleep"), \
             mock.patch.object(runner, "_loopback_request",
                               return_value=(200, b"Healthy", {})) as request:
            runner._verify_backend_survives_loki_outage({})
        self.assertEqual(["stop", "loki"], run.call_args.args[0][-2:])
        self.assertTrue(all(call.args[0].startswith("http://127.0.0.1:18080/")
                            for call in request.call_args_list))
        self.assertTrue(any(call.args[0].endswith("/health") for call in request.call_args_list))

    def test_backend_health_other_than_200_with_loki_stopped_fails_the_lab(self):
        runner = self.load_runner()
        with mock.patch.object(runner, "_run"), mock.patch.object(runner.time, "sleep"), \
             mock.patch.object(runner, "_loopback_request", return_value=(503, b"", {})):
            with self.assertRaisesRegex(runner.LabError, "status 503"):
                runner._verify_backend_survives_loki_outage({})

    @staticmethod
    def load_runner():
        spec = importlib.util.spec_from_file_location("observability_load_lab", RUNNER)
        module = importlib.util.module_from_spec(spec)
        assert spec.loader is not None
        spec.loader.exec_module(module)
        return module


if __name__ == "__main__":
    unittest.main()
