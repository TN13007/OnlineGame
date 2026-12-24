using System;
using System.Collections.Generic;
using System.Linq;
using System.Reflection;
using System.Threading.Tasks;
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
            AssertPlayerDomain();
            AssertPlayerRuntime();
            AssertRoomSubsystems();
            AssertEliminatedSpectatingEligibility();
            AssertEliminatedSpectatorCamera();
            AssertPlayerReservations();
            AssertMatchRoundSystems();
            AssertMatchRulesetAndRuntime();
            AssertBombRoundOutcomeEvaluator();
            AssertBombObjectiveRuntime();
            AssertBombRoundRuntimeOrdering();
            await AssertBombSiteScene();
            AssertRoundParticipantState();
            AssertMatchRosterIdentity();

            PackedScene mainScene = GD.Load<PackedScene>("res://scenes/main.tscn")
                ?? throw new InvalidOperationException("Could not load the main scene.");

            Node main = mainScene.Instantiate();
            AddChild(main);

            NetworkConnection networkConnection = main.GetNode<NetworkConnection>("NetworkConnection");
            main.GetNode<PlayerMovementNetwork>("PlayerMovementNetwork");
            main.GetNode<BombNetwork>("BombNetwork");
            BombModeController bombModeController = main.GetNode<BombModeController>("BombModeController");
            if (!InputMap.HasAction("interact")
                || !InputMap.HasAction("slot_primary")
                || !InputMap.HasAction("slot_bomb")
                || !InputMap.HasAction("drop_item"))
            {
                throw new InvalidOperationException("An Interact, equipment-slot or drop action is missing from the project InputMap.");
            }

            if (!bombModeController.ValidateMapSites(out string bombMapError))
            {
                throw new InvalidOperationException(
                    $"The integrated TestArena Bomb Sites are invalid: {bombMapError}");
            }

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

                if (attempt == 1)
                {
                    MethodInfo startMatchHandler = typeof(Main).GetMethod(
                        "OnMatchStartRequested",
                        BindingFlags.Instance | BindingFlags.NonPublic)
                        ?? throw new InvalidOperationException("Could not locate Main's Match-start handler.");

                    List<RoomParticipant> partialSpawnLineup = new()
                    {
                        new RoomParticipant
                        {
                            PeerId = main.Multiplayer.GetUniqueId(),
                            Role = RoomRoles.Player,
                            Team = 0,
                            Slot = 0
                        },
                        new RoomParticipant
                        {
                            PeerId = main.Multiplayer.GetUniqueId() + 1,
                            Role = RoomRoles.Player,
                            Team = 1,
                            Slot = 6
                        }
                    };
                    startMatchHandler.Invoke(main, new object[] { partialSpawnLineup });
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

                    MatchController failedStartMatch = main.GetNode<MatchController>("MatchController");
                    if (spawnedPlayers.GetChildCount() != 0
                        || failedStartMatch.HasRoster
                        || failedStartMatch.MatchPlayerCount != 0
                        || roomLobby.IsMatchActive
                        || roundController.CurrentPhase != GameState.RoundPhase.Inactive)
                    {
                        throw new InvalidOperationException(
                            "A failed second Player spawn left a Player node, committed MatchRoster or active Match/Round state.");
                    }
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
                     frame < 120 && roundController.CurrentPhase != GameState.RoundPhase.Result;
                     frame++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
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
                AssertPlayerRegistryReindexesOnOwnerPeerIdChanged(main, playerBeforeReset);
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
                     frame < 120 && roundController.CurrentPhase != GameState.RoundPhase.Result;
                     frame++)
                {
                    await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
                }

                if (roundController.CurrentPhase != GameState.RoundPhase.Result)
                {
                    throw new InvalidOperationException(
                        "The next Combat did not resolve with an empty Team B.");
                }

                PlayerController hostedPlayer = GetOnlyPlayer(spawnedPlayers);

                if (attempt == 2)
                {
                    MatchController match = main.GetNode<MatchController>("MatchController");
                    MatchAvatarManager avatarManager = main.GetNode<MatchAvatarManager>("MatchAvatarManager");
                    int expiredPeerId = main.Multiplayer.GetUniqueId();
                    if (!match.TryGetMatchPlayerId(expiredPeerId, out int forfeitedMatchPlayerId))
                    {
                        throw new InvalidOperationException("Could not resolve MatchPlayerId before reservation expiry.");
                    }

                    MethodInfo expiryHandler = typeof(Main).GetMethod(
                        "OnPlayerReservationExpired",
                        BindingFlags.Instance | BindingFlags.NonPublic)
                        ?? throw new InvalidOperationException("Could not locate reservation-expiry handler.");
                    expiryHandler.Invoke(main, new object[] { expiredPeerId });

                    if (!match.IsForfeited(forfeitedMatchPlayerId)
                        || match.TryGetPeerId(forfeitedMatchPlayerId, out _)
                        || avatarManager.AvatarCount != 0
                        || avatarManager.TryGetByMatchPlayerId(forfeitedMatchPlayerId, out _)
                        || !roundController.IsEliminated(forfeitedMatchPlayerId))
                    {
                        throw new InvalidOperationException(
                            "Expiry did not forfeit the MatchPlayer, release its PeerId and Avatar, and record Round elimination.");
                    }

                    expiryHandler.Invoke(main, new object[] { expiredPeerId });
                    if (avatarManager.AvatarCount != 0 || !match.IsForfeited(forfeitedMatchPlayerId))
                    {
                        throw new InvalidOperationException("A duplicate expiry callback mutated an already-forfeited MatchPlayer.");
                    }

                    int finalTeamAScore = match.TeamAScore;
                    int finalTeamBScore = match.TeamBScore;
                    int finalPlayedRounds = match.PlayedRounds;
                    Button endMatchButton = main.GetNode<Button>(
                        "RoomLobby/LobbyPanel/Layout/Actions/EndMatchButton");
                    endMatchButton.EmitSignal(BaseButton.SignalName.Pressed);
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

                    if (roundController.CurrentPhase != GameState.RoundPhase.Inactive
                        || spawnedPlayers.GetChildCount() != 0
                        || match.HasRoster
                        || match.Runtime is not null
                        || match.TeamAScore != finalTeamAScore
                        || match.TeamBScore != finalTeamBScore
                        || match.PlayedRounds != finalPlayedRounds)
                    {
                        throw new InvalidOperationException(
                            "Ending Match did not release active runtime/Avatar state while preserving the final scoreboard.");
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
                    ulong avatarInstanceId = hostedPlayer.GetInstanceId();
                    health.TakeDamage(new DamageInfo(1, null, Vector2.Zero, Vector2.Up));
                    if (health.CurrentHealth != 2)
                    {
                        throw new InvalidOperationException(
                            $"Expected server-owned health to become 2, got {health.CurrentHealth}.");
                    }

                    health.TakeDamage(new DamageInfo(1, null, Vector2.Zero, Vector2.Up));
                    health.TakeDamage(new DamageInfo(1, null, Vector2.Zero, Vector2.Up));
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

                    MatchAvatarManager avatarManager = main.GetNode<MatchAvatarManager>("MatchAvatarManager");
                    if (spawnedPlayers.GetChildCount() != 1
                        || !GodotObject.IsInstanceValid(hostedPlayer)
                        || hostedPlayer.GetInstanceId() != avatarInstanceId
                        || hostedPlayer.IsAlive
                        || !hostedPlayer.ControlBinding.IsOwnerConnected
                        || hostedPlayer.GetNode<Node2D>("Presentation/Vfx").Visible
                        || !hostedPlayer.GetNode<CollisionShape2D>("CollisionShape2D").Disabled
                        || !avatarManager.TryGetMatchPlayerId(hostedPlayer, out int eliminatedMatchPlayerId)
                        || !roundController.IsEliminated(eliminatedMatchPlayerId))
                    {
                        throw new InvalidOperationException(
                            "Health depletion did not leave the same inactive Avatar owned by MatchAvatarManager.");
                    }

                    for (int frame = 0; frame < 60
                        && (roundController.CurrentPhase == GameState.RoundPhase.Result
                            || hostedPlayer.GetNode<CollisionShape2D>("CollisionShape2D").Disabled
                            || !hostedPlayer.GetNode<Node2D>("Presentation/Vfx").Visible);
                        frame++)
                    {
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    }

                    if (roundController.CurrentPhase != GameState.RoundPhase.Prepare
                        || !GodotObject.IsInstanceValid(hostedPlayer)
                        || hostedPlayer.GetInstanceId() != avatarInstanceId
                        || !hostedPlayer.IsAlive
                        || !hostedPlayer.ControlBinding.IsOwnerConnected
                        || !hostedPlayer.GetNode<Node2D>("Presentation/Vfx").Visible
                        || hostedPlayer.GetNode<CollisionShape2D>("CollisionShape2D").Disabled
                        || roundController.IsEliminated(eliminatedMatchPlayerId))
                    {
                        throw new InvalidOperationException(
                            "Prepare did not restore the same eliminated Avatar's health, collision and presentation.");
                    }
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


    private static void AssertMatchRulesetAndRuntime()
    {
        PlayerLifeRules lifeRules = new(
            livesPerRound: 2,
            allowRespawn: true,
            allowRevive: true);
        AbilityRules abilityRules = new(new[]
        {
            new AbilityRule("revive", AbilityUseWindow.Prepare)
        });
        BombModeRuleset bombModeRuleset = BombModeRuleset.CreatePreset(
            mapId: "test_arena",
            startingAttackerTeamId: 1,
            roomRoundTimeSeconds: 120,
            life: lifeRules,
            abilities: abilityRules);
        MatchRuleset ruleset = bombModeRuleset.MatchRules;

        if (ruleset.GameModeId != BombModeRuleset.GameModeId
            || ruleset.Timing.PrepareDurationSeconds != 20
            || ruleset.Timing.RoundDurationSeconds != 120
            || ruleset.Timing.ResultDurationSeconds != 2
            || bombModeRuleset.ObjectiveRules.PlantDurationSeconds != 3
            || bombModeRuleset.ObjectiveRules.DefuseDurationSeconds != 5
            || bombModeRuleset.ObjectiveRules.FuseDurationSeconds != 40
            || !ruleset.Life.AllowRespawn
            || !ruleset.Life.AllowRevive
            || !ruleset.Abilities.IsEnabled("revive")
            || !ruleset.Abilities.CanUseIn("revive", AbilityUseWindow.Prepare)
            || ruleset.Abilities.CanUseIn("revive", AbilityUseWindow.Combat)
            || ruleset.Abilities.IsEnabled("not-enabled"))
        {
            throw new InvalidOperationException(
                "BombModeRuleset did not compose the Room timing override, independent Life/Ability policies and objective defaults.");
        }

        BombModeRuleset presetWithoutRoomOverride = BombModeRuleset.CreatePreset(
            mapId: "test_arena",
            startingAttackerTeamId: 0);
        if (presetWithoutRoomOverride.MatchRules.Timing.RoundDurationSeconds != 100)
        {
            throw new InvalidOperationException("Bomb preset did not use its 100-second Round clock when no Room override exists.");
        }

        bool mismatchedRotationRejected = false;
        try
        {
            _ = new MatchRuleset(
                BombModeRuleset.GameModeId,
                "test_arena",
                ruleset.Timing,
                ruleset.Life,
                ruleset.Abilities,
                new MatchScoringRules(7, 1, 0, roundsPerSideSwitch: 3),
                new RoleAssignmentRules(1, roundsPerSwitch: 2));
        }
        catch (ArgumentException)
        {
            mismatchedRotationRejected = true;
        }

        bool invalidDrawReasonRejected = false;
        try
        {
            _ = RoundResult.Draw(1, RoundOutcomeReason.TeamCannotContinue);
        }
        catch (ArgumentException)
        {
            invalidDrawReasonRejected = true;
        }

        if (!mismatchedRotationRejected || !invalidDrawReasonRejected)
        {
            throw new InvalidOperationException(
                "MatchRuleset accepted mismatched role/side rotations or RoundResult accepted a Draw reason for a Team win.");
        }

        MatchRuntime runtime = new(ruleset);
        if (runtime.GetCombatRole(1) != CombatRole.Attacker
            || runtime.GetCombatRole(0) != CombatRole.Defender
            || runtime.GetSpawnSide(0) != 0
            || runtime.GetSpawnSide(1) != 1)
        {
            throw new InvalidOperationException("MatchRuntime did not apply the configured opening role and physical side assignments.");
        }

        if (!runtime.TryCommitRoundResult(
                RoundResult.TeamWin(1, 1, RoundOutcomeReason.TeamCannotContinue))
            || !runtime.TryCommitRoundResult(
                RoundResult.Draw(2, RoundOutcomeReason.BothTeamsCannotContinue))
            || !runtime.TryCommitRoundResult(
                RoundResult.TeamWin(3, 0, RoundOutcomeReason.TeamCannotContinue)))
        {
            throw new InvalidOperationException("MatchRuntime rejected a sequential Round result.");
        }

        if (runtime.TeamAScore != 1
            || runtime.TeamBScore != 1
            || runtime.PlayedRounds != 3
            || runtime.GetCombatRole(0) != CombatRole.Attacker
            || runtime.GetCombatRole(1) != CombatRole.Defender
            || runtime.GetSpawnSide(0) != 1
            || runtime.GetSpawnSide(1) != 0)
        {
            throw new InvalidOperationException(
                "MatchRuntime did not count Draw progression, score wins or rotate both role and physical side after three played Rounds.");
        }

        if (runtime.TryCommitRoundResult(
                RoundResult.TeamWin(5, 0, RoundOutcomeReason.TeamCannotContinue)))
        {
            throw new InvalidOperationException("MatchRuntime accepted an out-of-order Round result.");
        }

        for (int roundIndex = 4; roundIndex <= 9; roundIndex++)
        {
            if (!runtime.TryCommitRoundResult(
                    RoundResult.TeamWin(roundIndex, 0, RoundOutcomeReason.TeamCannotContinue)))
            {
                throw new InvalidOperationException($"MatchRuntime rejected sequential Round {roundIndex}.");
            }
        }

        if (!runtime.IsComplete
            || runtime.WinningTeamId != 0
            || runtime.TeamAScore != 7
            || runtime.TeamBScore != 1
            || runtime.TryCommitRoundResult(
                RoundResult.TeamWin(10, 1, RoundOutcomeReason.TeamCannotContinue)))
        {
            throw new InvalidOperationException("MatchRuntime did not end immediately at first-to-7 or accepted a late result.");
        }

        runtime.Reset();
        if (runtime.IsComplete
            || runtime.PlayedRounds != 0
            || runtime.TeamAScore != 0
            || runtime.TeamBScore != 0
            || runtime.GetCombatRole(1) != CombatRole.Attacker)
        {
            throw new InvalidOperationException("MatchRuntime did not reset all Match-scoped progression.");
        }
    }

    private static void AssertBombRoundOutcomeEvaluator()
    {
        BombRoundOutcomeEvaluator evaluator = new();
        RoleAssignmentRules roleAssignment = new(startingAttackerTeamId: 0, roundsPerSwitch: 3);

        if (evaluator.Resolve(
                1, 0, roleAssignment, bombIsPlanted: false,
                teamACanContinue: true, teamBCanContinue: true,
                BombRoundTerminalEvent.None) is not null)
        {
            throw new InvalidOperationException("Bomb outcome resolved before a terminal fact existed.");
        }

        RoundResult? teamAEliminated = evaluator.Resolve(
            1, 0, roleAssignment, bombIsPlanted: false,
            teamACanContinue: false, teamBCanContinue: true,
            BombRoundTerminalEvent.None);
        RoundResult? teamBEliminated = evaluator.Resolve(
            1, 0, roleAssignment, bombIsPlanted: false,
            teamACanContinue: true, teamBCanContinue: false,
            BombRoundTerminalEvent.None);
        RoundResult? mutualElimination = evaluator.Resolve(
            1, 0, roleAssignment, bombIsPlanted: false,
            teamACanContinue: false, teamBCanContinue: false,
            BombRoundTerminalEvent.None);
        RoundResult? timeout = evaluator.Resolve(
            1, 0, roleAssignment, bombIsPlanted: false,
            teamACanContinue: true, teamBCanContinue: true,
            BombRoundTerminalEvent.RoundClockExpired);

        if (teamAEliminated?.WinningTeamId != 1
            || teamBEliminated?.WinningTeamId != 0
            || mutualElimination is not { IsDraw: true }
            || timeout?.WinningTeamId != 1
            || timeout.Reason != RoundOutcomeReason.RoundClockExpired)
        {
            throw new InvalidOperationException(
                "Bomb pre-plant elimination, mutual elimination or Defender timeout outcomes were incorrect.");
        }

        RoundResult? plantedDefuse = evaluator.Resolve(
            2, 0, roleAssignment, bombIsPlanted: true,
            teamACanContinue: true, teamBCanContinue: true,
            BombRoundTerminalEvent.BombDefused);
        RoundResult? plantedDetonation = evaluator.Resolve(
            2, 0, roleAssignment, bombIsPlanted: true,
            teamACanContinue: true, teamBCanContinue: true,
            BombRoundTerminalEvent.BombDetonated);
        RoundResult? plantedAttackerElimination = evaluator.Resolve(
            2, 0, roleAssignment, bombIsPlanted: true,
            teamACanContinue: false, teamBCanContinue: true,
            BombRoundTerminalEvent.None);
        RoundResult? plantedDefenderElimination = evaluator.Resolve(
            2, 0, roleAssignment, bombIsPlanted: true,
            teamACanContinue: true, teamBCanContinue: false,
            BombRoundTerminalEvent.None);
        RoundResult? plantedMutualElimination = evaluator.Resolve(
            2, 0, roleAssignment, bombIsPlanted: true,
            teamACanContinue: false, teamBCanContinue: false,
            BombRoundTerminalEvent.None);
        RoundResult? plantedRoundTimeout = evaluator.Resolve(
            2, 0, roleAssignment, bombIsPlanted: true,
            teamACanContinue: true, teamBCanContinue: true,
            BombRoundTerminalEvent.RoundClockExpired);
        RoundResult? rotatedDefenderElimination = evaluator.Resolve(
            4, 3, roleAssignment, bombIsPlanted: true,
            teamACanContinue: false, teamBCanContinue: true,
            BombRoundTerminalEvent.None);

        if (plantedDefuse?.WinningTeamId != 1
            || plantedDetonation?.WinningTeamId != 0
            || plantedAttackerElimination is not null
            || plantedDefenderElimination?.WinningTeamId != 0
            || plantedDefenderElimination?.Reason != RoundOutcomeReason.ObjectiveUncontested
            || plantedMutualElimination?.WinningTeamId != 0
            || plantedMutualElimination?.Reason != RoundOutcomeReason.ObjectiveUncontested
            || plantedRoundTimeout is not null
            || rotatedDefenderElimination?.WinningTeamId != 1
            || rotatedDefenderElimination?.Reason != RoundOutcomeReason.ObjectiveUncontested)
        {
            throw new InvalidOperationException(
                "Post-plant outcome must end immediately for Attackers only when no Defender can continue; attacker elimination alone must not end the Round.");
        }

        RoundResult? rotatedTimeout = evaluator.Resolve(
            4, 3, roleAssignment, bombIsPlanted: false,
            teamACanContinue: true, teamBCanContinue: true,
            BombRoundTerminalEvent.RoundClockExpired);
        if (rotatedTimeout?.WinningTeamId != 0)
        {
            throw new InvalidOperationException("Bomb timeout did not follow the CombatRole rotation after three played Rounds.");
        }
    }

    private static void AssertBombObjectiveRuntime()
    {
        BombObjectiveRules rules = new(3, 5, 40);
        BombObjectiveRuntime runtime = new(rules);
        System.Numerics.Vector2 spawnPosition = new(25.0f, 50.0f);
        if (!runtime.SpawnAt(spawnPosition)
            || runtime.State.Phase != BombObjectivePhase.Dropped
            || runtime.State.CarrierMatchPlayerId is not null
            || runtime.State.BombPosition != spawnPosition
            || runtime.SpawnAt(System.Numerics.Vector2.Zero))
        {
            throw new InvalidOperationException("Round start did not spawn exactly one unclaimed Bomb at its authored position.");
        }

        BombActorSnapshot attackerA = CreateBombActor(1, CombatRole.Attacker, position: spawnPosition);
        BombActorSnapshot attackerB = CreateBombActor(2, CombatRole.Attacker, position: spawnPosition);
        BombActorSnapshot defender = CreateBombActor(3, CombatRole.Defender, position: spawnPosition);
        if (runtime.TryPickup(defender)
            || runtime.State.Phase != BombObjectivePhase.Dropped
            || runtime.State.CarrierMatchPlayerId is not null)
        {
            throw new InvalidOperationException("A Defender pickup attempt must leave the Bomb unclaimed and Dropped.");
        }

        if (!runtime.TryPickup(attackerA)
            || runtime.State.CarrierMatchPlayerId != 1
            || runtime.State.Phase != BombObjectivePhase.Carried
            || runtime.TryPickup(attackerB))
        {
            throw new InvalidOperationException("Only one eligible Attacker may claim the Dropped Bomb.");
        }

        System.Numerics.Vector2 droppedPosition = new(45.0f, 60.0f);
        if (runtime.TryDrop(2, droppedPosition) != BombObjectiveEvent.None
            || runtime.TryDrop(1, droppedPosition) != BombObjectiveEvent.BombDropped
            || runtime.State.Phase != BombObjectivePhase.Dropped
            || runtime.State.CarrierMatchPlayerId is not null
            || runtime.State.BombPosition != droppedPosition
            || !runtime.TryPickup(attackerB)
            || runtime.State.CarrierMatchPlayerId != 2)
        {
            throw new InvalidOperationException("Only the carrier could drop the Bomb or another Attacker could not recover it.");
        }

        BombActorSnapshot plantingCarrier = CreateBombActor(2, CombatRole.Attacker);
        if (runtime.Tick(plantingCarrier, 2.0) != BombObjectiveEvent.PlantProgressed
            || Math.Abs(runtime.State.PlantProgressSeconds - 2.0) > 0.001)
        {
            throw new InvalidOperationException("A current Attacker carrier holding Interact did not accumulate plant progress.");
        }

        PlayerEquipment slotSelection = new();
        slotSelection.SetBombAvailable(true);
        BombObjectiveRuntime slotIndependentRuntime = new(rules);
        if (!slotIndependentRuntime.SpawnAt(System.Numerics.Vector2.Zero)
            || !slotIndependentRuntime.TryPickup(plantingCarrier)
            || slotSelection.SelectedSlot != PlayerEquipment.PrimarySlot
            || slotIndependentRuntime.Tick(plantingCarrier, 1.0) != BombObjectiveEvent.PlantProgressed
            || !slotSelection.TrySelectSlot(PlayerEquipment.BombSlot)
            || slotIndependentRuntime.Tick(plantingCarrier, 1.0) != BombObjectiveEvent.PlantProgressed
            || !slotSelection.TrySelectSlot(PlayerEquipment.PrimarySlot)
            || slotIndependentRuntime.Tick(plantingCarrier, 1.0) != BombObjectiveEvent.BombPlanted
            || slotIndependentRuntime.State.Phase != BombObjectivePhase.Planted
            || slotIndependentRuntime.State.SuccessfulPlantCount != 1)
        {
            throw new InvalidOperationException(
                "Planting while holding Interact must progress across Primary/Bomb slot changes and complete.");
        }

        BombActorSnapshot movingCarrier = CreateBombActor(2, CombatRole.Attacker, isStationary: false);
        if (runtime.Tick(movingCarrier, 0.1) != BombObjectiveEvent.PlantCancelled
            || runtime.State.Phase != BombObjectivePhase.Carried
            || runtime.State.PlantProgressSeconds != 0.0)
        {
            throw new InvalidOperationException("Movement did not cancel and reset plant progress.");
        }

        if (runtime.Tick(plantingCarrier, 3.0) != BombObjectiveEvent.BombPlanted
            || runtime.State.Phase != BombObjectivePhase.Planted
            || runtime.State.SuccessfulPlantCount != 1
            || Math.Abs(runtime.State.FuseRemainingSeconds - 40.0) > 0.001
            || runtime.TryPickup(attackerB))
        {
            throw new InvalidOperationException("A valid plant did not transition once to BombPlanted and start the fuse.");
        }

        if (runtime.Tick(defender, 5.0) != BombObjectiveEvent.BombDefused
            || runtime.State.Phase != BombObjectivePhase.Defused
            || runtime.State.FuseRemainingSeconds != 0.0
            || runtime.Tick(defender, 5.0) != BombObjectiveEvent.None)
        {
            throw new InvalidOperationException("A completed defuse did not win once and stop the fuse.");
        }

        BombObjectiveRules deadlineRules = new(1, 5, 5);
        BombActorSnapshot deadlineCarrier = CreateBombActor(1, CombatRole.Attacker);
        BombObjectiveRuntime deadlineRuntime = new(deadlineRules);
        if (!SpawnAndPickUp(deadlineRuntime, deadlineCarrier)
            || deadlineRuntime.Tick(deadlineCarrier, 1.0) != BombObjectiveEvent.BombPlanted
            || deadlineRuntime.Tick(defender, 5.0) != BombObjectiveEvent.BombDefused)
        {
            throw new InvalidOperationException("Defuse did not take priority over fuse expiry at the exact same deadline.");
        }

        BombObjectiveRuntime detonationRuntime = new(deadlineRules);
        if (!SpawnAndPickUp(detonationRuntime, deadlineCarrier)
            || detonationRuntime.Tick(deadlineCarrier, 1.0) != BombObjectiveEvent.BombPlanted
            || detonationRuntime.Tick(null, 5.0) != BombObjectiveEvent.BombDetonated
            || detonationRuntime.State.Phase != BombObjectivePhase.Detonated
            || detonationRuntime.Tick(null, 1.0) != BombObjectiveEvent.None)
        {
            throw new InvalidOperationException("Fuse expiry did not detonate once or reject later objective ticks.");
        }

        BombObjectiveRuntime cancelledDefuseRuntime = new(rules);
        if (!SpawnAndPickUp(cancelledDefuseRuntime, deadlineCarrier)
            || cancelledDefuseRuntime.Tick(deadlineCarrier, 3.0) != BombObjectiveEvent.BombPlanted
            || cancelledDefuseRuntime.Tick(defender, 2.0) != BombObjectiveEvent.DefuseProgressed
            || cancelledDefuseRuntime.Tick(
                CreateBombActor(3, CombatRole.Defender, isNearBomb: false),
                1.0) != BombObjectiveEvent.DefuseCancelled
            || cancelledDefuseRuntime.State.Phase != BombObjectivePhase.Planted
            || cancelledDefuseRuntime.State.DefuseProgressSeconds != 0.0)
        {
            throw new InvalidOperationException("Invalid defuse conditions did not cancel and reset defuse progress.");
        }

        BombObjectiveRuntime attackerCannotDefuseRuntime = new(rules);
        if (!SpawnAndPickUp(attackerCannotDefuseRuntime, deadlineCarrier)
            || attackerCannotDefuseRuntime.Tick(deadlineCarrier, 3.0) != BombObjectiveEvent.BombPlanted
            || attackerCannotDefuseRuntime.Tick(attackerA, 0.25) != BombObjectiveEvent.None
            || attackerCannotDefuseRuntime.State.Phase != BombObjectivePhase.Planted
            || attackerCannotDefuseRuntime.State.ActiveInteractorMatchPlayerId is not null
            || attackerCannotDefuseRuntime.State.DefuseProgressSeconds != 0.0)
        {
            throw new InvalidOperationException("An Attacker was allowed to interact with the Defuse objective.");
        }

        BombActorSnapshot firstDefender = CreateBombActor(3, CombatRole.Defender);
        BombActorSnapshot secondDefender = CreateBombActor(4, CombatRole.Defender);
        BombObjectiveRuntime handedOffDefuseRuntime = new(rules);
        if (!SpawnAndPickUp(handedOffDefuseRuntime, deadlineCarrier)
            || handedOffDefuseRuntime.Tick(deadlineCarrier, 3.0) != BombObjectiveEvent.BombPlanted
            || handedOffDefuseRuntime.Tick(firstDefender, 2.0) != BombObjectiveEvent.DefuseProgressed
            || handedOffDefuseRuntime.State.ActiveInteractorMatchPlayerId != 3
            || Math.Abs(handedOffDefuseRuntime.State.DefuseProgressSeconds - 2.0) > 0.001
            || handedOffDefuseRuntime.Tick(
                CreateBombActor(3, CombatRole.Defender, isHoldingInteract: false),
                0.1) != BombObjectiveEvent.DefuseCancelled
            || handedOffDefuseRuntime.State.ActiveInteractorMatchPlayerId is not null
            || handedOffDefuseRuntime.State.DefuseProgressSeconds != 0.0
            || handedOffDefuseRuntime.Tick(secondDefender, 2.0) != BombObjectiveEvent.DefuseProgressed
            || handedOffDefuseRuntime.State.ActiveInteractorMatchPlayerId != 4
            || Math.Abs(handedOffDefuseRuntime.State.DefuseProgressSeconds - 2.0) > 0.001
            || handedOffDefuseRuntime.Tick(secondDefender, 3.0) != BombObjectiveEvent.BombDefused)
        {
            throw new InvalidOperationException(
                "Defuse release did not cancel/reset the first Defender or let the next Defender finish from zero.");
        }

        BombObjectiveRuntime unavailableDefuserRuntime = new(rules);
        if (!SpawnAndPickUp(unavailableDefuserRuntime, deadlineCarrier)
            || unavailableDefuserRuntime.Tick(deadlineCarrier, 3.0) != BombObjectiveEvent.BombPlanted
            || unavailableDefuserRuntime.Tick(firstDefender, 2.0) != BombObjectiveEvent.DefuseProgressed
            || unavailableDefuserRuntime.NotifyParticipantUnavailable(
                3, new System.Numerics.Vector2(10.0f, 20.0f)) != BombObjectiveEvent.DefuseCancelled
            || unavailableDefuserRuntime.State.Phase != BombObjectivePhase.Planted
            || unavailableDefuserRuntime.State.ActiveInteractorMatchPlayerId is not null
            || unavailableDefuserRuntime.State.DefuseProgressSeconds != 0.0)
        {
            throw new InvalidOperationException("An unavailable active Defender did not cancel and reset their defuse.");
        }

        BombObjectiveRuntime disconnectedPlanterRuntime = new(rules);
        if (!SpawnAndPickUp(disconnectedPlanterRuntime, deadlineCarrier)
            || disconnectedPlanterRuntime.Tick(deadlineCarrier, 1.0) != BombObjectiveEvent.PlantProgressed
            || disconnectedPlanterRuntime.NotifyParticipantUnavailable(
                1, new System.Numerics.Vector2(10.0f, 20.0f)) != BombObjectiveEvent.BombDropped
            || disconnectedPlanterRuntime.State.PlantProgressSeconds != 0.0
            || disconnectedPlanterRuntime.State.Phase != BombObjectivePhase.Dropped)
        {
            throw new InvalidOperationException("Carrier disconnection during plant did not drop the Bomb and reset progress.");
        }

        runtime.ResetForRound();
        if (runtime.State.Phase != BombObjectivePhase.Inactive
            || runtime.State.CarrierMatchPlayerId is not null
            || runtime.State.SuccessfulPlantCount != 0)
        {
            throw new InvalidOperationException("Bomb objective state was not reset for the next Round.");
        }
    }

    private static BombActorSnapshot CreateBombActor(
        int matchPlayerId,
        CombatRole role,
        bool isAlive = true,
        bool isConnected = true,
        bool isStationary = true,
        bool isInsideBombSite = true,
        bool isNearBomb = true,
        bool isHoldingInteract = true,
        System.Numerics.Vector2? position = null)
    {
        return new BombActorSnapshot(
            matchPlayerId,
            role,
            isAlive,
            isConnected,
            position ?? System.Numerics.Vector2.Zero,
            isStationary,
            isInsideBombSite,
            isNearBomb,
            isHoldingInteract);
    }

    private static bool SpawnAndPickUp(BombObjectiveRuntime runtime, BombActorSnapshot carrier)
    {
        return runtime.SpawnAt(System.Numerics.Vector2.Zero) && runtime.TryPickup(carrier);
    }

    private async Task AssertBombSiteScene()
    {
        PackedScene arenaScene = GD.Load<PackedScene>("res://scenes/arena/test_arena.tscn")
            ?? throw new InvalidOperationException("Could not load the test arena scene.");
        Node2D arena = arenaScene.Instantiate<Node2D>();
        AddChild(arena);

        try
        {
            Marker2D bombSpawnPoint = arena.GetNodeOrNull<Marker2D>("BombSpawnPoint")
                ?? throw new InvalidOperationException("TestArena is missing its authored BombSpawnPoint.");
            BombWorldObject bombObject = arena.GetNode<BombWorldObject>("BombWorldObject");
            Node2D bombSites = arena.GetNode<Node2D>("BombSites");
            BombSiteArea siteA = bombSites.GetNode<BombSiteArea>("SiteA");
            BombSiteArea siteB = bombSites.GetNode<BombSiteArea>("SiteB");

            if (siteA.SiteId != "A"
                || siteB.SiteId != "B"
                || string.IsNullOrWhiteSpace(siteA.SiteId)
                || string.IsNullOrWhiteSpace(siteB.SiteId))
            {
                throw new InvalidOperationException(
                    "The test arena Bomb Sites do not have distinct, configured SiteIds.");
            }

            if (siteA.SiteShape is not RectangleShape2D shapeA
                || siteB.SiteShape is not RectangleShape2D shapeB)
            {
                throw new InvalidOperationException(
                    "The test arena Bomb Sites must expose editable RectangleShape2D resources.");
            }

            if (shapeA.GetInstanceId() == shapeB.GetInstanceId())
            {
                throw new InvalidOperationException(
                    "Bomb Site shape resources are shared between map instances.");
            }

            Vector2 siteBOriginalSize = shapeB.Size;
            shapeA.Size = new Vector2(180.0f, 200.0f);
            if (shapeB.Size != siteBOriginalSize)
            {
                throw new InvalidOperationException(
                    "Resizing one Bomb Site also changed the other site's shape resource.");
            }

            PackedScene playerScene = GD.Load<PackedScene>("res://scenes/player/player.tscn")
                ?? throw new InvalidOperationException("Could not load the Player scene for Bomb Site overlap testing.");
            PlayerController player = playerScene.Instantiate<PlayerController>();
            arena.GetNode<Node2D>("SpawnedPlayers").AddChild(player);

            player.GlobalPosition = siteA.GlobalPosition;
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            if (!siteA.ContainsPlayer(player))
            {
                throw new InvalidOperationException(
                    "Bomb Site A did not detect a Player body inside its authored region.");
            }

            player.GlobalPosition = Vector2.Zero;
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            if (siteA.ContainsPlayer(player) || siteB.ContainsPlayer(player))
            {
                throw new InvalidOperationException(
                    "A Bomb Site continued reporting a Player after it moved outside both regions.");
            }

            int pickupRequests = 0;
            Action<PlayerController> pickupHandler = candidate =>
            {
                if (candidate == player) pickupRequests++;
            };
            bombObject.PickupRequested += pickupHandler;
            bombObject.ConfigureAuthority(true);
            bombObject.ApplySnapshot(new BombModeSnapshot(
                1, BombObjectivePhase.Dropped, bombSpawnPoint.GlobalPosition,
                0, 0, 0.0f, 0.0f, 0.0f, 100.0f));
            for (int frame = 0; frame < 4; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            if (pickupRequests != 1)
            {
                throw new InvalidOperationException(
                    $"BombWorldObject did not emit exactly one pickup candidate from its Area2D; got {pickupRequests}.");
            }

            bombObject.SuppressPickupUntilExit(player);
            bombObject.ApplySnapshot(new BombModeSnapshot(
                1, BombObjectivePhase.Dropped, bombSpawnPoint.GlobalPosition,
                0, 0, 0.0f, 0.0f, 0.0f, 100.0f));
            for (int frame = 0; frame < 3; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            if (pickupRequests != 1)
            {
                throw new InvalidOperationException("The previous carrier could immediately pick up the Bomb without leaving its Area2D.");
            }

            player.GlobalPosition = bombSpawnPoint.GlobalPosition + new Vector2(120.0f, 0.0f);
            for (int frame = 0; frame < 3; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            player.GlobalPosition = bombSpawnPoint.GlobalPosition;
            for (int frame = 0; frame < 4; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            if (pickupRequests != 2)
            {
                throw new InvalidOperationException("The previous carrier could not repick the Bomb after leaving and re-entering its Area2D.");
            }

            Area2D defuseArea = bombObject.GetNode<Area2D>("DefuseArea");
            if (defuseArea.Monitoring)
            {
                throw new InvalidOperationException("DefuseArea must not monitor Players while the Bomb is only Dropped.");
            }

            bombObject.PickupRequested -= pickupHandler;
            bombObject.ConfigureAuthority(false);
            for (int frame = 0; frame < 3; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            player.GlobalPosition = bombObject.GlobalPosition;
            bombObject.ApplySnapshot(new BombModeSnapshot(
                1, BombObjectivePhase.Planted, bombObject.GlobalPosition,
                0, 0, 0.0f, 0.0f, 40.0f, 0.0f));
            for (int frame = 0; frame < 3; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            if (defuseArea.Monitoring || bombObject.IsPlayerInsideDefuseArea(player)
                || !bombObject.GetNode<Label>("Status").Text.Contains("HOLD E TO DEFUSE", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "A client-side Bomb replica enabled DefuseArea or failed to present the defuse interaction prompt.");
            }

            bombObject.ConfigureAuthority(true);
            for (int frame = 0; frame < 3; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            if (!defuseArea.Monitoring || !bombObject.IsPlayerInsideDefuseArea(player))
            {
                throw new InvalidOperationException("Host DefuseArea did not detect a Player standing inside its authored radius.");
            }

            player.GlobalPosition = bombObject.GlobalPosition + new Vector2(120.0f, 0.0f);
            for (int frame = 0; frame < 3; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            if (bombObject.IsPlayerInsideDefuseArea(player))
            {
                throw new InvalidOperationException("DefuseArea continued detecting a Player after they left its radius.");
            }

            player.GlobalPosition = bombObject.GlobalPosition;
            for (int frame = 0; frame < 3; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            if (!bombObject.IsPlayerInsideDefuseArea(player))
            {
                throw new InvalidOperationException("A Player could not re-enter the DefuseArea after returning to the Bomb.");
            }

            bombObject.ApplySnapshot(new BombModeSnapshot(
                1, BombObjectivePhase.Defused, bombObject.GlobalPosition,
                0, 0, 0.0f, 0.0f, 0.0f, 0.0f));
            for (int frame = 0; frame < 3; frame++)
            {
                await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            if (defuseArea.Monitoring || bombObject.IsPlayerInsideDefuseArea(player))
            {
                throw new InvalidOperationException("DefuseArea remained active after the Bomb reached a terminal Defused state.");
            }

            bombObject.ConfigureAuthority(false);

            player.GlobalPosition = siteB.GlobalPosition;
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            if (!siteB.ContainsPlayer(player) || siteA.ContainsPlayer(player))
            {
                throw new InvalidOperationException(
                    "Bomb Site B overlap detection did not stay independent from Bomb Site A.");
            }
        }
        finally
        {
            arena.QueueFree();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

    private static void AssertBombRoundRuntimeOrdering()
    {
        RoleAssignmentRules roles = new(startingAttackerTeamId: 0, roundsPerSwitch: 3);
        BombObjectiveRules boundaryRules = new(
            plantDurationSeconds: 1,
            defuseDurationSeconds: 5,
            fuseDurationSeconds: 40);
        BombActorSnapshot attacker = CreateBombActor(1, CombatRole.Attacker);
        BombActorSnapshot defender = CreateBombActor(2, CombatRole.Defender);

        BombObjectiveRuntime plantAtDeadlineBomb = new(boundaryRules);
        if (!SpawnAndPickUp(plantAtDeadlineBomb, attacker))
        {
            throw new InvalidOperationException("Could not start Bomb objective for plant/timeout ordering test.");
        }

        BombRoundRuntime plantAtDeadlineRound = new(
            roundIndex: 1,
            playedRoundsBeforeRound: 0,
            roleAssignment: roles,
            bombObjective: plantAtDeadlineBomb,
            roundDurationSeconds: 1);
        if (plantAtDeadlineRound.TickBombRound(
                1,
                attacker,
                teamACanContinue: true,
                teamBCanContinue: true) is not null
            || plantAtDeadlineBomb.State.Phase != BombObjectivePhase.Planted
            || Math.Abs(plantAtDeadlineRound.RemainingRoundSeconds - 1.0) > 0.001)
        {
            throw new InvalidOperationException(
                "Plant completion at the Round-clock boundary did not switch to BombPlanted before timeout advancement.");
        }

        BombObjectiveRuntime defuseWinBomb = new(boundaryRules);
        if (!SpawnAndPickUp(defuseWinBomb, attacker))
        {
            throw new InvalidOperationException("Could not start Bomb objective for successful defuse Round test.");
        }

        BombRoundRuntime defuseWinRound = new(
            roundIndex: 1,
            playedRoundsBeforeRound: 0,
            roleAssignment: roles,
            bombObjective: defuseWinBomb,
            roundDurationSeconds: 1);
        if (defuseWinRound.TickBombRound(
                1,
                attacker,
                teamACanContinue: true,
                teamBCanContinue: true) is not null
            || defuseWinBomb.State.Phase != BombObjectivePhase.Planted)
        {
            throw new InvalidOperationException("The Bomb did not enter Planted before the Defuse Round test.");
        }

        RoundResult? defuseResult = defuseWinRound.TickBombRound(
            5,
            defender,
            teamACanContinue: true,
            teamBCanContinue: true);
        if (defuseResult?.WinningTeamId != 1
            || defuseResult.Reason != RoundOutcomeReason.ObjectiveSecured
            || defuseWinBomb.State.Phase != BombObjectivePhase.Defused
            || defuseWinBomb.State.FuseRemainingSeconds != 0.0
            || Math.Abs(defuseWinRound.RemainingRoundSeconds - 1.0) > 0.001)
        {
            throw new InvalidOperationException(
                "A completed Defuse did not resolve the Round for Defenders while keeping the Round clock stopped.");
        }

        BombObjectiveRuntime eliminationAtPlantBomb = new(boundaryRules);
        if (!SpawnAndPickUp(eliminationAtPlantBomb, attacker))
        {
            throw new InvalidOperationException("Could not start Bomb objective for elimination/plant ordering test.");
        }

        BombRoundRuntime eliminationAtPlantRound = new(
            roundIndex: 1,
            playedRoundsBeforeRound: 0,
            roleAssignment: roles,
            bombObjective: eliminationAtPlantBomb,
            roundDurationSeconds: 1);
        RoundResult? eliminationResult = eliminationAtPlantRound.TickBombRound(
            1,
            attacker,
            teamACanContinue: false,
            teamBCanContinue: true);
        if (eliminationResult?.WinningTeamId != 1
            || eliminationResult.Reason != RoundOutcomeReason.TeamCannotContinue
            || eliminationAtPlantBomb.State.Phase != BombObjectivePhase.Carried
            || eliminationAtPlantBomb.State.PlantProgressSeconds != 0.0)
        {
            throw new InvalidOperationException(
                "Pre-plant team viability did not resolve before same-step plant progress.");
        }

        BombObjectiveRuntime plantedDefenderEliminationBomb = new(boundaryRules);
        if (!SpawnAndPickUp(plantedDefenderEliminationBomb, attacker))
        {
            throw new InvalidOperationException("Could not start Bomb objective for post-plant Defender elimination test.");
        }

        BombRoundRuntime plantedDefenderEliminationRound = new(
            roundIndex: 1,
            playedRoundsBeforeRound: 0,
            roleAssignment: roles,
            bombObjective: plantedDefenderEliminationBomb,
            roundDurationSeconds: 1);
        plantedDefenderEliminationRound.TickBombRound(
            1,
            attacker,
            teamACanContinue: true,
            teamBCanContinue: true);
        RoundResult? afterDefenderElimination = plantedDefenderEliminationRound.TickBombRound(
            1,
            null,
            teamACanContinue: true,
            teamBCanContinue: false);
        if (afterDefenderElimination?.WinningTeamId != 0
            || afterDefenderElimination?.Reason != RoundOutcomeReason.ObjectiveUncontested
            || plantedDefenderEliminationBomb.State.Phase != BombObjectivePhase.Planted
            || Math.Abs(plantedDefenderEliminationBomb.State.FuseRemainingSeconds - 40.0) > 0.001
            || Math.Abs(plantedDefenderEliminationRound.RemainingRoundSeconds - 1.0) > 0.001)
        {
            throw new InvalidOperationException(
                "Eliminating the last Defender after plant did not award Attackers before the next objective/fuse tick.");
        }

        BombObjectiveRuntime plantedAttackerEliminationBomb = new(boundaryRules);
        if (!SpawnAndPickUp(plantedAttackerEliminationBomb, attacker))
        {
            throw new InvalidOperationException("Could not start Bomb objective for post-plant Attacker elimination test.");
        }

        BombRoundRuntime plantedAttackerEliminationRound = new(
            roundIndex: 1,
            playedRoundsBeforeRound: 0,
            roleAssignment: roles,
            bombObjective: plantedAttackerEliminationBomb,
            roundDurationSeconds: 1);
        plantedAttackerEliminationRound.TickBombRound(
            1,
            attacker,
            teamACanContinue: true,
            teamBCanContinue: true);
        RoundResult? afterAttackerElimination = plantedAttackerEliminationRound.TickBombRound(
            1,
            null,
            teamACanContinue: false,
            teamBCanContinue: true);
        if (afterAttackerElimination is not null
            || plantedAttackerEliminationBomb.State.Phase != BombObjectivePhase.Planted
            || Math.Abs(plantedAttackerEliminationBomb.State.FuseRemainingSeconds - 39.0) > 0.001
            || Math.Abs(plantedAttackerEliminationRound.RemainingRoundSeconds - 1.0) > 0.001)
        {
            throw new InvalidOperationException(
                "Eliminating all Attackers after plant incorrectly ended the Round or stopped the Bomb fuse.");
        }

        BombObjectiveRuntime timeoutBomb = new(boundaryRules);
        if (!SpawnAndPickUp(timeoutBomb, attacker))
        {
            throw new InvalidOperationException("Could not start Bomb objective for timeout test.");
        }

        BombRoundRuntime timeoutRound = new(
            roundIndex: 1,
            playedRoundsBeforeRound: 0,
            roleAssignment: roles,
            bombObjective: timeoutBomb,
            roundDurationSeconds: 1);
        RoundResult? timeout = timeoutRound.TickBombRound(
            1,
            null,
            teamACanContinue: true,
            teamBCanContinue: true);
        if (timeout?.WinningTeamId != 1
            || timeout.Reason != RoundOutcomeReason.RoundClockExpired)
        {
            throw new InvalidOperationException("Unplanted Round timeout did not award the Defender.");
        }
    }

    private static void AssertRoundParticipantState()
    {
        RoundParticipantState state = new(17);
        if (state.MatchPlayerId != 17
            || state.IsEliminated
            || !state.TryEliminate()
            || !state.IsEliminated
            || state.TryEliminate()
            || !state.ResetForPrepare()
            || state.IsEliminated
            || state.ResetForPrepare())
        {
            throw new InvalidOperationException(
                "RoundParticipantState did not enforce idempotent elimination and Prepare reset.");
        }

        bool invalidIdentityRejected = false;
        try
        {
            _ = new RoundParticipantState(0);
        }
        catch (ArgumentOutOfRangeException)
        {
            invalidIdentityRejected = true;
        }

        if (!invalidIdentityRejected)
        {
            throw new InvalidOperationException("RoundParticipantState accepted a non-positive MatchPlayerId.");
        }
    }

    private static void AssertMatchRosterIdentity()
    {
        RoomMembership membership = new();
        if (!membership.TryAddHost(101)
            || !membership.TryAddPlayer(202, 2, out _)
            || !membership.TryAddSpectator(303, 2, out _))
        {
            throw new InvalidOperationException("Could not create Room participants for MatchRoster tests.");
        }

        List<RoomParticipant> playerSnapshot = membership.GetPlayerSnapshot();
        List<MatchPlayerSeed> seeds = playerSnapshot
            .Select(participant => new MatchPlayerSeed(
                participant.PeerId,
                participant.Team,
                participant.Slot))
            .ToList();
        MatchRoster candidate = MatchRoster.CreateCandidate(seeds);

        if (candidate.Count != 2
            || !candidate.TryGetMatchPlayerId(101, out int hostMatchPlayerId)
            || !candidate.TryGetMatchPlayerId(202, out int teammateMatchPlayerId)
            || hostMatchPlayerId == teammateMatchPlayerId
            || candidate.TryGetMatchPlayerId(303, out _))
        {
            throw new InvalidOperationException(
                "MatchRoster did not create exactly one unique identity per Player and exclude the Room Spectator.");
        }

        MatchPlayer hostPlayer = candidate.Players.Single(player =>
            player.MatchPlayerId == hostMatchPlayerId);
        int frozenTeam = hostPlayer.Team;
        int frozenSlot = hostPlayer.Slot;
        RoomParticipant hostSnapshot = playerSnapshot.Single(participant => participant.PeerId == 101);
        hostSnapshot.Team = 1;
        hostSnapshot.Slot = 1;
        if (hostPlayer.Team != frozenTeam || hostPlayer.Slot != frozenSlot || frozenTeam != 0 || frozenSlot != 0)
        {
            throw new InvalidOperationException("MatchRoster did not preserve immutable Team/Slot copies.");
        }

        MatchController matchController = new();
        if (!matchController.PrepareMatchStart(BombModeRuleset.CreatePreset("test_arena", 0).MatchRules)
            || matchController.HasRoster
            || !matchController.CommitMatchStart(candidate)
            || !matchController.HasRoster
            || matchController.MatchPlayerCount != 2
            || !matchController.TryGetMatchPlayerId(101, out int committedId)
            || committedId != hostMatchPlayerId)
        {
            throw new InvalidOperationException("MatchController did not commit the completed candidate roster.");
        }

        if (!matchController.TryRebindPeerId(101, 501)
            || !matchController.TryRebindPeerId(501, 601)
            || !matchController.TryGetMatchPlayerId(601, out int reboundId)
            || reboundId != hostMatchPlayerId
            || !matchController.TryGetPeerId(hostMatchPlayerId, out int currentPeerId)
            || currentPeerId != 601
            || matchController.TryGetMatchPlayerId(101, out _)
            || matchController.TryGetMatchPlayerId(501, out _))
        {
            throw new InvalidOperationException(
                "Repeated PeerId rebind did not preserve MatchPlayerId and remove stale bindings.");
        }

        const string resumeToken = "match-roster-resume-token";
        if (!membership.TrySetResumeToken(202, resumeToken)
            || !membership.TryReserveDisconnectedPlayer(202, 1_000, 30_000)
            || !membership.TryResumePlayer(
                404,
                resumeToken,
                6_000,
                out int firstPreviousPeerId,
                out _)
            || firstPreviousPeerId != 202
            || !matchController.TryRebindPeerId(firstPreviousPeerId, 404)
            || !matchController.TryGetMatchPlayerId(404, out int firstResumedId)
            || firstResumedId != teammateMatchPlayerId)
        {
            throw new InvalidOperationException(
                "A Room-validated reservation claim did not preserve the existing MatchPlayerId.");
        }

        if (membership.TryResumePlayer(405, resumeToken, 7_000, out _, out _)
            || !matchController.TryGetPeerId(teammateMatchPlayerId, out int peerAfterDuplicateClaim)
            || peerAfterDuplicateClaim != 404)
        {
            throw new InvalidOperationException(
                "A duplicate claim while the Room participant was connected changed its Match binding.");
        }

        if (!membership.TryReserveDisconnectedPlayer(404, 7_000, 30_000)
            || membership.TryResumePlayer(405, "invalid-resume-token", 8_000, out _, out _)
            || !matchController.TryGetPeerId(teammateMatchPlayerId, out int peerAfterInvalidToken)
            || peerAfterInvalidToken != 404)
        {
            throw new InvalidOperationException(
                "An invalid ResumeToken changed the MatchPlayerId-to-PeerId mapping.");
        }

        if (!membership.TryResumePlayer(
                505,
                resumeToken,
                9_000,
                out int secondPreviousPeerId,
                out _)
            || secondPreviousPeerId != 404
            || !matchController.TryRebindPeerId(secondPreviousPeerId, 505)
            || !matchController.TryGetMatchPlayerId(505, out int secondResumedId)
            || secondResumedId != teammateMatchPlayerId)
        {
            throw new InvalidOperationException(
                "A second Room-validated reconnect did not retain the same MatchPlayerId.");
        }

        if (!membership.TryReserveDisconnectedPlayer(505, 10_000, 30_000)
            || membership.TryResumePlayer(606, resumeToken, 40_000, out _, out _)
            || !matchController.TryGetPeerId(teammateMatchPlayerId, out int peerAfterExpiry)
            || peerAfterExpiry != 505)
        {
            throw new InvalidOperationException(
                "An expired reservation reclaimed a Player or changed its Match identity binding.");
        }

        if (matchController.TryRebindPeerId(601, 505)
            || !matchController.TryGetPeerId(hostMatchPlayerId, out currentPeerId)
            || currentPeerId != 601
            || !matchController.TryGetPeerId(teammateMatchPlayerId, out int unchangedTeammatePeerId)
            || unchangedTeammatePeerId != 505)
        {
            throw new InvalidOperationException(
                "A PeerId collision stole a current MatchRoster binding.");
        }

        if (!matchController.TryMarkForfeited(teammateMatchPlayerId)
            || !matchController.IsForfeited(teammateMatchPlayerId)
            || matchController.TryMarkForfeited(teammateMatchPlayerId)
            || matchController.TryMarkForfeited(999)
            || matchController.TryGetPeerId(teammateMatchPlayerId, out _)
            || matchController.TryGetMatchPlayerId(505, out _)
            || matchController.TryRebindPeerId(999, 700)
            || matchController.TryRebindPeerId(601, 0)
            || !matchController.TryGetPeerId(hostMatchPlayerId, out currentPeerId)
            || currentPeerId != 601
            || matchController.IsForfeited(hostMatchPlayerId))
        {
            throw new InvalidOperationException(
                "Forfeit did not preserve the Match identity while releasing its expired PeerId binding.");
        }

        bool duplicatePeerRejected = false;
        try
        {
            MatchRoster.CreateCandidate(new[]
            {
                new MatchPlayerSeed(1, 0, 0),
                new MatchPlayerSeed(1, 1, 0)
            });
        }
        catch (ArgumentException)
        {
            duplicatePeerRejected = true;
        }

        if (!duplicatePeerRejected)
        {
            throw new InvalidOperationException("MatchRoster accepted duplicate PeerId seeds.");
        }

        string snapshotPayload = new RoomReplication().SerializeSnapshot(new RoomSnapshot
        {
            Participants = membership.GetSnapshot()
                .Select(participant => new RoomParticipantSnapshot
                {
                    PeerId = participant.PeerId,
                    Role = participant.Role,
                    Team = participant.Team,
                    Slot = participant.Slot,
                    IsConnected = participant.IsConnected,
                    IsEliminated = !participant.IsConnected
                })
                .ToList()
        });
        if (snapshotPayload.Contains("matchPlayerId", StringComparison.OrdinalIgnoreCase)
            || snapshotPayload.Contains("resumeToken", StringComparison.OrdinalIgnoreCase))
        {
            throw new InvalidOperationException("RoomSnapshot exposed MatchPlayerId or ResumeToken.");
        }

        matchController.EndMatch();
        if (matchController.HasRoster || matchController.MatchPlayerCount != 0)
        {
            throw new InvalidOperationException("MatchController retained MatchPlayerId state after Match end.");
        }

        matchController.ResetSession();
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
                .Select(participant => new RoomParticipantSnapshot
                {
                    PeerId = participant.PeerId,
                    Role = participant.Role,
                    Team = participant.Team,
                    Slot = participant.Slot,
                    IsConnected = participant.IsConnected,
                    IsEliminated = !participant.IsConnected
                })
                .ToList()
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

        Dictionary<int, bool> eliminationPresentation = new();
        List<int> initialTargets = RoomParticipantPresentation.GetLivingTeammatePeerIds(
            membership.GetPlayerSnapshot(),
            eliminationPresentation,
            1);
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

        List<int> multipleTargets = RoomParticipantPresentation.GetLivingTeammatePeerIds(
            membership.GetPlayerSnapshot(),
            eliminationPresentation,
            1);
        if (!multipleTargets.SequenceEqual(new[] { 3, 5 }))
        {
            throw new InvalidOperationException(
                $"Expected sorted living teammates [3, 5], got [{string.Join(", ", multipleTargets)}].");
        }

        eliminationPresentation[3] = true;
        if (!RoomParticipantPresentation.GetLivingTeammatePeerIds(
                membership.GetPlayerSnapshot(),
                eliminationPresentation,
                1).SequenceEqual(new[] { 5 }))
        {
            throw new InvalidOperationException("An eliminated teammate remained an eligible spectate target.");
        }

        if (!membership.TryReserveDisconnectedPlayer(5, 1_000, 30_000)
            || RoomParticipantPresentation.GetLivingTeammatePeerIds(
                membership.GetPlayerSnapshot(),
                eliminationPresentation,
                1).Count != 0)
        {
            throw new InvalidOperationException("A disconnected teammate remained an eligible spectate target.");
        }

        if (!membership.TryGetParticipant(1, out RoomParticipant? owner)
            || owner is null
            || owner.Role != RoomRoles.Player
            || owner.Team != 0
            || owner.Slot != 0)
        {
            throw new InvalidOperationException("Spectate target selection changed the Player's identity or slot.");
        }

        membership.Replace(new[]
        {
            new RoomParticipant { PeerId = 1, Role = RoomRoles.Player, Team = 0, Slot = 0 },
            new RoomParticipant { PeerId = 5, Role = RoomRoles.Player, Team = 0, Slot = 2 }
        }, false);
        eliminationPresentation.Clear();
        if (!RoomParticipantPresentation.GetLivingTeammatePeerIds(
                membership.GetPlayerSnapshot(),
                eliminationPresentation,
                1).SequenceEqual(new[] { 5 }))
        {
            throw new InvalidOperationException("A teammate who became eligible again was not restored as a spectate target.");
        }

        if (RoomParticipantPresentation.GetLivingTeammatePeerIds(
                membership.GetPlayerSnapshot(),
                eliminationPresentation,
                999).Count != 0
            || RoomParticipantPresentation.GetLivingTeammatePeerIds(
                membership.GetPlayerSnapshot(),
                eliminationPresentation,
                2).Count != 0)
        {
            throw new InvalidOperationException("Invalid or enemy-team participants received teammate spectate targets.");
        }
    }

    private void AssertEliminatedSpectatorCamera()
    {
        PackedScene playerScene = GD.Load<PackedScene>("res://scenes/player/player.tscn")
            ?? throw new InvalidOperationException("Could not load the Player scene for spectating tests.");

        PlayerController player = playerScene.Instantiate<PlayerController>();
        AddChild(player);
        player.TakeDamage(new DamageInfo(3, player, player.GlobalPosition, Vector2.Zero));

        Camera2D camera = player.GetNode<Camera2D>("LocalView/PlayerCamera");
        if (camera.Enabled)
        {
            throw new InvalidOperationException("An eliminated Player camera was enabled before selecting a spectate target.");
        }

        player.SetSpectatorCameraActive(true);
        if (!camera.Enabled || !player.ControlBinding.IsOwnerConnected || player.IsAlive)
        {
            throw new InvalidOperationException(
                "Activating the spectator camera enabled neither the camera nor preserved eliminated input restrictions.");
        }

        player.SetSpectatorCameraActive(false);
        if (camera.Enabled || !player.ControlBinding.IsOwnerConnected || player.IsAlive)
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
            || !membership.TryReserveDisconnectedPlayer(2, 1_000, 30_000))
        {
            throw new InvalidOperationException("RoomMembership could not create a disconnected Player reservation.");
        }

        if (!membership.TryGetParticipant(2, out RoomParticipant? disconnected)
            || disconnected is null
            || disconnected.IsConnected)
        {
            throw new InvalidOperationException("RoomMembership did not preserve the disconnected reservation.");
        }

        RoomReplication replication = new();
        string reservationSnapshot = replication.SerializeSnapshot(new RoomSnapshot
        {
            Participants = membership.GetSnapshot()
                .Select(participant => new RoomParticipantSnapshot
                {
                    PeerId = participant.PeerId,
                    Role = participant.Role,
                    Team = participant.Team,
                    Slot = participant.Slot,
                    IsConnected = participant.IsConnected,
                    IsEliminated = !participant.IsConnected
                })
                .ToList()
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
            || !resumed.IsConnected)
        {
            throw new InvalidOperationException("A Player could not resume after 5 seconds with the same identity, Team, Slot and eliminated state.");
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

    private static void AssertPlayerRegistryReindexesOnOwnerPeerIdChanged(
        Node mainNode,
        PlayerController player)
    {
        MatchAvatarManager manager = mainNode.GetNode<MatchAvatarManager>("MatchAvatarManager");
        int originalPeerId = player.ControlBinding.OwnerPeerId;
        int reboundPeerId = originalPeerId + 1_000;

        try
        {
            if (!manager.TryGetByPeerId(originalPeerId, out PlayerController? initial)
                || initial != player)
            {
                throw new InvalidOperationException("MatchAvatarManager did not index the initial PeerId.");
            }

            player.ControlBinding.IsOwnerConnected = false;
            if (!manager.TryGetByPeerId(originalPeerId, out PlayerController? reserved)
                || reserved != player
                || manager.ResolvePlayer(originalPeerId) is not null)
            {
                throw new InvalidOperationException(
                    "Disconnecting a Player must retain its identity lookup but reject active-peer gameplay routing.");
            }
            player.ControlBinding.IsOwnerConnected = true;

            player.ControlBinding.OwnerPeerId = reboundPeerId;
            if (manager.TryGetByPeerId(originalPeerId, out _)
                || !manager.TryGetByPeerId(reboundPeerId, out PlayerController? rebound)
                || rebound != player)
            {
                throw new InvalidOperationException("OwnerPeerId change did not update the manager's derived PeerId index.");
            }

            player.ControlBinding.OwnerPeerId = 0;
            if (manager.TryGetByPeerId(reboundPeerId, out _))
            {
                throw new InvalidOperationException("An unowned Avatar remained addressable by PeerId.");
            }

            player.ControlBinding.OwnerPeerId = originalPeerId;
            if (!manager.TryGetByPeerId(originalPeerId, out PlayerController? restored)
                || restored != player)
            {
                throw new InvalidOperationException("Restoring a positive PeerId did not restore the derived index.");
            }
        }
        finally
        {
            if (GodotObject.IsInstanceValid(player) && player.ControlBinding.OwnerPeerId != originalPeerId)
            {
                player.ControlBinding.OwnerPeerId = originalPeerId;
            }
        }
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
        PlayerInputAdapter input = player.GetNode<PlayerInputAdapter>("PlayerInput");
        PlayerSimulationAdapter simulation = player.GetNode<PlayerSimulationAdapter>("Simulation");
        if (input.IsPhysicsProcessing() || input.IsProcessingUnhandledInput()
            || simulation.IsPhysicsProcessing())
        {
            throw new InvalidOperationException(
                "Player adapters still process physics or unhandled input after session teardown begins.");
        }
    }

    private static void AssertPlayerDomain()
    {
        bool rejectedInvalidConfiguration = false;
        try
        {
            _ = new PlayerConfiguration(0);
        }
        catch (ArgumentOutOfRangeException)
        {
            rejectedInvalidConfiguration = true;
        }

        bool rejectedInvalidMoveSpeed = false;
        try
        {
            _ = new PlayerConfiguration(3, float.NaN);
        }
        catch (ArgumentOutOfRangeException)
        {
            rejectedInvalidMoveSpeed = true;
        }

        if (!rejectedInvalidConfiguration || !rejectedInvalidMoveSpeed)
        {
            throw new InvalidOperationException("PlayerConfiguration accepted invalid health or movement configuration.");
        }

        PlayerEquipment equipment = new();
        if (!equipment.TrySelectSlot(PlayerEquipment.PrimarySlot)
            || equipment.TrySelectSlot(PlayerEquipment.BombSlot))
        {
            throw new InvalidOperationException("A Player without the Bomb accepted the Bomb slot.");
        }

        equipment.SetBombAvailable(true);
        if (!equipment.TrySelectSlot(PlayerEquipment.BombSlot)
            || equipment.SelectedSlot != PlayerEquipment.BombSlot)
        {
            throw new InvalidOperationException("A Player carrying the Bomb could not select the Bomb slot.");
        }

        equipment.SetBombAvailable(false);
        if (equipment.HasBomb || equipment.SelectedSlot != PlayerEquipment.PrimarySlot)
        {
            throw new InvalidOperationException("Losing the Bomb did not restore the Primary slot.");
        }

        PlayerState state = new(new PlayerConfiguration(3, 180.0f));
        if (state.CurrentHealth != 3 || state.MaximumHealth != 3 || !state.IsAlive)
        {
            throw new InvalidOperationException("PlayerState did not initialize from its configuration.");
        }

        PlayerDamageResult partialDamage = state.ApplyDamage(2);
        if (partialDamage.PreviousHealth != 3
            || partialDamage.CurrentHealth != 1
            || partialDamage.DamageApplied != 2
            || partialDamage.WasDepleted
            || !state.IsAlive)
        {
            throw new InvalidOperationException("PlayerState did not apply valid non-lethal damage.");
        }

        PlayerDamageResult ignoredDamage = state.ApplyDamage(0);
        if (ignoredDamage.Changed || state.CurrentHealth != 1)
        {
            throw new InvalidOperationException("PlayerState mutated for non-positive damage.");
        }

        PlayerDamageResult lethalDamage = state.ApplyDamage(10);
        if (lethalDamage.PreviousHealth != 1
            || lethalDamage.CurrentHealth != 0
            || lethalDamage.DamageApplied != 1
            || !lethalDamage.WasDepleted
            || state.IsAlive)
        {
            throw new InvalidOperationException("PlayerState did not clamp lethal/overkill damage to zero.");
        }

        PlayerDamageResult afterDeath = state.ApplyDamage(1);
        if (afterDeath.Changed || afterDeath.WasDepleted || state.CurrentHealth != 0)
        {
            throw new InvalidOperationException("PlayerState accepted damage after depletion.");
        }

        state.Restore();
        state.Restore();
        if (state.CurrentHealth != state.MaximumHealth || !state.IsAlive)
        {
            throw new InvalidOperationException("PlayerState Restore was not idempotent.");
        }

        state.ApplyDamage(1);
        if (!state.SetCurrentHealth(99)
            || state.CurrentHealth != state.MaximumHealth
            || !state.SetCurrentHealth(-5)
            || state.CurrentHealth != 0)
        {
            throw new InvalidOperationException("PlayerState did not clamp replicated health snapshots.");
        }
    }

    private static void AssertPlayerRuntime()
    {
        PlayerState state = new(new PlayerConfiguration(3, 180.0f));
        FakePlayerMotor motor = new();
        PlayerRuntime runtime = new(state, motor);

        if (!runtime.ReceiveMovement(new PlayerMovementCommand(2.0f, 0.0f, MathF.PI / 2.0f)))
        {
            throw new InvalidOperationException("PlayerRuntime rejected a finite movement command.");
        }

        runtime.Tick(0.016f);
        if (MathF.Abs(motor.DirectionX - 1.0f) > 0.001f
            || MathF.Abs(motor.DirectionY) > 0.001f
            || MathF.Abs(motor.TargetRotation - MathF.PI / 2.0f) > 0.001f
            || MathF.Abs(motor.MoveSpeed - 180.0f) > 0.001f)
        {
            throw new InvalidOperationException("PlayerRuntime did not normalize and forward movement intent.");
        }

        runtime.Tick(0.31f);
        if (MathF.Abs(motor.DirectionX) > 0.001f || MathF.Abs(motor.DirectionY) > 0.001f)
        {
            throw new InvalidOperationException("PlayerRuntime did not neutralize stale movement input.");
        }

        motor.SetCurrentRotationForTest(MathF.PI / 3.0f);
        runtime.ClearMovement();
        runtime.Tick(0.016f);
        if (MathF.Abs(motor.TargetRotation - MathF.PI / 3.0f) > 0.001f
            || MathF.Abs(motor.DirectionX) > 0.001f
            || MathF.Abs(motor.DirectionY) > 0.001f)
        {
            throw new InvalidOperationException("Clearing Player movement did not preserve the current facing.");
        }

        if (runtime.ReceiveMovement(new PlayerMovementCommand(float.NaN, 0.0f, 0.0f)))
        {
            throw new InvalidOperationException("PlayerRuntime accepted a non-finite movement command.");
        }

        runtime.ApplyDamage(3);
        if (runtime.ReceiveMovement(new PlayerMovementCommand(1.0f, 0.0f, 0.0f)))
        {
            throw new InvalidOperationException("PlayerRuntime accepted movement after Player depletion.");
        }

        int movementCountBeforeDeathTick = motor.MoveCount;
        runtime.Tick(0.016f);
        if (motor.MoveCount != movementCountBeforeDeathTick
            || MathF.Abs(motor.DirectionX) > 0.001f
            || MathF.Abs(motor.DirectionY) > 0.001f)
        {
            throw new InvalidOperationException("PlayerRuntime continued simulating movement while depleted.");
        }

        runtime.ReceiveMovement(new PlayerMovementCommand(0.0f, 1.0f, MathF.PI / 2.0f));
        // PlayerController resets CharacterBody2D.Rotation before resetting PlayerRuntime.
        motor.SetCurrentRotationForTest(0.0f);
        runtime.ResetMovement(0.0f);
        runtime.Restore();
        runtime.Tick(0.016f);
        if (!runtime.State.IsAlive
            || runtime.State.CurrentHealth != 3
            || MathF.Abs(motor.DirectionX) > 0.001f
            || MathF.Abs(motor.DirectionY) > 0.001f
            || MathF.Abs(motor.TargetRotation) > 0.001f)
        {
            throw new InvalidOperationException(
                "PlayerRuntime did not restore health and reset movement/rotation state for a new Round.");
        }
    }

    private sealed class FakePlayerMotor : IPlayerMotor
    {
        public float DirectionX { get; private set; }
        public float DirectionY { get; private set; }
        public float TargetRotation { get; private set; }
        public float CurrentRotation => TargetRotation;
        public float MoveSpeed { get; private set; }
        public int MoveCount { get; private set; }
        public int StopCount { get; private set; }

        public void Move(float directionX, float directionY, float targetRotation, float moveSpeed)
        {
            DirectionX = directionX;
            DirectionY = directionY;
            TargetRotation = targetRotation;
            MoveSpeed = moveSpeed;
            MoveCount++;
        }

        public void SetCurrentRotationForTest(float rotation)
        {
            TargetRotation = rotation;
        }

        public void Stop()
        {
            DirectionX = 0.0f;
            DirectionY = 0.0f;
            StopCount++;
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

        MatchAvatarManager avatarManager = main.GetNode<MatchAvatarManager>("MatchAvatarManager");
        if (avatarManager.AvatarCount != 0)
        {
            throw new InvalidOperationException(
                $"Expected an empty Avatar registry after teardown, found {avatarManager.AvatarCount}.");
        }

        MatchController matchController = main.GetNode<MatchController>("MatchController");
        if (matchController.Runtime is not null
            || matchController.TeamAScore != 0
            || matchController.TeamBScore != 0
            || matchController.PlayedRounds != 0
            || matchController.WinningTeamId is not null)
        {
            throw new InvalidOperationException(
                "Session reset did not clear the previously preserved final Match scoreboard.");
        }
    }
}
