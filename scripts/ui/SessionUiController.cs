using System;
using Godot;

/// <summary>
/// Owns the local Host/Join/Disconnect interface and projects NetworkConnection status.
/// Session teardown is coordinated by SessionLifecycle; this class owns only the local UI projection.
/// </summary>
public sealed class SessionUiController : IDisposable
{
    private readonly NetworkConnection _networkConnection;
    private readonly RoomLobby _roomLobby;
    private readonly MatchCharacterManager _characterManager;
    private readonly int _serverPort;
    private readonly int _maxRemoteClients;
    private readonly PanelContainer _sessionPanel;
    private readonly LineEdit _addressInput;
    private readonly Label _statusLabel;
    private readonly Button _hostButton;
    private readonly Button _joinButton;
    private readonly Button _disconnectButton;
    private readonly OptionButton _joinRoleOption;
    private bool _joinFormOpen;
    private bool _attached;

    public event Action? DisconnectRequested;

    public SessionUiController(
        NetworkConnection networkConnection,
        RoomLobby roomLobby,
        MatchCharacterManager characterManager,
        int serverPort,
        int maxRemoteClients,
        PanelContainer sessionPanel,
        LineEdit addressInput,
        Label statusLabel,
        Button hostButton,
        Button joinButton,
        Button disconnectButton,
        OptionButton joinRoleOption)
    {
        _networkConnection = networkConnection ?? throw new ArgumentNullException(nameof(networkConnection));
        _roomLobby = roomLobby ?? throw new ArgumentNullException(nameof(roomLobby));
        _characterManager = characterManager ?? throw new ArgumentNullException(nameof(characterManager));
        _serverPort = serverPort;
        _maxRemoteClients = maxRemoteClients;
        _sessionPanel = sessionPanel ?? throw new ArgumentNullException(nameof(sessionPanel));
        _addressInput = addressInput ?? throw new ArgumentNullException(nameof(addressInput));
        _statusLabel = statusLabel ?? throw new ArgumentNullException(nameof(statusLabel));
        _hostButton = hostButton ?? throw new ArgumentNullException(nameof(hostButton));
        _joinButton = joinButton ?? throw new ArgumentNullException(nameof(joinButton));
        _disconnectButton = disconnectButton ?? throw new ArgumentNullException(nameof(disconnectButton));
        _joinRoleOption = joinRoleOption ?? throw new ArgumentNullException(nameof(joinRoleOption));
    }

    public void Attach()
    {
        if (_attached)
        {
            return;
        }

        _hostButton.Pressed += OnHostPressed;
        _joinButton.Pressed += OnJoinPressed;
        _disconnectButton.Pressed += OnDisconnectPressed;
        _networkConnection.StateChanged += OnConnectionStateChanged;
        _networkConnection.StatusChanged += OnConnectionStatusChanged;
        _networkConnection.PeerConnected += OnPeerConnected;
        _networkConnection.ConnectedToServer += OnConnectedToServer;
        _roomLobby.MatchActiveChanged += OnMatchActiveChanged;
        _roomLobby.RoomChanged += OnRoomChanged;
        _characterManager.CharacterChanged += RefreshSessionStatus;
        _attached = true;

        RefreshSessionControls();
    }

    public void Dispose()
    {
        if (!_attached)
        {
            return;
        }

        _hostButton.Pressed -= OnHostPressed;
        _joinButton.Pressed -= OnJoinPressed;
        _disconnectButton.Pressed -= OnDisconnectPressed;
        _networkConnection.StateChanged -= OnConnectionStateChanged;
        _networkConnection.StatusChanged -= OnConnectionStatusChanged;
        _networkConnection.PeerConnected -= OnPeerConnected;
        _networkConnection.ConnectedToServer -= OnConnectedToServer;
        _roomLobby.MatchActiveChanged -= OnMatchActiveChanged;
        _roomLobby.RoomChanged -= OnRoomChanged;
        _characterManager.CharacterChanged -= RefreshSessionStatus;
        _attached = false;
    }

    public void SetStatus(string message)
    {
        _statusLabel.Text = message;
    }

    public void RefreshSessionStatus()
    {
        if (!_networkConnection.IsConnectionEstablished || !_networkConnection.HasPeer)
        {
            return;
        }

        SetStatus(_networkConnection.IsServer ? "Hosting." : "Connected.");
    }

    public void RefreshSessionControls()
    {
        bool sessionActive = _networkConnection.State is not NetworkConnection.ConnectionState.Disconnected
            and not NetworkConnection.ConnectionState.Stopping;
        _sessionPanel.Visible = !_roomLobby.IsMatchActive;
        bool showJoinForm = !sessionActive && _joinFormOpen;

        _addressInput.Visible = showJoinForm;
        _joinRoleOption.Visible = showJoinForm;
        _hostButton.Visible = !sessionActive && !_joinFormOpen;
        _joinButton.Visible = !sessionActive;
        _hostButton.Disabled = sessionActive || _joinFormOpen;
        _joinButton.Disabled = sessionActive;
        _joinButton.Text = _joinFormOpen ? "Connect" : "Join room";
        _joinRoleOption.Disabled = sessionActive;
        _addressInput.Editable = !sessionActive && _joinFormOpen;

        _disconnectButton.Visible = sessionActive || _joinFormOpen;
        _disconnectButton.Disabled = !sessionActive && !_joinFormOpen;
        _disconnectButton.Text = !sessionActive && _joinFormOpen
            ? "Back"
            : _networkConnection.State is NetworkConnection.ConnectionState.Connecting or NetworkConnection.ConnectionState.Reconnecting
                ? "Cancel"
                : "Disconnect";

        _sessionPanel.OffsetBottom = sessionActive
            ? 150.0f
            : _joinFormOpen
                ? 250.0f
                : 180.0f;
    }

    public void CloseJoinForm()
    {
        _joinFormOpen = false;
        RefreshSessionControls();
    }

    private void OnHostPressed()
    {
        _joinFormOpen = false;
        if (!_networkConnection.StartHost(_serverPort, _maxRemoteClients, out Error error))
        {
            SetStatus("Could not host: " + error);
            RefreshSessionControls();
            return;
        }

        _roomLobby.CreateHostRoom(_networkConnection.Multiplayer.GetUniqueId());
        RefreshSessionStatus();
        RefreshSessionControls();
    }

    private void OnJoinPressed()
    {
        if (_networkConnection.State != NetworkConnection.ConnectionState.Disconnected)
        {
            return;
        }

        if (!_joinFormOpen)
        {
            _joinFormOpen = true;
            RefreshSessionControls();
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

        if (!_networkConnection.StartClient(address, _serverPort))
        {
            SetStatus("Could not start the connection.");
        }
    }

    private void OnDisconnectPressed()
    {
        if (_networkConnection.State == NetworkConnection.ConnectionState.Disconnected
            && _joinFormOpen)
        {
            CloseJoinForm();
            SetStatus("Not connected.");
            return;
        }

        DisconnectRequested?.Invoke();
    }

    private void OnPeerConnected(long peerId)
    {
        if (_networkConnection.IsServer)
        {
            RefreshSessionStatus();
        }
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
        SetStatus("Connected as peer " + _networkConnection.Multiplayer.GetUniqueId()
            + ". Requesting room access...");
    }

    private void OnConnectionStateChanged(NetworkConnection.ConnectionState state)
    {
        RefreshSessionControls();
    }

    private void OnConnectionStatusChanged(string message)
    {
        SetStatus(message);
    }

    private void OnMatchActiveChanged(bool active)
    {
        RefreshSessionControls();
    }

    private void OnRoomChanged()
    {
        RefreshSessionControls();
        RefreshSessionStatus();
    }
}