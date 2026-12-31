/// <summary>
/// Room-facing integration boundary for one selected Mode and its feature-specific adapters.
/// Room controllers depend on this contract, never on a concrete Mode or Network class.
/// </summary>
public interface IRoomModeIntegration
{
    bool TryPrepareMatch(RoomModeSetupContext context, out MatchRuleset matchRuleset, out string error);
    bool CommitMatchSetup(out string error);
    void AbortMatchSetup();
    void SetNetworkSessionActive(bool active);
    void SetNetworkMatchActive(bool active);
    void NotifyParticipantUnavailable(int matchPlayerId);
    void ForgetPeer(int peerId);
    void BroadcastCurrentSnapshot();
    void ResetNetworkSession();
}
