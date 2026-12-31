using System;
using Godot;

/// <summary>
/// Translates successful Bomb objective actions into Match Economy rewards.
/// Bomb objective rules and wallet mutation remain owned by their feature runtimes.
/// </summary>
public sealed class BombEconomyIntegration : IDisposable
{
    private readonly BombModeController _bombModeController;
    private readonly NetworkConnection _networkConnection;
    private readonly RoomLobby _roomLobby;
    private readonly RoundController _roundController;
    private readonly MatchController _matchController;
    private bool _attached;

    public BombEconomyIntegration(
        BombModeController bombModeController,
        NetworkConnection networkConnection,
        RoomLobby roomLobby,
        RoundController roundController,
        MatchController matchController)
    {
        _bombModeController = bombModeController ?? throw new ArgumentNullException(nameof(bombModeController));
        _networkConnection = networkConnection ?? throw new ArgumentNullException(nameof(networkConnection));
        _roomLobby = roomLobby ?? throw new ArgumentNullException(nameof(roomLobby));
        _roundController = roundController ?? throw new ArgumentNullException(nameof(roundController));
        _matchController = matchController ?? throw new ArgumentNullException(nameof(matchController));
    }

    public void Attach()
    {
        if (_attached)
        {
            return;
        }

        _bombModeController.SuccessfulActionCompleted += OnSuccessfulActionCompleted;
        _attached = true;
    }

    public void Dispose()
    {
        if (!_attached)
        {
            return;
        }

        _bombModeController.SuccessfulActionCompleted -= OnSuccessfulActionCompleted;
        _attached = false;
    }

    private void OnSuccessfulActionCompleted(BombObjectiveEvent objectiveEvent, int actorMatchPlayerId)
    {
        if (!_networkConnection.IsServer
            || !_roomLobby.IsMatchActive
            || _roundController.CurrentPhase != GameState.RoundPhase.Combat
            || _matchController.Economy is not MatchEconomyRuntime economy
            || economy.ActiveRoundIndex is not int roundIndex)
        {
            return;
        }

        MatchEconomyAction action = objectiveEvent switch
        {
            BombObjectiveEvent.BombPlanted => MatchEconomyAction.BombPlant,
            BombObjectiveEvent.BombDefused => MatchEconomyAction.BombDefuse,
            _ => (MatchEconomyAction)(-1)
        };

        if (action is not (MatchEconomyAction.BombPlant or MatchEconomyAction.BombDefuse))
        {
            return;
        }

        if (!economy.TryRecordBombReward(roundIndex, actorMatchPlayerId, action))
        {
            GD.PushError(
                $"[Economy][Host] Could not record successful Bomb action {objectiveEvent} for MatchPlayerId {actorMatchPlayerId} in Round {roundIndex}.");
        }
    }
}