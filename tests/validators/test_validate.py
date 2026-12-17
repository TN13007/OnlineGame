from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from tools.validators.validate import validate_project


class ValidateProjectTests(unittest.TestCase):
    def test_aggregates_errors_from_independent_checks(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            scripts = root / "scripts"
            scripts.mkdir()
            (scripts / "bad-name.cs").write_text(
                "public class BadName { }", encoding="utf-8"
            )
            (root / "project.godot").write_text(
                "[input]\nmove-left={}\n", encoding="utf-8"
            )
            scenes = root / "scenes"
            scenes.mkdir()
            (scenes / "broken.tscn").write_text(
                '[node name="bad-node" type="Node2D"]\n',
                encoding="utf-8",
            )
            errors = validate_project(root, {})
            self.assertTrue(any("C# filename" in error for error in errors))
            self.assertTrue(any("InputMap action" in error for error in errors))
            self.assertTrue(any("Scene node name" in error for error in errors))


if __name__ == "__main__":
    unittest.main()
