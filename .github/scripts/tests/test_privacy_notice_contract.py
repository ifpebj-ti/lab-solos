import re
import unittest
from pathlib import Path


ROOT = Path(__file__).resolve().parents[3]
NOTICE_MD = ROOT / "docs" / "privacidade" / "aviso.md"
APPROVAL_MD = ROOT / "docs" / "privacidade" / "aprovacao.md"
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

    def test_notice_discloses_it_has_no_controladoria_pronouncement(self):
        for text in (
            "mantido pela equipe do projeto LabOn",
            "ainda não teve manifestação da Controladoria do IFPE",
        ):
            self.assertIn(text, self.markdown)
            self.assertIn(text, self.module)

    def test_notice_has_no_pending_approval_marker(self):
        self.assertNotIn("[PENDENTE]", self.markdown)
        self.assertNotIn("[PENDENTE]", self.module)


class PrivacyApprovalContractTests(unittest.TestCase):
    """RNF-002 e CA-007: o aviso só é publicado com aprovação registrada."""

    def setUp(self):
        self.assertTrue(APPROVAL_MD.is_file(), f"aprovação ausente: {APPROVAL_MD}")
        self.approval = APPROVAL_MD.read_text(encoding="utf-8")
        self.markdown = NOTICE_MD.read_text(encoding="utf-8")

    def field(self, name):
        match = re.search(rf"^- {name}: (.+)$", self.approval, re.M)
        self.assertIsNotNone(match, f"campo ausente na aprovação: {name}")
        return match.group(1).strip()

    def test_required_fields_are_filled(self):
        for name in (
            "Aprovador",
            "Cargo",
            "Data",
            "Versão aprovada",
            "Prazos confirmados",
        ):
            self.assertTrue(self.field(name), f"campo vazio: {name}")
        self.assertRegex(self.field("Data"), r"^\d{4}-\d{2}-\d{2}$")

    def test_approved_version_matches_notice(self):
        notice_version = re.search(r"^- Versão: (\S+)$", self.markdown, re.M).group(1)
        self.assertEqual(self.field("Versão aprovada"), notice_version)

    def test_approval_states_it_does_not_replace_controladoria(self):
        self.assertIn("ainda não teve manifestação da Controladoria do IFPE", self.approval)


if __name__ == "__main__":
    unittest.main()
