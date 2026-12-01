import hashlib
import json
import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

SCRIPT = Path(__file__).resolve().parents[1] / 'check_critical_coverage.py'
SHA = 'a' * 40

class CriticalCoverageTests(unittest.TestCase):
    def setUp(self):
        self.tmp = tempfile.TemporaryDirectory()
        self.addCleanup(self.tmp.cleanup)
        self.root = Path(self.tmp.name)
        for name in ('frontend/src/a.ts', 'backend/LabSolos-Server-DotNet8/Services/A.cs'):
            path = self.root / name
            path.parent.mkdir(parents=True, exist_ok=True)
            path.write_text('source', encoding='utf8')
        self.inv = {'fluxos': [{'id': 'F01'}, {'id': 'F02'}], 'arquivos': [
            {'modulo':'frontend','caminho':'frontend/src/a.ts','fluxos':['F01','F02'], 'testes':['t'], 'justificativa':'x'},
            {'modulo':'backend','caminho':'backend/LabSolos-Server-DotNet8/Services/A.cs','fluxos':['F01'], 'testes':['t'], 'justificativa':'x'}]}
        self.front = {'frontend/src/a.ts': {'branches': {'covered': 90, 'total': 100}}}
        self.back = '<coverage><sources/><packages><package><classes><class filename="backend/LabSolos-Server-DotNet8/Services/A.cs"><lines><line number="1" branch="true" condition-coverage="90% (90/100)" /></lines></class></classes></package></packages></coverage>'
    def run_check(self, *, front=None, back=None, change_identity=None):
        (self.root/'inventory.json').write_text(json.dumps(self.inv), encoding='utf8')
        for name, content in [('front.json', json.dumps(self.front if front is None else front)), ('back.xml', self.back if back is None else back)]:
            data = content.encode('utf8'); (self.root/name).write_bytes(data)
            meta = {'sha':SHA, 'runId':123, 'runAttempt':1, 'sha256':hashlib.sha256(data).hexdigest()}
            if change_identity and name == 'back.xml': meta.update(change_identity)
            (self.root/(name+'.identity.json')).write_text(json.dumps(meta), encoding='utf8')
        return subprocess.run([sys.executable, str(SCRIPT), '--root', str(self.root), '--inventory', str(self.root/'inventory.json'), '--frontend', str(self.root/'front.json'), '--backend', str(self.root/'back.xml'), '--sha', SHA, '--run-id','123','--run-attempt','1'], text=True, capture_output=True)
    def test_exact_threshold_and_shared_flow_not_double_counted(self):
        r=self.run_check(); self.assertEqual(r.returncode,0,r.stderr); out=json.loads(r.stdout)
        self.assertEqual(out['modulos']['frontend']['branches'], {'covered':90,'total':100})
        self.assertEqual(out['fluxos']['F02']['frontend'], {'covered':90,'total':100})
    def test_below_threshold_is_not_rounded_up(self):
        self.front['frontend/src/a.ts']['branches']={'covered':8999,'total':10000}
        self.assertEqual(self.run_check().returncode,1)
    def test_invalid_identity_and_digest_fail_closed(self):
        for change in ({'runAttempt':2},{'sha256':'0'*64},{'sha':'b'*40}):
            with self.subTest(change=change): self.assertEqual(self.run_check(change_identity=change).returncode,2)
    def test_missing_duplicate_zero_and_invalid_counts_fail_closed(self):
        for branches in (None, {'covered':0,'total':0}, {'covered':11,'total':10}, {'covered':True,'total':10}):
            with self.subTest(branches=branches):
                self.front={'frontend/src/a.ts': {'branches':branches}}
                self.assertEqual(self.run_check().returncode,2)
        self.front={'frontend/src/a.ts': {'branches':{'covered':9,'total':10}}}
        self.inv['arquivos'].append(dict(self.inv['arquivos'][0]))
        self.assertEqual(self.run_check().returncode,2)
    def test_xml_duplicate_ambiguous_source_and_malformed_condition_fail_closed(self):
        self.assertEqual(self.run_check(back=self.back.replace('</classes>', '<class filename="backend/LabSolos-Server-DotNet8/Services/A.cs"><lines><line number="1" branch="true" condition-coverage="80% (8/10)" /></lines></class></classes>')).returncode,2)
        self.assertEqual(self.run_check(back=self.back.replace('90% (90/100)','bad')).returncode,2)
        self.assertEqual(self.run_check(back=self.back.replace('90% (90/100)','1% (90/100)')).returncode,2)
        self.assertEqual(self.run_check(back=self.back.replace('branch="true"','branch="false"')).returncode,2)
    def test_missing_coverage_or_unsafe_paths_fail_closed(self):
        self.assertEqual(self.run_check(front={}).returncode,2)
        self.inv['arquivos'][0]['caminho']='frontend/src/../src/a.ts'
        self.assertEqual(self.run_check().returncode,2)

    def test_documented_branchless_backend_file_is_reported_not_applicable(self):
        name = 'backend/LabSolos-Server-DotNet8/Services/ProductStockAlertRule.cs'
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text('product => product.Quantity < product.Minimum;', encoding='utf8')
        self.inv['arquivos'].append({
            'modulo': 'backend',
            'caminho': name,
            'fluxos': ['F01'],
            'testes': ['backend/Tests/Services/ProductStockAlertRuleTests.cs'],
            'justificativa': 'Regra de alerta de estoque.',
            'coberturaRamos': {
                'status': 'nao-aplicavel',
                'justificativa': 'A expressão de comparação não contém decisão de fluxo; Cobertura emite apenas branch=false.'
            }
        })
        back = self.back.replace(
            '</classes>',
            '<class filename="backend/LabSolos-Server-DotNet8/Services/ProductStockAlertRule.cs">'
            '<lines><line number="1" hits="1" branch="false" /></lines></class></classes>'
        )

        result = self.run_check(back=back)

        self.assertEqual(result.returncode, 0, result.stderr)
        output = json.loads(result.stdout)
        self.assertEqual(output['modulos']['backend']['branches'], {'covered': 90, 'total': 100})
        self.assertEqual(
            output['arquivos'][name],
            {'module': 'backend', 'covered': 0, 'total': 0, 'percent': None, 'status': 'nao-aplicavel'},
        )

    def test_branchless_file_requires_explicit_reason_and_must_have_zero_branches(self):
        name = 'backend/LabSolos-Server-DotNet8/Services/ProductStockAlertRule.cs'
        self.inv['arquivos'].append({
            'modulo': 'backend', 'caminho': name, 'fluxos': ['F01'], 'testes': ['t'],
            'justificativa': 'Regra de alerta de estoque.'
        })
        back = self.back.replace(
            '</classes>',
            f'<class filename="{name}"><lines><line number="1" hits="1" branch="false" /></lines></class></classes>'
        )
        self.assertEqual(self.run_check(back=back).returncode, 2)

        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text('expression', encoding='utf8')
        self.inv['arquivos'][-1]['coberturaRamos'] = {
            'status': 'nao-aplicavel', 'justificativa': 'Arquivo sem decisão de fluxo.'
        }
        branchful = back.replace(
            '<line number="1" hits="1" branch="false" />',
            '<line number="1" hits="1" branch="true" condition-coverage="100% (2/2)" />'
        )
        self.assertEqual(self.run_check(back=branchful).returncode, 2)

    def test_branchless_declaration_requires_supported_status_and_reason(self):
        name = 'backend/LabSolos-Server-DotNet8/Services/ProductStockAlertRule.cs'
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text('expression', encoding='utf8')
        item = {
            'modulo': 'backend', 'caminho': name, 'fluxos': ['F01'], 'testes': ['t'],
            'justificativa': 'Regra de alerta de estoque.',
            'coberturaRamos': {'status': 'nao-aplicavel', 'justificativa': 'Sem decisão de fluxo.'}
        }
        self.inv['arquivos'].append(item)
        back = self.back.replace(
            '</classes>',
            f'<class filename="{name}"><lines><line number="1" hits="1" branch="false" /></lines></class></classes>'
        )
        for invalid in (
            {'status': 'nao-aplicavel', 'justificativa': '  '},
            {'status': 'isento', 'justificativa': 'Sem decisão de fluxo.'},
            {'status': 'nao-aplicavel', 'justificativa': 'Sem decisão de fluxo.', 'extra': True},
        ):
            with self.subTest(invalid=invalid):
                item['coberturaRamos'] = invalid
                self.assertEqual(self.run_check(back=back).returncode, 2)

    def test_module_with_only_branchless_files_still_fails_closed(self):
        name = 'backend/LabSolos-Server-DotNet8/Services/ProductStockAlertRule.cs'
        path = self.root / name
        path.parent.mkdir(parents=True, exist_ok=True)
        path.write_text('expression', encoding='utf8')
        rationale = 'Fonte sem decisões de fluxo.'
        for item in self.inv['arquivos']:
            if item['modulo'] == 'backend':
                item['coberturaRamos'] = {'status': 'nao-aplicavel', 'justificativa': rationale}
        self.inv['arquivos'].append({
            'modulo': 'backend', 'caminho': name, 'fluxos': ['F01'], 'testes': ['t'],
            'justificativa': 'Regra de alerta de estoque.',
            'coberturaRamos': {'status': 'nao-aplicavel', 'justificativa': rationale},
        })
        back = (
            '<coverage><sources/><packages><package><classes>'
            '<class filename="backend/LabSolos-Server-DotNet8/Services/A.cs">'
            '<lines><line number="1" hits="1" branch="false" /></lines></class>'
            f'<class filename="{name}"><lines><line number="1" hits="1" branch="false" /></lines></class>'
            '</classes></package></packages></coverage>'
        )

        result = self.run_check(back=back)

        self.assertEqual(result.returncode, 2)
        self.assertIn('zero branch denominator: backend', result.stderr)

if __name__ == '__main__': unittest.main()
