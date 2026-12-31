using System;
using Godot;

/// <summary>
/// Owns ordered session reactions for peer disconnect, connection loss, user exit and reset.
/// Each reset action delegates directly to its actual state owner.
/// </summary>
public sealed class SessionLifecycle : IDisposable
{
    private readonly (string Operation, Action<bool> Reset)[] _resetActions;
    private readonly NetworkConnection _networkConnection;
    private readonly RoomPlayerIntegrationController _roomPlayerIntegration;
    private readonly SessionUiController _sessionUiController;
    private readonly PauseMenuController _pauseMenuController;
    private readonly RoomLobby _roomLobby;
    private bool _attached;

    public SessionLifecycle(
        (string Operation, Action<bool> Reset)[] resetActions,
        NetworkConnection networkConnection,
        RoomPlayerIntegrationController roomPlayerIntegration,
        SessionUiController sessionUiController,
        PauseMenuController pauseMenuController,
        RoomLobby roomLobby)
    {
        ArgumentNullException.ThrowIfNull(resetActions);
        ArgumentNullException.ThrowIfNull(networkConnection);
        ArgumentNullException.ThrowIfNull(roomPlayerIntegration);
        ArgumentNullException.ThrowIfNull(sessionUiController);
        ArgumentNullException.ThrowIfNull(pauseMenuController);
        ArgumentNullException.ThrowIfNull(roomLobby);

        if (resetActions.Length == 0)
        {
            throw new ArgumentException("At least one session reset action is required.", nameof(resetActions));
        }

        _resetActions = ((string Operation, Action<bool> Reset)[])resetActions.Clone();
        for (int index = 0; index < _resetActions.Length; index++)
        {
            (string operation, Action<bool> reset) = _resetActions[index];
            if (string.IsNullOrWhiteSpace(operation) || reset is null)
            {
                throw new ArgumentException(
                    $"Session reset action at index {index} must have an operation name and delegate.",
                    nameof(resetActions));
            }
        }

        _networkConnection = networkConnection;
        _roomPlayerIntegration = roomPlayerIntegration;
        _sessionUiController = sessionUiController;
        _pauseMenuController = pauseMenuController;
        _roomLobby = roomLobby;
    }

    public void Attach()
    {
        if (_attached)
        {
            return;
        }

        _networkConnection.PeerDisconnected += HandlePeerDisconnected;
        _networkConnection.ConnectionLost += HandleConnectionLost;
        _sessionUiController.DisconnectRequested += HandleExitRequested;
        _pauseMenuController.LeaveRoomRequested += HandleExitRequested;
        _attached = true;
    }

    public void Dispose()
    {
        if (!_attached)
        {
            return;
        }

        _networkConnection.PeerDisconnected -= HandlePeerDisconnected;
        _networkConnection.ConnectionLost -= HandleConnectionLost;
        _sessionUiController.DisconnectRequested -= HandleExitRequested;
        _pauseMenuController.LeaveRoomRequested -= HandleExitRequested;
        _attached = false;
    }

    public void HandlePeerDisconnected(long peerId)
    {
        _roomPlayerIntegration.HandlePeerDisconnected((int)peerId);
        _sessionUiController.RefreshSessionStatus();
    }

    public void HandleConnectionLost(string reason)
    {
        ResetSession(preserveResumeToken: true);
        _sessionUiController.SetStatus(reason);
    }

    public void HandleExitRequested()
    {
        _pauseMenuController.CloseMenu();
        _sessionUiController.CloseJoinForm();
        ResetSession(preserveResumeToken: _roomLobby.IsMatchActive);
        _networkConnection.Disconnect();
        _sessionUiController.RefreshSessionControls();
        _sessionUiController.SetStatus("Disconnected.");
    }

    public void ResetSession(bool preserveResumeToken = false)
    {
        foreach ((string operation, Action<bool> reset) in _resetActions)
        {
            RunCleanupStep(operation, () => reset(preserveResumeToken));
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
}
