"""Characterize the pre-merge gate for load and observability contracts."""
from __future__ import annotations

import fnmatch
import shlex
import unittest
from pathlib import Path

import yaml

ROOT = Path(__file__).resolve().parents[3]
WORKFLOW = ROOT / '.github/workflows/container-ci.yml'


class ObservabilityCiTests(unittest.TestCase):
    @classmethod
    def setUpClass(cls):
        cls.workflow = yaml.load(WORKFLOW.read_text(encoding='utf-8'), Loader=yaml.BaseLoader)
        cls.jobs = cls.workflow['jobs']
        cls.job = cls.jobs['workflow-quality']

    def test_every_develop_pull_request_runs_before_merge(self):
        trigger = self.workflow['on']['pull_request']
        self.assertIn('develop', trigger['branches'])
        self.assertLessEqual({'opened', 'synchronize', 'reopened'}, set(trigger['types']))
        self.assertNotIn('paths', trigger)
        self.assertNotIn('paths-ignore', trigger)
        self.assertNotIn('if', self.job)
        self.assertNotIn('continue-on-error', self.job)

    def test_contract_discovery_includes_current_and_future_tests(self):
        steps = self.job['steps']
        index = next(i for i, step in enumerate(steps) if step.get('name') == 'Run workflow contract tests')
        step = steps[index]
        self.assertNotIn('if', step)
        self.assertNotIn('continue-on-error', step)
        self.assertNotIn('working-directory', step)
        self.assertEqual(shlex.split(step['run']), ['python', '-m', 'unittest', 'discover', '-s',
                         '.github/scripts/tests', '-p', 'test_*.py', '-v'])
        self.assertTrue((ROOT / '.github/scripts/tests/test_load_scenarios.py').is_file())
        for filename in ('test_load_scenarios.py', 'test_observability_stack.py'):
            with self.subTest(filename=filename):
                self.assertTrue(fnmatch.fnmatchcase(filename, 'test_*.py'))
        for action in ('actions/checkout@', 'actions/setup-python@', 'actions/setup-node@'):
            self.assertTrue(any(s.get('uses', '').startswith(action) for s in steps[:index]), action)

    def test_contract_failure_is_required_by_quality_gate(self):
        gate = self.jobs['quality-gate']
        self.assertIn('workflow-quality', gate['needs'])
        commands = '\n'.join(step.get('run', '') for step in gate['steps'])
        self.assertIn('--required', commands)
        self.assertIn('workflow-quality', commands)
        self.assertIn('--job "workflow-quality=$WORKFLOW_RESULT"', commands)
        result_steps = [s for s in gate['steps'] if 'check_quality_gate.py' in s.get('run', '')]
        self.assertEqual(len(result_steps), 1)
        self.assertEqual(result_steps[0].get('env', {}).get('WORKFLOW_RESULT'),
                         '${{ needs.workflow-quality.result }}')
        self.assertNotIn('continue-on-error', result_steps[0])


if __name__ == '__main__':
    unittest.main()
