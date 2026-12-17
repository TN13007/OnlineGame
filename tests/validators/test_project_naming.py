from pathlib import Path
from tempfile import TemporaryDirectory
import unittest

from tools.validators.project_naming import validate_input_actions, validate_paths


class ProjectNamingTests(unittest.TestCase):
    def test_accepts_valid_authored_paths_and_primary_type(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            scripts = root / "scripts"
            scripts.mkdir()
            (scripts / "PlayerController.cs").write_text(
                "public class PlayerController { }", encoding="utf-8"
            )
            scene_folder = root / "scenes" / "player"
            scene_folder.mkdir(parents=True)
            (scene_folder / "player.tscn").write_text("[gd_scene]", encoding="utf-8")
            self.assertEqual(validate_paths(root), [])

    def test_reports_invalid_directory_and_csharp_names(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            scripts = root / "scripts"
            scripts.mkdir()
            (scripts / "badFolder").mkdir()
            (scripts / "playerController.cs").write_text(
                "public class PlayerController { }", encoding="utf-8"
            )
            errors = validate_paths(root)
            self.assertTrue(any("Directory must use" in error for error in errors))
            self.assertTrue(any("C# filename must use PascalCase" in error for error in errors))
            self.assertTrue(any("must match a declared type" in error for error in errors))

    def test_reports_invalid_input_action_name(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            root = Path(temporary_directory)
            (root / "project.godot").write_text(
                "[input]\nmove-left={}\nmove_right={}\n", encoding="utf-8"
            )
            errors = validate_input_actions(root)
            self.assertEqual(len(errors), 1)
            self.assertIn("move-left", errors[0])

    def test_reports_missing_project_file(self) -> None:
        with TemporaryDirectory() as temporary_directory:
            errors = validate_input_actions(Path(temporary_directory))
            self.assertEqual(errors, ["Missing project.godot"])


if __name__ == "__main__":
    unittest.main()
