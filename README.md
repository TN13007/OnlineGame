# Godot C# Development Template

A reusable starting point for Godot 4.7.2 .NET projects using C# and .NET 10. It combines a runnable minimal Godot project with a lightweight development workflow, AI-agent instructions, project tracking, QA/QC guidance and GitHub automation.

This is a technical and process scaffold. It does not prescribe a gameplay architecture, global managers, event bus, service locator, save system or game-specific domain model.

## Requirements

- Godot 4.7.2 .NET (the .NET-enabled editor, not the standard build).
- .NET SDK 10.0.403 or a later patch in the same feature band.
- Visual Studio Code with C# Dev Kit.
- Git and GitHub.

The project targets net10.0. Godot 4.4 and newer require .NET 8 or later and support newer .NET versions; this template uses .NET 10 to match the selected development environment.

## First run

1. Clone the repository.
2. Open the folder containing project.godot in Godot 4.7.2 .NET.
3. Allow Godot to import project resources and generate C# solution data.
4. Open the same folder in VS Code.
5. Build with `dotnet build Game.csproj --configuration Debug`.
6. Run from the Godot editor, or use `godot --path .`.

If godot is not on PATH, use the full path to the Godot 4.7.2 .NET console executable. Do not hard-code a machine-specific installation path in the repository.

## Validation

Run from the repository root:

```powershell
godot --headless --editor --path . --quit
dotnet build Game.csproj --configuration Release
godot --headless --build-solutions --path . --quit
godot --headless --path . --quit-after 3
```

GitHub Actions runs the core import, build and startup checks. These checks do not replace manual playtesting of input, visuals, timing, collisions or gameplay feel.

## Initialize a new project

1. Rename Game.csproj, assembly and root namespace if needed. Keep names consistent.
2. Update config/name and run/main_scene in project.godot.
3. Replace the starter Main scene and script with the first vertical slice.
4. Replace this README description and document actual setup/run/test commands.
5. Review docs/PROJECT-STATUS.md and create a Product Brief if scope needs to be explicit.
6. Configure GitHub Issues, Projects, labels, milestones and repository rules.
7. Add tests when deterministic logic or important integration boundaries exist.

## Repository map

- .github/: Issue / PR templates and CI.
- .vscode/: Recommended editor extensions.
- assets/: Source art, audio and other game assets.
- docs/: Workflow, QA, testing, asset and release guidance.
- resources/: Authored Godot resources.
- scenes/: Authored Godot scenes.
- scripts/: C# scripts attached to scenes or features.
- tests/: Automated tests when needed.
- tools/: Project-specific validation/build helpers.

Remove unused placeholder directories after initialization. Do not create empty architecture layers to match this diagram.

## Canonical documents

- [Working Workflow](docs/WORKFLOW.md)
- [Project Management](docs/PROJECT-MANAGEMENT.md)
- [Godot Development](docs/GODOT-DEVELOPMENT.md)
- [Godot Testing](docs/GODOT-TESTING.md)
- [Quality Gates](docs/QUALITY-GATES.md)
- [Asset Pipeline](docs/ASSET-PIPELINE.md)
- [Release](docs/RELEASE.md)
- [Project Status](docs/PROJECT-STATUS.md)

## Security

Never commit credentials, access tokens, private keys, production data or personal data. See SECURITY.md.
