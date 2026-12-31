from __future__ import annotations

import subprocess
import unittest
from pathlib import Path
from unittest.mock import patch

from tools.run_tests import Step, build_steps, run_steps


class TestRunnerPlanTests(unittest.TestCase):
    def setUp(self) -> None:
        self.root = Path(".")

    def names(self, mode: str, system: str = "Linux") -> list[str]:
        return [
            step.name
            for step in build_steps(
                mode,
                self.root,
                godot="godot-test",
                dotnet="dotnet-test",
                system=system,
                environment={"RUNNER_TEMP": "/tmp/runner"},
            )
        ]

    def test_quick_contains_only_repository_validation(self) -> None:
        self.assertEqual(
            self.names("quick"),
            [
                "Validate repository conventions and references",
                "Test repository validators",
                "Run engine-free Bomb domain tests",
            ],
        )

    def test_logic_runs_in_process_scenes_and_lifecycle_assertions(self) -> None:
        names = self.names("logic")
        self.assertIn("Test visibility polygon occlusion", names)
        self.assertIn("Test Vision module contracts and renderer composition", names)
        self.assertIn("Test production Character Vision integration", names)
        self.assertIn("Test multiplayer host shutdown and port reuse", names)
        self.assertNotIn("Test host-client multiplayer across separate processes", names)
        self.assertNotIn("Capture rendered UI smoke screenshots", names)

    def test_network_runs_real_multiplayer_scenarios(self) -> None:
        names = self.names("network")
        self.assertIn("Test visibility polygon occlusion", names)
        self.assertIn("Test Vision module contracts and renderer composition", names)
        self.assertIn("Test production Character Vision integration", names)
        self.assertIn("Test multiplayer host shutdown and port reuse", names)
        self.assertIn("Test host-client multiplayer across separate processes", names)
        self.assertIn("Test eliminated Player spectating across six processes", names)
        self.assertNotIn("Profile complete Host visibility pipeline at representative and maximum recipient counts", names)

    def test_full_contains_every_existing_ci_check_once(self) -> None:
        names = self.names("full")
        expected = [
            "Validate repository conventions and references",
            "Test repository validators",
            "Run engine-free Bomb domain tests",
            "Import project resources",
            "Build C# project",
            "Generate Godot C# solution",
            "Smoke test main scene",
            "Test visibility polygon occlusion",
            "Test Vision module contracts and renderer composition",
            "Test production Character Vision integration",
            "Profile complete Host visibility pipeline at representative and maximum recipient counts",
            "Test multiplayer host shutdown and port reuse",
            "Test host-client multiplayer across separate processes",
            "Test eliminated Player spectating across six processes",
            "Capture rendered UI smoke screenshots",
            "Capture rendered vision prototype",
            "Capture rendered production Character Vision integration",
        ]
        self.assertEqual(names, expected)
        self.assertEqual(len(names), len(set(names)))

    def test_linux_visual_steps_use_xvfb_and_software_rendering(self) -> None:
        steps = build_steps("full", self.root, "godot", "dotnet", "Linux", {})
        visual = next(step for step in steps if step.name == "Capture rendered UI smoke screenshots")
        self.assertEqual(visual.command[0], "xvfb-run")
        self.assertEqual(visual.env["LIBGL_ALWAYS_SOFTWARE"], "1")

    def test_windows_visual_steps_do_not_require_xvfb(self) -> None:
        steps = build_steps("full", self.root, "godot", "dotnet", "Windows", {})
        visual = next(step for step in steps if step.name == "Capture rendered UI smoke screenshots")
        self.assertEqual(visual.command[0], "godot")
        self.assertNotIn("LIBGL_ALWAYS_SOFTWARE", visual.env)

    def test_full_mode_preserves_long_running_timeouts(self) -> None:
        steps = build_steps("full", self.root, "godot", "dotnet", "Linux", {})
        timeouts = {step.name: step.timeout for step in steps}
        self.assertEqual(timeouts["Test eliminated Player spectating across six processes"], 150)
        self.assertEqual(timeouts["Profile complete Host visibility pipeline at representative and maximum recipient counts"], 120)

    @patch("tools.run_tests.subprocess.run")
    def test_runner_stops_after_first_failed_step(self, run_process) -> None:
        run_process.return_value.returncode = 7
        steps = [
            Step("failing step", ("python", "-c", "raise SystemExit(7)"), 10),
            Step("must not run", ("python", "-c", "pass"), 10),
        ]
        self.assertEqual(run_steps(steps, self.root), 7)
        self.assertEqual(run_process.call_count, 1)

    @patch("tools.run_tests.subprocess.run")
    def test_artifact_environment_is_scoped_to_owning_steps(self, run_process) -> None:
        run_process.return_value.returncode = 0
        with patch.dict(
            "os.environ",
            {
                "ONLINEGAME_PROFILE_COMMIT": "ci-sha",
                "ONLINEGAME_HOST_VISIBILITY_PROFILE_OUTPUT": "/tmp/profile.json",
                "ONLINEGAME_SCREENSHOT_DIR": "/tmp/screenshots",
            },
        ):
            steps = [
                Step("ordinary scene", ("godot",), 10),
                Step("visual scene", ("godot",), 10, {"ONLINEGAME_SCREENSHOT_DIR": "/tmp/visual"}),
                Step("profile scene", ("godot",), 10, {
                    "ONLINEGAME_PROFILE_COMMIT": "profile-sha",
                    "ONLINEGAME_HOST_VISIBILITY_PROFILE_OUTPUT": "/tmp/profile-output.json",
                }),
            ]
            self.assertEqual(run_steps(steps, self.root), 0)

        ordinary_env = run_process.call_args_list[0].kwargs["env"]
        visual_env = run_process.call_args_list[1].kwargs["env"]
        profile_env = run_process.call_args_list[2].kwargs["env"]
        for key in ("ONLINEGAME_PROFILE_COMMIT", "ONLINEGAME_HOST_VISIBILITY_PROFILE_OUTPUT", "ONLINEGAME_SCREENSHOT_DIR"):
            self.assertNotIn(key, ordinary_env)
        self.assertEqual(visual_env["ONLINEGAME_SCREENSHOT_DIR"], "/tmp/visual")
        self.assertNotIn("ONLINEGAME_PROFILE_COMMIT", visual_env)
        self.assertEqual(profile_env["ONLINEGAME_PROFILE_COMMIT"], "profile-sha")
        self.assertEqual(profile_env["ONLINEGAME_HOST_VISIBILITY_PROFILE_OUTPUT"], "/tmp/profile-output.json")
        self.assertNotIn("ONLINEGAME_SCREENSHOT_DIR", profile_env)

    @patch("tools.run_tests.subprocess.run", side_effect=subprocess.TimeoutExpired("test", 5))
    def test_runner_reports_timeout_as_failure(self, _run_process) -> None:
        self.assertEqual(run_steps([Step("timed step", ("python",), 5)], self.root), 1)


if __name__ == "__main__":
    unittest.main()
