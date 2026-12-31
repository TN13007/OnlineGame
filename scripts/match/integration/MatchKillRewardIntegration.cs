using System;

/// <summary>
/// Converts an authoritative Character-killed event into the active Match Economy reward.
/// </summary>
public sealed class MatchKillRewardIntegration : IDisposable
{
    private readonly MatchCharacterManager _characterManager;
    private readonly NetworkConnection _networkConnection;
    private readonly RoomLobby _roomLobby;
    private readonly RoundController _roundController;
    private readonly MatchController _matchController;
    private bool _attached;

    public MatchKillRewardIntegration(
        MatchCharacterManager characterManager,
        NetworkConnection networkConnection,
        RoomLobby roomLobby,
        RoundController roundController,
        MatchController matchController)
    {
        _characterManager = characterManager ?? throw new ArgumentNullException(nameof(characterManager));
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

        _characterManager.CharacterKilled += OnCharacterKilled;
        _attached = true;
    }

    public void Dispose()
    {
        if (!_attached)
        {
            return;
        }

        _characterManager.CharacterKilled -= OnCharacterKilled;
        _attached = false;
    }

    private void OnCharacterKilled(int victimMatchPlayerId, DamageInfo damageInfo)
    {
        if (!_networkConnection.IsServer
            || !_roomLobby.IsMatchActive
            || _roundController.CurrentPhase != GameState.RoundPhase.Combat
            || _matchController.Economy is not MatchEconomyRuntime economy
            || economy.ActiveRoundIndex is not int roundIndex)
        {
            return;
        }

        economy.TryRecordKillReward(
            roundIndex,
            damageInfo.SourceMatchPlayerId,
            victimMatchPlayerId,
            damageInfo.SourceItemId);
    }
}