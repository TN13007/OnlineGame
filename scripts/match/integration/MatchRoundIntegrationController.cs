using System;
using System.Collections.Generic;
using Godot;

/// <summary>
/// Coordinates Match-scoped work around Round phase changes while preserving the
/// existing order between Economy, Bomb lifecycle and Character preparation.
/// </summary>
public sealed class MatchRoundIntegrationController : IDisposable
{
    private readonly RoundController _roundController;
    private readonly NetworkConnection _networkConnection;
    private readonly RoomLobby _roomLobby;
    private readonly MatchController _matchController;
    private readonly MatchCharacterManager _characterManager;
    private readonly BombComposition _bombComposition;
    private readonly RoomSpectatorIntegrationController _spectatorIntegration;
    private readonly Func<int, int, Vector2> _resolveSpawnPosition;
    private bool _attached;

    public MatchRoundIntegrationController(
        RoundController roundController,
        NetworkConnection networkConnection,
        RoomLobby roomLobby,
        MatchController matchController,
        MatchCharacterManager characterManager,
        BombComposition bombComposition,
        RoomSpectatorIntegrationController spectatorIntegration,
        Func<int, int, Vector2> resolveSpawnPosition)
    {
        _roundController = roundController ?? throw new ArgumentNullException(nameof(roundController));
        _networkConnection = networkConnection ?? throw new ArgumentNullException(nameof(networkConnection));
        _roomLobby = roomLobby ?? throw new ArgumentNullException(nameof(roomLobby));
        _matchController = matchController ?? throw new ArgumentNullException(nameof(matchController));
        _characterManager = characterManager ?? throw new ArgumentNullException(nameof(characterManager));
        _bombComposition = bombComposition ?? throw new ArgumentNullException(nameof(bombComposition));
        _spectatorIntegration = spectatorIntegration ?? throw new ArgumentNullException(nameof(spectatorIntegration));
        _resolveSpawnPosition = resolveSpawnPosition ?? throw new ArgumentNullException(nameof(resolveSpawnPosition));
    }

    public void Attach()
    {
        if (_attached)
        {
            return;
        }

        _roundController.PhaseChanged += OnPhaseChanged;
        _attached = true;
    }

    public void Dispose()
    {
        if (!_attached)
        {
            return;
        }

        _roundController.PhaseChanged -= OnPhaseChanged;
        _attached = false;
    }

    private void OnPhaseChanged(GameState.RoundPhase phase)
    {
        if (_networkConnection.IsServer
            && _roomLobby.IsMatchActive
            && phase == GameState.RoundPhase.Combat)
        {
            int roundIndex = _matchController.PlayedRounds + 1;
            if (_matchController.Economy is not MatchEconomyRuntime economy
                || !economy.BeginRound(roundIndex))
            {
                AbortActiveMatch(
                    $"[Economy][Host] Could not begin rewards for Round {roundIndex}; aborting Match to prevent an unsettled Round.");
                return;
            }
        }

        // Preserve the original sequence: Economy begins, Bomb changes phase, then
        // existing Characters are reset for Prepare.
        if (_roomLobby.IsMatchActive)
        {
            _bombComposition.ApplyRoundPhase(phase);
        }

        if (!_networkConnection.IsServer
            || !_roomLobby.IsMatchActive
            || phase != GameState.RoundPhase.Prepare)
        {
            return;
        }

        MatchRoster? roster = _matchController.Roster;
        if (roster is null)
        {
            GD.PushError("[Round][Host] Prepare started without a committed MatchRoster.");
            return;
        }

        List<RoomParticipant> participants = _roomLobby.GetPlayerSnapshot();
        foreach (MatchPlayer matchPlayer in roster.Players)
        {
            if (roster.IsForfeited(matchPlayer.MatchPlayerId)
                || !_matchController.TryGetPeerId(matchPlayer.MatchPlayerId, out int peerId))
            {
                continue;
            }

            RoomParticipant? participant = participants.Find(item => item.PeerId == peerId);
            if (participant is null)
            {
                continue;
            }

            Vector2 spawnPosition = _resolveSpawnPosition(matchPlayer.Team, matchPlayer.Slot);
            if (!_characterManager.ResetCharacterForRound(
                matchPlayer.MatchPlayerId,
                matchPlayer.Team,
                spawnPosition,
                participant.IsConnected))
            {
                GD.PushError(
                    $"[Round][Host] Prepare could not reset the existing Character for MatchPlayerId {matchPlayer.MatchPlayerId}.");
            }
        }

        _roomLobby.RefreshEliminationPresentation();
        _spectatorIntegration.Refresh();
    }

    private void AbortActiveMatch(string reason)
    {
        GD.PushError(reason);
        if (_roomLobby.IsMatchActive)
        {
            _roomLobby.RequestMatchEnd();
        }
    }
}