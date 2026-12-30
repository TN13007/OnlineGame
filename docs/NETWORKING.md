# Multiplayer Setup and Test Guide

This document owns host/client setup, observable network behavior and multiplayer test procedures. Detailed system ownership and cleanup ordering belong to [SYSTEM-LIFECYCLE.md](SYSTEM-LIFECYCLE.md). Current unresolved incidents belong to [SESSION-LOG.md](SESSION-LOG.md); the pre-reconnect lifecycle audit is preserved in [history/2026-12.md](history/2026-12.md).

This is a private friend-playtest prototype, not a production deployment or public matchmaking guide.

## Requirements and connection setup

- Godot 4.7.2 .NET and the repository .NET SDK.
- Host UDP port **7000** allowed through the host firewall.
- For remote testing, all machines join the same Radmin VPN network.

**Host**
1. Start the project and press **Host (UDP 7000)**.
2. For remote play, share the host's Radmin VPN IPv4 address.
3. Keep the host game running while clients connect.

**Client**
1. Start the same project build.
2. Enter the host address and press **Join**.
3. Choose Player or Spectator when prompted.
4. For two local instances, use `127.0.0.1`; for separate machines, use the host's Radmin VPN IPv4 address.

Press **Disconnect** to leave. A host disconnect ends the authoritative room for everyone.

## Application capacity is not test coverage

The integrated room accepts at most **18 participants total**, including the host:
- **12 Player slots:** 6 per team.
- **6 Spectator slots.**
- ENet accepts up to 17 remote clients; room rules enforce the Player/Spectator limits.

These are application limits visible in integrated code, not verified real-world capacity. The owner manually accepted a **1v1 Host/Client** Match/Round session on 2026-12-22: the supplied log shows phase replication and a 7–2 Match result; the owner also confirmed real shooting and physical side switching. The exact build SHA and network topology were not included in that log. The automated PR #36 scenario also uses one host + one client. There is still no recorded acceptance proving four simultaneous Players, Radmin/separate-machine behavior or the full 12 Player + 6 Spectator limit. Do not describe configured capacity as tested capacity.

## Current network behavior

- ENet carries high-level multiplayer traffic over UDP. The host owns and simulates every Player node.
- Server-created/despawned Players replicate through `MultiplayerSpawner`; authoritative position and rotation replicate through each Player's `MultiplayerSynchronizer`. The Host starts each synchronizer with public visibility disabled, opens the owner's own Character before spawn, and updates per-recipient visibility using the scene-configured `RefreshIntervalSeconds` (currently 0.1 seconds). Living Players observe from their own aim; eliminated Players use a Host-validated living teammate target; Spectators use a Host-validated living Player target. Teammates remain replicated regardless of FoV, while opponents replicate only when their collision bounds intersect the observer's map-profile Vision polygon and are not behind an occluder. The same visibility policy also controls the Host's local Player presentation without changing server simulation or remote replication. When visibility returns, MultiplayerSpawner sends the current Character state again. Local Vision remains a presentation layer; the Host coordinator reuses the map profile, existing occluders and polygon calculator. This filters Player spawn/transform replication only: other RPCs, snapshots or future data channels must be reviewed separately and may still disclose information.
- Clients send movement direction and desired facing. The server validates ownership/input and applies movement. Movement uses unreliable-ordered delivery; stale input stops movement. There is no client movement prediction or custom interpolation.
- Clients submit shot intent. The server resolves cooldown, raycast, hit and damage. Local presentation can be predicted; accepted shot results and HP remain authoritative.
- A client that loses the host clears its local replicated session and retries the same address. Each attempt times out after 10 seconds; retry delay starts near 1 second, doubles to a 15-second cap and receives ±20% jitter. Retries continue until success or **Cancel**.
- A Player disconnecting during Match reserves Team/Slot for 30 seconds. MatchCharacterManager sets `PlayerControlBinding.IsOwnerConnected=false` and clears pending movement; the same Character remains at its current position, alive and vulnerable. Connection state does not mutate Character Domain health/life state.
- The Host MatchCharacterManager owns exactly one Character per non-Forfeited MatchPlayerId. PeerId is only a derived routing index; clients register replicated Character nodes and reindex them when `PlayerControlBinding.OwnerPeerId` changes.
- The host MatchController keeps one internal, match-scoped MatchPlayerId per Player in a frozen MatchRoster. Team/Slot are copied at Match start; reconnect changes only the current PeerId binding after Room validates the reservation. MatchPlayerId and ResumeToken are not part of RoomSnapshot.
- MatchEconomyRuntime is created on successful Match commit and owns independent $800 wallets keyed by MatchPlayerId. Wallets survive Character reset/death/reconnect but are cleared at Match end/session reset. MatchEconomyNetwork sends a reliable private balance only to the owning current PeerId; wallet values are not in RoomSnapshot or Player MultiplayerSynchronizer state.
- Round elimination is host-authoritative and keyed by MatchPlayerId. Character Domain owns alive/dead state; adapters hide presentation and disable collision when depleted, but the node is not freed. A connected eliminated Player keeps `IsOwnerConnected=true` while Domain rejects actions. Prepare restores the same Character instance, including for disconnected reservations; offline Characters stay `IsOwnerConnected=false` and vulnerable.
- A valid resume rebinds the existing MatchPlayer and Character to the new PeerId and sets `IsOwnerConnected=true`, even if the Player remains eliminated; Domain life state still blocks gameplay actions until Prepare. At expiry, Room removes the reservation/token, Match marks terminal Forfeit, Round records current elimination and reevaluates Combat, and the Character manager releases that Character immediately. Match end releases all remaining Characters.
- A new Player cannot join after Match starts. A late joiner may join as Spectator if capacity permits. A valid unexpired Player reservation can reclaim its original Player role.

## Automated test coverage

Run from the repository root:

```powershell
godot --headless --path . res://scenes/tests/network_session_lifecycle_test.tscn
python tools/run_multiplayer_e2e.py
```

- `NetworkSessionLifecycleTest` exercises transactional Match-start rollback, MatchCharacterManager PeerId reindex, same-node elimination/Prepare restoration, terminal Forfeit release and idempotent cleanup.
- `NetworkPeerIntegrationTest` launches two independent Godot processes over loopback ENet. It verifies the offline-death and connected-death reconnect journeys, private $800 starting balance, Host-confirmed Pistol kill + Team payouts, and wallet preservation after both reconnects.
- The scripted eliminations use the production health, MatchPlayerId, lethal DamageInfo attribution, Round, Economy settlement, Character manager and owner-only balance RPC paths. They do not simulate actual weapon input, Bomb interaction or game feel.
- The test continues the first-to-7 Match after both warm-up journeys, preserving side-rotation and final Character cleanup assertions.
- Both processes run on one CI machine. This does not establish Radmin/two-machine networking, packet-loss behavior, four-player play or full room capacity.
- CI runs repository validation, Python validator tests, Godot import, .NET build, solution generation, main-scene smoke, lifecycle integration, separate-process E2E and rendered UI smoke. CI evidence is not full manual acceptance.

## Manual multiplayer procedure

Record the exact commit/build, machine count, network, steps, observed result and logs.

1. **Local two-instance baseline:** start one host and one client with `127.0.0.1`; verify one Player per participant and that each peer controls only its own Player.
2. **Lobby/roles:** test Player and Spectator join, role change, lineup/configuration locks, Match start/end, late Spectator join and follow/previous/next camera behavior.
3. **Four-player play:** test four independent human Players. This is separate from the configured 12 Player limit; current evidence establishes neither four-player nor full-capacity acceptance.
4. **Full room capacity:** test all 12 Player slots and 6 Spectator slots, then verify excess Player/Spectator requests are rejected without corrupting the room.
5. **Reconnect:** test host loss/restart, Cancel during backoff and active retry, 5s/29s Player resume, exact 30s expiry, pending resume race, repeated reconnect and absence of duplicate/stale Player ownership.
6. **Physical network:** repeat on separate machines over Radmin VPN; verify firewall/UDP 7000 and record connection stability.
7. **Round loop:** the owner-accepted 1v1 Host/Client path is recorded in SESSION-LOG. Repeat with four independent Players and physical-network conditions; separately assess movement/collision, camera, UI, timing, sound and game feel.

## Combat acceptance checklist

- [ ] Host and remote client can fire; server validates sender and aim.
- [ ] Client predicts muzzle/audio/tracer without resolving damage locally.
- [ ] Other peers see one authoritative shot effect; shooter does not replay predicted effects.
- [ ] Walls block shots; target HP is consistent on every peer.
- [ ] Cooldown and invalid/replayed requests cannot mutate gameplay state.
- [ ] Server elimination hides and disables the Character on every peer while MatchCharacterManager retains the same node for Prepare; Forfeit/Match-end owns despawn.
- [ ] A late joiner receives current HP for existing Players.
- [ ] Reconnect does not preserve stale shot IDs or create duplicate Players.

## Security and limitations

- No lobby browser, matchmaking, account authentication or dedicated server.
- ENet transport is not encrypted. Resume tokens are session-scoped bearer credentials, not account identity.
- The prototype is not hardened against malicious public clients.
- A brief client pause when the host closes the room was reported; reconnect later succeeded, but the pause duration/root cause was not measured. See the current finding in SESSION-LOG.
