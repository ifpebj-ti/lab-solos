from pathlib import Path
import unittest

import yaml


ROOT = Path(__file__).resolve().parents[3]
ALERTING = ROOT / "infra" / "observability" / "grafana" / "provisioning" / "alerting"

EXPECTED = {
    "labon-api-indisponivel": {
        "expr": 'max(httpcheck_status{http_status_class="2xx"})',
        "type": "lt", "threshold": 1, "for": "1m", "noDataState": "Alerting", "execErrState": "Error",
    },
    "labon-taxa-5xx": {
        "expr": 'sum(rate(labon_http_requests_total{http_response_status_code=~"5.."}[5m])) / sum(rate(labon_http_requests_total[5m]))',
        "type": "gt", "threshold": 0.05, "for": "5m", "noDataState": "OK", "execErrState": "Error",
    },
    "labon-latencia-p95": {
        "expr": "histogram_quantile(0.95, sum by (le) (rate(labon_http_duration_seconds_bucket[5m])))",
        "type": "gt", "threshold": 1.5, "for": "10m", "noDataState": "OK", "execErrState": "Error",
    },
    "labon-memoria-host": {
        "expr": "1 - node_memory_MemAvailable_bytes / node_memory_MemTotal_bytes",
        "type": "gt", "threshold": 0.85, "for": "10m", "noDataState": "Alerting", "execErrState": "Error",
    },
}


class ObservabilityAlertsContractTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.alerts = yaml.safe_load((ALERTING / "labon-alerts.yml").read_text(encoding="utf-8"))
        cls.policies = yaml.safe_load((ALERTING / "notification-policies.yml").read_text(encoding="utf-8"))
        cls.groups = cls.alerts["groups"]
        cls.rules = {r["uid"]: r for g in cls.groups for r in g["rules"]}

    def test_schema_folder_and_interval(self):
        self.assertEqual(1, self.alerts["apiVersion"])
        self.assertEqual(1, len(self.groups))
        for group in self.groups:
            self.assertEqual("LabOn", group["folder"])
            self.assertEqual("1m", group["interval"])
            self.assertEqual(1, group["orgId"])

    def test_exactly_the_four_expected_rules(self):
        self.assertEqual(set(EXPECTED), set(self.rules))

    def test_rules_match_techspec_table(self):
        for uid, exp in EXPECTED.items():
            with self.subTest(rule=uid):
                rule = self.rules[uid]
                self.assertEqual(exp["for"], rule["for"])
                self.assertEqual(exp["noDataState"], rule["noDataState"])
                self.assertEqual(exp["execErrState"], rule["execErrState"])
                self.assertEqual("A", rule["data"][0]["refId"])
                query = rule["data"][0]
                self.assertEqual("labon-prometheus", query["datasourceUid"])
                self.assertEqual(exp["expr"], query["model"]["expr"])
                self.assertTrue(query["model"]["instant"])
                conditions = [d for d in rule["data"] if d["datasourceUid"] == "__expr__"]
                thresholds = [d for d in conditions if d["model"]["type"] == "threshold"]
                self.assertEqual(1, len(thresholds))
                evaluator = thresholds[0]["model"]["conditions"][0]["evaluator"]
                self.assertEqual(exp["type"], evaluator["type"])
                self.assertEqual([exp["threshold"]], evaluator["params"])
                self.assertEqual(thresholds[0]["refId"], rule["condition"])

    def test_required_labels_are_present_in_queries(self):
        self.assertIn("httpcheck_status", self.rules["labon-api-indisponivel"]["data"][0]["model"]["expr"])
        self.assertIn("http_response_status_code", self.rules["labon-taxa-5xx"]["data"][0]["model"]["expr"])

    def test_notification_policy_has_no_real_destination(self):
        self.assertEqual(1, self.policies["apiVersion"])
        contact_points = self.policies["contactPoints"]
        self.assertEqual(["labon-sem-envio"], [c["name"] for c in contact_points])
        receivers = contact_points[0]["receivers"]
        self.assertEqual(1, len(receivers))
        self.assertEqual("webhook", receivers[0]["type"])
        self.assertEqual("http://127.0.0.1:9/descartado", receivers[0]["settings"]["url"])
        policy = self.policies["policies"][0]
        self.assertEqual("labon-sem-envio", policy["receiver"])
        self.assertEqual("24h", policy["repeat_interval"])
        serialized = (ALERTING / "notification-policies.yml").read_text(encoding="utf-8")
        active = "\n".join(l for l in serialized.splitlines() if not l.lstrip().startswith("#"))
        self.assertNotIn("grafana-default-email", active)
        self.assertNotIn("email", [r["type"] for r in receivers])


if __name__ == "__main__":
    unittest.main()
