using System;
using System.Collections.Generic;
using Godot;
using Timer = Godot.Timer;

/// <summary>
/// Owns the ENet session and composes room, round, combat and networked Player lifecycles.
/// </summary>
public partial class Main : Node2D
{
    private const int ServerPort = 7000;
    private const int MaxRemoteClients = 17;
    private const int MaximumPlayersPerTeam = 6;
    private const string PlayerScenePath = "res://scenes/player/player.tscn";
    private const double ConnectionAttemptTimeoutSeconds = 10.0;
    private const double InitialReconnectDelaySeconds = 1.0;
    private const double MaximumReconnectDelaySeconds = 15.0;
    private const float ReconnectJitter = 0.2f;

    private enum SessionState
    {
        Disconnected,
        Connecting,
        Connected,
        Reconnecting,
        Stopping
    }

    private static readonly Color TeamAColor = new(0.2f, 0.72f, 0.92f, 1.0f);
    private static readonly Color TeamBColor = new(0.92f, 0.32f, 0.28f, 1.0f);

    private readonly Dictionary<int, PlayerController> _playersByPeer = new();
    private readonly RandomNumberGenerator _random = new();

    private PackedScene _playerScene = null!;
    private MultiplayerSpawner _playerSpawner = null!;
    private Node2D _spawnedPlayers = null!;
    private CombatNetwork _combatNetwork = null!;
    private RoomLobby _roomLobby = null!;
    private GameState _gameState = null!;
    private RoundController _roundController = null!;
    private Marker2D[] _teamASpawnPoints = new Marker2D[MaximumPlayersPerTeam];
    private Marker2D[] _teamBSpawnPoints = new Marker2D[MaximumPlayersPerTeam];

    private PanelContainer _sessionPanel = null!;
    private LineEdit _addressInput = null!;
    private Label _sessionStatus = null!;
    private Button _hostButton = null!;
    private Button _joinButton = null!;
    private Button _disconnectButton = null!;
    private OptionButton _joinRoleOption = null!;

    private ENetMultiplayerPeer? _networkPeer;
    private ENetConnection? _networkHost;
    private Timer? _reconnectTimer;
    private Timer? _connectionTimeoutTimer;
    private SessionState _sessionState = SessionState.Disconnected;
    private string _serverAddress = string.Empty;
    private string _pendingConnectionLossReason = string.Empty;
    private int _reconnectAttempt;
    private bool _connectionLossQueued;

    public override void _Ready()
    {
        _sessionPanel = GetNode<PanelContainer>("CanvasLayer/SessionPanel");
        _addressInput = GetNode<LineEdit>("CanvasLayer/SessionPanel/Layout/AddressInput");
        _sessionStatus = GetNode<Label>("CanvasLayer/SessionPanel/Layout/SessionStatus");
        _hostButton = GetNode<Button>("CanvasLayer/SessionPanel/Layout/HostButton");
        _joinButton = GetNode<Button>("CanvasLayer/SessionPanel/Layout/JoinButton");
        _disconnectButton = GetNode<Button>("CanvasLayer/SessionPanel/Layout/DisconnectButton");
        _joinRoleOption = GetNode<OptionButton>("CanvasLayer/SessionPanel/Layout/JoinRoleOption");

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

        _playerScene = playerScene;
        _playerSpawner = GetNode<MultiplayerSpawner>("PlayerSpawner");
        _spawnedPlayers = GetNode<Node2D>("TestArena/SpawnedPlayers");
        _combatNetwork = GetNode<CombatNetwork>("CombatNetwork");
        _roomLobby = GetNode<RoomLobby>("RoomLobby");
        _gameState = GetNode<GameState>("GameState");
        _roundController = GetNode<RoundController>("RoundController");
        _roundController.Initialize(_gameState);
        _combatNetwork.Initialize(ResolvePlayer);
        _roomLobby.Initialize(
            SpawnPlayer,
            RemovePlayer,
            ResolvePlayer,
            _teamASpawnPoints.Length,
            _teamBSpawnPoints.Length);

        for (int slot = 0; slot < MaximumPlayersPerTeam; slot++)
        {
            _teamASpawnPoints[slot] = GetNode<Marker2D>(
                $"TestArena/SpawnPoints/TeamA/Spawn{slot + 1}");
            _teamBSpawnPoints[slot] = GetNode<Marker2D>(
                $"TestArena/SpawnPoints/TeamB/Spawn{slot + 1}");
        }

        _reconnectTimer = new Timer
        {
            OneShot = true
        };
        _reconnectTimer.Timeout += OnReconnectTimerTimeout;
        AddChild(_reconnectTimer);

        _connectionTimeoutTimer = new Timer
        {
            OneShot = true,
            WaitTime = ConnectionAttemptTimeoutSeconds
        };
        _connectionTimeoutTimer.Timeout += OnConnectionAttemptTimedOut;
        AddChild(_connectionTimeoutTimer);
        _random.Randomize();

        _playerSpawner.AddSpawnableScene(PlayerScenePath);
        _playerSpawner.SpawnLimit = MaximumPlayersPerTeam * 2;
        _playerSpawner.Spawned += OnPlayerSpawned;
        _playerSpawner.Despawned += OnPlayerDespawned;

        Multiplayer.PeerConnected += OnPeerConnected;
        Multiplayer.PeerDisconnected += OnPeerDisconnected;
        Multiplayer.ConnectedToServer += OnConnectedToServer;
        Multiplayer.ConnectionFailed += OnConnectionFailed;
        Multiplayer.ServerDisconnected += OnServerDisconnected;

        _hostButton.Pressed += OnHostPressed;
        _joinButton.Pressed += OnJoinPressed;
        _disconnectButton.Pressed += OnDisconnectPressed;
        _roomLobby.MatchActiveChanged += OnMatchActiveChanged;
        _roomLobby.RoomChanged += OnRoomChanged;

        SetSessionControls(false);
        SetStatus("Disconnected. Host a room or join by IP.");
    }

    public override void _ExitTree()
    {
        if (_connectionTimeoutTimer is not null)
        {
            _connectionTimeoutTimer.Timeout -= OnConnectionAttemptTimedOut;
        }

        if (_reconnectTimer is not null)
        {
            _reconnectTimer.Timeout -= OnReconnectTimerTimeout;
        }

        Multiplayer.PeerConnected -= OnPeerConnected;
        Multiplayer.PeerDisconnected -= OnPeerDisconnected;
        Multiplayer.ConnectedToServer -= OnConnectedToServer;
        Multiplayer.ConnectionFailed -= OnConnectionFailed;
        Multiplayer.ServerDisconnected -= OnServerDisconnected;

        if (_playerSpawner is not null)
        {
            _playerSpawner.Spawned -= OnPlayerSpawned;
            _playerSpawner.Despawned -= OnPlayerDespawned;
        }

        if (_hostButton is not null)
        {
            _hostButton.Pressed -= OnHostPressed;
            _joinButton.Pressed -= OnJoinPressed;
            _disconnectButton.Pressed -= OnDisconnectPressed;
        }

        if (_roomLobby is not null)
        {
            _roomLobby.MatchActiveChanged -= OnMatchActiveChanged;
            _roomLobby.RoomChanged -= OnRoomChanged;
        }

        _sessionState = SessionState.Stopping;
        _connectionLossQueued = false;
        DestroySession();
    }

    private void OnHostPressed()
    {
        if (_sessionState != SessionState.Disconnected)
        {
            return;
        }

        ENetMultiplayerPeer peer = new();
        Error error = peer.CreateServer(ServerPort, MaxRemoteClients);

        if (error != Error.Ok)
        {
            CloseEnetPeer(peer, null);
            SetStatus($"Could not host: {error}");
            return;
        }

        if (!CreateSession(peer))
        {
            SetStatus("Could not host: another multiplayer peer is already active.");
            return;
        }

        _sessionState = SessionState.Connected;
        SetSessionControls(true);
        _roomLobby.CreateHostRoom(Multiplayer.GetUniqueId());
        UpdateSessionStatus();
    }

    private void OnJoinPressed()
    {
        if (_sessionState != SessionState.Disconnected)
        {
            return;
        }

        string address = _addressInput.Text.Trim();
        if (string.IsNullOrWhiteSpace(address))
        {
            SetStatus("Enter the host's Radmin VPN IPv4 address.");
            return;
        }

        _serverAddress = address;
        _reconnectAttempt = 0;
        _connectionLossQueued = false;
        _sessionState = SessionState.Connecting;
        SetSessionControls(true);
        StartClientConnection();
    }

    private void OnDisconnectPressed()
    {
        CloseSession("Disconnected.");
    }

    private void OnPeerConnected(long peerId)
    {
        if (_sessionState != SessionState.Connected || !Multiplayer.IsServer())
        {
            return;
        }

        // A peer is not a room participant until the server accepts its role request.
        UpdateSessionStatus();
    }

    private void OnPeerDisconnected(long peerId)
    {
        if (_sessionState != SessionState.Connected || !Multiplayer.IsServer())
        {
            return;
        }

        // This is one remote participant leaving the host; it must not tear down the host session.
        _roomLobby.RemovePeer((int)peerId);
        UpdateSessionStatus();
    }

    private void OnConnectedToServer()
    {
        if (_sessionState != SessionState.Connecting)
        {
            return;
        }

        _connectionTimeoutTimer?.Stop();
        _sessionState = SessionState.Connected;
        _reconnectAttempt = 0;
        _connectionLossQueued = false;
        SetSessionControls(true);

        string requestedRole = _joinRoleOption.Selected == 1
            ? RoomRoles.Spectator
            : RoomRoles.Player;
        _roomLobby.JoinRoom(requestedRole);
        SetStatus($"Connected as peer {Multiplayer.GetUniqueId()}. Requesting room access...");
    }

    private void OnConnectionFailed()
    {
        if (_sessionState == SessionState.Connecting)
        {
            QueueLocalConnectionRecovery("Connection attempt failed.");
        }
    }

    private void OnServerDisconnected()
    {
        if (_sessionState == SessionState.Connected)
        {
            QueueLocalConnectionRecovery("The host disconnected.");
        }
    }

    private void StartClientConnection()
    {
        if (_sessionState != SessionState.Connecting || _networkPeer is not null)
        {
            return;
        }

        ENetMultiplayerPeer peer = new();
        Error error = peer.CreateClient(_serverAddress, ServerPort);

        if (error != Error.Ok)
        {
            CloseEnetPeer(peer, null);
            ScheduleReconnect($"Could not start connection: {error}.");
            return;
        }

        if (!CreateSession(peer))
        {
            ScheduleReconnect("Could not attach the multiplayer peer.");
            return;
        }

        _connectionTimeoutTimer?.Start();

        string action = _reconnectAttempt > 0
            ? $"Reconnect attempt {_reconnectAttempt}"
            : "Connecting";

        SetStatus(
            $"{action} to {_serverAddress}:{ServerPort} over UDP. " +
            $"Connection timeout: {ConnectionAttemptTimeoutSeconds:0}s.");
    }

    private void QueueLocalConnectionRecovery(string reason)
    {
        if (_connectionLossQueued
            || _networkPeer is null
            || _sessionState is not (SessionState.Connecting or SessionState.Connected))
        {
            return;
        }

        _connectionLossQueued = true;
        _pendingConnectionLossReason = reason;
        _sessionState = SessionState.Reconnecting;
        _reconnectTimer?.Stop();
        _connectionTimeoutTimer?.Stop();

        // Clear only this client's replicated session state; the host's authoritative room is untouched.
        StopSpawnedPlayerProcessing();
        RunCleanupStep("RoundController.ResetSession", () => _roundController?.ResetSession());
        RunCleanupStep("CombatNetwork.ResetSession", () => _combatNetwork?.ResetSession());
        RunCleanupStep("RoomLobby.ResetSession", () => _roomLobby?.ResetSession());

        Callable.From(ProcessLocalConnectionRecovery).CallDeferred();
    }

    private void ProcessLocalConnectionRecovery()
    {
        if (!_connectionLossQueued || _sessionState != SessionState.Reconnecting)
        {
            return;
        }

        _connectionLossQueued = false;
        GD.Print($"Network session lost: {_pendingConnectionLossReason}");
        DestroySession();
        ScheduleReconnect(_pendingConnectionLossReason);
    }

    private void ScheduleReconnect(string reason)
    {
        if (_sessionState is SessionState.Disconnected or SessionState.Stopping
            || _reconnectTimer is null)
        {
            return;
        }

        _sessionState = SessionState.Reconnecting;
        _reconnectAttempt++;

        int exponent = Math.Min(_reconnectAttempt - 1, 4);
        double baseDelay = Math.Min(
            InitialReconnectDelaySeconds * Math.Pow(2, exponent),
            MaximumReconnectDelaySeconds);
        double jitteredDelay = baseDelay * _random.RandfRange(
            1.0f - ReconnectJitter,
            1.0f + ReconnectJitter);
        double delay = Math.Min(jitteredDelay, MaximumReconnectDelaySeconds);

        _reconnectTimer.Stop();
        _reconnectTimer.WaitTime = delay;
        _reconnectTimer.Start();

        SetSessionControls(true);
        SetStatus(
            $"{reason} Retrying in {delay:0.0}s (attempt {_reconnectAttempt}). " +
            "Press Cancel to stop.");
        GD.Print($"Reconnect attempt {_reconnectAttempt} scheduled in {delay:0.0}s.");
    }

    private void OnReconnectTimerTimeout()
    {
        if (_sessionState != SessionState.Reconnecting || _networkPeer is not null)
        {
            return;
        }

        _sessionState = SessionState.Connecting;
        StartClientConnection();
    }

    private void OnConnectionAttemptTimedOut()
    {
        if (_sessionState == SessionState.Connecting && _networkPeer is not null)
        {
            QueueLocalConnectionRecovery("Connection attempt timed out.");
        }
    }

    private bool SpawnPlayer(RoomParticipant participant)
    {
        if (_sessionState != SessionState.Connected
            || !Multiplayer.IsServer()
            || _networkPeer is null
            || participant.Role != RoomRoles.Player
            || participant.PeerId <= 0
            || participant.Team is < 0 or > 1
            || participant.Slot < 0
            || participant.Slot >= MaximumPlayersPerTeam)
        {
            return false;
        }

        if (_playersByPeer.ContainsKey(participant.PeerId))
        {
            return true;
        }

        Marker2D spawnPoint = participant.Team == 0
            ? _teamASpawnPoints[participant.Slot]
            : _teamBSpawnPoints[participant.Slot];

        PlayerController player = _playerScene.Instantiate<PlayerController>();
        player.Name = $"Player_{participant.PeerId}";
        player.OwnerPeerId = participant.PeerId;
        player.TeamId = participant.Team;
        player.BodyColor = participant.Team == 0 ? TeamAColor : TeamBColor;
        player.Position = spawnPoint.Position;

        _spawnedPlayers.AddChild(player);
        RegisterPlayer(player);
        return true;
    }

    private void OnPlayerSpawned(Node node)
    {
        if (node is PlayerController player)
        {
            RegisterPlayer(player);
            _roomLobby?.RefreshPresentation();
        }
    }

    private void OnPlayerDespawned(Node node)
    {
        if (node is not PlayerController player)
        {
            return;
        }

        UnregisterPlayer(player);
        if (_playersByPeer.TryGetValue(player.OwnerPeerId, out PlayerController? registeredPlayer)
            && registeredPlayer == player)
        {
            _playersByPeer.Remove(player.OwnerPeerId);
        }

        _roomLobby?.RefreshPresentation();
        UpdateSessionStatus();
    }

    private void RegisterPlayer(PlayerController player)
    {
        if (player.OwnerPeerId <= 0)
        {
            player.OwnerPeerIdChanged -= OnPlayerOwnerPeerIdChanged;
            player.OwnerPeerIdChanged += OnPlayerOwnerPeerIdChanged;
            return;
        }

        if (_playersByPeer.TryGetValue(player.OwnerPeerId, out PlayerController? existingPlayer))
        {
            if (existingPlayer == player)
            {
                return;
            }

            UnregisterPlayer(existingPlayer);
        }

        _playersByPeer[player.OwnerPeerId] = player;
        player.OwnerPeerIdChanged -= OnPlayerOwnerPeerIdChanged;
        player.InputUpdated -= OnPlayerInputUpdated;
        player.InputUpdated += OnPlayerInputUpdated;
        player.ShotRequested -= OnPlayerShotRequested;
        player.ShotRequested += OnPlayerShotRequested;

        _roomLobby?.RefreshPresentation();
        UpdateSessionStatus();
    }

    private void OnPlayerOwnerPeerIdChanged(PlayerController player)
    {
        RegisterPlayer(player);
    }

    private void RemovePlayer(int peerId)
    {
        if (!_playersByPeer.Remove(peerId, out PlayerController? player))
        {
            return;
        }

        UnregisterPlayer(player);

        // MultiplayerSpawner may already have disposed the replicated Player when its peer disconnects.
        if (!GodotObject.IsInstanceValid(player))
        {
            return;
        }

        player.StopSessionProcessing();
        player.QueueFree();
    }

    private void OnPlayerInputUpdated(
        PlayerController player,
        Vector2 localDirection,
        float targetRotation)
    {
        if (_sessionState != SessionState.Connected || !player.IsLocalPlayer)
        {
            return;
        }

        if (Multiplayer.IsServer())
        {
            player.QueueAuthoritativeInput(localDirection, targetRotation);
            return;
        }

        RpcId(1, MethodName.SubmitPlayerInput, localDirection, targetRotation);
    }

    [Rpc(
        MultiplayerApi.RpcMode.AnyPeer,
        CallLocal = false,
        TransferMode = MultiplayerPeer.TransferModeEnum.UnreliableOrdered)]
    private void SubmitPlayerInput(Vector2 localDirection, float targetRotation)
    {
        if (_sessionState != SessionState.Connected || !Multiplayer.IsServer())
        {
            return;
        }

        int senderPeerId = Multiplayer.GetRemoteSenderId();
        if (!_playersByPeer.TryGetValue(senderPeerId, out PlayerController? player)
            || player.OwnerPeerId != senderPeerId)
        {
            return;
        }

        player.QueueAuthoritativeInput(localDirection, targetRotation);
    }

    private void OnMatchActiveChanged(bool active)
    {
        _roundController.SetMatchActive(active);

        if (active)
        {
            _combatNetwork.SetSessionActive(true);
        }
        else
        {
            _combatNetwork.ResetSession();
        }
    }

    private void OnRoomChanged()
    {
        if (_sessionState == SessionState.Connected
            && _networkPeer is not null
            && _roomLobby.IsMatchActive
            && Multiplayer.HasMultiplayerPeer()
            && Multiplayer.IsServer())
        {
            _roundController.BroadcastCurrentPhase();
        }

        UpdateSessionStatus();
    }

    private void UpdateSessionStatus()
    {
        if (_networkPeer is null || _sessionState != SessionState.Connected)
        {
            return;
        }

        string role = Multiplayer.IsServer() ? "Hosting" : "Connected";
        SetStatus($"{role} · {_roomLobby.GetSummary()}.");
    }

    private void CloseSession(string status)
    {
        _sessionState = SessionState.Stopping;
        _connectionLossQueued = false;
        DestroySession();
        _reconnectAttempt = 0;
        _sessionState = SessionState.Disconnected;
        SetSessionControls(false);
        SetStatus(status);
    }

    private bool CreateSession(ENetMultiplayerPeer peer)
    {
        if (_networkPeer is not null)
        {
            CloseEnetPeer(peer, peer.Host);
            return false;
        }

        // Cache Host while the peer is active; GetHost() is invalid after ENet closes it.
        _networkHost = peer.Host;
        _networkPeer = peer;
        Multiplayer.MultiplayerPeer = peer;
        return true;
    }

    private void DestroySession()
    {
        _reconnectTimer?.Stop();
        _connectionTimeoutTimer?.Stop();
        StopSpawnedPlayerProcessing();

        RunCleanupStep("RoomLobby.ResetSession", () => _roomLobby?.ResetSession());
        RunCleanupStep("RoundController.ResetSession", () => _roundController?.ResetSession());
        RunCleanupStep("CombatNetwork.ResetSession", () => _combatNetwork?.ResetSession());

        ReleaseSpawnedPlayers();
        _playersByPeer.Clear();

        ENetMultiplayerPeer? peer = _networkPeer;
        ENetConnection? host = _networkHost;
        _networkPeer = null;
        _networkHost = null;

        RunCleanupStep("detach MultiplayerAPI peer", () =>
        {
            if (Multiplayer.HasMultiplayerPeer())
            {
                Multiplayer.MultiplayerPeer = null;
            }
        });

        if (peer is null)
        {
            RunCleanupStep("dispose ENet host wrapper", () => host?.Dispose());
            return;
        }

        GD.Print("Detaching and closing ENet peer.");
        RunCleanupStep("close ENet peer", () => CloseEnetPeer(peer, host));
        GD.Print("Multiplayer peer detached and ENet resources released.");
    }

    private void StopSpawnedPlayerProcessing()
    {
        if (_spawnedPlayers is null)
        {
            return;
        }

        foreach (Node node in _spawnedPlayers.GetChildren())
        {
            if (node is not PlayerController player || !GodotObject.IsInstanceValid(player))
            {
                continue;
            }

            RunCleanupStep($"stop Player {player.Name}", player.StopSessionProcessing);
        }
    }

    private void ReleaseSpawnedPlayers()
    {
        if (_spawnedPlayers is null)
        {
            return;
        }

        foreach (Node node in _spawnedPlayers.GetChildren())
        {
            if (node is not PlayerController player)
            {
                continue;
            }

            bool isValid = GodotObject.IsInstanceValid(player);
            RunCleanupStep($"unregister Player {player.OwnerPeerId}", () => UnregisterPlayer(player));
            if (isValid)
            {
                RunCleanupStep($"queue Player {player.Name} for deletion", player.QueueFree);
            }
        }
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

    private static void CloseEnetPeer(
        ENetMultiplayerPeer peer,
        ENetConnection? host)
    {
        // The wrapper may already be disposed after a disconnect callback; always attempt peer.Close().
        try
        {
            host?.Dispose();
        }
        finally
        {
            // ENetMultiplayerPeer.Close() destroys its owned ENetConnection when still active.
            peer.Close();
        }
    }

    private void UnregisterPlayer(PlayerController player)
    {
        player.OwnerPeerIdChanged -= OnPlayerOwnerPeerIdChanged;
        player.InputUpdated -= OnPlayerInputUpdated;
        player.ShotRequested -= OnPlayerShotRequested;
        _combatNetwork?.ForgetPlayer(player.OwnerPeerId);
    }

    private PlayerController? ResolvePlayer(int peerId)
    {
        _playersByPeer.TryGetValue(peerId, out PlayerController? player);
        return player;
    }

    private void OnPlayerShotRequested(PlayerController player, long shotId, float aimRotation)
    {
        if (_sessionState != SessionState.Connected
            || _networkPeer is null
            || !_roomLobby.IsMatchActive)
        {
            player.RejectShot(shotId);
            return;
        }

        _combatNetwork.SubmitShot(player, shotId, aimRotation);
    }

    private void SetSessionControls(bool sessionActive)
    {
        _addressInput.Visible = !sessionActive;
        _joinRoleOption.Visible = !sessionActive;
        _hostButton.Visible = !sessionActive;
        _joinButton.Visible = !sessionActive;
        _hostButton.Disabled = sessionActive;
        _joinButton.Disabled = sessionActive;
        _joinRoleOption.Disabled = sessionActive;
        _addressInput.Editable = !sessionActive;
        _disconnectButton.Visible = sessionActive;
        _disconnectButton.Disabled = !sessionActive;
        _sessionPanel.OffsetBottom = sessionActive ? 150.0f : 300.0f;
        _disconnectButton.Text = _sessionState is SessionState.Connecting or SessionState.Reconnecting
            ? "Cancel"
            : "Disconnect";
    }

    private void SetStatus(string message)
    {
        _sessionStatus.Text = message;
    }
}
