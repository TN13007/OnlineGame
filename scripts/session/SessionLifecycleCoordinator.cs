using System;
using Godot;

/// <summary>
/// Owns ordered session teardown and the lifecycle reactions to disconnect, connection loss,
/// and user-requested exit. Subsystems remain responsible for clearing their own state.
/// </summary>
public sealed class SessionLifecycleCoordinator : IDisposable
{
    private readonly ISessionResettable[] _resettables;
    private readonly NetworkConnection _networkConnection;
    private readonly RoomPlayerIntegrationController _roomPlayerIntegration;
    private readonly SessionUiController _sessionUiController;
    private readonly PauseMenuController _pauseMenuController;
    private readonly RoomLobby _roomLobby;
    private bool _attached;

    public SessionLifecycleCoordinator(
        ISessionResettable[] resettables,
        NetworkConnection networkConnection,
        RoomPlayerIntegrationController roomPlayerIntegration,
        SessionUiController sessionUiController,
        PauseMenuController pauseMenuController,
        RoomLobby roomLobby)
    {
        ArgumentNullException.ThrowIfNull(resettables);
        ArgumentNullException.ThrowIfNull(networkConnection);
        ArgumentNullException.ThrowIfNull(roomPlayerIntegration);
        ArgumentNullException.ThrowIfNull(sessionUiController);
        ArgumentNullException.ThrowIfNull(pauseMenuController);
        ArgumentNullException.ThrowIfNull(roomLobby);

        if (resettables.Length == 0)
        {
            throw new ArgumentException("At least one session reset owner is required.", nameof(resettables));
        }

        _resettables = (ISessionResettable[])resettables.Clone();
        for (int index = 0; index < _resettables.Length; index++)
        {
            if (_resettables[index] is null)
            {
                throw new ArgumentException($"Session reset owner at index {index} is null.", nameof(resettables));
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
        foreach (ISessionResettable resettable in _resettables)
        {
            RunCleanupStep(
                $"{resettable.GetType().Name}.ResetSession",
                () =>
                {
                    if (resettable is IResumeTokenPreservingSessionResettable resumeTokenResettable)
                    {
                        resumeTokenResettable.ResetSession(preserveResumeToken);
                    }
                    else
                    {
                        resettable.ResetSession();
                    }
                });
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
