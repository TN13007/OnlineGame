# Multiplayer test setup

This document describes the current host-authoritative movement prototype. It is not a production deployment or public matchmaking guide.

## Requirements

- Godot 4.7.2 .NET and the repository's .NET SDK.
- Radmin VPN installed on each test machine.
- All test machines joined to the same Radmin VPN network.
- UDP port 7000 allowed through the host machine's firewall.

## Start a session

### Host

1. Start the project and press **Host (UDP 7000)**.
2. Find the host's Radmin VPN IPv4 address in Radmin VPN.
3. Share that address with the other players.
4. Keep the host game running while clients connect.

The host is also player one. The session accepts at most three remote clients, for four players total.

### Client

1. Start the same project build.
2. Enter the host's Radmin VPN IPv4 address in the address field.
3. Press **Join**.
4. Wait for the session status to show a successful connection and for the Player instances to appear.

For two instances on one computer, use `127.0.0.1` as the address. For separate computers, use the host's Radmin VPN IPv4 address, not its ordinary LAN or public address.

### Disconnect

Press **Esc** to release the mouse, then click **Disconnect**. If the host exits, clients return to the disconnected state.

## Current network behavior

- ENet transports high-level multiplayer packets over UDP.
- The host owns and simulates every Player.
- Each client sends movement direction and desired facing rotation to the server.
- The server validates the input and calls `CharacterBody2D.MoveAndSlide()` during physics processing.
- `MultiplayerSpawner` replicates Player creation and removal.
- `MultiplayerSynchronizer` replicates authoritative position and rotation.
- Input packets use unreliable-ordered delivery because each new physics-frame input supersedes the previous one. The server stops movement if a peer's input becomes stale.
- The first version has no client prediction or custom interpolation.

## Current limitations

- The network slice covers connection, spawn, movement and facing only.
- Firing is disabled for networked Players. The existing pistol directly applies local damage and is not server-authoritative yet.
- Health, damage, teams, objectives, rounds and economy are not replicated.
- There is no lobby browser, matchmaking, authentication or dedicated server.
- This friend-playtest setup is not hardened for untrusted public clients.

## Manual acceptance checklist

- [ ] Host can create a session.
- [ ] One client can join using `127.0.0.1` on the same machine.
- [ ] A client on another machine can join using the host's Radmin VPN IPv4 address.
- [ ] Each peer sees exactly one Player per connected peer.
- [ ] Each peer controls only its own Player.
- [ ] The host simulates movement and facing for all Players.
- [ ] A disconnected client is removed from the arena.
- [ ] A fifth peer cannot join the four-player session.

Record the exact build/commit, machines, Radmin network, steps, observed result and evidence in the verification handoff. Do not mark NET-01 or NET-02 Verified until these checks are exercised.
