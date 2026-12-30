using System;
using System.Collections.Generic;
using System.Linq;
using Godot;

/// <summary>
/// Coordinates Room role/eligibility with Character cameras and Host visibility targets.
/// Main keeps only the stable RPC endpoint wrapper for the existing Main node path.
/// </summary>
public sealed class RoomSpectatorIntegrationController : IDisposable
{
    private Node _rpcNode;
    private RoomLobby _roomLobby;
    private NetworkConnection _networkConnection;
    private MatchCharacterManager _characterManager;
    private HostPlayerVisibilityCoordinator _hostPlayerVisibility;
    private Func<int, bool> _isCharacterEliminated;

    private int _spectatorTargetPeerId;
    private int _lastSubmittedSpectatorTargetPeerId;
    private bool _lastMatchActiveState;
    private bool _attached;

    public RoomSpectatorIntegrationController(
        Node rpcNode,
        RoomLobby roomLobby,
        NetworkConnection networkConnection,
        MatchCharacterManager characterManager,
        HostPlayerVisibilityCoordinator hostPlayerVisibility,
        Func<int, bool> isCharacterEliminated)
    {
        _rpcNode = rpcNode;
        _roomLobby = roomLobby;
        _networkConnection = networkConnection;
        _characterManager = characterManager;
        _hostPlayerVisibility = hostPlayerVisibility;
        _isCharacterEliminated = isCharacterEliminated;
    }

    public void Attach()
    {
        if (_attached) return;
        _roomLobby.SpectatorTargetChangeRequested += OnSpectatorTargetChangeRequested;
        _attached = true;
    }

    public void Dispose()
    {
        if (!_attached) return;
        _roomLobby.SpectatorTargetChangeRequested -= OnSpectatorTargetChangeRequested;
        _attached = false;

        _rpcNode = null!;
        _roomLobby = null!;
        _networkConnection = null!;
        _characterManager = null!;
        _hostPlayerVisibility = null!;
        _isCharacterEliminated = null!;
    }

    public void Refresh()
    {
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

        foreach (CharacterController character in _characterManager.Characters)
        {
            if (GodotObject.IsInstanceValid(character))
            {
                character.SetSpectatorCameraActive(character.ControlBinding.OwnerPeerId == _spectatorTargetPeerId);
            }
        }

        SubmitSpectatorTarget(_spectatorTargetPeerId);
    }

    public bool HasAvailableTargets => GetAvailableSpectatorTargets().Count > 0;

    public void ChangeTarget(int direction)
    {
        OnSpectatorTargetChangeRequested(direction);
    }

    public void HandleTargetRequest(int senderPeerId, int targetPeerId)
    {
        if (!_networkConnection.IsServer || !_roomLobby.IsMatchActive)
        {
            return;
        }

        if (IsSpectatorTargetAllowed(senderPeerId, targetPeerId))
        {
            _hostPlayerVisibility.SetSpectatorTarget(senderPeerId, targetPeerId);
        }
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
        Refresh();
        _roomLobby.ShowSpectatorTarget(_spectatorTargetPeerId);
    }

    public void SetMatchActive(bool active)
    {
        if (_lastMatchActiveState != active)
        {
            _lastMatchActiveState = active;
            _spectatorTargetPeerId = 0;
            _lastSubmittedSpectatorTargetPeerId = 0;
        }

        Refresh();
    }

    private List<int> GetAvailableSpectatorTargets()
    {
        return _roomLobby.IsLocalEliminatedPlayer()
            ? _roomLobby.GetLivingTeammatePeerIds(_rpcNode.Multiplayer.GetUniqueId())
            : _roomLobby.GetLivingPlayerPeerIds();
    }

    private void DisableSpectatorCameras()
    {
        foreach (CharacterController character in _characterManager.Characters)
        {
            if (GodotObject.IsInstanceValid(character))
            {
                character.SetSpectatorCameraActive(false);
            }
        }
    }

    private void SubmitSpectatorTarget(int targetPeerId)
    {
        if (!_roomLobby.IsMatchActive
            || !_rpcNode.Multiplayer.HasMultiplayerPeer()
            || (!_roomLobby.IsLocalSpectator() && !_roomLobby.IsLocalEliminatedPlayer()))
        {
            return;
        }

        int observerPeerId = _rpcNode.Multiplayer.GetUniqueId();
        if (_rpcNode.Multiplayer.IsServer())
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
        _rpcNode.RpcId(1, new StringName("RequestSpectatorTarget"), targetPeerId);
    }

    private bool IsSpectatorTargetAllowed(int observerPeerId, int targetPeerId)
    {
        RoomParticipant? observer = _roomLobby.GetParticipantSnapshot()
            .FirstOrDefault(participant => participant.PeerId == observerPeerId && participant.IsConnected);
        if (observer is null)
        {
            return false;
        }

        bool canSpectate = observer.Role == RoomRoles.Spectator
            || (observer.Role == RoomRoles.Player && _isCharacterEliminated(observerPeerId));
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

        return targetAllowed && _characterManager.ResolveCharacter(targetPeerId) is not null;
    }
}
