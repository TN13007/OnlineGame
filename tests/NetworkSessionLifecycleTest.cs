using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using Godot;

public partial class NetworkSessionLifecycleTest : Node
{
    public override void _Ready()
    {
        Callable.From(RunTest).CallDeferred();
    }

    private async void RunTest()
    {
        try
        {
            AssertRoomSubsystems();
            AssertEliminatedSpectatingEligibility();
            AssertEliminatedSpectatorCamera();
            AssertPlayerReservations();
            AssertMatchRoundSystems();

            PackedScene mainScene = GD.Load<PackedScene>("res://scenes/main.tscn")
                ?? throw new InvalidOperationException("Could not load the main scene.");

            Node main = mainScene.Instantiate();
            AddChild(main);

            NetworkConnection networkConnection = main.GetNode<NetworkConnection>("NetworkConnection");
            main.GetNode<PlayerMovementNetwork>("PlayerMovementNetwork");
            if (networkConnection.State != NetworkConnection.ConnectionState.Disconnected)
            {
                throw new InvalidOperationException("NetworkConnection did not start disconnected.");
            }

            LineEdit addressInput = main.GetNode<LineEdit>(
                "CanvasLayer/SessionPanel/Layout/AddressInput");
            Button hostButton = main.GetNode<Button>(
                "CanvasLayer/SessionPanel/Layout/HostButton");
            Button joinButton = main.GetNode<Button>(
                "CanvasLayer/SessionPanel/Layout/JoinButton");
            Button disconnectButton = main.GetNode<Button>(
                "CanvasLayer/SessionPanel/Layout/DisconnectButton");
            Label status = main.GetNode<Label>(
                "CanvasLayer/SessionPanel/Layout/SessionStatus");
            Node spawnedPlayers = main.GetNode<Node>("TestArena/SpawnedPlayers");
            GameState gameState = main.GetNode<GameState>("GameState");
            RoundController roundController = main.GetNode<RoundController>("RoundController");
            RoomLobby roomLobby = main.GetNode<RoomLobby>("RoomLobby");
            roundController.PrepareDurationSeconds = 0.1;
            roundController.ResultDurationSeconds = 0.1;

            addressInput.Text = "127.0.0.1";
            joinButton.EmitSignal(BaseButton.SignalName.Pressed);

            if (networkConnection.State != NetworkConnection.ConnectionState.Connecting)
            {
                throw new InvalidOperationException("NetworkConnection did not enter Connecting after Join.");
            }

            if (!status.Text.StartsWith("Connecting"))
            {
                throw new InvalidOperationException(
                    $"Client session did not start: {status.Text}");
            }

            disconnectButton.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            AssertSessionDestroyed(main, spawnedPlayers, status, roundController);

            // Let a failed connection callback close an already-inactive ENet peer.
            joinButton.EmitSignal(BaseButton.SignalName.Pressed);
            ulong connectionFailureDeadline = Time.GetTicksMsec() + 15_000;
            while (!IsConnectionRecoveryScheduled(status.Text)
                && Time.GetTicksMsec() < connectionFailureDeadline)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            }

            if (!IsConnectionRecoveryScheduled(status.Text))
            {
                throw new InvalidOperationException(
                    $"Unreachable Join did not enter reconnect recovery: {status.Text}");
            }

            if (networkConnection.State != NetworkConnection.ConnectionState.Reconnecting)
            {
                throw new InvalidOperationException(
                    $"Expected Reconnecting after failed Join, got {networkConnection.State}.");
            }

            disconnectButton.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            AssertSessionDestroyed(main, spawnedPlayers, status, roundController);

            // Cancel immediately after Host, before the Lobby has started a match.
            hostButton.EmitSignal(BaseButton.SignalName.Pressed);
            if (spawnedPlayers.GetChildCount() != 0)
            {
                throw new InvalidOperationException("Host created a Player character before the match started.");
            }

            disconnectButton.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            AssertSessionDestroyed(main, spawnedPlayers, status, roundController);

            for (int attempt = 1; attempt <= 3; attempt++)
            {
                hostButton.EmitSignal(BaseButton.SignalName.Pressed);

                if (!networkConnection.IsServer)
                {
                    throw new InvalidOperationException("NetworkConnection did not own the hosted server.");
                }

                if (!status.Text.StartsWith("Hosting"))
                {
                    throw new InvalidOperationException(
                        $"Host attempt {attempt} failed: {status.Text}");
                }

                Button lineupLockButton = main.GetNode<Button>(
                    "RoomLobby/LobbyPanel/Layout/Actions/LineupLockButton");
                Button startMatchButton = main.GetNode<Button>(
                    "RoomLobby/LobbyPanel/Layout/Actions/StartMatchButton");

                if (!status.Text.Contains("1/4 Players")
                    || !status.Text.Contains("0/6 Spectators"))
                {
                    throw new InvalidOperationException(
                        $"Unexpected default room configuration: {status.Text}");
                }

                startMatchButton.EmitSignal(BaseButton.SignalName.Pressed);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                if (spawnedPlayers.GetChildCount() != 0)
                {
                    throw new InvalidOperationException("An unlocked lineup started a match.");
                }

                lineupLockButton.EmitSignal(BaseButton.SignalName.Pressed);
                startMatchButton.EmitSignal(BaseButton.SignalName.Pressed);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

                if (roundController.CurrentPhase != GameState.RoundPhase.Prepare)
                {
                    throw new InvalidOperationException(
                        $"Expected Prepare immediately after Match start, got {roundController.CurrentPhase}.");
                }

                for (int frame = 0;
                     frame < 60 && roundController.CurrentPhase == GameState.RoundPhase.Prepare;
                     frame++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                }

                if (roundController.CurrentPhase != GameState.RoundPhase.Result)
                {
                    throw new InvalidOperationException(
                        "Combat did not resolve immediately when Team B had no Players.");
                }

                MatchController matchController = main.GetNode<MatchController>("MatchController");
                if (matchController.TeamAScore != 1)
                {
                    throw new InvalidOperationException(
                        $"An empty Team B did not award the first round to Team A: {matchController.TeamAScore}.");
                }

                if (attempt == 1)
                {
                    AssertEliminatedSpectatorPresentation(main, roomLobby);
                }

                StaticBody2D teamABarrier = main.GetNode<StaticBody2D>("TestArena/TeamABarrier");
                CollisionShape2D teamABarrierCollision = teamABarrier.GetNode<CollisionShape2D>("CollisionShape2D");
                Polygon2D teamABarrierVisual = teamABarrier.GetNode<Polygon2D>("Visual");
                StaticBody2D teamBBarrier = main.GetNode<StaticBody2D>("TestArena/TeamBBarrier");
                CollisionShape2D teamBBarrierCollision = teamBBarrier.GetNode<CollisionShape2D>("CollisionShape2D");
                Polygon2D teamBBarrierVisual = teamBBarrier.GetNode<Polygon2D>("Visual");
                RectangleShape2D teamBBarrierShape = (RectangleShape2D)teamBBarrierCollision.Shape!;
                if (teamBBarrierShape.Size.Y < 120.0f)
                {
                    throw new InvalidOperationException(
                        "Team B barrier does not fully cover the 120-unit entrance gap.");
                }

                ArenaState arenaState = main.GetNode<ArenaState>("RoundController/ArenaState");
                arenaState.SetCombat();
                if (!teamABarrierCollision.Disabled || teamABarrierVisual.Visible
                    || !teamBBarrierCollision.Disabled || teamBBarrierVisual.Visible)
                {
                    throw new InvalidOperationException("Combat did not open both waiting-room barriers.");
                }

                arenaState.SetPrepare();
                if (teamABarrierCollision.Disabled || !teamABarrierVisual.Visible
                    || teamBBarrierCollision.Disabled || !teamBBarrierVisual.Visible)
                {
                    throw new InvalidOperationException("Prepare did not close both waiting-room barriers.");
                }

                PlayerController playerBeforeReset = GetOnlyPlayer(spawnedPlayers);
                playerBeforeReset.GetNode<PlayerHealth>("Health").CurrentHealth = 1;
                playerBeforeReset.Position = new Vector2(123.0f, 456.0f);
                ulong firstPrepareStartedAt = gameState.PhaseStartedAtTicks;

                for (int frame = 0; frame < 60 && roundController.CurrentPhase == GameState.RoundPhase.Result; frame++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                }

                if (roundController.CurrentPhase != GameState.RoundPhase.Prepare
                    || gameState.PhaseStartedAtTicks <= firstPrepareStartedAt)
                {
                    throw new InvalidOperationException(
                        "Result did not transition into a new Prepare phase.");
                }

                PlayerController resetPlayer = GetOnlyPlayer(spawnedPlayers);
                if (resetPlayer.GetNode<PlayerHealth>("Health").CurrentHealth != 3
                    || resetPlayer.Position != main.GetNode<Marker2D>("TestArena/SpawnPoints/TeamA/Spawn1").Position)
                {
                    throw new InvalidOperationException(
                        "Prepare did not restore Player health and starting position.");
                }

                if (teamABarrierCollision.Disabled || !teamABarrierVisual.Visible)
                {
                    throw new InvalidOperationException("Prepare did not close the Team A barrier.");
                }

                for (int frame = 0;
                     frame < 60 && roundController.CurrentPhase == GameState.RoundPhase.Prepare;
                     frame++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                }

                if (roundController.CurrentPhase != GameState.RoundPhase.Result)
                {
                    throw new InvalidOperationException(
                        "The next Combat did not immediately resolve with an empty Team B.");
                }

                PlayerController hostedPlayer = GetOnlyPlayer(spawnedPlayers);

                if (attempt == 2)
                {
                    Button endMatchButton = main.GetNode<Button>(
                        "RoomLobby/LobbyPanel/Layout/Actions/EndMatchButton");
                    endMatchButton.EmitSignal(BaseButton.SignalName.Pressed);
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

                    if (roundController.CurrentPhase != GameState.RoundPhase.Inactive
                        || spawnedPlayers.GetChildCount() != 0)
                    {
                        throw new InvalidOperationException(
                            "Ending Match did not reset the round phase and despawn Players.");
                    }
                }

                if (attempt == 1)
                {
                    ShotResult wallShot = hostedPlayer.ResolveAuthoritativeShot(hostedPlayer.Rotation);
                    if (!wallShot.WasFired || !wallShot.Hit || wallShot.DamagedTarget)
                    {
                        throw new InvalidOperationException(
                            "Authoritative pistol shot did not resolve against the arena boundary.");
                    }

                    ShotResult cooldownShot = hostedPlayer.ResolveAuthoritativeShot(hostedPlayer.Rotation);
                    if (cooldownShot.WasFired)
                    {
                        throw new InvalidOperationException(
                            "Authoritative pistol accepted a second shot inside its cooldown.");
                    }

                    PlayerHealth health = hostedPlayer.GetNode<PlayerHealth>("Health");
                    health.TakeDamage(new DamageInfo(1, null, Vector2.Zero, Vector2.Up));
                    if (health.CurrentHealth != 2)
                    {
                        throw new InvalidOperationException(
                            $"Expected server-owned health to become 2, got {health.CurrentHealth}.");
                    }

                    health.TakeDamage(new DamageInfo(1, null, Vector2.Zero, Vector2.Up));
                    health.TakeDamage(new DamageInfo(1, null, Vector2.Zero, Vector2.Up));
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

                    if (spawnedPlayers.GetChildCount() != 0)
                    {
                        throw new InvalidOperationException(
                            "Server-depleted Player was not despawned by the MultiplayerSpawner.");
                    }

                    if (GodotObject.IsInstanceValid(hostedPlayer))
                    {
                        throw new InvalidOperationException(
                            "Server-depleted Player remained valid after its despawn frame.");
                    }

                    // A late disconnect callback may still hold this managed wrapper.
                    hostedPlayer.StopSessionProcessing();
                }

                bool injectedCleanupFailure = false;
                if (attempt == 3)
                {
                    void ThrowOnceAfterMatchReset(bool active)
                    {
                        if (active)
                        {
                            return;
                        }

                        roomLobby.MatchActiveChanged -= ThrowOnceAfterMatchReset;
                        injectedCleanupFailure = true;
                        throw new InvalidOperationException("Injected cleanup callback failure.");
                    }

                    roomLobby.MatchActiveChanged += ThrowOnceAfterMatchReset;
                }

                disconnectButton.EmitSignal(BaseButton.SignalName.Pressed);
                PlayerController? queuedPlayer = spawnedPlayers.GetChildCount() > 0
                    ? spawnedPlayers.GetChild(0) as PlayerController
                    : null;

                if (queuedPlayer is not null)
                {
                    AssertPlayerProcessingStopped(queuedPlayer);
                }

                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                AssertSessionDestroyed(main, spawnedPlayers, status, roundController);
                if (attempt == 3 && !injectedCleanupFailure)
                {
                    throw new InvalidOperationException(
                        "The injected cleanup callback did not run during session teardown.");
                }

                // A second Disconnect after cleanup must remain harmless.
                disconnectButton.EmitSignal(BaseButton.SignalName.Pressed);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                AssertSessionDestroyed(main, spawnedPlayers, status, roundController);
            }

            main.QueueFree();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            Node exitMain = mainScene.Instantiate();
            AddChild(exitMain);
            exitMain.GetNode<Button>("CanvasLayer/SessionPanel/Layout/HostButton")
                .EmitSignal(BaseButton.SignalName.Pressed);
            exitMain.GetNode<Button>("RoomLobby/LobbyPanel/Layout/Actions/LineupLockButton")
                .EmitSignal(BaseButton.SignalName.Pressed);
            exitMain.GetNode<Button>("RoomLobby/LobbyPanel/Layout/Actions/StartMatchButton")
                .EmitSignal(BaseButton.SignalName.Pressed);

            RoundController exitRoundController = exitMain.GetNode<RoundController>("RoundController");
            if (exitRoundController.CurrentPhase != GameState.RoundPhase.Prepare)
            {
                throw new InvalidOperationException(
                    "Could not start a Match before testing Main scene exit.");
            }

            exitMain.QueueFree();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            Node replacementMain = mainScene.Instantiate();
            AddChild(replacementMain);
            Button replacementHostButton = replacementMain.GetNode<Button>(
                "CanvasLayer/SessionPanel/Layout/HostButton");
            Label replacementStatus = replacementMain.GetNode<Label>(
                "CanvasLayer/SessionPanel/Layout/SessionStatus");
            Button replacementDisconnectButton = replacementMain.GetNode<Button>(
                "CanvasLayer/SessionPanel/Layout/DisconnectButton");
            replacementHostButton.EmitSignal(BaseButton.SignalName.Pressed);

            if (!replacementStatus.Text.StartsWith("Hosting"))
            {
                throw new InvalidOperationException(
                    $"Main scene exit did not release UDP 7000: {replacementStatus.Text}");
            }

            replacementDisconnectButton.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            AssertSessionDestroyed(
                replacementMain,
                replacementMain.GetNode<Node>("TestArena/SpawnedPlayers"),
                replacementStatus,
                replacementMain.GetNode<RoundController>("RoundController"));

            GD.Print(
                "PASS: active Join cancellation, failed-connection recovery, immediate Host " +
                "cancellation, Prepare-to-Combat timing, round completion and the next Prepare cycle, " +
                "three Host/Disconnect cycles, injected cleanup callback failure recovery, Main exit " +
                "during Match, UDP port reuse and repeated post-cleanup Disconnect release Players, " +
                "reset round phase and detach MultiplayerAPI.");

            GetTree().Quit();
        }
        catch (Exception exception)
        {
            GD.PushError($"Network session lifecycle test failed: {exception}");
            GetTree().Quit(1);
        }
    }

    private static void AssertMatchRoundSystems()
    {
        RoundOutcome outcome = new();
        if (outcome.Resolve(0, 2) != 1
            || outcome.Resolve(2, 0) != 0
            || outcome.Resolve(1, 0) != 0
            || outcome.Resolve(0, 1) != 1
            || outcome.Resolve(0, 0) != RoundOutcome.Draw
            || outcome.Resolve(2, 2) != RoundOutcome.Draw)
        {
            throw new InvalidOperationException(
                "RoundOutcome did not resolve one-sided rosters, elimination or timeout draw cases.");
        }

        MatchScore score = new();
        SideRotation rotation = new();
        MatchResult result = new();
        score.RecordRound(0);
        rotation.RecordPlayedRound();
        score.RecordRound(RoundOutcome.Draw);
        rotation.RecordPlayedRound();
        score.RecordRound(1);
        if (!rotation.RecordPlayedRound()
            || rotation.GetSpawnSide(0) != 1
            || rotation.GetSpawnSide(1) != 0)
        {
            throw new InvalidOperationException("SideRotation did not swap physical sides after three played rounds.");
        }

        for (int round = 0; round < 6; round++)
        {
            score.RecordRound(0);
            rotation.RecordPlayedRound();
        }

        if (!result.IsComplete(score.TeamAScore, score.TeamBScore)
            || score.TeamAScore != 7
            || score.TeamBScore != 1)
        {
            throw new InvalidOperationException("MatchResult did not end the match at seven points or score draws incorrectly.");
        }
    }

    private static void AssertRoomSubsystems()
    {
        RoomMembership membership = new();
        if (!membership.TryAddHost(1)
            || !membership.TryAddPlayer(2, 2, out _)
            || !membership.TryAddSpectator(3, 1, out _))
        {
            throw new InvalidOperationException("RoomMembership could not add the expected participants.");
        }

        if (membership.TryAddSpectator(4, 1, out _))
        {
            throw new InvalidOperationException("RoomMembership exceeded the configured Spectator capacity.");
        }

        if (!membership.TryGetParticipant(1, out RoomParticipant? hostParticipant)
            || hostParticipant is null)
        {
            throw new InvalidOperationException("RoomMembership did not return the host participant.");
        }

        hostParticipant.Team = 1;
        if (!membership.TryGetParticipant(1, out RoomParticipant? unchangedHost)
            || unchangedHost is null
            || unchangedHost.Team != 0)
        {
            throw new InvalidOperationException("RoomMembership exposed mutable internal participant state.");
        }

        if (!membership.HasValidLineup(2, 6, 6)
            || !membership.TrySetLineupLocked(true, 2, 6, 6, out _))
        {
            throw new InvalidOperationException("RoomMembership rejected a valid Player lineup.");
        }

        if (membership.TryMovePlayer(2, 0, 0, 2, out _))
        {
            throw new InvalidOperationException("RoomMembership allowed two Players to occupy the same slot.");
        }

        if (!membership.TryChangeRole(3, RoomRoles.Player, 2, 1, out _)
            || !membership.TryChangeRole(2, RoomRoles.Spectator, 2, 1, out _))
        {
            throw new InvalidOperationException("RoomMembership could not change participant roles.");
        }

        RoomConfiguration configuration = new();
        RoomConfigurationData reducedCapacity = new()
        {
            SlotsPerTeam = 1,
            SpectatorSlots = 1
        };
        if (configuration.TryApply(reducedCapacity, membership.Participants, 6, 6, out _))
        {
            throw new InvalidOperationException("RoomConfiguration removed an occupied Player slot.");
        }

        RoomConfigurationData validConfiguration = new()
        {
            RoundTimeSeconds = 150,
            RoundCount = 13,
            SlotsPerTeam = 2,
            SpectatorSlots = 1
        };
        if (!configuration.TryApply(validConfiguration, membership.Participants, 6, 6, out _))
        {
            throw new InvalidOperationException("RoomConfiguration rejected valid room settings.");
        }

        RoomLifecycle lifecycle = new();
        lifecycle.CreateHostRoom();
        if (!lifecycle.TryBeginStart()
            || lifecycle.TryBeginStart()
            || !lifecycle.CompleteStart(true)
            || !lifecycle.IsMatchActive
            || !lifecycle.TryBeginEnd()
            || !lifecycle.CompleteEnd(true)
            || lifecycle.Phase != RoomLifecycle.LobbyPhase)
        {
            throw new InvalidOperationException("RoomLifecycle accepted an invalid transition or rejected a valid one.");
        }

        RoomReplication replication = new();
        RoomSnapshot snapshot = new()
        {
            Phase = lifecycle.Phase,
            Configuration = configuration.Current,
            LineupLocked = membership.LineupLocked,
            Participants = membership.GetSnapshot()
        };
        string payload = replication.SerializeSnapshot(snapshot);
        if (!replication.TryDeserializeSnapshot(payload, out RoomSnapshot? restored)
            || restored is null
            || restored.Configuration.RoundTimeSeconds != validConfiguration.RoundTimeSeconds
            || restored.Participants.Count != membership.Count)
        {
            throw new InvalidOperationException("RoomReplication did not preserve the room snapshot.");
        }
    }

    private static void AssertEliminatedSpectatingEligibility()
    {
        RoomMembership membership = new();
        if (!membership.TryAddHost(1)
            || !membership.TryAddPlayer(2, 3, out _)
            || !membership.TryAddPlayer(3, 3, out _)
            || !membership.TryAddPlayer(4, 3, out _))
        {
            throw new InvalidOperationException("Could not create Players for eliminated spectating tests.");
        }

        List<int> initialTargets = membership.GetLivingTeammatePeerIds(1);
        if (!initialTargets.SequenceEqual(new[] { 3 }))
        {
            throw new InvalidOperationException(
                $"Expected one living teammate for Peer 1, got [{string.Join(", ", initialTargets)}].");
        }

        if (!membership.TryAddPlayer(5, 3, out _)
            || !membership.TryMovePlayer(5, 0, 2, 3, out _))
        {
            throw new InvalidOperationException("Could not add a second teammate for spectating tests.");
        }

        List<int> multipleTargets = membership.GetLivingTeammatePeerIds(1);
        if (!multipleTargets.SequenceEqual(new[] { 3, 5 }))
        {
            throw new InvalidOperationException(
                $"Expected sorted living teammates [3, 5], got [{string.Join(", ", multipleTargets)}].");
        }

        if (!membership.TryMarkEliminated(3)
            || !membership.GetLivingTeammatePeerIds(1).SequenceEqual(new[] { 5 }))
        {
            throw new InvalidOperationException("An eliminated teammate remained an eligible spectate target.");
        }

        if (!membership.TryReserveDisconnectedPlayer(5, 1_000, 30_000)
            || membership.GetLivingTeammatePeerIds(1).Count != 0)
        {
            throw new InvalidOperationException("A disconnected teammate remained an eligible spectate target.");
        }

        if (!membership.TryGetParticipant(1, out RoomParticipant? owner)
            || owner is null
            || owner.Role != RoomRoles.Player
            || owner.Team != 0
            || owner.Slot != 0)
        {
            throw new InvalidOperationException("Spectate target selection changed the eliminated Player's identity or slot.");
        }

        membership.Replace(new[]
        {
            new RoomParticipant { PeerId = 1, Role = RoomRoles.Player, Team = 0, Slot = 0 },
            new RoomParticipant { PeerId = 5, Role = RoomRoles.Player, Team = 0, Slot = 2 }
        }, false);
        if (!membership.GetLivingTeammatePeerIds(1).SequenceEqual(new[] { 5 }))
        {
            throw new InvalidOperationException("A teammate who became eligible again was not restored as a spectate target.");
        }

        if (membership.GetLivingTeammatePeerIds(999).Count != 0
            || membership.GetLivingTeammatePeerIds(2).Count != 0)
        {
            throw new InvalidOperationException("Invalid or enemy-team participants received teammate spectate targets.");
        }
    }


    private void AssertEliminatedSpectatorPresentation(Node mainNode, RoomLobby roomLobby)
    {
        if (mainNode is not Main main)
        {
            throw new InvalidOperationException("The spectating presentation test requires the Main scene.");
        }

        const int firstTargetPeerId = 201;
        const int secondTargetPeerId = 202;
        const int missingNodePeerId = 203;

        FieldInfo membershipField = typeof(RoomLobby).GetField(
            "_membership",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Could not access RoomMembership for the snapshot presentation test.");
        FieldInfo playersField = typeof(Main).GetField(
            "_playersByPeer",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Could not access Main Player registry for the camera presentation test.");
        FieldInfo targetPeerField = typeof(Main).GetField(
            "_spectatorTargetPeerId",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Could not access Main spectator target for the camera presentation test.");

        RoomMembership membership = (RoomMembership)membershipField.GetValue(roomLobby)!;
        Dictionary<int, PlayerController> players =
            (Dictionary<int, PlayerController>)playersField.GetValue(main)!;
        Label status = main.GetNode<Label>("RoomLobby/LobbyPanel/Layout/Status");
        int localPeerId = main.Multiplayer.GetUniqueId();

        if (!players.TryGetValue(localPeerId, out PlayerController? localPlayer)
            || !GodotObject.IsInstanceValid(localPlayer))
        {
            throw new InvalidOperationException("The hosted Player was not registered before the spectating test.");
        }

        PlayerController firstTarget = CreateSpectatorTestPlayer(firstTargetPeerId);
        PlayerController secondTarget = CreateSpectatorTestPlayer(secondTargetPeerId);
        players[firstTargetPeerId] = firstTarget;
        players[secondTargetPeerId] = secondTarget;

        RoomParticipant eliminatedPlayer = CreateSpectatorTestParticipant(
            localPeerId,
            RoomRoles.Player,
            team: 0,
            slot: 0,
            isEliminated: true);
        RoomParticipant firstTeammate = CreateSpectatorTestParticipant(
            firstTargetPeerId,
            RoomRoles.Player,
            team: 0,
            slot: 1);
        RoomParticipant secondTeammate = CreateSpectatorTestParticipant(
            secondTargetPeerId,
            RoomRoles.Player,
            team: 0,
            slot: 2);
        RoomParticipant eligibleWithoutNode = CreateSpectatorTestParticipant(
            missingNodePeerId,
            RoomRoles.Player,
            team: 0,
            slot: 3);

        try
        {
            localPlayer.IsControllable = false;
            ApplySpectatorTestSnapshot(
                roomLobby,
                eliminatedPlayer,
                firstTeammate,
                secondTeammate);

            if ((int)targetPeerField.GetValue(main)! != firstTargetPeerId
                || !firstTarget.GetNode<Camera2D>("PlayerCamera").Enabled
                || secondTarget.GetNode<Camera2D>("PlayerCamera").Enabled
                || status.Text != "Eliminated. Spectating a living teammate. Use Previous/Next to change target.")
            {
                throw new InvalidOperationException(
                    "An eliminated Player with a resolved teammate target did not show the spectating state and activate the target camera.");
            }

            ReceiveRoomMessageForTest(roomLobby, "Reconnected to the existing Player.");
            if (status.Text != "Eliminated. Spectating a living teammate. Use Previous/Next to change target.")
            {
                throw new InvalidOperationException(
                    "A reconnect notification overwrote an eliminated Player's active spectating status.");
            }

            ApplySpectatorTestSnapshot(
                roomLobby,
                eliminatedPlayer,
                eligibleWithoutNode);

            if ((int)targetPeerField.GetValue(main)! != 0
                || firstTarget.GetNode<Camera2D>("PlayerCamera").Enabled
                || secondTarget.GetNode<Camera2D>("PlayerCamera").Enabled
                || status.Text != "Eliminated. Waiting for a living teammate.")
            {
                throw new InvalidOperationException(
                    "The camera or status remained on a target that had no resolved Player node.");
            }

            ReceiveRoomMessageForTest(roomLobby, "Reconnected to the existing Player.");
            if (status.Text != "Eliminated. Waiting for a living teammate.")
            {
                throw new InvalidOperationException(
                    "A reconnect notification overwrote an eliminated Player's waiting status.");
            }

            roomLobby.RefreshPresentation();
            if (status.Text != "Eliminated. Waiting for a living teammate.")
            {
                throw new InvalidOperationException(
                    "RefreshPresentation overwrote the eliminated Player waiting status.");
            }

            ApplySpectatorTestSnapshot(
                roomLobby,
                eliminatedPlayer,
                firstTeammate,
                secondTeammate);

            if ((int)targetPeerField.GetValue(main)! != firstTargetPeerId
                || !firstTarget.GetNode<Camera2D>("PlayerCamera").Enabled
                || status.Text != "Eliminated. Spectating a living teammate. Use Previous/Next to change target.")
            {
                throw new InvalidOperationException(
                    "A teammate becoming eligible again did not restore the target camera and spectating status.");
            }

            RoomParticipant roomSpectator = CreateSpectatorTestParticipant(
                localPeerId,
                RoomRoles.Spectator,
                team: -1,
                slot: -1);
            ApplySpectatorTestSnapshot(
                roomLobby,
                roomSpectator,
                firstTeammate,
                secondTeammate);
            roomLobby.RefreshPresentation();

            HBoxContainer spectatorControls = main.GetNode<HBoxContainer>(
                "RoomLobby/LobbyPanel/Layout/SpectatorControls");
            Button previousButton = main.GetNode<Button>(
                "RoomLobby/LobbyPanel/Layout/SpectatorControls/PreviousButton");
            Button nextButton = main.GetNode<Button>(
                "RoomLobby/LobbyPanel/Layout/SpectatorControls/NextButton");

            if (!spectatorControls.Visible
                || status.Text != "Spectating an active Player. Use Previous/Next to change target."
                || !membership.TryGetParticipant(localPeerId, out RoomParticipant? currentSpectator)
                || currentSpectator is null
                || currentSpectator.Role != RoomRoles.Spectator)
            {
                throw new InvalidOperationException(
                    "The Room Spectator status, controls or role changed after the eliminated-Player target update.");
            }

            previousButton.EmitSignal(BaseButton.SignalName.Pressed);
            if ((int)targetPeerField.GetValue(main)! != secondTargetPeerId
                || !secondTarget.GetNode<Camera2D>("PlayerCamera").Enabled
                || firstTarget.GetNode<Camera2D>("PlayerCamera").Enabled
                || status.Text != $"Spectating Peer {secondTargetPeerId}.")
            {
                throw new InvalidOperationException(
                    "Room Spectator Previous did not switch to the previous eligible Player.");
            }

            nextButton.EmitSignal(BaseButton.SignalName.Pressed);
            if ((int)targetPeerField.GetValue(main)! != firstTargetPeerId
                || !firstTarget.GetNode<Camera2D>("PlayerCamera").Enabled
                || secondTarget.GetNode<Camera2D>("PlayerCamera").Enabled
                || status.Text != $"Spectating Peer {firstTargetPeerId}."
                || !membership.TryGetParticipant(localPeerId, out currentSpectator)
                || currentSpectator is null
                || currentSpectator.Role != RoomRoles.Spectator)
            {
                throw new InvalidOperationException(
                    "Room Spectator Next regressed target switching or changed the Room Spectator role.");
            }
        }
        finally
        {
            firstTarget.SetSpectatorCameraActive(false);
            secondTarget.SetSpectatorCameraActive(false);
            players.Remove(firstTargetPeerId);
            players.Remove(secondTargetPeerId);
            firstTarget.QueueFree();
            secondTarget.QueueFree();

            localPlayer.IsControllable = true;
            ApplySpectatorTestSnapshot(
                roomLobby,
                CreateSpectatorTestParticipant(
                    localPeerId,
                    RoomRoles.Player,
                    team: 0,
                    slot: 0));
            roomLobby.RefreshPresentation();
        }
    }

    private static void ReceiveRoomMessageForTest(RoomLobby roomLobby, string message)
    {
        MethodInfo receiveRoomMessage = typeof(RoomLobby).GetMethod(
            "ReceiveRoomMessage",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Could not access RoomLobby room-message handling for the presentation test.");
        receiveRoomMessage.Invoke(roomLobby, new object[] { message });
    }

    private static void ApplySpectatorTestSnapshot(
        RoomLobby roomLobby,
        params RoomParticipant[] participants)
    {
        RoomSnapshot snapshot = new()
        {
            Phase = RoomLifecycle.MatchPhase,
            Configuration = new RoomConfigurationData(),
            LineupLocked = true,
            RoomConfigLocked = true,
            Participants = participants.ToList()
        };
        RoomReplication replication = new();
        string payload = replication.SerializeSnapshot(snapshot);
        MethodInfo receiveSnapshot = typeof(RoomLobby).GetMethod(
            "ReceiveRoomSnapshot",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Could not access RoomLobby snapshot application for the presentation test.");

        receiveSnapshot.Invoke(roomLobby, new object[] { payload });
    }

    private PlayerController CreateSpectatorTestPlayer(int peerId)
    {
        PackedScene playerScene = GD.Load<PackedScene>("res://scenes/player/player.tscn")
            ?? throw new InvalidOperationException("Could not load the Player scene for the spectating presentation test.");

        PlayerController player = playerScene.Instantiate<PlayerController>();
        player.OwnerPeerId = peerId;
        player.TeamId = 0;
        player.IsControllable = false;
        AddChild(player);
        return player;
    }

    private static RoomParticipant CreateSpectatorTestParticipant(
        int peerId,
        string role,
        int team,
        int slot,
        bool isEliminated = false)
    {
        return new RoomParticipant
        {
            PeerId = peerId,
            Role = role,
            Team = team,
            Slot = slot,
            IsConnected = true,
            IsEliminated = isEliminated
        };
    }

    private void AssertEliminatedSpectatorCamera()
    {
        PackedScene playerScene = GD.Load<PackedScene>("res://scenes/player/player.tscn")
            ?? throw new InvalidOperationException("Could not load the Player scene for spectating tests.");

        PlayerController player = playerScene.Instantiate<PlayerController>();
        player.IsControllable = false;
        AddChild(player);

        Camera2D camera = player.GetNode<Camera2D>("PlayerCamera");
        if (camera.Enabled)
        {
            throw new InvalidOperationException("An eliminated Player camera was enabled before selecting a spectate target.");
        }

        player.SetSpectatorCameraActive(true);
        if (!camera.Enabled || player.IsControllable)
        {
            throw new InvalidOperationException(
                "Activating the spectator camera enabled neither the camera nor preserved eliminated input restrictions.");
        }

        player.SetSpectatorCameraActive(false);
        if (camera.Enabled || player.IsControllable)
        {
            throw new InvalidOperationException(
                "Clearing the spectator camera left it enabled or changed the eliminated Player controllability.");
        }

        player.QueueFree();
    }

    private static void AssertPlayerReservations()
    {
        RoomMembership membership = new();
        if (!membership.TryAddHost(1)
            || !membership.TryAddPlayer(2, 2, out _)
            || !membership.TrySetResumeToken(2, "resume-token-1")
            || !membership.TryMarkEliminated(2)
            || !membership.TryReserveDisconnectedPlayer(2, 1_000, 30_000))
        {
            throw new InvalidOperationException("RoomMembership could not create a disconnected Player reservation.");
        }

        if (!membership.TryGetParticipant(2, out RoomParticipant? disconnected)
            || disconnected is null
            || disconnected.IsConnected
            || !disconnected.IsEliminated)
        {
            throw new InvalidOperationException("A disconnected reservation did not preserve connection and elimination state.");
        }

        if (membership.ResetRoundEliminations()
            || !membership.TryGetParticipant(2, out RoomParticipant? stillDisconnected)
            || stillDisconnected is null
            || !stillDisconnected.IsEliminated)
        {
            throw new InvalidOperationException(
                "Prepare cleared an eliminated reservation while its Player was disconnected.");
        }

        RoomReplication replication = new();
        string reservationSnapshot = replication.SerializeSnapshot(new RoomSnapshot
        {
            Participants = membership.GetSnapshot()
        });
        if (!reservationSnapshot.Contains("\"isConnected\":false")
            || !reservationSnapshot.Contains("\"isEliminated\":true")
            || reservationSnapshot.Contains("resume-token-1"))
        {
            throw new InvalidOperationException("RoomReplication exposed a resume token or lost reserved Player state.");
        }

        int originalTeam = disconnected.Team;
        int originalSlot = disconnected.Slot;
        if (!membership.TryResumePlayer(
            20,
            "resume-token-1",
            6_000,
            out int previousPeerId,
            out RoomParticipant? resumed)
            || previousPeerId != 2
            || resumed is null
            || resumed.PeerId != 20
            || resumed.Team != originalTeam
            || resumed.Slot != originalSlot
            || !resumed.IsConnected
            || !resumed.IsEliminated)
        {
            throw new InvalidOperationException("A Player could not resume after 5 seconds with the same identity, Team, Slot and eliminated state.");
        }

        if (!membership.ResetRoundEliminations()
            || !membership.TryGetParticipant(20, out RoomParticipant? resetResumed)
            || resetResumed is null
            || resetResumed.IsEliminated)
        {
            throw new InvalidOperationException(
                "Prepare did not restore an eliminated Player after they reconnected.");
        }

        if (membership.TryResumePlayer(
            21,
            "resume-token-1",
            7_000,
            out _,
            out _)
            || !membership.TryGetResumeToken(20, out string? storedToken)
            || storedToken != "resume-token-1"
            || !membership.TryGetPeerIdForResumeToken("resume-token-1", out int tokenPeerId)
            || tokenPeerId != 20)
        {
            throw new InvalidOperationException("A connected Player accepted a duplicate claim or lost its stable resume token.");
        }

        if (!membership.TryReserveDisconnectedPlayer(20, 10_000, 30_000)
            || !membership.TryResumePlayer(
                22,
                "resume-token-1",
                39_000,
                out previousPeerId,
                out resumed)
            || previousPeerId != 20
            || resumed is null
            || resumed.Team != originalTeam
            || resumed.Slot != originalSlot)
        {
            throw new InvalidOperationException("A Player could not resume at 29 seconds with the same Team and Slot.");
        }

        if (!membership.TryReserveDisconnectedPlayer(22, 40_000, 30_000)
            || !membership.ExpireReservations(70_000).SequenceEqual(new[] { 22 })
            || membership.Contains(22)
            || membership.ExpireReservations(70_001).Count != 0
            || membership.TryResumePlayer(
                23,
                "resume-token-1",
                70_001,
                out _,
                out _))
        {
            throw new InvalidOperationException("A reservation was not released exactly once at the 30-second expiry boundary.");
        }

        if (!membership.TryAddPlayer(30, 2, out _)
            || !membership.TrySetResumeToken(30, "resume-token-5")
            || !membership.TryReserveDisconnectedPlayer(30, 80_000, 30_000)
            || !membership.ClearDisconnectedReservations().SequenceEqual(new[] { 30 })
            || membership.Contains(30))
        {
            throw new InvalidOperationException("Match-end cleanup did not release disconnected Player reservations.");
        }

        if (!membership.TryAddPlayer(31, 2, out _)
            || !membership.TrySetResumeToken(31, "resume-token-6")
            || !membership.TryReserveDisconnectedPlayer(31, 100_000, 30_000)
            || !membership.TryReserveDisconnectedPlayer(31, 110_000, 30_000)
            || !membership.ExpireReservations(130_000).SequenceEqual(new[] { 31 }))
        {
            throw new InvalidOperationException("A repeated disconnect extended the original 30-second reservation.");
        }

        if (!membership.TryAddPlayer(32, 2, out _)
            || !membership.TrySetResumeToken(32, "resume-token-7")
            || !membership.TryReserveDisconnectedPlayer(32, 140_000, 30_000)
            || !membership.TryResumePlayer(
                32,
                "resume-token-7",
                145_000,
                out previousPeerId,
                out resumed)
            || previousPeerId != 32
            || resumed is null
            || !resumed.IsConnected)
        {
            throw new InvalidOperationException("A reconnect that reuses the original PeerId did not reclaim its reservation.");
        }
    }

    private static bool IsConnectionRecoveryScheduled(string status)
    {
        return status.StartsWith("Connection attempt failed.")
            || status.StartsWith("Connection attempt timed out.");
    }

    private static PlayerController GetOnlyPlayer(Node spawnedPlayers)
    {
        if (spawnedPlayers.GetChildCount() != 1
            || spawnedPlayers.GetChild(0) is not PlayerController player)
        {
            throw new InvalidOperationException(
                $"Expected exactly one Player, found {spawnedPlayers.GetChildCount()}.");
        }

        return player;
    }

    private static void AssertPlayerProcessingStopped(PlayerController player)
    {
        if (player.IsPhysicsProcessing() || player.IsProcessingUnhandledInput())
        {
            throw new InvalidOperationException(
                "Player still processes physics or unhandled input after session teardown begins.");
        }
    }

    private static void AssertSessionDestroyed(
        Node main,
        Node spawnedPlayers,
        Label status,
        RoundController roundController)
    {
        if (status.Text != "Disconnected.")
        {
            throw new InvalidOperationException(
                $"Expected Disconnected status, got: {status.Text}");
        }

        if (main.Multiplayer.MultiplayerPeer is ENetMultiplayerPeer)
        {
            throw new InvalidOperationException(
                "MultiplayerAPI still references an ENet peer after session teardown.");
        }

        NetworkConnection networkConnection = main.GetNode<NetworkConnection>("NetworkConnection");
        if (networkConnection.State != NetworkConnection.ConnectionState.Disconnected)
        {
            throw new InvalidOperationException(
                $"Expected NetworkConnection to be Disconnected, got {networkConnection.State}.");
        }

        if (spawnedPlayers.GetChildCount() != 0)
        {
            throw new InvalidOperationException(
                $"Expected no spawned Players after teardown, " +
                $"found {spawnedPlayers.GetChildCount()}.");
        }

        if (roundController.CurrentPhase != GameState.RoundPhase.Inactive)
        {
            throw new InvalidOperationException(
                $"Expected Inactive after session teardown, got {roundController.CurrentPhase}.");
        }
    }
}
