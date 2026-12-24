# ADR 0002 — Server-authoritative combat with client-side presentation prediction

- **Status:** Accepted
- **Date:** 2026-12-18
- **Decision owner:** Project owner
- **Related:** Issue #10, NET-03, docs/NETWORKING.md, ADR 0001

## Context

The project already uses a host-authoritative ENet listen server for Player ownership and movement. The local pistol previously combined cooldown, spread, raycast, damage and transient visual/audio effects in one script. It also applied damage locally, which cannot be trusted in multiplayer.

Combat therefore needs a clear authority boundary without replacing Godot's networking stack or creating a parallel framework.

## Options considered

### Client-authoritative hit and damage
- Benefits: low apparent latency and less server work.
- Costs: clients can forge targets, hit results and damage; rejected because gameplay-critical state must have one authority.

### Fully server-rendered weapon effects
- Benefits: one source of truth for every effect.
- Costs: muzzle/audio feedback waits for network round-trip; unnecessary bandwidth if transient effects are streamed as state.

### Server-authoritative simulation with client-side presentation prediction
- Benefits: server owns gameplay outcomes; shooter gets immediate local feedback; effects are events rather than per-frame network state.
- Costs: predicted effects may need reconciliation; server raycasts use current server positions, so high latency can produce apparent misses without lag compensation.

## Decision

Keep Godot High-level Multiplayer and the existing host-authoritative listen server.

- Client sends only a monotonically increasing shot ID and requested aim angle.
- Server identifies the sender from the RPC, resolves that peer's registered Player, validates the request and alive/cooldown state, and derives origin from its own Player scene.
- Server owns the selected weapon, weapon cooldown, spread, raycast, hit detection, damage, HP and elimination.
- The client sends only shot ID and aim angle; it never supplies a weapon ID. Host resolves the shot using the firearm currently selected in the authoritative Player Inventory.
- Client predicts muzzle flash, audio and a provisional tracer. It never decides hit or damage.
- Server broadcasts accepted shot results. The shooter reconciles the predicted tracer; other peers render the confirmed shot and impact.
- Player HP is synchronized as state through the existing MultiplayerSynchronizer, not streamed through a custom per-frame RPC.
- Server removes depleted Players; MultiplayerSpawner propagates despawn.
- Combat RPC routing lives in a focused CombatNetwork node. Main injects its existing Player lookup; the combat node does not duplicate the registry.
- WeaponPresentation owns only transient visual/audio behavior. Each HitscanWeapon instance owns its configured authoritative weapon simulation. PlayerInventory owns item membership/selection, not weapon rules or Bomb objective state.

Use reliable delivery for discrete shot requests/results. Keep existing unreliable-ordered movement input unchanged. Do not synchronize particles or tracer animation frame by frame.

## Consequences

- Server is the only authority that can produce a gameplay hit or change HP.
- The client can show immediate feedback without waiting for the server.
- Reliable combat events are sent once per shot; HP is sent only when it changes.
- Late-join health state depends on the Player synchronizer's spawn snapshot and must be verified.
- Lag compensation/server rewind, predicted damage, rollback, ammo/reload and public-client security hardening are out of scope until evidence justifies them.
- The decision is implemented on Issue #10's working branch; implementation/CI/manual acceptance evidence is tracked separately from this accepted design.
