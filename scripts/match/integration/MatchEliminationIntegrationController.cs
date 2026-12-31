using System;

/// <summary>
/// Coordinates Character elimination with the current Bomb objective and shared Round state.
/// The Character, Bomb objective and Round remain their respective state owners.
/// </summary>
public sealed class MatchEliminationIntegrationController : IDisposable
{
    private readonly MatchCharacterManager _characterManager;
    private readonly NetworkConnection _networkConnection;
    private readonly RoomLobby _roomLobby;
    private readonly RoundController _roundController;
    private readonly BombModeController _bombModeController;
    private bool _attached;

    public MatchEliminationIntegrationController(
        MatchCharacterManager characterManager,
        NetworkConnection networkConnection,
        RoomLobby roomLobby,
        RoundController roundController,
        BombModeController bombModeController)
    {
        _characterManager = characterManager ?? throw new ArgumentNullException(nameof(characterManager));
        _networkConnection = networkConnection ?? throw new ArgumentNullException(nameof(networkConnection));
        _roomLobby = roomLobby ?? throw new ArgumentNullException(nameof(roomLobby));
        _roundController = roundController ?? throw new ArgumentNullException(nameof(roundController));
        _bombModeController = bombModeController ?? throw new ArgumentNullException(nameof(bombModeController));
    }

    public void Attach()
    {
        if (_attached)
        {
            return;
        }

        _characterManager.CharacterEliminated += OnCharacterEliminated;
        _attached = true;
    }

    public void Dispose()
    {
        if (!_attached)
        {
            return;
        }

        _characterManager.CharacterEliminated -= OnCharacterEliminated;
        _attached = false;
    }

    private void OnCharacterEliminated(int matchPlayerId, CharacterController character)
    {
        if (!_networkConnection.IsServer || !_roomLobby.IsMatchActive)
        {
            return;
        }

        // Bomb must release/cancel objective participation before Round can synchronously resolve.
        _bombModeController.NotifyParticipantUnavailable(matchPlayerId, character.GlobalPosition);
        if (_roundController.TryMarkEliminated(matchPlayerId))
        {
            _roomLobby.RefreshEliminationPresentation();
        }
    }
}