import json
from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from tools.validators.github_metadata import validate_github_metadata


class GithubMetadataTests(unittest.TestCase):
    def test_accepts_issue_branch_on_push(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            errors = validate_github_metadata(
                Path(temporary_directory),
                {
                    "GITHUB_EVENT_NAME": "push",
                    "GITHUB_REF_NAME": "feat/7-add-validation-tests",
                },
            )
            self.assertEqual(errors, [])

    def test_accepts_docs_branch_without_issue_on_push(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            errors = validate_github_metadata(
                Path(temporary_directory),
                {
                    "GITHUB_EVENT_NAME": "push",
                    "GITHUB_REF_NAME": "docs/phase-1-documentation-foundation",
                },
            )
            self.assertEqual(errors, [])

    def test_accepts_docs_branch_with_issue_on_push(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            errors = validate_github_metadata(
                Path(temporary_directory),
                {
                    "GITHUB_EVENT_NAME": "push",
                    "GITHUB_REF_NAME": "docs/34-phase-1-documentation-foundation",
                },
            )
            self.assertEqual(errors, [])

    def test_rejects_non_docs_branch_without_issue_on_push(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            errors = validate_github_metadata(
                Path(temporary_directory),
                {
                    "GITHUB_EVENT_NAME": "push",
                    "GITHUB_REF_NAME": "feat/no-issue",
                },
            )
            self.assertEqual(len(errors), 1)
            self.assertIn("Branch must follow", errors[0])

    def test_rejects_invalid_branch_on_push(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            errors = validate_github_metadata(
                Path(temporary_directory),
                {
                    "GITHUB_EVENT_NAME": "push",
                    "GITHUB_REF_NAME": "feature/no-issue",
                },
            )
            self.assertEqual(len(errors), 1)
            self.assertIn("Branch must follow", errors[0])

    def test_validates_pull_request_branch_and_title(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            event_path = root / "event.json"
            event_path.write_text(
                json.dumps({"pull_request": {"title": "Add tests"}}),
                encoding="utf-8",
            )
            errors = validate_github_metadata(
                root,
                {
                    "GITHUB_EVENT_NAME": "pull_request",
                    "GITHUB_HEAD_REF": "feat/7-add-validation-tests",
                    "GITHUB_EVENT_PATH": str(event_path),
                },
            )
            self.assertEqual(len(errors), 1)
            self.assertIn("Conventional Commits", errors[0])

    def test_accepts_docs_branch_without_issue_on_pull_request(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            event_path = root / "event.json"
            event_path.write_text(
                json.dumps({"pull_request": {"title": "docs(workflow): document branch policy"}}),
                encoding="utf-8",
            )
            errors = validate_github_metadata(
                root,
                {
                    "GITHUB_EVENT_NAME": "pull_request",
                    "GITHUB_HEAD_REF": "docs/phase-1-documentation-foundation",
                    "GITHUB_EVENT_PATH": str(event_path),
                },
            )
            self.assertEqual(errors, [])

    def test_allows_default_branch_push(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            errors = validate_github_metadata(
                Path(temporary_directory),
                {"GITHUB_EVENT_NAME": "push", "GITHUB_REF_NAME": "main"},
            )
            self.assertEqual(errors, [])


if __name__ == "__main__":
    unittest.main()
