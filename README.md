# OnlineGame

A 2D tactical-shooter prototype inspired by Counter-Strike, built with Godot 4.7.2 .NET, C# and .NET 10.

The product direction is Draft. The repository has a minimal Godot scaffold plus an in-progress test-arena prototype. An open PR or draft feature is not merged or verified behavior.

## Requirements
- Godot 4.7.2 .NET.
- .NET SDK 10.0.403 or a later patch in the same feature band.
- Python 3.10+ for repository validation.
- VS Code with C# Dev Kit.
- Git and GitHub.

## First run
1. Clone the repository.
2. Open the folder containing project.godot in Godot 4.7.2 .NET.
3. Allow Godot to import resources and generate C# solution data.
4. Open the same folder in VS Code.
5. Build with dotnet build Game.csproj --configuration Debug.
6. Run from the Godot editor, or use godot --path ..

Do not hard-code a machine-specific Godot installation path in the repository.

## Validation
Run from the repository root:

    py -3 tools/validate_project.py
    godot --headless --editor --path . --quit
    dotnet build Game.csproj --configuration Release
    godot --headless --build-solutions --path . --quit
    godot --headless --path . --quit-after 3

GitHub Actions runs repository validation and Godot/.NET checks. These checks do not replace manual playtesting. See docs/VALIDATION.md and docs/GODOT-TESTING.md.

## Project documents
1. docs/PROJECT-VISION.md — draft product intent and player experience.
2. docs/FEATURE-CATALOG.md — canonical feature inventory and lifecycle.
3. docs/PROJECT-STATUS.md — verified baseline, blockers and next handoff.
4. docs/WORKFLOW.md — context, preview, approval, implementation and integration.
5. docs/PROJECT-MANAGEMENT.md — Issues, epics, priorities and feature tracking.
6. docs/GODOT-DEVELOPMENT.md — naming, C# and scene/resource conventions.
7. docs/NETWORKING.md — host/client setup, Radmin VPN and current multiplayer limitations.
8. docs/QUALITY-GATES.md, docs/VALIDATION.md and docs/GODOT-TESTING.md — quality and evidence requirements.
9. docs/ASSET-PIPELINE.md, docs/RELEASE.md and docs/decisions/README.md.

## Repository map
- .github/: Issue / PR templates and CI.
- assets/: Source art, audio and other assets.
- docs/: Product, workflow, QA, testing, asset and release guidance.
- resources/: Authored Godot resources.
- scenes/: Authored Godot scenes.
- scripts/: C# scripts grouped by feature (`arena/`, `combat/`, `player/`); `Main.cs` remains the composition entry point.
- tests/: Automated tests when deterministic rules or integration boundaries exist.
- tools/: Project-specific validation/build helpers.

## Development protocol
Follow docs/WORKFLOW.md. Keep work gameplay-first, small and observable. Distinguish Draft ideas, merged implementation and behavior verified in Godot. Use MoSCoW to protect prototype scope. The owner authorizes merges.

## AI workflow
- `AGENTS.md` is the AI entry point and guardrail index.
- `docs/WORKFLOW.md` is the single canonical end-to-end workflow for this repository.
- `docs/ai/README.md` maps reusable workflow-kit guidance to OnlineGame's canonical documents.
- When generic kit guidance and a repository-specific document differ, the repository-specific document owns exact policy, commands and project conventions.

## Security
Never commit credentials, tokens, private keys, production data or personal data. See SECURITY.md.
