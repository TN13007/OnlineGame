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
            AssertCharacterDamageServices();
            AssertCharacterRuntime();
            AssertInventorySupportsNonFirearmRuntimes();
            AssertCharacterWeaponActionsPrunesRemovedRuntime();
            AssertCharacterMeleeActionsPrunesRemovedRuntime();
            AssertWeaponCatalogAndDefinitionValidation();
            AssertRoomSubsystems();
            AssertEliminatedSpectatingEligibility();
            AssertEliminatedSpectatorCamera();
            AssertPlayerReservations();
            AssertMatchRoundSystems();
            AssertMatchRulesetAndRuntime();
            MatchEconomyAssertions.Run();
            await BombGameplayAssertions.RunAsync(this);
            AssertRoundParticipantState();
            AssertMatchRosterIdentity();
            AssertCharacterInventoryEpochReset();
            AssertBombMatchStateIsIdempotent();

            PackedScene mainScene = GD.Load<PackedScene>("res://scenes/main.tscn")
                ?? throw new InvalidOperationException("Could not load the main scene.");

            Node main = mainScene.Instantiate();
            AddChild(main);
            Main mainController = main as Main
                ?? throw new InvalidOperationException("Main scene root is not a Main controller.");
            AssertMainCompositionBoundary(mainController);

            NetworkConnection networkConnection = main.GetNode<NetworkConnection>("NetworkConnection");
            PanelContainer sessionPanel = main.GetNode<PanelContainer>("CanvasLayer/SessionPanel");
            PanelContainer matchHud = main.GetNode<PanelContainer>("CanvasLayer/MatchHud");
            Label matchHealth = main.GetNode<Label>("CanvasLayer/MatchHud/Layout/HealthLabel");
            ColorRect escapeBackdrop = main.GetNode<ColorRect>("CanvasLayer/EscapeBackdrop");
            PanelContainer escapeMenu = main.GetNode<PanelContainer>("CanvasLayer/EscapeMenu");
            main.GetNode<CharacterMovementNetwork>("CharacterMovementNetwork");
            main.GetNode<BombNetwork>("BombNetwork");
            BombModeController bombModeController = main.GetNode<BombModeController>("BombModeController");
            if (!InputMap.HasAction("interact")
                || !InputMap.HasAction("inventory_item_1")
                || !InputMap.HasAction("inventory_item_2")
                || !InputMap.HasAction("inventory_item_3")
                || !InputMap.HasAction("inventory_item_4")
                || !InputMap.HasAction("drop_item"))
            {
                throw new InvalidOperationException("An Interact, inventory selection or drop action is missing from the project InputMap.");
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
            AssertSessionLifecycleMethods(mainController, status);
            AssertSessionExitRequested(mainController, expectedPreserveResumeToken: false);

            Node spawnedCharacters = main.GetNode<Node>("TestArena/SpawnedCharacters");
            GameState gameState = main.GetNode<GameState>("GameState");
            RoundController roundController = main.GetNode<RoundController>("RoundController");
            RoomLobby roomLobby = main.GetNode<RoomLobby>("RoomLobby");
            roundController.PrepareDurationSeconds = 0.1;
            roundController.ResultDurationSeconds = 0.1;

            addressInput.Text = "127.0.0.1";
            joinButton.EmitSignal(BaseButton.SignalName.Pressed);
            if (!addressInput.Visible || joinButton.Text != "Connect")
            {
                throw new InvalidOperationException("Join did not reveal the connection form.");
            }

            joinButton.EmitSignal(BaseButton.SignalName.Pressed);
            if (networkConnection.State != NetworkConnection.ConnectionState.Connecting)
            {
                throw new InvalidOperationException("NetworkConnection did not enter Connecting after Connect.");
            }

            if (!status.Text.StartsWith("Connecting"))
            {
                throw new InvalidOperationException(
                    $"Client session did not start: {status.Text}");
            }

            disconnectButton.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            AssertSessionDestroyed(main, spawnedCharacters, status, roundController);

            // Let a failed connection callback close an already-inactive ENet peer.
            joinButton.EmitSignal(BaseButton.SignalName.Pressed);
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
            AssertSessionDestroyed(main, spawnedCharacters, status, roundController);

            // Cancel immediately after Host, before the Lobby has started a match.
            hostButton.EmitSignal(BaseButton.SignalName.Pressed);
            if (spawnedCharacters.GetChildCount() != 0)
            {
                throw new InvalidOperationException("Host created a Player character before the match started.");
            }

            disconnectButton.EmitSignal(BaseButton.SignalName.Pressed);
            await ToSignal(GetTree(), SceneTree.SignalName.PhysicsFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            AssertSessionDestroyed(main, spawnedCharacters, status, roundController);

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

                if (attempt == 1)
                {
                    AssertCombatPeerStateCleanup(main);
                    MatchForfeitPhaseAssertions.Run(this);
                }

                Button lineupLockButton = main.GetNode<Button>(
                    "RoomLobby/LobbyPanel/Layout/Actions/HostActions/RoomActions/LineupLockButton");
                Button startMatchButton = main.GetNode<Button>(
                    "RoomLobby/LobbyPanel/Layout/Actions/HostActions/MatchActions/StartMatchButton");

                string roomSummary = roomLobby.GetSummary();
                if (!roomSummary.Contains("1/4 Players")
                    || !roomSummary.Contains("0/6 Spectators"))
                {
                    throw new InvalidOperationException(
                        $"Unexpected default room configuration: {roomSummary}");
                }

                if (attempt == 1)
                {
                    FieldInfo roomIntegrationField = typeof(Main).GetField(
                        "_roomMatchIntegration",
                        BindingFlags.Instance | BindingFlags.NonPublic)
                        ?? throw new InvalidOperationException("Could not locate Main's Room/Match integration controller.");
                    RoomMatchIntegrationController roomIntegration =
                        (RoomMatchIntegrationController)(roomIntegrationField.GetValue(main)
                            ?? throw new InvalidOperationException("Room/Match integration controller was not initialized."));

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
                    roomIntegration.HandleMatchStartRequested(partialSpawnLineup);
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

                    MatchController failedStartMatch = main.GetNode<MatchController>("MatchController");
                    if (spawnedCharacters.GetChildCount() != 0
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
                if (spawnedCharacters.GetChildCount() != 0)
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

                CharacterController localPlayer = GetOnlyPlayer(spawnedCharacters);
                HitscanWeapon pistol = localPlayer.GetNode<HitscanWeapon>("Inventory/ItemRuntimes/Pistol");
                MeleeWeaponRuntime dagger = localPlayer.GetNode<MeleeWeaponRuntime>("Inventory/ItemRuntimes/Dagger");
                FirearmDefinition pistolDefinition = pistol.Definition
                    ?? throw new InvalidOperationException("Pistol has no FirearmDefinition.");
                MeleeWeaponDefinition daggerDefinition = dagger.Definition
                    ?? throw new InvalidOperationException("Dagger has no MeleeWeaponDefinition.");

                if (pistolDefinition.ResourcePath != "res://resources/weapons/pistol.tres"
                    || daggerDefinition.ResourcePath != "res://resources/weapons/dagger.tres"
                    || pistol.InstanceId != "starting_pistol"
                    || dagger.InstanceId != "starting_dagger"
                    || pistolDefinition.ItemId != "pistol"
                    || pistolDefinition.Damage != 20
                    || Mathf.Abs(pistolDefinition.FireCooldown - 0.24f) > 0.001f
                    || pistolDefinition.IsPermanent
                    || daggerDefinition.ItemId != "dagger"
                    || daggerDefinition.DisplayName != "Dagger"
                    || daggerDefinition.MaxStack != 1
                    || daggerDefinition.Damage != 40
                    || Mathf.Abs(daggerDefinition.Reach - 56.0f) > 0.001f
                    || Mathf.Abs(daggerDefinition.HitRadius - 10.0f) > 0.001f
                    || Mathf.Abs(daggerDefinition.Cooldown - 0.65f) > 0.001f
                    || !daggerDefinition.IsPermanent
                    || localPlayer.MaximumHealth != 100
                    || localPlayer.Inventory.UsedSlots != 2
                    || localPlayer.Inventory.SelectedItemInstanceId != "starting_pistol"
                    || localPlayer.Inventory.GetInstanceIdAt(0) != "starting_pistol"
                    || localPlayer.Inventory.GetInstanceIdAt(1) != "starting_dagger"
                    || !localPlayer.IsSelectedWeaponFirearm
                    || localPlayer.IsSelectedWeaponMelee
                    || !localPlayer.Inventory.TrySelectItem("starting_dagger")
                    || !localPlayer.IsSelectedWeaponMelee
                    || localPlayer.IsSelectedWeaponFirearm
                    || !localPlayer.Inventory.TrySelectItem("starting_pistol")
                    || !localPlayer.IsSelectedWeaponFirearm
                    || localPlayer.Inventory.TrySelectItem(CharacterInventory.BombInstanceId))
                {
                    throw new InvalidOperationException(
                        "The initial Inventory must contain Pistol + permanent Dagger, with the approved 100 HP baseline and separate firearm/melee selection.");
                }

                int localPeerId = main.Multiplayer.GetUniqueId();
                bombModeController.ApplyReplicatedSnapshot(new BombModeSnapshot(
                    1,
                    BombObjectivePhase.Carried,
                    localPlayer.GlobalPosition,
                    localPeerId,
                    0,
                    0.0f,
                    0.0f,
                    40.0f,
                    100.0f));
                if (!localPlayer.Inventory.HasBombItem
                    || localPlayer.Inventory.UsedSlots != 3
                    || !localPlayer.Inventory.TrySelectItem(CharacterInventory.BombInstanceId))
                {
                    throw new InvalidOperationException("The Host Bomb snapshot did not add a selectable Bomb entry to the carrier Inventory.");
                }

                bombModeController.ApplyReplicatedSnapshot(new BombModeSnapshot(
                    1,
                    BombObjectivePhase.Dropped,
                    localPlayer.GlobalPosition,
                    0,
                    0,
                    0.0f,
                    0.0f,
                    40.0f,
                    100.0f));
                if (localPlayer.Inventory.HasBombItem
                    || localPlayer.Inventory.SelectedItemInstanceId != pistol.InstanceId
                    || localPlayer.Inventory.UsedSlots != 2)
                {
                    throw new InvalidOperationException("Dropping the Bomb did not remove its Inventory entry and restore a valid firearm selection.");
                }

                bombModeController.ApplyReplicatedSnapshot(new BombModeSnapshot(
                    1,
                    BombObjectivePhase.Carried,
                    localPlayer.GlobalPosition,
                    localPeerId,
                    0,
                    0.0f,
                    0.0f,
                    40.0f,
                    100.0f));
                bombModeController.ApplyReplicatedSnapshot(new BombModeSnapshot(
                    1,
                    BombObjectivePhase.Planted,
                    localPlayer.GlobalPosition,
                    0,
                    0,
                    0.0f,
                    0.0f,
                    40.0f,
                    100.0f));
                if (localPlayer.Inventory.HasBombItem || localPlayer.Inventory.UsedSlots != 2)
                {
                    throw new InvalidOperationException("Planting did not remove Bomb from the carried Inventory.");
                }

                bombModeController.ApplyReplicatedSnapshot(BombModeSnapshot.Inactive(1));
                Control lobbyPanel = roomLobby.GetNode<Control>("LobbyPanel");
                if (!roomLobby.IsMatchActive || sessionPanel.Visible || lobbyPanel.Visible
                    || !matchHud.Visible || !matchHealth.Text.StartsWith("HP ", StringComparison.Ordinal)
                    || escapeBackdrop.Visible || escapeMenu.Visible)
                {
                    throw new InvalidOperationException(
                        "In-match UI must hide room/session panels and show only the local HP HUD.");
                }

                mainController._UnhandledInput(new InputEventKey
                {
                    Keycode = Key.Escape,
                    Pressed = true
                });
                if (!escapeBackdrop.Visible || !escapeMenu.Visible
                    || !localPlayer.IsLocalInputSuspended || GetTree().Paused)
                {
                    throw new InvalidOperationException(
                        "Escape must open a local menu, suspend local input and leave the online Match running.");
                }

                mainController._UnhandledInput(new InputEventKey
                {
                    Keycode = Key.Escape,
                    Pressed = true
                });
                if (escapeBackdrop.Visible || escapeMenu.Visible || localPlayer.IsLocalInputSuspended)
                {
                    throw new InvalidOperationException(
                        "Pressing Escape again must close the menu and restore local gameplay input.");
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

                CharacterController playerBeforeReset = GetOnlyPlayer(spawnedCharacters);
                AssertPlayerRegistryReindexesOnOwnerPeerIdChanged(main, playerBeforeReset);
                playerBeforeReset.GetNode<CharacterHealth>("Health").CurrentHealth = 1;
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

                CharacterController resetPlayer = GetOnlyPlayer(spawnedCharacters);
                if (resetPlayer.GetNode<CharacterHealth>("Health").CurrentHealth != 100
                    || resetPlayer.Position != main.GetNode<Marker2D>("TestArena/SpawnPoints/TeamA/Spawn1").Position)
                {
                    throw new InvalidOperationException(
                        "Prepare did not restore Player health and starting position.");
                }

                if (teamABarrierCollision.Disabled || !teamABarrierVisual.Visible)
                {
                    throw new InvalidOperationException("Prepare did not close the Team A barrier.");
                }


                ShopNetwork shopNetwork = main.GetNode<ShopNetwork>(
                    "CanvasLayer/ShopCompositionRoot/ShopNetwork");
                if (!shopNetwork.IsReady
                    || matchController.Economy is not MatchEconomyRuntime shopEconomy
                    || !matchController.TryGetMatchPlayerId(main.Multiplayer.GetUniqueId(), out int shopMatchPlayerId)
                    || !shopEconomy.TryGetBalance(shopMatchPlayerId, out long startingCash)
                    || startingCash != MatchEconomyRules.StartingBalance + MatchEconomyRules.TeamWinPayout
                    || resetPlayer.Inventory.UsedSlots != 2)
                {
                    throw new InvalidOperationException(
                        "Shop was not ready with the settled Host wallet and expected starting Inventory.");
                }

                ShopPurchaseResult? lastShopResult = null;
                void CaptureShopResult(ShopPurchaseResult result) => lastShopResult = result;
                shopNetwork.PurchaseResultReceived += CaptureShopResult;

                resetPlayer.SetLocalInputBlocked(CharacterInputBlocker.PauseMenu, true);
                resetPlayer.SetLocalInputBlocked(CharacterInputBlocker.Shop, true);
                resetPlayer.SetLocalInputBlocked(CharacterInputBlocker.Shop, false);
                if (!resetPlayer.IsLocalInputSuspended
                    || !resetPlayer.IsInputBlockedBy(CharacterInputBlocker.PauseMenu))
                {
                    throw new InvalidOperationException("Clearing the Shop blocker also cleared the Pause Menu blocker.");
                }

                resetPlayer.SetLocalInputBlocked(CharacterInputBlocker.PauseMenu, false);
                if (resetPlayer.IsLocalInputSuspended)
                {
                    throw new InvalidOperationException("Clearing the final input blocker did not restore local input.");
                }

                int contentChangeCount = 0;
                void CaptureContentChange() => contentChangeCount++;
                resetPlayer.Inventory.ContentChanged += CaptureContentChange;
                string selectedBefore = resetPlayer.Inventory.SelectedItemInstanceId;
                string alternateSelection = resetPlayer.Inventory.GetInstanceIdAt(0) == selectedBefore
                    ? resetPlayer.Inventory.GetInstanceIdAt(1)
                    : resetPlayer.Inventory.GetInstanceIdAt(0);
                if (string.IsNullOrWhiteSpace(alternateSelection)
                    || !resetPlayer.Inventory.TrySelectItem(alternateSelection)
                    || contentChangeCount != 0)
                {
                    resetPlayer.Inventory.ContentChanged -= CaptureContentChange;
                    throw new InvalidOperationException("Changing selected item was reported as a content change.");
                }

                if (!string.IsNullOrWhiteSpace(selectedBefore))
                {
                    resetPlayer.Inventory.TrySelectItem(selectedBefore);
                }

                resetPlayer.Inventory.ContentChanged -= CaptureContentChange;

                const int quotaPlayerA = 9001;
                const int quotaPlayerB = 9002;
                for (int request = 0; request < 10; request++)
                {
                    if (!shopNetwork.TryConsumeRequestQuota(quotaPlayerA, 1000.0))
                    {
                        throw new InvalidOperationException("Shop quota rejected an allowed burst request.");
                    }
                }

                if (shopNetwork.TryConsumeRequestQuota(quotaPlayerA, 1000.0)
                    || !shopNetwork.TryConsumeRequestQuota(quotaPlayerB, 1000.0)
                    || !shopNetwork.TryConsumeRequestQuota(quotaPlayerA, 1000.21))
                {
                    throw new InvalidOperationException("Shop quota did not throttle/refill independently per MatchPlayer.");
                }

                const string shopRequestId = "lifecycle-shop-buy-light-rifle";
                if (!shopNetwork.SubmitPurchase(shopRequestId, "light_rifle"))
                {
                    shopNetwork.PurchaseResultReceived -= CaptureShopResult;
                    throw new InvalidOperationException("Host-local Shop request was not submitted.");
                }

                ShopPurchaseResult purchased = lastShopResult
                    ?? throw new InvalidOperationException("Host-local Shop request returned no result.");
                if (!purchased.Success
                    || purchased.ItemId != "light_rifle"
                    || purchased.Price != 2700
                    || resetPlayer.Inventory.UsedSlots != 3
                    || !resetPlayer.Inventory.TryGetItemDefinition(purchased.InstanceId, out InventoryItemDefinition? purchasedDefinition)
                    || purchasedDefinition?.ItemId != "light_rifle"
                    || !shopEconomy.TryGetBalance(shopMatchPlayerId, out long balanceAfterPurchase)
                    || balanceAfterPurchase != startingCash - purchased.Price)
                {
                    shopNetwork.PurchaseResultReceived -= CaptureShopResult;
                    throw new InvalidOperationException(
                        "Host-local Shop purchase did not add the Light Rifle and debit its authored price.");
                }

                lastShopResult = null;
                if (!shopNetwork.SubmitPurchase(shopRequestId, "light_rifle"))
                {
                    shopNetwork.PurchaseResultReceived -= CaptureShopResult;
                    throw new InvalidOperationException("Duplicate Shop request was not processed.");
                }

                ShopPurchaseResult replayed = lastShopResult
                    ?? throw new InvalidOperationException("Duplicate Shop request returned no cached result.");
                if (!replayed.Success
                    || replayed.ItemId != "light_rifle"
                    || resetPlayer.Inventory.UsedSlots != 3
                    || !shopEconomy.TryGetBalance(shopMatchPlayerId, out long balanceAfterReplay)
                    || balanceAfterReplay != balanceAfterPurchase)
                {
                    shopNetwork.PurchaseResultReceived -= CaptureShopResult;
                    throw new InvalidOperationException("Replaying one request ID charged or added a second firearm.");
                }

                lastShopResult = null;
                if (!shopNetwork.SubmitPurchase(shopRequestId, "heavy_rifle"))
                {
                    shopNetwork.PurchaseResultReceived -= CaptureShopResult;
                    throw new InvalidOperationException("Reused Shop request ID was not processed.");
                }

                ShopPurchaseResult mismatch = lastShopResult
                    ?? throw new InvalidOperationException("Reused Shop request ID returned no result.");
                if (mismatch.Success
                    || mismatch.Failure != ShopPurchaseFailure.RequestIdReused
                    || resetPlayer.Inventory.UsedSlots != 3
                    || !shopEconomy.TryGetBalance(shopMatchPlayerId, out long balanceAfterMismatch)
                    || balanceAfterMismatch != balanceAfterPurchase)
                {
                    shopNetwork.PurchaseResultReceived -= CaptureShopResult;
                    throw new InvalidOperationException("A successful request ID was reused for a different item.");
                }

                lastShopResult = null;
                if (!shopNetwork.SubmitPurchase("lifecycle-shop-insufficient-sniper", "sniper"))
                {
                    shopNetwork.PurchaseResultReceived -= CaptureShopResult;
                    throw new InvalidOperationException("Unaffordable Shop request was not submitted.");
                }

                ShopPurchaseResult rejected = lastShopResult
                    ?? throw new InvalidOperationException("Unaffordable Shop request returned no result.");
                if (rejected.Success
                    || rejected.Failure != ShopPurchaseFailure.InsufficientFunds
                    || resetPlayer.Inventory.UsedSlots != 3
                    || !shopEconomy.TryGetBalance(shopMatchPlayerId, out long balanceAfterRejection)
                    || balanceAfterRejection != balanceAfterPurchase)
                {
                    shopNetwork.PurchaseResultReceived -= CaptureShopResult;
                    throw new InvalidOperationException(
                        "An unaffordable Shop purchase changed the Host wallet or Inventory.");
                }

                shopNetwork.PurchaseResultReceived -= CaptureShopResult;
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

                CharacterController hostedCharacter = GetOnlyPlayer(spawnedCharacters);

                if (attempt == 2)
                {
                    MatchController match = main.GetNode<MatchController>("MatchController");
                    MatchCharacterManager characterManager = main.GetNode<MatchCharacterManager>("MatchCharacterManager");
                    int expiredPeerId = main.Multiplayer.GetUniqueId();
                    if (!match.TryGetMatchPlayerId(expiredPeerId, out int forfeitedMatchPlayerId))
                    {
                        throw new InvalidOperationException("Could not resolve MatchPlayerId before reservation expiry.");
                    }

                    FieldInfo roomPlayerIntegrationField = typeof(Main).GetField(
                        "_roomPlayerIntegration",
                        BindingFlags.Instance | BindingFlags.NonPublic)
                        ?? throw new InvalidOperationException("Could not locate Main's Room/Player integration controller.");
                    RoomPlayerIntegrationController roomPlayerIntegration =
                        (RoomPlayerIntegrationController)(roomPlayerIntegrationField.GetValue(main)
                            ?? throw new InvalidOperationException("Room/Player integration controller was not initialized."));
                    roomPlayerIntegration.HandlePlayerReservationExpired(expiredPeerId);

                    if (!match.IsForfeited(forfeitedMatchPlayerId)
                        || match.TryGetPeerId(forfeitedMatchPlayerId, out _)
                        || characterManager.CharacterCount != 0
                        || characterManager.TryGetCharacterByMatchPlayerId(forfeitedMatchPlayerId, out _)
                        || !roundController.IsEliminated(forfeitedMatchPlayerId))
                    {
                        throw new InvalidOperationException(
                            "Expiry did not forfeit the MatchPlayer, release its PeerId and Character, and record Round elimination.");
                    }

                    roomPlayerIntegration.HandlePlayerReservationExpired(expiredPeerId);
                    if (characterManager.CharacterCount != 0 || !match.IsForfeited(forfeitedMatchPlayerId))
                    {
                        throw new InvalidOperationException("A duplicate expiry callback mutated an already-forfeited MatchPlayer.");
                    }

                    int finalTeamAScore = match.TeamAScore;
                    int finalTeamBScore = match.TeamBScore;
                    int finalPlayedRounds = match.PlayedRounds;
                    Button endMatchButton = main.GetNode<Button>(
                        "CanvasLayer/EscapeMenu/Layout/EndMatchButton");
                    mainController._UnhandledInput(new InputEventKey
                    {
                        Keycode = Key.Escape,
                        Pressed = true
                    });
                    if (!endMatchButton.Visible)
                    {
                        throw new InvalidOperationException(
                            "The Escape menu did not expose End match to the host.");
                    }

                    endMatchButton.EmitSignal(BaseButton.SignalName.Pressed);
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

                    if (roundController.CurrentPhase != GameState.RoundPhase.Inactive
                        || spawnedCharacters.GetChildCount() != 0
                        || match.HasRoster
                        || match.Runtime is not null
                        || match.TeamAScore != finalTeamAScore
                        || match.TeamBScore != finalTeamBScore
                        || match.PlayedRounds != finalPlayedRounds)
                    {
                        throw new InvalidOperationException(
                            "Ending Match did not release active runtime/Character state while preserving the final scoreboard.");
                    }
                }

                if (attempt == 1)
                {
                    ShotResult wallShot = hostedCharacter.ResolveAuthoritativeShot(hostedCharacter.Rotation);
                    if (!wallShot.WasFired || !wallShot.Hit || wallShot.DamagedTarget)
                    {
                        throw new InvalidOperationException(
                            "Authoritative pistol shot did not resolve against the arena boundary.");
                    }

                    ShotResult cooldownShot = hostedCharacter.ResolveAuthoritativeShot(hostedCharacter.Rotation);
                    if (cooldownShot.WasFired)
                    {
                        throw new InvalidOperationException(
                            "Authoritative pistol accepted a second shot inside its cooldown.");
                    }

                    CharacterHealth health = hostedCharacter.GetNode<CharacterHealth>("Health");
                    ulong characterInstanceId = hostedCharacter.GetInstanceId();
                    // Keep this focused decrement/depletion check on a three-HP fixture;
                    // the production Player baseline is 100 HP.
                    health.CurrentHealth = 3;
                    health.TakeDamage(new DamageInfo(1, null, Vector2.Zero, Vector2.Up));
                    if (health.CurrentHealth != 2)
                    {
                        throw new InvalidOperationException(
                            $"Expected server-owned health to become 2, got {health.CurrentHealth}.");
                    }

                    health.TakeDamage(new DamageInfo(1, null, Vector2.Zero, Vector2.Up));
                    health.TakeDamage(new DamageInfo(1, null, Vector2.Zero, Vector2.Up));
                    await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

                    MatchCharacterManager characterManager = main.GetNode<MatchCharacterManager>("MatchCharacterManager");
                    if (spawnedCharacters.GetChildCount() != 1
                        || !GodotObject.IsInstanceValid(hostedCharacter)
                        || hostedCharacter.GetInstanceId() != characterInstanceId
                        || hostedCharacter.IsAlive
                        || !hostedCharacter.ControlBinding.IsOwnerConnected
                        || hostedCharacter.GetNode<Polygon2D>("Avatar/Body").Visible
                        || !hostedCharacter.GetNode<CollisionShape2D>("CollisionShape2D").Disabled
                        || !characterManager.TryGetMatchPlayerId(hostedCharacter, out int eliminatedMatchPlayerId)
                        || !roundController.IsEliminated(eliminatedMatchPlayerId))
                    {
                        throw new InvalidOperationException(
                            "Health depletion did not leave the same inactive Character owned by MatchCharacterManager.");
                    }

                    for (int frame = 0; frame < 60
                        && (roundController.CurrentPhase == GameState.RoundPhase.Result
                            || hostedCharacter.GetNode<CollisionShape2D>("CollisionShape2D").Disabled
                            || !hostedCharacter.GetNode<Polygon2D>("Avatar/Body").Visible);
                        frame++)
                    {
                        await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                    }

                    if (roundController.CurrentPhase != GameState.RoundPhase.Prepare
                        || !GodotObject.IsInstanceValid(hostedCharacter)
                        || hostedCharacter.GetInstanceId() != characterInstanceId
                        || !hostedCharacter.IsAlive
                        || !hostedCharacter.ControlBinding.IsOwnerConnected
                        || !hostedCharacter.GetNode<Polygon2D>("Avatar/Body").Visible
                        || hostedCharacter.GetNode<CollisionShape2D>("CollisionShape2D").Disabled
                        || roundController.IsEliminated(eliminatedMatchPlayerId))
                    {
                        throw new InvalidOperationException(
                            "Prepare did not restore the same eliminated Character's health, collision and presentation.");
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
                CharacterController? queuedPlayer = spawnedCharacters.GetChildCount() > 0
                    ? spawnedCharacters.GetChild(0) as CharacterController
                    : null;

                if (queuedPlayer is not null)
                {
                    AssertPlayerProcessingStopped(queuedPlayer);
                }

                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                AssertSessionDestroyed(main, spawnedCharacters, status, roundController);
                if (attempt == 3 && !injectedCleanupFailure)
                {
                    throw new InvalidOperationException(
                        "The injected cleanup callback did not run during session teardown.");
                }

                // A second Disconnect after cleanup must remain harmless.
                disconnectButton.EmitSignal(BaseButton.SignalName.Pressed);
                await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
                AssertSessionDestroyed(main, spawnedCharacters, status, roundController);
            }

            main.QueueFree();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);

            Node exitMain = mainScene.Instantiate();
            AddChild(exitMain);
            exitMain.GetNode<Button>("CanvasLayer/SessionPanel/Layout/HostButton")
                .EmitSignal(BaseButton.SignalName.Pressed);
            exitMain.GetNode<Button>("RoomLobby/LobbyPanel/Layout/Actions/HostActions/RoomActions/LineupLockButton")
                .EmitSignal(BaseButton.SignalName.Pressed);
            exitMain.GetNode<Button>("RoomLobby/LobbyPanel/Layout/Actions/HostActions/MatchActions/StartMatchButton")
                .EmitSignal(BaseButton.SignalName.Pressed);

            RoundController exitRoundController = exitMain.GetNode<RoundController>("RoundController");
            if (exitRoundController.CurrentPhase != GameState.RoundPhase.Prepare)
            {
                throw new InvalidOperationException(
                    "Could not start a Match before testing Main scene exit.");
            }

            Main exitMainController = exitMain as Main
                ?? throw new InvalidOperationException("Exit test scene root is not a Main controller.");
            AssertSessionExitRequested(exitMainController, expectedPreserveResumeToken: true);

            RoomLobby exitRoomLobby = exitMain.GetNode<RoomLobby>("RoomLobby");
            int roomResetNotifications = 0;
            exitRoomLobby.RoomChanged += () => roomResetNotifications++;

            // Godot exits child Nodes before their parent. Main must still be able to reset
            // the Room facade after RoomLobby has disposed its view/network adapters.
            exitMain.QueueFree();
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            await ToSignal(GetTree(), SceneTree.SignalName.ProcessFrame);
            if (roomResetNotifications != 1)
            {
                throw new InvalidOperationException(
                    "Main exit did not complete RoomLobby.ResetSession after the child exited its tree.");
            }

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
                replacementMain.GetNode<Node>("TestArena/SpawnedCharacters"),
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
        PackedScene characterScene = GD.Load<PackedScene>("res://scenes/character/character.tscn")
            ?? throw new InvalidOperationException("Could not load the Player scene for spectating tests.");

        CharacterController player = characterScene.Instantiate<CharacterController>();
        AddChild(player);
        player.TakeDamage(new DamageInfo(player.MaximumHealth, player, player.GlobalPosition, Vector2.Zero));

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
        CharacterController player)
    {
        MatchCharacterManager manager = mainNode.GetNode<MatchCharacterManager>("MatchCharacterManager");
        int originalPeerId = player.ControlBinding.OwnerPeerId;
        int reboundPeerId = originalPeerId + 1_000;

        try
        {
            if (!manager.TryGetCharacterByPeerId(originalPeerId, out CharacterController? initial)
                || initial != player)
            {
                throw new InvalidOperationException("MatchCharacterManager did not index the initial PeerId.");
            }

            player.ControlBinding.IsOwnerConnected = false;
            if (!manager.TryGetCharacterByPeerId(originalPeerId, out CharacterController? reserved)
                || reserved != player
                || manager.ResolveCharacter(originalPeerId) is not null)
            {
                throw new InvalidOperationException(
                    "Disconnecting a Player must retain its identity lookup but reject active-peer gameplay routing.");
            }
            player.ControlBinding.IsOwnerConnected = true;

            player.ControlBinding.OwnerPeerId = reboundPeerId;
            if (manager.TryGetCharacterByPeerId(originalPeerId, out _)
                || !manager.TryGetCharacterByPeerId(reboundPeerId, out CharacterController? rebound)
                || rebound != player)
            {
                throw new InvalidOperationException("OwnerPeerId change did not update the manager's derived PeerId index.");
            }

            player.ControlBinding.OwnerPeerId = 0;
            if (manager.TryGetCharacterByPeerId(reboundPeerId, out _))
            {
                throw new InvalidOperationException("An unowned Character remained addressable by PeerId.");
            }

            player.ControlBinding.OwnerPeerId = originalPeerId;
            if (!manager.TryGetCharacterByPeerId(originalPeerId, out CharacterController? restored)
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

    private static CharacterController GetOnlyPlayer(Node spawnedCharacters)
    {
        if (spawnedCharacters.GetChildCount() != 1
            || spawnedCharacters.GetChild(0) is not CharacterController player)
        {
            throw new InvalidOperationException(
                $"Expected exactly one Player, found {spawnedCharacters.GetChildCount()}.");
        }

        return player;
    }

    private static void AssertPlayerProcessingStopped(CharacterController player)
    {
        PlayerInputAdapter input = player.GetNode<PlayerInputAdapter>("PlayerInput");
        CharacterSimulationAdapter simulation = player.GetNode<CharacterSimulationAdapter>("Simulation");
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
            _ = new CharacterConfiguration(0);
        }
        catch (ArgumentOutOfRangeException)
        {
            rejectedInvalidConfiguration = true;
        }

        bool rejectedInvalidMoveSpeed = false;
        try
        {
            _ = new CharacterConfiguration(3, float.NaN);
        }
        catch (ArgumentOutOfRangeException)
        {
            rejectedInvalidMoveSpeed = true;
        }

        if (!rejectedInvalidConfiguration || !rejectedInvalidMoveSpeed)
        {
            throw new InvalidOperationException("CharacterConfiguration accepted invalid health or movement configuration.");
        }

        FirearmDefinition pistolDefinition = GD.Load<FirearmDefinition>("res://resources/weapons/pistol.tres")
            ?? throw new InvalidOperationException("Could not load the Pistol definition for Inventory tests.");
        FirearmDefinition lightRifleDefinition = GD.Load<FirearmDefinition>("res://resources/weapons/light_rifle.tres")
            ?? throw new InvalidOperationException("Could not load the Light Rifle definition for Inventory tests.");
        FirearmDefinition sniperDefinition = GD.Load<FirearmDefinition>("res://resources/weapons/sniper.tres")
            ?? throw new InvalidOperationException("Could not load the Sniper definition for Inventory tests.");
        InventoryItemDefinition bombDefinition = GD.Load<InventoryItemDefinition>("res://resources/items/bomb.tres")
            ?? throw new InvalidOperationException("Could not load the Bomb definition for Inventory tests.");

        CharacterInventory inventory = new()
        {
            BombDefinition = bombDefinition
        };
        if (!inventory.TryAddInstance(pistolDefinition, "test_pistol")
            || !inventory.TryAddInstance(pistolDefinition, "test_pistol_copy")
            || inventory.UsedSlots != 2
            || inventory.TryAddInstance(pistolDefinition, "test_pistol_copy")
            || !inventory.TrySelectItem("test_pistol_copy")
            || inventory.SelectedItemInstanceId != "test_pistol_copy")
        {
            throw new InvalidOperationException("Inventory must allow duplicate item types as distinct instances and reject duplicate instance IDs.");
        }

        if (!inventory.TryAddInstance(lightRifleDefinition, "test_light_rifle")
            || !inventory.TryAddInstance(sniperDefinition, "test_sniper")
            || inventory.UsedSlots != CharacterInventory.SlotCapacity
            || inventory.HasFreeSlot
            || inventory.AddBombItem())
        {
            throw new InvalidOperationException("All item types must share the four-slot capacity; a full Inventory cannot add the Bomb.");
        }

        if (!inventory.RemoveItem("test_pistol_copy")
            || !inventory.AddBombItem()
            || !inventory.AddBombItem()
            || inventory.UsedSlots != CharacterInventory.SlotCapacity
            || !inventory.TrySelectItem(CharacterInventory.BombInstanceId)
            || !inventory.IsBombSelected)
        {
            throw new InvalidOperationException("Removing one instance must free one shared slot and the Bomb projection must be idempotent.");
        }

        if (!inventory.RemoveBombItem()
            || inventory.HasBombItem
            || inventory.SelectedItemInstanceId != "test_pistol"
            || inventory.UsedSlots != 3)
        {
            throw new InvalidOperationException("Removing the Bomb did not free one slot and restore a valid selected item.");
        }

        InventoryItemDefinition stackDefinition = new()
        {
            ItemId = "test_flash",
            DisplayName = "Test Flash",
            MaxStack = 2
        };
        CharacterInventory stackInventory = new();
        if (stackInventory.TryAddQuantity(pistolDefinition, 2, out int rejectedWeaponQuantity)
            || rejectedWeaponQuantity != 0
            || !stackInventory.TryAddQuantity(stackDefinition, 9, out int acceptedQuantity)
            || acceptedQuantity != 8
            || stackInventory.UsedSlots != CharacterInventory.SlotCapacity
            || stackInventory.FreeSlots != 0)
        {
            throw new InvalidOperationException("Stack limits and the shared four-slot capacity were not enforced.");
        }

        string firstStackId = stackInventory.GetInstanceIdAt(0);
        InventoryItemDefinition conflictingStackDefinition = new()
        {
            ItemId = stackDefinition.ItemId,
            DisplayName = "Conflicting Flash",
            MaxStack = stackDefinition.MaxStack
        };
        if (stackInventory.TryAddQuantity(conflictingStackDefinition, 1, out int rejectedConflictQuantity)
            || rejectedConflictQuantity != 0
            || stackInventory.GetQuantity(firstStackId) != 2)
        {
            throw new InvalidOperationException("Inventory merged a stack from a conflicting Definition with the same ItemId.");
        }

        if (!stackInventory.TryRemoveQuantity(firstStackId, 1)
            || stackInventory.UsedSlots != CharacterInventory.SlotCapacity
            || stackInventory.GetQuantity(firstStackId) != 1
            || !stackInventory.TryAddQuantity(stackDefinition, 1, out acceptedQuantity)
            || acceptedQuantity != 1
            || stackInventory.GetQuantity(firstStackId) != 2
            || !stackInventory.TryRemoveQuantity(firstStackId, 2)
            || stackInventory.UsedSlots != CharacterInventory.SlotCapacity - 1
            || !stackInventory.TryAddQuantity(stackDefinition, 1, out acceptedQuantity)
            || acceptedQuantity != 1
            || stackInventory.UsedSlots != CharacterInventory.SlotCapacity
            || !stackInventory.TryAddQuantity(stackDefinition, 1, out acceptedQuantity)
            || acceptedQuantity != 1
            || stackInventory.TryAddQuantity(stackDefinition, 1, out acceptedQuantity)
            || acceptedQuantity != 0
            || stackInventory.TryRemoveQuantity(stackInventory.GetInstanceIdAt(0), 99))
        {
            throw new InvalidOperationException("Stack quantity removal, slot reuse or full-capacity rejection failed.");
        }

        CharacterState state = new(new CharacterConfiguration(3, 180.0f));
        if (state.CurrentHealth != 3 || state.MaximumHealth != 3 || !state.IsAlive)
        {
            throw new InvalidOperationException("CharacterState did not initialize from its configuration.");
        }

        CharacterDamageResult partialDamage = state.ApplyDamage(2);
        if (partialDamage.PreviousHealth != 3
            || partialDamage.CurrentHealth != 1
            || partialDamage.DamageApplied != 2
            || partialDamage.WasDepleted
            || !state.IsAlive)
        {
            throw new InvalidOperationException("CharacterState did not apply valid non-lethal damage.");
        }

        CharacterDamageResult ignoredDamage = state.ApplyDamage(0);
        if (ignoredDamage.Changed || state.CurrentHealth != 1)
        {
            throw new InvalidOperationException("CharacterState mutated for non-positive damage.");
        }

        CharacterDamageResult lethalDamage = state.ApplyDamage(10);
        if (lethalDamage.PreviousHealth != 1
            || lethalDamage.CurrentHealth != 0
            || lethalDamage.DamageApplied != 1
            || !lethalDamage.WasDepleted
            || state.IsAlive)
        {
            throw new InvalidOperationException("CharacterState did not clamp lethal/overkill damage to zero.");
        }

        CharacterDamageResult afterDeath = state.ApplyDamage(1);
        if (afterDeath.Changed || afterDeath.WasDepleted || state.CurrentHealth != 0)
        {
            throw new InvalidOperationException("CharacterState accepted damage after depletion.");
        }

        state.Restore();
        state.Restore();
        if (state.CurrentHealth != state.MaximumHealth || !state.IsAlive)
        {
            throw new InvalidOperationException("CharacterState Restore was not idempotent.");
        }

        state.ApplyDamage(1);
        if (!state.SetCurrentHealth(99)
            || state.CurrentHealth != state.MaximumHealth
            || !state.SetCurrentHealth(-5)
            || state.CurrentHealth != 0)
        {
            throw new InvalidOperationException("CharacterState did not clamp replicated health snapshots.");
        }
    }

    private static void AssertCharacterDamageServices()
    {
        CharacterHealthService health = new(new CharacterState(new CharacterConfiguration(100)));
        ArmorService armor = new(initialDurabilityPerDirection: 40);
        CharacterDamageService damage = new(armor, health);

        DamageApplicationResult first = damage.ApplyDamage(new CharacterDamageCommand(30, 0.0f, -1.0f));
        if (first.RequestedDamage != 30
            || first.AbsorbedDamage != 15
            || first.HealthDamageApplied != 15
            || first.PreviousHealth != 100
            || first.CurrentHealth != 85
            || !first.WasApplied
            || armor.GetDurability(ArmorDirection.Front) != 25)
        {
            throw new InvalidOperationException("CharacterDamageService did not coordinate the first 30-damage Front hit.");
        }

        DamageApplicationResult second = damage.ApplyDamage(new CharacterDamageCommand(30, 0.0f, -1.0f));
        DamageApplicationResult third = damage.ApplyDamage(new CharacterDamageCommand(30, 0.0f, -1.0f));
        DamageApplicationResult fourth = damage.ApplyDamage(new CharacterDamageCommand(30, 0.0f, -1.0f));
        if (second.AbsorbedDamage != 15
            || second.CurrentHealth != 70
            || third.AbsorbedDamage != 10
            || third.HealthDamageApplied != 20
            || third.CurrentHealth != 50
            || !third.WasArmorBroken
            || armor.GetDurability(ArmorDirection.Front) != 0
            || fourth.AbsorbedDamage != 0
            || fourth.HealthDamageApplied != 30
            || fourth.CurrentHealth != 20)
        {
            throw new InvalidOperationException("Directional Armor did not absorb only its remaining durability or pass overflow to Health.");
        }

        if (armor.GetDurability(ArmorDirection.Back) != 40
            || armor.GetDurability(ArmorDirection.Left) != 40
            || armor.GetDurability(ArmorDirection.Right) != 40)
        {
            throw new InvalidOperationException("Damage to one Armor direction changed another direction's durability.");
        }

        CharacterHealthService oddHealth = new(new CharacterState(new CharacterConfiguration(100)));
        ArmorService oddArmor = new(initialDurabilityPerDirection: 40);
        CharacterDamageService oddDamage = new(oddArmor, oddHealth);
        DamageApplicationResult odd = oddDamage.ApplyDamage(new CharacterDamageCommand(15, 0.0f, -1.0f));
        if (odd.AbsorbedDamage != 7
            || odd.HealthDamageApplied != 8
            || odd.CurrentHealth != 92
            || oddArmor.GetDurability(ArmorDirection.Front) != 33)
        {
            throw new InvalidOperationException("Odd damage must preserve the full amount; the temporary baseline rounds Armor absorption down.");
        }

        CharacterHealthService noArmorHealth = new(new CharacterState(new CharacterConfiguration(100)));
        CharacterDamageService noArmorDamage = new(new ArmorService(), noArmorHealth);
        DamageApplicationResult noArmor = noArmorDamage.ApplyDamage(
            new CharacterDamageCommand(15, 0.0f, -1.0f));
        if (noArmor.AbsorbedDamage != 0
            || noArmor.HealthDamageApplied != 15
            || noArmor.CurrentHealth != 85)
        {
            throw new InvalidOperationException("Unequipped Armor must pass all incoming damage to Health.");
        }

        if (ArmorService.ResolveDirection(0.0f, -1.0f) != ArmorDirection.Front
            || ArmorService.ResolveDirection(0.0f, 1.0f) != ArmorDirection.Back
            || ArmorService.ResolveDirection(-1.0f, 0.0f) != ArmorDirection.Left
            || ArmorService.ResolveDirection(1.0f, 0.0f) != ArmorDirection.Right
            || ArmorService.ResolveDirection(1.0f, -1.0f) != ArmorDirection.Front
            || ArmorService.ResolveDirection(0.0f, 0.0f) != ArmorDirection.None)
        {
            throw new InvalidOperationException("Armor direction classification or diagonal tie handling is inconsistent.");
        }

        ArmorService breakingArmor = new(initialDurabilityPerDirection: 40);
        ArmorDamageResult broken = breakingArmor.ApplyDamage(100, ArmorDirection.Back);
        if (broken.AbsorbedDamage != 40
            || !broken.WasBroken
            || breakingArmor.GetDurability(ArmorDirection.Back) != 0
            || breakingArmor.GetDurability(ArmorDirection.Front) != 40)
        {
            throw new InvalidOperationException("Armor breakage must affect only the hit direction and report the transition.");
        }

        CharacterHealthService deadHealth = new(new CharacterState(new CharacterConfiguration(100)));
        deadHealth.ApplyDamage(100);
        ArmorService untouchedArmor = new(initialDurabilityPerDirection: 40);
        CharacterDamageService deadDamage = new(untouchedArmor, deadHealth);
        DamageApplicationResult afterDeath = deadDamage.ApplyDamage(
            new CharacterDamageCommand(30, 0.0f, -1.0f));
        if (afterDeath.WasApplied
            || afterDeath.AbsorbedDamage != 0
            || untouchedArmor.GetDurability(ArmorDirection.Front) != 40
            || deadHealth.CurrentHealth != 0)
        {
            throw new InvalidOperationException("A dead Player must not consume Armor durability or receive damage.");
        }

        CharacterHealthService lethalHealth = new(new CharacterState(new CharacterConfiguration(10)));
        CharacterDamageService lethalDamage = new(new ArmorService(), lethalHealth);
        int depletedEvents = 0;
        lethalHealth.Depleted += () => depletedEvents++;
        DamageApplicationResult lethal = lethalDamage.ApplyDamage(
            new CharacterDamageCommand(10, 0.0f, 0.0f));
        DamageApplicationResult duplicate = lethalDamage.ApplyDamage(
            new CharacterDamageCommand(10, 0.0f, 0.0f));
        if (!lethal.WasDepleted
            || !lethal.WasApplied
            || duplicate.WasDepleted
            || duplicate.WasApplied
            || depletedEvents != 1)
        {
            throw new InvalidOperationException("Health depletion must be applied and reported exactly once.");
        }
    }

    private static void AssertCharacterRuntime()
    {
        CharacterHealthService health = new(new CharacterState(new CharacterConfiguration(3, 180.0f)));
        FakePlayerMotor motor = new();
        CharacterRuntime runtime = new(health, motor);

        if (!runtime.ReceiveMovement(new CharacterMovementCommand(2.0f, 0.0f, MathF.PI / 2.0f)))
        {
            throw new InvalidOperationException("CharacterRuntime rejected a finite movement command.");
        }

        runtime.Tick(0.016f);
        if (MathF.Abs(motor.DirectionX - 1.0f) > 0.001f
            || MathF.Abs(motor.DirectionY) > 0.001f
            || MathF.Abs(motor.TargetRotation - MathF.PI / 2.0f) > 0.001f
            || MathF.Abs(motor.MoveSpeed - 180.0f) > 0.001f)
        {
            throw new InvalidOperationException("CharacterRuntime did not normalize and forward movement intent.");
        }

        runtime.Tick(0.31f);
        if (MathF.Abs(motor.DirectionX) > 0.001f || MathF.Abs(motor.DirectionY) > 0.001f)
        {
            throw new InvalidOperationException("CharacterRuntime did not neutralize stale movement input.");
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

        if (runtime.ReceiveMovement(new CharacterMovementCommand(float.NaN, 0.0f, 0.0f)))
        {
            throw new InvalidOperationException("CharacterRuntime accepted a non-finite movement command.");
        }

        health.ApplyDamage(3);
        if (runtime.ReceiveMovement(new CharacterMovementCommand(1.0f, 0.0f, 0.0f)))
        {
            throw new InvalidOperationException("CharacterRuntime accepted movement after Player depletion.");
        }

        int movementCountBeforeDeathTick = motor.MoveCount;
        runtime.Tick(0.016f);
        if (motor.MoveCount != movementCountBeforeDeathTick
            || MathF.Abs(motor.DirectionX) > 0.001f
            || MathF.Abs(motor.DirectionY) > 0.001f)
        {
            throw new InvalidOperationException("CharacterRuntime continued simulating movement while depleted.");
        }

        runtime.ReceiveMovement(new CharacterMovementCommand(0.0f, 1.0f, MathF.PI / 2.0f));
        // CharacterController resets CharacterBody2D.Rotation before resetting CharacterRuntime.
        motor.SetCurrentRotationForTest(0.0f);
        runtime.ResetMovement(0.0f);
        health.Restore();
        runtime.Tick(0.016f);
        if (!health.IsAlive
            || health.CurrentHealth != 3
            || MathF.Abs(motor.DirectionX) > 0.001f
            || MathF.Abs(motor.DirectionY) > 0.001f
            || MathF.Abs(motor.TargetRotation) > 0.001f)
        {
            throw new InvalidOperationException(
                "CharacterRuntime did not restore health and reset movement/rotation state for a new Round.");
        }
    }

    private sealed class FakePlayerMotor : ICharacterMotor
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
        Node spawnedCharacters,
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

        if (spawnedCharacters.GetChildCount() != 0)
        {
            throw new InvalidOperationException(
                $"Expected no spawned Players after teardown, " +
                $"found {spawnedCharacters.GetChildCount()}.");
        }

        if (roundController.CurrentPhase != GameState.RoundPhase.Inactive)
        {
            throw new InvalidOperationException(
                $"Expected Inactive after session teardown, got {roundController.CurrentPhase}.");
        }

        MatchCharacterManager characterManager = main.GetNode<MatchCharacterManager>("MatchCharacterManager");
        if (characterManager.CharacterCount != 0)
        {
            throw new InvalidOperationException(
                $"Expected an empty Character registry after teardown, found {characterManager.CharacterCount}.");
        }

        MatchController matchController = main.GetNode<MatchController>("MatchController");
        if (matchController.Runtime is not null
            || matchController.Economy is not null
            || matchController.TeamAScore != 0
            || matchController.TeamBScore != 0
            || matchController.PlayedRounds != 0
            || matchController.WinningTeamId is not null)
        {
            throw new InvalidOperationException(
                "Session reset did not clear the previously preserved final Match scoreboard.");
        }
    }

    private static void AssertMainCompositionBoundary(Main main)
    {
        HashSet<string> allowedMethods = new(StringComparer.Ordinal)
        {
            // Main-owned composition and required Node adapter methods.
            "_Ready",
            "_ExitTree",
            "_UnhandledInput",
            "RequestSpectatorTarget",

            // Godot C# source-generated interop methods; these are not application workflows.
            "GetGodotMethodList",
            "InvokeGodotClassMethod",
            "HasGodotClassMethod",
            "SetGodotClassPropertyValue",
            "GetGodotClassPropertyValue",
            "GetGodotPropertyList",
            "SaveGodotObjectData",
            "RestoreGodotObjectData"
        };

        MethodInfo[] unexpectedMethods = typeof(Main)
            .GetMethods(BindingFlags.Instance | BindingFlags.Static | BindingFlags.Public
                | BindingFlags.NonPublic | BindingFlags.DeclaredOnly)
            .Where(method => !method.IsSpecialName && !allowedMethods.Contains(method.Name))
            .ToArray();

        if (unexpectedMethods.Length > 0)
        {
            string names = string.Join(", ", unexpectedMethods.Select(method => method.Name));
            throw new InvalidOperationException(
                $"Main must remain a composition root and Node adapter; unexpected declared methods: {names}.");
        }
    }

    private static void AssertSessionLifecycleMethods(Main main, Label status)
    {
        AssertProductionResetActionOrder(main);

        List<(string Operation, bool PreserveResumeToken)> calls = new();
        SessionLifecycle lifecycle = CreateSessionLifecycleProbe(main, calls);

        lifecycle.Attach();
        lifecycle.Attach();
        lifecycle.Dispose();
        lifecycle.Dispose();

        lifecycle.ResetSession(preserveResumeToken: false);
        AssertResetActionCalls(calls, preserveResumeToken: false);

        calls.Clear();
        string previousStatus = status.Text;
        const string connectionLostReason = "Test connection lost.";
        lifecycle.HandleConnectionLost(connectionLostReason);
        AssertResetActionCalls(calls, preserveResumeToken: true);
        if (status.Text != connectionLostReason)
        {
            throw new InvalidOperationException(
                "HandleConnectionLost did not publish the connection-loss reason after reset.");
        }

        SessionUiController sessionUi = GetMainField<SessionUiController>(main, "_sessionUiController");
        sessionUi.SetStatus(previousStatus);
        lifecycle.Dispose();
    }

    private static void AssertProductionResetActionOrder(Main main)
    {
        SessionLifecycle lifecycle = GetMainField<SessionLifecycle>(main, "_sessionLifecycle");
        FieldInfo resetActionsField = typeof(SessionLifecycle).GetField(
            "_resetActions",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Could not inspect the Main session reset action array.");
        (string Operation, Action<bool> Reset)[] resetActions =
            ((string Operation, Action<bool> Reset)[])(resetActionsField.GetValue(lifecycle)
                ?? throw new InvalidOperationException("Session reset action array was not initialized."));

        string[] expectedOrder =
        {
            nameof(BombModeController),
            nameof(BombNetwork),
            nameof(CharacterInventoryNetwork),
            nameof(MatchEconomyNetwork),
            nameof(HostPlayerVisibilityCoordinator),
            nameof(LocalVisionAdapter),
            nameof(MatchCharacterManager),
            nameof(RoomLobby),
            nameof(RoundController),
            nameof(CombatNetwork),
            nameof(MatchController)
        };
        if (!resetActions.Select(action => action.Operation).SequenceEqual(expectedOrder))
        {
            throw new InvalidOperationException(
                "Main's session reset action array changed its documented 11-owner teardown order.");
        }
    }

    private static void AssertSessionExitRequested(
        Main main,
        bool expectedPreserveResumeToken)
    {
        List<(string Operation, bool PreserveResumeToken)> calls = new();
        SessionLifecycle lifecycle = CreateSessionLifecycleProbe(main, calls);
        RoomLobby roomLobby = main.GetNode<RoomLobby>("RoomLobby");
        if (roomLobby.IsMatchActive != expectedPreserveResumeToken)
        {
            throw new InvalidOperationException(
                $"Exit test expected IsMatchActive={expectedPreserveResumeToken}, got {roomLobby.IsMatchActive}.");
        }

        lifecycle.HandleExitRequested();
        AssertResetActionCalls(calls, expectedPreserveResumeToken);

        NetworkConnection network = main.GetNode<NetworkConnection>("NetworkConnection");
        ColorRect backdrop = main.GetNode<ColorRect>("CanvasLayer/EscapeBackdrop");
        PanelContainer escapeMenu = main.GetNode<PanelContainer>("CanvasLayer/EscapeMenu");
        LineEdit addressInput = main.GetNode<LineEdit>("CanvasLayer/SessionPanel/Layout/AddressInput");
        Label status = main.GetNode<Label>("CanvasLayer/SessionPanel/Layout/SessionStatus");
        if (network.State != NetworkConnection.ConnectionState.Disconnected
            || backdrop.Visible
            || escapeMenu.Visible
            || addressInput.Visible
            || status.Text != "Disconnected.")
        {
            throw new InvalidOperationException(
                "HandleExitRequested did not close the local UI, disconnect transport and publish Disconnected status.");
        }

        lifecycle.Dispose();
    }

    private static SessionLifecycle CreateSessionLifecycleProbe(
        Main main,
        List<(string Operation, bool PreserveResumeToken)> calls)
    {
        (string Operation, Action<bool> Reset)[] resetActions =
        {
            ("First reset", preserve => calls.Add(("First reset", preserve))),
            ("Injected reset failure", preserve =>
            {
                calls.Add(("Injected reset failure", preserve));
                throw new InvalidOperationException("Expected test-only reset failure.");
            }),
            ("Final reset", preserve => calls.Add(("Final reset", preserve)))
        };

        return new SessionLifecycle(
            resetActions,
            main.GetNode<NetworkConnection>("NetworkConnection"),
            GetMainField<RoomPlayerIntegrationController>(main, "_roomPlayerIntegration"),
            GetMainField<SessionUiController>(main, "_sessionUiController"),
            GetMainField<PauseMenuController>(main, "_pauseMenuController"),
            main.GetNode<RoomLobby>("RoomLobby"));
    }

    private static T GetMainField<T>(Main main, string fieldName)
        where T : class
    {
        FieldInfo field = typeof(Main).GetField(
            fieldName,
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException($"Could not locate Main field '{fieldName}'.");
        return (T)(field.GetValue(main)
            ?? throw new InvalidOperationException($"Main field '{fieldName}' was not initialized."));
    }

    private static void AssertResetActionCalls(
        List<(string Operation, bool PreserveResumeToken)> calls,
        bool preserveResumeToken)
    {
        string[] expectedOrder = { "First reset", "Injected reset failure", "Final reset" };
        if (calls.Count != expectedOrder.Length)
        {
            throw new InvalidOperationException(
                $"Expected all {expectedOrder.Length} reset actions to run despite failure, got {calls.Count}.");
        }

        for (int index = 0; index < expectedOrder.Length; index++)
        {
            if (calls[index].Operation != expectedOrder[index]
                || calls[index].PreserveResumeToken != preserveResumeToken)
            {
                throw new InvalidOperationException(
                    $"Reset action {index} had unexpected order or resume-token flag.");
            }
        }
    }

    private static void AssertCombatPeerStateCleanup(Node main)
    {
        const int disconnectedPeerId = 900001;
        CombatNetwork combatNetwork = main.GetNode<CombatNetwork>("CombatNetwork");
        FieldInfo shotIdsField = typeof(CombatNetwork).GetField(
            "_lastShotIds",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Could not access CombatNetwork shot sequence state.");
        FieldInfo requestTimesField = typeof(CombatNetwork).GetField(
            "_lastRequestTimes",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Could not access CombatNetwork request cadence state.");

        Dictionary<int, long> shotIds = (Dictionary<int, long>)shotIdsField.GetValue(combatNetwork)!;
        Dictionary<int, double> requestTimes = (Dictionary<int, double>)requestTimesField.GetValue(combatNetwork)!;
        shotIds[disconnectedPeerId] = 42;
        requestTimes[disconnectedPeerId] = 123.0;

        FieldInfo lifecycleField = typeof(Main).GetField(
            "_sessionLifecycle",
            BindingFlags.Instance | BindingFlags.NonPublic)
            ?? throw new InvalidOperationException("Could not locate Main's SessionLifecycle.");
        SessionLifecycle lifecycle =
            (SessionLifecycle)(lifecycleField.GetValue(main)
                ?? throw new InvalidOperationException("SessionLifecycle was not initialized."));
        lifecycle.HandlePeerDisconnected(disconnectedPeerId);

        if (shotIds.ContainsKey(disconnectedPeerId) || requestTimes.ContainsKey(disconnectedPeerId))
        {
            throw new InvalidOperationException(
                "SessionLifecycle did not clear CombatNetwork's per-peer anti-replay/rate-limit state on disconnect.");
        }
    }

    private static void AssertWeaponCatalogAndDefinitionValidation()
    {
        WeaponCatalog catalog = GD.Load<WeaponCatalog>("res://resources/weapons/weapon_catalog.tres")
            ?? throw new InvalidOperationException("Could not load the authored WeaponCatalog resource.");
        if (!catalog.TryValidate(out string catalogError)
            || catalog.Definitions.Count != 5
            || !catalog.TryGetByItemId("pistol", out WeaponDefinition? pistol)
            || pistol is not FirearmDefinition pistolDefinition
            || !catalog.TryGetByItemId("light_rifle", out WeaponDefinition? light)
            || light is not FirearmDefinition lightDefinition
            || !catalog.TryGetByItemId("heavy_rifle", out WeaponDefinition? heavy)
            || heavy is not FirearmDefinition heavyDefinition
            || !catalog.TryGetByItemId("sniper", out WeaponDefinition? sniper)
            || sniper is not FirearmDefinition sniperDefinition
            || !catalog.TryGetByItemId("dagger", out WeaponDefinition? dagger)
            || dagger is not MeleeWeaponDefinition daggerDefinition
            || !daggerDefinition.IsPermanent
            || pistolDefinition.Damage != 20
            || Mathf.Abs(pistolDefinition.FireCooldown - 0.24f) > 0.001f
            || !lightDefinition.IsAutomatic
            || lightDefinition.Damage != 20
            || Mathf.Abs(lightDefinition.FireCooldown - 0.16f) > 0.001f
            || heavyDefinition.IsAutomatic
            || heavyDefinition.Damage != 30
            || Mathf.Abs(heavyDefinition.FireCooldown - 0.20f) > 0.001f
            || sniperDefinition.Damage != 50
            || Mathf.Abs(sniperDefinition.FireCooldown - 1.0f) > 0.001f
            || daggerDefinition.Damage != 40
            || Mathf.Abs(daggerDefinition.Cooldown - 0.65f) > 0.001f)
        {
            throw new InvalidOperationException(
                $"WeaponCatalog must validate the five authored archetypes and their approved damage/cadence plus sample Dagger profile: {catalogError}");
        }

        WeaponCatalog duplicateCatalog = new();
        duplicateCatalog.Definitions.Add(pistol!);
        duplicateCatalog.Definitions.Add(pistol!);
        if (duplicateCatalog.TryValidate(out _))
        {
            throw new InvalidOperationException("WeaponCatalog accepted duplicate ItemIds.");
        }

        FirearmDefinition invalidHandling = new()
        {
            ItemId = "invalid_handling",
            DisplayName = "Invalid Handling",
            MaxStack = 1,
            Damage = 20,
            Range = 700.0f,
            FireCooldown = 0.2f,
            SpreadAngleDegrees = 1.0f,
            MovementSpreadDegrees = -1.0f
        };
        if (invalidHandling.TryValidate(out _))
        {
            throw new InvalidOperationException("FirearmDefinition accepted a negative movement-spread penalty.");
        }

        MeleeWeaponDefinition meleeFixture = new()
        {
            ItemId = "test_melee_validation",
            DisplayName = "Test Melee",
            MaxStack = 1,
            Damage = 10,
            Reach = 40.0f,
            HitRadius = 12.0f,
            Cooldown = 0.5f
        };
        if (!meleeFixture.TryValidate(out _))
        {
            throw new InvalidOperationException("A valid synthetic MeleeWeaponDefinition failed validation.");
        }

        meleeFixture.Reach = float.NaN;
        if (meleeFixture.TryValidate(out _))
        {
            throw new InvalidOperationException("MeleeWeaponDefinition accepted a non-finite reach.");
        }
    }

    private static void AssertInventorySupportsNonFirearmRuntimes()
    {
        CharacterInventory inventory = new();
        InventoryItemDefinition deployableDefinition = new()
        {
            ItemId = "test_deployable",
            DisplayName = "Test Deployable",
            MaxStack = 1
        };
        TestInventoryItemRuntime deployableRuntime = new(
            deployableDefinition,
            "test_deployable_instance");

        if (!inventory.TryAddInstance(
                deployableDefinition,
                deployableRuntime.InstanceId,
                deployableRuntime)
            || !inventory.TryGetRuntime(deployableRuntime.InstanceId, out IInventoryItemRuntime? storedRuntime)
            || !ReferenceEquals(storedRuntime, deployableRuntime)
            || storedRuntime is IFirearmAction
            || !inventory.TryGetItemDefinition(deployableRuntime.InstanceId, out InventoryItemDefinition? storedDefinition)
            || !ReferenceEquals(storedDefinition, deployableDefinition)
            || inventory.GetQuantity(deployableRuntime.InstanceId) != 1)
        {
            throw new InvalidOperationException(
                "Inventory required a firearm action to carry a runtime-backed non-firearm item.");
        }

        InventoryItemDefinition utilityDefinition = new()
        {
            ItemId = "test_stackable_utility",
            DisplayName = "Test Stackable Utility",
            MaxStack = 4
        };

        if (!inventory.TryAddQuantity(utilityDefinition, 2, out int acceptedQuantity)
            || acceptedQuantity != 2)
        {
            throw new InvalidOperationException(
                "Inventory could not add a stackable item without creating a per-instance runtime.");
        }

        string stackInstanceId = inventory.GetInstanceIdAt(1);
        if (string.IsNullOrWhiteSpace(stackInstanceId)
            || !inventory.TryGetItemDefinition(stackInstanceId, out InventoryItemDefinition? stackDefinition)
            || !ReferenceEquals(stackDefinition, utilityDefinition)
            || inventory.GetQuantity(stackInstanceId) != 2
            || inventory.TryGetRuntime(stackInstanceId, out _))
        {
            throw new InvalidOperationException(
                "Inventory did not preserve Definition + Quantity for a stack without a runtime.");
        }
    }

    private sealed class TestInventoryItemRuntime : IInventoryItemRuntime
    {
        public InventoryItemDefinition ItemDefinition { get; }
        public string InstanceId { get; }

        public TestInventoryItemRuntime(InventoryItemDefinition itemDefinition, string instanceId)
        {
            ItemDefinition = itemDefinition;
            InstanceId = instanceId;
        }
    }

    private static void AssertCharacterWeaponActionsPrunesRemovedRuntime()
    {
        CharacterInventory inventory = new();
        InventoryItemDefinition definition = new()
        {
            ItemId = "test_firearm_action",
            DisplayName = "Test Firearm Action",
            MaxStack = 1
        };
        TestFirearmActionRuntime firearm = new(definition, "test_firearm_instance");
        if (!inventory.TryAddInstance(definition, firearm.InstanceId, firearm))
        {
            throw new InvalidOperationException("Could not add test firearm runtime to Inventory.");
        }

        CharacterWeaponActions actions = new(inventory);
        inventory.InventoryChanged += actions.HandleInventoryChanged;

        if (!actions.PredictShot(1, Vector2.Zero, Vector2.Up)
            || firearm.PredictedShotCount != 1)
        {
            throw new InvalidOperationException("CharacterWeaponActions did not route prediction to the selected firearm.");
        }

        if (!inventory.RemoveItem(firearm.InstanceId))
        {
            throw new InvalidOperationException("Could not remove the test firearm runtime from Inventory.");
        }

        actions.ConfirmShot(1, ShotResult.NotFired);
        if (firearm.RejectedShotCount != 1 || firearm.ConfirmedShotCount != 0)
        {
            throw new InvalidOperationException(
                "Removing a firearm runtime did not reject and clear its pending predicted-shot correlation.");
        }

        inventory.InventoryChanged -= actions.HandleInventoryChanged;
    }

    private static void AssertCharacterMeleeActionsPrunesRemovedRuntime()
    {
        MeleeWeaponDefinition definition = new()
        {
            ItemId = "test_melee_action",
            DisplayName = "Test Melee Action",
            MaxStack = 1,
            Damage = 1,
            Reach = 40.0f,
            HitRadius = 8.0f,
            Cooldown = 0.25f
        };
        CharacterInventory inventory = new();
        TestMeleeActionRuntime melee = new(definition, "test_melee_instance");
        if (!inventory.TryAddInstance(definition, melee.InstanceId, melee))
        {
            throw new InvalidOperationException("Could not add test melee runtime to Inventory.");
        }

        CharacterMeleeActions actions = new(inventory);
        inventory.InventoryChanged += actions.HandleInventoryChanged;
        if (!actions.PredictAttack(1, Vector2.Zero, Vector2.Right)
            || melee.PredictedAttackCount != 1)
        {
            throw new InvalidOperationException("CharacterMeleeActions did not route prediction to the selected melee runtime.");
        }

        if (!inventory.RemoveItem(melee.InstanceId))
        {
            throw new InvalidOperationException("Could not remove the test melee runtime from Inventory.");
        }

        actions.ConfirmAttack(1, MeleeAttackResult.NotPerformed);
        if (melee.RejectedAttackCount != 1 || melee.ConfirmedAttackCount != 0)
        {
            throw new InvalidOperationException(
                "Removing a melee runtime did not reject and clear its pending predicted-attack correlation.");
        }

        inventory.InventoryChanged -= actions.HandleInventoryChanged;
    }

    private sealed class TestMeleeActionRuntime : IInventoryItemRuntime, IMeleeAction
    {
        public InventoryItemDefinition ItemDefinition { get; }
        public string InstanceId { get; }
        public int PredictedAttackCount { get; private set; }
        public int ConfirmedAttackCount { get; private set; }
        public int RejectedAttackCount { get; private set; }

        public TestMeleeActionRuntime(InventoryItemDefinition itemDefinition, string instanceId)
        {
            ItemDefinition = itemDefinition;
            InstanceId = instanceId;
        }

        public bool PredictAttack(long attackId, Vector2 origin, Vector2 direction)
        {
            PredictedAttackCount++;
            return true;
        }

        public MeleeAttackResult ResolveAuthoritativeAttack(Vector2 origin, Vector2 direction, int sourceMatchPlayerId)
        {
            return MeleeAttackResult.NotPerformed;
        }

        public void ConfirmAttack(long attackId, MeleeAttackResult result)
        {
            ConfirmedAttackCount++;
        }

        public void ShowRemoteAttack(Vector2 origin, MeleeAttackResult result)
        {
        }

        public void RejectAttack(long attackId)
        {
            RejectedAttackCount++;
        }
    }

    private sealed class TestFirearmActionRuntime : IInventoryItemRuntime, IFirearmAction
    {
        public InventoryItemDefinition ItemDefinition { get; }
        public string InstanceId { get; }
        public bool IsAutomatic => false;
        public int PredictedShotCount { get; private set; }
        public int ConfirmedShotCount { get; private set; }
        public int RejectedShotCount { get; private set; }

        public TestFirearmActionRuntime(InventoryItemDefinition itemDefinition, string instanceId)
        {
            ItemDefinition = itemDefinition;
            InstanceId = instanceId;
        }

        public bool PredictShot(long shotId, Vector2 origin, Vector2 direction)
        {
            PredictedShotCount++;
            return true;
        }

        public ShotResult ResolveAuthoritativeShot(Vector2 origin, Vector2 direction, int sourceMatchPlayerId)
        {
            return ShotResult.NotFired;
        }

        public void ConfirmShot(long shotId, ShotResult result)
        {
            ConfirmedShotCount++;
        }

        public void ShowRemoteShot(Vector2 origin, ShotResult result)
        {
        }

        public void RejectShot(long shotId)
        {
            RejectedShotCount++;
        }
    }

    private static void AssertCharacterInventoryEpochReset()
    {
        CharacterInventoryNetwork network = new();
        try
        {
            FieldInfo epochField = typeof(CharacterInventoryNetwork).GetField(
                "_matchEpoch",
                BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("Could not access CharacterInventoryNetwork Match epoch.");
            FieldInfo activeField = typeof(CharacterInventoryNetwork).GetField(
                "_matchActive",
                BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("Could not access CharacterInventoryNetwork Match state.");

            epochField.SetValue(network, 12);
            activeField.SetValue(network, true);
            network.ResetSession();

            if ((int)epochField.GetValue(network)! != 0 || (bool)activeField.GetValue(network)!)
            {
                throw new InvalidOperationException("CharacterInventoryNetwork did not clear its epoch at session reset.");
            }

            MethodInfo receiveEpoch = typeof(CharacterInventoryNetwork).GetMethod(
                "ReceiveMatchEpoch",
                BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("Could not locate CharacterInventoryNetwork epoch receiver.");
            receiveEpoch.Invoke(network, new object[] { 1 });

            if ((int)epochField.GetValue(network)! != 1)
            {
                throw new InvalidOperationException(
                    "CharacterInventoryNetwork rejected a lower epoch from a new Host session.");
            }
        }
        finally
        {
            network.Free();
        }
    }

    private static void AssertBombMatchStateIsIdempotent()
    {
        BombNetwork network = new();
        try
        {
            FieldInfo activeField = typeof(BombNetwork).GetField(
                "_matchActive",
                BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("Could not access BombNetwork Match state.");
            FieldInfo epochField = typeof(BombNetwork).GetField(
                "_lastReceivedMatchEpoch",
                BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("Could not access BombNetwork received epoch.");
            FieldInfo roundField = typeof(BombNetwork).GetField(
                "_lastReceivedRoundIndex",
                BindingFlags.Instance | BindingFlags.NonPublic)
                ?? throw new InvalidOperationException("Could not access BombNetwork received Round index.");

            activeField.SetValue(network, true);
            epochField.SetValue(network, 7);
            roundField.SetValue(network, 3);
            network.SetMatchActive(true);

            if ((int)epochField.GetValue(network)! != 7 || (int)roundField.GetValue(network)! != 3)
            {
                throw new InvalidOperationException(
                    "A repeated active Match notification cleared BombNetwork's snapshot watermark.");
            }

            network.SetMatchActive(false);
            if ((int)epochField.GetValue(network)! != 0 || (int)roundField.GetValue(network)! != 0)
            {
                throw new InvalidOperationException(
                    "BombNetwork did not clear snapshot watermarks on a real Match deactivation.");
            }
        }
        finally
        {
            network.Free();
        }
    }

}
