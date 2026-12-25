using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Text.Json;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// Six-process regression for Issue #19. The Host owns gameplay transitions; each Client
/// reports only the replicated nodes, registry entries and camera state visible in its process.
/// </summary>
public partial class SpectatingE2ETest : Node
{
    private const int ClientCount = 5;
    private const ulong PhaseTimeoutMilliseconds = 20_000;

    private sealed record AvatarState(
        string Name,
        ulong InstanceId,
        int OwnerPeerId,
        bool OwnerConnected,
        bool IsAlive,
        bool CameraEnabled,
        bool CameraCurrent,
        bool RegistryResolvesToNode);

    private sealed record ClientState(
        int PeerId,
        bool IsEliminated,
        int RegistryCount,
        int ShotRequestCount,
        int AcknowledgedCommand,
        List<AvatarState> Avatars,
        List<int> RegisteredProbePeerIds);

    private Node _main = null!;
    private string _directory = string.Empty;
    private readonly Dictionary<int, int> _sentCommands = new();
    private PlayerController? _shotObservedPlayer;
    private int _localShotRequestCount;

    public override void _Ready()
    {
        Callable.From(Run).CallDeferred();
    }

    private async void Run()
    {
        try
        {
            string role = GetArgument("--role");
            _directory = GetArgument("--directory");
            if (string.IsNullOrWhiteSpace(_directory))
            {
                throw new InvalidOperationException("The --directory argument is required.");
            }

            PackedScene mainScene = GD.Load<PackedScene>("res://scenes/main.tscn")
                ?? throw new InvalidOperationException("Could not load the production Main scene.");
            _main = mainScene.Instantiate();
            AddChild(_main);
            await NextFrame();

            if (role == "host")
            {
                await RunHost();
            }
            else if (role == "client")
            {
                await RunClient(ParseRequiredInt("--index"));
            }
            else
            {
                throw new InvalidOperationException("Unknown test role: " + role);
            }

            DisconnectSession();
            await NextFrame();
            GD.Print("PASS: six-process eliminated-Player spectating (" + role + ").");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError("Six-process spectating E2E failed: " + exception);
            try
            {
                DisconnectSession();
                await NextFrame();
            }
            catch (Exception cleanupException)
            {
                GD.PushWarning("Spectating E2E cleanup failed: " + cleanupException.Message);
            }

            GetTree().Quit(1);
        }
    }

    private async Task RunClient(int index)
    {
        NetworkConnection connection = _main.GetNode<NetworkConnection>("NetworkConnection");
        RoomLobby lobby = _main.GetNode<RoomLobby>("RoomLobby");
        PressJoin();

        int acknowledgedCommand = 0;
        ulong deadline = Time.GetTicksMsec() + 100_000;
        while (!File.Exists(PathOf("complete")))
        {
            if (Time.GetTicksMsec() > deadline)
            {
                throw new TimeoutException("Host did not complete the spectating scenario.");
            }

            RefreshShotSubscription();
            string command = ReadOrEmpty(CommandName(index, acknowledgedCommand + 1));
            if (command.Length > 0)
            {
                ExecuteClientCommand(command);
                acknowledgedCommand++;
            }

            int peerId = connection.IsConnectionEstablished ? Multiplayer.GetUniqueId() : 0;
            List<AvatarState> avatars = CaptureAvatarStates();
            List<int> registeredProbePeerIds = ReadProbePeerIds()
                .Where(probe => _main.GetNode<MatchAvatarManager>("MatchAvatarManager")
                    .TryGetByPeerId(probe, out _))
                .ToList();

            ClientState report = new(
                peerId,
                peerId > 0 && lobby.IsLocalEliminatedPlayer(),
                _main.GetNode<MatchAvatarManager>("MatchAvatarManager").AvatarCount,
                _localShotRequestCount,
                acknowledgedCommand,
                avatars,
                registeredProbePeerIds);

            Publish(ReportName(index), JsonSerializer.Serialize(report));
            await ToSignal(GetTree().CreateTimer(0.05), SceneTreeTimer.SignalName.Timeout);
        }
    }

    private async Task RunHost()
    {
        NetworkConnection connection = _main.GetNode<NetworkConnection>("NetworkConnection");
        RoomLobby lobby = _main.GetNode<RoomLobby>("RoomLobby");
        RoundController round = _main.GetNode<RoundController>("RoundController");
        MatchController match = _main.GetNode<MatchController>("MatchController");
        MatchAvatarManager avatars = _main.GetNode<MatchAvatarManager>("MatchAvatarManager");

        Press("CanvasLayer/SessionPanel/Layout/HostButton");
        await WaitUntil(
            () => connection.IsServer && lobby.IsSessionActive,
            "Host session startup");

        // A 3v3 lineup is required: the eliminated observer needs two living teammates
        // so the test can exercise both target reassignment and the zero-target state.
        const string settingsPath = "RoomLobby/LobbyPanel/Layout/Actions/SettingsActions/";
        Press(settingsPath + "EditConfigButton");
        _main.GetNode<SpinBox>(
            "RoomLobby/LobbyPanel/Layout/Configuration/Editor/SlotsPerTeamInput").Value = 3;
        Press(settingsPath + "ApplyConfigButton");
        GD.Print("E2E_HOST_READY");

        await WaitUntil(
            () => lobby.GetPlayerPeerIds().Count == ClientCount + 1,
            "all five Clients joining as Players");

        round.PrepareDurationSeconds = 0.5;
        round.ResultDurationSeconds = 0.5;
        Press("RoomLobby/LobbyPanel/Layout/Actions/HostActions/RoomActions/LineupLockButton");
        await NextFrame();
        Press("RoomLobby/LobbyPanel/Layout/Actions/HostActions/MatchActions/StartMatchButton");

        await WaitUntil(
            () => round.CurrentPhase == GameState.RoundPhase.Combat && SpawnedAvatars().Count() == 6,
            "six production Avatars entering Combat");

        Dictionary<int, int> clientByPeerId = new();
        await WaitUntil(
            () =>
            {
                for (int index = 0; index < ClientCount; index++)
                {
                    ClientState? state = TryReadClientState(index);
                    if (state is null || state.PeerId <= 0 || state.Avatars.Count < 3)
                    {
                        return false;
                    }

                    clientByPeerId[state.PeerId] = index;
                }

                return clientByPeerId.Count == ClientCount;
            },
            "each Client reporting its own three-Player Team");

        int hostPeerId = Multiplayer.GetUniqueId();
        RoomParticipant hostParticipant = lobby.GetPlayerSnapshot()
            .Single(participant => participant.PeerId == hostPeerId);
        List<RoomParticipant> opposingTeam = lobby.GetPlayerSnapshot()
            .Where(participant => participant.Role == RoomRoles.Player
                && participant.Team != hostParticipant.Team)
            .OrderBy(participant => participant.PeerId)
            .ToList();

        Require(opposingTeam.Count == 3, "the non-Host Team contains three Players");
        int firstTargetPeerId = opposingTeam[0].PeerId;
        int secondTargetPeerId = opposingTeam[1].PeerId;
        int observerPeerId = opposingTeam[2].PeerId;
        int observerClient = clientByPeerId[observerPeerId];
        int secondTargetClient = clientByPeerId[secondTargetPeerId];

        int observerTeamId = opposingTeam[2].Team;
        int observerSlot = opposingTeam[2].Slot;
        PlayerController observer = AvatarFor(avatars, observerPeerId);
        PlayerController firstTarget = AvatarFor(avatars, firstTargetPeerId);
        PlayerController secondTarget = AvatarFor(avatars, secondTargetPeerId);

        string observerName = observer.Name;
        string firstTargetName = firstTarget.Name;
        string secondTargetName = secondTarget.Name;

        // Positive controls prove that the test can observe movement and a local fire request.
        Vector2 initialPosition = observer.GlobalPosition;
        Send(observerClient, "move-start");
        await WaitUntil(
            () => observer.GlobalPosition.DistanceTo(initialPosition) > 5.0f,
            "living observer movement input reaching the Host");
        Send(observerClient, "move-stop");

        int shotsBefore = RequireClientState(observerClient).ShotRequestCount;
        Send(observerClient, "fire");
        await WaitForClient(
            observerClient,
            state => state.ShotRequestCount > shotsBefore,
            "living observer producing a local shot request");

        // Elimination must preserve Player identity and automatically select the
        // lowest-PeerId living teammate, not convert the Player into a Room Spectator.
        Kill(observer);
        await WaitForClient(
            observerClient,
            state => state.IsEliminated && Follows(state, firstTargetName, firstTargetPeerId),
            "eliminated Player following the first eligible teammate");

        Require(match.TryGetMatchPlayerId(observerPeerId, out int observerMatchPlayerId),
            "eliminated observer retains its MatchPlayer identity");
        RoomParticipant eliminatedParticipant = lobby.GetPlayerSnapshot()
            .Single(participant => participant.PeerId == observerPeerId);
        Require(
            eliminatedParticipant.Role == RoomRoles.Player
                && eliminatedParticipant.Team == observerTeamId
                && eliminatedParticipant.Slot == observerSlot,
            "eliminated observer retains Player role, Team and Slot");

        Vector2 eliminatedPosition = observer.GlobalPosition;
        int shotsAfterDeath = RequireClientState(observerClient).ShotRequestCount;
        Send(observerClient, "move-start");
        Send(observerClient, "fire");
        await Seconds(0.75);
        ClientState eliminatedState = RequireClientState(observerClient);
        Require(
            observer.GlobalPosition.DistanceTo(eliminatedPosition) < 0.1f
                && !observer.IsAlive,
            "eliminated Player cannot move");
        Require(
            eliminatedState.ShotRequestCount == shotsAfterDeath,
            "eliminated Player cannot emit a local shot request");
        Send(observerClient, "move-stop");

        GD.Print("E2E_SPECTATE_ELIMINATION_PASS");

        // Killing the current target must immediately select the next eligible teammate.
        Kill(firstTarget);
        await WaitForClient(
            observerClient,
            state => state.IsEliminated && Follows(state, secondTargetName, secondTargetPeerId),
            "automatic target reassignment after target death");
        GD.Print("E2E_SPECTATE_TARGET_DEATH_PASS");

        // A living target that disconnects is ineligible, but its reserved Avatar
        // remains alive on the Host and can be reclaimed within the reservation window.
        Require(match.TryGetMatchPlayerId(secondTargetPeerId, out int targetMatchPlayerId),
            "second target has a stable MatchPlayer identity");
        ulong hostTargetInstanceId = secondTarget.GetInstanceId();
        ClientState observerBeforeDisconnect = RequireClientState(observerClient);
        ulong observerTargetInstanceId = FindAvatar(observerBeforeDisconnect, secondTargetName).InstanceId;

        Publish("probe-peer", secondTargetPeerId.ToString());
        ulong disconnectedAt = Time.GetTicksMsec();
        Send(secondTargetClient, "leave");
        await WaitUntil(
            () => !lobby.GetPlayerSnapshot()
                .Single(participant => participant.PeerId == secondTargetPeerId).IsConnected,
            "Host observing the target reservation");
        await WaitForClient(
            observerClient,
            state => state.IsEliminated
                && HasConsistentReplicas(state, observerName, firstTargetName, secondTargetName)
                && state.Avatars.All(avatar => !avatar.CameraEnabled && !avatar.CameraCurrent),
            "clearing the spectator camera when no living teammate remains");
        await WaitForClient(
            secondTargetClient,
            state => state.PeerId == 0,
            "disconnected target Client shutting down its session");

        Require(
            round.CurrentPhase == GameState.RoundPhase.Combat && secondTarget.IsAlive,
            "target disconnect does not eliminate its living reserved Avatar");

        Send(secondTargetClient, "join");
        int reboundPeerId = 0;
        await WaitUntil(
            () =>
            {
                ClientState? state = TryReadClientState(secondTargetClient);
                reboundPeerId = state?.PeerId ?? 0;
                return reboundPeerId > 0
                    && match.TryGetPeerId(targetMatchPlayerId, out int currentPeerId)
                    && currentPeerId == reboundPeerId;
            },
            "Host rebinding the reserved MatchPlayer to the reconnected PeerId");

        Require(Time.GetTicksMsec() - disconnectedAt < 30_000,
            "target reconnects before its 30-second reservation expires");
        Require(reboundPeerId != secondTargetPeerId,
            "reconnected Client receives a new PeerId");

        // Host-side identity and registry are checked separately from each Client replica.
        Require(
            GodotObject.IsInstanceValid(secondTarget)
                && secondTarget.GetInstanceId() == hostTargetInstanceId
                && secondTarget.IsInsideTree(),
            "Host retains the same target Node instance");
        Require(
            avatars.TryGetByPeerId(reboundPeerId, out PlayerController? hostRebound)
                && hostRebound == secondTarget,
            "Host registry resolves the new PeerId to the retained Avatar");
        Require(
            !avatars.TryGetByPeerId(secondTargetPeerId, out _)
                && !match.TryGetMatchPlayerId(secondTargetPeerId, out _),
            "Host removes the old PeerId from both registries");
        Require(
            SpawnedAvatars().Count() == 6 && avatars.AvatarCount == 6,
            "Host has no duplicate Avatar after reconnect");

        await WaitForClient(
            observerClient,
            state => HasConsistentReplicas(state, observerName, firstTargetName, secondTargetName)
                && FindAvatar(state, secondTargetName).OwnerPeerId == reboundPeerId
                && FindAvatar(state, secondTargetName).InstanceId == observerTargetInstanceId
                && FindAvatar(state, secondTargetName).OwnerConnected,
            "observer Client receiving the same replicated Avatar with the new OwnerPeerId");
        await WaitForClient(
            observerClient,
            state => FindAvatar(state, secondTargetName).RegistryResolvesToNode
                && !state.RegisteredProbePeerIds.Contains(secondTargetPeerId),
            "observer Client removing the old registry key and indexing the new key");
        await WaitForClient(
            observerClient,
            state => state.IsEliminated && Follows(state, secondTargetName, reboundPeerId),
            "observer camera resuming after the replicated PeerId rebind");
        await WaitForClient(
            secondTargetClient,
            state => HasConsistentReplicas(state, observerName, firstTargetName, secondTargetName)
                && FindAvatar(state, secondTargetName).OwnerPeerId == reboundPeerId
                && FindAvatar(state, secondTargetName).RegistryResolvesToNode,
            "reconnected target Client resolving its own Avatar through the local registry");

        await Seconds(0.5);
        ClientState stableObserver = RequireClientState(observerClient);
        Require(
            Follows(stableObserver, secondTargetName, reboundPeerId)
                && !FindAvatar(stableObserver, observerName).IsAlive
                && match.TryGetMatchPlayerId(observerPeerId, out int currentObserverId)
                && currentObserverId == observerMatchPlayerId,
            "spectator camera and observer identity remain stable after reconnect");

        GD.Print("E2E_SPECTATE_RECONNECT_PASS old=" + secondTargetPeerId + " new=" + reboundPeerId);
        Publish("complete", "ok");
        await Seconds(1.0);
    }

    private void ExecuteClientCommand(string command)
    {
        switch (command)
        {
            case "move-start":
                Input.ActionPress("move_down");
                break;
            case "move-stop":
                Input.ActionRelease("move_down");
                break;
            case "fire":
                PlayerController? localPlayer = SpawnedAvatars()
                    .FirstOrDefault(player => player.ControlBinding.IsLocalOwner);
                if (localPlayer is null)
                {
                    throw new InvalidOperationException("No local Player exists for the fire-input probe.");
                }

                Input.MouseMode = Input.MouseModeEnum.Captured;
                localPlayer.GetNode<PlayerInputAdapter>("PlayerInput")._UnhandledInput(
                    new InputEventAction { Action = "fire", Pressed = true });
                break;
            case "leave":
                ((Main)_main)._UnhandledInput(new InputEventKey
                {
                    Keycode = Key.Escape,
                    Pressed = true
                });
                Press("CanvasLayer/EscapeMenu/Layout/LeaveRoomButton");
                break;
            case "join":
                PressJoin();
                break;
            default:
                throw new InvalidOperationException("Unknown Client command: " + command);
        }
    }

    private void RefreshShotSubscription()
    {
        PlayerController? localPlayer = SpawnedAvatars()
            .FirstOrDefault(player => player.ControlBinding.IsLocalOwner);
        if (_shotObservedPlayer == localPlayer)
        {
            return;
        }

        if (_shotObservedPlayer is not null
            && GodotObject.IsInstanceValid(_shotObservedPlayer))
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
        _localShotRequestCount++;
    }

    private List<AvatarState> CaptureAvatarStates()
    {
        MatchAvatarManager registry = _main.GetNode<MatchAvatarManager>("MatchAvatarManager");
        return SpawnedAvatars()
            .Select(player =>
            {
                Camera2D camera = player.GetNode<Camera2D>("LocalView/PlayerCamera");
                int ownerPeerId = player.ControlBinding.OwnerPeerId;
                return new AvatarState(
                    player.Name,
                    player.GetInstanceId(),
                    ownerPeerId,
                    player.ControlBinding.IsOwnerConnected,
                    player.IsAlive,
                    camera.Enabled,
                    camera.Enabled && camera.IsCurrent(),
                    registry.TryGetByPeerId(ownerPeerId, out PlayerController? indexed)
                        && indexed == player);
            })
            .ToList();
    }

    private List<int> ReadProbePeerIds()
    {
        return ReadOrEmpty("probe-peer")
            .Split(',', StringSplitOptions.RemoveEmptyEntries)
            .Select(value => int.Parse(value))
            .ToList();
    }

    private async Task WaitForClient(
        int clientIndex,
        Func<ClientState, bool> condition,
        string description)
    {
        await WaitUntil(
            () =>
            {
                ClientState? state = TryReadClientState(clientIndex);
                return state is not null
                    && state.AcknowledgedCommand == _sentCommands.GetValueOrDefault(clientIndex)
                    && condition(state);
            },
            description,
            () => ReadOrEmpty(ReportName(clientIndex)));
    }

    private async Task WaitUntil(
        Func<bool> condition,
        string description,
        Func<string>? diagnostic = null)
    {
        ulong deadline = Time.GetTicksMsec() + PhaseTimeoutMilliseconds;
        while (!condition())
        {
            if (Time.GetTicksMsec() > deadline)
            {
                throw new TimeoutException(
                    "Timed out waiting for " + description + ". " + (diagnostic?.Invoke() ?? string.Empty));
            }

            await NextFrame();
        }
    }

    private async Task NextFrame()
    {
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
    }

    private async Task Seconds(double seconds)
    {
        await ToSignal(GetTree().CreateTimer(seconds), SceneTreeTimer.SignalName.Timeout);
    }

    private void Send(int clientIndex, string command)
    {
        int nextCommand = _sentCommands.GetValueOrDefault(clientIndex) + 1;
        _sentCommands[clientIndex] = nextCommand;
        Publish(CommandName(clientIndex, nextCommand), command);
    }

    private ClientState RequireClientState(int clientIndex)
    {
        return TryReadClientState(clientIndex)
            ?? throw new InvalidOperationException("Client " + clientIndex + " has not published a report.");
    }

    private ClientState? TryReadClientState(int clientIndex)
    {
        string json = ReadOrEmpty(ReportName(clientIndex));
        return string.IsNullOrWhiteSpace(json)
            ? null
            : JsonSerializer.Deserialize<ClientState>(json);
    }

    private IEnumerable<PlayerController> SpawnedAvatars()
    {
        return _main.GetNode("TestArena/SpawnedPlayers")
            .GetChildren()
            .OfType<PlayerController>();
    }

    private static PlayerController AvatarFor(MatchAvatarManager manager, int peerId)
    {
        return manager.TryGetByPeerId(peerId, out PlayerController? player) && player is not null
            ? player
            : throw new InvalidOperationException("No Avatar is indexed for PeerId " + peerId + ".");
    }

    private static void Kill(PlayerController player)
    {
        int health = player.GetNode<PlayerHealth>("Health").CurrentHealth;
        player.TakeDamage(new DamageInfo(
            health,
            player,
            player.GlobalPosition,
            Vector2.Zero));
    }

    private static bool Follows(ClientState state, string targetName, int targetPeerId)
    {
        List<AvatarState> activeCameras = state.Avatars
            .Where(avatar => avatar.CameraEnabled)
            .ToList();

        return activeCameras.Count == 1
            && activeCameras[0].Name == targetName
            && activeCameras[0].OwnerPeerId == targetPeerId
            && activeCameras[0].CameraCurrent
            && activeCameras[0].IsAlive;
    }

    private static bool HasConsistentReplicas(ClientState state, params string[] requiredNames)
    {
        return requiredNames.All(name => state.Avatars.Any(avatar => avatar.Name == name))
            && state.Avatars.Select(avatar => avatar.Name).Distinct().Count() == state.Avatars.Count
            && state.RegistryCount == state.Avatars.Count
            && state.Avatars.All(avatar => avatar.RegistryResolvesToNode);
    }

    private static AvatarState FindAvatar(ClientState state, string name)
    {
        return state.Avatars.Single(avatar => avatar.Name == name);
    }

    private static void Require(bool condition, string description)
    {
        if (!condition)
        {
            throw new InvalidOperationException("Assertion failed: " + description + ".");
        }
    }

    private void PressJoin()
    {
        _main.GetNode<LineEdit>("CanvasLayer/SessionPanel/Layout/AddressInput").Text = "127.0.0.1";
        Press("CanvasLayer/SessionPanel/Layout/JoinButton");
        Press("CanvasLayer/SessionPanel/Layout/JoinButton");
    }

    private void Press(string path)
    {
        _main.GetNode<Button>(path).EmitSignal(BaseButton.SignalName.Pressed);
    }

    private void DisconnectSession()
    {
        if (_main is null || !GodotObject.IsInstanceValid(_main))
        {
            return;
        }

        _main.GetNode<Button>("CanvasLayer/SessionPanel/Layout/DisconnectButton")
            .EmitSignal(BaseButton.SignalName.Pressed);
    }

    private string PathOf(string name)
    {
        return Path.Combine(_directory, name);
    }

    private string ReadOrEmpty(string name)
    {
        string path = PathOf(name);
        return File.Exists(path) ? File.ReadAllText(path) : string.Empty;
    }

    private void Publish(string name, string content)
    {
        string destination = PathOf(name);
        string temporary = destination + ".tmp";
        File.WriteAllText(temporary, content);
        File.Move(temporary, destination, overwrite: true);
    }

    private static string CommandName(int clientIndex, int commandIndex)
    {
        return "command-" + clientIndex + "-" + commandIndex;
    }

    private static string ReportName(int clientIndex)
    {
        return "report-" + clientIndex;
    }

    private static string GetArgument(string name)
    {
        string prefix = name + "=";
        string? argument = OS.GetCmdlineUserArgs()
            .FirstOrDefault(value => value.StartsWith(prefix, StringComparison.Ordinal));
        return argument is null ? string.Empty : argument.Substring(prefix.Length);
    }

    private static int ParseRequiredInt(string name)
    {
        string value = GetArgument(name);
        return int.TryParse(value, out int parsed)
            ? parsed
            : throw new InvalidOperationException("Missing or invalid argument: " + name);
    }
}
