import json
import subprocess
import unittest
from pathlib import Path

ROOT = Path(__file__).resolve().parents[3]
CONFIG = ROOT / 'infra/testing/load/config.js'


def evaluate(env, operation='configure', metrics=None):
    runner = '''
import fs from 'node:fs';
const source = fs.readFileSync(process.argv[1], 'utf8');
const mod = await import('data:text/javascript;base64,' + Buffer.from(source).toString('base64'));
const data = JSON.parse(process.argv[2]);
try {
  const config = mod.configure(data.env);
  const value = data.operation === 'summary' ? mod.summarize(data.metrics) : config;
  process.stdout.write(JSON.stringify({ok:true, value}));
} catch (error) {
  process.stdout.write(JSON.stringify({ok:false, error:String(error.message)}));
}
'''
    return json.loads(subprocess.run(['node', '--input-type=module', '-e', runner, str(CONFIG),
        json.dumps({'env': env, 'operation': operation, 'metrics': metrics})],
        capture_output=True, text=True, check=True).stdout)


class LoadScenarioContractTests(unittest.TestCase):
    def test_requires_explicit_origin_and_rejects_unsafe_urls(self):
        for url in ['', 'https://user:secret@example.com', 'https://example.com/path',
                    'https://example.com?token=secret', 'http://localhost\\@evil.com',
                    'file:///tmp/x', 'http://localhost:99999', 'http://localhost#secret']:
            with self.subTest(url=url):
                self.assertFalse(evaluate({'BASE_URL': url})['ok'])

    def test_non_local_requires_explicit_authorization(self):
        self.assertFalse(evaluate({'BASE_URL': 'https://example.com'})['ok'])
        self.assertFalse(evaluate({'BASE_URL': 'https://example.com', 'ALLOW_REMOTE': 'true'})['ok'])
        self.assertTrue(evaluate({'BASE_URL': 'https://example.com', 'ALLOW_REMOTE': 'yes'})['ok'])
        for host in ('http://localhost:8080', 'http://127.0.0.1:8080', 'http://[::1]:8080'):
            self.assertTrue(evaluate({'BASE_URL': host})['ok'])

    def test_limits_and_scenarios_are_enforced(self):
        for params in ({'VUS':'0'}, {'VUS':'11'}, {'VUS':'1.1'}, {'DURATION_SECONDS':'14'},
                       {'DURATION_SECONDS':'121'}, {'DURATION_SECONDS':'30s'}, {'SCENARIO':'unknown'},
                       {'SCENARIO':'products'}, {'SCENARIO':'products', 'TOKEN':'bad\nsecret'}):
            with self.subTest(params=params):
                self.assertFalse(evaluate({'BASE_URL':'http://localhost', **params})['ok'])
        result = evaluate({'BASE_URL':'http://localhost', 'SCENARIO':'products', 'TOKEN':'synthetic',
                           'VUS':'10', 'DURATION_SECONDS':'120'})
        self.assertTrue(result['ok'])
        self.assertFalse(evaluate({'BASE_URL':'http://example.com', 'ALLOW_REMOTE':'yes',
                                   'SCENARIO':'products', 'TOKEN':'synthetic'})['ok'])

    def test_summary_only_emits_safe_aggregates(self):
        metrics = {'http_reqs': {'values': {'count': 3}}, 'http_req_duration': {'values': {'p(95)': 42}},
                   'http_req_failed': {'values': {'rate': 0.1}}, 'secret-token': {'values': {'value': 99}}}
        result = evaluate({'BASE_URL':'http://localhost', 'TOKEN':'secret-token'}, 'summary', metrics)
        self.assertTrue(result['ok'])
        self.assertEqual(result['value'], {'requests':3, 'p95_ms':42, 'p99_ms':None, 'error_rate':0.1})
        self.assertNotIn('secret-token', json.dumps(result['value']))

    def test_summary_includes_p99(self):
        metrics = {'http_req_duration': {'values': {'p(95)': 40, 'p(99)': 55}}}
        result = evaluate({'BASE_URL':'http://localhost'}, 'summary', metrics)
        self.assertEqual(result['value']['p99_ms'], 55)

    def test_optional_p95_threshold(self):
        base = {'BASE_URL':'http://localhost'}
        self.assertIsNone(evaluate(base)['value']['p95Ms'])
        self.assertEqual(evaluate({**base, 'P95_MS':'500'})['value']['p95Ms'], 500)
        self.assertFalse(evaluate({**base, 'P95_MS':'0'})['ok'])
        text = (ROOT / 'infra/testing/load/scenarios.js').read_text(encoding='utf-8')
        self.assertIn('latencyThresholds(config)', text)
        self.assertIn('summaryTrendStats: SUMMARY_TREND_STATS', text)

    def test_remote_vus_ceiling(self):
        remote = {'BASE_URL':'https://example.com', 'ALLOW_REMOTE':'yes'}
        self.assertTrue(evaluate({**remote, 'VUS':'5'})['ok'])
        self.assertFalse(evaluate({**remote, 'VUS':'6'})['ok'])
        self.assertTrue(evaluate({'BASE_URL':'http://localhost', 'VUS':'10'})['ok'])

    def test_runtime_uses_get_only_no_redirect_and_error_threshold(self):
        text = (ROOT / 'infra/testing/load/scenarios.js').read_text(encoding='utf-8')
        self.assertIn('http.get(', text)
        self.assertIn('redirects: 0', text)
        self.assertIn('abortOnFail: true', text)
        self.assertNotIn('console.log', text)
        self.assertNotIn('http.post(', text)
        self.assertNotIn('http.batch(', text)

if __name__ == '__main__':
    unittest.main()
