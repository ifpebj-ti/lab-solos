import re
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[3]
NOTICE_MD = ROOT / "docs" / "privacidade" / "aviso.md"
NOTICE_TS = ROOT / "frontend" / "src" / "pages" / "privacy" / "privacyNotice.ts"


class PrivacyNoticeContractTests(unittest.TestCase):
    def setUp(self):
        self.markdown = NOTICE_MD.read_text(encoding="utf-8")
        self.assertTrue(NOTICE_TS.is_file(), f"módulo ausente: {NOTICE_TS}")
        self.module = NOTICE_TS.read_text(encoding="utf-8")

    def test_version_matches_markdown(self):
        md_version = re.search(r"^- Versão: (\S+)$", self.markdown, re.M).group(1)
        ts_version = re.search(r"version:\s*'([^']+)'", self.module).group(1)
        self.assertEqual(ts_version, md_version)

    def test_section_titles_match_markdown_headings(self):
        md_titles = re.findall(r"^## (.+)$", self.markdown, re.M)
        ts_titles = re.findall(r"^\s{6}title:\s*'([^']+)'", self.module, re.M)
        self.assertEqual(len(md_titles), 8)
        self.assertEqual(ts_titles, md_titles)

    def test_controller_and_channels_match_markdown(self):
        for text in (
            "Instituto Federal de Pernambuco (IFPE)",
            "controladoria@reitoria.ifpe.edu.br",
            "Dados Pessoais – LGPD",
        ):
            self.assertIn(text, self.markdown)
            self.assertIn(text, self.module)


if __name__ == "__main__":
    unittest.main()
