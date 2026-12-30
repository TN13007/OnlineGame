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

        main.GetNode<Button>("RoomLobby/LobbyPanel/Layout/Actions/HostActions/RoomActions/LineupLockButton")
            .EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

        main.GetNode<Button>("RoomLobby/LobbyPanel/Layout/Actions/HostActions/MatchActions/StartMatchButton")
            .EmitSignal(BaseButton.SignalName.Pressed);

        await WaitUntil(
            () => IsTwoPlayerMatchReady(roomLobby, roundController, spawnedPlayers),
            "host Player spawning and Prepare phase");
        await WaitUntil(
            () => File.Exists(readyFile),
            "client confirmation of its Player and Prepare phase");
        MatchEconomyNetwork hostEconomyNetwork = main.GetNode<MatchEconomyNetwork>("MatchEconomyNetwork");
        if (!hostEconomyNetwork.TryGetLocalBalance(out long hostStartingBalance) || hostStartingBalance != 800)
        {
            throw new InvalidOperationException($"Host's private starting wallet expected $800, got ${hostStartingBalance}.");
        }
        await WaitUntil(
            () => File.Exists(Marker(readyFile, "client-initial-wallet-confirmed")),
            "client receiving its own $800 starting wallet");
        await WaitUntil(
            () => File.Exists(Marker(readyFile, "client-forged-wallet-requested")),
            "client attempting to forge a private wallet update");
        for (int frame = 0; frame < 20; frame++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        if (!hostEconomyNetwork.TryGetLocalBalance(out long balanceAfterForgery)
            || balanceAfterForgery != MatchEconomyRules.StartingBalance)
        {
            throw new InvalidOperationException(
                $"Host accepted a Client-forged wallet update; expected $800, got ${balanceAfterForgery}.");
        }
        GD.Print("E2E_ECONOMY_CLIENT_WALLET_FORGERY_REJECTED");
        await RunHostVisibilityAcceptance(main, spawnedPlayers, readyFile);

        PlayerController hostInventoryPlayer = GetPlayerForTeam(spawnedPlayers, teamId: 0);
        PlayerController remoteInventoryPlayer = GetPlayerForTeam(spawnedPlayers, teamId: 1);
        foreach (PlayerController player in new[] { hostInventoryPlayer, remoteInventoryPlayer })
        {
            AddSyntheticFirearmRuntime(player, "res://scenes/items/light_rifle.tscn", "starting_light_rifle");
            AddSyntheticFirearmRuntime(player, "res://scenes/items/sniper.tscn", "starting_sniper");
        }
        if (!hostInventoryPlayer.Inventory.TrySelectItem("starting_light_rifle"))
        {
            throw new InvalidOperationException("Host could not select its Light Rifle inventory item.");
        }
        WriteMarker(readyFile, "host-selected-light-rifle");
        await WaitUntil(
            () => File.Exists(Marker(readyFile, "client-selection-requested")),
            "client selecting Sniper through the authoritative Inventory RPC");
        await WaitUntil(
            () => remoteInventoryPlayer.Inventory.SelectedItemInstanceId == "starting_sniper",
            "Host observing the client's replicated Sniper selection");
        await WaitUntil(
            () => File.Exists(Marker(readyFile, "client-invalid-selection-requested")),
            "client submitting an invalid inventory item ID");
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        for (int frame = 0; frame < 10; frame++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        if (remoteInventoryPlayer.Inventory.SelectedItemInstanceId != "starting_sniper")
        {
            string slots = string.Join(", ", Enumerable.Range(0, remoteInventoryPlayer.Inventory.UsedSlots)
                .Select(index => remoteInventoryPlayer.Inventory.GetInstanceIdAt(index)));
            throw new InvalidOperationException(
                $"Host selection changed after a forged request: current='{remoteInventoryPlayer.Inventory.SelectedItemInstanceId}', slots=[{slots}].");
        }

        AddSyntheticMeleeRuntime(hostInventoryPlayer);
        AddSyntheticMeleeRuntime(remoteInventoryPlayer);
        WriteMarker(readyFile, "host-melee-runtime-ready");
        GD.Print("E2E_INVENTORY_SELECTION_PASS host_to_client=true client_to_host=true invalid_item_rejected=true.");

        MatchController matchController = main.GetNode<MatchController>("MatchController");
        MatchAvatarManager avatarManager = main.GetNode<MatchAvatarManager>("MatchAvatarManager");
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

        await WaitUntil(
            () => roundController.CurrentPhase == GameState.RoundPhase.Combat,
            "offline-reservation warm-up Combat");
        await RunHostMeleeAcceptance(main, spawnedPlayers, readyFile);

        roundController.ResultDurationSeconds = 0.5;
        roundController.PrepareDurationSeconds = 2.0;
        await WaitUntil(
            () => File.Exists(Marker(readyFile, "client-offline-disconnect")),
            "client disconnecting during warm-up Combat");
        await WaitUntil(
            () => !GetParticipantForTeam(roomLobby, teamId: 1).IsConnected,
            "host reserving the offline Player during Combat");

        PlayerController offlinePlayer = GetPlayerForTeam(spawnedPlayers, teamId: 1);
        PlayerController offlineKiller = GetPlayerForTeam(spawnedPlayers, teamId: 0);
        if (!avatarManager.TryGetMatchPlayerId(offlineKiller, out int offlineKillerMatchPlayerId))
        {
            throw new InvalidOperationException("Host killer did not resolve to its stable MatchPlayerId.");
        }
        ulong offlineAvatarInstanceId = offlinePlayer.GetInstanceId();
        int offlinePreviousPeerId = offlinePlayer.ControlBinding.OwnerPeerId;
        if (offlinePlayer.ControlBinding.IsOwnerConnected
            || !avatarManager.TryGetMatchPlayerId(offlinePlayer, out int offlineMatchPlayerId)
            || offlineMatchPlayerId != teamBMatchPlayerId
            || !matchController.TryGetMatchPlayerId(offlinePreviousPeerId, out int mappedOfflineMatchPlayerId)
            || mappedOfflineMatchPlayerId != teamBMatchPlayerId)
        {
            throw new InvalidOperationException(
                "Disconnect did not retain the existing, non-controllable reservation Avatar and MatchPlayerId.");
        }

        PlayerHealth offlineHealth = offlinePlayer.GetNode<PlayerHealth>("Health");
        offlinePlayer.TakeDamage(new DamageInfo(
            offlineHealth.CurrentHealth,
            offlineKiller,
            offlinePlayer.GlobalPosition,
            Vector2.Zero,
            offlineKillerMatchPlayerId,
            "pistol"));

        await WaitUntil(
            () => roundController.CurrentPhase == GameState.RoundPhase.Result
                && matchController.TeamAScore == 1
                && roundController.IsEliminated(teamBMatchPlayerId)
                && !offlinePlayer.IsAlive
                && !offlinePlayer.ControlBinding.IsOwnerConnected
                && !offlinePlayer.GetNode<Polygon2D>("Presentation/Body").Visible
                && offlinePlayer.GetNode<CollisionShape2D>("CollisionShape2D").Disabled
                && avatarManager.TryGetByMatchPlayerId(teamBMatchPlayerId, out PlayerController? settledOfflineAvatar)
                && settledOfflineAvatar == offlinePlayer,
            "Round resolving and offline Avatar becoming fully inactive");
        if (!GodotObject.IsInstanceValid(offlinePlayer)
            || offlinePlayer.GetInstanceId() != offlineAvatarInstanceId
            || offlinePlayer.IsAlive
            || offlinePlayer.ControlBinding.IsOwnerConnected
            || offlinePlayer.GetNode<Polygon2D>("Presentation/Body").Visible
            || !offlinePlayer.GetNode<CollisionShape2D>("CollisionShape2D").Disabled
            || !avatarManager.TryGetByMatchPlayerId(teamBMatchPlayerId, out PlayerController? retainedDeadAvatar)
            || retainedDeadAvatar != offlinePlayer)
        {
            throw new InvalidOperationException(
                "The dead offline Player Avatar was despawned instead of being retained through its reservation.");
        }

        await WaitUntil(
            () => roundController.CurrentPhase == GameState.RoundPhase.Prepare
                && offlinePlayer.IsAlive
                && !roundController.IsEliminated(teamBMatchPlayerId)
                && offlinePlayer.GetNode<Polygon2D>("Presentation/Body").Visible
                && !offlinePlayer.GetNode<CollisionShape2D>("CollisionShape2D").Disabled,
            "Prepare restoring the same offline Player Avatar and collision");
        if (!GodotObject.IsInstanceValid(offlinePlayer)
            || offlinePlayer.GetInstanceId() != offlineAvatarInstanceId
            || offlinePlayer.ControlBinding.OwnerPeerId != offlinePreviousPeerId
            || offlinePlayer.ControlBinding.IsOwnerConnected
            || !offlinePlayer.GetNode<Polygon2D>("Presentation/Body").Visible
            || offlinePlayer.GetNode<CollisionShape2D>("CollisionShape2D").Disabled
            || !avatarManager.TryGetByMatchPlayerId(teamBMatchPlayerId, out PlayerController? resetOfflineAvatar)
            || resetOfflineAvatar != offlinePlayer
            || spawnedPlayers.GetChildCount() != 2)
        {
            throw new InvalidOperationException(
                "Prepare did not reset the same offline Avatar, keep it non-controllable or preserve a single replica.");
        }

        WriteMarker(readyFile, "allow-offline-reconnect");
        await WaitUntil(
            () => File.Exists(Marker(readyFile, "client-offline-reconnected")),
            "client reconnecting after its offline Avatar was reset");
        await WaitUntil(
            () => File.Exists(Marker(readyFile, "client-offline-reconnected-wallet-confirmed")),
            "reconnected client receiving its preserved $2,700 wallet");
        if (!hostEconomyNetwork.TryGetLocalBalance(out long hostAfterFirstWin) || hostAfterFirstWin != 4100)
        {
            throw new InvalidOperationException($"Host wallet after first Team win and Pistol kill expected $4,100, got ${hostAfterFirstWin}.");
        }
        RoomParticipant offlineResumedParticipant = GetParticipantForTeam(roomLobby, teamId: 1);
        PlayerController offlineResumedAvatar = GetPlayerForTeam(spawnedPlayers, teamId: 1);
        if (!offlineResumedParticipant.IsConnected
            || offlineResumedAvatar.GetInstanceId() != offlineAvatarInstanceId
            || offlineResumedAvatar.ControlBinding.OwnerPeerId != offlineResumedParticipant.PeerId
            || !offlineResumedAvatar.ControlBinding.IsOwnerConnected
            || !offlineResumedAvatar.IsAlive
            || !avatarManager.TryGetByMatchPlayerId(teamBMatchPlayerId, out PlayerController? resumedMappedAvatar)
            || resumedMappedAvatar != offlineResumedAvatar
            || !matchController.TryGetMatchPlayerId(offlineResumedParticipant.PeerId, out int offlineResumedMatchPlayerId)
            || offlineResumedMatchPlayerId != teamBMatchPlayerId
            || !matchController.TryGetPeerId(teamBMatchPlayerId, out int offlineMappedPeerId)
            || offlineMappedPeerId != offlineResumedParticipant.PeerId
            || (offlineResumedParticipant.PeerId != offlinePreviousPeerId
                && matchController.TryGetMatchPlayerId(offlinePreviousPeerId, out _)))
        {
            throw new InvalidOperationException(
                "Reconnect after offline elimination did not restore the same Avatar and MatchPlayerId mapping.");
        }

        // P1 regression: connected death -> disconnect during Result -> Prepare while
        // offline -> reconnect during that same Prepare, preserving the same Avatar instance.
        roundController.PrepareDurationSeconds = 2.0;
        roundController.ResultDurationSeconds = 0.5;
        await WaitUntil(
            () => roundController.CurrentPhase == GameState.RoundPhase.Combat,
            "P1 connected-elimination warm-up Combat");
        await WaitUntil(
            () => File.Exists(Marker(readyFile, "client-p1-combat")),
            "client ready for connected-elimination warm-up");

        PlayerController connectedDeadAvatar = GetPlayerForTeam(spawnedPlayers, teamId: 1);
        PlayerController p1Killer = GetPlayerForTeam(spawnedPlayers, teamId: 0);
        if (!avatarManager.TryGetMatchPlayerId(p1Killer, out int p1KillerMatchPlayerId))
        {
            throw new InvalidOperationException("Host P1 killer did not resolve to its stable MatchPlayerId.");
        }
        ulong p1AvatarInstanceId = connectedDeadAvatar.GetInstanceId();
        int p1OldPeerId = connectedDeadAvatar.ControlBinding.OwnerPeerId;
        await FireHostPistolKill(main, p1Killer, connectedDeadAvatar, shotId: 2);

        await WaitUntil(
            () => roundController.CurrentPhase == GameState.RoundPhase.Result
                && matchController.TeamAScore == 2
                && roundController.IsEliminated(teamBMatchPlayerId)
                && !connectedDeadAvatar.IsAlive
                && connectedDeadAvatar.ControlBinding.IsOwnerConnected
                && !connectedDeadAvatar.GetNode<Polygon2D>("Presentation/Body").Visible
                && connectedDeadAvatar.GetNode<CollisionShape2D>("CollisionShape2D").Disabled
                && avatarManager.TryGetByMatchPlayerId(teamBMatchPlayerId, out PlayerController? settledConnectedAvatar)
                && settledConnectedAvatar == connectedDeadAvatar,
            "connected Player elimination and fully inactive Result Avatar");
        if (!GodotObject.IsInstanceValid(connectedDeadAvatar)
            || connectedDeadAvatar.GetInstanceId() != p1AvatarInstanceId
            || connectedDeadAvatar.IsAlive
            || !connectedDeadAvatar.ControlBinding.IsOwnerConnected
            || spawnedPlayers.GetChildCount() != 2
            || !avatarManager.TryGetByMatchPlayerId(teamBMatchPlayerId, out PlayerController? p1DeadMappedAvatar)
            || p1DeadMappedAvatar != connectedDeadAvatar)
        {
            throw new InvalidOperationException(
                "Connected elimination destroyed or detached the MatchPlayer-owned Avatar.");
        }

        await WaitUntil(
            () => File.Exists(Marker(readyFile, "client-p1-result")),
            "client observing connected-death Result");
        await WaitUntil(
            () => File.Exists(Marker(readyFile, "client-p1-disconnected")),
            "client disconnecting during Result");
        await WaitUntil(
            () => !GetParticipantForTeam(roomLobby, teamId: 1).IsConnected,
            "Room reserving eliminated Player during Result");

        await WaitUntil(
            () => roundController.CurrentPhase == GameState.RoundPhase.Prepare
                && connectedDeadAvatar.IsAlive
                && !roundController.IsEliminated(teamBMatchPlayerId)
                && connectedDeadAvatar.GetNode<Polygon2D>("Presentation/Body").Visible
                && !connectedDeadAvatar.GetNode<CollisionShape2D>("CollisionShape2D").Disabled,
            "Prepare resetting the reserved Avatar and collision while offline");
        if (!GodotObject.IsInstanceValid(connectedDeadAvatar)
            || connectedDeadAvatar.GetInstanceId() != p1AvatarInstanceId
            || connectedDeadAvatar.ControlBinding.OwnerPeerId != p1OldPeerId
            || connectedDeadAvatar.ControlBinding.IsOwnerConnected
            || spawnedPlayers.GetChildCount() != 2)
        {
            throw new InvalidOperationException(
                "Prepare did not reset the same Avatar after connected elimination while offline.");
        }

        WriteMarker(readyFile, "allow-p1-reconnect");
        await WaitUntil(
            () => File.Exists(Marker(readyFile, "client-p1-reconnected")),
            "client reconnecting during P1 Prepare");
        await WaitUntil(
            () => File.Exists(Marker(readyFile, "client-p1-wallet-confirmed")),
            "reconnected client receiving its preserved $5,100 wallet");
        if (!hostEconomyNetwork.TryGetLocalBalance(out long hostAfterSecondWin) || hostAfterSecondWin != 7400)
        {
            throw new InvalidOperationException($"Host wallet after second Team win and Pistol kill expected $7,400, got ${hostAfterSecondWin}.");
        }
        RoomParticipant p1Participant = GetParticipantForTeam(roomLobby, teamId: 1);
        if (!p1Participant.IsConnected
            || connectedDeadAvatar.GetInstanceId() != p1AvatarInstanceId
            || connectedDeadAvatar.ControlBinding.OwnerPeerId != p1Participant.PeerId
            || !connectedDeadAvatar.ControlBinding.IsOwnerConnected
            || !connectedDeadAvatar.IsAlive
            || !avatarManager.TryGetByMatchPlayerId(teamBMatchPlayerId, out PlayerController? p1ReboundAvatar)
            || p1ReboundAvatar != connectedDeadAvatar
            || !matchController.TryGetPeerId(teamBMatchPlayerId, out int p1MappedPeer)
            || p1MappedPeer != p1Participant.PeerId)
        {
            throw new InvalidOperationException(
                "Reconnect during Prepare failed to preserve the same Avatar and MatchPlayerId binding.");
        }

        await WaitUntil(
            () => roundController.CurrentPhase == GameState.RoundPhase.Combat
                && File.Exists(Marker(readyFile, "client-p1-complete")),
            "P1 regression completed before the normal first-to-7 sequence");

        roundController.PrepareDurationSeconds = 0.25;
        roundController.ResultDurationSeconds = 3.0;
        GD.Print(
            $"E2E_HOST_AVATAR_LIFECYCLE_PASS offline_and_connected_death_same_instance=true match_player={teamBMatchPlayerId}.");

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
            // MatchPlayerId, Round resolution, respawn and presentation replication paths
            // without pretending to test weapon input or combat feel.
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

            if (round < WinningScore)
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
                int expectedTeamASide = ((round + 2) / SideRotation.RoundsPerSide) % 2;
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

        if (matchController.TeamAScore != 2 || matchController.TeamBScore != WinningScore)
        {
            throw new InvalidOperationException(
                $"First-to-7 after the offline-reservation warm-up produced an unexpected final score: {matchController.TeamAScore}-{matchController.TeamBScore}.");
        }

        if (matchController.Economy is not null)
        {
            throw new InvalidOperationException("Match end did not release MatchEconomyRuntime.");
        }

        await WaitUntil(
            () => File.Exists(Marker(readyFile, "client-match-ended")),
            "client observing Match completion");
        GD.Print("E2E_HOST_MATCH_COMPLETE score=2-7.");

        main.GetNode<Button>("CanvasLayer/SessionPanel/Layout/DisconnectButton")
            .EmitSignal(BaseButton.SignalName.Pressed);
        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        GD.Print("E2E_HOST_DISCONNECTED");
    }

    private static void PressJoin(Node main)
    {
        Button joinButton = main.GetNode<Button>("CanvasLayer/SessionPanel/Layout/JoinButton");
        joinButton.EmitSignal(BaseButton.SignalName.Pressed);
        joinButton.EmitSignal(BaseButton.SignalName.Pressed);
    }

    private static void LeaveMatchThroughMenu(Node main)
    {
        Main mainController = main as Main
            ?? throw new InvalidOperationException("Main scene root is not a Main controller.");
        mainController._UnhandledInput(new InputEventKey
        {
            Keycode = Key.Escape,
            Pressed = true
        });

        PanelContainer escapeMenu = main.GetNode<PanelContainer>("CanvasLayer/EscapeMenu");
        if (!escapeMenu.Visible)
        {
            throw new InvalidOperationException("Escape did not open the in-match menu.");
        }

        main.GetNode<Button>("CanvasLayer/EscapeMenu/Layout/LeaveRoomButton")
            .EmitSignal(BaseButton.SignalName.Pressed);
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
        PressJoin(main);

        await WaitUntil(
            () => connection.IsConnectionEstablished,
            "client ENet connection");

        await WaitUntil(
            () => IsTwoPlayerMatchReady(roomLobby, roundController, spawnedPlayers),
            "room snapshot, replicated Players and Prepare phase");
        MatchEconomyNetwork clientEconomyNetwork = main.GetNode<MatchEconomyNetwork>("MatchEconomyNetwork");
        await WaitUntil(
            () => clientEconomyNetwork.TryGetLocalBalance(out long balance) && balance == 800,
            "client receiving its private $800 starting wallet");
        clientEconomyNetwork.RpcId(
            1,
            new StringName("ReceivePrivateBalance"),
            1,
            999999L);
        WriteMarker(readyFile, "client-forged-wallet-requested");
        AssertClientIsTeamB(main, roomLobby, spawnedPlayers);
        if (main.GetNode<MatchController>("MatchController").Economy is not null)
        {
            throw new InvalidOperationException("Client unexpectedly owns the Host's authoritative MatchEconomyRuntime.");
        }
        WriteMarker(readyFile, "client-initial-wallet-confirmed");
        File.WriteAllText(readyFile, "client-ready");
        await RunClientVisibilityAcceptance(main, spawnedPlayers, readyFile);
        await WaitUntil(
            () => File.Exists(Marker(readyFile, "host-selected-light-rifle")),
            "Host selecting its Light Rifle");
        PlayerInventoryNetwork inventoryNetwork = main.GetNode<PlayerInventoryNetwork>("PlayerInventoryNetwork");
        PlayerController localInventoryPlayer = GetPlayerForTeam(spawnedPlayers, teamId: 1);
        PlayerController remoteHostInventoryPlayer = GetPlayerForTeam(spawnedPlayers, teamId: 0);
        foreach (PlayerController player in new[] { localInventoryPlayer, remoteHostInventoryPlayer })
        {
            AddSyntheticFirearmRuntime(player, "res://scenes/items/light_rifle.tscn", "starting_light_rifle");
            AddSyntheticFirearmRuntime(player, "res://scenes/items/sniper.tscn", "starting_sniper");
        }
        await WaitUntil(
            () => remoteHostInventoryPlayer.Inventory.SelectedItemInstanceId == "starting_light_rifle",
            "client receiving the Host's selected Light Rifle");
        inventoryNetwork.SubmitSelection(localInventoryPlayer, "starting_sniper");
        await WaitUntil(
            () => localInventoryPlayer.Inventory.SelectedItemInstanceId == "starting_sniper",
            "client receiving its own Host-approved Sniper selection");
        WriteMarker(readyFile, "client-selection-requested");
        inventoryNetwork.SubmitSelection(localInventoryPlayer, "not-owned");
        for (int frame = 0; frame < 10; frame++)
        {
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
        }
        if (localInventoryPlayer.Inventory.SelectedItemInstanceId != "starting_sniper")
        {
            throw new InvalidOperationException("Client changed its selection to an item it does not own.");
        }

        AddSyntheticMeleeRuntime(localInventoryPlayer);
        WriteMarker(readyFile, "client-invalid-selection-requested");
        GD.Print("E2E_CLIENT_INVENTORY_SELECTION_PASS host_replication=true client_selection=true invalid_item_rejected=true.");

        GD.Print("E2E_CLIENT_MATCH_READY team=1.");

        await WaitUntil(
            () => roundController.CurrentPhase == GameState.RoundPhase.Combat,
            "client observing offline-reservation warm-up Combat");
        AssertBarrierState(main, combatOpen: true, "client offline-reservation warm-up Combat");
        await RunClientMeleeAcceptance(main, spawnedPlayers, readyFile);
        LeaveMatchThroughMenu(main);
        await WaitUntil(
            () => connection.State == NetworkConnection.ConnectionState.Disconnected,
            "client disconnecting during warm-up Combat");
        WriteMarker(readyFile, "client-offline-disconnect");

        await WaitUntil(
            () => File.Exists(Marker(readyFile, "allow-offline-reconnect")),
            "host resetting the eliminated offline Player in Prepare");
        PressJoin(main);
        await WaitUntil(
            () => IsResumedClientReady(main, roomLobby, spawnedPlayers),
            "client reconnecting after its offline Avatar was reset");
        await WaitUntil(
            () => clientEconomyNetwork.TryGetLocalBalance(out long balance) && balance == 2700,
            "reconnected client receiving the first-loss payout and preserved wallet");
        WriteMarker(readyFile, "client-offline-reconnected-wallet-confirmed");
        await WaitUntil(
            () => roundController.CurrentPhase == GameState.RoundPhase.Prepare,
            "client observing Prepare after offline elimination reset");
        AssertBarrierState(main, combatOpen: false, "client Prepare after offline elimination reset");
        await WaitUntil(
            () => IsPlayerAtSpawnSide(main, spawnedPlayers, 1, expectedSide: 1),
            "client Team B position after offline elimination reset");
        AssertClientTeamBSpawnSide(
            main,
            spawnedPlayers,
            expectedSide: 1,
            context: "client after offline elimination reset");
        WriteMarker(readyFile, "client-offline-reconnected");
        GD.Print($"E2E_CLIENT_OFFLINE_PLAYER_RESUMED peer={main.Multiplayer.GetUniqueId()}.");

        // P1 regression: die while connected, disconnect in Result, reconnect during Prepare.
        await WaitUntil(
            () => roundController.CurrentPhase == GameState.RoundPhase.Combat,
            "client P1 connected-death warm-up Combat");
        WriteMarker(readyFile, "client-p1-combat");
        await WaitUntil(
            () => roundController.CurrentPhase == GameState.RoundPhase.Result,
            "client observing connected-death Result");
        AssertBarrierState(main, combatOpen: false, "client P1 connected-death Result");
        PlayerController connectedDeadReplica = GetPlayerForTeam(spawnedPlayers, teamId: 1);
        await WaitUntil(
            () => !connectedDeadReplica.IsAlive
                && connectedDeadReplica.ControlBinding.IsOwnerConnected
                && !connectedDeadReplica.GetNode<Polygon2D>("Presentation/Body").Visible
                && connectedDeadReplica.GetNode<CollisionShape2D>("CollisionShape2D").Disabled,
            "client replica receiving health depletion and deferred collision/presentation state");
        if (connectedDeadReplica.IsAlive
            || !connectedDeadReplica.ControlBinding.IsOwnerConnected
            || connectedDeadReplica.GetNode<Polygon2D>("Presentation/Body").Visible
            || !connectedDeadReplica.GetNode<CollisionShape2D>("CollisionShape2D").Disabled)
        {
            throw new InvalidOperationException(
                "The connected-death replica was not hidden, uncontrollable and non-collidable after replication settled.");
        }

        WriteMarker(readyFile, "client-p1-result");
        LeaveMatchThroughMenu(main);
        await WaitUntil(
            () => connection.State == NetworkConnection.ConnectionState.Disconnected,
            "client disconnecting during connected-death Result");
        WriteMarker(readyFile, "client-p1-disconnected");

        await WaitUntil(
            () => File.Exists(Marker(readyFile, "allow-p1-reconnect")),
            "host resetting the P1 Avatar during Prepare");
        PressJoin(main);
        await WaitUntil(
            () => IsResumedClientReady(main, roomLobby, spawnedPlayers),
            "client reconnecting in P1 Prepare");
        await WaitUntil(
            () => clientEconomyNetwork.TryGetLocalBalance(out long balance) && balance == 5100,
            "reconnected client receiving the second-loss payout and preserved wallet");
        WriteMarker(readyFile, "client-p1-wallet-confirmed");
        await WaitUntil(
            () => roundController.CurrentPhase == GameState.RoundPhase.Prepare,
            "client observing P1 Prepare after reconnect");
        AssertBarrierState(main, combatOpen: false, "client P1 Prepare after reconnect");
        await WaitUntil(
            () => IsPlayerAtSpawnSide(main, spawnedPlayers, 1, expectedSide: 1),
            "client Team B spawn after P1 Prepare");
        WriteMarker(readyFile, "client-p1-reconnected");
        await WaitUntil(
            () => roundController.CurrentPhase == GameState.RoundPhase.Combat,
            "client P1 regression entering Combat");
        WriteMarker(readyFile, "client-p1-complete");

        for (int round = 1; round <= WinningScore; round++)
        {
            await WaitUntil(
                () => roundController.CurrentPhase == GameState.RoundPhase.Combat,
                $"client observing round {round} Combat phase");
            AssertBarrierState(main, combatOpen: true, $"client round {round} Combat");
            WriteMarker(readyFile, $"client-combat-{round}");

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

                int expectedTeamASide = ((round + 2) / SideRotation.RoundsPerSide) % 2;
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

    private async Task RunHostVisibilityAcceptance(Node main, Node spawnedPlayers, string readyFile)
    {
        AssertVisionCircleIntersection();

        PlayerController hostObserver = GetPlayerForTeam(spawnedPlayers, teamId: 0);
        PlayerController hostEnemy = GetPlayerForTeam(spawnedPlayers, teamId: 1);
        Vector2 originalHostObserverPosition = hostObserver.GlobalPosition;
        Vector2 originalHostEnemyPosition = hostEnemy.GlobalPosition;
        float originalHostAimRotation = hostObserver.Aim.Rotation;

        hostObserver.GlobalPosition = new Vector2(100.0f, 0.0f);
        hostObserver.Aim.Rotation = 0.0f;
        if (hostEnemy.VisibilityBoundsRadius <= 0.0f)
        {
            throw new InvalidOperationException("Player visibility bounds were not derived from its collision shape.");
        }

        hostEnemy.GlobalPosition = new Vector2(100.0f, 50.0f);
        await WaitUntil(
            () => !hostEnemy.Visible,
            "Host hiding an enemy behind its upward-facing Player");

        hostEnemy.GlobalPosition = new Vector2(100.0f, -100.0f);
        await WaitUntil(
            () => hostEnemy.Visible,
            "Host showing an enemy in front of its upward-facing Player");

        if (!hostObserver.Visible)
        {
            throw new InvalidOperationException("Host visibility filtering hid the Host's own Player.");
        }

        hostObserver.GlobalPosition = originalHostObserverPosition;
        hostObserver.Aim.Rotation = originalHostAimRotation;
        hostEnemy.GlobalPosition = originalHostEnemyPosition;

        PlayerController observer = GetPlayerForTeam(spawnedPlayers, teamId: 1);
        PlayerController target = GetPlayerForTeam(spawnedPlayers, teamId: 0);
        Vector2 observerPosition = observer.GlobalPosition;
        Vector2 targetPosition = target.GlobalPosition;
        float observerAimRotation = observer.Aim.Rotation;

        observer.GlobalPosition = new Vector2(100.0f, 0.0f);
        observer.Aim.Rotation = 0.0f;
        target.GlobalPosition = new Vector2(100.0f, 200.0f);
        WriteMarker(readyFile, "visibility-test-start");

        await WaitUntil(
            () => File.Exists(Marker(readyFile, "visibility-hidden")),
            "client confirming an enemy behind its facing direction is not spawned");

        observer.Aim.Rotation = Mathf.Pi;
        target.GlobalPosition = new Vector2(300.0f, 200.0f);
        WriteMarker(readyFile, "allow-visibility-occlusion");
        await WaitUntil(
            () => File.Exists(Marker(readyFile, "visibility-occluded")),
            "client confirming a wall-occluded enemy remains unspawned");

        target.GlobalPosition = new Vector2(200.0f, 200.0f);
        WriteMarker(readyFile, "allow-visibility-visible");
        await WaitUntil(
            () => File.Exists(Marker(readyFile, "visibility-restored")),
            "client receiving the current enemy state after visibility is restored");

        observer.GlobalPosition = observerPosition;
        observer.Aim.Rotation = observerAimRotation;
        target.GlobalPosition = targetPosition;
        GD.Print("E2E_HOST_VISIBILITY_PASS fov_hidden=true wall_occlusion=true current_state_on_reveal=true.");
    }

    private static void AssertVisionCircleIntersection()
    {
        Vector2[] polygon =
        {
            new(0.0f, -100.0f),
            new(100.0f, -100.0f),
            new(100.0f, 100.0f),
            new(0.0f, 100.0f)
        };
        VisionFrame frame = new(Vector2.Zero, Vector2.Right, polygon);

        if (!frame.IntersectsWorldCircle(new Vector2(-10.0f, 0.0f), 16.0f))
        {
            throw new InvalidOperationException("A Player hitbox overlapping the Vision boundary should be visible.");
        }

        if (!frame.IntersectsWorldCircle(new Vector2(-16.0f, 0.0f), 16.0f))
        {
            throw new InvalidOperationException("A Player hitbox tangent to the Vision boundary should be visible.");
        }

        if (frame.IntersectsWorldCircle(new Vector2(-20.0f, 0.0f), 16.0f))
        {
            throw new InvalidOperationException("A Player hitbox fully outside Vision should remain hidden.");
        }

        if (!frame.IntersectsWorldCircle(new Vector2(50.0f, 0.0f), 0.0f))
        {
            throw new InvalidOperationException("A point inside Vision should remain visible with a zero-radius query.");
        }
    }

    private async Task RunClientVisibilityAcceptance(Node main, Node spawnedPlayers, string readyFile)
    {
        await WaitUntil(
            () => File.Exists(Marker(readyFile, "visibility-test-start")),
            "Host starting authoritative visibility acceptance");
        await WaitForVisibilityCadence();

        await WaitUntil(
            () => spawnedPlayers.GetChildCount() == 1
                && TryGetPlayerForTeam(spawnedPlayers, teamId: 0) is null,
            "enemy Avatar hidden outside the observer forward field of view");
        PlayerController localPlayer = GetPlayerForTeam(spawnedPlayers, teamId: 1);
        if (localPlayer.ControlBinding.OwnerPeerId != main.Multiplayer.GetUniqueId())
        {
            throw new InvalidOperationException("Visibility filtering removed the local owner's own Player.");
        }

        WriteMarker(readyFile, "visibility-hidden");
        await WaitUntil(
            () => File.Exists(Marker(readyFile, "allow-visibility-occlusion")),
            "Host placing the enemy behind a map wall");
        await WaitForVisibilityCadence();
        await WaitUntil(
            () => spawnedPlayers.GetChildCount() == 1
                && TryGetPlayerForTeam(spawnedPlayers, teamId: 0) is null,
            "enemy Avatar remaining hidden behind a map occluder");
        WriteMarker(readyFile, "visibility-occluded");

        await WaitUntil(
            () => File.Exists(Marker(readyFile, "allow-visibility-visible")),
            "Host moving the enemy into an unobstructed visible position");
        await WaitUntil(
            () => TryGetPlayerForTeam(spawnedPlayers, teamId: 0) is not null,
            "enemy Avatar being spawned when Host visibility is restored");
        PlayerController revealedEnemy = GetPlayerForTeam(spawnedPlayers, teamId: 0);
        if (revealedEnemy.GlobalPosition.DistanceTo(new Vector2(200.0f, 200.0f)) > 2.0f)
        {
            throw new InvalidOperationException(
                $"Revealed enemy had stale position {revealedEnemy.GlobalPosition}; expected current Host position (200, 200).");
        }

        WriteMarker(readyFile, "visibility-restored");
    }

    private async Task WaitForVisibilityCadence()
    {
        ulong deadline = Time.GetTicksMsec() + 350;
        await WaitUntil(
            () => Time.GetTicksMsec() >= deadline,
            "Host visibility coordinator cadence");
    }

    private static void AddSyntheticFirearmRuntime(
        PlayerController player,
        string scenePath,
        string instanceId)
    {
        if (player.Inventory.TryGetRuntime(instanceId, out _))
        {
            return;
        }

        PackedScene scene = GD.Load<PackedScene>(scenePath)
            ?? throw new InvalidOperationException($"Could not load test firearm scene '{scenePath}'.");
        HitscanWeapon runtime = scene.Instantiate<HitscanWeapon>();
        runtime.InstanceId = instanceId;
        player.GetNode<Node2D>("Inventory/ItemRuntimes").AddChild(runtime);
        runtime.Initialize(player);

        if (runtime.Definition is not FirearmDefinition definition
            || !player.Inventory.TryAddInstance(definition, instanceId, runtime))
        {
            runtime.QueueFree();
            throw new InvalidOperationException($"Could not add synthetic firearm instance '{instanceId}' to the test Inventory.");
        }
    }

    private static void AddSyntheticMeleeRuntime(PlayerController player)
    {
        const string instanceId = "test_melee_instance";
        if (player.Inventory.TryGetRuntime(instanceId, out _))
        {
            return;
        }

        MeleeWeaponDefinition definition = new()
        {
            ItemId = "test_melee",
            DisplayName = "Test Melee",
            MaxStack = 1,
            Damage = 1,
            Reach = 140.0f,
            HitRadius = 8.0f,
            Cooldown = 0.25f
        };
        PackedScene scene = GD.Load<PackedScene>("res://scenes/items/melee_weapon.tscn")
            ?? throw new InvalidOperationException("Could not load the shared melee runtime scene.");
        MeleeWeaponRuntime runtime = scene.Instantiate<MeleeWeaponRuntime>();
        runtime.Definition = definition;
        runtime.InstanceId = instanceId;
        player.GetNode<Node2D>("Inventory/ItemRuntimes").AddChild(runtime);
        runtime.Initialize(player);

        if (!player.Inventory.TryAddInstance(definition, instanceId, runtime))
        {
            runtime.QueueFree();
            throw new InvalidOperationException("Could not add the synthetic melee runtime to the test Player Inventory.");
        }
    }

    private async Task RunHostMeleeAcceptance(Node main, Node spawnedPlayers, string readyFile)
    {
        PlayerController attacker = GetPlayerForTeam(spawnedPlayers, teamId: 1);
        PlayerController target = GetPlayerForTeam(spawnedPlayers, teamId: 0);
        MatchAvatarManager avatarManager = main.GetNode<MatchAvatarManager>("MatchAvatarManager");
        if (!avatarManager.TryGetMatchPlayerId(attacker, out int attackerMatchPlayerId)
            || attackerMatchPlayerId <= 0
            || !target.Inventory.TryGetRuntime("test_melee_instance", out _))
        {
            throw new InvalidOperationException("Host could not resolve the remote melee attacker or local target runtime.");
        }

        PlayerHealth targetHealth = target.GetNode<PlayerHealth>("Health");
        target.RestoreHealth();
        int startingHealth = targetHealth.CurrentHealth;
        DamageInfo? appliedDamage = null;
        targetHealth.DamageReceived += damageInfo => appliedDamage = damageInfo;

        attacker.ClearMovementCommand();
        target.ClearMovementCommand();
        attacker.GlobalPosition = new Vector2(-100.0f, 220.0f);
        target.GlobalPosition = new Vector2(-30.0f, 220.0f);
        await ToSignal(main.GetTree(), SceneTree.SignalName.PhysicsFrame);
        await ToSignal(main.GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        WriteMarker(readyFile, "host-melee-ready");

        await WaitUntil(
            () => File.Exists(Marker(readyFile, "client-melee-hit-requested")),
            "Client submitting the in-range melee request");
        await WaitUntil(
            () => targetHealth.CurrentHealth == startingHealth - 1,
            "Host applying the selected melee definition damage");
        if (appliedDamage is not DamageInfo firstDamage
            || firstDamage.SourceMatchPlayerId != attackerMatchPlayerId
            || firstDamage.SourceItemId != "test_melee"
            || firstDamage.HitDirection.DistanceTo(Vector2.Right) > 0.001f)
        {
            throw new InvalidOperationException(
                "Host melee damage did not preserve authenticated MatchPlayerId, item identity and actual hit direction.");
        }

        GD.Print("E2E_CLIENT_MELEE_HIT_PASS host_authority=true damage_source=true.");

        attacker.GlobalPosition = new Vector2(-350.0f, 200.0f);
        target.GlobalPosition = new Vector2(-250.0f, 200.0f);
        await ToSignal(main.GetTree(), SceneTree.SignalName.PhysicsFrame);
        await ToSignal(main.GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        WriteMarker(readyFile, "host-melee-wall-ready");
        await WaitUntil(
            () => File.Exists(Marker(readyFile, "client-melee-wall-requested")),
            "Client submitting a melee attack blocked by the map wall");
        await ToSignal(main.GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        if (targetHealth.CurrentHealth != startingHealth - 1)
        {
            throw new InvalidOperationException("Melee attack damaged a target through a blocking wall.");
        }

        attacker.GlobalPosition = new Vector2(-100.0f, 220.0f);
        target.GlobalPosition = new Vector2(150.0f, 220.0f);
        await ToSignal(main.GetTree(), SceneTree.SignalName.PhysicsFrame);
        await ToSignal(main.GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        WriteMarker(readyFile, "host-melee-range-ready");
        await WaitUntil(
            () => File.Exists(Marker(readyFile, "client-melee-range-requested")),
            "Client submitting a melee attack beyond reach");
        await ToSignal(main.GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);
        if (targetHealth.CurrentHealth != startingHealth - 1)
        {
            throw new InvalidOperationException("Melee attack damaged a target beyond configured reach.");
        }

        WriteMarker(readyFile, "host-melee-complete");
        GD.Print("E2E_MELEE_AUTHORITY_PASS range=true wall_occlusion=true.");
    }

    private async Task RunClientMeleeAcceptance(Node main, Node spawnedPlayers, string readyFile)
    {
        PlayerController localPlayer = GetPlayerForTeam(spawnedPlayers, teamId: 1);
        await WaitUntil(
            () => File.Exists(Marker(readyFile, "host-melee-runtime-ready")),
            "Host registering its authoritative melee runtime");
        PlayerInventoryNetwork inventoryNetwork = main.GetNode<PlayerInventoryNetwork>("PlayerInventoryNetwork");
        inventoryNetwork.SubmitSelection(localPlayer, "test_melee_instance");
        await WaitUntil(
            () => localPlayer.Inventory.SelectedItemInstanceId == "test_melee_instance",
            "Client receiving Host-approved melee selection");
        await WaitUntil(
            () => File.Exists(Marker(readyFile, "host-melee-ready")),
            "Host placing the melee target in range");

        SubmitClientMeleeProbe(main, localPlayer, 1, Mathf.Pi / 2.0f);
        WriteMarker(readyFile, "client-melee-hit-requested");

        await WaitUntil(
            () => File.Exists(Marker(readyFile, "host-melee-wall-ready")),
            "Host placing a wall between melee attacker and target");
        await ToSignal(main.GetTree().CreateTimer(0.35), SceneTreeTimer.SignalName.Timeout);
        SubmitClientMeleeProbe(main, localPlayer, 2, Mathf.Pi / 2.0f);
        WriteMarker(readyFile, "client-melee-wall-requested");

        await WaitUntil(
            () => File.Exists(Marker(readyFile, "host-melee-range-ready")),
            "Host moving the target outside melee reach");
        await ToSignal(main.GetTree().CreateTimer(0.35), SceneTreeTimer.SignalName.Timeout);
        SubmitClientMeleeProbe(main, localPlayer, 3, Mathf.Pi / 2.0f);
        WriteMarker(readyFile, "client-melee-range-requested");

        await WaitUntil(
            () => File.Exists(Marker(readyFile, "host-melee-complete")),
            "Host verifying melee hit, wall and range cases");
    }

    private static void SubmitClientMeleeProbe(
        Node main,
        PlayerController player,
        long attackId,
        float aimRotation)
    {
        Vector2 origin = player.GetMeleeAttackOrigin();
        Vector2 direction = player.GetMeleeAttackDirection(aimRotation);
        if (!player.PredictMeleeAttack(attackId, origin, direction))
        {
            throw new InvalidOperationException("Client could not predict its selected synthetic melee attack.");
        }

        CombatNetwork combatNetwork = main.GetNode<CombatNetwork>("CombatNetwork");
        if (combatNetwork.SubmitMeleeAttack(player, attackId, aimRotation) is not null)
        {
            throw new InvalidOperationException("Client unexpectedly received a synchronous Host melee result.");
        }
    }

    private static async Task FireHostPistolKill(
        Node main,
        PlayerController shooter,
        PlayerController target,
        long shotId)
    {
        if (!shooter.Inventory.TrySelectItem("starting_pistol")
            || shooter.Inventory.SelectedItemInstanceId != "starting_pistol")
        {
            throw new InvalidOperationException("Host could not select the Pistol for the authoritative kill probe.");
        }

        shooter.ClearMovementCommand();
        target.ClearMovementCommand();
        // This lane is clear of the arena's mid-cover and site walls.
        shooter.GlobalPosition = new Vector2(-100.0f, 220.0f);
        target.GlobalPosition = new Vector2(150.0f, 220.0f);
        target.RestoreHealth();

        PlayerHealth targetHealth = target.GetNode<PlayerHealth>("Health");
        target.TakeDamage(new DamageInfo(
            targetHealth.CurrentHealth - 1,
            null,
            target.GlobalPosition,
            Vector2.Zero));
        if (targetHealth.CurrentHealth != 1)
        {
            throw new InvalidOperationException("Could not prepare the target at exactly 1 HP for the current 1-damage Pistol definition.");
        }

        // CharacterBody2D teleports must reach the physics server before the immediate RayCast2D query.
        await main.ToSignal(main.GetTree(), SceneTree.SignalName.PhysicsFrame);
        await main.ToSignal(main.GetTree().CreateTimer(0.1), SceneTreeTimer.SignalName.Timeout);

        Vector2 direction = (target.GetShotOrigin() - shooter.GetShotOrigin()).Normalized();
        float aimRotation = Vector2.Up.AngleTo(direction);
        CombatNetwork combatNetwork = main.GetNode<CombatNetwork>("CombatNetwork");
        if (!combatNetwork.IsSessionActive
            || !shooter.Multiplayer.HasMultiplayerPeer()
            || !shooter.ControlBinding.IsLocalOwner
            || !shooter.ControlBinding.IsOwnerConnected
            || !shooter.IsAlive
            || shooter.ControlBinding.OwnerPeerId != shooter.Multiplayer.GetUniqueId())
        {
            throw new InvalidOperationException(
                $"Host shot preconditions failed: active={combatNetwork.IsSessionActive}, " +
                $"peer={shooter.Multiplayer.GetUniqueId()}, owner={shooter.ControlBinding.OwnerPeerId}, " +
                $"localOwner={shooter.ControlBinding.IsLocalOwner}, connected={shooter.ControlBinding.IsOwnerConnected}, " +
                $"alive={shooter.IsAlive}.");
        }

        if (!main.GetNode<MatchAvatarManager>("MatchAvatarManager")
            .TryGetMatchPlayerId(shooter, out int shooterMatchPlayerId)
            || shooterMatchPlayerId <= 0)
        {
            throw new InvalidOperationException("Host shot shooter has no authoritative MatchPlayerId.");
        }

        DamageInfo? receivedDamage = null;
        targetHealth.DamageReceived += damageInfo => receivedDamage = damageInfo;

        GD.Print(
            $"E2E_HOST_SHOT_SETUP shooter={shooter.GetShotOrigin()} target={target.GetShotOrigin()} " +
            $"direction={direction} angle={aimRotation} selected={shooter.Inventory.SelectedItemInstanceId}.");
        ShotResult? shotResult = combatNetwork.SubmitShot(shooter, shotId, aimRotation);
        if (shotResult is not ShotResult result
            || !result.WasFired
            || !result.Hit
            || !result.DamagedTarget
            || target.IsAlive
            || receivedDamage is not DamageInfo damageInfo
            || damageInfo.HitDirection.DistanceTo(result.Direction) > 0.0001f)
        {
            throw new InvalidOperationException(
                $"Host-authoritative Pistol shot {shotId} did not apply damage with its actual post-spread direction; " +
                $"result={shotResult}, damageDirection={receivedDamage?.HitDirection}, " +
                $"HP={targetHealth.CurrentHealth}, shooter={shooter.GetShotOrigin()}, " +
                $"target={target.GetShotOrigin()}, matchPlayer={shooterMatchPlayerId}.");
        }

        GD.Print($"E2E_REAL_HOST_PISTOL_KILL_PASS shot={shotId} sourceItem=pistol instance=starting_pistol");
    }

    private static bool IsTwoPlayerMatchReady(
        RoomLobby roomLobby,
        RoundController roundController,
        Node spawnedPlayers)
    {
        int localPeerId = roomLobby.Multiplayer.GetUniqueId();
        bool localAvatarReady = spawnedPlayers.GetChildren().OfType<PlayerController>().Any(player =>
            player.ControlBinding.OwnerPeerId == localPeerId && player.IsAlive);
        bool avatarsReady = roomLobby.Multiplayer.IsServer()
            ? spawnedPlayers.GetChildCount() == 2
            : localAvatarReady;

        return roomLobby.IsMatchActive
            && roomLobby.GetPlayerPeerIds().Count == 2
            && avatarsReady
            && roundController.CurrentPhase == GameState.RoundPhase.Prepare;
    }

    private static bool IsResumedClientReady(
        Node main,
        RoomLobby roomLobby,
        Node spawnedPlayers)
    {
        if (!roomLobby.IsMatchActive
            || roomLobby.GetPlayerPeerIds().Count != 2)
        {
            return false;
        }

        int localPeerId = main.Multiplayer.GetUniqueId();
        if (!spawnedPlayers.GetChildren().OfType<PlayerController>().Any(player =>
            player.ControlBinding.OwnerPeerId == localPeerId))
        {
            return false;
        }
        return roomLobby.GetPlayerSnapshot().Any(participant =>
                participant.Role == RoomRoles.Player
                && participant.Team == 1
                && participant.IsConnected
                && participant.PeerId == localPeerId)
            && spawnedPlayers.GetChildren().OfType<PlayerController>().Any(player =>
                player.TeamId == 1
                && player.ControlBinding.OwnerPeerId == localPeerId
                && player.ControlBinding.IsOwnerConnected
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
            || localPlayer.ControlBinding.OwnerPeerId != localPeerId
            || !localPlayer.ControlBinding.IsOwnerConnected)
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
