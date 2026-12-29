from __future__ import annotations

import unittest

from tools.select_test_mode import classify_paths


class TestModeSelectionTests(unittest.TestCase):
    def test_documentation_only_selects_quick(self) -> None:
        self.assertEqual(classify_paths(["docs/VALIDATION.md", "README.md"]), "quick")

    def test_validator_only_selects_quick(self) -> None:
        self.assertEqual(classify_paths(["tools/validators/markdown.py", "tests/validators/test_markdown.py"]), "quick")

    def test_vision_boundary_selects_logic(self) -> None:
        self.assertEqual(classify_paths(["Scripts/Vision/VisionCalculator.cs"]), "logic")

    def test_network_boundary_selects_network(self) -> None:
        self.assertEqual(classify_paths(["Scripts/Networking/CombatNetwork.cs"]), "network")

    def test_mixed_changes_choose_strongest_tier(self) -> None:
        self.assertEqual(classify_paths(["docs/README.md", "Scripts/Networking/CombatNetwork.cs"]), "network")
        self.assertEqual(classify_paths(["Scripts/Vision/VisionCalculator.cs", "Game.csproj"]), "full")

    def test_workflow_runner_and_unknown_files_choose_full(self) -> None:
        self.assertEqual(classify_paths([".github/workflows/ci.yml"]), "full")
        self.assertEqual(classify_paths(["tools/run_tests.py"]), "full")
        self.assertEqual(classify_paths(["Scripts/Gameplay/Weapon.cs"]), "full")
        self.assertEqual(classify_paths(["assets/new_asset.png"]), "full")

    def test_empty_changeset_fails_closed_to_full(self) -> None:
        self.assertEqual(classify_paths([]), "full")


if __name__ == "__main__":
    unittest.main()
