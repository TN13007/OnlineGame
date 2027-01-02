# Architecture Fitness Analyzer

## Purpose

The Roslyn analyzer enforces the Phase 0 dependency and call-site rules AF01, AF02, AF05 and AF08. It runs during the normal C# compilation of Game.csproj; the separate test project exercises the diagnostics without loading the Godot game runtime.

The existing Python repository validators remain enabled and unchanged. They continue to enforce repository paths, ownership metadata, role markers and PR traceability. The Roslyn analyzer adds symbol-aware checks; it does not replace those validators.

## Type identity

Type identity is **path-first plus explicit legacy-name fallbacks**, not namespace-first.

- Domain source paths come from domain_dependency_scopes in .agent-contract.yaml.
- UI and RPC adapter paths come from the UI subsystem and role_markers.adapter in .agent-contract.yaml.
- Legacy global-namespace types that are not inside a domain folder are recognized by exact type names: CharacterInventory, WorldItemWorld and MatchEconomyRuntime.
- The Shop boundary uses its path when present and the exact adapter names ShopNetwork and ShopPurchaseCoordinator.
- Namespace names are only secondary hints for reference classification when source-path information is unavailable. They never determine the source type's ownership.

The analyzer requires .agent-contract.yaml to be supplied as an AdditionalFile. Missing configuration fails analyzer initialization instead of silently disabling path-based checks.

## Rules

| Rule | Diagnostic | Enforced predicate |
|---|---|---|
| AF01 | OGAF001 | Character domain types, including legacy CharacterInventory, must not reference types owned by the WorldItem path/name scope. |
| AF02 | OGAF002 | WorldItemWorld / WorldItem domain types must not reference CharacterInventory, MatchEconomyRuntime, Shop adapters, or types in the Game.Shop / Game.Economy reference namespaces. |
| AF05 | OGAF005 | Shop adapters must not invoke CharacterInventory.RemoveItem, TryAddInstance, TryAddQuantity or TryRemoveQuantity. |
| AF08 | OGAF008 | Domain types in the configured Character, Match, Round and Bomb scopes, plus the explicit legacy types, must not reference UI or RPC adapter types. |

References are resolved with Roslyn semantic symbols. Type aliases, method symbols, field/property types, parameter types, return types and generic type arguments are inspected. AF05 checks the resolved invocation target and containing type, not the source text.

The four diagnostics are warnings in the analyzer. Game.csproj treats warnings as errors, so a violation blocks the game build and the existing build CI job.

## Tests

Run without importing or loading Godot:

    dotnet test tools/ArchitectureAnalyzers.Tests/ArchitectureAnalyzers.Tests.csproj --configuration Release

The tests cover positive and negative cases for every rule. They specifically include the two previously identified false negatives:

1. A Shop call to CharacterInventory.TryAddQuantity is diagnosed.
2. A global-namespace CharacterInventory reference to ShopViewController is diagnosed.

They also verify that CharacterInventory can reference the Item-domain ItemDefinition without an AF08 diagnostic, and exercise alias resolution for type and call-site references.

## Enforcement boundary and limitations

- AF03 and AF04 are deferred to Phase 1.
- AF06 and AF07 remain runtime invariant tests, not Roslyn rules.
- The analyzer checks statically resolved C# symbols. Reflection, dynamically loaded types, string-based service lookup and runtime ownership violations are outside this Phase 0 boundary.
- Generated code is excluded.
- The analyzer does not change .agent-contract.yaml, gameplay ownership, Inventory, WorldItem, Shop behavior or any network protocol.
