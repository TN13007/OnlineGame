# ADR 0001 — Host-authoritative multiplayer with Godot high-level networking

- **Status:** Accepted
- **Date:** 2026-12-18
- **Decision owner:** Project owner
- **Related:** Issue #7, NET-01, NET-02, docs/NETWORKING.md

## Context

The prototype targets online matches with up to four players. The host also plays in the match, and friends will connect through a private Radmin VPN network. The project uses Godot 4.7.2 .NET and C#.

The decision has been implemented in PR #8 and merged to main. The Player scene now participates in a host-authoritative ENet session with server-owned spawning and replicated movement/facing.

## Options considered

### Host-authoritative listen server
- Benefits: one source of truth for movement and future combat; no separate server deployment; fits a small friend-playtest prototype.
- Costs / risks: host has an advantage from local simulation; host availability and connection quality affect the session.

### Client-authoritative movement
- Benefits: simpler local responsiveness and less host simulation work.
- Costs / risks: clients can claim arbitrary positions and movement state; conflicts with the owner's authority requirement.

### Dedicated server
- Benefits: neutral simulation host and independent server lifetime.
- Costs / risks: requires deployment and server operation that are unnecessary for the current prototype.

## Decision

Use a host-authoritative listen server. The host is peer 1 and also controls a Player. The server owns Player simulation and decides authoritative transforms.

Use Godot's built-in high-level multiplayer features:
- `ENetMultiplayerPeer` for UDP host/client transport.
- `MultiplayerSpawner` for server-owned Player spawn/despawn replication.
- `MultiplayerSynchronizer` and `SceneReplicationConfig` for authoritative Player position, rotation and spawn properties.
- A small RPC on the stable Main scene node for client movement/facing intent.

Clients send normalized movement intent and desired facing rotation. The server validates those values and applies movement during its physics process. Clients do not submit position or velocity.

The first test session allows one host plus at most three remote clients. Friends connect using the host's Radmin VPN IPv4 address and UDP port 7000.

## Consequences

- The host is the source of truth for movement and facing.
- The server processes every Player, including remote players.
- Player ownership is identified by peer ID; it is not inferred from the old local-test flag.
- The first slice has no client prediction or custom interpolation.
- Network combat, damage, ammo, teams, rounds, matchmaking, authentication and dedicated-server support remain out of scope.
- The current network prototype disables firing because the existing pistol and health paths are local-only.

## Follow-up

PR #8 implemented the initial host-authoritative session and Player replication slice. The owner manually retested host-loss recovery and successful reconnect after restarting the host. Radmin two-machine testing, four-player capacity/fifth-peer rejection, and movement/facing after reconnect remain deferred. Revisit prediction/interpolation only after measuring actual movement feel.
