using System.Collections.Generic;
using Godot;

/// <summary>
/// Owns the multiplayer session and composes the arena's networked players.
/// </summary>
public partial class Main : Node2D
{
    private const int ServerPort = 7000;
    private const int MaxRemoteClients = 3;
    private const string PlayerScenePath = "res://scenes/player/player.tscn";

    private static readonly Color[] PlayerColors =
    {
        new(0.2f, 0.72f, 0.92f, 1.0f),
        new(0.92f, 0.32f, 0.28f, 1.0f),
        new(0.42f, 0.82f, 0.48f, 1.0f),
        new(0.86f, 0.68f, 0.25f, 1.0f)
    };

    private readonly Dictionary<int, PlayerController> _playersByPeer = new();
    private readonly Dictionary<int, int> _spawnSlotsByPeer = new();

    private PackedScene _playerScene = null!;
    private MultiplayerSpawner _playerSpawner = null!;
    private Node2D _spawnedPlayers = null!;
    private Marker2D[] _spawnPoints = new Marker2D[4];

    private LineEdit _addressInput = null!;
    private Label _sessionStatus = null!;
    private Button _hostButton = null!;
    private Button _joinButton = null!;
    private Button _disconnectButton = null!;

    private ENetMultiplayerPeer? _networkPeer;

    public override void _Ready()
    {
        PackedScene? playerScene = GD.Load<PackedScene>(PlayerScenePath);

        if (playerScene is null)
        {
            GD.PushError($"Could not load player scene: {PlayerScenePath}");
            return;
        }

        _playerScene = playerScene;
        _playerSpawner = GetNode<MultiplayerSpawner>("PlayerSpawner");
        _spawnedPlayers = GetNode<Node2D>("TestArena/SpawnedPlayers");

        _spawnPoints[0] = GetNode<Marker2D>("TestArena/SpawnPoints/Spawn1");
        _spawnPoints[1] = GetNode<Marker2D>("TestArena/SpawnPoints/Spawn2");
        _spawnPoints[2] = GetNode<Marker2D>("TestArena/SpawnPoints/Spawn3");
        _spawnPoints[3] = GetNode<Marker2D>("TestArena/SpawnPoints/Spawn4");

        _addressInput = GetNode<LineEdit>("CanvasLayer/SessionPanel/Layout/AddressInput");
        _sessionStatus = GetNode<Label>("CanvasLayer/SessionPanel/Layout/SessionStatus");
        _hostButton = GetNode<Button>("CanvasLayer/SessionPanel/Layout/HostButton");
        _joinButton = GetNode<Button>("CanvasLayer/SessionPanel/Layout/JoinButton");
        _disconnectButton = GetNode<Button>("CanvasLayer/SessionPanel/Layout/DisconnectButton");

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

        if (_networkPeer is not null)
        {
            Multiplayer.MultiplayerPeer = null;
            _networkPeer = null;
        }
    }

    private void OnHostPressed()
    {
        if (_networkPeer is not null)
        {
            return;
        }

        ENetMultiplayerPeer peer = new();
        Error error = peer.CreateServer(ServerPort, MaxRemoteClients);

        if (error != Error.Ok)
        {
            SetStatus($"Could not host: {error}");
            return;
        }

        _networkPeer = peer;
        Multiplayer.MultiplayerPeer = peer;
        SetSessionControls(true);

        SpawnPlayer(Multiplayer.GetUniqueId());
        UpdateSessionStatus();
    }

    private void OnJoinPressed()
    {
        if (_networkPeer is not null)
        {
            return;
        }

        string address = _addressInput.Text.Trim();

        if (string.IsNullOrWhiteSpace(address))
        {
            SetStatus("Enter the host's Radmin VPN IPv4 address.");
            return;
        }

        ENetMultiplayerPeer peer = new();
        Error error = peer.CreateClient(address, ServerPort);

        if (error != Error.Ok)
        {
            SetStatus($"Could not connect: {error}");
            return;
        }

        _networkPeer = peer;
        Multiplayer.MultiplayerPeer = peer;
        SetSessionControls(true);
        SetStatus($"Connecting to {address}:{ServerPort} over UDP...");
    }

    private void OnDisconnectPressed()
    {
        CloseSession("Disconnected.");
    }

    private void OnPeerConnected(long peerId)
    {
        if (!Multiplayer.IsServer())
        {
            return;
        }

        SpawnPlayer((int)peerId);
        UpdateSessionStatus();
    }

    private void OnPeerDisconnected(long peerId)
    {
        if (!Multiplayer.IsServer())
        {
            return;
        }

        RemovePlayer((int)peerId);
        UpdateSessionStatus();
    }

    private void OnConnectedToServer()
    {
        SetStatus($"Connected as peer {Multiplayer.GetUniqueId()}. Waiting for players...");
    }

    private void OnConnectionFailed()
    {
        CloseSession("Connection failed. Check the host Radmin IP, UDP port and firewall.");
    }

    private void OnServerDisconnected()
    {
        CloseSession("The host disconnected.");
    }

    private void SpawnPlayer(int peerId)
    {
        if (!Multiplayer.IsServer()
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
        player.SpawnSlot = spawnSlot;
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

        player.OwnerPeerIdChanged -= OnPlayerOwnerPeerIdChanged;
        player.InputUpdated -= OnPlayerInputUpdated;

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

            existingPlayer.InputUpdated -= OnPlayerInputUpdated;
        }

        _playersByPeer[player.OwnerPeerId] = player;
        player.OwnerPeerIdChanged -= OnPlayerOwnerPeerIdChanged;
        player.InputUpdated -= OnPlayerInputUpdated;
        player.InputUpdated += OnPlayerInputUpdated;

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

        player.OwnerPeerIdChanged -= OnPlayerOwnerPeerIdChanged;
        player.InputUpdated -= OnPlayerInputUpdated;
        _spawnSlotsByPeer.Remove(peerId);
        player.QueueFree();
    }

    private void OnPlayerInputUpdated(
        PlayerController player,
        Vector2 localDirection,
        float targetRotation)
    {
        if (!player.IsLocalPlayer)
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
        if (!Multiplayer.IsServer())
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
        if (_networkPeer is null)
        {
            return;
        }

        string role = Multiplayer.IsServer() ? "Hosting" : "Connected";
        SetStatus(
            $"{role} · {_playersByPeer.Count}/4 players. " +
            "Movement and facing only; network combat is not implemented yet.");
    }

    private void CloseSession(string status)
    {
        if (_networkPeer is not null)
        {
            Multiplayer.MultiplayerPeer = null;
            _networkPeer = null;
        }

        foreach (Node player in _spawnedPlayers.GetChildren())
        {
            player.QueueFree();
        }

        _playersByPeer.Clear();
        _spawnSlotsByPeer.Clear();
        SetSessionControls(false);
        SetStatus(status);
    }

    private void SetSessionControls(bool sessionActive)
    {
        _hostButton.Disabled = sessionActive;
        _joinButton.Disabled = sessionActive;
        _addressInput.Editable = !sessionActive;
        _disconnectButton.Disabled = !sessionActive;
    }

    private void SetStatus(string message)
    {
        _sessionStatus.Text = message;
    }
}
