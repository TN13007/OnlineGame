from __future__ import annotations

import shutil
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from tools.validators.workflow_contract import validate_workflow_contract


REPOSITORY_ROOT = Path(__file__).resolve().parents[2]


class WorkflowContractTests(unittest.TestCase):
    def _copy_contract_documents(self, root: Path) -> None:
        shutil.copyfile(REPOSITORY_ROOT / "AGENTS.md", root / "AGENTS.md")
        github = root / ".github"
        github.mkdir()
        shutil.copyfile(
            REPOSITORY_ROOT / ".github" / "PULL_REQUEST_TEMPLATE.md",
            github / "PULL_REQUEST_TEMPLATE.md",
        )

    def test_accepts_current_workflow_documents(self) -> None:
        self.assertEqual(validate_workflow_contract(REPOSITORY_ROOT), [])

    def test_rejects_non_sequential_stop_trigger_numbers(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            self._copy_contract_documents(root)
            agents = root / "AGENTS.md"
            content = agents.read_text(encoding="utf-8")
            content = content.replace(
                "5. **The implementation would exceed the approved scope.**",
                "6. **The implementation would exceed the approved scope.**",
            )
            agents.write_text(content, encoding="utf-8")

            errors = validate_workflow_contract(root)
            self.assertTrue(any("must be numbered 1 through 5" in error for error in errors))

    def test_rejects_changed_stop_trigger_category(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            self._copy_contract_documents(root)
            agents = root / "AGENTS.md"
            content = agents.read_text(encoding="utf-8")
            content = content.replace(
                "No suitable verification method can be identified",
                "No test has been written",
            )
            agents.write_text(content, encoding="utf-8")

            errors = validate_workflow_contract(root)
            self.assertTrue(any("STOP trigger titles or order" in error for error in errors))

    def test_rejects_missing_design_approval_field(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            self._copy_contract_documents(root)
            template = root / ".github" / "PULL_REQUEST_TEMPLATE.md"
            content = template.read_text(encoding="utf-8")
            content = content.replace(
                "- **Approval evidence:**",
                "- **Decision link:**",
            )
            template.write_text(content, encoding="utf-8")

            errors = validate_workflow_contract(root)
            self.assertTrue(any("Approval evidence:" in error for error in errors))

    def test_rejects_missing_traceability_table_column(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            self._copy_contract_documents(root)
            template = root / ".github" / "PULL_REQUEST_TEMPLATE.md"
            content = template.read_text(encoding="utf-8")
            content = content.replace(
                "| Previous authoritative owner |",
                "| Previous owner |",
            )
            template.write_text(content, encoding="utf-8")

            errors = validate_workflow_contract(root)
            self.assertTrue(any("Previous authoritative owner" in error for error in errors))

    def test_rejects_acceptance_criteria_without_stable_ids(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            self._copy_contract_documents(root)
            template = root / ".github" / "PULL_REQUEST_TEMPLATE.md"
            content = template.read_text(encoding="utf-8")
            content = content.replace(
                "- [ ] AC1: <observable outcome and expected result>",
                "- [ ] <observable outcome and expected result>",
            )
            content = content.replace(
                "- [ ] AC2: <additional outcome, if applicable>",
                "- [ ] <additional outcome, if applicable>",
            )
            template.write_text(content, encoding="utf-8")

            errors = validate_workflow_contract(root)
            self.assertTrue(any("stable AC ID" in error for error in errors))


if __name__ == "__main__":
    unittest.main()
