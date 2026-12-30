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
    private const string PlayerScenePath = "res://scenes/player/player.tscn";

    private MatchAvatarManager _avatarManager = null!;
    private CombatNetwork _combatNetwork = null!;
    private MatchEconomyNetwork _matchEconomyNetwork = null!;
    private RoomLobby _roomLobby = null!;
    private GameState _gameState = null!;
    private RoundController _roundController = null!;
    private MatchController _matchController = null!;
    private NetworkConnection _networkConnection = null!;
    private PlayerMovementNetwork _movementNetwork = null!;
    private BombNetwork _bombNetwork = null!;
    private PlayerInventoryNetwork _inventoryNetwork = null!;
    private BombModeController _bombModeController = null!;
    private Node2D _arenaRoot = null!;
    private VisionMapSettings? _visionMapSettings;
    private LocalVisionAdapter _localVisionAdapter = null!;
    private HostPlayerVisibilityCoordinator _hostPlayerVisibility = null!;
    private int _spectatorTargetPeerId;
    private int _lastSubmittedSpectatorTargetPeerId;
    private bool _lastMatchActiveState;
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
    private PlayerController? _localHudPlayer;
    private PlayerHealth? _localHudHealth;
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

        PackedScene? playerScene = GD.Load<PackedScene>(PlayerScenePath);
        if (playerScene is null)
        {
            _hostButton.Disabled = true;
            _joinButton.Disabled = true;
            _joinRoleOption.Disabled = true;
            _addressInput.Editable = false;
            _disconnectButton.Disabled = true;
            SetStatus($"Unavailable: could not load player scene {PlayerScenePath}.");
            GD.PushError($"Could not load player scene: {PlayerScenePath}");
            return;
        }

        MultiplayerSpawner playerSpawner = GetNode<MultiplayerSpawner>("PlayerSpawner");
        _arenaRoot = GetNode<Node2D>("TestArena");
        _visionMapSettings = _arenaRoot.GetNodeOrNull<VisionMapSettings>("VisionSettings");
        _localVisionAdapter = GetNode<LocalVisionAdapter>("LocalVision");
        _hostPlayerVisibility = GetNode<HostPlayerVisibilityCoordinator>("HostPlayerVisibility");
        Node2D spawnedPlayers = GetNode<Node2D>("TestArena/SpawnedPlayers");
        _avatarManager = GetNode<MatchAvatarManager>("MatchAvatarManager");
        _combatNetwork = GetNode<CombatNetwork>("CombatNetwork");
        _matchEconomyNetwork = GetNode<MatchEconomyNetwork>("MatchEconomyNetwork");
        _roomLobby = GetNode<RoomLobby>("RoomLobby");
        _gameState = GetNode<GameState>("GameState");
        _roundController = GetNode<RoundController>("RoundController");
        _matchController = GetNode<MatchController>("MatchController");
        _matchEconomyNetwork.Initialize(_matchController);
        _networkConnection = GetNode<NetworkConnection>("NetworkConnection");
        _movementNetwork = GetNode<PlayerMovementNetwork>("PlayerMovementNetwork");
        _bombNetwork = GetNode<BombNetwork>("BombNetwork");
        _inventoryNetwork = GetNode<PlayerInventoryNetwork>("PlayerInventoryNetwork");
        _bombModeController = GetNode<BombModeController>("BombModeController");
        _roundController.Initialize(
            _gameState,
            GetNode<StaticBody2D>("TestArena/TeamABarrier"),
            GetNode<StaticBody2D>("TestArena/TeamBBarrier"));
        _roundController.PhaseChanged += OnRoundPhaseChanged;
        _roundController.RoundResultCommitted += OnRoundResolved;
        _roomLobby.Initialize(_teamASpawnPoints.Length, _teamBSpawnPoints.Length);
        _roomLobby.SetEliminationPresentationResolver(IsPlayerEliminatedForPresentation);

        for (int slot = 0; slot < MaximumPlayersPerTeam; slot++)
        {
            _teamASpawnPoints[slot] = GetNode<Marker2D>(
                $"TestArena/SpawnPoints/TeamA/Spawn{slot + 1}");
            _teamBSpawnPoints[slot] = GetNode<Marker2D>(
                $"TestArena/SpawnPoints/TeamB/Spawn{slot + 1}");
        }

        _avatarManager.Initialize(playerScene, playerSpawner, spawnedPlayers, MaximumPlayersPerTeam);
        _avatarManager.AvatarChanged += OnAvatarChanged;
        _avatarManager.PlayerCameraActiveChanged += OnPlayerCameraActiveChanged;
        _avatarManager.PlayerInputUpdated += OnPlayerInputUpdated;
        _avatarManager.PlayerShotRequested += OnPlayerShotRequested;
        _avatarManager.PlayerInteractUpdated += OnPlayerInteractUpdated;
        _avatarManager.PlayerInventoryItemSelectionRequested += OnPlayerInventoryItemSelectionRequested;
        _avatarManager.PlayerInventoryChanged += OnPlayerInventoryChanged;
        _avatarManager.PlayerDropItemRequested += OnPlayerDropItemRequested;
        _avatarManager.PlayerEliminated += OnPlayerEliminated;
        _avatarManager.PlayerKilled += OnPlayerKilled;
        _combatNetwork.Initialize(
            _avatarManager.ResolvePlayer,
            player => _avatarManager.TryGetMatchPlayerId(player, out int matchPlayerId)
                ? matchPlayerId
                : null);
        _inventoryNetwork.Initialize(_avatarManager);
        _movementNetwork.Initialize(_avatarManager.ResolvePlayer);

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
            _avatarManager,
            bombSites,
            GetNodeOrNull<Marker2D>("TestArena/BombSpawnPoint"),
            GetNode<BombWorldObject>("TestArena/BombWorldObject"));
        if (!bombMapValid)
        {
            GD.PushError("[Bomb] TestArena has invalid Bomb Sites or is missing BombSpawnPoint; Match start will be rejected.");
        }

        _bombNetwork.Initialize(_avatarManager, _matchController, _bombModeController);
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
        _roomLobby.MatchStartRequested += OnMatchStartRequested;
        _roomLobby.MatchEndRequested += OnMatchEndRequested;
        _roomLobby.SpectatorTargetChangeRequested += OnSpectatorTargetChangeRequested;
        _roomLobby.PlayerResumed += OnPlayerResumed;
        _roomLobby.PlayerReservationExpired += OnPlayerReservationExpired;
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

        if (_localHudHealth is not null && GodotObject.IsInstanceValid(_localHudHealth))
        {
            _localHudHealth.HealthValueChanged -= OnLocalHudHealthChanged;
        }

        if (_roundController is not null)
        {
            _roundController.PhaseChanged -= OnRoundPhaseChanged;
            _roundController.RoundResultCommitted -= OnRoundResolved;
        }

        if (_avatarManager is not null)
        {
            _avatarManager.AvatarChanged -= OnAvatarChanged;
            _avatarManager.PlayerCameraActiveChanged -= OnPlayerCameraActiveChanged;
            _avatarManager.PlayerInputUpdated -= OnPlayerInputUpdated;
            _avatarManager.PlayerShotRequested -= OnPlayerShotRequested;
            _avatarManager.PlayerInteractUpdated -= OnPlayerInteractUpdated;
            _avatarManager.PlayerInventoryItemSelectionRequested -= OnPlayerInventoryItemSelectionRequested;
            _avatarManager.PlayerInventoryChanged -= OnPlayerInventoryChanged;
            _avatarManager.PlayerDropItemRequested -= OnPlayerDropItemRequested;
            _avatarManager.PlayerEliminated -= OnPlayerEliminated;
            _avatarManager.PlayerKilled -= OnPlayerKilled;
        }

        if (_roomLobby is not null)
        {
            _roomLobby.MatchActiveChanged -= OnMatchActiveChanged;
            _roomLobby.MatchStartRequested -= OnMatchStartRequested;
            _roomLobby.MatchEndRequested -= OnMatchEndRequested;
            _roomLobby.SpectatorTargetChangeRequested -= OnSpectatorTargetChangeRequested;
            _roomLobby.PlayerResumed -= OnPlayerResumed;
            _roomLobby.PlayerReservationExpired -= OnPlayerReservationExpired;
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
        if (!_networkConnection.IsServer)
        {
            return;
        }

        int disconnectedPeerId = (int)peerId;
        _hostPlayerVisibility.RemovePeer(disconnectedPeerId);
        _combatNetwork.ForgetPlayer(disconnectedPeerId);
        if (_matchController.TryGetMatchPlayerId(disconnectedPeerId, out int matchPlayerId))
        {
            Vector2 lastPosition = Vector2.Zero;
            if (_avatarManager.TryGetByPeerId(disconnectedPeerId, out PlayerController? avatar)
                && avatar is not null)
            {
                lastPosition = avatar.GlobalPosition;
            }

            _bombModeController.NotifyParticipantUnavailable(matchPlayerId, lastPosition);
        }

        _bombNetwork.ForgetPeer(disconnectedPeerId);

        // This is one remote participant leaving the host; it must not tear down the host session.
        bool playerReserved = _roomLobby.RemovePeer(disconnectedPeerId);
        if (playerReserved)
        {
            _avatarManager.SuspendByPeerId(disconnectedPeerId);
        }
        else
        {
            _avatarManager.ReleaseByPeerId(disconnectedPeerId);
        }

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
        _lastSubmittedSpectatorTargetPeerId = 0;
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

    private void OnAvatarChanged()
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

    private void OnPlayerKilled(int victimMatchPlayerId, DamageInfo damageInfo)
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

    private void OnPlayerEliminated(int matchPlayerId, PlayerController player)
    {
        if (!_networkConnection.IsServer || !_roomLobby.IsMatchActive)
        {
            return;
        }

        _bombModeController.NotifyParticipantUnavailable(matchPlayerId, player.GlobalPosition);
        if (_roundController.TryMarkEliminated(matchPlayerId))
        {
            _roomLobby.RefreshEliminationPresentation();
        }
    }

    private bool IsPlayerEliminatedForPresentation(int peerId)
    {
        return _matchController.TryGetMatchPlayerId(peerId, out int matchPlayerId)
            && _roundController.IsEliminated(matchPlayerId);
    }

    private void OnPlayerResumed(int previousPeerId, int newPeerId)
    {
        if (!_roomLobby.IsMatchActive)
        {
            return;
        }

        _hostPlayerVisibility.RemovePeer(previousPeerId);
        _hostPlayerVisibility.RemovePeer(newPeerId);
        if (!_matchController.TryGetMatchPlayerId(previousPeerId, out int matchPlayerId)
            || !_avatarManager.TryGetByMatchPlayerId(matchPlayerId, out _)
            || !_matchController.TryRebindPeerId(previousPeerId, newPeerId))
        {
            GD.PushError(
                $"[Match][Host] Could not rebind the reserved MatchPlayer {previousPeerId} -> {newPeerId}; its Avatar or identity binding is missing.");
            return;
        }

        // A resumed peer is connected even when its Player is eliminated; Domain life state blocks gameplay actions.
        if (!_avatarManager.TryRebind(matchPlayerId, newPeerId, ownerConnected: true))
        {
            GD.PushError(
                $"[Match][Host] MatchPlayerId {matchPlayerId} could not rebind its existing Avatar to PeerId {newPeerId}.");
        }
        else
        {
            _matchEconomyNetwork.PublishBalanceForMatchPlayer(matchPlayerId);
        }
    }

    private void OnPlayerReservationExpired(int peerId)
    {
        _hostPlayerVisibility.RemovePeer(peerId);
        if (!_networkConnection.IsServer
            || !_roomLobby.IsMatchActive
            || !_matchController.TryGetMatchPlayerId(peerId, out int matchPlayerId))
        {
            _avatarManager.ReleaseByPeerId(peerId);
            return;
        }

        if (!_matchController.TryMarkForfeited(matchPlayerId))
        {
            return;
        }

        if (_avatarManager.TryGetByMatchPlayerId(matchPlayerId, out PlayerController? player)
            && player is not null)
        {
            _bombModeController.NotifyParticipantUnavailable(matchPlayerId, player.GlobalPosition);
        }

        _bombNetwork.ForgetPeer(peerId);
        // Release before Round can synchronously resolve Combat and end the Match.
        _avatarManager.ReleaseMatchPlayer(matchPlayerId);
        _roundController.TryMarkEliminated(matchPlayerId);
        _roomLobby.RefreshEliminationPresentation();
    }

    private void OnPlayerInputUpdated(
        PlayerController player,
        Vector2 localDirection,
        float targetRotation)
    {
        if (!_networkConnection.IsConnectionEstablished || !player.ControlBinding.IsLocalOwner)
        {
            return;
        }

        _movementNetwork.SubmitInput(player, localDirection, targetRotation);
    }

    private void OnPlayerInteractUpdated(PlayerController player, bool isHoldingInteract)
    {
        if (!_networkConnection.IsConnectionEstablished
            || !_roomLobby.IsMatchActive
            || !player.ControlBinding.IsLocalOwner)
        {
            return;
        }

        _bombNetwork.SubmitInteractState(player, isHoldingInteract);
    }

    private void OnPlayerInventoryItemSelectionRequested(PlayerController player, string instanceId)
    {
        if (!_networkConnection.IsConnectionEstablished
            || !_roomLobby.IsMatchActive
            || !player.ControlBinding.IsLocalOwner)
        {
            return;
        }

        _inventoryNetwork.SubmitSelection(player, instanceId);
    }

    private void OnPlayerInventoryChanged(PlayerController player)
    {
        if (player == _localHudPlayer)
        {
            UpdateMatchHud();
        }
    }

    private void OnPlayerDropItemRequested(PlayerController player)
    {
        if (!_networkConnection.IsConnectionEstablished
            || !_roomLobby.IsMatchActive
            || !player.ControlBinding.IsLocalOwner) return;
        _bombNetwork.SubmitDropBomb(player);
    }

    private void OnMatchStartRequested(IReadOnlyList<RoomParticipant> participants)
    {
        if (_visionMapSettings is null)
        {
            GD.PushError("[Match][Host] Cannot start Match: TestArena/VisionSettings is missing.");
            _matchController.ResetSession();
            _roomLobby.CompleteMatchStart(false);
            return;
        }

        if (!_visionMapSettings.TryGetProfile(
            out VisionProfile? visionProfile,
            out string visionProfileError)
            || visionProfile is null)
        {
            GD.PushError($"[Match][Host] Cannot start Match: invalid map Vision profile. {visionProfileError}");
            _matchController.ResetSession();
            _roomLobby.CompleteMatchStart(false);
            return;
        }

        if (!_localVisionAdapter.Initialize(visionProfile, _arenaRoot, out string visionInitError))
        {
            GD.PushError($"[Match][Host] Cannot initialize map Vision: {visionInitError}");
            _matchController.ResetSession();
            _roomLobby.CompleteMatchStart(false);
            return;
        }

        if (!_bombModeController.ValidateMapSites(out string mapValidationError))
        {
            GD.PushError($"[Match][Host] Cannot start Bomb Mode: {mapValidationError}");
            _matchController.ResetSession();
            _roomLobby.CompleteMatchStart(false);
            return;
        }

        List<MatchPlayerSeed> seeds = new();
        foreach (RoomParticipant participant in participants)
        {
            if (participant.Role == RoomRoles.Player)
            {
                seeds.Add(new MatchPlayerSeed(participant.PeerId, participant.Team, participant.Slot));
            }
        }

        MatchRoster candidateRoster;
        try
        {
            candidateRoster = MatchRoster.CreateCandidate(seeds);
        }
        catch (ArgumentException exception)
        {
            GD.PushError($"[Match][Host] Could not build the candidate MatchRoster: {exception.Message}");
            _matchController.ResetSession();
            _roomLobby.CompleteMatchStart(false);
            return;
        }

        BombModeRuleset bombModeRuleset = BombModeRuleset.CreatePreset(
            mapId: "test_arena",
            startingAttackerTeamId: _matchController.StartingAttackerTeamId,
            roomRoundTimeSeconds: Math.Max(1, _roomLobby.RoundTimeSeconds),
            prepareDurationSeconds: _roundController.PrepareDurationSeconds,
            resultDurationSeconds: _roundController.ResultDurationSeconds);

        if (!_matchController.PrepareMatchStart(bombModeRuleset.MatchRules))
        {
            GD.PushError("[Match][Host] A MatchRuntime or MatchRoster is already active during Match start.");
            _roomLobby.CompleteMatchStart(false);
            return;
        }

        if (!_hostPlayerVisibility.Initialize(
            _avatarManager,
            _roomLobby,
            _arenaRoot,
            visionProfile,
            IsPlayerEliminatedForPresentation,
            out string visibilityInitError))
        {
            GD.PushError($"[Match][Host] Cannot initialize authoritative Player visibility: {visibilityInitError}");
            _localVisionAdapter.ClearObserver();
            _matchController.ResetSession();
            _roomLobby.CompleteMatchStart(false);
            return;
        }

        bool avatarsCreated = _avatarManager.CreateForMatch(
            candidateRoster,
            participants,
            (team, slot) => GetSpawnPoint(team, slot).Position);
        if (!avatarsCreated)
        {
            _hostPlayerVisibility.Clear();
            _avatarManager.ReleaseAll();
            _matchController.ResetSession();
            _roomLobby.CompleteMatchStart(false);
            return;
        }

        if (!_matchController.CommitMatchStart(candidateRoster))
        {
            _hostPlayerVisibility.Clear();
            _avatarManager.ReleaseAll();
            _matchController.ResetSession();
            _roomLobby.CompleteMatchStart(false);
            return;
        }

        MatchTimingRules timing = bombModeRuleset.MatchRules.Timing;
        _roundController.ConfigureMatchTiming(
            timing.PrepareDurationSeconds,
            timing.RoundDurationSeconds,
            timing.ResultDurationSeconds);
        _bombModeController.ConfigureMatchRules(bombModeRuleset);

        _roomLobby.CompleteMatchStart(true);
    }

    private void ConfigureLocalVisionFromMap()
    {
        if (_visionMapSettings is null)
        {
            GD.PushError("[Match] Cannot initialize local Vision: TestArena/VisionSettings is missing.");
            return;
        }

        if (!_visionMapSettings.TryGetProfile(
            out VisionProfile? profile,
            out string profileError)
            || profile is null)
        {
            GD.PushError($"[Match] Cannot initialize local Vision: {profileError}");
            return;
        }

        if (!_localVisionAdapter.Initialize(profile, _arenaRoot, out string setupError))
        {
            GD.PushError($"[Match] Could not initialize local Vision: {setupError}");
        }
    }

    private void OnPlayerCameraActiveChanged(PlayerController player, bool active)
    {
        _localVisionAdapter.SetObserver(player.Aim, player, active);
    }

    private void OnMatchEndRequested()
    {
        _hostPlayerVisibility.Clear();
        _avatarManager.ReleaseAll();
        _localVisionAdapter.ClearObserver();
        _matchController.EndMatch();
        _roomLobby.CompleteMatchEnd(true);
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
            if (!_avatarManager.ResetForRound(
                matchPlayer.MatchPlayerId,
                matchPlayer.Team,
                spawnPosition,
                participant.IsConnected))
            {
                GD.PushError(
                    $"[Round][Host] Prepare could not reset the existing Avatar for MatchPlayerId {matchPlayer.MatchPlayerId}.");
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
        foreach (MatchEconomyPlayerSettlement player in settlement.Players)
        {
            playerEntries.Add(
                $"P{player.MatchPlayerId}/T{player.TeamId}: ${player.BalanceBefore} -> ${player.BalanceAfter} " +
                $"(team +${player.TeamPayout}, personal +${player.PersonalReward})");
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
        if (_lastMatchActiveState != active)
        {
            _lastMatchActiveState = active;
            _spectatorTargetPeerId = 0;
            _lastSubmittedSpectatorTargetPeerId = 0;
            _hostPlayerVisibility.SetMatchActive(active);
        }
        _bombModeController.SetMatchActive(active);
        _bombNetwork.SetSessionActive(active);
        _bombNetwork.SetMatchActive(active);
        _inventoryNetwork.SetMatchActive(active);
        _matchEconomyNetwork.SetMatchActive(active);
        _roundController.SetCombatResolutionOwnedExternally(active);
        _roundController.SetMatchActive(
            active,
            active && _networkConnection.IsServer ? _matchController.Roster : null);

        if (active)
        {
            _combatNetwork.SetSessionActive(true);
        }
        else
        {
            _combatNetwork.ResetSession();
        }

        if (active)
        {
            ConfigureLocalVisionFromMap();
        }
        else
        {
            _localVisionAdapter.ClearObserver();
        }

        if (active && _networkConnection.IsServer)
        {
            _matchEconomyNetwork.PublishAllBalances();
        }

        RefreshSpectatorCamera();
        RefreshMatchHud();
        SetSessionControls(
            _networkConnection.State is not NetworkConnection.ConnectionState.Disconnected
                and not NetworkConnection.ConnectionState.Stopping);
    }

    private void OnSpectatorTargetChangeRequested(int direction)
    {
        if (!_roomLobby.IsLocalSpectator() && !_roomLobby.IsLocalEliminatedPlayer())
        {
            return;
        }

        List<int> availableTargets = GetAvailableSpectatorTargets();
        if (availableTargets.Count == 0)
        {
            return;
        }

        int currentIndex = availableTargets.IndexOf(_spectatorTargetPeerId);
        if (currentIndex < 0)
        {
            currentIndex = 0;
        }

        int nextIndex = (currentIndex + direction + availableTargets.Count) % availableTargets.Count;
        _spectatorTargetPeerId = availableTargets[nextIndex];
        RefreshSpectatorCamera();
        _roomLobby.ShowSpectatorTarget(_spectatorTargetPeerId);
    }

    private void RefreshSpectatorCamera()
    {
        if (_roomLobby is null)
        {
            return;
        }

        if (!_roomLobby.IsLocalSpectator() && !_roomLobby.IsLocalEliminatedPlayer())
        {
            DisableSpectatorCameras();
            _spectatorTargetPeerId = 0;
            return;
        }

        List<int> availableTargets = GetAvailableSpectatorTargets();
        if (availableTargets.Count == 0)
        {
            DisableSpectatorCameras();
            _spectatorTargetPeerId = 0;
            SubmitSpectatorTarget(0);
            return;
        }

        if (!availableTargets.Contains(_spectatorTargetPeerId))
        {
            _spectatorTargetPeerId = availableTargets[0];
        }

        foreach (PlayerController player in _avatarManager.Avatars)
        {
            if (GodotObject.IsInstanceValid(player))
            {
                player.SetSpectatorCameraActive(player.ControlBinding.OwnerPeerId == _spectatorTargetPeerId);
            }
        }

        SubmitSpectatorTarget(_spectatorTargetPeerId);
    }

    private List<int> GetAvailableSpectatorTargets()
    {
        return _roomLobby.IsLocalEliminatedPlayer()
            ? _roomLobby.GetLivingTeammatePeerIds(Multiplayer.GetUniqueId())
            : _roomLobby.GetLivingPlayerPeerIds();
    }

    private void DisableSpectatorCameras()
    {
        foreach (PlayerController player in _avatarManager.Avatars)
        {
            if (GodotObject.IsInstanceValid(player))
            {
                player.SetSpectatorCameraActive(false);
            }
        }
    }

    private void SubmitSpectatorTarget(int targetPeerId)
    {
        if (!_roomLobby.IsMatchActive
            || !Multiplayer.HasMultiplayerPeer()
            || (!_roomLobby.IsLocalSpectator() && !_roomLobby.IsLocalEliminatedPlayer()))
        {
            return;
        }

        int observerPeerId = Multiplayer.GetUniqueId();
        if (Multiplayer.IsServer())
        {
            if (IsSpectatorTargetAllowed(observerPeerId, targetPeerId))
            {
                _hostPlayerVisibility.SetSpectatorTarget(observerPeerId, targetPeerId);
            }

            return;
        }

        if (_lastSubmittedSpectatorTargetPeerId == targetPeerId)
        {
            return;
        }

        _lastSubmittedSpectatorTargetPeerId = targetPeerId;
        RpcId(1, MethodName.RequestSpectatorTarget, targetPeerId);
    }

    [Rpc(
        MultiplayerApi.RpcMode.AnyPeer,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void RequestSpectatorTarget(int targetPeerId)
    {
        if (!_networkConnection.IsServer || !_roomLobby.IsMatchActive)
        {
            return;
        }

        int senderPeerId = Multiplayer.GetRemoteSenderId();
        if (!IsSpectatorTargetAllowed(senderPeerId, targetPeerId))
        {
            return;
        }

        _hostPlayerVisibility.SetSpectatorTarget(senderPeerId, targetPeerId);
    }

    private bool IsSpectatorTargetAllowed(int observerPeerId, int targetPeerId)
    {
        RoomParticipant? observer = null;
        foreach (RoomParticipant participant in _roomLobby.GetParticipantSnapshot())
        {
            if (participant.PeerId == observerPeerId && participant.IsConnected)
            {
                observer = participant;
                break;
            }
        }

        if (observer is null)
        {
            return false;
        }

        bool canSpectate = observer.Role == RoomRoles.Spectator
            || (observer.Role == RoomRoles.Player && IsPlayerEliminatedForPresentation(observerPeerId));
        if (!canSpectate)
        {
            return false;
        }

        if (targetPeerId == 0)
        {
            return true;
        }

        bool targetAllowed = observer.Role == RoomRoles.Spectator
            ? _roomLobby.GetPlayerPeerIds().Contains(targetPeerId)
            : _roomLobby.GetLivingTeammatePeerIds(observerPeerId).Contains(targetPeerId);

        return targetAllowed && _avatarManager.ResolvePlayer(targetPeerId) is not null;
    }

    private void OnRoomChanged()
    {
        RefreshSpectatorCamera();
        RefreshMatchHud();

        if (_networkConnection.IsServer && _roomLobby.IsMatchActive)
        {
            _roundController.BroadcastCurrentPhase();
            _bombNetwork.BroadcastCurrentSnapshot();
            _inventoryNetwork.BroadcastCurrentMatchEpoch();
        }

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
        _lastMatchActiveState = false;
        _spectatorTargetPeerId = 0;
        _lastSubmittedSpectatorTargetPeerId = 0;
        RunCleanupStep("BombModeController.ResetSession", () => _bombModeController?.ResetSession());
        RunCleanupStep("BombNetwork.ResetSession", () => _bombNetwork?.ResetSession());
        RunCleanupStep("PlayerInventoryNetwork.ResetSession", () => _inventoryNetwork?.ResetSession());
        RunCleanupStep("MatchEconomyNetwork.ResetSession", () => _matchEconomyNetwork?.ResetSession());
        RunCleanupStep("HostPlayerVisibilityCoordinator.Clear", () => _hostPlayerVisibility?.Clear());
        RunCleanupStep("LocalVisionAdapter.ClearObserver", () => _localVisionAdapter?.ClearObserver());
        RunCleanupStep("MatchAvatarManager.ReleaseAll", () => _avatarManager?.ReleaseAll());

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

    private void OnPlayerShotRequested(PlayerController player, long shotId, float aimRotation)
    {
        if (!_networkConnection.IsConnectionEstablished
            || !_networkConnection.HasPeer
            || !_roomLobby.IsMatchActive)
        {
            player.RejectShot(shotId);
            return;
        }

        _combatNetwork.SubmitShot(player, shotId, aimRotation);
    }

    private void RefreshMatchHud()
    {
        PlayerController? localPlayer = null;
        foreach (PlayerController avatar in _avatarManager.Avatars)
        {
            if (avatar.ControlBinding.IsLocalOwner)
            {
                localPlayer = avatar;
                break;
            }
        }

        if (_localHudPlayer != localPlayer)
        {
            if (_localHudPlayer is not null && GodotObject.IsInstanceValid(_localHudPlayer))
            {
                _localHudPlayer.SetHealthLabelVisible(true);
            }

            if (_localHudHealth is not null && GodotObject.IsInstanceValid(_localHudHealth))
            {
                _localHudHealth.HealthValueChanged -= OnLocalHudHealthChanged;
            }

            _localHudPlayer = localPlayer;
            _localHudPlayer?.SetHealthLabelVisible(false);
            _localHudHealth = localPlayer?.GetNodeOrNull<PlayerHealth>("Health");
            if (_localHudHealth is not null)
            {
                _localHudHealth.HealthValueChanged += OnLocalHudHealthChanged;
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
            && _localHudPlayer is not null
            && GodotObject.IsInstanceValid(_localHudPlayer);
        bool showHealth = showPlayerHud
            && _localHudPlayer!.IsAlive
            && _localHudHealth is not null
            && GodotObject.IsInstanceValid(_localHudHealth);

        _matchHudPanel.Visible = showPlayerHud;
        _matchHealthLabel.Visible = showHealth;
        _matchMoneyLabel.Visible = showPlayerHud;
        _inventoryBar.Visible = showHealth;
        if (showPlayerHud)
        {
            if (showHealth)
            {
                _matchHealthLabel.Text =
                    $"HP {_localHudHealth!.CurrentHealth}/{_localHudHealth.MaximumHealth}";
                _inventoryLabel.Text = _localHudPlayer!.Inventory.GetHudText();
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
            isOpen && canChangeSpectatorTarget && GetAvailableSpectatorTargets().Count > 0;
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
        foreach (PlayerController avatar in _avatarManager.Avatars)
        {
            avatar.SetLocalInputSuspended(suspended);
        }
    }

    private void OnResumePressed()
    {
        SetEscapeMenuOpen(false);
    }

    private void OnPreviousSpectatorMenuPressed()
    {
        OnSpectatorTargetChangeRequested(-1);
    }

    private void OnNextSpectatorMenuPressed()
    {
        OnSpectatorTargetChangeRequested(1);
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
