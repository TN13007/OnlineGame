from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from tools.validators.scenes import validate_scenes


class SceneValidationTests(unittest.TestCase):
    def test_accepts_existing_reference_and_pascal_case_nodes(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            scripts = root / "scripts"
            scripts.mkdir()
            (scripts / "Player.cs").write_text("", encoding="utf-8")
            scenes = root / "scenes"
            scenes.mkdir()
            (scenes / "test.tscn").write_text(
                '[ext_resource type="Script" path="res://scripts/Player.cs" id="1"]\n'
                '[node name="Player" type="Node2D"]\n',
                encoding="utf-8",
            )
            self.assertEqual(validate_scenes(root), [])

    def test_reports_missing_reference_and_invalid_node_name(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            scenes = root / "scenes"
            scenes.mkdir()
            (scenes / "test.tscn").write_text(
                '[ext_resource type="Script" path="res://scripts/Missing.cs" id="1"]\n'
                '[node name="bad-node" type="Node2D"]\n',
                encoding="utf-8",
            )
            errors = validate_scenes(root)
            self.assertTrue(any("Missing res:// reference" in error for error in errors))
            self.assertTrue(any("bad-node" in error for error in errors))


if __name__ == "__main__":
    unittest.main()
