using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// Issue #19: one Host and five Clients. Clients only join/leave on command and publish what
/// their own process observes; the Host drives eliminations and asserts on those reports.
/// </summary>
public partial class SpectatingE2ETest : Node
{
    private const int ClientCount = 5;
    private const ulong StepTimeoutMilliseconds = 15_000;

    private sealed record Avatar(
        string Name, ulong InstanceId, int Owner, bool Alive, bool OwnerConnected,
        bool CameraEnabled, bool CameraCurrent, bool RegistryResolvesToNode);

    private sealed record Report(
        int Peer, bool Connected, bool Eliminated, int RegistryCount, int ShotRequestCount,
        List<Avatar> Avatars, List<int> RegisteredProbes, int Commands);

    private Node _main = null!;
    private string _directory = string.Empty;
    private PlayerController? _shotObservedPlayer;
    private int _shotRequestCount;

    public override void _Ready()
    {
        Callable.From(Run).CallDeferred();
    }

    private async void Run()
    {
        try
        {
            string role = Argument("--role");
            _directory = Argument("--dir");
            _main = GD.Load<PackedScene>("res://scenes/main.tscn").Instantiate();
            AddChild(_main);
            await NextFrame();

            if (role == "host")
            {
                await RunHost();
            }
            else
            {
                await RunClient(int.Parse(Argument("--index")));
            }

            // Close the session through the UI first, as the Match E2E does, instead of
            // quitting the engine with a live ENet peer.
            Press("CanvasLayer/SessionPanel/Layout/DisconnectButton");
            await NextFrame();

            GD.Print($"PASS: spectating E2E ({role}).");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"Spectating E2E failed: {exception}");
            GetTree().Quit(1);
        }
    }

    private async Task RunClient(int index)
    {
        NetworkConnection connection = _main.GetNode<NetworkConnection>("NetworkConnection");
        RoomLobby lobby = _main.GetNode<RoomLobby>("RoomLobby");
        MatchAvatarManager registry = _main.GetNode<MatchAvatarManager>("MatchAvatarManager");
        PressJoin();

        int commands = 0;
        ulong deadline = Time.GetTicksMsec() + 90_000;
        while (!File.Exists(PathOf("done")))
        {
            if (Time.GetTicksMsec() > deadline)
            {
                throw new TimeoutException("Client never received the done marker.");
            }

            RefreshShotSubscription();
            string command = ReadOrEmpty($"command-{index}-{commands + 1}");
            if (command.Length > 0)
            {
                commands++;
                switch (command)
                {
                    case "leave":
                        LeaveThroughMenu();
                        break;
                    case "join":
                        PressJoin();
                        break;
                    case "press-move":
                        Input.ActionPress("move_down");
                        break;
                    case "release-move":
                        Input.ActionRelease("move_down");
                        break;
                    case "capture-input":
                        PlayerController? inputOwner = SpawnedAvatars()
                            .FirstOrDefault(player => player.ControlBinding.IsLocalOwner);
                        if (inputOwner is null)
                        {
                            throw new InvalidOperationException("No local Player exists for the input-capture probe.");
                        }

                        inputOwner.GetNode<PlayerInputAdapter>("PlayerInput")._UnhandledInput(
                            new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true });
                        break;
                    case "press-fire":
                        PlayerController? localPlayer = SpawnedAvatars()
                            .FirstOrDefault(player => player.ControlBinding.IsLocalOwner);
                        if (localPlayer is null)
                        {
                            throw new InvalidOperationException("No local Player exists for the fire-input probe.");
                        }

                        localPlayer.GetNode<PlayerInputAdapter>("PlayerInput")._UnhandledInput(
                            new InputEventMouseButton { ButtonIndex = MouseButton.Left, Pressed = true });
                        break;
                    default:
                        throw new InvalidOperationException($"Unknown command '{command}'.");
                }
            }

            int peer = connection.IsConnectionEstablished ? Multiplayer.GetUniqueId() : 0;
            List<Avatar> avatars = SpawnedAvatars().Select(player =>
            {
                Camera2D camera = player.GetNode<Camera2D>("LocalView/PlayerCamera");
                int owner = player.ControlBinding.OwnerPeerId;
                return new Avatar(
                    player.Name, player.GetInstanceId(), owner, player.IsAlive,
                    player.ControlBinding.IsOwnerConnected, camera.Enabled,
                    camera.Enabled && camera.IsCurrent(),
                    registry.TryGetByPeerId(owner, out PlayerController? found) && found == player);
            }).ToList();
            List<int> registeredProbes = ReadOrEmpty("probes")
                .Split(',', StringSplitOptions.RemoveEmptyEntries)
                .Select(int.Parse)
                .Where(probe => registry.TryGetByPeerId(probe, out _))
                .ToList();
            Publish($"report-{index}", JsonSerializer.Serialize(new Report(
                peer, peer != 0, peer != 0 && lobby.IsLocalEliminatedPlayer(), registry.AvatarCount,
                _shotRequestCount, avatars, registeredProbes, commands)));
            await ToSignal(GetTree().CreateTimer(0.05), SceneTreeTimer.SignalName.Timeout);
        }
    }

    private async Task RunHost()
    {
        NetworkConnection connection = _main.GetNode<NetworkConnection>("NetworkConnection");
        RoomLobby lobby = _main.GetNode<RoomLobby>("RoomLobby");
        RoundController round = _main.GetNode<RoundController>("RoundController");
        MatchController match = _main.GetNode<MatchController>("MatchController");
        MatchAvatarManager registry = _main.GetNode<MatchAvatarManager>("MatchAvatarManager");

        Press("CanvasLayer/SessionPanel/Layout/HostButton");
        await WaitUntil(() => connection.IsServer && lobby.IsSessionActive, "host startup");
        // The default Room has too few slots: configure 3v3 before any Client starts.
        const string Settings = "RoomLobby/LobbyPanel/Layout/Actions/SettingsActions/";
        Press(Settings + "EditConfigButton");
        _main.GetNode<SpinBox>("RoomLobby/LobbyPanel/Layout/Configuration/Editor/SlotsPerTeamInput").Value = 3;
        Press(Settings + "ApplyConfigButton");
        GD.Print("E2E_HOST_READY");

        await WaitUntil(() => lobby.GetPlayerPeerIds().Count == ClientCount + 1, "six Players in the Room");
        round.PrepareDurationSeconds = 0.5;
        Press("RoomLobby/LobbyPanel/Layout/Actions/HostActions/RoomActions/LineupLockButton");
        await NextFrame();
        Press("RoomLobby/LobbyPanel/Layout/Actions/HostActions/MatchActions/StartMatchButton");
        await WaitUntil(
            () => round.CurrentPhase == GameState.RoundPhase.Combat && SpawnedAvatars().Count() == 6,
            "six Avatars in Combat");

        Dictionary<int, int> clientByPeer = new();
        await WaitUntil(
            () =>
            {
                for (int index = 0; index < ClientCount; index++)
                {
                    Report? report = TryReport(index);
                    if (report is null || report.Peer == 0 || report.Avatars.Count < 3)
                    {
                        return false;
                    }

                    clientByPeer[report.Peer] = index;
                }

                return clientByPeer.Count == ClientCount;
            },
            "every Client replicating at least its own Team");

        // The team without the Host has three Clients: one observer and two targets.
        int hostTeam = lobby.GetPlayerSnapshot().Single(item => item.PeerId == 1).Team;
        List<RoomParticipant> team = lobby.GetPlayerSnapshot()
            .Where(item => item.Team != hostTeam)
            .OrderBy(item => item.PeerId)
            .ToList();
        Require(team.Count == 3, "the non-Host team has three Players");

        // Deliberately not the lowest PeerId, so ordering is not trivially the observer's own.
        int observerPeer = team[2].PeerId;
        int firstPeer = team[0].PeerId;
        int secondPeer = team[1].PeerId;
        int observer = clientByPeer[observerPeer];
        int observerTeam = team[2].Team;
        int observerSlot = team[2].Slot;
        PlayerController observerAvatar = AvatarOf(registry, observerPeer);
        PlayerController first = AvatarOf(registry, firstPeer);
        PlayerController second = AvatarOf(registry, secondPeer);
        string observerName = observerAvatar.Name;
        string firstName = first.Name;
        string secondName = second.Name;

        // Positive control: the injected input does move the observer while alive.
        Vector2 start = observerAvatar.GlobalPosition;
        Send(observer, "press-move");
        await WaitUntil(() => observerAvatar.GlobalPosition.DistanceTo(start) > 5f, "living observer moving");
        Send(observer, "release-move");

        Send(observer, "capture-input");
        await WaitFor(
            observer,
            _ => true,
            "living Player input capture");
        int shotsBeforeElimination = TryReport(observer)?.ShotRequestCount
            ?? throw new InvalidOperationException("Observer has not published its initial state.");
        Send(observer, "press-fire");
        await WaitFor(
            observer,
            report => report.ShotRequestCount > shotsBeforeElimination,
            "living Player can emit a local shot request");

        // 1 + 2: elimination and deterministic first target.
        Kill(observerAvatar);
        await WaitFor(observer, r => r.Eliminated && Follows(r, firstName, firstPeer), "initial target = lowest PeerId");
        Require(match.TryGetMatchPlayerId(observerPeer, out int observerMatchId), "observer keeps a MatchPlayer");
        RoomParticipant eliminated = lobby.GetPlayerSnapshot().Single(item => item.PeerId == observerPeer);
        Require(
            eliminated.Role == RoomRoles.Player && eliminated.Team == observerTeam && eliminated.Slot == observerSlot,
            "eliminated Player keeps role, Team and Slot");
        Vector2 deathPosition = observerAvatar.GlobalPosition;
        int shotsAfterElimination = TryReport(observer)!.ShotRequestCount;
        Send(observer, "press-move");
        Send(observer, "press-fire");
        await WaitFor(
            observer,
            report => report.ShotRequestCount == shotsAfterElimination,
            "eliminated Player input produces no local shot request");
        await Seconds(1.0);
        Require(
            observerAvatar.GlobalPosition.DistanceTo(deathPosition) < 0.1f && !observerAvatar.IsAlive,
            "eliminated Player does not move");
        Send(observer, "release-move");
        GD.Print($"E2E_SPECTATE_ELIMINATION_PASS observer={observerPeer} first={firstPeer} second={secondPeer}");

        // 3: target death.
        Kill(first);
        await WaitFor(observer, r => r.Eliminated && Follows(r, secondName, secondPeer), "retarget after target death");
        GD.Print("E2E_SPECTATE_TARGET_DEATH_PASS");

        // 4: target disconnect, then reconnect inside the reservation.
        int target = clientByPeer[secondPeer];
        Require(match.TryGetMatchPlayerId(secondPeer, out int targetMatchId), "target MatchPlayer");
        ulong hostInstance = second.GetInstanceId();
        ulong observerSideInstance = Find(TryReport(observer)!, secondName).InstanceId;
        Publish("probes", secondPeer.ToString());
        ulong disconnectedAt = Time.GetTicksMsec();
        Send(target, "leave");
        await WaitUntil(
            () => !lobby.GetPlayerSnapshot().Single(item => item.PeerId == secondPeer).IsConnected,
            "target reserved");
        await WaitFor(
            observer,
            r => r.Eliminated && Sound(r, firstName, secondName, observerName) && r.Avatars.All(a => !a.CameraEnabled && !a.CameraCurrent),
            "spectator camera cleared with no eligible target");
        Require(round.CurrentPhase == GameState.RoundPhase.Combat && second.IsAlive, "Round continues, target alive");

        await WaitFor(target, r => !r.Connected, "target client offline");
        Send(target, "join");
        int newPeer = 0;
        await WaitUntil(
            () =>
            {
                Report? report = TryReport(target);
                newPeer = report?.Peer ?? 0;
                return newPeer != 0 && match.TryGetPeerId(targetMatchId, out int mapped) && mapped == newPeer;
            },
            "host rebinding the reserved MatchPlayer");
        Require(Time.GetTicksMsec() - disconnectedAt < 30_000, "reconnect inside 30 s reservation");
        Require(newPeer != secondPeer, "reconnect produced a new PeerId");

        // 5: identity and registry, each checked on its own.
        Require(IsInstanceValid(second) && second.GetInstanceId() == hostInstance && second.IsInsideTree(), "Host: same node in tree");
        Require(registry.TryGetByPeerId(newPeer, out PlayerController? rebound) && rebound == second, "Host: registry finds new PeerId");
        Require(!registry.TryGetByPeerId(secondPeer, out _), "Host: old PeerId removed from registry");
        Require(!match.TryGetMatchPlayerId(secondPeer, out _), "Host: old PeerId removed from roster");
        Require(SpawnedAvatars().Count() == 6 && registry.AvatarCount == 6, "Host: no duplicate Avatar");

        await WaitFor(
            observer,
            r => Sound(r, firstName, secondName, observerName)
                && r.Avatars.Any(a => a.Name == secondName && a.Owner == newPeer
                    && a.InstanceId == observerSideInstance && a.OwnerConnected),
            "observer: replicated node exists with the new owner");
        await WaitFor(
            observer,
            r => Find(r, secondName).RegistryResolvesToNode && r.RegisteredProbes.Count == 0,
            "observer: registry rebound");
        await WaitFor(observer, r => r.Eliminated && Follows(r, secondName, newPeer), "observer resumes spectating");
        await WaitFor(
            target,
            r => Sound(r, firstName, secondName, observerName) && r.Avatars.Any(a => a.Name == secondName && a.Owner == newPeer && a.RegistryResolvesToNode),
            "reconnected client owns its restored Avatar");
        GD.Print($"E2E_SPECTATE_RECONNECT_PASS old={secondPeer} new={newPeer}");

        // Stability: the camera must not drop once resumed.
        await Seconds(0.5);
        Require(Follows(TryReport(observer)!, secondName, newPeer), "resumed camera stays");
        Require(Find(TryReport(observer)!, observerName).Alive == false, "observer still eliminated");
        Require(match.TryGetMatchPlayerId(observerPeer, out int stillId) && stillId == observerMatchId, "observer identity stable");

        Publish("done", "ok");
        await Seconds(1.0);
    }

    /// <summary>Exactly one camera is enabled and current, and it belongs to the expected Avatar.</summary>
    private static bool Follows(Report report, string name, int owner)
    {
        List<Avatar> enabled = report.Avatars.Where(a => a.CameraEnabled).ToList();
        return enabled.Count == 1 && enabled[0].Name == name && enabled[0].Owner == owner
            && enabled[0].CameraCurrent && enabled[0].Alive;
    }

    /// <summary>
    /// Fog of war withholds unseen opponents from a Client, so only its own Team is guaranteed.
    /// The registry is compared with the SceneTree rather than trusted on its own.
    /// </summary>
    private static bool Sound(Report report, params string[] team) =>
        team.All(name => report.Avatars.Any(a => a.Name == name))
        && report.Avatars.Select(a => a.Name).Distinct().Count() == report.Avatars.Count
        && report.RegistryCount == report.Avatars.Count;

    private static Avatar Find(Report report, string name) => report.Avatars.Single(a => a.Name == name);

    private void RefreshShotSubscription()
    {
        PlayerController? localPlayer = SpawnedAvatars()
            .FirstOrDefault(player => player.ControlBinding.IsLocalOwner);
        if (_shotObservedPlayer == localPlayer)
        {
            return;
        }

        if (_shotObservedPlayer is not null && GodotObject.IsInstanceValid(_shotObservedPlayer))
        {
            _shotObservedPlayer.ShotRequested -= OnLocalShotRequested;
        }

        _shotObservedPlayer = localPlayer;
        if (_shotObservedPlayer is not null)
        {
            _shotObservedPlayer.ShotRequested += OnLocalShotRequested;
        }
    }

    private void OnLocalShotRequested(PlayerController player, long shotId, float aimRotation)
    {
        _shotRequestCount++;
    }

    private IEnumerable<PlayerController> SpawnedAvatars() =>
        _main.GetNode("TestArena/SpawnedPlayers").GetChildren().OfType<PlayerController>();

    private static PlayerController AvatarOf(MatchAvatarManager registry, int peer) =>
        registry.TryGetByPeerId(peer, out PlayerController? player) && player is not null
            ? player
            : throw new InvalidOperationException($"No Avatar for PeerId {peer}.");

    private static void Kill(PlayerController player)
    {
        int health = player.GetNode<PlayerHealth>("Health").CurrentHealth;
        player.TakeDamage(new DamageInfo(health, player, player.GlobalPosition, Vector2.Zero));
    }

    private readonly Dictionary<int, int> _sent = new();

    private void Send(int client, string command)
    {
        _sent[client] = _sent.GetValueOrDefault(client) + 1;
        Publish($"command-{client}-{_sent[client]}", command);
    }

    private Task WaitFor(int client, Func<Report, bool> condition, string description)
    {
        return WaitUntil(
            () => TryReport(client) is { } report
                && report.Commands == _sent.GetValueOrDefault(client)
                && condition(report),
            description,
            () => ReadOrEmpty($"report-{client}"));
    }

    private async Task WaitUntil(Func<bool> condition, string description, Func<string>? detail = null)
    {
        ulong deadline = Time.GetTicksMsec() + StepTimeoutMilliseconds;
        while (!condition())
        {
            if (Time.GetTicksMsec() > deadline)
            {
                throw new TimeoutException($"Timed out waiting for {description}. {detail?.Invoke()}");
            }

            await NextFrame();
        }
    }

    private static void Require(bool condition, string description)
    {
        if (!condition)
        {
            throw new InvalidOperationException($"Assertion failed: {description}.");
        }
    }

    private Report? TryReport(int client)
    {
        string json = ReadOrEmpty($"report-{client}");
        return json.Length == 0 ? null : JsonSerializer.Deserialize<Report>(json);
    }

    private string PathOf(string name) => Path.Combine(_directory, name);

    private string ReadOrEmpty(string name) =>
        File.Exists(PathOf(name)) ? File.ReadAllText(PathOf(name)) : string.Empty;

    private void Publish(string name, string content)
    {
        // Rename is atomic, so a reader never sees a partial file.
        File.WriteAllText(PathOf(name + ".tmp"), content);
        File.Move(PathOf(name + ".tmp"), PathOf(name), overwrite: true);
    }

    private void Press(string path) => _main.GetNode<Button>(path).EmitSignal(BaseButton.SignalName.Pressed);

    private void PressJoin()
    {
        // First press reveals the address field, second press connects.
        _main.GetNode<LineEdit>("CanvasLayer/SessionPanel/Layout/AddressInput").Text = "127.0.0.1";
        Press("CanvasLayer/SessionPanel/Layout/JoinButton");
        Press("CanvasLayer/SessionPanel/Layout/JoinButton");
    }

    private void LeaveThroughMenu()
    {
        ((Main)_main)._UnhandledInput(new InputEventKey { Keycode = Key.Escape, Pressed = true });
        Press("CanvasLayer/EscapeMenu/Layout/LeaveRoomButton");
    }

    private async Task NextFrame() => await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

    private async Task Seconds(double seconds) =>
        await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);

    private static string Argument(string name)
    {
        string prefix = $"{name}=";
        string? argument = OS.GetCmdlineUserArgs().FirstOrDefault(
            item => item.StartsWith(prefix, StringComparison.Ordinal));
        return argument is null ? string.Empty : argument.Substring(prefix.Length);
    }
}
