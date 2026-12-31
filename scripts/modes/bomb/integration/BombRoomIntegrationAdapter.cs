using System;

/// <summary>
/// Composes Bomb Mode setup/lifecycle with its feature Network adapter. Room controllers see
/// only IRoomModeIntegration; Bomb-specific rules and RPC details stay here.
/// </summary>
public sealed class BombRoomIntegrationAdapter : IRoomModeIntegration
{
    private readonly BombMode _bombMode;
    private readonly IRoundMode _roundMode;
    private readonly BombNetwork _bombNetwork;
    private readonly MatchController _matchController;
    private BombModeRuleset? _pendingModeRuleset;

    public BombRoomIntegrationAdapter(
        BombMode bombMode,
        BombNetwork bombNetwork,
        MatchController matchController)
    {
        _bombMode = bombMode ?? throw new ArgumentNullException(nameof(bombMode));
        _roundMode = bombMode;
        _bombNetwork = bombNetwork ?? throw new ArgumentNullException(nameof(bombNetwork));
        _matchController = matchController ?? throw new ArgumentNullException(nameof(matchController));
    }

    public bool TryPrepareMatch(
        RoomModeSetupContext context,
        out MatchRuleset matchRuleset,
        out string error)
    {
        ArgumentNullException.ThrowIfNull(context);
        matchRuleset = null!;

        if (_pendingModeRuleset is not null)
        {
            error = "A previous Mode setup has not been committed or aborted.";
            return false;
        }

        if (!_bombMode.ValidateMapSites(out error))
        {
            return false;
        }

        try
        {
            _pendingModeRuleset = BombModeRuleset.CreatePreset(
                mapId: context.MapId,
                startingAttackerTeamId: _matchController.StartingAttackerTeamId,
                roomRoundTimeSeconds: context.RoundTimeSeconds,
                prepareDurationSeconds: context.PrepareDurationSeconds,
                resultDurationSeconds: context.ResultDurationSeconds);
            matchRuleset = _pendingModeRuleset.MatchRules;
            error = string.Empty;
            return true;
        }
        catch (ArgumentException exception)
        {
            _pendingModeRuleset = null;
            error = exception.Message;
            return false;
        }
    }

    public bool CommitMatchSetup(out string error)
    {
        if (_pendingModeRuleset is null)
        {
            error = "No prepared Bomb Mode ruleset is available to commit.";
            return false;
        }

        try
        {
            _bombMode.ConfigureMatchRules(_pendingModeRuleset);
            _pendingModeRuleset = null;
            error = string.Empty;
            return true;
        }
        catch (InvalidOperationException exception)
        {
            error = exception.Message;
            return false;
        }
    }

    public void AbortMatchSetup()
    {
        _pendingModeRuleset = null;
    }

    public void SetNetworkSessionActive(bool active) => _bombNetwork.SetSessionActive(active);
    public void SetNetworkMatchActive(bool active) => _bombNetwork.SetMatchActive(active);
    public void NotifyParticipantUnavailable(int matchPlayerId) => _roundMode.NotifyParticipantUnavailable(matchPlayerId);
    public void ForgetPeer(int peerId) => _bombNetwork.ForgetPeer(peerId);
    public void BroadcastCurrentSnapshot() => _bombNetwork.BroadcastCurrentSnapshot();
    public void ResetNetworkSession() => _bombNetwork.ResetSession();
}
