from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from tools.validators.markdown import validate_markdown


class MarkdownValidationTests(unittest.TestCase):
    def test_accepts_balanced_fences_and_existing_relative_links(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            (root / "README.md").write_text("# Home\n", encoding="utf-8")
            (root / "guide.md").write_text(
                "[Home](README.md)\n\n\x60\x60\x60python\nprint('ok')\n\x60\x60\x60\n"
                "[External](https://example.com)\n",
                encoding="utf-8",
            )
            self.assertEqual(validate_markdown(root), [])

    def test_reports_unclosed_fence_and_broken_relative_link(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            (root / "guide.md").write_text(
                "[Missing](missing.md)\n\n~~~text\nnot closed\n",
                encoding="utf-8",
            )
            errors = validate_markdown(root)
            self.assertTrue(any("Unclosed Markdown code fence" in error for error in errors))
            self.assertTrue(any("Broken relative Markdown link" in error for error in errors))


if __name__ == "__main__":
    unittest.main()
