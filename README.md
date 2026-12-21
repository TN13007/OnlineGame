# OnlineGame

A 2D top-down tactical-shooter multiplayer prototype built with Godot 4.7.2 .NET, C# and .NET 10.

## Requirements

- Godot 4.7.2 .NET.
- .NET SDK 10.0.403 or a later patch in the same feature band.
- Python 3.10+ for repository validation.
- VS Code with C# Dev Kit, Git and GitHub.

## First run

1. Clone the repository and open the folder containing `project.godot` in Godot 4.7.2 .NET.
2. Allow Godot to import resources and generate C# solution data.
3. Open the same folder in VS Code.
4. Build: `dotnet build Game.csproj --configuration Debug`.
5. Run from the Godot editor, or use `godot --path .`.

Do not hard-code a machine-specific Godot installation path in the repository.

## Validation

Run from the repository root:

```powershell
py -3 tools/validate_project.py
py -3 -m unittest discover -s tests -v
godot --headless --editor --path . --quit
dotnet build Game.csproj --configuration Release
godot --headless --build-solutions --path . --quit
godot --headless --path . --quit-after 3
```

Multiplayer integration tests and manual acceptance requirements are documented in [VALIDATION.md](docs/VALIDATION.md), [GODOT-TESTING.md](docs/GODOT-TESTING.md) and [NETWORKING.md](docs/NETWORKING.md). Green CI does not replace a multiplayer playtest.

## Project documents

| Topic | Canonical document |
|---|---|
| Integrated baseline, blockers and handoff | [Project status](docs/PROJECT-STATUS.md) |
| Product intent and player journey | [Project vision](docs/PROJECT-VISION.md) |
| Stable feature IDs and lifecycle | [Feature catalog](docs/FEATURE-CATALOG.md) |
| Development process | [Workflow](docs/WORKFLOW.md) |
| Branches, commits and pull requests | [Contributing](CONTRIBUTING.md) |
| Multiplayer setup and behavior | [Networking](docs/NETWORKING.md) |
| System ownership and lifecycle | [System lifecycle](docs/SYSTEM-LIFECYCLE.md) |
| Unresolved findings and session history | [Session log](docs/SESSION-LOG.md) |
| Validation, testing and quality gates | [Validation](docs/VALIDATION.md), [Godot testing](docs/GODOT-TESTING.md), [Quality gates](docs/QUALITY-GATES.md) |
| Assets and releases | [Asset pipeline](docs/ASSET-PIPELINE.md), [Release](docs/RELEASE.md) |

AI instructions start at [AGENTS.md](AGENTS.md).

## Repository map

- `.github/`: Issue/PR templates and CI.
- `assets/`: source art, audio and other assets.
- `docs/`: product, workflow, architecture and QA documentation.
- `resources/`, `scenes/`: authored Godot resources and scenes.
- `scripts/`: C# scripts grouped by feature; `Main.cs` is the composition entry point.
- `tests/`, `tools/`: integration tests and repository validation.

Never commit credentials, tokens, private keys, production data or personal data. See [SECURITY.md](SECURITY.md).
