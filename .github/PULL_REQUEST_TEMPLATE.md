## Summary

What problem does this PR solve and what outcome does it deliver?

## Related Issues

Closes # / Part of # / Related to #

## Context and decisions

- Current behavior / evidence:
- Player journey:
- Owner decisions or approvals:

## Scope

### In scope
-

### Out of scope
-

## Implementation

Describe scene/script/resource changes, ownership, data flow and important decisions.

## Acceptance criteria

- [ ] Observable behavior is implemented.
- [ ] Failure/boundary behavior is addressed.
- [ ] Resource references and serialized data remain valid.
- [ ] Canonical documentation and feature status are synchronized.

## Verification

| Check | Command / scenario | Result |
|---|---|---|
| Repository validation | python tools/validate_project.py | Not run |
| Validator regression tests | python -m unittest discover -s tests -v | Not run |
| Godot import | godot --headless --editor --path . --quit | Not run |
| C# build | dotnet build Game.csproj --configuration Release | Not run |
| Godot solution build | godot --headless --build-solutions --path . --quit | Not run |
| Runtime smoke | godot --headless --path . --quit-after 3 | Not run |
| Manual playtest | Exact scenario | Not run |

Record the exact PR head SHA and environment. A successful build is not proof of manual acceptance.

## Documentation and assets

- [ ] Canonical docs updated, or reason recorded.
- [ ] Asset provenance/license recorded for new assets.
- [ ] No generated cache, secrets or unrelated files included.

## Risks / limitations

Separate definite bugs, conditional risks and accepted limitations.
-