using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Application composition root for the scene-owned Room, Match, Round, Character,
/// Network and feature subsystems. Cross-subsystem workflows belong to focused controllers.
/// </summary>
public partial class Main : Node2D
{
    private const int ServerPort = 7000;
    private const int MaxRemoteClients = 17;
    private const int MaximumPlayersPerTeam = 6;
    private const string CharacterScenePath = "res://scenes/character/character.tscn";

    private MatchCharacterManager _characterManager = null!;
    private CombatNetwork _combatNetwork = null!;
    private MatchEconomyNetwork _matchEconomyNetwork = null!;
    private RoomLobby _roomLobby = null!;
    private GameState _gameState = null!;
    private RoundController _roundController = null!;
    private MatchController _matchController = null!;
    private NetworkConnection _networkConnection = null!;
    private CharacterMovementNetwork _movementNetwork = null!;
    private BombNetwork _bombNetwork = null!;
    private CharacterInventoryNetwork _inventoryNetwork = null!;
    private BombModeController _bombModeController = null!;
    private LocalVisionAdapter _localVisionAdapter = null!;
    private HostPlayerVisibilityCoordinator _hostPlayerVisibility = null!;

    // Existing Room integration APIs remain unchanged in this refactor.
    private RoomPlayerIntegrationController _roomPlayerIntegration = null!;
    private RoomMatchIntegrationController _roomMatchIntegration = null!;
    private RoomSpectatorIntegrationController _roomSpectatorIntegration = null!;

    private BombComposition _bombComposition = null!;
    private MatchRoundIntegrationController _matchRoundIntegration = null!;
    private MatchRoundResultCoordinator _matchRoundResultCoordinator = null!;
    private MatchEliminationIntegrationController _matchEliminationIntegration = null!;
    private MatchKillRewardIntegration _matchKillRewardIntegration = null!;
    private SessionUiController _sessionUiController = null!;
    private MatchHudController _matchHudController = null!;
    private PauseMenuController _pauseMenuController = null!;

    public override void _Ready()
    {
        PanelContainer sessionPanel = GetNode<PanelContainer>("CanvasLayer/SessionPanel");
        LineEdit addressInput = GetNode<LineEdit>("CanvasLayer/SessionPanel/Layout/AddressInput");
        Label sessionStatus = GetNode<Label>("CanvasLayer/SessionPanel/Layout/SessionStatus");
        Button hostButton = GetNode<Button>("CanvasLayer/SessionPanel/Layout/HostButton");
        Button joinButton = GetNode<Button>("CanvasLayer/SessionPanel/Layout/JoinButton");
        Button disconnectButton = GetNode<Button>("CanvasLayer/SessionPanel/Layout/DisconnectButton");
        OptionButton joinRoleOption = GetNode<OptionButton>("CanvasLayer/SessionPanel/Layout/JoinRoleOption");

        PanelContainer matchHudPanel = GetNode<PanelContainer>("CanvasLayer/MatchHud");
        Label matchHealthLabel = GetNode<Label>("CanvasLayer/MatchHud/Layout/HealthLabel");
        Label matchMoneyLabel = GetNode<Label>("CanvasLayer/MatchHud/Layout/MoneyLabel");
        PanelContainer inventoryBar = GetNode<PanelContainer>("CanvasLayer/InventoryBar");
        Label inventoryLabel = GetNode<Label>("CanvasLayer/InventoryBar/ItemsLabel");

        ColorRect escapeBackdrop = GetNode<ColorRect>("CanvasLayer/EscapeBackdrop");
        PanelContainer escapeMenuPanel = GetNode<PanelContainer>("CanvasLayer/EscapeMenu");
        Button resumeButton = GetNode<Button>("CanvasLayer/EscapeMenu/Layout/ResumeButton");
        HBoxContainer spectatorMenuControls =
            GetNode<HBoxContainer>("CanvasLayer/EscapeMenu/Layout/SpectatorControls");
        Button previousSpectatorMenuButton =
            GetNode<Button>("CanvasLayer/EscapeMenu/Layout/SpectatorControls/PreviousButton");
        Button nextSpectatorMenuButton =
            GetNode<Button>("CanvasLayer/EscapeMenu/Layout/SpectatorControls/NextButton");
        Button endMatchButton = GetNode<Button>("CanvasLayer/EscapeMenu/Layout/EndMatchButton");
        Button leaveRoomButton = GetNode<Button>("CanvasLayer/EscapeMenu/Layout/LeaveRoomButton");

        matchHudPanel.Visible = false;
        inventoryBar.Visible = false;
        escapeBackdrop.Visible = false;
        escapeMenuPanel.Visible = false;

        PackedScene? characterScene = GD.Load<PackedScene>(CharacterScenePath);
        if (characterScene is null)
        {
            hostButton.Disabled = true;
            joinButton.Disabled = true;
            joinRoleOption.Disabled = true;
            addressInput.Editable = false;
            disconnectButton.Disabled = true;
            sessionStatus.Text = $"Unavailable: could not load Character scene {CharacterScenePath}.";
            GD.PushError($"Could not load Character scene: {CharacterScenePath}");
            return;
        }

        MultiplayerSpawner characterSpawner = GetNode<MultiplayerSpawner>("CharacterSpawner");
        Node2D arenaRoot = GetNode<Node2D>("TestArena");
        VisionMapSettings? visionMapSettings = arenaRoot.GetNodeOrNull<VisionMapSettings>("VisionSettings");
        Node2D spawnedCharacters = GetNode<Node2D>("TestArena/SpawnedCharacters");

        _characterManager = GetNode<MatchCharacterManager>("MatchCharacterManager");
        _combatNetwork = GetNode<CombatNetwork>("CombatNetwork");
        _matchEconomyNetwork = GetNode<MatchEconomyNetwork>("MatchEconomyNetwork");
        _roomLobby = GetNode<RoomLobby>("RoomLobby");
        _gameState = GetNode<GameState>("GameState");
        _roundController = GetNode<RoundController>("RoundController");
        _matchController = GetNode<MatchController>("MatchController");
        _networkConnection = GetNode<NetworkConnection>("NetworkConnection");
        _movementNetwork = GetNode<CharacterMovementNetwork>("CharacterMovementNetwork");
        _bombNetwork = GetNode<BombNetwork>("BombNetwork");
        _inventoryNetwork = GetNode<CharacterInventoryNetwork>("CharacterInventoryNetwork");
        _bombModeController = GetNode<BombModeController>("BombModeController");
        _localVisionAdapter = GetNode<LocalVisionAdapter>("LocalVision");
        _hostPlayerVisibility = GetNode<HostPlayerVisibilityCoordinator>("HostPlayerVisibility");

        _matchEconomyNetwork.Initialize(_matchController);
        _roundController.Initialize(
            _gameState,
            GetNode<StaticBody2D>("TestArena/TeamABarrier"),
            GetNode<StaticBody2D>("TestArena/TeamBBarrier"));
        _roomLobby.Initialize(MaximumPlayersPerTeam, MaximumPlayersPerTeam);

        Marker2D[] teamASpawnPoints = new Marker2D[MaximumPlayersPerTeam];
        Marker2D[] teamBSpawnPoints = new Marker2D[MaximumPlayersPerTeam];
        for (int slot = 0; slot < MaximumPlayersPerTeam; slot++)
        {
            teamASpawnPoints[slot] = GetNode<Marker2D>(
                $"TestArena/SpawnPoints/TeamA/Spawn{slot + 1}");
            teamBSpawnPoints[slot] = GetNode<Marker2D>(
                $"TestArena/SpawnPoints/TeamB/Spawn{slot + 1}");
        }

        Vector2 ResolveSpawnPosition(int teamId, int slot)
        {
            int spawnSide = _matchController.GetSpawnSide(teamId);
            Marker2D[] spawnPoints = spawnSide == 0 ? teamASpawnPoints : teamBSpawnPoints;
            return spawnPoints[slot].Position;
        }

        _characterManager.Initialize(
            characterScene,
            characterSpawner,
            spawnedCharacters,
            MaximumPlayersPerTeam);
        _combatNetwork.Initialize(
            _networkConnection,
            _characterManager.ResolveCharacter,
            character => _characterManager.TryGetMatchPlayerId(character, out int matchPlayerId)
                ? matchPlayerId
                : null);
        _inventoryNetwork.Initialize(_networkConnection, _characterManager);
        _movementNetwork.Initialize(_networkConnection, _characterManager.ResolveCharacter);

        List<BombSiteArea> bombSites = new();
        foreach (Node child in GetNode<Node2D>("TestArena/BombSites").GetChildren())
        {
            if (child is BombSiteArea site)
            {
                bombSites.Add(site);
            }
        }

        _bombComposition = new BombComposition(
            _bombModeController,
            _bombNetwork,
            _characterManager,
            _matchController,
            _roundController,
            _networkConnection,
            _roomLobby);
        if (!_bombComposition.Initialize(
            bombSites,
            GetNodeOrNull<Marker2D>("TestArena/BombSpawnPoint"),
            GetNode<BombWorldObject>("TestArena/BombWorldObject"),
            _matchController,
            _roundController,
            out string bombMapError))
        {
            GD.PushError(
                $"[Bomb] TestArena has invalid Bomb Sites or is missing BombSpawnPoint; Match start will be rejected. {bombMapError}");
        }

        _roomPlayerIntegration = new RoomPlayerIntegrationController(
            _roomLobby,
            _networkConnection,
            _matchController,
            _roundController,
            _characterManager,
            _bombModeController,
            _bombNetwork,
            _matchEconomyNetwork,
            _combatNetwork,
            _hostPlayerVisibility);
        _roomMatchIntegration = new RoomMatchIntegrationController(
            _roomLobby,
            _networkConnection,
            _matchController,
            _roundController,
            _characterManager,
            _bombModeController,
            _bombNetwork,
            _inventoryNetwork,
            _matchEconomyNetwork,
            _combatNetwork,
            _localVisionAdapter,
            _hostPlayerVisibility,
            arenaRoot,
            visionMapSettings,
            ResolveSpawnPosition,
            _roomPlayerIntegration.IsCharacterEliminatedForPresentation);
        _roomSpectatorIntegration = new RoomSpectatorIntegrationController(
            this,
            _roomLobby,
            _networkConnection,
            _characterManager,
            _hostPlayerVisibility,
            _roomPlayerIntegration.IsCharacterEliminatedForPresentation);
        _roomLobby.SetEliminationPresentationResolver(
            _roomPlayerIntegration.IsCharacterEliminatedForPresentation);
        _roomPlayerIntegration.Attach();
        _roomMatchIntegration.Attach();
        _roomSpectatorIntegration.Attach();

        _bombComposition.Attach();

        _matchRoundIntegration = new MatchRoundIntegrationController(
            _roundController,
            _networkConnection,
            _roomLobby,
            _matchController,
            _characterManager,
            _bombComposition,
            _roomSpectatorIntegration,
            ResolveSpawnPosition);
        _matchRoundIntegration.Attach();

        _matchRoundResultCoordinator = new MatchRoundResultCoordinator(
            _roundController,
            _networkConnection,
            _matchController,
            _roomLobby,
            _matchEconomyNetwork);
        _matchRoundResultCoordinator.Attach();

        _matchEliminationIntegration = new MatchEliminationIntegrationController(
            _characterManager,
            _networkConnection,
            _roomLobby,
            _roundController,
            _bombModeController);
        _matchEliminationIntegration.Attach();

        _matchKillRewardIntegration = new MatchKillRewardIntegration(
            _characterManager,
            _networkConnection,
            _roomLobby,
            _roundController,
            _matchController);
        _matchKillRewardIntegration.Attach();

        _sessionUiController = new SessionUiController(
            _networkConnection,
            _roomLobby,
            _characterManager,
            ServerPort,
            MaxRemoteClients,
            sessionPanel,
            addressInput,
            sessionStatus,
            hostButton,
            joinButton,
            disconnectButton,
            joinRoleOption);
        _sessionUiController.DisconnectRequested += OnSessionExitRequested;

        _matchHudController = new MatchHudController(
            _roomLobby,
            _characterManager,
            _matchEconomyNetwork,
            matchHudPanel,
            matchHealthLabel,
            matchMoneyLabel,
            inventoryBar,
            inventoryLabel);

        _pauseMenuController = new PauseMenuController(
            _roomLobby,
            _networkConnection,
            _characterManager,
            _roomSpectatorIntegration,
            escapeBackdrop,
            escapeMenuPanel,
            resumeButton,
            spectatorMenuControls,
            previousSpectatorMenuButton,
            nextSpectatorMenuButton,
            endMatchButton,
            leaveRoomButton);
        _pauseMenuController.LeaveRoomRequested += OnSessionExitRequested;

        // Direct, one-hop composition wiring for requests handled by their owning adapters.
        _characterManager.CharacterChanged += _roomLobby.RefreshPresentation;
        _characterManager.CharacterChanged += _roomSpectatorIntegration.Refresh;
        _characterManager.PlayerCameraActiveChanged += OnPlayerCameraActiveChanged;
        _characterManager.PlayerInputUpdated += _movementNetwork.SubmitInput;
        _characterManager.PlayerShotRequested += _combatNetwork.HandleLocalShotRequest;
        _characterManager.PlayerMeleeAttackRequested += _combatNetwork.HandleLocalMeleeAttackRequest;
        _characterManager.CharacterInventoryItemSelectionRequested += _inventoryNetwork.SubmitSelection;

        _roomLobby.MatchActiveChanged += _roomSpectatorIntegration.SetMatchActive;
        _roomLobby.RoomChanged += _roomMatchIntegration.HandleRoomChanged;
        _roomLobby.RoomChanged += _roomSpectatorIntegration.Refresh;
        _networkConnection.PeerDisconnected += OnPeerDisconnected;
        _networkConnection.ConnectionLost += OnConnectionLost;

        // Attach UI listeners after direct Character/Room wiring so event order matches
        // the former Main workflow: Room/spectator refresh, Session status, HUD, then pause input.
        _sessionUiController.Attach();
        _matchHudController.Attach();
        _pauseMenuController.Attach();

        _sessionUiController.RefreshSessionControls();
        _sessionUiController.SetStatus("Not connected.");
    }

    public override void _ExitTree()
    {
        if (_characterManager is not null)
        {
            if (_roomLobby is not null)
            {
                _characterManager.CharacterChanged -= _roomLobby.RefreshPresentation;
            }

            if (_roomSpectatorIntegration is not null)
            {
                _characterManager.CharacterChanged -= _roomSpectatorIntegration.Refresh;
            }

            _characterManager.PlayerCameraActiveChanged -= OnPlayerCameraActiveChanged;
            if (_movementNetwork is not null)
            {
                _characterManager.PlayerInputUpdated -= _movementNetwork.SubmitInput;
            }

            if (_combatNetwork is not null)
            {
                _characterManager.PlayerShotRequested -= _combatNetwork.HandleLocalShotRequest;
                _characterManager.PlayerMeleeAttackRequested -= _combatNetwork.HandleLocalMeleeAttackRequest;
            }

            if (_inventoryNetwork is not null)
            {
                _characterManager.CharacterInventoryItemSelectionRequested -= _inventoryNetwork.SubmitSelection;
            }
        }

        if (_roomLobby is not null)
        {
            if (_roomSpectatorIntegration is not null)
            {
                _roomLobby.MatchActiveChanged -= _roomSpectatorIntegration.SetMatchActive;
                _roomLobby.RoomChanged -= _roomSpectatorIntegration.Refresh;
            }

            if (_roomMatchIntegration is not null)
            {
                _roomLobby.RoomChanged -= _roomMatchIntegration.HandleRoomChanged;
            }
        }

        if (_networkConnection is not null)
        {
            _networkConnection.PeerDisconnected -= OnPeerDisconnected;
            _networkConnection.ConnectionLost -= OnConnectionLost;
        }

        if (_sessionUiController is not null)
        {
            _sessionUiController.DisconnectRequested -= OnSessionExitRequested;
            _sessionUiController.Dispose();
        }

        if (_pauseMenuController is not null)
        {
            _pauseMenuController.LeaveRoomRequested -= OnSessionExitRequested;
            _pauseMenuController.Dispose();
        }

        _matchHudController?.Dispose();
        _matchKillRewardIntegration?.Dispose();
        _matchEliminationIntegration?.Dispose();
        _matchRoundResultCoordinator?.Dispose();
        _matchRoundIntegration?.Dispose();
        _bombComposition?.Dispose();
        _roomSpectatorIntegration?.Dispose();
        _roomMatchIntegration?.Dispose();
        _roomPlayerIntegration?.Dispose();

        ResetLocalSession();
        _networkConnection?.Disconnect();
    }

    public override void _UnhandledInput(InputEvent inputEvent)
    {
        if (_pauseMenuController?.HandleUnhandledInput(inputEvent) == true)
        {
            GetViewport().SetInputAsHandled();
        }
    }

    [Rpc(
        MultiplayerApi.RpcMode.AnyPeer,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestSpectatorTarget(int targetPeerId)
    {
        _roomSpectatorIntegration?.HandleTargetRequest(
            (int)Multiplayer.GetRemoteSenderId(),
            targetPeerId);
    }

    private void OnPlayerCameraActiveChanged(CharacterController character, bool isActive)
    {
        _localVisionAdapter.SetObserver(character.Aim, character, isActive);
    }

    private void OnPeerDisconnected(long peerId)
    {
        _roomPlayerIntegration.HandlePeerDisconnected((int)peerId);
        _sessionUiController.RefreshSessionStatus();
    }

    private void OnConnectionLost(string reason)
    {
        ResetLocalSession(preserveResumeToken: true);
        _sessionUiController?.SetStatus(reason);
    }

    private void OnSessionExitRequested()
    {
        CloseSession("Disconnected.");
    }

    private void CloseSession(string status)
    {
        _pauseMenuController?.CloseMenu();
        _sessionUiController?.CloseJoinForm();
        ResetLocalSession(preserveResumeToken: _roomLobby.IsMatchActive);
        _networkConnection.Disconnect();
        _sessionUiController?.RefreshSessionControls();
        _sessionUiController?.SetStatus(status);
    }

    private void ResetLocalSession(bool preserveResumeToken = false)
    {
        RunCleanupStep("BombModeController.ResetSession", () => _bombModeController?.ResetSession());
        RunCleanupStep("BombNetwork.ResetSession", () => _bombNetwork?.ResetSession());
        RunCleanupStep("CharacterInventoryNetwork.ResetSession", () => _inventoryNetwork?.ResetSession());
        RunCleanupStep("MatchEconomyNetwork.ResetSession", () => _matchEconomyNetwork?.ResetSession());
        RunCleanupStep("HostPlayerVisibilityCoordinator.Clear", () => _hostPlayerVisibility?.Clear());
        RunCleanupStep("LocalVisionAdapter.ClearObserver", () => _localVisionAdapter?.ClearObserver());
        RunCleanupStep("MatchCharacterManager.ReleaseAllCharacters", () => _characterManager?.ReleaseAllCharacters());
        RunCleanupStep("RoomLobby.ResetSession", () => _roomLobby?.ResetSession(preserveResumeToken));
        RunCleanupStep("RoundController.ResetSession", () => _roundController?.ResetSession());
        RunCleanupStep("CombatNetwork.ResetSession", () => _combatNetwork?.ResetSession());
        RunCleanupStep("MatchController.ResetSession", () => _matchController?.ResetSession());
    }

    private static void RunCleanupStep(string operation, Action cleanup)
    {
        try
        {
            cleanup();
        }
        catch (Exception exception)
        {
            GD.PushWarning(
                $"Session cleanup step '{operation}' failed; continuing teardown. {exception}");
        }
    }
}