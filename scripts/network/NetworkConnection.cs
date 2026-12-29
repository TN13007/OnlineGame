using System;
using Godot;
using Timer = Godot.Timer;

/// <summary>
/// Owns the local ENet transport, connection state and reconnect lifecycle.
/// It does not own room membership or gameplay-session cleanup.
/// </summary>
public partial class NetworkConnection : Node
{
    public enum ConnectionState
    {
        Disconnected,
        Connecting,
        Connected,
        Reconnecting,
        Stopping
    }

    private const double ConnectionAttemptTimeoutSeconds = 10.0;
    private const double InitialReconnectDelaySeconds = 1.0;
    private const double MaximumReconnectDelaySeconds = 15.0;
    private const float ReconnectJitter = 0.2f;

    private readonly RandomNumberGenerator _random = new();

    private ENetMultiplayerPeer? _networkPeer;
    private ENetConnection? _networkHost;
    private Timer? _reconnectTimer;
    private Timer? _connectionTimeoutTimer;
    private string _serverAddress = string.Empty;
    private string _pendingConnectionLossReason = string.Empty;
    private int _serverPort = 7000;
    private int _reconnectAttempt;
    private bool _connectionLossQueued;

    public ConnectionState State { get; private set; } = ConnectionState.Disconnected;

    public bool HasPeer => _networkPeer is not null;
    public bool IsConnectionEstablished => State == ConnectionState.Connected;
    public bool IsServer => IsConnectionEstablished && _networkPeer is not null && Multiplayer.IsServer();

    public event Action<ConnectionState>? StateChanged;
    public event Action<string>? StatusChanged;
    public event Action<long>? PeerConnected;
    public event Action<long>? PeerDisconnected;
    public event Action? ConnectedToServer;
    public event Action<string>? ConnectionLost;

    public override void _Ready()
    {
        _reconnectTimer = new Timer { OneShot = true };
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

        Multiplayer.PeerConnected += OnPeerConnected;
        Multiplayer.PeerDisconnected += OnPeerDisconnected;
        Multiplayer.ConnectedToServer += OnConnectedToServer;
        Multiplayer.ConnectionFailed += OnConnectionFailed;
        Multiplayer.ServerDisconnected += OnServerDisconnected;
    }

    public override void _ExitTree()
    {
        Multiplayer.PeerConnected -= OnPeerConnected;
        Multiplayer.PeerDisconnected -= OnPeerDisconnected;
        Multiplayer.ConnectedToServer -= OnConnectedToServer;
        Multiplayer.ConnectionFailed -= OnConnectionFailed;
        Multiplayer.ServerDisconnected -= OnServerDisconnected;

        if (_reconnectTimer is not null)
        {
            _reconnectTimer.Timeout -= OnReconnectTimerTimeout;
        }

        if (_connectionTimeoutTimer is not null)
        {
            _connectionTimeoutTimer.Timeout -= OnConnectionAttemptTimedOut;
        }

        _connectionLossQueued = false;
        StopTimers();
        DestroyTransport();
    }

    public bool StartHost(int port, int maxRemoteClients, out Error error)
    {
        error = Error.Failed;
        if (State != ConnectionState.Disconnected || _networkPeer is not null)
        {
            return false;
        }

        _serverPort = port;
        ENetMultiplayerPeer peer = new();
        error = peer.CreateServer(port, maxRemoteClients);
        if (error != Error.Ok)
        {
            CloseEnetPeer(peer, null);
            return false;
        }

        if (!CreateSession(peer))
        {
            error = Error.Failed;
            return false;
        }

        SetState(ConnectionState.Connected);
        return true;
    }

    public bool StartClient(string address, int port)
    {
        if (State != ConnectionState.Disconnected
            || _networkPeer is not null
            || string.IsNullOrWhiteSpace(address))
        {
            return false;
        }

        _serverAddress = address.Trim();
        _serverPort = port;
        _reconnectAttempt = 0;
        _connectionLossQueued = false;
        SetState(ConnectionState.Connecting);
        StartClientConnection();
        return true;
    }

    public void Disconnect()
    {
        SetState(ConnectionState.Stopping);
        _connectionLossQueued = false;
        _reconnectAttempt = 0;
        StopTimers();
        DestroyTransport();
        SetState(ConnectionState.Disconnected);
        StatusChanged?.Invoke("Disconnected.");
    }

    private void OnPeerConnected(long peerId)
    {
        if (IsServer)
        {
            PeerConnected?.Invoke(peerId);
        }
    }

    private void OnPeerDisconnected(long peerId)
    {
        if (IsServer)
        {
            PeerDisconnected?.Invoke(peerId);
        }
    }

    private void OnConnectedToServer()
    {
        if (State != ConnectionState.Connecting)
        {
            return;
        }

        _connectionTimeoutTimer?.Stop();
        _reconnectAttempt = 0;
        _connectionLossQueued = false;
        SetState(ConnectionState.Connected);
        ConnectedToServer?.Invoke();
    }

    private void OnConnectionFailed()
    {
        if (State == ConnectionState.Connecting)
        {
            QueueConnectionRecovery("Connection attempt failed.");
        }
    }

    private void OnServerDisconnected()
    {
        if (State == ConnectionState.Connected)
        {
            QueueConnectionRecovery("The host disconnected.");
        }
    }

    private void StartClientConnection()
    {
        if (State != ConnectionState.Connecting || _networkPeer is not null)
        {
            return;
        }

        ENetMultiplayerPeer peer = new();
        Error error = peer.CreateClient(_serverAddress, _serverPort);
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

        StatusChanged?.Invoke(
            $"{action} to {_serverAddress}:{_serverPort} over UDP. " +
            $"Connection timeout: {ConnectionAttemptTimeoutSeconds:0}s.");
    }

    private void QueueConnectionRecovery(string reason)
    {
        if (_connectionLossQueued
            || _networkPeer is null
            || State is not (ConnectionState.Connecting or ConnectionState.Connected))
        {
            return;
        }

        _connectionLossQueued = true;
        _pendingConnectionLossReason = reason;
        SetState(ConnectionState.Reconnecting);
        StopTimers();

        // Subscribers clear only this process's replicated gameplay state.
        ConnectionLost?.Invoke(reason);
        Callable.From(ProcessConnectionRecovery).CallDeferred();
    }

    private void ProcessConnectionRecovery()
    {
        if (!_connectionLossQueued || State != ConnectionState.Reconnecting)
        {
            return;
        }

        _connectionLossQueued = false;
        GD.Print($"Network connection lost: {_pendingConnectionLossReason}");
        DestroyTransport();
        ScheduleReconnect(_pendingConnectionLossReason);
    }

    private void ScheduleReconnect(string reason)
    {
        if (State is ConnectionState.Disconnected or ConnectionState.Stopping
            || _reconnectTimer is null)
        {
            return;
        }

        SetState(ConnectionState.Reconnecting);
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

        StatusChanged?.Invoke(
            $"{reason} Retrying in {delay:0.0}s (attempt {_reconnectAttempt}). " +
            "Press Cancel to stop.");
        GD.Print($"Reconnect attempt {_reconnectAttempt} scheduled in {delay:0.0}s.");
    }

    private void OnReconnectTimerTimeout()
    {
        if (State != ConnectionState.Reconnecting || _networkPeer is not null)
        {
            return;
        }

        SetState(ConnectionState.Connecting);
        StartClientConnection();
    }

    private void OnConnectionAttemptTimedOut()
    {
        if (State == ConnectionState.Connecting && _networkPeer is not null)
        {
            QueueConnectionRecovery("Connection attempt timed out.");
        }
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

    private void DestroyTransport()
    {
        ENetMultiplayerPeer? peer = _networkPeer;
        ENetConnection? host = _networkHost;
        if (peer is null && host is null)
        {
            return;
        }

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

    private void StopTimers()
    {
        _reconnectTimer?.Stop();
        _connectionTimeoutTimer?.Stop();
    }

    private void SetState(ConnectionState state)
    {
        if (State == state)
        {
            return;
        }

        State = state;
        StateChanged?.Invoke(state);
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
                $"Network cleanup step '{operation}' failed; continuing teardown. {exception}");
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
}
