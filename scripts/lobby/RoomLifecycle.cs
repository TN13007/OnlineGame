public sealed class RoomLifecycle
{
    public const string LobbyPhase = "Lobby";
    public const string MatchPhase = "Match";

    private bool _transitionPending;
    private bool _pendingStart;

    public bool IsSessionActive { get; private set; }
    public string Phase { get; private set; } = LobbyPhase;
    public bool IsMatchActive => IsSessionActive && Phase == MatchPhase;

    public void CreateHostRoom()
    {
        IsSessionActive = true;
        Phase = LobbyPhase;
        _transitionPending = false;
        _pendingStart = false;
    }

    public void BeginClientSession()
    {
        if (IsSessionActive)
        {
            return;
        }

        IsSessionActive = true;
        Phase = LobbyPhase;
        _transitionPending = false;
        _pendingStart = false;
    }

    public void ApplySnapshot(string phase)
    {
        IsSessionActive = true;
        Phase = phase;
        _transitionPending = false;
        _pendingStart = false;
    }

    public bool TryBeginStart()
    {
        if (!IsSessionActive || Phase != LobbyPhase || _transitionPending)
        {
            return false;
        }

        _transitionPending = true;
        _pendingStart = true;
        return true;
    }

    public bool CompleteStart(bool succeeded)
    {
        if (!_transitionPending || !_pendingStart)
        {
            return false;
        }

        _transitionPending = false;
        _pendingStart = false;
        if (succeeded)
        {
            Phase = MatchPhase;
        }

        return true;
    }

    public bool TryBeginEnd()
    {
        if (!IsSessionActive || Phase != MatchPhase || _transitionPending)
        {
            return false;
        }

        _transitionPending = true;
        _pendingStart = false;
        return true;
    }

    public bool CompleteEnd(bool succeeded)
    {
        if (!_transitionPending || _pendingStart)
        {
            return false;
        }

        _transitionPending = false;
        if (succeeded)
        {
            Phase = LobbyPhase;
        }

        return true;
    }

    public void ResetSession()
    {
        IsSessionActive = false;
        Phase = LobbyPhase;
        _transitionPending = false;
        _pendingStart = false;
    }
}
