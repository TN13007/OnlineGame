using System;
using Godot;

/// <summary>
/// Owns local Escape-menu presentation, input suspension and spectator/menu button actions.
/// Match termination and session teardown are requested from their owning subsystems.
/// </summary>
public sealed class PauseMenuController : IDisposable
{
    private readonly RoomLobby _roomLobby;
    private readonly NetworkConnection _networkConnection;
    private readonly MatchCharacterManager _characterManager;
    private readonly RoomSpectatorIntegrationController _spectatorIntegration;
    private readonly ColorRect _backdrop;
    private readonly PanelContainer _menuPanel;
    private readonly Button _resumeButton;
    private readonly HBoxContainer _spectatorControls;
    private readonly Button _previousButton;
    private readonly Button _nextButton;
    private readonly Button _endMatchButton;
    private readonly Button _leaveRoomButton;
    private bool _menuOpen;
    private bool _attached;

    public event Action? LeaveRoomRequested;

    public PauseMenuController(
        RoomLobby roomLobby,
        NetworkConnection networkConnection,
        MatchCharacterManager characterManager,
        RoomSpectatorIntegrationController spectatorIntegration,
        ColorRect backdrop,
        PanelContainer menuPanel,
        Button resumeButton,
        HBoxContainer spectatorControls,
        Button previousButton,
        Button nextButton,
        Button endMatchButton,
        Button leaveRoomButton)
    {
        _roomLobby = roomLobby ?? throw new ArgumentNullException(nameof(roomLobby));
        _networkConnection = networkConnection ?? throw new ArgumentNullException(nameof(networkConnection));
        _characterManager = characterManager ?? throw new ArgumentNullException(nameof(characterManager));
        _spectatorIntegration = spectatorIntegration ?? throw new ArgumentNullException(nameof(spectatorIntegration));
        _backdrop = backdrop ?? throw new ArgumentNullException(nameof(backdrop));
        _menuPanel = menuPanel ?? throw new ArgumentNullException(nameof(menuPanel));
        _resumeButton = resumeButton ?? throw new ArgumentNullException(nameof(resumeButton));
        _spectatorControls = spectatorControls ?? throw new ArgumentNullException(nameof(spectatorControls));
        _previousButton = previousButton ?? throw new ArgumentNullException(nameof(previousButton));
        _nextButton = nextButton ?? throw new ArgumentNullException(nameof(nextButton));
        _endMatchButton = endMatchButton ?? throw new ArgumentNullException(nameof(endMatchButton));
        _leaveRoomButton = leaveRoomButton ?? throw new ArgumentNullException(nameof(leaveRoomButton));
    }

    public void Attach()
    {
        if (_attached)
        {
            return;
        }

        _resumeButton.Pressed += OnResumePressed;
        _previousButton.Pressed += OnPreviousSpectatorPressed;
        _nextButton.Pressed += OnNextSpectatorPressed;
        _endMatchButton.Pressed += OnEndMatchPressed;
        _leaveRoomButton.Pressed += OnLeaveRoomPressed;
        _roomLobby.MatchActiveChanged += OnMatchActiveChanged;
        _characterManager.CharacterChanged += OnCharacterChanged;
        _attached = true;

        SetMenuOpen(false);
    }

    public void Dispose()
    {
        if (!_attached)
        {
            return;
        }

        _resumeButton.Pressed -= OnResumePressed;
        _previousButton.Pressed -= OnPreviousSpectatorPressed;
        _nextButton.Pressed -= OnNextSpectatorPressed;
        _endMatchButton.Pressed -= OnEndMatchPressed;
        _leaveRoomButton.Pressed -= OnLeaveRoomPressed;
        _roomLobby.MatchActiveChanged -= OnMatchActiveChanged;
        _characterManager.CharacterChanged -= OnCharacterChanged;
        SetMenuOpen(false);
        _attached = false;
    }

    public bool HandleUnhandledInput(InputEvent inputEvent)
    {
        if (!_roomLobby.IsMatchActive
            || inputEvent is not InputEventKey keyEvent
            || keyEvent.Keycode != Key.Escape
            || !keyEvent.Pressed
            || keyEvent.Echo)
        {
            return false;
        }

        SetMenuOpen(!_menuOpen);
        return true;
    }

    public void CloseMenu()
    {
        SetMenuOpen(false);
    }

    private void OnCharacterChanged()
    {
        if (_menuOpen)
        {
            RefreshInputSuspension();
        }
    }

    private void OnMatchActiveChanged(bool active)
    {
        SetMenuOpen(false);
    }

    private void OnResumePressed()
    {
        SetMenuOpen(false);
    }

    private void OnPreviousSpectatorPressed()
    {
        _spectatorIntegration.ChangeTarget(-1);
    }

    private void OnNextSpectatorPressed()
    {
        _spectatorIntegration.ChangeTarget(1);
    }

    private void OnEndMatchPressed()
    {
        if (!_roomLobby.IsMatchActive || !_networkConnection.IsServer)
        {
            return;
        }

        SetMenuOpen(false);
        _roomLobby.RequestMatchEnd();
    }

    private void OnLeaveRoomPressed()
    {
        SetMenuOpen(false);
        LeaveRoomRequested?.Invoke();
    }

    private void SetMenuOpen(bool isOpen)
    {
        if (isOpen && !_roomLobby.IsMatchActive)
        {
            return;
        }

        _menuOpen = isOpen;
        _backdrop.Visible = isOpen;
        _menuPanel.Visible = isOpen;
        bool showSpectatorControls = false;
        if (isOpen)
        {
            bool canChangeSpectatorTarget = _roomLobby.IsLocalSpectator()
                || _roomLobby.IsLocalEliminatedPlayer();
            showSpectatorControls =
                canChangeSpectatorTarget && _spectatorIntegration.HasAvailableTargets;
        }
        _spectatorControls.Visible = showSpectatorControls;
        float menuHalfHeight = showSpectatorControls ? 110.0f : 88.0f;
        _menuPanel.OffsetTop = -menuHalfHeight;
        _menuPanel.OffsetBottom = menuHalfHeight;
        _endMatchButton.Visible = isOpen && _networkConnection.IsServer;
        RefreshInputSuspension();

        if (isOpen)
        {
            Input.MouseMode = Input.MouseModeEnum.Visible;
            _resumeButton.GrabFocus();
        }
    }

    public void RefreshInputSuspension()
    {
        foreach (CharacterController character in _characterManager.Characters)
        {
            if (GodotObject.IsInstanceValid(character))
            {
                character.SetLocalInputBlocked(CharacterInputBlocker.PauseMenu, _menuOpen);
            }
        }
    }
}