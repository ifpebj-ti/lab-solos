import subprocess
import sys
import tempfile
import unittest
from pathlib import Path

SCRIPT = Path(__file__).resolve().parents[1] / 'prepare_release_changelog.py'
URL = 'https://github.com/ifpebj-ti/lab-solos/releases/tag/'
BASE = ('# Histórico\n\n## Não publicado\n\n'
        '- Corrigir [#123](https://github.com/example/issues/123) e [PR](https://github.com/example/pull/5).\n'
        '\n## [1.2.2](' + URL + '1.2.2) — 2026-01-01\n\n- Antigo\n')


class PrepareReleaseChangelogTests(unittest.TestCase):
    def run_tool(self, path, version='1.2.3', date='2026-11-30'):
        return subprocess.run([sys.executable, str(SCRIPT), '--changelog', str(path),
                               '--version', version, '--date', date], capture_output=True, text=True)

    def test_moves_entries_preserving_links_history_and_line_endings(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / 'CHANGELOG.md'
            content = BASE.replace('\n', '\r\n').encode('utf-8')
            path.write_bytes(content)
            result = self.run_tool(path)
            self.assertEqual(result.returncode, 0, result.stderr)
            expected = BASE.replace('## Não publicado\n\n', '## Não publicado\n\n## [1.2.3](' + URL + '1.2.3) — 2026-11-30\n\n').replace('\n', '\r\n').encode('utf-8')
            self.assertEqual(path.read_bytes(), expected)
            checker = SCRIPT.with_name('check_release_changelog.py')
            checked = subprocess.run([sys.executable, str(checker), '--changelog', str(path),
                                      '--version', '1.2.3', '--sha', 'review'], capture_output=True, text=True)
            self.assertEqual(checked.returncode, 0, checked.stderr)
            again = self.run_tool(path)
            self.assertNotEqual(again.returncode, 0)
            self.assertEqual(path.read_bytes(), expected)

    def test_invalid_inputs_never_modify_the_file(self):
        scenarios = [
            (BASE, '01.2.3', '2026-11-30'),
            (BASE, '1.2.3', '2026-02-30'),
            (BASE, '1.2.3', '20261130'),
            (BASE.replace('## Não publicado', '## Outra seção'), '1.2.3', '2026-11-30'),
            (BASE.replace('- Corrigir [#123](https://github.com/example/issues/123) e [PR](https://github.com/example/pull/5).', ''), '1.2.3', '2026-11-30'),
            (BASE + '\n## Não publicado\n\n- Outro\n', '1.2.3', '2026-11-30'),
            (BASE + '\n## [1.2.3](' + URL + '1.2.3) — 2026-01-01\n', '1.2.3', '2026-11-30'),
            (BASE + '\n## 1.2.3\n', '1.2.3', '2026-11-30'),
        ]
        for content, version, day in scenarios:
            with self.subTest(content=content, version=version, day=day), tempfile.TemporaryDirectory() as directory:
                path = Path(directory) / 'CHANGELOG.md'
                data = content.encode('utf-8')
                path.write_bytes(data)
                result = self.run_tool(path, version, day)
                self.assertNotEqual(result.returncode, 0, result.stdout)
                self.assertEqual(path.read_bytes(), data)
                self.assertTrue(result.stderr)

    def test_ignores_headings_in_code_fences_and_comments(self):
        with tempfile.TemporaryDirectory() as directory:
            path = Path(directory) / 'CHANGELOG.md'
            path.write_text('''# Histórico\n\n```md\n## Não publicado\n## 1.2.3\n```\n\n<!--\n## Não publicado\n-->\n\n''' + BASE, encoding='utf-8')
            original = path.read_text(encoding='utf-8')
            result = self.run_tool(path)
            self.assertEqual(result.returncode, 0, result.stderr)
            output = path.read_text(encoding='utf-8')
            self.assertIn('```md\n## Não publicado\n## 1.2.3\n```', output)
            self.assertIn('- Corrigir [#123]', output)
            self.assertIn('## [1.2.3](' + URL + '1.2.3)', output)
            self.assertNotEqual(original, output)

    def test_missing_file_fails_with_diagnostic(self):
        with tempfile.TemporaryDirectory() as directory:
            result = self.run_tool(Path(directory) / 'missing.md')
            self.assertNotEqual(result.returncode, 0)
            self.assertTrue(result.stderr)


if __name__ == '__main__':
    unittest.main()
