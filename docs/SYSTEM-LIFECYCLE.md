# System Lifecycle Design

This document defines how to design and implement the lifecycle of systems in OnlineGame. It complements the end-to-end process in [WORKFLOW.md](WORKFLOW.md); it does not create a second development workflow.

## When this is required

Create or update a lifecycle design before implementing a meaningful change that introduces or changes:
- A system, scene-level coordinator or long-lived gameplay object.
- Resource ownership, initialization order or shutdown behavior.
- Signal/event subscriptions, timers, tasks, callbacks or other work that can outlive a caller.
- Network sessions, connections, spawned objects or reconnect/disconnect behavior.
- Save/load, scene transitions, pause/resume or other start/stop boundaries.

A small stateless helper or isolated calculation does not need a lifecycle document. Keep the design proportional; do not add lifecycle classes, enums or state machines unless runtime behavior needs them.

## 1. Inventory systems and responsibilities

For each affected system, record:
- **Purpose:** the behavior it owns and the boundary of that responsibility.
- **Runtime owner:** the node/object that creates, starts and disposes it.
- **Owned resources:** nodes, peers, subscriptions, timers, tasks, collections and other resources it must release.
- **External dependencies:** systems/resources it needs, and what it expects from each.
- **Public interactions:** signals, methods, messages and callbacks crossing the boundary.
- **Authority:** which peer/process is allowed to create, mutate or destroy the relevant state.

Avoid duplicate ownership. Every disposable resource must have one clear owner. A system may use a dependency without owning or disposing it.

## 2. Define lifecycle phases

For each relevant system, describe the behavior at these phases:

| Phase | Design question |
|---|---|
| Construct / Initialize | What is allocated or connected? What can fail? |
| Ready | What dependencies and invariants must hold before use? |
| Active | Which events and operations are accepted? |
| Stop / Shutdown | How is new work rejected and in-flight work handled? |
| Cleanup / Disposed | Which resources are released, and who releases them? |

Use only the phases that apply. These are design concepts, not a mandate to implement an enum or a generic lifecycle framework.

State the allowed transitions and invariants. For example, a stopped session must not accept new player spawns; a disposed object must not process callbacks that reference released resources. Specify whether Start/Stop can be called more than once and whether cleanup is idempotent.

## 3. Map dependencies and execution order

Draw or list the dependency graph between systems. For startup, initialize dependencies before dependents. For shutdown, normally stop dependents before disposing the dependencies they use.

Do not apply reverse ordering mechanically. Account for engine-managed behavior such as Godot scene-tree notifications, MultiplayerSpawner/MultiplayerSynchronizer callbacks, queued deletion, signal delivery and peer teardown. Verify the actual engine contract and current call sites before choosing an order.

For each edge, state what the dependent needs and when that dependency becomes valid or invalid. If dependencies form a cycle, resolve the ownership/coordination problem explicitly instead of hiding it with arbitrary initialization order.

## 4. Specify event and failure behavior

For each event crossing a lifecycle boundary, define:
- Who emits it and who handles it.
- Whether it may arrive during initialization or shutdown.
- Whether it may arrive more than once or out of order.
- How stale/late callbacks are ignored safely.
- What happens if initialization partially fails.
- What happens when a dependency disappears unexpectedly.

Include the relevant failure paths: startup failure, normal shutdown, remote disconnect, host/server loss, reconnect, scene exit and repeated start/stop where applicable.

Keep observed failures separate from hypotheses. A possible race or callback-order issue is a conditional risk until logs, source behavior or a reproduction establish it.

## 5. Plan implementation order

Implement in dependency order, not in the order files happen to be listed:
1. Stable data/resource contracts and lowest-level dependencies.
2. Systems that own those dependencies.
3. Coordinators that compose the systems.
4. Player-facing entry points and UI feedback.
5. Failure handling and integration/regression coverage.

This is a planning default, not a requirement to split every step into separate commits. Prefer the smallest coherent change that preserves clear ownership.

## 6. Verify the lifecycle

Choose checks for the actual boundaries changed. Consider:
- Successful initialization and readiness.
- Initialization failure and partial cleanup.
- Events received before Ready or during shutdown.
- Normal stop and cleanup.
- Repeated stop/cleanup.
- Late or duplicate callbacks.
- Disconnect/reconnect and owner loss.
- Scene exit while work or subscriptions are active.
- No leaked peer, node, subscription, timer, task or stale registry entry.

Use unit tests for deterministic state rules, integration tests for collaborating Godot nodes/resources/signals, and manual tests for actual multiplayer/network behavior. Record exact build/commit, reproduction steps, expected and observed results, logs and untested cases in [GODOT-TESTING.md](GODOT-TESTING.md) and [SESSION-LOG.md](SESSION-LOG.md) as appropriate.

## 7. Keep the design current

Update the lifecycle design when implementation changes ownership, dependencies, transitions or failure behavior. The design must describe verified implementation, not an intended architecture that code does not follow.

Use [templates/system-lifecycle.md](templates/system-lifecycle.md) for non-trivial lifecycle work. The completed design may live in an Issue/PR implementation brief or a focused architecture document when it needs to persist beyond the task.
