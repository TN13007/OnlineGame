using System;
using System.Collections.Generic;
using Godot;
using Timer = Godot.Timer;

/// <summary>
/// Owns the multiplayer session and composes the arena's networked players.
/// </summary>
public partial class Main : Node2D
{
    private const int ServerPort = 7000;
    private const int MaxRemoteClients = 3;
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

    private static readonly Color[] PlayerColors =
    {
        new(0.2f, 0.72f, 0.92f, 1.0f),
        new(0.92f, 0.32f, 0.28f, 1.0f),
        new(0.42f, 0.82f, 0.48f, 1.0f),
        new(0.86f, 0.68f, 0.25f, 1.0f)
    };

    private readonly Dictionary<int, PlayerController> _playersByPeer = new();
    private readonly Dictionary<int, int> _spawnSlotsByPeer = new();
    private readonly RandomNumberGenerator _random = new();

    private PackedScene _playerScene = null!;
    private MultiplayerSpawner _playerSpawner = null!;
    private Node2D _spawnedPlayers = null!;
    private CombatNetwork _combatNetwork = null!;
    private Marker2D[] _spawnPoints = new Marker2D[4];

    private LineEdit _addressInput = null!;
    private Label _sessionStatus = null!;
    private Button _hostButton = null!;
    private Button _joinButton = null!;
    private Button _disconnectButton = null!;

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
        PackedScene? playerScene = GD.Load<PackedScene>(PlayerScenePath);

        if (playerScene is null)
        {
            _addressInput = GetNode<LineEdit>("CanvasLayer/SessionPanel/Layout/AddressInput");
            _sessionStatus = GetNode<Label>("CanvasLayer/SessionPanel/Layout/SessionStatus");
            _hostButton = GetNode<Button>("CanvasLayer/SessionPanel/Layout/HostButton");
            _joinButton = GetNode<Button>("CanvasLayer/SessionPanel/Layout/JoinButton");
            _disconnectButton = GetNode<Button>("CanvasLayer/SessionPanel/Layout/DisconnectButton");

            _hostButton.Disabled = true;
            _joinButton.Disabled = true;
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
        _combatNetwork.Initialize(ResolvePlayer);

        _spawnPoints[0] = GetNode<Marker2D>("TestArena/SpawnPoints/Spawn1");
        _spawnPoints[1] = GetNode<Marker2D>("TestArena/SpawnPoints/Spawn2");
        _spawnPoints[2] = GetNode<Marker2D>("TestArena/SpawnPoints/Spawn3");
        _spawnPoints[3] = GetNode<Marker2D>("TestArena/SpawnPoints/Spawn4");

        _addressInput = GetNode<LineEdit>("CanvasLayer/SessionPanel/Layout/AddressInput");
        _sessionStatus = GetNode<Label>("CanvasLayer/SessionPanel/Layout/SessionStatus");
        _hostButton = GetNode<Button>("CanvasLayer/SessionPanel/Layout/HostButton");
        _joinButton = GetNode<Button>("CanvasLayer/SessionPanel/Layout/JoinButton");
        _disconnectButton = GetNode<Button>("CanvasLayer/SessionPanel/Layout/DisconnectButton");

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
        _playerSpawner.SpawnLimit = 4;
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

        SetSessionControls(false);
        SetStatus("Disconnected. Host a session or join by IP.");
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
        _combatNetwork.SetSessionActive(true);
        SetSessionControls(true);

        SpawnPlayer(Multiplayer.GetUniqueId());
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

        SpawnPlayer((int)peerId);
        UpdateSessionStatus();
    }

    private void OnPeerDisconnected(long peerId)
    {
        if (_sessionState != SessionState.Connected || !Multiplayer.IsServer())
        {
            return;
        }

        RemovePlayer((int)peerId);
        UpdateSessionStatus();
    }

    private void OnConnectedToServer()
    {
        if (_sessionState is not (SessionState.Connecting or SessionState.Reconnecting))
        {
            return;
        }

        _connectionTimeoutTimer?.Stop();
        _sessionState = SessionState.Connected;
        _combatNetwork.SetSessionActive(true);
        _reconnectAttempt = 0;
        _connectionLossQueued = false;
        SetSessionControls(true);
        SetStatus($"Connected as peer {Multiplayer.GetUniqueId()}. Waiting for players...");
    }

    private void OnConnectionFailed()
    {
        if (_sessionState == SessionState.Connecting)
        {
            QueueConnectionRecovery("Connection attempt failed.");
        }
    }

    private void OnServerDisconnected()
    {
        if (_sessionState == SessionState.Connected)
        {
            QueueConnectionRecovery("The host disconnected.");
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

    private void QueueConnectionRecovery(string reason)
    {
        if (_connectionLossQueued
            || _networkPeer is null
            || _sessionState is SessionState.Disconnected or SessionState.Stopping)
        {
            return;
        }

        _connectionLossQueued = true;
        _pendingConnectionLossReason = reason;
        Callable.From(ProcessConnectionRecovery).CallDeferred();
    }

    private void ProcessConnectionRecovery()
    {
        _connectionLossQueued = false;

        if (_sessionState is not (SessionState.Connecting or SessionState.Connected))
        {
            return;
        }

        GD.Print($"Network session lost: {_pendingConnectionLossReason}");
        _sessionState = SessionState.Reconnecting;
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
            QueueConnectionRecovery("Connection attempt timed out.");
        }
    }

    private void SpawnPlayer(int peerId)
    {
        if (_sessionState != SessionState.Connected
            || !Multiplayer.IsServer()
            || _networkPeer is null
            || _playersByPeer.ContainsKey(peerId))
        {
            return;
        }

        int spawnSlot = FindAvailableSpawnSlot();

        if (spawnSlot < 0)
        {
            GD.PushWarning($"No free player spawn slot for peer {peerId}.");
            return;
        }

        PlayerController player = _playerScene.Instantiate<PlayerController>();
        player.Name = $"Player_{peerId}";
        player.OwnerPeerId = peerId;
        player.BodyColor = PlayerColors[spawnSlot];
        player.Position = _spawnPoints[spawnSlot].Position;

        _spawnedPlayers.AddChild(player);
        _spawnSlotsByPeer[peerId] = spawnSlot;
        RegisterPlayer(player);
    }

    private int FindAvailableSpawnSlot()
    {
        for (int slot = 0; slot < _spawnPoints.Length; slot++)
        {
            if (!_spawnSlotsByPeer.ContainsValue(slot))
            {
                return slot;
            }
        }

        return -1;
    }

    private void OnPlayerSpawned(Node node)
    {
        if (node is PlayerController player)
        {
            RegisterPlayer(player);
        }
    }

    private void OnPlayerDespawned(Node node)
    {
        if (node is not PlayerController player)
        {
            return;
        }

        UnregisterPlayer(player);

        if (player.OwnerPeerId > 0
            && _playersByPeer.TryGetValue(player.OwnerPeerId, out PlayerController? registeredPlayer)
            && registeredPlayer == player)
        {
            _playersByPeer.Remove(player.OwnerPeerId);
            _spawnSlotsByPeer.Remove(player.OwnerPeerId);
        }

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
            _spawnSlotsByPeer.Remove(peerId);
            return;
        }

        UnregisterPlayer(player);
        _spawnSlotsByPeer.Remove(peerId);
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

    private void UpdateSessionStatus()
    {
        if (_networkPeer is null || _sessionState != SessionState.Connected)
        {
            return;
        }

        string role = Multiplayer.IsServer() ? "Hosting" : "Connected";
        SetStatus(
            $"{role} · {_playersByPeer.Count}/4 players. " +
            "Server-authoritative movement and combat.");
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
        _combatNetwork?.SetSessionActive(false);
        _reconnectTimer?.Stop();
        _connectionTimeoutTimer?.Stop();

        GD.Print("Releasing multiplayer session players.");

        if (_spawnedPlayers is not null)
        {
            foreach (Node node in _spawnedPlayers.GetChildren())
            {
                if (node is not PlayerController player)
                {
                    continue;
                }

                player.StopSessionProcessing();
                UnregisterPlayer(player);
                player.QueueFree();
            }
        }

        _playersByPeer.Clear();
        _spawnSlotsByPeer.Clear();
        _combatNetwork?.ResetSession();

        ENetMultiplayerPeer? peer = _networkPeer;
        ENetConnection? host = _networkHost;
        _networkPeer = null;
        _networkHost = null;

        if (peer is null)
        {
            host?.Dispose();
            return;
        }

        GD.Print("Detaching and closing ENet peer.");

        if (Multiplayer.HasMultiplayerPeer())
        {
            Multiplayer.MultiplayerPeer = null;
        }

        CloseEnetPeer(peer, host);
        GD.Print("Multiplayer peer detached and ENet resources released.");
    }

    private static void CloseEnetPeer(
        ENetMultiplayerPeer peer,
        ENetConnection? host)
    {
        // Use the wrapper captured while the peer was active; peer.Host throws after ENet closes.
        host?.Dispose();

        // ENetMultiplayerPeer.Close() destroys its owned ENetConnection when still active.
        peer.Close();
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
        if (_sessionState != SessionState.Connected || _networkPeer is null)
        {
            player.RejectShot(shotId);
            return;
        }

        _combatNetwork.SubmitShot(player, shotId, aimRotation);
    }

    private void SetSessionControls(bool sessionActive)
    {
        _hostButton.Disabled = sessionActive;
        _joinButton.Disabled = sessionActive;
        _addressInput.Editable = !sessionActive;
        _disconnectButton.Disabled = !sessionActive;
        _disconnectButton.Text = _sessionState is SessionState.Connecting or SessionState.Reconnecting
            ? "Cancel"
            : "Disconnect";
    }

    private void SetStatus(string message)
    {
        _sessionStatus.Text = message;
    }
}
