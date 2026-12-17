# Release Checklist

A release is a verified build of a specific commit, not merely a merged PR.

## Before export

- [ ] Confirm release scope and version.
- [ ] Confirm the target platform and supported Godot/.NET versions.
- [ ] Review open Critical/High bugs and explicitly accept or resolve remaining risks.
- [ ] Confirm CI passed on the release commit.
- [ ] Run the relevant regression and manual acceptance passes.
- [ ] Confirm licenses and attributions for included assets.
- [ ] Update README, project status and release notes.

## Export

- [ ] Install export templates matching the Godot version.
- [ ] Verify export preset settings and required platform SDKs.
- [ ] Export a clean build from the release commit.
- [ ] Launch the exported build on the target platform.
- [ ] Verify startup, core player journey, save/config behavior if present, input and output logs.
- [ ] Archive the build artifact and record its commit/version.

## Publish

- [ ] Create a Git tag.
- [ ] Create a GitHub Release with concise notes and known issues.
- [ ] Attach verified artifacts where appropriate.
- [ ] Record post-release defects and rollback/hotfix decisions.
