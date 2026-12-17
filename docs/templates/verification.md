# Verification Record

- Commit SHA:
- Branch:
- Environment: OS / Godot / .NET / Python

| Check | Exact command or scenario | Result | Evidence / notes |
|---|---|---|---|
| Static project validation | py -3 tools/validate_project.py | Not run | |
| Validator regression tests | py -3 -m unittest discover -s tests -v | Not run | |
| Godot import | godot --headless --editor --path . --quit | Not run | |
| .NET Release build | dotnet build Game.csproj --configuration Release | Not run | |
| Godot solution generation | godot --headless --build-solutions --path . --quit | Not run | |
| Main-scene smoke | godot --headless --path . --quit-after 3 | Not run | |
| Manual acceptance | Exact playtest steps | Not run | |

Allowed result values: Passed, Failed, Blocked, Skipped, Not run.

## Regression coverage
What nearby player journeys or ownership boundaries were re-tested?

## Remaining gaps
What has not been proven?
