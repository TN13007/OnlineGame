using System;
using System.IO;
using System.Linq;
using System.Threading.Tasks;
using Godot;

public partial class NetworkPeerIntegrationTest : Node
{
    private const int ServerPort = 7000;
    private const int TestTimeoutMilliseconds = 20_000;
    private const int WinningScore = 7;

    public override void _Ready()
    {
        Callable.From(RunTest).CallDeferred();
    }

    private async void RunTest()
    {
        try
        {
            string role = GetUserArgument("--role");
            string readyFile = GetUserArgument("--ready-file");
            if (string.IsNullOrWhiteSpace(readyFile))
            {
                throw new InvalidOperationException("The --ready-file argument is required.");
            }

            PackedScene mainScene = GD.Load<PackedScene>("res://scenes/main.tscn")
                ?? throw new InvalidOperationException("Could not load the main scene.");
            Node main = mainScene.Instantiate();
            AddChild(main);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            NetworkConnection connection = main.GetNode<NetworkConnection>("NetworkConnection");
            RoomLobby roomLobby = main.GetNode<RoomLobby>("RoomLobby");
            RoundController roundController = main.GetNode<RoundController>("RoundController");
            Node spawnedPlayers = main.GetNode<Node>("TestArena/SpawnedPlayers");

            if (role == "host")
            {
                await RunHost(main, connection, roomLobby, roundController, spawnedPlayers, readyFile);
            }
            else if (role == "client")
            {
                await RunClient(main, connection, roomLobby, roundController, spawnedPlayers, readyFile);
            }
            else
            {
                throw new InvalidOperationException($"Unknown test role '{role}'.");
            }

            GD.Print($"PASS: separate-process Match/Round integration ({role}).");
            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"Separate-process Match/Round integration failed: {exception}");
            GetTree().Quit(1);
        }
    }

    private async Task RunHost(
        Node main,
        NetworkConnection connection,
        RoomLobby roomLobby,
        RoundController roundController,
        Node spawnedPlayers,
        string readyFile)
    {
        Button hostButton = main.GetNode<Button>("CanvasLayer/SessionPanel/Layout/HostButton");
        hostButton.EmitSignal(BaseButton.SignalName.Pressed);

        await WaitUntil(
            () => connection.IsServer && roomLobby.IsSessionActive,
            "host session startup");

        GD.Print("E2E_HOST_READY");

        await WaitUntil(
            () => roomLobby.GetPlayerPeerIds().Count == 2,
            "client joining as a Player");

        AssertTeamAssignments(main, roomLobby);
        roundController.PrepareDurationSeconds = 0.25;
        roundController.ResultDurationSeconds = 3.0;

        main.GetNode<Button>("RoomLobby/LobbyPanel/Layout/Actions/LineupLockButton")
            .EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        main.GetNode<Button>("RoomLobby/LobbyPanel/Layout/Actions/StartMatchButton")
            .EmitSignal(BaseButton.SignalName.Pressed);

        await WaitUntil(
            () => IsTwoPlayerMatchReady(roomLobby, roundController, spawnedPlayers),
            "host Player spawning and Prepare phase");
        await WaitUntil(
            () => File.Exists(readyFile),
            "client confirmation of replicated Players and Prepare phase");

        MatchController matchController = main.GetNode<MatchController>("MatchController");
        RoomParticipant initialTeamBParticipant = GetParticipantForTeam(roomLobby, teamId: 1);
        if (!matchController.HasRoster
            || matchController.MatchPlayerCount != 2
            || !matchController.TryGetMatchPlayerId(
                initialTeamBParticipant.PeerId,
                out int teamBMatchPlayerId))
        {
            throw new InvalidOperationException(
                "The committed MatchRoster did not contain both Players and a stable Team B MatchPlayerId.");
        }

        for (int round = 1; round <= WinningScore; round++)
        {
            await WaitUntil(
                () => roundController.CurrentPhase == GameState.RoundPhase.Combat,
                $"round {round} Combat phase");
            AssertBarrierState(main, combatOpen: true, $"host round {round} Combat");
            await WaitUntil(
                () => File.Exists(Marker(readyFile, $"client-combat-{round}")),
                $"client observing round {round} Combat");

            PlayerController teamAPlayer = GetPlayerForTeam(spawnedPlayers, teamId: 0);
            PlayerHealth health = teamAPlayer.GetNode<PlayerHealth>("Health");
            if (health.CurrentHealth <= 0)
            {
                throw new InvalidOperationException($"Team A Player was not alive at round {round} Combat.");
            }

            // Deterministic server-side elimination: this drives the real health,
            // membership, round-resolution, respawn and replication paths without
            // pretending to test weapon input or combat feel.
            teamAPlayer.TakeDamage(new DamageInfo(
                health.CurrentHealth,
                teamAPlayer,
                teamAPlayer.GlobalPosition,
                Vector2.Zero));

            if (round < WinningScore)
            {
                await WaitUntil(
                    () => roundController.CurrentPhase == GameState.RoundPhase.Result
                        && matchController.TeamBScore == round,
                    $"round {round} Result and Team B score {round}");
                AssertBarrierState(main, combatOpen: false, $"host round {round} Result");
            }
            else
            {
                // Winning the seventh point ends the Match synchronously from the
                // RoundResolved event. Result may be transient and is not a stable
                // state to wait for; assert the committed Match end instead.
                await WaitUntil(
                    () => !roomLobby.IsMatchActive
                        && roundController.CurrentPhase == GameState.RoundPhase.Inactive
                        && spawnedPlayers.GetChildCount() == 0
                        && !matchController.HasRoster
                        && matchController.TeamBScore == WinningScore,
                    "first-to-7 Match completion and Player cleanup");
                AssertBarrierState(main, combatOpen: false, "host after Match completion");
            }

            if (round == 1)
            {
                await WaitUntil(
                    () => File.Exists(Marker(readyFile, "client-result-1")),
                    "client observing first round Result");

                PlayerController reservedPlayer = GetPlayerForTeam(spawnedPlayers, teamId: 1);
                ulong reservedInstanceId = reservedPlayer.GetInstanceId();
                int previousPeerId = reservedPlayer.OwnerPeerId;
                RoomParticipant beforeDisconnect = GetParticipantForTeam(roomLobby, teamId: 1);
                int reservedTeam = beforeDisconnect.Team;
                int reservedSlot = beforeDisconnect.Slot;

                await WaitUntil(
                    () => File.Exists(Marker(readyFile, "client-disconnect-request")),
                    "client requesting reconnect test");
                await WaitUntil(
                    () => !GetParticipantForTeam(roomLobby, teamId: 1).IsConnected,
                    "host reserving the disconnected Player");

                PlayerController disconnectedPlayer = GetPlayerForTeam(spawnedPlayers, teamId: 1);
                if (disconnectedPlayer.GetInstanceId() != reservedInstanceId
                    || !disconnectedPlayer.IsAlive
                    || disconnectedPlayer.IsControllable)
                {
                    throw new InvalidOperationException(
                        "Disconnect did not preserve the same living, non-controllable Player character.");
                }

                GD.Print(
                    $"E2E_HOST_PLAYER_RESERVED peer={previousPeerId} team={reservedTeam} slot={reservedSlot}.");
                WriteMarker(readyFile, "allow-reconnect");

                await WaitUntil(
                    () => File.Exists(Marker(readyFile, "client-reconnected")),
                    "client reconnecting with its reservation");

                RoomParticipant afterReconnect = GetParticipantForTeam(roomLobby, teamId: 1);
                PlayerController resumedPlayer = GetPlayerForTeam(spawnedPlayers, teamId: 1);
                if (!afterReconnect.IsConnected
                    || afterReconnect.Team != reservedTeam
                    || afterReconnect.Slot != reservedSlot
                    || resumedPlayer.GetInstanceId() != reservedInstanceId
                    || resumedPlayer.OwnerPeerId != afterReconnect.PeerId
                    || !resumedPlayer.IsControllable
                    || !resumedPlayer.IsAlive
                    || !matchController.TryGetMatchPlayerId(afterReconnect.PeerId, out int reboundMatchPlayerId)
                    || reboundMatchPlayerId != teamBMatchPlayerId
                    || !matchController.TryGetPeerId(teamBMatchPlayerId, out int mappedPeerId)
                    || mappedPeerId != afterReconnect.PeerId
                    || (afterReconnect.PeerId != previousPeerId
                        && matchController.TryGetMatchPlayerId(previousPeerId, out _)))
                {
                    throw new InvalidOperationException(
                        "Reconnect did not restore the same living Player with its original Team/Slot.");
                }

                GD.Print(
                    $"E2E_HOST_PLAYER_RESUMED peer={afterReconnect.PeerId} team={afterReconnect.Team} slot={afterReconnect.Slot} same_instance=true.");
                roundController.ResultDurationSeconds = 0.4;
            }
            else if (round < WinningScore)
            {
                await WaitUntil(
                    () => File.Exists(Marker(readyFile, $"client-result-{round}")),
                    $"client observing round {round} Result");
            }

            if (round < WinningScore)
            {
                await WaitUntil(
                    () => roundController.CurrentPhase == GameState.RoundPhase.Prepare,
                    $"round {round + 1} Prepare phase");
                await WaitUntil(
                    () => spawnedPlayers.GetChildCount() == 2
                        && GetPlayerForTeam(spawnedPlayers, 0).IsAlive
                        && GetPlayerForTeam(spawnedPlayers, 1).IsAlive,
                    $"both Players reset for round {round + 1}");

                AssertBarrierState(main, combatOpen: false, $"host round {round + 1} Prepare");
                int expectedTeamASide = (round / SideRotation.RoundsPerSide) % 2;
                await WaitUntil(
                    () => IsPlayerAtSpawnSide(main, spawnedPlayers, 0, expectedTeamASide),
                    $"host Team A on physical side {expectedTeamASide} after round {round}");
                await WaitUntil(
                    () => IsPlayerAtSpawnSide(main, spawnedPlayers, 1, 1 - expectedTeamASide),
                    $"host Team B on physical side {1 - expectedTeamASide} after round {round}");
                AssertPlayerAtSpawnSide(
                    main,
                    spawnedPlayers,
                    teamId: 0,
                    expectedSide: expectedTeamASide,
                    context: $"host Team A after round {round}");
                AssertPlayerAtSpawnSide(
                    main,
                    spawnedPlayers,
                    teamId: 1,
                    expectedSide: 1 - expectedTeamASide,
                    context: $"host Team B after round {round}");

                await WaitUntil(
                    () => File.Exists(Marker(readyFile, $"client-prepare-{round}")),
                    $"client observing round {round + 1} Prepare and spawn positions");
                GD.Print(
                    $"E2E_HOST_ROUND_COMPLETE round={round} score={matchController.TeamAScore}-{matchController.TeamBScore} teamA_side={expectedTeamASide}.");
            }
        }

        await WaitUntil(
            () => !roomLobby.IsMatchActive
                && roundController.CurrentPhase == GameState.RoundPhase.Inactive
                && spawnedPlayers.GetChildCount() == 0,
            "Match ending at first-to-7 with Player cleanup");

        if (matchController.TeamAScore != 0 || matchController.TeamBScore != WinningScore)
        {
            throw new InvalidOperationException(
                $"First-to-7 produced an unexpected final score: {matchController.TeamAScore}-{matchController.TeamBScore}.");
        }

        await WaitUntil(
            () => File.Exists(Marker(readyFile, "client-match-ended")),
            "client observing Match completion");
        GD.Print("E2E_HOST_MATCH_COMPLETE score=0-7.");

        main.GetNode<Button>("CanvasLayer/SessionPanel/Layout/DisconnectButton")
            .EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GD.Print("E2E_HOST_DISCONNECTED");
    }

    private async Task RunClient(
        Node main,
        NetworkConnection connection,
        RoomLobby roomLobby,
        RoundController roundController,
        Node spawnedPlayers,
        string readyFile)
    {
        main.GetNode<LineEdit>("CanvasLayer/SessionPanel/Layout/AddressInput").Text = "127.0.0.1";
        main.GetNode<Button>("CanvasLayer/SessionPanel/Layout/JoinButton")
            .EmitSignal(BaseButton.SignalName.Pressed);

        await WaitUntil(
            () => connection.IsConnectionEstablished,
            "client ENet connection");

        await WaitUntil(
            () => IsTwoPlayerMatchReady(roomLobby, roundController, spawnedPlayers),
            "room snapshot, replicated Players and Prepare phase");
        AssertClientIsTeamB(main, roomLobby, spawnedPlayers);
        File.WriteAllText(readyFile, "client-ready");
        GD.Print("E2E_CLIENT_MATCH_READY team=1.");

        for (int round = 1; round <= WinningScore; round++)
        {
            await WaitUntil(
                () => roundController.CurrentPhase == GameState.RoundPhase.Combat,
                $"client observing round {round} Combat phase");
            AssertBarrierState(main, combatOpen: true, $"client round {round} Combat");
            WriteMarker(readyFile, $"client-combat-{round}");

            if (round == 1)
            {
                await WaitUntil(
                    () => roundController.CurrentPhase == GameState.RoundPhase.Result,
                    "client observing first round Result");
                AssertBarrierState(main, combatOpen: false, "client first round Result");
                WriteMarker(readyFile, "client-result-1");

                main.GetNode<Button>("CanvasLayer/SessionPanel/Layout/DisconnectButton")
                    .EmitSignal(BaseButton.SignalName.Pressed);
                await WaitUntil(
                    () => connection.State == NetworkConnection.ConnectionState.Disconnected,
                    "client manual disconnect during Result");
                WriteMarker(readyFile, "client-disconnect-request");

                await WaitUntil(
                    () => File.Exists(Marker(readyFile, "allow-reconnect")),
                    "host allowing reserved Player reconnect");
                main.GetNode<Button>("CanvasLayer/SessionPanel/Layout/JoinButton")
                    .EmitSignal(BaseButton.SignalName.Pressed);

                await WaitUntil(
                    () => IsResumedClientReady(main, roomLobby, spawnedPlayers),
                    "client restoring the reserved Player identity");
                WriteMarker(readyFile, "client-reconnected");
                GD.Print(
                    $"E2E_CLIENT_PLAYER_RESUMED peer={main.Multiplayer.GetUniqueId()} team=1.");

                await WaitUntil(
                    () => roundController.CurrentPhase == GameState.RoundPhase.Prepare,
                    "client observing Prepare after reconnect");
                AssertBarrierState(main, combatOpen: false, "client Prepare after reconnect");
                await WaitUntil(
                    () => IsPlayerAtSpawnSide(main, spawnedPlayers, 1, expectedSide: 1),
                    "client Team B position on the expected spawn side after round 1");
                AssertClientTeamBSpawnSide(main, spawnedPlayers, expectedSide: 1, "client after round 1");
                WriteMarker(readyFile, "client-prepare-1");
                continue;
            }

            if (round < WinningScore)
            {
                await WaitUntil(
                    () => roundController.CurrentPhase == GameState.RoundPhase.Result,
                    $"client observing round {round} Result");
                AssertBarrierState(main, combatOpen: false, $"client round {round} Result");
                WriteMarker(readyFile, $"client-result-{round}");

                await WaitUntil(
                    () => roundController.CurrentPhase == GameState.RoundPhase.Prepare,
                    $"client observing round {round + 1} Prepare");
                AssertBarrierState(main, combatOpen: false, $"client round {round + 1} Prepare");

                int expectedTeamASide = (round / SideRotation.RoundsPerSide) % 2;
                await WaitUntil(
                    () => IsPlayerAtSpawnSide(main, spawnedPlayers, 1, 1 - expectedTeamASide),
                    $"client Team B position on the expected spawn side after round {round}");
                AssertClientTeamBSpawnSide(
                    main,
                    spawnedPlayers,
                    expectedSide: 1 - expectedTeamASide,
                    context: $"client after round {round}");
                WriteMarker(readyFile, $"client-prepare-{round}");
            }
            else
            {
                await WaitUntil(
                    () => !roomLobby.IsMatchActive
                        && roundController.CurrentPhase == GameState.RoundPhase.Inactive
                        && spawnedPlayers.GetChildCount() == 0,
                    "client observing first-to-7 Match completion and Player cleanup");
                AssertBarrierState(main, combatOpen: false, "client after Match completion");
                WriteMarker(readyFile, "client-match-ended");
                GD.Print("E2E_CLIENT_MATCH_COMPLETE.");
            }
        }

        await WaitUntil(
            () => connection.State == NetworkConnection.ConnectionState.Reconnecting,
            "client detecting host shutdown after Match completion");
        GD.Print("E2E_CLIENT_DETECTED_HOST_LOSS");
    }

    private static bool IsTwoPlayerMatchReady(
        RoomLobby roomLobby,
        RoundController roundController,
        Node spawnedPlayers)
    {
        return roomLobby.IsMatchActive
            && roomLobby.GetPlayerPeerIds().Count == 2
            && spawnedPlayers.GetChildCount() == 2
            && roundController.CurrentPhase == GameState.RoundPhase.Prepare;
    }

    private static bool IsResumedClientReady(
        Node main,
        RoomLobby roomLobby,
        Node spawnedPlayers)
    {
        if (!roomLobby.IsMatchActive
            || roomLobby.GetPlayerPeerIds().Count != 2
            || spawnedPlayers.GetChildCount() != 2)
        {
            return false;
        }

        int localPeerId = main.Multiplayer.GetUniqueId();
        return roomLobby.GetPlayerSnapshot().Any(participant =>
                participant.Role == RoomRoles.Player
                && participant.Team == 1
                && participant.IsConnected
                && participant.PeerId == localPeerId)
            && spawnedPlayers.GetChildren().OfType<PlayerController>().Any(player =>
                player.TeamId == 1
                && player.OwnerPeerId == localPeerId
                && player.IsControllable
                && player.IsAlive);
    }

    private static void AssertTeamAssignments(Node main, RoomLobby roomLobby)
    {
        int hostPeerId = main.Multiplayer.GetUniqueId();
        RoomParticipant host = GetParticipantForTeam(roomLobby, 0);
        RoomParticipant client = GetParticipantForTeam(roomLobby, 1);
        if (host.PeerId != hostPeerId || !host.IsConnected || !client.IsConnected)
        {
            throw new InvalidOperationException(
                "Expected the host to be Team A and the connected remote Player to be Team B.");
        }
    }

    private static void AssertClientIsTeamB(Node main, RoomLobby roomLobby, Node spawnedPlayers)
    {
        int localPeerId = main.Multiplayer.GetUniqueId();
        RoomParticipant localParticipant = GetParticipantForTeam(roomLobby, 1);
        PlayerController localPlayer = GetPlayerForTeam(spawnedPlayers, 1);
        if (localParticipant.PeerId != localPeerId
            || !localParticipant.IsConnected
            || localParticipant.Slot != 0
            || localPlayer.OwnerPeerId != localPeerId
            || !localPlayer.IsControllable)
        {
            throw new InvalidOperationException(
                "The remote client did not receive its expected Team B Player identity.");
        }
    }

    private static RoomParticipant GetParticipantForTeam(RoomLobby roomLobby, int teamId)
    {
        return roomLobby.GetPlayerSnapshot().SingleOrDefault(participant =>
                participant.Role == RoomRoles.Player && participant.Team == teamId)
            ?? throw new InvalidOperationException($"No Player participant exists for Team {teamId}.");
    }

    private static PlayerController? TryGetPlayerForTeam(Node spawnedPlayers, int teamId)
    {
        PlayerController? result = null;
        foreach (Node child in spawnedPlayers.GetChildren())
        {
            if (child is not PlayerController player || player.TeamId != teamId)
            {
                continue;
            }

            if (result is not null)
            {
                throw new InvalidOperationException(
                    $"More than one Player character exists for Team {teamId}.");
            }

            result = player;
        }

        return result;
    }

    private static PlayerController GetPlayerForTeam(Node spawnedPlayers, int teamId)
    {
        return TryGetPlayerForTeam(spawnedPlayers, teamId)
            ?? throw new InvalidOperationException($"No spawned Player character exists for Team {teamId}.");
    }

    private static void AssertBarrierState(Node main, bool combatOpen, string context)
    {
        CollisionShape2D teamACollision = main
            .GetNode<StaticBody2D>("TestArena/TeamABarrier")
            .GetNode<CollisionShape2D>("CollisionShape2D");
        Polygon2D teamAVisual = main
            .GetNode<StaticBody2D>("TestArena/TeamABarrier")
            .GetNode<Polygon2D>("Visual");
        CollisionShape2D teamBCollision = main
            .GetNode<StaticBody2D>("TestArena/TeamBBarrier")
            .GetNode<CollisionShape2D>("CollisionShape2D");
        Polygon2D teamBVisual = main
            .GetNode<StaticBody2D>("TestArena/TeamBBarrier")
            .GetNode<Polygon2D>("Visual");

        if (teamACollision.Disabled != combatOpen
            || teamBCollision.Disabled != combatOpen
            || teamAVisual.Visible == combatOpen
            || teamBVisual.Visible == combatOpen)
        {
            throw new InvalidOperationException(
                $"{context}: barrier collision/visibility did not match the round phase.");
        }
    }

    private static bool IsPlayerAtSpawnSide(
        Node main,
        Node spawnedPlayers,
        int teamId,
        int expectedSide)
    {
        PlayerController? player = TryGetPlayerForTeam(spawnedPlayers, teamId);
        if (player is null)
        {
            return false;
        }

        string expectedSideName = expectedSide == 0 ? "TeamA" : "TeamB";
        string otherSideName = expectedSide == 0 ? "TeamB" : "TeamA";
        Vector2 expectedPosition = main
            .GetNode<Marker2D>($"TestArena/SpawnPoints/{expectedSideName}/Spawn1")
            .Position;
        Vector2 otherSidePosition = main
            .GetNode<Marker2D>($"TestArena/SpawnPoints/{otherSideName}/Spawn1")
            .Position;
        float expectedDistance = player.Position.DistanceTo(expectedPosition);
        float otherSideDistance = player.Position.DistanceTo(otherSidePosition);

        // Position can move slightly while the first authoritative input/physics
        // update settles after a phase transition. The acceptance is the correct
        // physical spawn region, not sub-pixel equality with the marker.
        return expectedDistance <= 40.0f && expectedDistance < otherSideDistance;
    }

    private static void AssertPlayerAtSpawnSide(
        Node main,
        Node spawnedPlayers,
        int teamId,
        int expectedSide,
        string context)
    {
        if (!IsPlayerAtSpawnSide(main, spawnedPlayers, teamId, expectedSide))
        {
            PlayerController player = GetPlayerForTeam(spawnedPlayers, teamId);
            string sideName = expectedSide == 0 ? "TeamA" : "TeamB";
            Vector2 expectedPosition = main
                .GetNode<Marker2D>($"TestArena/SpawnPoints/{sideName}/Spawn1")
                .Position;
            throw new InvalidOperationException(
                $"{context}: Team {teamId} at {player.Position}, expected physical side {expectedSide} near {expectedPosition}.");
        }

        PlayerController actualPlayer = GetPlayerForTeam(spawnedPlayers, teamId);
        GD.Print(
            $"E2E_SPAWN_SIDE team={teamId} side={expectedSide} position={actualPlayer.Position}.");
    }

    private static void AssertClientTeamBSpawnSide(
        Node main,
        Node spawnedPlayers,
        int expectedSide,
        string context)
    {
        AssertPlayerAtSpawnSide(main, spawnedPlayers, teamId: 1, expectedSide, context);
    }

    private static string Marker(string readyFile, string suffix)
    {
        return $"{readyFile}.{suffix}";
    }

    private static void WriteMarker(string readyFile, string suffix)
    {
        File.WriteAllText(Marker(readyFile, suffix), "ok");
    }

    private async Task WaitUntil(Func<bool> condition, string description)
    {
        ulong deadline = Time.GetTicksMsec() + TestTimeoutMilliseconds;
        while (!condition() && Time.GetTicksMsec() < deadline)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }

        if (!condition())
        {
            throw new TimeoutException($"Timed out waiting for {description}.");
        }
    }

    private static string GetUserArgument(string name)
    {
        string prefix = $"{name}=";
        string? argument = OS.GetCmdlineUserArgs().FirstOrDefault(
            item => item.StartsWith(prefix, StringComparison.Ordinal));
        return argument is null ? string.Empty : argument.Substring(prefix.Length);
    }
}
