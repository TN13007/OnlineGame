using System;
using Godot;

/// <summary>
/// Integrates Room Player reconnect/reservation events with Match identity, Character,
/// Round, Bomb and Host visibility. It does not own any of those systems' state.
/// </summary>
public sealed class RoomPlayerIntegrationController : IDisposable
{
    private RoomLobby _roomLobby;
    private NetworkConnection _networkConnection;
    private MatchController _matchController;
    private RoundController _roundController;
    private MatchCharacterManager _characterManager;
    private BombModeController _bombModeController;
    private BombNetwork _bombNetwork;
    private MatchEconomyNetwork _matchEconomyNetwork;
    private CombatNetwork _combatNetwork;
    private HostPlayerVisibilityCoordinator _hostPlayerVisibility;
    private bool _attached;

    public RoomPlayerIntegrationController(
        RoomLobby roomLobby,
        NetworkConnection networkConnection,
        MatchController matchController,
        RoundController roundController,
        MatchCharacterManager characterManager,
        BombModeController bombModeController,
        BombNetwork bombNetwork,
        MatchEconomyNetwork matchEconomyNetwork,
        CombatNetwork combatNetwork,
        HostPlayerVisibilityCoordinator hostPlayerVisibility)
    {
        _roomLobby = roomLobby;
        _networkConnection = networkConnection;
        _matchController = matchController;
        _roundController = roundController;
        _characterManager = characterManager;
        _bombModeController = bombModeController;
        _bombNetwork = bombNetwork;
        _matchEconomyNetwork = matchEconomyNetwork;
        _combatNetwork = combatNetwork;
        _hostPlayerVisibility = hostPlayerVisibility;
    }

    public void Attach()
    {
        if (_attached) return;
        _roomLobby.PlayerResumed += HandlePlayerResumed;
        _roomLobby.PlayerReservationExpired += HandlePlayerReservationExpired;
        _attached = true;
    }

    public void Dispose()
    {
        if (!_attached) return;
        _roomLobby.PlayerResumed -= HandlePlayerResumed;
        _roomLobby.PlayerReservationExpired -= HandlePlayerReservationExpired;
        _attached = false;

        _roomLobby = null!;
        _networkConnection = null!;
        _matchController = null!;
        _roundController = null!;
        _characterManager = null!;
        _bombModeController = null!;
        _bombNetwork = null!;
        _matchEconomyNetwork = null!;
        _hostPlayerVisibility = null!;
        _combatNetwork = null!;
    }

    public void HandlePeerDisconnected(int peerId)
    {
        if (!_networkConnection.IsServer)
        {
            return;
        }

        _hostPlayerVisibility.RemovePeer(peerId);
        _combatNetwork.ForgetPlayer(peerId);
        if (_matchController.TryGetMatchPlayerId(peerId, out int matchPlayerId))
        {
            Vector2 lastPosition = Vector2.Zero;
            if (_characterManager.TryGetCharacterByPeerId(peerId, out CharacterController? character)
                && character is not null)
            {
                lastPosition = character.GlobalPosition;
            }

            _bombModeController.NotifyParticipantUnavailable(matchPlayerId, lastPosition);
        }

        _bombNetwork.ForgetPeer(peerId);

        // RoomLobby may synchronously complete a pending resume before returning.
        bool playerReserved = _roomLobby.RemovePeer(peerId);
        if (playerReserved)
        {
            _characterManager.SuspendCharacterByPeerId(peerId);
        }
        else
        {
            _characterManager.ReleaseCharacterByPeerId(peerId);
        }
    }

    public bool IsCharacterEliminatedForPresentation(int peerId)
    {
        return _matchController.TryGetMatchPlayerId(peerId, out int matchPlayerId)
            && _roundController.IsEliminated(matchPlayerId);
    }

    public void HandlePlayerResumed(int previousPeerId, int newPeerId)
    {
        if (!_roomLobby.IsMatchActive)
        {
            return;
        }

        _hostPlayerVisibility.RemovePeer(previousPeerId);
        _hostPlayerVisibility.RemovePeer(newPeerId);
        if (!_matchController.TryGetMatchPlayerId(previousPeerId, out int matchPlayerId)
            || !_characterManager.TryGetCharacterByMatchPlayerId(matchPlayerId, out _)
            || !_matchController.TryRebindPeerId(previousPeerId, newPeerId))
        {
            GD.PushError(
                $"[Match][Host] Could not rebind the reserved MatchPlayer {previousPeerId} -> {newPeerId}; its Character or identity binding is missing.");
            return;
        }

        // The same Character is rebound even when the Player was eliminated; Player Domain state blocks gameplay.
        if (!_characterManager.TryRebindCharacter(matchPlayerId, newPeerId, ownerConnected: true))
        {
            GD.PushError(
                $"[Match][Host] MatchPlayerId {matchPlayerId} could not rebind its existing Character to PeerId {newPeerId}.");
        }
        else
        {
            _matchEconomyNetwork.PublishBalanceForMatchPlayer(matchPlayerId);
        }
    }

    public void HandlePlayerReservationExpired(int peerId)
    {
        _hostPlayerVisibility.RemovePeer(peerId);
        if (!_networkConnection.IsServer
            || !_roomLobby.IsMatchActive
            || !_matchController.TryGetMatchPlayerId(peerId, out int matchPlayerId))
        {
            _characterManager.ReleaseCharacterByPeerId(peerId);
            return;
        }

        if (!_matchController.TryMarkForfeited(matchPlayerId))
        {
            return;
        }

        if (_characterManager.TryGetCharacterByMatchPlayerId(matchPlayerId, out CharacterController? character)
            && character is not null)
        {
            _bombModeController.NotifyParticipantUnavailable(matchPlayerId, character.GlobalPosition);
        }

        _bombNetwork.ForgetPeer(peerId);
        // Release before Round can synchronously resolve Combat and end the Match.
        _characterManager.ReleaseCharacterForMatchPlayer(matchPlayerId);
        _roundController.TryMarkEliminated(matchPlayerId);
        _roomLobby.RefreshEliminationPresentation();
    }
}
