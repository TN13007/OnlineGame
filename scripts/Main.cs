using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Composes the room, round, combat, connection and Player lifecycles.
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
    private Node2D _arenaRoot = null!;
    private VisionMapSettings? _visionMapSettings;
    private LocalVisionAdapter _localVisionAdapter = null!;
    private HostPlayerVisibilityCoordinator _hostPlayerVisibility = null!;
    private RoomPlayerIntegrationController _roomPlayerIntegration = null!;
    private RoomMatchIntegrationController _roomMatchIntegration = null!;
    private RoomSpectatorIntegrationController _roomSpectatorIntegration = null!;
    private Marker2D[] _teamASpawnPoints = new Marker2D[MaximumPlayersPerTeam];
    private Marker2D[] _teamBSpawnPoints = new Marker2D[MaximumPlayersPerTeam];

    private PanelContainer _sessionPanel = null!;
    private LineEdit _addressInput = null!;
    private Label _sessionStatus = null!;
    private Button _hostButton = null!;
    private Button _joinButton = null!;
    private Button _disconnectButton = null!;
    private OptionButton _joinRoleOption = null!;
    private PanelContainer _matchHudPanel = null!;
    private Label _matchHealthLabel = null!;
    private Label _matchMoneyLabel = null!;
    private PanelContainer _inventoryBar = null!;
    private Label _inventoryLabel = null!;
    private ColorRect _escapeBackdrop = null!;
    private PanelContainer _escapeMenuPanel = null!;
    private Button _resumeButton = null!;
    private HBoxContainer _spectatorMenuControls = null!;
    private Button _previousSpectatorMenuButton = null!;
    private Button _nextSpectatorMenuButton = null!;
    private Button _endMatchButton = null!;
    private Button _leaveRoomButton = null!;
    private CharacterController? _localHudCharacter;
    private CharacterHealth? _localCharacterHealth;
    private bool _isJoinFormOpen;
    private bool _escapeMenuOpen;

    public override void _Ready()
    {
        _sessionPanel = GetNode<PanelContainer>("CanvasLayer/SessionPanel");
        _addressInput = GetNode<LineEdit>("CanvasLayer/SessionPanel/Layout/AddressInput");
        _sessionStatus = GetNode<Label>("CanvasLayer/SessionPanel/Layout/SessionStatus");
        _hostButton = GetNode<Button>("CanvasLayer/SessionPanel/Layout/HostButton");
        _joinButton = GetNode<Button>("CanvasLayer/SessionPanel/Layout/JoinButton");
        _disconnectButton = GetNode<Button>("CanvasLayer/SessionPanel/Layout/DisconnectButton");
        _joinRoleOption = GetNode<OptionButton>("CanvasLayer/SessionPanel/Layout/JoinRoleOption");
        _matchHudPanel = GetNode<PanelContainer>("CanvasLayer/MatchHud");
        _matchHealthLabel = GetNode<Label>("CanvasLayer/MatchHud/Layout/HealthLabel");
        _matchMoneyLabel = GetNode<Label>("CanvasLayer/MatchHud/Layout/MoneyLabel");
        _inventoryBar = GetNode<PanelContainer>("CanvasLayer/InventoryBar");
        _inventoryLabel = GetNode<Label>("CanvasLayer/InventoryBar/ItemsLabel");
        _escapeBackdrop = GetNode<ColorRect>("CanvasLayer/EscapeBackdrop");
        _escapeMenuPanel = GetNode<PanelContainer>("CanvasLayer/EscapeMenu");
        _resumeButton = GetNode<Button>("CanvasLayer/EscapeMenu/Layout/ResumeButton");
        _spectatorMenuControls = GetNode<HBoxContainer>("CanvasLayer/EscapeMenu/Layout/SpectatorControls");
        _previousSpectatorMenuButton = GetNode<Button>("CanvasLayer/EscapeMenu/Layout/SpectatorControls/PreviousButton");
        _nextSpectatorMenuButton = GetNode<Button>("CanvasLayer/EscapeMenu/Layout/SpectatorControls/NextButton");
        _endMatchButton = GetNode<Button>("CanvasLayer/EscapeMenu/Layout/EndMatchButton");
        _leaveRoomButton = GetNode<Button>("CanvasLayer/EscapeMenu/Layout/LeaveRoomButton");

        _matchHudPanel.Visible = false;
        _escapeBackdrop.Visible = false;
        _escapeMenuPanel.Visible = false;

        PackedScene? characterScene = GD.Load<PackedScene>(CharacterScenePath);
        if (characterScene is null)
        {
            _hostButton.Disabled = true;
            _joinButton.Disabled = true;
            _joinRoleOption.Disabled = true;
            _addressInput.Editable = false;
            _disconnectButton.Disabled = true;
            SetStatus($"Unavailable: could not load Character scene {CharacterScenePath}.");
            GD.PushError($"Could not load Character scene: {CharacterScenePath}");
            return;
        }

        MultiplayerSpawner characterSpawner = GetNode<MultiplayerSpawner>("CharacterSpawner");
        _arenaRoot = GetNode<Node2D>("TestArena");
        _visionMapSettings = _arenaRoot.GetNodeOrNull<VisionMapSettings>("VisionSettings");
        _localVisionAdapter = GetNode<LocalVisionAdapter>("LocalVision");
        _hostPlayerVisibility = GetNode<HostPlayerVisibilityCoordinator>("HostPlayerVisibility");
        Node2D spawnedCharacters = GetNode<Node2D>("TestArena/SpawnedCharacters");
        _characterManager = GetNode<MatchCharacterManager>("MatchCharacterManager");
        _combatNetwork = GetNode<CombatNetwork>("CombatNetwork");
        _matchEconomyNetwork = GetNode<MatchEconomyNetwork>("MatchEconomyNetwork");
        _roomLobby = GetNode<RoomLobby>("RoomLobby");
        _gameState = GetNode<GameState>("GameState");
        _roundController = GetNode<RoundController>("RoundController");
        _matchController = GetNode<MatchController>("MatchController");
        _matchEconomyNetwork.Initialize(_matchController);
        _networkConnection = GetNode<NetworkConnection>("NetworkConnection");
        _movementNetwork = GetNode<CharacterMovementNetwork>("CharacterMovementNetwork");
        _bombNetwork = GetNode<BombNetwork>("BombNetwork");
        _inventoryNetwork = GetNode<CharacterInventoryNetwork>("CharacterInventoryNetwork");
        _bombModeController = GetNode<BombModeController>("BombModeController");
        _roundController.Initialize(
            _gameState,
            GetNode<StaticBody2D>("TestArena/TeamABarrier"),
            GetNode<StaticBody2D>("TestArena/TeamBBarrier"));
        _roundController.PhaseChanged += OnRoundPhaseChanged;
        _roundController.RoundResultCommitted += OnRoundResolved;
        _roomLobby.Initialize(_teamASpawnPoints.Length, _teamBSpawnPoints.Length);

        for (int slot = 0; slot < MaximumPlayersPerTeam; slot++)
        {
            _teamASpawnPoints[slot] = GetNode<Marker2D>(
                $"TestArena/SpawnPoints/TeamA/Spawn{slot + 1}");
            _teamBSpawnPoints[slot] = GetNode<Marker2D>(
                $"TestArena/SpawnPoints/TeamB/Spawn{slot + 1}");
        }

        _characterManager.Initialize(characterScene, characterSpawner, spawnedCharacters, MaximumPlayersPerTeam);
        _characterManager.CharacterChanged += OnCharacterChanged;
        _characterManager.PlayerCameraActiveChanged += OnPlayerCameraActiveChanged;
        _characterManager.PlayerInputUpdated += OnPlayerInputUpdated;
        _characterManager.PlayerShotRequested += OnPlayerShotRequested;
        _characterManager.PlayerMeleeAttackRequested += OnPlayerMeleeAttackRequested;
        _characterManager.PlayerInteractUpdated += OnPlayerInteractUpdated;
        _characterManager.CharacterInventoryItemSelectionRequested += OnCharacterInventoryItemSelectionRequested;
        _characterManager.CharacterInventoryChanged += OnCharacterInventoryChanged;
        _characterManager.PlayerDropItemRequested += OnPlayerDropItemRequested;
        _characterManager.CharacterEliminated += OnCharacterEliminated;
        _characterManager.CharacterKilled += OnCharacterKilled;
        _combatNetwork.Initialize(
            _characterManager.ResolveCharacter,
            character => _characterManager.TryGetMatchPlayerId(character, out int matchPlayerId)
                ? matchPlayerId
                : null);
        _inventoryNetwork.Initialize(_characterManager);
        _movementNetwork.Initialize(_characterManager.ResolveCharacter);

        List<BombSiteArea> bombSites = new();
        foreach (Node child in GetNode<Node2D>("TestArena/BombSites").GetChildren())
        {
            if (child is BombSiteArea site)
            {
                bombSites.Add(site);
            }
        }

        bool bombMapValid = _bombModeController.Initialize(
            _matchController,
            _roundController,
            _characterManager,
            bombSites,
            GetNodeOrNull<Marker2D>("TestArena/BombSpawnPoint"),
            GetNode<BombWorldObject>("TestArena/BombWorldObject"));
        if (!bombMapValid)
        {
            GD.PushError("[Bomb] TestArena has invalid Bomb Sites or is missing BombSpawnPoint; Match start will be rejected.");
        }

        _bombNetwork.Initialize(_characterManager, _matchController, _bombModeController);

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
            _roomLobby, _networkConnection, _matchController, _roundController, _characterManager,
            _bombModeController, _bombNetwork, _inventoryNetwork, _matchEconomyNetwork, _combatNetwork,
            _localVisionAdapter, _hostPlayerVisibility, _arenaRoot, _visionMapSettings,
            (team, slot) => GetSpawnPoint(team, slot).Position,
            _roomPlayerIntegration.IsCharacterEliminatedForPresentation);
        _roomSpectatorIntegration = new RoomSpectatorIntegrationController(
            this, _roomLobby, _networkConnection, _characterManager, _hostPlayerVisibility,
            _roomPlayerIntegration.IsCharacterEliminatedForPresentation);
        _roomLobby.SetEliminationPresentationResolver(_roomPlayerIntegration.IsCharacterEliminatedForPresentation);
        _roomPlayerIntegration.Attach();
        _roomMatchIntegration.Attach();
        _roomSpectatorIntegration.Attach();

        _bombModeController.SnapshotReady += _bombNetwork.BroadcastSnapshot;
        _bombModeController.SuccessfulActionCompleted += OnBombActionCompleted;
        _matchEconomyNetwork.LocalBalanceChanged += OnLocalBalanceChanged;

        _hostButton.Pressed += OnHostPressed;
        _joinButton.Pressed += OnJoinPressed;
        _disconnectButton.Pressed += OnDisconnectPressed;
        _resumeButton.Pressed += OnResumePressed;
        _previousSpectatorMenuButton.Pressed += OnPreviousSpectatorMenuPressed;
        _nextSpectatorMenuButton.Pressed += OnNextSpectatorMenuPressed;
        _endMatchButton.Pressed += OnEndMatchPressed;
        _leaveRoomButton.Pressed += OnLeaveRoomPressed;
        _roomLobby.MatchActiveChanged += OnMatchActiveChanged;
        _networkConnection.StateChanged += OnConnectionStateChanged;
        _networkConnection.StatusChanged += OnConnectionStatusChanged;
        _networkConnection.PeerConnected += OnPeerConnected;
        _networkConnection.PeerDisconnected += OnPeerDisconnected;
        _networkConnection.ConnectedToServer += OnConnectedToServer;
        _networkConnection.ConnectionLost += OnConnectionLost;
        _roomLobby.RoomChanged += OnRoomChanged;

        SetSessionControls(false);
        SetStatus("Not connected.");
    }

    public override void _UnhandledInput(InputEvent @event)
    {
        if (_roomLobby is null
            || !_roomLobby.IsMatchActive
            || @event is not InputEventKey keyEvent
            || !keyEvent.Pressed
            || keyEvent.Echo
            || keyEvent.Keycode != Key.Escape)
        {
            return;
        }

        SetEscapeMenuOpen(!_escapeMenuOpen);
        GetViewport().SetInputAsHandled();
    }

    public override void _ExitTree()
    {
        _roomSpectatorIntegration?.Dispose();
        _roomMatchIntegration?.Dispose();
        _roomPlayerIntegration?.Dispose();
        if (_hostButton is not null)
        {
            _hostButton.Pressed -= OnHostPressed;
            _joinButton.Pressed -= OnJoinPressed;
            _disconnectButton.Pressed -= OnDisconnectPressed;
            _resumeButton.Pressed -= OnResumePressed;
            _previousSpectatorMenuButton.Pressed -= OnPreviousSpectatorMenuPressed;
            _nextSpectatorMenuButton.Pressed -= OnNextSpectatorMenuPressed;
            _endMatchButton.Pressed -= OnEndMatchPressed;
            _leaveRoomButton.Pressed -= OnLeaveRoomPressed;
        }

        if (_localCharacterHealth is not null && GodotObject.IsInstanceValid(_localCharacterHealth))
        {
            _localCharacterHealth.HealthValueChanged -= OnLocalHudHealthChanged;
        }

        if (_roundController is not null)
        {
            _roundController.PhaseChanged -= OnRoundPhaseChanged;
            _roundController.RoundResultCommitted -= OnRoundResolved;
        }

        if (_characterManager is not null)
        {
            _characterManager.CharacterChanged -= OnCharacterChanged;
            _characterManager.PlayerCameraActiveChanged -= OnPlayerCameraActiveChanged;
            _characterManager.PlayerInputUpdated -= OnPlayerInputUpdated;
            _characterManager.PlayerShotRequested -= OnPlayerShotRequested;
            _characterManager.PlayerMeleeAttackRequested -= OnPlayerMeleeAttackRequested;
            _characterManager.PlayerInteractUpdated -= OnPlayerInteractUpdated;
            _characterManager.CharacterInventoryItemSelectionRequested -= OnCharacterInventoryItemSelectionRequested;
            _characterManager.CharacterInventoryChanged -= OnCharacterInventoryChanged;
            _characterManager.PlayerDropItemRequested -= OnPlayerDropItemRequested;
            _characterManager.CharacterEliminated -= OnCharacterEliminated;
            _characterManager.CharacterKilled -= OnCharacterKilled;
        }

        if (_roomLobby is not null)
        {
            _roomLobby.MatchActiveChanged -= OnMatchActiveChanged;
            _roomLobby.RoomChanged -= OnRoomChanged;
        }

        if (_bombModeController is not null)
        {
            _bombModeController.SnapshotReady -= _bombNetwork.BroadcastSnapshot;
            _bombModeController.SuccessfulActionCompleted -= OnBombActionCompleted;
        }

        if (_matchEconomyNetwork is not null)
        {
            _matchEconomyNetwork.LocalBalanceChanged -= OnLocalBalanceChanged;
        }

        ResetLocalSession();

        if (_networkConnection is not null)
        {
            _networkConnection.StateChanged -= OnConnectionStateChanged;
            _networkConnection.StatusChanged -= OnConnectionStatusChanged;
            _networkConnection.PeerConnected -= OnPeerConnected;
            _networkConnection.PeerDisconnected -= OnPeerDisconnected;
            _networkConnection.ConnectedToServer -= OnConnectedToServer;
            _networkConnection.ConnectionLost -= OnConnectionLost;
            _networkConnection.Disconnect();
        }
    }

    private void OnHostPressed()
    {
        _isJoinFormOpen = false;
        if (!_networkConnection.StartHost(ServerPort, MaxRemoteClients, out Error error))
        {
            SetStatus($"Could not host: {error}");
            return;
        }

        _roomLobby.CreateHostRoom(Multiplayer.GetUniqueId());
        UpdateSessionStatus();
    }

    private void OnJoinPressed()
    {
        if (_networkConnection.State != NetworkConnection.ConnectionState.Disconnected)
        {
            return;
        }

        if (!_isJoinFormOpen)
        {
            _isJoinFormOpen = true;
            SetSessionControls(false);
            SetStatus("Enter host IP and role.");
            _addressInput.GrabFocus();
            return;
        }

        string address = _addressInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(address))
        {
            SetStatus("Enter the host IP.");
            _addressInput.GrabFocus();
            return;
        }

        if (!_networkConnection.StartClient(address, ServerPort))
        {
            SetStatus("Could not start the connection.");
        }
    }

    private void OnDisconnectPressed()
    {
        if (_networkConnection.State == NetworkConnection.ConnectionState.Disconnected
            && _isJoinFormOpen)
        {
            _isJoinFormOpen = false;
            SetSessionControls(false);
            SetStatus("Not connected.");
            return;
        }

        CloseSession("Disconnected.");
    }

    private void OnPeerConnected(long peerId)
    {
        if (!_networkConnection.IsServer)
        {
            return;
        }

        // A peer is not a room participant until the server accepts its role request.
        UpdateSessionStatus();
    }

    private void OnPeerDisconnected(long peerId)
    {
        _roomPlayerIntegration.HandlePeerDisconnected((int)peerId);
        UpdateSessionStatus();
    }

    private void OnConnectedToServer()
    {
        if (!_networkConnection.IsConnectionEstablished)
        {
            return;
        }

        string requestedRole = _joinRoleOption.Selected == 1
            ? RoomRoles.Spectator
            : RoomRoles.Player;
        _roomLobby.JoinRoom(requestedRole);
        SetStatus($"Connected as peer {Multiplayer.GetUniqueId()}. Requesting room access...");
    }

    private void OnConnectionLost(string reason)
    {

        ResetLocalSession(preserveResumeToken: true);
        SetStatus(reason);
    }

    private void OnConnectionStateChanged(NetworkConnection.ConnectionState state)
    {
        SetSessionControls(
            state is not NetworkConnection.ConnectionState.Disconnected
                and not NetworkConnection.ConnectionState.Stopping);
    }

    private void OnConnectionStatusChanged(string message)
    {
        SetStatus(message);
    }

    private void OnCharacterChanged()
    {
        _roomLobby?.RefreshPresentation();
        RefreshSpectatorCamera();
        UpdateSessionStatus();
        RefreshMatchHud();

        if (_escapeMenuOpen)
        {
            SetLocalGameplayInputSuspended(true);
        }
    }

    private void OnCharacterKilled(int victimMatchPlayerId, DamageInfo damageInfo)
    {
        if (!_networkConnection.IsServer
            || !_roomLobby.IsMatchActive
            || _roundController.CurrentPhase != GameState.RoundPhase.Combat
            || _matchController.Economy is not MatchEconomyRuntime economy
            || economy.ActiveRoundIndex is not int roundIndex)
        {
            return;
        }

        economy.TryRecordKillReward(
            roundIndex,
            damageInfo.SourceMatchPlayerId,
            victimMatchPlayerId,
            damageInfo.SourceItemId);
    }

    private void OnCharacterEliminated(int matchPlayerId, CharacterController character)
    {
        if (!_networkConnection.IsServer || !_roomLobby.IsMatchActive)
        {
            return;
        }

        _bombModeController.NotifyParticipantUnavailable(matchPlayerId, character.GlobalPosition);
        if (_roundController.TryMarkEliminated(matchPlayerId))
        {
            _roomLobby.RefreshEliminationPresentation();
        }
    }

    private void OnPlayerInputUpdated(
        CharacterController character,
        Vector2 localDirection,
        float targetRotation)
    {
        if (!_networkConnection.IsConnectionEstablished || !character.ControlBinding.IsLocalOwner)
        {
            return;
        }

        _movementNetwork.SubmitInput(character, localDirection, targetRotation);
    }

    private void OnPlayerInteractUpdated(CharacterController character, bool isHoldingInteract)
    {
        if (!_networkConnection.IsConnectionEstablished
            || !_roomLobby.IsMatchActive
            || !character.ControlBinding.IsLocalOwner)
        {
            return;
        }

        _bombNetwork.SubmitInteractState(character, isHoldingInteract);
    }

    private void OnCharacterInventoryItemSelectionRequested(CharacterController character, string instanceId)
    {
        if (!_networkConnection.IsConnectionEstablished
            || !_roomLobby.IsMatchActive
            || !character.ControlBinding.IsLocalOwner)
        {
            return;
        }

        _inventoryNetwork.SubmitSelection(character, instanceId);
    }

    private void OnCharacterInventoryChanged(CharacterController character)
    {
        if (character == _localHudCharacter)
        {
            UpdateMatchHud();
        }
    }

    private void OnPlayerDropItemRequested(CharacterController character)
    {
        if (!_networkConnection.IsConnectionEstablished
            || !_roomLobby.IsMatchActive
            || !character.ControlBinding.IsLocalOwner) return;
        _bombNetwork.SubmitDropBomb(character);
    }

    private void OnPlayerCameraActiveChanged(CharacterController character, bool active)
    {
        _localVisionAdapter.SetObserver(character.Aim, character, active);
    }

    private Marker2D GetSpawnPoint(int teamId, int slot)
    {
        int spawnSide = _matchController.GetSpawnSide(teamId);
        return spawnSide == 0 ? _teamASpawnPoints[slot] : _teamBSpawnPoints[slot];
    }

    private void OnRoundPhaseChanged(GameState.RoundPhase phase)
    {
        if (_networkConnection.IsServer
            && _roomLobby.IsMatchActive
            && phase == GameState.RoundPhase.Combat)
        {
            int roundIndex = _matchController.PlayedRounds + 1;
            if (_matchController.Economy is not MatchEconomyRuntime economy
                || !economy.BeginRound(roundIndex))
            {
                AbortActiveMatch(
                    $"[Economy][Host] Could not begin rewards for Round {roundIndex}; aborting Match to prevent an unsettled Round.");
                return;
            }
        }

        if (_roomLobby.IsMatchActive)
        {
            _bombModeController.OnRoundPhaseChanged(phase);
        }

        if (!_networkConnection.IsServer
            || !_roomLobby.IsMatchActive
            || phase != GameState.RoundPhase.Prepare)
        {
            return;
        }

        MatchRoster? roster = _matchController.Roster;
        if (roster is null)
        {
            GD.PushError("[Round][Host] Prepare started without a committed MatchRoster.");
            return;
        }

        List<RoomParticipant> participants = _roomLobby.GetPlayerSnapshot();
        foreach (MatchPlayer matchPlayer in roster.Players)
        {
            if (roster.IsForfeited(matchPlayer.MatchPlayerId)
                || !_matchController.TryGetPeerId(matchPlayer.MatchPlayerId, out int peerId))
            {
                continue;
            }

            RoomParticipant? participant = participants.Find(item => item.PeerId == peerId);
            if (participant is null)
            {
                continue;
            }

            Vector2 spawnPosition = GetSpawnPoint(matchPlayer.Team, matchPlayer.Slot).Position;
            if (!_characterManager.ResetCharacterForRound(
                matchPlayer.MatchPlayerId,
                matchPlayer.Team,
                spawnPosition,
                participant.IsConnected))
            {
                GD.PushError(
                    $"[Round][Host] Prepare could not reset the existing Character for MatchPlayerId {matchPlayer.MatchPlayerId}.");
            }
        }

        _roomLobby.RefreshEliminationPresentation();
        RefreshSpectatorCamera();
    }

    private void OnRoundResolved(RoundResult result)
    {
        if (!_networkConnection.IsServer)
        {
            return;
        }

        if (!_matchController.RecordRoundResult(result))
        {
            AbortActiveMatch(
                $"[Match][Host] MatchRuntime rejected RoundResult {result.RoundIndex}; aborting Match because the Round has already resolved.");
            return;
        }

        if (_matchController.Economy is not MatchEconomyRuntime economy
            || !economy.TrySettleRound(
                result,
                _roundController.GetPayoutEligibleMatchPlayerIds(),
                out MatchEconomySettlement? settlement)
            || settlement is null)
        {
            AbortActiveMatch(
                $"[Economy][Host] Accepted RoundResult {result.RoundIndex} could not be settled exactly once; aborting Match to prevent score/wallet divergence.");
            return;
        }

        _matchEconomyNetwork.PublishAllBalances();
        LogEconomySettlement(settlement);

        string winner = result.WinningTeamId is int winnerTeam
            ? $"Team {winnerTeam + 1}"
            : "Draw";
        GD.Print(
            $"[Match][Host] Team A {_matchController.TeamAScore} - " +
            $"{_matchController.TeamBScore} Team B. Round {result.RoundIndex}: {winner} ({result.Reason}).");

        if (_matchController.IsComplete)
        {
            _roomLobby.RequestMatchEnd();
        }
    }

    private void AbortActiveMatch(string reason)
    {
        GD.PushError(reason);
        if (_roomLobby.IsMatchActive)
        {
            _roomLobby.RequestMatchEnd();
        }
    }

    private static void LogEconomySettlement(MatchEconomySettlement settlement)
    {
        List<string> playerEntries = new();
        foreach (MatchEconomyPlayerSettlement playerSettlement in settlement.Players)
        {
            playerEntries.Add(
                $"P{playerSettlement.MatchPlayerId}/T{playerSettlement.TeamId}: ${playerSettlement.BalanceBefore} -> ${playerSettlement.BalanceAfter} " +
                $"(team +${playerSettlement.TeamPayout}, personal +${playerSettlement.PersonalReward})");
        }

        string winner = settlement.WinningTeamId is int winnerTeam
            ? $"Team {winnerTeam}"
            : "Draw";
        GD.Print(
            $"[Economy][Host] Settled Round {settlement.RoundIndex}; winner={winner}; " +
            $"loss streak A {settlement.TeamALossStreakBefore}->{settlement.TeamALossStreakAfter}, " +
            $"B {settlement.TeamBLossStreakBefore}->{settlement.TeamBLossStreakAfter}; " +
            $"players=[{string.Join("; ", playerEntries)}].");
    }

    private void OnMatchActiveChanged(bool active)
    {
        SetEscapeMenuOpen(false);
        _roomSpectatorIntegration?.SetMatchActive(active);
        RefreshMatchHud();
        SetSessionControls(
            _networkConnection.State is not NetworkConnection.ConnectionState.Disconnected
                and not NetworkConnection.ConnectionState.Stopping);
    }

    private void RefreshSpectatorCamera()
    {
        _roomSpectatorIntegration?.Refresh();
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

    private void OnRoomChanged()
    {
        _roomMatchIntegration.HandleRoomChanged();
        RefreshSpectatorCamera();
        RefreshMatchHud();
        UpdateSessionStatus();
    }

    private void UpdateSessionStatus()
    {
        if (!_networkConnection.IsConnectionEstablished || !_networkConnection.HasPeer)
        {
            return;
        }

        SetStatus(_networkConnection.IsServer ? "Hosting." : "Connected.");
    }

    private void CloseSession(string status)
    {
        SetEscapeMenuOpen(false);
        _isJoinFormOpen = false;
        ResetLocalSession(preserveResumeToken: _roomLobby.IsMatchActive);
        _networkConnection.Disconnect();
        SetSessionControls(false);
        SetStatus(status);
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

        RunCleanupStep(
            "RoomLobby.ResetSession",
            () => _roomLobby?.ResetSession(preserveResumeToken));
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

    private void OnPlayerShotRequested(CharacterController character, long shotId, float aimRotation)
    {
        if (!_networkConnection.IsConnectionEstablished
            || !_networkConnection.HasPeer
            || !_roomLobby.IsMatchActive)
        {
            character.RejectShot(shotId);
            return;
        }

        _combatNetwork.SubmitShot(character, shotId, aimRotation);
    }

    private void OnPlayerMeleeAttackRequested(CharacterController character, long attackId, float aimRotation)
    {
        if (!_networkConnection.IsConnectionEstablished
            || !_networkConnection.HasPeer
            || !_roomLobby.IsMatchActive)
        {
            character.RejectMeleeAttack(attackId);
            return;
        }

        _combatNetwork.SubmitMeleeAttack(character, attackId, aimRotation);
    }

    private void RefreshMatchHud()
    {
        CharacterController? localCharacter = null;
        foreach (CharacterController character in _characterManager.Characters)
        {
            if (character.ControlBinding.IsLocalOwner)
            {
                localCharacter = character;
                break;
            }
        }

        if (_localHudCharacter != localCharacter)
        {
            if (_localHudCharacter is not null && GodotObject.IsInstanceValid(_localHudCharacter))
            {
                _localHudCharacter.SetAvatarHealthLabelVisible(true);
            }

            if (_localCharacterHealth is not null && GodotObject.IsInstanceValid(_localCharacterHealth))
            {
                _localCharacterHealth.HealthValueChanged -= OnLocalHudHealthChanged;
            }

            _localHudCharacter = localCharacter;
            _localHudCharacter?.SetAvatarHealthLabelVisible(false);
            _localCharacterHealth = localCharacter?.GetNodeOrNull<CharacterHealth>("Health");
            if (_localCharacterHealth is not null)
            {
                _localCharacterHealth.HealthValueChanged += OnLocalHudHealthChanged;
            }
        }

        UpdateMatchHud();
    }

    private void OnLocalHudHealthChanged(int currentHealth, int maximumHealth)
    {
        UpdateMatchHud();
    }

    private void OnLocalBalanceChanged()
    {
        UpdateMatchHud();
    }

    private void OnBombActionCompleted(BombObjectiveEvent objectiveEvent, int actorMatchPlayerId)
    {
        if (!_networkConnection.IsServer
            || !_roomLobby.IsMatchActive
            || _roundController.CurrentPhase != GameState.RoundPhase.Combat
            || _matchController.Economy is not MatchEconomyRuntime economy
            || economy.ActiveRoundIndex is not int roundIndex)
        {
            return;
        }

        MatchEconomyAction action = objectiveEvent switch
        {
            BombObjectiveEvent.BombPlanted => MatchEconomyAction.BombPlant,
            BombObjectiveEvent.BombDefused => MatchEconomyAction.BombDefuse,
            _ => (MatchEconomyAction)(-1)
        };

        if (action is not (MatchEconomyAction.BombPlant or MatchEconomyAction.BombDefuse)
            || !economy.TryRecordBombReward(roundIndex, actorMatchPlayerId, action))
        {
            GD.PushError(
                $"[Economy][Host] Could not record successful Bomb action {objectiveEvent} for MatchPlayerId {actorMatchPlayerId} in Round {roundIndex}.");
        }
    }

    private void UpdateMatchHud()
    {
        bool showPlayerHud = _roomLobby.IsMatchActive
            && _localHudCharacter is not null
            && GodotObject.IsInstanceValid(_localHudCharacter);
        bool showHealth = showPlayerHud
            && _localHudCharacter!.IsAlive
            && _localCharacterHealth is not null
            && GodotObject.IsInstanceValid(_localCharacterHealth);

        _matchHudPanel.Visible = showPlayerHud;
        _matchHealthLabel.Visible = showHealth;
        _matchMoneyLabel.Visible = showPlayerHud;
        _inventoryBar.Visible = showHealth;
        if (showPlayerHud)
        {
            if (showHealth)
            {
                _matchHealthLabel.Text =
                    $"HP {_localCharacterHealth!.CurrentHealth}/{_localCharacterHealth.MaximumHealth}";
                _inventoryLabel.Text = _localHudCharacter!.Inventory.GetHudText();
            }

            _matchMoneyLabel.Text = _matchEconomyNetwork.TryGetLocalBalance(out long balance)
                ? $"Cash ${balance:N0}"
                : "Cash —";
        }
    }

    private void SetEscapeMenuOpen(bool isOpen)
    {
        if (isOpen && !_roomLobby.IsMatchActive)
        {
            return;
        }

        _escapeMenuOpen = isOpen;
        _escapeBackdrop.Visible = isOpen;
        _escapeMenuPanel.Visible = isOpen;
        bool canChangeSpectatorTarget = _roomLobby.IsLocalSpectator()
            || _roomLobby.IsLocalEliminatedPlayer();
        bool showSpectatorControls =
            isOpen && canChangeSpectatorTarget && _roomSpectatorIntegration.HasAvailableTargets;
        _spectatorMenuControls.Visible = showSpectatorControls;
        float menuHalfHeight = showSpectatorControls ? 110.0f : 88.0f;
        _escapeMenuPanel.OffsetTop = -menuHalfHeight;
        _escapeMenuPanel.OffsetBottom = menuHalfHeight;
        _endMatchButton.Visible = isOpen && _networkConnection.IsServer;
        SetLocalGameplayInputSuspended(isOpen);

        if (isOpen)
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
            _resumeButton.GrabFocus();
        }
    }

    private void SetLocalGameplayInputSuspended(bool suspended)
    {
        foreach (CharacterController character in _characterManager.Characters)
        {
            character.SetLocalInputSuspended(suspended);
        }
    }

    private void OnResumePressed()
    {
        SetEscapeMenuOpen(false);
    }

    private void OnPreviousSpectatorMenuPressed()
    {
        _roomSpectatorIntegration.ChangeTarget(-1);
    }

    private void OnNextSpectatorMenuPressed()
    {
        _roomSpectatorIntegration.ChangeTarget(1);
    }

    private void OnEndMatchPressed()
    {
        if (!_roomLobby.IsMatchActive || !_networkConnection.IsServer)
        {
            return;
        }

        SetEscapeMenuOpen(false);
        _roomLobby.RequestMatchEnd();
    }

    private void OnLeaveRoomPressed()
    {
        CloseSession("Disconnected.");
    }

    private void SetSessionControls(bool sessionActive)
    {
        _sessionPanel.Visible = !_roomLobby.IsMatchActive;
        bool showJoinForm = !sessionActive && _isJoinFormOpen;

        _addressInput.Visible = showJoinForm;
        _joinRoleOption.Visible = showJoinForm;
        _hostButton.Visible = !sessionActive && !_isJoinFormOpen;
        _joinButton.Visible = !sessionActive;
        _hostButton.Disabled = sessionActive || _isJoinFormOpen;
        _joinButton.Disabled = sessionActive;
        _joinButton.Text = _isJoinFormOpen ? "Connect" : "Join room";
        _joinRoleOption.Disabled = sessionActive;
        _addressInput.Editable = !sessionActive && _isJoinFormOpen;

        _disconnectButton.Visible = sessionActive || _isJoinFormOpen;
        _disconnectButton.Disabled = !sessionActive && !_isJoinFormOpen;
        _disconnectButton.Text = !sessionActive && _isJoinFormOpen
            ? "Back"
            : _networkConnection.State is NetworkConnection.ConnectionState.Connecting or NetworkConnection.ConnectionState.Reconnecting
                ? "Cancel"
                : "Disconnect";

        _sessionPanel.OffsetBottom = sessionActive
            ? 150.0f
            : _isJoinFormOpen
                ? 250.0f
                : 180.0f;
    }

    private void SetStatus(string message)
    {
        _sessionStatus.Text = message;
    }
}
