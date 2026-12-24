# Architecture Design Guide

This is a short decision guide, not a repository inventory. For implementation, start from the templates below. Read only the companion material relevant to the system being changed.

## Read the smallest relevant set

| Task | Read |
|---|---|
| Design one system | [System Design Template](templates/system-design.md) |
| Connect systems, define ordering or resolve conflicts | [System Composition Template](templates/system-composition.md) |
| Own nodes, timers, subscriptions, callbacks or cross-scene lifetime | [System Lifecycle Template](templates/system-lifecycle.md) |
| Change network boundary, authority or replication | [Networking](NETWORKING.md), only the relevant section |
| Need evidence about an existing repository system | [Architecture Inventory](ARCHITECTURE-INVENTORY.md), only the relevant system/flow |

Do not read the Architecture Inventory just because a task is architectural. Read it only when existing implementation evidence matters.

## Responsibility types

Choose a role by the decision/work owned, not by folder, base class or whether the class stores data in RAM.

| Role | Owns | Typical methods |
|---|---|---|
| **Domain / Rule** | Gameplay facts and valid state transitions | `TryX(command) -> Result`, read-only state |
| **Application / Runtime** | Use-case order, time progression and coordination | `Handle(command)`, optional `Tick(delta)` |
| **Inbound Adapter / Gateway** | External input validation and translation | Input/RPC/physics callback → internal command |
| **Outbound Adapter** | Projection to engine, network or other external boundary | `Apply(result)`, `Publish(snapshot)` |
| **Resource Owner** | Lifetime of nodes, peers, timers, subscriptions and registries | `Initialize()`, `Start()`, `Stop()` only when needed |
| **Presentation** | Visual/audio/UI projection | `Present(snapshot)`, `PlayEffect()`, `StopEffect()` |
| **Composition Root** | Construction, dependency wiring and routing | Constructor/wiring, engine lifecycle callback |
| **Configuration** | Tunable validated values | Data; normally no runtime behavior methods |

A component may combine roles when splitting it adds more coordination than value. State and disposable resources still need one clear owner.

## Design sequence

1. **Name the owner:** write one sentence describing the state or decision this system owns.
2. **Choose its role:** use the table above; use more than one role only when the boundary genuinely needs it.
3. **Declare its contract:** list public methods/events/snapshots with caller, input, output and state changed.
4. **Compose explicitly:** record caller → target method(input) → result/event. Define order and conflict policy only where they affect behavior.
5. **Choose the smallest implementation:** plain C# for deterministic logic; Godot Node/Resource when engine lifecycle, physics, signals, replication or authoring requires it.

## Composition rules

- Commands that need an immediate answer use direct calls and typed results.
- Notifications use typed events with explicit subscribe/unsubscribe ownership.
- Queries read the owner's state through read-only properties or snapshots.
- Engine/network/view effects go through an adapter or output port.
- A coordinator orders collaborating systems; it does not duplicate their rules.
- A shared mutable resource has one final writer. Other systems contribute requests/results; they do not write around the owner.
- Resolve conflicts explicitly: coexistence, priority per channel, composition or rejection. Do not rely on callback order.
- A system interrupted by another system cleans only its own state/resources; it must not clear the winner's output.

## Reuse without forcing sameness

Share a pattern when responsibility, authority, state ownership/lifetime, failure behavior and test boundary are alike. Do not force identical class trees for systems with different lifetimes, engine dependencies, authority or execution needs.

Do not add a universal `ISystem`, default `Tick`, base Effect, global event bus, service locator, runtime manifest or manager unless an actual problem requires it.

## Templates and references

- [System Design Template](templates/system-design.md)
- [System Composition Template](templates/system-composition.md)
- [System Lifecycle Template](templates/system-lifecycle.md)
- [System Lifecycle rules](SYSTEM-LIFECYCLE.md)
- [Architecture Inventory & Evidence](ARCHITECTURE-INVENTORY.md) — optional, code-baseline snapshot only
