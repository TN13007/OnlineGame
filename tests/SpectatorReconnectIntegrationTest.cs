using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
using Godot;

public partial class SpectatorReconnectIntegrationTest : Node
{
    private const int TestTimeoutMilliseconds = 45_000;
    private const int ScenarioCompletionTimeoutMilliseconds = 180_000;
    private const int ScreenshotSettleFrames = 4;

    private string _role = string.Empty;
    private string _stateDirectory = string.Empty;
    private string _artifactDirectory = string.Empty;

    public override void _Ready()
    {
        Callable.From(RunTest).CallDeferred();
    }

    private async void RunTest()
    {
        try
        {
            _role = GetUserArgument("--role");
            _stateDirectory = GetUserArgument("--state-dir");
            _artifactDirectory = GetUserArgument("--artifact-dir");
            if (string.IsNullOrWhiteSpace(_stateDirectory)
                || string.IsNullOrWhiteSpace(_artifactDirectory))
            {
                throw new InvalidOperationException("Both --state-dir and --artifact-dir are required.");
            }

            Directory.CreateDirectory(_stateDirectory);
            Directory.CreateDirectory(_artifactDirectory);

            PackedScene mainScene = GD.Load<PackedScene>("res://scenes/main.tscn")
                ?? throw new InvalidOperationException("Could not load the production Main scene.");
            Main main = mainScene.Instantiate<Main>();
            AddChild(main);
            await WaitForFrames(2);

            if (_role == "host")
            {
                await RunHost(main);
            }
            else
            {
                await RunClient(main);
            }

            GD.Print("SPECTATOR_E2E_PASS role=" + _role);
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError("SPECTATOR_E2E_FAIL role=" + _role + ": " + exception);
            try
            {
                string failurePath = StatePath("scenario.failed");
                if (!File.Exists(failurePath))
                {
                    WriteMarker("scenario.failed", exception.ToString());
                }
            }
            catch
            {
                // Preserve the original test failure if the shared marker directory is unavailable.
            }

            GetTree().Quit(1);
        }
    }

    private async Task RunHost(Main main)
    {
        NetworkConnection connection = main.GetNode<NetworkConnection>("NetworkConnection");
        RoomLobby roomLobby = main.GetNode<RoomLobby>("RoomLobby");
        RoundController roundController = main.GetNode<RoundController>("RoundController");
        Node spawnedPlayers = main.GetNode<Node>("TestArena/SpawnedPlayers");

        main.GetNode<Button>("CanvasLayer/SessionPanel/Layout/HostButton")
            .EmitSignal(BaseButton.SignalName.Pressed);
        await WaitUntil(
            () => connection.IsServer && roomLobby.IsSessionActive,
            "host room startup");

        SpinBox slotsPerTeam = main.GetNode<SpinBox>(
            "RoomLobby/LobbyPanel/Layout/Configuration/SlotsPerTeamInput");
        slotsPerTeam.Value = 3;
        main.GetNode<SpinBox>("RoomLobby/LobbyPanel/Layout/Configuration/RoundTimeInput").Value = 300;
        main.GetNode<Button>("RoomLobby/LobbyPanel/Layout/Actions/ApplyConfigButton")
            .EmitSignal(BaseButton.SignalName.Pressed);
        await WaitUntil(
            () => roomLobby.GetSummary().Contains("/6 Players", StringComparison.Ordinal),
            "three Player slots per team configuration");

        roundController.PrepareDurationSeconds = 0.25;
        GD.Print("SPECTATOR_E2E_HOST_READY peer=" + main.Multiplayer.GetUniqueId() + " slots_per_team=3.");

        string[] roles =
        {
            "target-disconnect",
            "ally-a1",
            "victim",
            "ally-a2",
            "target-death"
        };

        foreach (string role in roles)
        {
            await WaitForMarker(role + ".joined");
        }

        AssertParticipant(roomLobby, main.Multiplayer.GetUniqueId(), 0, 0, true, false, "host");
        AssertRoleParticipant(roomLobby, "target-disconnect", 1, 0);
        AssertRoleParticipant(roomLobby, "ally-a1", 0, 1);
        AssertRoleParticipant(roomLobby, "victim", 1, 1);
        AssertRoleParticipant(roomLobby, "ally-a2", 0, 2);
        AssertRoleParticipant(roomLobby, "target-death", 1, 2);

        int victimPeerId = ReadJoinedPeerId("victim");
        int disconnectTargetPeerId = ReadJoinedPeerId("target-disconnect");
        int deathTargetPeerId = ReadJoinedPeerId("target-death");
        int firstTargetPeerId = Math.Min(disconnectTargetPeerId, deathTargetPeerId);
        int secondTargetPeerId = Math.Max(disconnectTargetPeerId, deathTargetPeerId);
        string firstTargetRole = disconnectTargetPeerId == firstTargetPeerId
            ? "target-disconnect"
            : "target-death";

        main.GetNode<Button>("RoomLobby/LobbyPanel/Layout/Actions/LineupLockButton")
            .EmitSignal(BaseButton.SignalName.Pressed);
        await WaitUntil(
            () => !main.GetNode<Button>("RoomLobby/LobbyPanel/Layout/Actions/StartMatchButton").Disabled,
            "valid six-Player lineup");
        main.GetNode<Button>("RoomLobby/LobbyPanel/Layout/Actions/StartMatchButton")
            .EmitSignal(BaseButton.SignalName.Pressed);

        await WaitUntil(
            () => roomLobby.IsMatchActive && spawnedPlayers.GetChildCount() == 6,
            "host Match startup and six spawned Players");
        await WaitUntil(
            () => roundController.CurrentPhase == GameState.RoundPhase.Combat,
            "Combat phase");

        foreach (string role in roles)
        {
            await WaitForMarker(role + ".match-ready");
        }

        WriteSummaryLine("TOPOLOGY host=" + main.Multiplayer.GetUniqueId()
            + " players=6 teamA=3 teamB=3 mode=separate-process-loopback");
        WriteSummaryLine("TARGET_ORDER first_role=" + firstTargetRole
            + " first_peer=" + firstTargetPeerId
            + " second_peer=" + secondTargetPeerId);
        foreach (RoomParticipant participant in roomLobby.GetPlayerSnapshot())
        {
            WriteSummaryLine(
                "PARTICIPANT peer=" + participant.PeerId
                + " team=" + participant.Team
                + " slot=" + participant.Slot
                + " connected=" + participant.IsConnected
                + " eliminated=" + participant.IsEliminated);
        }

        PlayerController victimPlayerBeforeDisconnect = GetPlayer(main, victimPeerId)
            ?? throw new InvalidOperationException("Victim Player node was missing before disconnect.");
        ulong victimPlayerInstanceId = victimPlayerBeforeDisconnect.GetInstanceId();
        WriteMarker("victim-disconnect.command");
        await WaitForMarker("victim.disconnected");
        await WaitUntil(
            () =>
            {
                RoomParticipant currentVictim = GetParticipant(roomLobby, victimPeerId);
                PlayerController? currentVictimPlayer = GetPlayer(main, victimPeerId);
                return !currentVictim.IsConnected
                    && currentVictimPlayer is not null
                    && currentVictimPlayer.IsAlive
                    && !currentVictimPlayer.IsControllable;
            },
            "Host observing victim disconnect, reserving membership and disabling Player control");
        RoomParticipant reservedVictim = GetParticipant(roomLobby, victimPeerId);
        PlayerController reservedVictimPlayer = GetPlayer(main, victimPeerId)
            ?? throw new InvalidOperationException("Disconnected victim Player node was not retained on Host.");
        if (reservedVictim.IsConnected
            || reservedVictim.IsEliminated
            || !reservedVictimPlayer.IsAlive
            || reservedVictimPlayer.IsControllable
            || reservedVictimPlayer.GetInstanceId() != victimPlayerInstanceId)
        {
            throw new InvalidOperationException(
                "Victim disconnect reservation mismatch: connected=" + reservedVictim.IsConnected
                + ", eliminated=" + reservedVictim.IsEliminated
                + ", alive=" + reservedVictimPlayer.IsAlive
                + ", controllable=" + reservedVictimPlayer.IsControllable
                + ", same_instance=" + (reservedVictimPlayer.GetInstanceId() == victimPlayerInstanceId)
                + ", peer=" + reservedVictim.PeerId
                + ", team=" + reservedVictim.Team
                + ", slot=" + reservedVictim.Slot + ".");
        }

        GD.Print(
            "SPECTATOR_E2E_VICTIM_RESERVED peer=" + victimPeerId
            + " team=" + reservedVictim.Team + " slot=" + reservedVictim.Slot + ".");
        ApplyLethalDamage(reservedVictimPlayer);
        await WaitUntil(
            () => GetParticipant(roomLobby, victimPeerId).IsEliminated
                && GetPlayer(main, victimPeerId) is null,
            "victim production elimination and Player despawn");
        if (GetParticipant(roomLobby, victimPeerId).IsConnected)
        {
            throw new InvalidOperationException("Eliminated disconnected victim unexpectedly became connected.");
        }

        WriteMarker("victim-eliminated");
        WriteMarker("victim-reconnect.command");
        await WaitForMarker("victim.initial-spectating", ScenarioCompletionTimeoutMilliseconds);

        RoomParticipant resumedVictim = FindParticipantByTeamSlot(roomLobby, 1, 1);
        if (!resumedVictim.IsConnected || !resumedVictim.IsEliminated || resumedVictim.Team != 1
            || resumedVictim.Slot != 1 || GetPlayer(main, resumedVictim.PeerId) is not null)
        {
            throw new InvalidOperationException(
                "Victim reconnect changed Player Team/Slot, cleared elimination, or spawned a replacement Player.");
        }

        GD.Print(
            "SPECTATOR_E2E_VICTIM_RESUMED peer=" + resumedVictim.PeerId
            + " team=" + resumedVictim.Team + " slot=" + resumedVictim.Slot
            + " eliminated=true no_respawn=true.");

        RoomParticipant firstTargetBeforeDisconnect = GetParticipant(roomLobby, firstTargetPeerId);
        int firstTargetSlot = firstTargetBeforeDisconnect.Slot;
        ulong firstTargetInstanceId = (GetPlayer(main, firstTargetPeerId)
            ?? throw new InvalidOperationException("First teammate target Player is missing before disconnect."))
            .GetInstanceId();

        WriteMarker(firstTargetRole + ".disconnect.command");
        await WaitForMarker(firstTargetRole + ".disconnected");
        await WaitUntil(
            () => !GetParticipant(roomLobby, firstTargetPeerId).IsConnected,
            "first teammate target disconnect snapshot");
        PlayerController disconnectedTarget = GetPlayer(main, firstTargetPeerId)
            ?? throw new InvalidOperationException("Disconnected teammate character was not reserved on Host.");
        if (!disconnectedTarget.IsAlive
            || disconnectedTarget.IsControllable
            || disconnectedTarget.GetInstanceId() != firstTargetInstanceId
            || GetParticipant(roomLobby, firstTargetPeerId).IsEliminated)
        {
            throw new InvalidOperationException(
                "Target disconnect did not preserve the same living, non-controllable teammate character.");
        }

        WriteMarker("first-target-disconnect.completed");
        await WaitForMarker("victim.target-disconnect-reassigned");

        PlayerController secondTarget = GetPlayer(main, secondTargetPeerId)
            ?? throw new InvalidOperationException("Second deterministic teammate target Player is missing before elimination.");
        if (!secondTarget.IsAlive || !GetParticipant(roomLobby, secondTargetPeerId).IsConnected)
        {
            throw new InvalidOperationException("Second deterministic teammate target is not a connected living Player.");
        }

        ApplyLethalDamage(secondTarget);
        await WaitUntil(
            () => GetParticipant(roomLobby, secondTargetPeerId).IsEliminated
                && GetPlayer(main, secondTargetPeerId) is null,
            "second deterministic teammate target production elimination and despawn");
        WriteMarker("target-death.completed");
        await WaitForMarker("victim.waiting-no-target");

        WriteMarker(firstTargetRole + ".reconnect.command");
        await WaitForMarker(firstTargetRole + ".reconnected");
        await WaitUntil(
            () => FindParticipantByTeamSlot(roomLobby, 1, firstTargetSlot).IsConnected
                && !FindParticipantByTeamSlot(roomLobby, 1, firstTargetSlot).IsEliminated,
            "living teammate reservation restore");
        RoomParticipant restoredTarget = FindParticipantByTeamSlot(roomLobby, 1, firstTargetSlot);
        PlayerController restoredTargetPlayer = GetPlayer(main, restoredTarget.PeerId)
            ?? throw new InvalidOperationException("Reconnected living teammate Player was not restored on Host.");
        if (restoredTarget.Team != 1
            || restoredTarget.Slot != firstTargetSlot
            || !restoredTargetPlayer.IsAlive
            || !restoredTargetPlayer.IsControllable
            || restoredTargetPlayer.GetInstanceId() != firstTargetInstanceId)
        {
            throw new InvalidOperationException(
                "Living teammate reconnect did not preserve its original Player character, Team and Slot.");
        }

        WriteMarker("target-reconnected", restoredTarget.PeerId + "|" + restoredTarget.Team + "|" + restoredTarget.Slot);
        WriteSummaryLine("TARGET_RESTORED peer=" + restoredTarget.PeerId
            + " team=" + restoredTarget.Team
            + " slot=" + restoredTarget.Slot
            + " server_instance_preserved=true");
        await WaitForMarker("victim.camera-restored");
        AssertEliminatedPlayerHasNoSpawnedCharacter(main, resumedVictim.PeerId);
        Dictionary<int, (int Health, Vector2 Position)> beforeAttempts = CaptureLivingPlayerState(main);
        WriteMarker("victim.input-ready");
        await WaitForMarker("victim.input-attempts");
        await WaitForFrames(8);
        Dictionary<int, (int Health, Vector2 Position)> afterAttempts = CaptureLivingPlayerState(main);
        foreach (KeyValuePair<int, (int Health, Vector2 Position)> entry in beforeAttempts)
        {
            if (!afterAttempts.TryGetValue(entry.Key, out var after)
                || after.Health != entry.Value.Health
                || after.Position.DistanceTo(entry.Value.Position) > 0.1f)
            {
                throw new InvalidOperationException(
                    "Movement/fire RPC attempts from the eliminated peer changed another Player state.");
            }
        }

        AssertEliminatedPlayerHasNoSpawnedCharacter(main, resumedVictim.PeerId);
        WriteSummaryLine(
            "VICTIM peer_before=" + victimPeerId
            + " peer_after=" + resumedVictim.PeerId
            + " team=" + resumedVictim.Team
            + " slot=" + resumedVictim.Slot
            + " eliminated=" + resumedVictim.IsEliminated
            + " no_spawned_character=true");
        WriteSummaryLine(
            "INPUT_GUARD movement_rpc_attempted=true shot_rpc_attempted=true "
            + "no_eliminated_player_node=true other_player_health_and_positions_unchanged=true");
        GD.Print(
            "INPUT_GUARD movement_rpc_attempted=true shot_rpc_attempted=true "
            + "no_eliminated_player_node=true other_player_health_and_positions_unchanged=true");
        WriteSummaryLine("RESULT PASS: all spectator reconnect E2E assertions completed.");
        WriteMarker("scenario.done");

        main.GetNode<Button>("CanvasLayer/SessionPanel/Layout/DisconnectButton")
            .EmitSignal(BaseButton.SignalName.Pressed);
        await WaitUntil(
            () => connection.State == NetworkConnection.ConnectionState.Disconnected,
            "Host cleanup");
    }

    private async Task RunClient(Main main)
    {
        if (_role is not ("target-disconnect" or "ally-a1" or "victim" or "ally-a2" or "target-death"))
        {
            throw new InvalidOperationException("Unknown client role: " + _role);
        }

        NetworkConnection connection = main.GetNode<NetworkConnection>("NetworkConnection");
        RoomLobby roomLobby = main.GetNode<RoomLobby>("RoomLobby");
        RoundController roundController = main.GetNode<RoundController>("RoundController");
        Node spawnedPlayers = main.GetNode<Node>("TestArena/SpawnedPlayers");

        main.GetNode<LineEdit>("CanvasLayer/SessionPanel/Layout/AddressInput").Text = "127.0.0.1";
        main.GetNode<Button>("CanvasLayer/SessionPanel/Layout/JoinButton")
            .EmitSignal(BaseButton.SignalName.Pressed);

        await WaitUntil(
            () => connection.IsConnectionEstablished,
            _role + " ENet connection");
        int initialPeerId = main.Multiplayer.GetUniqueId();
        (int expectedTeam, int expectedSlot) = ExpectedTeamSlot(_role);
        await WaitUntil(
            () => roomLobby.GetPlayerSnapshot().Any(participant =>
                participant.PeerId == initialPeerId
                && participant.Team == expectedTeam
                && participant.Slot == expectedSlot
                && participant.IsConnected),
            _role + " Player participant assignment");

        RoomParticipant joined = roomLobby.GetPlayerSnapshot().Single(participant =>
            participant.PeerId == initialPeerId);
        File.WriteAllText(
            StatePath(_role + ".joined"),
            joined.PeerId + "|" + joined.Team + "|" + joined.Slot);
        GD.Print(
            "SPECTATOR_E2E_CLIENT_JOINED role=" + _role
            + " peer=" + joined.PeerId + " team=" + joined.Team + " slot=" + joined.Slot + ".");

        await WaitUntil(
            () => roomLobby.IsMatchActive
                && roundController.CurrentPhase == GameState.RoundPhase.Combat
                && spawnedPlayers.GetChildCount() == 6,
            _role + " replicated six-Player Combat state");
        WriteMarker(_role + ".match-ready");

        if (_role == "victim")
        {
            await RunVictim(main, connection, roomLobby, spawnedPlayers, initialPeerId);
        }
        else if (_role is "target-disconnect" or "target-death")
        {
            int firstTargetPeerId = Math.Min(
                ReadJoinedPeerId("target-disconnect"),
                ReadJoinedPeerId("target-death"));
            if (initialPeerId == firstTargetPeerId)
            {
                // Only the deterministic first target is disconnected and restored.
                // The second target remains in Combat until the Host eliminates it.
                await RunDisconnectTarget(main, connection, roomLobby, spawnedPlayers, joined);
            }
            else
            {
                await WaitForScenarioCompletion();
            }
        }
        else
        {
            await WaitForScenarioCompletion();
        }
    }

    private async Task RunVictim(
        Main main,
        NetworkConnection connection,
        RoomLobby roomLobby,
        Node spawnedPlayers,
        int initialPeerId)
    {
        await WaitForMarker("victim-disconnect.command");
        main.GetNode<Button>("CanvasLayer/SessionPanel/Layout/DisconnectButton")
            .EmitSignal(BaseButton.SignalName.Pressed);
        await WaitUntil(
            () => connection.State == NetworkConnection.ConnectionState.Disconnected,
            "victim disconnect");
        WriteMarker("victim.disconnected");

        await WaitForMarker("victim-reconnect.command");
        GD.Print(
            "SPECTATOR_E2E_VICTIM_RECONNECT_REQUEST peer_before=" + initialPeerId
            + " connection_state=" + connection.State + ".");
        main.GetNode<Button>("CanvasLayer/SessionPanel/Layout/JoinButton")
            .EmitSignal(BaseButton.SignalName.Pressed);
        await WaitUntil(
            () => connection.IsConnectionEstablished,
            "victim reconnect ENet transport");
        int localPeerId = main.Multiplayer.GetUniqueId();
        GD.Print(
            "SPECTATOR_E2E_VICTIM_RECONNECT_TRANSPORT peer_after=" + localPeerId
            + " state=" + connection.State + ".");
        await WaitUntil(
            () => GetLocalRoomParticipant(roomLobby, localPeerId) is not null,
            "victim room participant snapshot after reconnect");
        RoomParticipant localParticipant = GetLocalRoomParticipant(roomLobby, localPeerId)
            ?? throw new InvalidOperationException(
                "Victim transport reconnected but no room participant was present. " + GetRoomStateDescription(roomLobby, localPeerId));
        GD.Print("SPECTATOR_E2E_VICTIM_RECONNECT_ROOM " + DescribeParticipant(localParticipant)
            + " local_eliminated=" + roomLobby.IsLocalEliminatedPlayer()
            + " local_spectator=" + roomLobby.IsLocalSpectator()
            + " status='" + GetStatusLabel(main).Text + "'.");
        if (localParticipant.Role != RoomRoles.Player
            || !localParticipant.IsConnected
            || !localParticipant.IsEliminated
            || localParticipant.Team != 1
            || localParticipant.Slot != 1)
        {
            throw new InvalidOperationException(
                "Victim transport reconnected but did not resume the eliminated Player identity. "
                + DescribeParticipant(localParticipant)
                + " status='" + GetStatusLabel(main).Text + "'.");
        }
        if (!localParticipant.IsConnected || !localParticipant.IsEliminated
            || localParticipant.Team != 1 || localParticipant.Slot != 1)
        {
            throw new InvalidOperationException(
                "Eliminated Player reconnect did not preserve its Player identity, Team, Slot and eliminated state.");
        }

        AssertEliminatedPlayerHasNoSpawnedCharacter(main, localPeerId);
        int disconnectTargetPeerId = ReadJoinedPeerId("target-disconnect");
        int deathTargetPeerId = ReadJoinedPeerId("target-death");
        int firstExpectedTarget = Math.Min(disconnectTargetPeerId, deathTargetPeerId);
        await WaitForCameraTarget(main, roomLobby, firstExpectedTarget, "initial teammate spectating");
        await CaptureScreenshot("01-victim-reconnected-spectating.png");
        GD.Print(
            "SPECTATOR_E2E_VICTIM_SPECTATING peer_before=" + initialPeerId
            + " peer_after=" + localPeerId
            + " team=" + localParticipant.Team
            + " slot=" + localParticipant.Slot
            + " target=" + firstExpectedTarget + ".");
        WriteMarker("victim.initial-spectating");

        await WaitForMarker("first-target-disconnect.completed");
        int secondExpectedTarget = Math.Max(disconnectTargetPeerId, deathTargetPeerId);
        await WaitForCameraTarget(main, roomLobby, secondExpectedTarget, "camera reassignment after target disconnect");
        await CaptureScreenshot("02-target-disconnect-reassigned.png");
        WriteMarker("victim.target-disconnect-reassigned");

        await WaitForMarker("target-death.completed");
        await WaitUntil(
            () => GetSpectatorTargetPeerId(main) == 0
                && GetStatusLabel(main).Text == "Eliminated. Waiting for a living teammate.",
            "waiting state after final living teammate elimination");
        AssertAllSpectatorCamerasDisabled(main);
        await CaptureScreenshot("03-no-living-teammate-waiting.png");
        WriteMarker("victim.waiting-no-target");

        await WaitForMarker("target-reconnected");
        int restoredTargetPeerId = ReadMarkerPeerId("target-reconnected");
        await WaitForCameraTarget(main, roomLobby, restoredTargetPeerId, "camera recovery after teammate reconnect");
        await CaptureScreenshot("04-teammate-returned-camera-restored.png");
        WriteMarker("victim.camera-restored");
        await WaitForMarker("victim.input-ready");

        main.GetNode<PlayerMovementNetwork>("PlayerMovementNetwork").RpcId(
            1,
            new StringName("SubmitPlayerInput"),
            new Vector2(0.0f, -1.0f),
            0.0f);
        main.GetNode<CombatNetwork>("CombatNetwork").RpcId(
            1,
            new StringName("SubmitShotRequest"),
            987654L,
            0.0f);
        WriteMarker("victim.input-attempts");
        await WaitForScenarioCompletion();
    }

    private async Task RunDisconnectTarget(
        Main main,
        NetworkConnection connection,
        RoomLobby roomLobby,
        Node spawnedPlayers,
        RoomParticipant initialParticipant)
    {
        int initialPeerId = initialParticipant.PeerId;
        await WaitForMarker(_role + ".disconnect.command", ScenarioCompletionTimeoutMilliseconds);
        main.GetNode<Button>("CanvasLayer/SessionPanel/Layout/DisconnectButton")
            .EmitSignal(BaseButton.SignalName.Pressed);
        await WaitUntil(
            () => connection.State == NetworkConnection.ConnectionState.Disconnected,
            "living teammate disconnect");
        WriteMarker(_role + ".disconnected");

        await WaitForMarker(_role + ".reconnect.command", ScenarioCompletionTimeoutMilliseconds);
        main.GetNode<Button>("CanvasLayer/SessionPanel/Layout/JoinButton")
            .EmitSignal(BaseButton.SignalName.Pressed);
        await WaitUntil(
            () => connection.IsConnectionEstablished
                && roomLobby.GetPlayerSnapshot().Any(participant =>
                    participant.Team == initialParticipant.Team
                    && participant.Slot == initialParticipant.Slot
                    && participant.IsConnected
                    && !participant.IsEliminated),
            "living teammate reservation resume");

        int resumedPeerId = main.Multiplayer.GetUniqueId();
        await WaitUntil(
            () =>
            {
                PlayerController? replicatedPlayer = GetPlayer(main, resumedPeerId);
                return replicatedPlayer is not null
                    && GodotObject.IsInstanceValid(replicatedPlayer)
                    && replicatedPlayer.IsInsideTree();
            },
            "reconnected teammate Player replication");

        RoomParticipant resumed = GetLocalParticipant(roomLobby, resumedPeerId);
        PlayerController player = GetPlayer(main, resumedPeerId)
            ?? throw new InvalidOperationException(
                "Reconnected teammate Player replica disappeared after the replication wait.");
        if (resumed.Team != initialParticipant.Team
            || resumed.Slot != initialParticipant.Slot
            || resumed.IsEliminated
            || !player.IsAlive
            || !player.IsControllable)
        {
            throw new InvalidOperationException(
                "Reconnected living teammate did not restore a controllable Player with its original Team and Slot.");
        }

        GD.Print(
            "SPECTATOR_E2E_TARGET_RESUMED peer_before=" + initialPeerId
            + " peer_after=" + resumedPeerId
            + " team=" + resumed.Team
            + " slot=" + resumed.Slot
            + " client_replica_controllable=true.");
        WriteMarker(_role + ".reconnected", resumedPeerId + "|" + resumed.Team + "|" + resumed.Slot);
        await WaitForScenarioCompletion();
    }

    private async Task WaitForCameraTarget(
        Main main,
        RoomLobby roomLobby,
        int expectedPeerId,
        string description)
    {
        bool IsTargetReady()
        {
            return GetSpectatorTargetPeerId(main) == expectedPeerId
                && IsCameraEnabled(main, expectedPeerId)
                && GetStatusLabel(main).Text
                    == "Eliminated. Spectating a living teammate. Use Previous/Next to change target.";
        }

        ulong deadline = Time.GetTicksMsec() + (ulong)TestTimeoutMilliseconds;
        while (!IsTargetReady() && Time.GetTicksMsec() < deadline)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        if (!IsTargetReady())
        {
            throw new TimeoutException(
                "Timed out waiting for " + description + ". "
                + DescribeSpectatorState(main, roomLobby, expectedPeerId));
        }

        AssertEliminatedPlayerHasNoSpawnedCharacter(main, main.Multiplayer.GetUniqueId());
        RoomParticipant target = roomLobby.GetPlayerSnapshot().SingleOrDefault(participant =>
            participant.PeerId == expectedPeerId)
            ?? throw new InvalidOperationException("Camera target is missing from the participant snapshot.");
        if (target.Role != RoomRoles.Player
            || target.Team != 1
            || !target.IsConnected
            || target.IsEliminated)
        {
            throw new InvalidOperationException(
                "Camera target is not a living, connected Player on the eliminated Player's Team. "
                + DescribeSpectatorState(main, roomLobby, expectedPeerId));
        }
    }

    private string DescribeSpectatorState(Main main, RoomLobby roomLobby, int expectedPeerId)
    {
        int localPeerId = main.Multiplayer.GetUniqueId();
        List<RoomParticipant> participants = roomLobby.GetPlayerSnapshot();
        string participantState = string.Join(
            "; ",
            participants.OrderBy(item => item.PeerId).Select(item =>
                item.PeerId + ":team=" + item.Team
                + ",slot=" + item.Slot
                + ",connected=" + item.IsConnected
                + ",eliminated=" + item.IsEliminated));

        string teammateCandidates = string.Join(
            ",",
            roomLobby.GetLivingTeammatePeerIds(localPeerId));

        string registryState = string.Join(
            "; ",
            GetPlayerRegistry(main).OrderBy(entry => entry.Key).Select(entry =>
            {
                PlayerController player = entry.Value;
                if (!GodotObject.IsInstanceValid(player))
                {
                    return entry.Key + ":invalid-instance";
                }

                bool insideTree = player.IsInsideTree();
                bool alive = insideTree && player.IsAlive;
                bool controllable = insideTree && player.IsControllable;
                bool cameraEnabled = false;
                if (insideTree)
                {
                    Camera2D camera = player.GetNode<Camera2D>("PlayerCamera");
                    cameraEnabled = camera.IsInsideTree() && camera.Enabled;
                }

                return entry.Key + ":owner=" + player.OwnerPeerId
                    + ",team=" + player.TeamId
                    + ",inside_tree=" + insideTree
                    + ",alive=" + alive
                    + ",controllable=" + controllable
                    + ",camera_enabled=" + cameraEnabled;
            }));

        string scenePlayers = string.Join(
            "; ",
            main.GetNode<Node>("TestArena/SpawnedPlayers").GetChildren()
                .OfType<PlayerController>()
                .Select(player =>
                {
                    bool valid = GodotObject.IsInstanceValid(player);
                    return valid
                        ? player.OwnerPeerId + ":team=" + player.TeamId
                            + ",inside_tree=" + player.IsInsideTree()
                            + ",alive=" + player.IsAlive
                        : "invalid-instance";
                }));

        return "local_peer=" + localPeerId
            + ",local_eliminated=" + roomLobby.IsLocalEliminatedPlayer()
            + ",local_room_spectator=" + roomLobby.IsLocalSpectator()
            + ",expected_target=" + expectedPeerId
            + ",actual_target=" + GetSpectatorTargetPeerId(main)
            + ",status='" + GetStatusLabel(main).Text + "'"
            + ",teammate_candidates=[" + teammateCandidates + "]"
            + ",participants=[" + participantState + "]"
            + ",player_registry=[" + registryState + "]"
            + ",spawned_players=[" + scenePlayers + "]";
    }

    private async Task WaitForScenarioCompletion()
    {
        ulong deadline = Time.GetTicksMsec() + (ulong)ScenarioCompletionTimeoutMilliseconds;
        while (!File.Exists(StatePath("scenario.done"))
            && !File.Exists(StatePath("scenario.failed"))
            && Time.GetTicksMsec() < deadline)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        if (File.Exists(StatePath("scenario.failed")))
        {
            throw new InvalidOperationException(
                "Host scenario failed: " + File.ReadAllText(StatePath("scenario.failed")));
        }

        if (!File.Exists(StatePath("scenario.done")))
        {
            throw new TimeoutException("Timed out waiting for the Host scenario to complete.");
        }
    }

    private async Task WaitUntil(
        Func<bool> condition,
        string description,
        int timeoutMilliseconds = TestTimeoutMilliseconds)
    {
        ulong deadline = Time.GetTicksMsec() + (ulong)timeoutMilliseconds;
        while (!condition() && Time.GetTicksMsec() < deadline)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        if (!condition())
        {
            throw new TimeoutException("Timed out waiting for " + description + ".");
        }
    }

    private async Task WaitForMarker(
        string marker,
        int timeoutMilliseconds = TestTimeoutMilliseconds)
    {
        await WaitUntil(
            () => File.Exists(StatePath(marker)) || File.Exists(StatePath("scenario.failed")),
            "marker " + marker,
            timeoutMilliseconds);
        string failurePath = StatePath("scenario.failed");
        if (File.Exists(failurePath) && !File.Exists(StatePath(marker)))
        {
            throw new InvalidOperationException(
                "Another process failed before marker '" + marker + "': " + File.ReadAllText(failurePath));
        }
    }

    private async Task WaitForFrames(int frameCount)
    {
        for (int frame = 0; frame < frameCount; frame++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private async Task CaptureScreenshot(string fileName)
    {
        await WaitForFrames(ScreenshotSettleFrames);
        Image image = GetViewport().GetTexture().GetImage();
        if (image.IsEmpty() || image.GetWidth() < 640 || image.GetHeight() < 360)
        {
            throw new InvalidOperationException(
                "Rendered spectator viewport is empty or too small: "
                + image.GetWidth() + "x" + image.GetHeight() + ".");
        }

        string outputPath = Path.GetFullPath(Path.Combine(_artifactDirectory, fileName));
        Error result = image.SavePng(outputPath);
        if (result != Error.Ok)
        {
            throw new InvalidOperationException("Could not save screenshot " + outputPath + ": " + result + ".");
        }

        FileInfo file = new(outputPath);
        if (!file.Exists || file.Length < 1_024)
        {
            throw new InvalidOperationException("Screenshot was not written correctly: " + outputPath + ".");
        }

        GD.Print(
            "SPECTATOR_E2E_SCREENSHOT " + fileName
            + " " + image.GetWidth() + "x" + image.GetHeight()
            + " bytes=" + file.Length + ".");
    }

    private void ApplyLethalDamage(PlayerController player)
    {
        PlayerHealth health = player.GetNode<PlayerHealth>("Health");
        if (health.CurrentHealth <= 0)
        {
            throw new InvalidOperationException("Test attempted to eliminate a Player that was already dead.");
        }

        player.TakeDamage(new DamageInfo(
            health.CurrentHealth,
            player,
            player.GlobalPosition,
            Vector2.Zero));
    }

    private void AssertParticipant(
        RoomLobby roomLobby,
        int peerId,
        int team,
        int slot,
        bool connected,
        bool eliminated,
        string description)
    {
        RoomParticipant participant = GetParticipant(roomLobby, peerId);
        if (participant.Role != RoomRoles.Player
            || participant.Team != team
            || participant.Slot != slot
            || participant.IsConnected != connected
            || participant.IsEliminated != eliminated)
        {
            throw new InvalidOperationException(
                description + " participant mismatch: peer=" + participant.PeerId
                + " team=" + participant.Team + " slot=" + participant.Slot
                + " connected=" + participant.IsConnected
                + " eliminated=" + participant.IsEliminated + ".");
        }
    }

    private void AssertRoleParticipant(RoomLobby roomLobby, string role, int expectedTeam, int expectedSlot)
    {
        string[] values = File.ReadAllText(StatePath(role + ".joined")).Split('|');
        if (values.Length != 3
            || !int.TryParse(values[0], out int peerId)
            || !int.TryParse(values[1], out int team)
            || !int.TryParse(values[2], out int slot))
        {
            throw new InvalidOperationException("Invalid participant marker for " + role + ".");
        }

        if (team != expectedTeam || slot != expectedSlot)
        {
            throw new InvalidOperationException(
                role + " joined unexpected Team/Slot " + team + "/" + slot
                + "; expected " + expectedTeam + "/" + expectedSlot + ".");
        }

        AssertParticipant(roomLobby, peerId, expectedTeam, expectedSlot, true, false, role);
    }

    private int ReadJoinedPeerId(string role)
    {
        string[] values = File.ReadAllText(StatePath(role + ".joined")).Split('|');
        if (values.Length != 3 || !int.TryParse(values[0], out int peerId))
        {
            throw new InvalidOperationException("Invalid participant marker for " + role + ".");
        }

        return peerId;
    }

    private int ReadMarkerPeerId(string marker)
    {
        string[] values = File.ReadAllText(StatePath(marker)).Split('|');
        if (values.Length != 3 || !int.TryParse(values[0], out int peerId))
        {
            throw new InvalidOperationException("Invalid participant marker: " + marker);
        }

        return peerId;
    }

    private RoomParticipant? GetLocalRoomParticipant(RoomLobby roomLobby, int peerId)
    {
        FieldInfo field = typeof(RoomLobby).GetField(
            "_membership",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Could not inspect RoomLobby participant membership.");
        RoomMembership membership = field.GetValue(roomLobby) as RoomMembership
            ?? throw new InvalidOperationException("RoomLobby membership has an unexpected type.");
        return membership.TryGetParticipant(peerId, out RoomParticipant? participant)
            ? participant
            : null;
    }

    private string GetRoomStateDescription(RoomLobby roomLobby, int peerId)
    {
        RoomParticipant? participant = GetLocalRoomParticipant(roomLobby, peerId);
        return participant is null
            ? "No participant snapshot for local PeerId " + peerId + "."
            : DescribeParticipant(participant);
    }

    private static string DescribeParticipant(RoomParticipant participant)
    {
        return "peer=" + participant.PeerId
            + " role=" + participant.Role
            + " team=" + participant.Team
            + " slot=" + participant.Slot
            + " connected=" + participant.IsConnected
            + " eliminated=" + participant.IsEliminated;
    }

    private RoomParticipant GetParticipant(RoomLobby roomLobby, int peerId)
    {
        return roomLobby.GetPlayerSnapshot().SingleOrDefault(participant => participant.PeerId == peerId)
            ?? throw new InvalidOperationException("No participant exists for PeerId " + peerId + ".");
    }

    private RoomParticipant FindParticipantByTeamSlot(RoomLobby roomLobby, int team, int slot)
    {
        return roomLobby.GetPlayerSnapshot().SingleOrDefault(participant =>
                participant.Role == RoomRoles.Player
                && participant.Team == team
                && participant.Slot == slot)
            ?? throw new InvalidOperationException(
                "No participant exists at Team " + team + " Slot " + slot + ".");
    }

    private RoomParticipant GetLocalParticipant(RoomLobby roomLobby, int localPeerId)
    {
        return GetParticipant(roomLobby, localPeerId);
    }

    private PlayerController? GetPlayer(Main main, int peerId)
    {
        Dictionary<int, PlayerController> registry = GetPlayerRegistry(main);
        if (!registry.TryGetValue(peerId, out PlayerController? player)
            || !GodotObject.IsInstanceValid(player)
            || !player.IsInsideTree())
        {
            return null;
        }

        return player;
    }

    private Dictionary<int, PlayerController> GetPlayerRegistry(Main main)
    {
        FieldInfo field = typeof(Main).GetField(
            "_playersByPeer",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Could not inspect Main Player registry.");
        return field.GetValue(main) as Dictionary<int, PlayerController>
            ?? throw new InvalidOperationException("Main Player registry has an unexpected type.");
    }

    private int GetSpectatorTargetPeerId(Main main)
    {
        FieldInfo field = typeof(Main).GetField(
            "_spectatorTargetPeerId",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Could not inspect Main spectator target.");
        return (int)(field.GetValue(main)
            ?? throw new InvalidOperationException("Spectator target field is null."));
    }

    private Label GetStatusLabel(Main main)
    {
        return main.GetNode<Label>("RoomLobby/LobbyPanel/Layout/Status");
    }

    private bool IsCameraEnabled(Main main, int peerId)
    {
        PlayerController player = GetPlayer(main, peerId)
            ?? throw new InvalidOperationException("Camera target Player node is not in the SceneTree.");
        Camera2D camera = player.GetNode<Camera2D>("PlayerCamera");
        return player.IsInsideTree() && camera.IsInsideTree() && camera.Enabled;
    }

    private void AssertAllSpectatorCamerasDisabled(Main main)
    {
        foreach (PlayerController player in GetPlayerRegistry(main).Values)
        {
            if (!GodotObject.IsInstanceValid(player) || !player.IsInsideTree())
            {
                continue;
            }

            Camera2D camera = player.GetNode<Camera2D>("PlayerCamera");
            if (camera.Enabled)
            {
                throw new InvalidOperationException(
                    "A stale Player spectator camera remained enabled while no living teammate exists.");
            }
        }
    }

    private void AssertEliminatedPlayerHasNoSpawnedCharacter(Main main, int peerId)
    {
        if (GetPlayerRegistry(main).ContainsKey(peerId)
            || main.GetNode<Node>("TestArena/SpawnedPlayers").GetChildren()
                .OfType<PlayerController>().Any(player => player.OwnerPeerId == peerId))
        {
            throw new InvalidOperationException(
                "Eliminated participant still has a spawned/registered Player character.");
        }
    }

    private Dictionary<int, (int Health, Vector2 Position)> CaptureLivingPlayerState(Main main)
    {
        Dictionary<int, (int Health, Vector2 Position)> state = new();
        foreach (KeyValuePair<int, PlayerController> entry in GetPlayerRegistry(main))
        {
            PlayerController player = entry.Value;
            if (!GodotObject.IsInstanceValid(player) || !player.IsInsideTree() || !player.IsAlive)
            {
                continue;
            }

            state[entry.Key] = (
                player.GetNode<PlayerHealth>("Health").CurrentHealth,
                player.GlobalPosition);
        }

        return state;
    }

    private (int Team, int Slot) ExpectedTeamSlot(string role)
    {
        return role switch
        {
            "target-disconnect" => (1, 0),
            "ally-a1" => (0, 1),
            "victim" => (1, 1),
            "ally-a2" => (0, 2),
            "target-death" => (1, 2),
            _ => throw new InvalidOperationException("Unknown role: " + role)
        };
    }

    private string StatePath(string name)
    {
        return Path.Combine(_stateDirectory, name);
    }

    private void WriteMarker(string name, string contents = "ok")
    {
        File.WriteAllText(StatePath(name), contents);
        GD.Print("SPECTATOR_E2E_MARKER " + name);
    }

    private void WriteSummaryLine(string line)
    {
        File.AppendAllText(
            Path.Combine(_artifactDirectory, "scenario-summary.txt"),
            line + System.Environment.NewLine);
    }

    private static string GetUserArgument(string name)
    {
        string prefix = name + "=";
        string? value = OS.GetCmdlineUserArgs().FirstOrDefault(
            argument => argument.StartsWith(prefix, StringComparison.Ordinal));
        return value is null ? string.Empty : value.Substring(prefix.Length);
    }
}
