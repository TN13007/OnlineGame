# OnlineGame

A 2D tactical-shooter prototype inspired by Counter-Strike, built with Godot 4.7.2 .NET, C# and .NET 10.

The product direction is currently a **Draft**. The repository starts from a minimal Godot scaffold; no gameplay, game mode, team size or networking model should be assumed implemented or finalized.

## Requirements

- Godot 4.7.2 .NET (the .NET-enabled editor, not the standard build).
- .NET SDK 10.0.403 or a later patch in the same feature band.
- Visual Studio Code with C# Dev Kit.
- Git and GitHub.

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

GitHub Actions runs the configured core checks. These checks do not replace manual playtesting of input, visuals, timing, collisions, network behavior or gameplay feel.

## Project documents

Read these in order when starting work:

1. [Project Vision](docs/PROJECT-VISION.md) — intended player experience and product boundaries.
2. [Feature Catalog](docs/FEATURE-CATALOG.md) — canonical inventory and lifecycle of game features.
3. [Project Status](docs/PROJECT-STATUS.md) — verified implementation baseline, blockers and next handoff.
4. [Working Workflow](docs/WORKFLOW.md) — context check, preview, review, approval, implementation and integration.
5. [Project Management](docs/PROJECT-MANAGEMENT.md) — Issues, epics, priorities and feature tracking.
6. [Godot Development](docs/GODOT-DEVELOPMENT.md) — C# and Godot conventions.
7. [Godot Testing](docs/GODOT-TESTING.md) and [Quality Gates](docs/QUALITY-GATES.md) — verification and acceptance evidence.
8. [Asset Pipeline](docs/ASSET-PIPELINE.md) and [Release](docs/RELEASE.md) — content and delivery guidance.

## Repository map

- .github/: Issue / PR templates and CI.
- .vscode/: Recommended editor extensions.
- assets/: Source art, audio and other game assets.
- docs/: Product, workflow, QA, testing, asset and release guidance.
- resources/: Authored Godot resources.
- scenes/: Authored Godot scenes.
- scripts/: C# scripts attached to scenes or features.
- tests/: Automated tests when needed.
- tools/: Project-specific validation/build helpers.

## Development protocol

**Context Check → Preview → Risk Review → Smallest Plan → Owner Approval (when required) → Implement → Verify → PR → Owner Review → Merge**

- Gameplay-first: prove a meaningful player experience before expanding architecture or content.
- Keep work small, focused and tied to an observable outcome.
- Distinguish Draft ideas, implemented code and behavior verified in Godot.
- Do not introduce online infrastructure, global managers or abstractions before an accepted feature needs them.
- The project owner reviews and authorizes merges.

## Security

Never commit credentials, access tokens, private keys, production data or personal data. See SECURITY.md.
