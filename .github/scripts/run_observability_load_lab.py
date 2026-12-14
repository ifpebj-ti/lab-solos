"""Run the bounded synthetic observability lab on an isolated Linux environment."""
from __future__ import annotations

import base64
import binascii
import ipaddress
import json
import math
import os
import re
import select
import secrets
import socket
import socketserver
import stat
import subprocess
import sys
import threading
import tempfile
import time
import urllib.error
import urllib.parse
import urllib.request
from datetime import datetime, timedelta, timezone
from pathlib import Path
from typing import Any


ROOT = Path(__file__).resolve().parents[2]
PROJECT_NAME = "labon-observability-lab"
SCENARIOS = ("health", "products")
LAB_ENVIRONMENTS = {
    "github-hosted-linux-runner": False,
    "oci-recovery-vm-isolated-compose": True,
}
SCENARIO_PROFILES = {
    "github-hosted-linux-runner": {"vus": 5, "duration_seconds": 30},
    "oci-recovery-vm-isolated-compose": {"vus": 1, "duration_seconds": 15},
}
E2E_BASE_URL = "http://127.0.0.1:18080"
GRAFANA_URL = "http://127.0.0.1:3000"
PROMETHEUS_URL = "http://127.0.0.1:9090"
TEMPO_URL = "http://127.0.0.1:3200"
LOKI_URL = "http://127.0.0.1:3100"
# Production only accepts its public host (AllowedHosts), so every runner call to the backend sends it.
BACKEND_PUBLIC_HOST = "labon.nmvr.me"
ALERT_RULE_UIDS = (
    "labon-api-indisponivel",
    "labon-taxa-5xx",
    "labon-latencia-p95",
    "labon-memoria-host",
)
HTTPCHECK_QUERY = 'httpcheck_status{http_status_class="2xx"}'
HTTPCHECK_WAIT_SECONDS = 90
REQUIRED_COMPOSE_SERVICES = frozenset({
    "backend", "e2e-seed", "otel-collector", "prometheus", "tempo", "loki", "node-exporter", "grafana",
})
SENSITIVE_LOG_PATTERN = re.compile(
    r"[\w.+-]+@[\w-]+(?:\.[\w-]+)+|(?i:bearer\s+\S+)|eyJ[\w-]+\.[\w-]+\.[\w-]*")
SEED_SCENARIO = "observability-load-lab"
SEED_ADMIN_EMAIL = "synthetic-admin-observability-load-lab@example.invalid"
SEED_ADMIN_PASSWORD = "synthetic-observability-load-lab-admin-password"
COMPOSE_FILES = (
    "docker-compose-e2e.yml",
    "infra/observability/compose.yml",
    "docker-compose-observability-lab.yml",
)
REQUEST_COUNT_QUERY = "sum(labon_http_requests_total)"
HOST_RESOURCE_QUERIES = {
    "cpu_count": 'count(node_cpu_seconds_total{mode="idle"})',
    "load_1m": "node_load1",
    "memory_total_bytes": "node_memory_MemTotal_bytes",
    "memory_available_bytes": "node_memory_MemAvailable_bytes",
}
TRACE_ID_PATTERN = re.compile(r"^[0-9a-f]{32}$")
SHA_PATTERN = re.compile(r"^[0-9a-f]{40}$")
UTC_PATTERN = re.compile(r"^\d{4}-\d{2}-\d{2}T\d{2}:\d{2}:\d{2}Z$")


class LabError(RuntimeError):
    """A safe, user-facing lab failure without command output or secret values."""


def validate_report(report: dict[str, Any]) -> None:
    """Reject any report shape that can carry raw telemetry or credentials."""
    expected = {
        "schema_version",
        "commit_sha",
        "started_at_utc",
        "finished_at_utc",
        "environment",
        "scenarios",
        "request_metrics",
        "host_resources",
        "grafana_anonymous_access_denied",
        "trace_id",
        "trace_found",
        "trace_duration_ms",
        "trace_span_count",
        "trace_stages",
        "log_correlation_found",
        "loki_log_count",
        "alert_rules",
        "httpcheck_dropped_to_zero",
        "backend_healthy_with_loki_stopped",
        "oci_vm_measurement",
    }
    if not isinstance(report, dict) or set(report) != expected:
        raise ValueError("report fields do not match the sanitized schema")
    if report["schema_version"] != 2 or not SHA_PATTERN.fullmatch(str(report["commit_sha"])):
        raise ValueError("report identity is invalid")
    if not _valid_utc(report["started_at_utc"]) or not _valid_utc(report["finished_at_utc"]):
        raise ValueError("report interval is invalid")
    if report["finished_at_utc"] < report["started_at_utc"]:
        raise ValueError("report interval is reversed")
    expected_vm_measurement = LAB_ENVIRONMENTS.get(report["environment"])
    if (expected_vm_measurement is None
            or report["oci_vm_measurement"] is not expected_vm_measurement):
        raise ValueError("report environment is invalid")
    scenario_profile = SCENARIO_PROFILES[report["environment"]]
    if not isinstance(report["scenarios"], list) or len(report["scenarios"]) != 2:
        raise ValueError("report must contain both load scenarios")
    scenario_fields = {
        "name", "started_at_utc", "finished_at_utc", "vus", "duration_seconds",
        "requests", "p95_ms", "error_rate",
    }
    for expected_name, scenario in zip(SCENARIOS, report["scenarios"], strict=True):
        if not isinstance(scenario, dict) or set(scenario) != scenario_fields:
            raise ValueError("scenario report fields are not sanitized")
        if not _valid_utc(scenario["started_at_utc"]) or not _valid_utc(scenario["finished_at_utc"]):
            raise ValueError("scenario interval is invalid")
        if scenario["finished_at_utc"] < scenario["started_at_utc"]:
            raise ValueError("scenario interval is reversed")
        if (scenario["name"] != expected_name
                or scenario["vus"] != scenario_profile["vus"]
                or scenario["duration_seconds"] != scenario_profile["duration_seconds"]):
            raise ValueError("scenario limits do not match the lab profile")
        if not _finite_number(scenario["requests"]) or scenario["requests"] < 1:
            raise ValueError("scenario request count is invalid")
        if not _finite_number(scenario["p95_ms"]) or scenario["p95_ms"] < 0:
            raise ValueError("scenario p95 is invalid")
        if not _finite_number(scenario["error_rate"]) or not 0 <= scenario["error_rate"] < 0.05:
            raise ValueError("scenario error rate is invalid")
    if not isinstance(report["request_metrics"], dict) or set(report["request_metrics"]) != {
        "before", "after_health", "after_products"
    }:
        raise ValueError("request metric report fields are invalid")
    metric_values = report["request_metrics"].values()
    if not all(_finite_number(value) for value in metric_values):
        raise ValueError("request metric values are invalid")
    if not (report["request_metrics"]["before"] < report["request_metrics"]["after_health"]
            < report["request_metrics"]["after_products"]):
        raise ValueError("request metric did not increase during both scenarios")
    resource_fields = {
        "cpu_count", "load_1m_before", "load_1m_after_health", "load_1m_after_products",
        "memory_total_bytes", "memory_available_bytes_before", "memory_available_bytes_after_health",
        "memory_available_bytes_after_products",
    }
    resources = report["host_resources"]
    if not isinstance(resources, dict) or set(resources) != resource_fields:
        raise ValueError("host resource report fields are invalid")
    if not all(_finite_number(value) and value >= 0 for value in resources.values()):
        raise ValueError("host resource values are invalid")
    if resources["cpu_count"] < 1 or resources["memory_total_bytes"] < 1:
        raise ValueError("host resource samples are incomplete")
    if report["grafana_anonymous_access_denied"] is not True:
        raise ValueError("anonymous Grafana access was not denied")
    if not TRACE_ID_PATTERN.fullmatch(str(report["trace_id"])):
        raise ValueError("synthetic trace identifier is invalid")
    if report["trace_found"] is not True or report["log_correlation_found"] is not True:
        raise ValueError("synthetic trace or log correlation was not observed")
    if (not isinstance(report["loki_log_count"], int) or isinstance(report["loki_log_count"], bool)
            or report["loki_log_count"] < 1):
        raise ValueError("Loki did not return a log line for the synthetic trace")
    if report["alert_rules"] != {uid: "loaded" for uid in ALERT_RULE_UIDS}:
        raise ValueError("the four alert rules were not loaded")
    if (report["httpcheck_dropped_to_zero"] is not True
            or report["backend_healthy_with_loki_stopped"] is not True):
        raise ValueError("httpcheck or the Loki outage check was not observed")
    if not _finite_number(report["trace_duration_ms"]) or report["trace_duration_ms"] <= 0:
        raise ValueError("synthetic trace duration is invalid")
    if (not isinstance(report["trace_span_count"], int) or isinstance(report["trace_span_count"], bool)
            or report["trace_span_count"] < 1):
        raise ValueError("synthetic trace span count is invalid")
    stage_kinds = {"http.request": "server", "application.request": "internal"}
    stages = report["trace_stages"]
    if not isinstance(stages, list) or not 1 <= len(stages) <= 16:
        raise ValueError("synthetic trace stages are invalid")
    for stage in stages:
        if not isinstance(stage, dict) or set(stage) != {"name", "kind", "duration_ms"}:
            raise ValueError("synthetic trace stage contains an invalid value")
        name = stage["name"]
        if (not isinstance(name, str) or name not in stage_kinds or stage["kind"] != stage_kinds[name]
                or not _finite_number(stage["duration_ms"]) or stage["duration_ms"] <= 0):
            raise ValueError("synthetic trace stage contains an invalid value")
    if report["trace_span_count"] < len(stages):
        raise ValueError("synthetic trace stage count is incomplete")


def _finite_number(value: Any) -> bool:
    return isinstance(value, (int, float)) and not isinstance(value, bool) and math.isfinite(value)


def _valid_utc(value: Any) -> bool:
    if not isinstance(value, str) or not UTC_PATTERN.fullmatch(value):
        return False
    try:
        datetime.strptime(value, "%Y-%m-%dT%H:%M:%SZ")
    except ValueError:
        return False
    return True


def _utc_now() -> str:
    return datetime.now(timezone.utc).isoformat(timespec="seconds").replace("+00:00", "Z")


def _commit_sha() -> str:
    value = os.environ.get("GITHUB_SHA", "")
    if not SHA_PATTERN.fullmatch(value):
        raise LabError("GITHUB_SHA must be the 40-character revision tested by CI")
    return value


def _report_environment() -> str:
    """Return a fixed environment label, never a caller-controlled free-form value."""
    value = os.environ.get("OBSERVABILITY_LAB_ENVIRONMENT", "github-hosted-linux-runner")
    if value not in LAB_ENVIRONMENTS:
        raise LabError("unsupported observability lab environment")
    return value


def _compose_command() -> list[str]:
    command = ["docker", "compose", "--project-name", PROJECT_NAME]
    for compose_file in COMPOSE_FILES:
        command.extend(("--file", compose_file))
    return command


def _compose_environment(password_path: Path) -> dict[str, str]:
    environment = os.environ.copy()
    environment.update({
        "LABON_PRIVATE_NETWORK": f"{PROJECT_NAME}_e2e_private_{secrets.token_hex(6)}",
        "GRAFANA_ADMIN_PASSWORD_FILE": str(password_path),
        "E2E_BACKEND_PORT": "18080",
        "E2E_SMTP_PORT": "18025",
        "E2E_FRONTEND_PORT": "4173",
        "E2E_SEED_SCENARIO": SEED_SCENARIO,
        "E2E_SEED_ADMIN_EMAIL": SEED_ADMIN_EMAIL,
        "E2E_SEED_ADMIN_PASSWORD": SEED_ADMIN_PASSWORD,
        "OBSERVABILITY_LOGS_ENABLED": "true",
    })
    return environment


class _TcpForwardHandler(socketserver.BaseRequestHandler):
    """Forward a loopback client to one validated container endpoint."""

    def handle(self) -> None:
        server = self.server
        try:
            upstream = socket.create_connection((server.target_ip, server.target_port), timeout=10)
        except OSError:
            return
        peers = {self.request: upstream, upstream: self.request}
        readable_sockets = set(peers)
        with upstream:
            while readable_sockets:
                readable, _, _ = select.select(readable_sockets, [], [], 1)
                for source in readable:
                    destination = peers[source]
                    try:
                        payload = source.recv(65536)
                    except OSError:
                        payload = b""
                    if not payload:
                        readable_sockets.discard(source)
                        try:
                            destination.shutdown(socket.SHUT_WR)
                        except OSError:
                            # O destino pode já ter fechado a conexão; o encaminhamento segue para os demais sockets.
                            pass
                        continue
                    try:
                        destination.sendall(payload)
                    except OSError:
                        return


class _LoopbackForwardServer(socketserver.ThreadingTCPServer):
    allow_reuse_address = False
    daemon_threads = True

    def __init__(self, target_ip: str, target_port: int, local_port: int):
        self.target_ip = target_ip
        self.target_port = target_port
        super().__init__(("127.0.0.1", local_port), _TcpForwardHandler)


class _LoopbackForwarders:
    """Expose only validated internal container ports on runner loopback."""

    def __init__(self, environment: dict[str, str]):
        self.environment = environment
        self.servers: list[_LoopbackForwardServer] = []
        self.threads: list[threading.Thread] = []
        self.servers_by_service: dict[str, _LoopbackForwardServer] = {}
        self.networks_by_service: dict[str, str] = {}

    def start(self) -> None:
        observability_network = f"{PROJECT_NAME}_observability"
        bindings = (
            ("backend", self.environment["LABON_PRIVATE_NETWORK"], 8080, 18080),
            ("grafana", observability_network, 3000, 3000),
            ("prometheus", observability_network, 9090, 9090),
            ("tempo", observability_network, 3200, 3200),
            ("loki", observability_network, 3100, 3100),
        )
        try:
            for service, network, target_port, local_port in bindings:
                target_ip = _internal_container_ip(service, network, self.environment)
                server = _LoopbackForwardServer(target_ip, target_port, local_port)
                thread = threading.Thread(target=server.serve_forever, daemon=True)
                thread.start()
                self.servers.append(server)
                self.threads.append(thread)
                self.servers_by_service[service] = server
                self.networks_by_service[service] = network
        except (LabError, OSError) as error:
            self.close()
            if isinstance(error, LabError):
                raise
            raise LabError("a loopback-only lab forwarder could not start") from error

    def refresh(self, service: str) -> None:
        """Re-resolve a restarted container, whose internal address may have changed."""
        server = self.servers_by_service.get(service)
        if server is not None:
            network = self.networks_by_service[service]
            server.target_ip = _internal_container_ip(service, network, self.environment)

    def close(self) -> None:
        for server in reversed(self.servers):
            server.shutdown()
            server.server_close()
        for thread in reversed(self.threads):
            thread.join(timeout=5)
        self.servers.clear()
        self.threads.clear()
        self.servers_by_service.clear()


def _internal_container_ip(service: str, network_name: str, environment: dict[str, str]) -> str:
    network_result = _run(
        ["docker", "network", "inspect", network_name],
        env=environment,
        timeout=15,
        label="Internal Docker network inspection",
    )
    try:
        network_records = json.loads(network_result.stdout)
        network = network_records[0]
        subnets = [ipaddress.ip_network(item["Subnet"], strict=False)
                   for item in network.get("IPAM", {}).get("Config", [])
                   if isinstance(item, dict) and isinstance(item.get("Subnet"), str)]
    except (json.JSONDecodeError, IndexError, KeyError, TypeError, ValueError) as error:
        raise LabError("an internal lab network could not be inspected safely") from error
    if network.get("Internal") is not True or not subnets:
        raise LabError("a lab forwarder target is not on a validated internal network")

    containers_result = _run(
        _compose_command() + ["ps", "--all", "--quiet", service],
        env=environment,
        timeout=15,
        label="Internal lab container lookup",
    )
    container_ids = [line.strip() for line in containers_result.stdout.splitlines() if line.strip()]
    if len(container_ids) != 1:
        raise LabError("a lab forwarder did not resolve to exactly one container")
    container_result = _run(
        ["docker", "inspect", container_ids[0]],
        env=environment,
        timeout=15,
        label="Internal lab container inspection",
    )
    try:
        container_records = json.loads(container_result.stdout)
        address = container_records[0]["NetworkSettings"]["Networks"][network_name]["IPAddress"]
        target_ip = ipaddress.ip_address(address)
    except (json.JSONDecodeError, IndexError, KeyError, TypeError, ValueError) as error:
        raise LabError("a lab forwarder target could not be inspected safely") from error
    if target_ip.version != 4 or not any(target_ip in subnet for subnet in subnets):
        raise LabError("a lab forwarder target is outside its internal Docker subnet")
    return str(target_ip)


def _create_private_network(environment: dict[str, str]) -> None:
    """Create the shared Compose network as an internal, disposable network."""
    name = environment.get("LABON_PRIVATE_NETWORK", "")
    expected_prefix = f"{PROJECT_NAME}_e2e_private_"
    if not re.fullmatch(re.escape(expected_prefix) + r"[0-9a-f]{12}", name):
        raise LabError("private Compose network name is invalid")
    _run(
        ["docker", "network", "create", "--driver", "bridge", "--internal", name],
        env=environment,
        timeout=30,
        label="Private Compose network creation",
    )


def _compose_container_states(environment: dict[str, str]) -> str:
    """Return fixed-shape service states without forwarding arbitrary Docker output."""
    services = REQUIRED_COMPOSE_SERVICES
    try:
        result = _run(
            _compose_command() + ["ps", "--all", "--format", "json"],
            env=environment,
            timeout=30,
            label="Synthetic Compose status",
            check=False,
        )
    except LabError:
        return "unavailable"
    output = result.stdout.strip()
    try:
        records = json.loads(output) if output else []
        if isinstance(records, dict):
            records = [records]
        if not isinstance(records, list):
            return "unavailable"
    except json.JSONDecodeError:
        try:
            records = [json.loads(line) for line in output.splitlines() if line.strip()]
        except json.JSONDecodeError:
            return "unavailable"
    states = []
    for record in records:
        if not isinstance(record, dict):
            continue
        service = record.get("Service")
        if not isinstance(service, str) or service not in services:
            continue
        state = record.get("State")
        health = record.get("Health")
        state = state if isinstance(state, str) and state in {
            "created", "running", "paused", "restarting", "exited", "removing", "dead"
        } else "unknown"
        health = health if isinstance(health, str) and health in {
            "healthy", "unhealthy", "starting"
        } else "none"
        exit_code = record.get("ExitCode")
        exit_suffix = f",exit={exit_code}" if isinstance(exit_code, int) else ""
        states.append(f"{service}:{state},health={health}{exit_suffix}")
    return ";".join(sorted(states)) if states else "no containers reported"


def _safe_diagnostic_excerpt(output: str, secrets_to_redact: list[str]) -> str:
    error_pattern = re.compile(
        r"level=(?:error|fatal)|\b(?:ERROR|FATAL|PANIC)\b|permission denied|failed to|"
        r"error loading|invalid configuration|address already in use|unauthorized|denied|"
        r"not found|manifest unknown|no space|timed out|timeout|error response",
        re.IGNORECASE,
    )
    output_lines = output.splitlines()
    matching_lines = [line for line in output_lines if error_pattern.search(line)]
    # Docker Compose sometimes exits non-zero with a plain status or validation
    # message that does not contain a conventional error marker. In that case,
    # or a service stays running without opening its HTTP port, keep a tiny
    # sanitized tail so CI still has a useful clue.
    tail_lines = [line for line in output_lines if line.strip()][-2:]
    source_lines = list(dict.fromkeys((matching_lines[-2:] if matching_lines else []) + tail_lines))
    if not source_lines:
        source_lines = ["no diagnostic output"]
    lines = []
    for line in source_lines:
        line = re.sub(r"\x1b\[[0-?]*[ -/]*[@-~]", "", line)
        for secret in secrets_to_redact:
            if secret:
                line = line.replace(secret, "[redacted]")
        line = re.sub(r"(?i)\bbearer\s+\S+", "Bearer [redacted]", line)
        line = re.sub(
            r"(?i)\b(password|token|secret|authorization|api[_-]?key|client[_-]?secret)([=:]\s*|\s+)[^\s,;]+",
            r"\1=[redacted]",
            line,
        )
        line = re.sub(r"(?i)(https?://)[^/@\s]+:[^/@\s]+@", r"\1[redacted]@", line)
        line = re.sub(r"(?i)([?&](?:token|key|signature|password)=)[^&\s]+", r"\1[redacted]", line)
        line = re.sub(r"\b[0-9a-fA-F]{32,}\b", "[opaque-id]", line)
        line = re.sub(r"\b[\w.+-]+@[\w.-]+\.[A-Za-z]{2,}\b", "[email]", line)
        lines.append(line[:240])
        if len(lines) == 4:
            break
    return " | ".join(lines) if lines else "no filtered error lines"


def _compose_service_errors(environment: dict[str, str]) -> str:
    redactions = [SEED_ADMIN_EMAIL, SEED_ADMIN_PASSWORD]
    password_file = environment.get("GRAFANA_ADMIN_PASSWORD_FILE")
    if password_file:
        try:
            redactions.append(Path(password_file).read_text(encoding="utf-8").strip())
        except OSError:
            # Sem o arquivo de senha não há o que mascarar; o trecho segue filtrado pelas demais regras.
            pass
    excerpts = []
    for service in ("grafana", "tempo"):
        try:
            result = _run(
                _compose_command() + ["logs", "--no-color", "--tail", "80", service],
                env=environment,
                timeout=30,
                label="Synthetic Compose diagnostic logs",
                check=False,
            )
        except LabError:
            excerpts.append(f"{service}:unavailable")
            continue
        excerpt = _safe_diagnostic_excerpt(result.stdout + "\n" + result.stderr, redactions)
        excerpts.append(f"{service}:{excerpt}")
    return ";".join(excerpts)


def _run(command: list[str], *, env: dict[str, str] | None = None,
         timeout: int = 600, label: str, check: bool = True) -> subprocess.CompletedProcess[str]:
    try:
        result = subprocess.run(
            command,
            cwd=ROOT,
            env=env,
            capture_output=True,
            text=True,
            encoding="utf-8",
            errors="replace",
            timeout=timeout,
            check=False,
        )
    except (OSError, subprocess.TimeoutExpired) as error:
        raise LabError(f"{label} did not complete; raw output was suppressed") from error
    if check and result.returncode != 0:
        message = f"{label} failed with exit code {result.returncode}; raw output was suppressed"
        if label == "Synthetic Compose startup":
            redactions = [SEED_ADMIN_EMAIL, SEED_ADMIN_PASSWORD]
            for key, value in (env or {}).items():
                if re.search(r"PASSWORD|TOKEN|SECRET", key, re.IGNORECASE) and value:
                    redactions.append(value)
            password_file = (env or {}).get("GRAFANA_ADMIN_PASSWORD_FILE")
            if password_file:
                try:
                    redactions.append(Path(password_file).read_text(encoding="utf-8").strip())
                except OSError:
                    # Sem o arquivo de senha não há o que mascarar; o trecho segue filtrado pelas demais regras.
                    pass
            excerpt = _safe_diagnostic_excerpt(result.stdout + "\n" + result.stderr, redactions)
            message += f"; filtered Compose errors: {excerpt}"
        raise LabError(message)
    return result


def _validate_compose_config(config: dict[str, Any]) -> None:
    services = config.get("services")
    if not isinstance(services, dict) or not REQUIRED_COMPOSE_SERVICES <= set(services):
        raise LabError("Compose config is missing a required synthetic lab service")
    for name, service in services.items():
        if service.get("network_mode") or service.get("privileged") is True:
            raise LabError("Compose config violates the isolated lab network contract")
        for port in service.get("ports", []):
            if port.get("host_ip") != "127.0.0.1":
                raise LabError("Compose config publishes a service outside loopback")
    networks = config.get("networks", {})
    if set(networks) != {"e2e_private", "e2e_public", "observability", "observability_backend"}:
        raise LabError("Compose config contains an unexpected network")
    private_network = networks.get("e2e_private", {})
    if private_network.get("external") is not True or private_network.get("internal") is not True:
        raise LabError("synthetic private network must be external and internal")
    if not re.fullmatch(
        re.escape(f"{PROJECT_NAME}_e2e_private_") + r"[0-9a-f]{12}",
        str(private_network.get("name", "")),
    ):
        raise LabError("synthetic private network name is invalid")
    if networks.get("observability_backend", {}).get("external") is not True:
        raise LabError("observability backend network must use the isolated external network")
    for name in ("e2e_public", "observability"):
        if networks.get(name, {}).get("internal") is not True:
            raise LabError("Compose config includes a network with external egress")
    if networks["observability_backend"].get("name") != networks["e2e_private"].get("name"):
        raise LabError("observability collector is not attached to the synthetic private network")
    allowed_service_networks = set(networks)
    for service in services.values():
        attached = service.get("networks")
        if not isinstance(attached, dict) or not attached or not set(attached) <= allowed_service_networks:
            raise LabError("Compose service has an unapproved network attachment")


def _validate_compose_files(environment: dict[str, str]) -> None:
    base_command = _compose_command() + ["--profile", "seed"]
    _run(base_command + ["config", "--quiet"], env=environment, label="Compose config validation")
    rendered = _run(base_command + ["config", "--format", "json"], env=environment,
                    label="Compose contract validation")
    try:
        _validate_compose_config(json.loads(rendered.stdout))
    except (json.JSONDecodeError, TypeError, AttributeError) as error:
        raise LabError("Compose contract could not be inspected; raw config was suppressed") from error


def _loopback_request(url: str, *, auth: tuple[str, str] | None = None,
                      expected_statuses: tuple[int, ...] = (200,), timeout: int = 10) -> tuple[int, bytes, Any]:
    parsed = urllib.parse.urlparse(url)
    if parsed.scheme != "http" or parsed.hostname != "127.0.0.1" or parsed.username or parsed.password:
        raise LabError("refusing a request that is not limited to loopback")
    request = urllib.request.Request(url, method="GET")
    if _is_backend_url(parsed):
        request.add_header("Host", BACKEND_PUBLIC_HOST)
    if auth is not None:
        credentials = base64.b64encode(f"{auth[0]}:{auth[1]}".encode("utf-8")).decode("ascii")
        request.add_header("Authorization", f"Basic {credentials}")
    # Requests are restricted to loopback; never route them through an ambient
    # HTTP proxy, which can turn a local readiness probe into an external call.
    opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), _NoRedirectHandler())
    try:
        with opener.open(request, timeout=timeout) as response:
            status = response.status
            body = response.read(2_000_000)
            headers = response.headers
    except urllib.error.HTTPError as error:
        status = error.code
        body = error.read(2_000_000)
        headers = error.headers
    except (urllib.error.URLError, TimeoutError, OSError) as error:
        reason = error.reason if isinstance(error, urllib.error.URLError) else error
        if isinstance(reason, ConnectionRefusedError):
            message = "a loopback lab service refused the connection"
        elif isinstance(reason, TimeoutError):
            message = "a loopback lab service request timed out"
        else:
            message = "a loopback lab service did not respond"
        raise LabError(message) from error
    if status not in expected_statuses:
        raise LabError(f"a loopback lab service returned unexpected status {status}")
    return status, body, headers


def _is_backend_url(parsed: urllib.parse.ParseResult) -> bool:
    return parsed.port == urllib.parse.urlparse(E2E_BASE_URL).port


class _ServiceClient:
    """Shared loopback HTTP client for Prometheus, Tempo, Loki and Grafana."""

    def __init__(self, base_url: str, *, auth: tuple[str, str] | None = None):
        self.base_url = base_url
        self.auth = auth

    def get(self, path: str, params: dict[str, Any] | None = None, *,
            expected_statuses: tuple[int, ...] = (200,), timeout: int = 10) -> tuple[int, bytes, Any]:
        url = f"{self.base_url}{path}"
        if params:
            url += f"?{urllib.parse.urlencode(params)}"
        return _loopback_request(url, auth=self.auth, expected_statuses=expected_statuses,
                                 timeout=timeout)

    def json(self, path: str, params: dict[str, Any] | None = None) -> Any:
        _, body, _ = self.get(path, params)
        try:
            data = json.loads(body)
        except (json.JSONDecodeError, UnicodeDecodeError) as error:
            raise LabError("a loopback lab service returned invalid JSON") from error
        if not isinstance(data, (dict, list)):
            raise LabError("a loopback lab service returned an unexpected response")
        return data


PROMETHEUS = _ServiceClient(PROMETHEUS_URL)
TEMPO = _ServiceClient(TEMPO_URL)
LOKI = _ServiceClient(LOKI_URL)


class _NoRedirectHandler(urllib.request.HTTPRedirectHandler):
    def redirect_request(self, request, response, code, message, headers, new_url):
        return None


def _wait_for_http(
    url: str,
    *,
    service: str,
    auth: tuple[str, str] | None = None,
    timeout_seconds: int = 120,
) -> None:
    deadline = time.monotonic() + timeout_seconds
    last_failure = "no response yet"
    while time.monotonic() < deadline:
        try:
            _loopback_request(url, auth=auth, timeout=5)
            return
        except LabError as error:
            last_failure = str(error)
            time.sleep(3)
    raise LabError(
        f"{service} at {url} did not become ready within {timeout_seconds} seconds; "
        f"last check: {last_failure}"
    )


def _prometheus_query(query: str) -> list[dict[str, Any]]:
    data = PROMETHEUS.json("/api/v1/query", {"query": query})
    if not isinstance(data, dict) or data.get("status") != "success" or not isinstance(data.get("data"), dict):
        raise LabError("Prometheus query failed")
    result = data["data"].get("result")
    if not isinstance(result, list):
        raise LabError("Prometheus returned an unexpected result")
    return result


def _query_value(query: str, *, required: bool = True) -> float | None:
    result = _prometheus_query(query)
    if not result:
        if required:
            raise LabError("a required Prometheus metric was not available")
        return None
    return _sample_value(result[0])


def _sample_value(series: Any) -> float:
    sample = series.get("value") if isinstance(series, dict) else None
    if not isinstance(sample, list) or len(sample) != 2:
        raise LabError("Prometheus returned an invalid metric sample")
    try:
        value = float(sample[1])
    except (TypeError, ValueError) as error:
        raise LabError("Prometheus returned a non-numeric metric sample") from error
    if not math.isfinite(value):
        raise LabError("Prometheus returned a non-finite metric sample")
    return value


def _wait_host_resources(timeout_seconds: int = 120) -> dict[str, float]:
    deadline = time.monotonic() + timeout_seconds
    while time.monotonic() < deadline:
        try:
            up = _query_value('up{job="labon-host"}', required=False)
            if up == 1:
                return {name: _query_value(query) for name, query in HOST_RESOURCE_QUERIES.items()}
        except LabError:
            # Prometheus ainda iniciando; nova tentativa até o prazo, que termina em LabError.
            pass
        time.sleep(3)
    raise LabError("Prometheus did not expose host resource samples")


def _wait_request_count_above(previous: float | None, timeout_seconds: int = 150) -> float:
    deadline = time.monotonic() + timeout_seconds
    while time.monotonic() < deadline:
        current = _query_value(REQUEST_COUNT_QUERY, required=False)
        if current is not None and (previous is None or current > previous):
            return current
        time.sleep(5)
    raise LabError("the request counter did not increase during the load scenario")


def _request_metrics_baseline() -> None:
    """Emit one harmless synthetic request before reading the baseline counter."""
    _loopback_request(f"{E2E_BASE_URL}/api/System/health")


def _grafana_checks(password: str) -> bool:
    _wait_for_http(f"{GRAFANA_URL}/api/health", service="Grafana")
    status, _, _ = _loopback_request(
        f"{GRAFANA_URL}/api/search", expected_statuses=(401, 403))
    if status not in (401, 403):
        raise LabError("anonymous Grafana access was not denied")
    _ServiceClient(GRAFANA_URL, auth=("admin", password)).json("/api/search")
    return True


def _seed_synthetic_data(environment: dict[str, str]) -> None:
    _run(_compose_command() + ["--profile", "seed", "run", "--rm", "--no-deps", "e2e-seed"],
         env=environment, label="Synthetic E2E seed", timeout=180)


def _login_synthetic_admin() -> str:
    payload = json.dumps({"email": SEED_ADMIN_EMAIL, "password": SEED_ADMIN_PASSWORD}).encode("utf-8")
    request = urllib.request.Request(
        f"{E2E_BASE_URL}/api/Auth/login",
        data=payload,
        headers={"Content-Type": "application/json", "Host": BACKEND_PUBLIC_HOST},
        method="POST",
    )
    try:
        opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), _NoRedirectHandler())
        with opener.open(request, timeout=15) as response:
            body = response.read(100_000)
    except (urllib.error.URLError, TimeoutError, OSError) as error:
        raise LabError("synthetic E2E authentication failed") from error
    try:
        result = json.loads(body)
    except (json.JSONDecodeError, UnicodeDecodeError) as error:
        raise LabError("synthetic E2E authentication returned an invalid response") from error
    token = result.get("token") if isinstance(result, dict) else None
    if not isinstance(token, str) or not token or not re.fullmatch(r"[A-Za-z0-9._~+/-]+=*", token):
        raise LabError("synthetic E2E authentication did not return a bearer token")
    if result.get("requiresPasswordChange") is True:
        raise LabError("synthetic E2E account requires a password change")
    return token


def _parse_k6_summary(stdout: str) -> dict[str, float]:
    for line in reversed(stdout.splitlines()):
        try:
            result = json.loads(line)
        except json.JSONDecodeError:
            continue
        keys = {"requests", "p95_ms", "error_rate"}
        if isinstance(result, dict) and set(result) in (keys, keys | {"p99_ms"}):
            if (_finite_number(result["requests"]) and _finite_number(result["p95_ms"])
                    and _finite_number(result["error_rate"])
                    and (result.get("p99_ms") is None or _finite_number(result["p99_ms"]))):
                return {key: result[key] for key in keys}
    raise LabError("k6 did not produce the expected aggregate summary")


def _run_k6(scenario: str, token: str | None) -> dict[str, Any]:
    if scenario not in SCENARIOS:
        raise LabError("unsupported synthetic load scenario")
    scenario_profile = SCENARIO_PROFILES[_report_environment()]
    scenario_started = _utc_now()
    safe_environment = {
        key: os.environ[key]
        for key in ("PATH", "HOME", "LANG", "LC_ALL", "SSL_CERT_FILE", "SSL_CERT_DIR")
        if key in os.environ
    }
    safe_environment.update({
        "BASE_URL": E2E_BASE_URL,
        "SCENARIO": scenario,
        "VUS": str(scenario_profile["vus"]),
        "DURATION_SECONDS": str(scenario_profile["duration_seconds"]),
        "K6_NO_USAGE_REPORT": "true",
    })
    if scenario == "products":
        if not token:
            raise LabError("products scenario requires a synthetic bearer token")
        safe_environment["TOKEN"] = token
    command = ["k6", "run", "--include-system-env-vars", str(ROOT / "infra/testing/load/scenarios.js")]
    result = _run(command, env=safe_environment, timeout=120, label=f"k6 {scenario} scenario")
    summary = _parse_k6_summary(result.stdout)
    if summary["requests"] < 1 or not 0 <= summary["error_rate"] < 0.05:
        raise LabError(f"k6 {scenario} scenario did not meet the load contract")
    return {
        "name": scenario,
        "started_at_utc": scenario_started,
        "finished_at_utc": _utc_now(),
        "vus": scenario_profile["vus"],
        "duration_seconds": scenario_profile["duration_seconds"],
        "requests": int(summary["requests"]),
        "p95_ms": float(summary["p95_ms"]),
        "error_rate": float(summary["error_rate"]),
    }


def _synthetic_trace(environment: dict[str, str]) -> tuple[str, dict[str, Any], bool]:
    trace_log_since = (datetime.now(timezone.utc) - timedelta(seconds=5)).isoformat(timespec="seconds")
    try:
        opener = urllib.request.build_opener(urllib.request.ProxyHandler({}), _NoRedirectHandler())
        health_request = urllib.request.Request(
            f"{E2E_BASE_URL}/api/System/health", headers={"Host": BACKEND_PUBLIC_HOST})
        with opener.open(health_request, timeout=15) as response:
            status = response.status
            trace_id = response.headers.get("X-Correlation-ID", "")
            response.read(1_000_000)
    except (urllib.error.URLError, TimeoutError, OSError) as error:
        raise LabError("synthetic trace request failed") from error
    if status != 200 or not TRACE_ID_PATTERN.fullmatch(trace_id):
        raise LabError("synthetic trace request did not return a valid correlation identifier")

    deadline = time.monotonic() + 120
    trace_summary: dict[str, Any] | None = None
    correlation_found = False
    trace_http_statuses: dict[str, int | str] = {
        "v2": "not_queried",
        "v1": "not_queried",
    }
    trace_json_valid = False
    backend_log_query_ok = False
    backend_correlation_message_seen = False
    trace_paths = (
        ("v2", f"/api/v2/traces/{trace_id}"),
        ("v1", f"/api/traces/{trace_id}"),
    )
    while time.monotonic() < deadline:
        for api_version, trace_path in trace_paths:
            try:
                trace_http_status, trace_payload, _ = TEMPO.get(
                    trace_path,
                    expected_statuses=(200, 404, 500, 502, 503),
                    timeout=10,
                )
            except LabError:
                trace_http_statuses[api_version] = "unavailable"
                trace_json_valid = False
                trace_summary = None
                continue
            trace_http_statuses[api_version] = trace_http_status
            if trace_http_status != 200:
                continue
            try:
                trace_document = json.loads(trace_payload)
                trace_json_valid = True
                trace_summary = _summarize_trace(trace_document, trace_id)
            except (json.JSONDecodeError, UnicodeDecodeError):
                trace_json_valid = False
                trace_summary = None
            if trace_summary:
                break
        logs = _run(_compose_command() + [
            "logs", "--no-color", "--no-log-prefix", "--since", trace_log_since,
            "--tail", "200", "backend",
        ],
                    env=environment, label="backend correlation log query", timeout=20, check=False)
        backend_log_query_ok = logs.returncode == 0
        backend_correlation_message_seen = (
            "API request correlation" in logs.stdout
            or "API request correlation" in logs.stderr
        )
        if backend_log_query_ok:
            correlation_found = trace_id in logs.stdout or trace_id in logs.stderr
        if trace_summary and correlation_found:
            return trace_id, trace_summary, True
        time.sleep(5)
    raise LabError(
        "synthetic trace verification failed "
        f"(trace_found={str(bool(trace_summary)).lower()}, "
        f"log_correlation_found={str(correlation_found).lower()}, "
        f"tempo_v2_http_status={trace_http_statuses['v2']}, "
        f"tempo_v1_http_status={trace_http_statuses['v1']}, "
        f"tempo_json_valid={str(trace_json_valid).lower()}, "
        f"backend_log_query_ok={str(backend_log_query_ok).lower()}, "
        "backend_correlation_message_seen="
        f"{str(backend_correlation_message_seen).lower()})"
    )


def _contains_trace_id(value: Any, trace_id: str) -> bool:
    if isinstance(value, dict):
        for key, item in value.items():
            if isinstance(key, str) and key.lower() in {"traceid", "trace_id"}:
                if _trace_id_matches(item, trace_id):
                    return True
            if _contains_trace_id(item, trace_id):
                return True
        return False
    if isinstance(value, list):
        return any(_contains_trace_id(item, trace_id) for item in value)
    return False


def _trace_id_matches(value: Any, trace_id: str) -> bool:
    if not isinstance(value, str):
        return False
    if re.fullmatch(r"[0-9a-fA-F]{32}", value):
        return value.lower() == trace_id.lower()
    try:
        padding = "=" * (-len(value) % 4)
        decoded = base64.b64decode(value + padding, altchars=b"-_", validate=True)
    except (binascii.Error, ValueError):
        return False
    return len(decoded) == 16 and decoded.hex() == trace_id.lower()


def _summarize_trace(value: Any, trace_id: str) -> dict[str, Any] | None:
    """Return only bounded durations and fixed stage labels for spans in the requested trace."""
    stage_kinds = {"http.request": "server", "application.request": "internal"}
    matching: list[tuple[str, str, float, int, int]] = []
    for span in _iter_trace_spans(value):
        span_trace_id = next((item for key, item in span.items()
                              if isinstance(key, str) and key.lower() in {"traceid", "trace_id"}), None)
        if not _trace_id_matches(span_trace_id, trace_id):
            continue
        name = span.get("name")
        start = _span_timestamp(span, ("startTimeUnixNano", "start_time_unix_nano"))
        end = _span_timestamp(span, ("endTimeUnixNano", "end_time_unix_nano"))
        if start is None or end is None or end <= start:
            continue
        kind = stage_kinds.get(name) if isinstance(name, str) else None
        observed_kind = _span_kind(span.get("kind"))
        if kind and observed_kind == kind:
            matching.append((name, kind, (end - start) / 1_000_000, start, end))
        else:
            matching.append(("", "", 0.0, start, end))
    if not matching:
        return None
    start = min(item[3] for item in matching)
    end = max(item[4] for item in matching)
    stages = [
        {"name": name, "kind": kind, "duration_ms": duration_ms}
        for name, kind, duration_ms, _, _ in matching if name
    ][:16]
    if not stages or end <= start:
        return None
    return {
        "trace_found": True,
        "trace_duration_ms": (end - start) / 1_000_000,
        "trace_span_count": len(matching),
        "trace_stages": stages,
    }


def _iter_trace_spans(value: Any):
    if isinstance(value, dict):
        spans = value.get("spans")
        if isinstance(spans, list):
            for span in spans:
                if isinstance(span, dict):
                    yield span
        for key, item in value.items():
            if key != "spans":
                yield from _iter_trace_spans(item)
    elif isinstance(value, list):
        for item in value:
            yield from _iter_trace_spans(item)


def _span_timestamp(span: dict[str, Any], keys: tuple[str, ...]) -> int | None:
    value = next((span.get(key) for key in keys if key in span), None)
    if isinstance(value, bool):
        return None
    try:
        timestamp = int(value)
    except (TypeError, ValueError, OverflowError):
        return None
    return timestamp if timestamp > 0 else None


def _span_kind(value: Any) -> str | None:
    if isinstance(value, bool):
        return None
    if value in (1, "1", "SPAN_KIND_INTERNAL", "internal"):
        return "internal"
    if value in (2, "2", "SPAN_KIND_SERVER", "server"):
        return "server"
    return None


def _loki_trace_logs(trace_id: str, sensitive_values: list[str], *,
                     timeout_seconds: int = 90) -> int:
    """Count Loki lines for the trace and reject any line that carries sensitive data."""
    if not TRACE_ID_PATTERN.fullmatch(trace_id):
        raise LabError("synthetic trace identifier is invalid")
    query = f'{{service_name="labon-backend"}} | trace_id="{trace_id}"'
    deadline = time.monotonic() + timeout_seconds
    while time.monotonic() < deadline:
        now_ns = time.time_ns()
        try:
            data = LOKI.json("/loki/api/v1/query_range", {
                "query": query,
                "start": now_ns - 3_600_000_000_000,
                "end": now_ns + 60_000_000_000,
                "limit": 100,
                "direction": "backward",
            })
        except LabError:
            data = {}
        lines = _loki_lines(data)
        if lines:
            for line in lines:
                if (SENSITIVE_LOG_PATTERN.search(line)
                        or any(value and value in line for value in sensitive_values)):
                    raise LabError("Loki returned a backend log line with sensitive data")
            return len(lines)
        time.sleep(5)
    raise LabError("Loki returned no backend log line for the synthetic trace")


def _loki_lines(data: Any) -> list[str]:
    result = data.get("data", {}).get("result") if isinstance(data, dict) else None
    lines: list[str] = []
    for stream in result if isinstance(result, list) else []:
        values = stream.get("values") if isinstance(stream, dict) else None
        for entry in values if isinstance(values, list) else []:
            if isinstance(entry, list) and len(entry) >= 2 and isinstance(entry[1], str):
                lines.append(entry[1])
    return lines


def _verify_alert_rules(password: str) -> dict[str, str]:
    """Require the four provisioned rules, loaded from files, through the Grafana API."""
    rules = _ServiceClient(GRAFANA_URL, auth=("admin", password)).json(
        "/api/v1/provisioning/alert-rules")
    by_uid = {rule.get("uid"): rule for rule in rules if isinstance(rule, dict)} \
        if isinstance(rules, list) else {}
    for uid in ALERT_RULE_UIDS:
        rule = by_uid.get(uid)
        if rule is None:
            raise LabError(f"alert rule {uid} was not loaded by Grafana")
        if rule.get("provenance") != "file":
            raise LabError(f"alert rule {uid} was not provisioned from files")
    return {uid: "loaded" for uid in ALERT_RULE_UIDS}


def _wait_httpcheck_value(expected: float, timeout_seconds: int = HTTPCHECK_WAIT_SECONDS) -> None:
    deadline = time.monotonic() + timeout_seconds
    last = "absent"
    while time.monotonic() < deadline:
        series = _prometheus_query(HTTPCHECK_QUERY)
        if len(series) > 1:
            raise LabError("httpcheck_status has more than one series for class 2xx")
        if series:
            value = _sample_value(series[0])
            if value == expected:
                return
            last = f"{value:g}"
        time.sleep(5)
    raise LabError(
        f"httpcheck_status did not reach {expected:g} within {timeout_seconds} seconds "
        f"(last value: {last})")


def _verify_httpcheck_failover(environment: dict[str, str],
                               forwarders: _LoopbackForwarders | None = None) -> None:
    """Require httpcheck 1 with the backend up and 0 within 90 s after it stops; then restart it."""
    _wait_httpcheck_value(1.0)
    _run(_compose_command() + ["stop", "backend"], env=environment, timeout=60,
         label="Backend stop")
    try:
        _wait_httpcheck_value(0.0)
    finally:
        _run(_compose_command() + ["start", "backend"], env=environment, timeout=60,
             label="Backend start")
        if forwarders is not None:
            forwarders.refresh("backend")
        _wait_for_http(f"{E2E_BASE_URL}/health", service="Backend")


def _verify_backend_survives_loki_outage(environment: dict[str, str]) -> None:
    """Stop Loki and require the backend to keep answering 200 (asynchronous log export)."""
    _run(_compose_command() + ["stop", "loki"], env=environment, timeout=60, label="Loki stop")
    for _ in range(3):
        for path in ("/health", "/api/System/health"):
            status, _, _ = _loopback_request(
                f"{E2E_BASE_URL}{path}", expected_statuses=(200, 400, 404, 500, 502, 503), timeout=10)
            if status != 200:
                raise LabError(f"the backend returned status {status} for {path} with Loki stopped")
        time.sleep(2)


def _write_report(report: dict[str, Any]) -> Path:
    validate_report(report)
    report_path = Path(os.environ.get(
        "OBSERVABILITY_LAB_REPORT",
        str(Path(os.environ.get("RUNNER_TEMP", tempfile.gettempdir())) / "observability-load-summary.json"),
    ))
    report_path.parent.mkdir(parents=True, exist_ok=True)
    report_path.write_text(json.dumps(report, indent=2, sort_keys=True) + "\n", encoding="utf-8")
    try:
        report_path.chmod(stat.S_IRUSR | stat.S_IWUSR)
    except OSError:
        # Restringir permissão é melhor esforço (não suportado em alguns sistemas de arquivos).
        pass
    return report_path


def _create_password_file() -> tuple[Path, str]:
    path = Path(os.environ.get(
        "GRAFANA_ADMIN_PASSWORD_FILE",
        str(Path(tempfile.gettempdir()) / f"{PROJECT_NAME}-grafana-password"),
    ))
    path.parent.mkdir(parents=True, exist_ok=True)
    password = secrets.token_urlsafe(36)
    descriptor = os.open(path, os.O_WRONLY | os.O_CREAT | os.O_TRUNC, 0o600)
    with os.fdopen(descriptor, "w", encoding="utf-8") as secret_file:
        secret_file.write(password)
    try:
        # File-backed Compose secrets preserve host permissions in standalone mode.
        # The ephemeral runner's Grafana process runs as UID 472 and must be able to read it.
        path.chmod(stat.S_IRUSR | stat.S_IRGRP | stat.S_IROTH)
    except OSError:
        # Ajuste de permissão é melhor esforço; o Compose falha de forma explícita se o Grafana não ler o segredo.
        pass
    return path, password


def _run_lab() -> Path:
    commit_sha = _commit_sha()
    lab_environment = _report_environment()
    started_at = _utc_now()
    password_path, grafana_password = _create_password_file()
    environment = _compose_environment(password_path)
    lab_started = False
    private_network_created = False
    cleanup_failed = False
    forwarders: _LoopbackForwarders | None = None
    try:
        print("Validating the isolated Compose configuration.")
        _validate_compose_files(environment)
        print("Creating an internal network for the synthetic lab.")
        _create_private_network(environment)
        private_network_created = True
        print("Building and starting the synthetic stack.")
        lab_started = True
        _run(_compose_command() + ["up", "--detach", "--build", "--wait", "--wait-timeout", "300"],
             env=environment, timeout=900, label="Synthetic Compose startup")
        print("Opening loopback-only connections to the isolated containers.")
        forwarders = _LoopbackForwarders(environment)
        forwarders.start()
        print("Seeding synthetic users and products.")
        _seed_synthetic_data(environment)
        _wait_for_http(f"{GRAFANA_URL}/api/health", service="Grafana")
        _wait_for_http(f"{PROMETHEUS_URL}/-/ready", service="Prometheus")
        _wait_for_http(f"{TEMPO_URL}/ready", service="Tempo")
        _wait_for_http(f"{LOKI_URL}/ready", service="Loki")
        grafana_denied = _grafana_checks(grafana_password)
        token = _login_synthetic_admin()
        print("Waiting for baseline request and host metrics.")
        host_before = _wait_host_resources()
        _request_metrics_baseline()
        requests_before = _wait_request_count_above(None)
        scenario_results = []
        print("Running health scenario at 1 VU for 15 seconds.")
        scenario_results.append(_run_k6("health", None))
        requests_after_health = _wait_request_count_above(requests_before)
        host_during = _wait_host_resources()
        print("Running products scenario at 1 VU for 15 seconds.")
        scenario_results.append(_run_k6("products", token))
        requests_after_products = _wait_request_count_above(requests_after_health)
        host_after = _wait_host_resources()
        print("Checking a synthetic trace and its sanitized log correlation.")
        trace_id, trace_summary, log_correlation_found = _synthetic_trace(environment)
        print("Checking the synthetic trace logs in Loki.")
        loki_log_count = _loki_trace_logs(trace_id, [SEED_ADMIN_EMAIL, SEED_ADMIN_PASSWORD, token])
        print("Checking the provisioned alert rules.")
        alert_rules = _verify_alert_rules(grafana_password)
        print("Checking httpcheck before and after stopping the backend.")
        _verify_httpcheck_failover(environment, forwarders)
        print("Checking the backend with Loki stopped.")
        _verify_backend_survives_loki_outage(environment)
        report = {
            "schema_version": 2,
            "commit_sha": commit_sha,
            "started_at_utc": started_at,
            "finished_at_utc": _utc_now(),
            "environment": lab_environment,
            "scenarios": scenario_results,
            "request_metrics": {
                "before": requests_before,
                "after_health": requests_after_health,
                "after_products": requests_after_products,
            },
            "host_resources": {
                "cpu_count": host_before["cpu_count"],
                "load_1m_before": host_before["load_1m"],
                "load_1m_after_health": host_during["load_1m"],
                "load_1m_after_products": host_after["load_1m"],
                "memory_total_bytes": host_before["memory_total_bytes"],
                "memory_available_bytes_before": host_before["memory_available_bytes"],
                "memory_available_bytes_after_health": host_during["memory_available_bytes"],
                "memory_available_bytes_after_products": host_after["memory_available_bytes"],
            },
            "grafana_anonymous_access_denied": grafana_denied,
            "trace_id": trace_id,
            "trace_found": trace_summary["trace_found"],
            "trace_duration_ms": trace_summary["trace_duration_ms"],
            "trace_span_count": trace_summary["trace_span_count"],
            "trace_stages": trace_summary["trace_stages"],
            "log_correlation_found": log_correlation_found,
            "loki_log_count": loki_log_count,
            "alert_rules": alert_rules,
            "httpcheck_dropped_to_zero": True,
            "backend_healthy_with_loki_stopped": True,
            "oci_vm_measurement": LAB_ENVIRONMENTS[lab_environment],
        }
        report_path = _write_report(report)
        print("Sanitized aggregate summary is ready for the CI artifact.")
        return report_path
    except LabError as error:
        if lab_started and "safe container states:" not in str(error):
            states = _compose_container_states(environment)
            logs = _compose_service_errors(environment)
            raise LabError(
                f"{error}; safe container states: {states}; filtered service errors: {logs}"
            ) from error
        raise
    finally:
        if forwarders is not None:
            forwarders.close()
        if lab_started:
            print("Removing the disposable Compose project and its volumes.")
            try:
                _run(_compose_command() + ["down", "--volumes", "--remove-orphans", "--timeout", "30"],
                     env=environment, timeout=90, label="Compose teardown")
            except LabError:
                cleanup_failed = True
        if private_network_created:
            result = _run(
                ["docker", "network", "rm", environment["LABON_PRIVATE_NETWORK"]],
                env=environment,
                timeout=30,
                label="Private Compose network cleanup",
                check=False,
            )
            if result.returncode != 0:
                cleanup_failed = True
        if not cleanup_failed:
            try:
                password_path.unlink(missing_ok=True)
            except OSError:
                cleanup_failed = True
        if cleanup_failed:
            raise LabError("disposable Compose cleanup did not complete")


def main() -> int:
    try:
        _run_lab()
    except LabError as error:
        print(f"Observability load lab failed: {error}", file=sys.stderr)
        return 1
    print("Observability load lab completed successfully.")
    return 0


if __name__ == "__main__":
    raise SystemExit(main())
