using System;
using System.Collections.Generic;
using Godot;
using Timer = Godot.Timer;

/// <summary>
/// Coordinates shared Round phase, participant lifecycle and sequential RoundResult commitment.
/// Concrete gameplay rules and terminal outcome evaluation belong to the selected IRoundMode.
/// </summary>
public partial class RoundController : Node
{
    [Export(PropertyHint.Range, "0.1,60,0.1")]
    public double PrepareDurationSeconds { get; set; } = 20.0;

    [Export(PropertyHint.Range, "1,600,1")]
    public double CombatDurationSeconds { get; set; } = 120.0;

    [Export(PropertyHint.Range, "0.1,10,0.1")]
    public double ResultDurationSeconds { get; set; } = 2.0;

    public GameState.RoundPhase CurrentPhase =>
        _roundPhase?.CurrentPhase ?? GameState.RoundPhase.Inactive;

    public event Action<GameState.RoundPhase>? PhaseChanged;
    public event Action<int>? RoundResolved;
    public event Action<RoundResult>? RoundResultCommitted;

    private GameState? _gameState;
    private RoundPhase? _roundPhase;
    private RoundTimer? _roundTimer;
    private ArenaState? _arenaState;
    private readonly RoundOutcome _roundOutcome = new();
    private readonly Dictionary<int, RoundParticipantState> _participantStates = new();
    private MatchRoster? _matchRoster;
    private IRoundMode? _roundMode;
    private bool _matchActive;
    private bool _isServer;
    private int _completedRounds;

    public int CompletedRounds => _completedRounds;

    public int CurrentRoundIndex =>
        CurrentPhase == GameState.RoundPhase.Result && _completedRounds > 0
            ? _completedRounds
            : _completedRounds + 1;

    private void AttachRoundMode()
    {
        Node? modeNode = GetNodeOrNull<Node>("Mode");
        if (modeNode is null)
        {
            return;
        }

        if (modeNode is not IRoundMode roundMode)
        {
            GD.PushError("[Round] Child node 'Mode' must implement IRoundMode.");
            return;
        }

        _roundMode = roundMode;
        _roundMode.RoundResultReady += OnModeRoundResultReady;
    }

    private void DetachRoundMode()
    {
        if (_roundMode is not null)
        {
            _roundMode.RoundResultReady -= OnModeRoundResultReady;
            _roundMode = null;
        }
    }

    private void OnModeRoundResultReady(RoundResult result)
    {
        if (!HasServerAuthority() || CurrentPhase != GameState.RoundPhase.Combat)
        {
            return;
        }

        if (!TryCommitRoundResult(result))
        {
            GD.PushWarning(
                $"[Round][Host] Rejected Mode result for Round {result.RoundIndex}; current Round is {CurrentRoundIndex} in {CurrentPhase}.");
        }
    }

    private void BeginModeRound()
    {
        _roundMode?.BeginRound(new RoundModeStartContext(
            CurrentRoundIndex,
            _completedRounds,
            CombatDurationSeconds));
    }

    private void EndModeRound()
    {
        _roundMode?.EndRound();
    }

    public override void _Ready()
    {
        Timer timer = new()
        {
            OneShot = true
        };
        AddChild(timer);

        _roundTimer = new RoundTimer(timer);
        _roundTimer.TimedOut += OnRoundTimerTimeout;
        _arenaState = GetNode<ArenaState>("ArenaState");
        AttachRoundMode();
    }

    public override void _ExitTree()
    {
        EndModeRound();
        DetachRoundMode();
        if (_roundPhase is not null)
        {
            _roundPhase.Changed -= OnGameStatePhaseChanged;
            _roundPhase.Dispose();
            _roundPhase = null;
        }

        if (_roundTimer is not null)
        {
            _roundTimer.TimedOut -= OnRoundTimerTimeout;
            _roundTimer.Dispose();
            _roundTimer = null;
        }
    }

    public void Initialize(
        GameState gameState,
        StaticBody2D teamABarrier,
        StaticBody2D teamBBarrier)
    {
        if (_roundPhase is not null)
        {
            _roundPhase.Changed -= OnGameStatePhaseChanged;
            _roundPhase.Dispose();
        }

        _gameState = gameState ?? throw new ArgumentNullException(nameof(gameState));
        _arenaState?.Initialize(teamABarrier, teamBBarrier);
        _roundPhase = new RoundPhase(_gameState);
        _roundPhase.Changed += OnGameStatePhaseChanged;
    }

    public void SetMatchActive(bool active, MatchRoster? matchRoster = null)
    {
        if (!active)
        {
            ResetSession();
            return;
        }

        if (_matchActive)
        {
            return;
        }

        _isServer = Multiplayer.HasMultiplayerPeer() && Multiplayer.IsServer();
        _completedRounds = 0;
        _participantStates.Clear();
        _matchRoster = null;
        if (_isServer)
        {
            if (matchRoster is null)
            {
                GD.PushError("[Round][Host] Cannot activate a Match without its committed MatchRoster.");
                _isServer = false;
                return;
            }

            _matchRoster = matchRoster;
            foreach (MatchPlayer matchPlayer in matchRoster.Players)
            {
                _participantStates.Add(
                    matchPlayer.MatchPlayerId,
                    new RoundParticipantState(matchPlayer.MatchPlayerId));
            }
        }

        _matchActive = true;
        _roundMode?.SetMatchActive(true);
        if (_isServer)
        {
            StartPrepare();
        }
    }

    /// <summary>
    /// Applies the frozen Match timing snapshot before the Match becomes active.
    /// Main composes Match settings and passes scalar values to avoid a Round -> Match dependency.
    /// </summary>
    public void ConfigureMatchTiming(
        double prepareDurationSeconds,
        double combatDurationSeconds,
        double resultDurationSeconds)
    {
        if (_matchActive)
        {
            throw new InvalidOperationException("Match timing cannot change after the Match becomes active.");
        }

        PrepareDurationSeconds = RequirePositiveDuration(prepareDurationSeconds, nameof(prepareDurationSeconds));
        CombatDurationSeconds = RequirePositiveDuration(combatDurationSeconds, nameof(combatDurationSeconds));
        ResultDurationSeconds = RequirePositiveDuration(resultDurationSeconds, nameof(resultDurationSeconds));
    }

    private static double RequirePositiveDuration(double value, string parameterName)
    {
        if (!double.IsFinite(value) || value <= 0.0)
        {
            throw new ArgumentOutOfRangeException(parameterName, "Duration must be finite and greater than zero.");
        }

        return value;
    }

    public void ResetSession()
    {
        EndModeRound();
        _roundMode?.SetMatchActive(false);
        _matchActive = false;
        _isServer = false;
        _completedRounds = 0;
        _matchRoster = null;
        _participantStates.Clear();
        _roundTimer?.Stop();
        _arenaState?.SetPrepare();
        ApplyPhase(GameState.RoundPhase.Inactive);
    }

    public IReadOnlyList<int> GetPayoutEligibleMatchPlayerIds()
    {
        if (!_isServer || !_matchActive || _matchRoster is null)
        {
            return Array.Empty<int>();
        }

        List<int> participatingMatchPlayerIds = new();
        foreach (MatchPlayer matchPlayer in _matchRoster.Players)
        {
            if (!_matchRoster.IsForfeited(matchPlayer.MatchPlayerId)
                && _participantStates.ContainsKey(matchPlayer.MatchPlayerId))
            {
                participatingMatchPlayerIds.Add(matchPlayer.MatchPlayerId);
            }
        }

        return participatingMatchPlayerIds;
    }

    public bool IsEliminated(int matchPlayerId)
    {
        return _participantStates.TryGetValue(matchPlayerId, out RoundParticipantState? state)
            && state.IsEliminated;
    }

    public bool TryMarkEliminated(int matchPlayerId)
    {
        if (!HasServerAuthority()
            || _matchRoster is null
            || !_participantStates.TryGetValue(matchPlayerId, out RoundParticipantState? state)
            || !state.TryEliminate())
        {
            return false;
        }

        // Preserve elimination throughout every active Match phase. Only Combat may
        // immediately resolve an outcome; Prepare/Result deaths are still Round state.
        if (_roundMode is null
            && CurrentPhase == GameState.RoundPhase.Combat
            && HasTeamWithoutLivingPlayers())
        {
            ResolveCurrentRound();
        }

        return true;
    }

    public bool ResolveCurrentRound()
    {
        if (_roundMode is not null
            || !HasServerAuthority()
            || CurrentPhase != GameState.RoundPhase.Combat
            || _matchRoster is null)
        {
            return false;
        }

        GetLivingPlayerCounts(out int teamAAlive, out int teamBAlive);
        int winnerTeam = _roundOutcome.Resolve(teamAAlive, teamBAlive);
        RoundResult result = winnerTeam is 0 or 1
            ? RoundResult.TeamWin(
                _completedRounds + 1,
                winnerTeam,
                RoundOutcomeReason.TeamCannotContinue)
            : RoundResult.Draw(
                _completedRounds + 1,
                RoundOutcomeReason.BothTeamsCannotContinue);
        return TryCommitRoundResult(result);
    }

    public bool TryCommitRoundResult(RoundResult result)
    {
        if (!HasServerAuthority()
            || CurrentPhase != GameState.RoundPhase.Combat
            || _matchRoster is null
            || result is null
            || result.RoundIndex != _completedRounds + 1)
        {
            return false;
        }

        _completedRounds++;
        _roundTimer?.Stop();
        int winnerTeam = result.WinningTeamId ?? -1;
        PublishPhase(GameState.RoundPhase.Result);
        RoundResolved?.Invoke(winnerTeam);
        RoundResultCommitted?.Invoke(result);
        return true;
    }

    /// <summary>
    /// Returns the Match/Life boundary's current continue decision for a persistent Team.
    /// It is deliberately not inferred from connection state or a client's reported HP.
    /// </summary>
    public bool CanTeamContinue(int teamId)
    {
        if (teamId is not 0 and not 1 || _matchRoster is null)
        {
            return false;
        }

        foreach (MatchPlayer matchPlayer in _matchRoster.Players)
        {
            if (matchPlayer.Team == teamId
                && !_matchRoster.IsForfeited(matchPlayer.MatchPlayerId)
                && _participantStates.TryGetValue(matchPlayer.MatchPlayerId, out RoundParticipantState? state)
                && !state.IsEliminated)
            {
                return true;
            }
        }

        return false;
    }

    private bool HasTeamWithoutLivingPlayers()
    {
        GetLivingPlayerCounts(out int teamAAlive, out int teamBAlive);
        return teamAAlive <= 0 || teamBAlive <= 0;
    }

    private void GetLivingPlayerCounts(out int teamAAlive, out int teamBAlive)
    {
        teamAAlive = 0;
        teamBAlive = 0;
        if (_matchRoster is null)
        {
            return;
        }

        foreach (MatchPlayer matchPlayer in _matchRoster.Players)
        {
            if (_matchRoster.IsForfeited(matchPlayer.MatchPlayerId)
                || !_participantStates.TryGetValue(matchPlayer.MatchPlayerId, out RoundParticipantState? state)
                || state.IsEliminated)
            {
                continue;
            }

            if (matchPlayer.Team == 0)
            {
                teamAAlive++;
            }
            else if (matchPlayer.Team == 1)
            {
                teamBAlive++;
            }
        }
    }

    private void ResetRoundParticipantStates()
    {
        if (_matchRoster is null)
        {
            return;
        }

        foreach (MatchPlayer matchPlayer in _matchRoster.Players)
        {
            if (!_matchRoster.IsForfeited(matchPlayer.MatchPlayerId)
                && _participantStates.TryGetValue(matchPlayer.MatchPlayerId, out RoundParticipantState? state))
            {
                state.ResetForPrepare();
            }
        }
    }

    public void BroadcastCurrentPhase()
    {
        if (!HasServerAuthority())
        {
            return;
        }

        Rpc(MethodName.ReceivePhase, (int)CurrentPhase);
    }

    public override void _PhysicsProcess(double delta)
    {
        if (_roundMode is null
            || !HasServerAuthority()
            || CurrentPhase != GameState.RoundPhase.Combat
            || !double.IsFinite(delta)
            || delta <= 0.0)
        {
            return;
        }

        _roundMode.Tick(new RoundModeTickContext(
            delta,
            CanTeamContinue(0),
            CanTeamContinue(1)));
    }

    private bool HasServerAuthority()
    {
        return _matchActive && _isServer;
    }

    private void StartPrepare()
    {
        if (CurrentPhase != GameState.RoundPhase.Inactive)
        {
            return;
        }

        PublishPhase(GameState.RoundPhase.Prepare);
    }

    private void OnRoundTimerTimeout()
    {
        if (!HasServerAuthority())
        {
            return;
        }

        if (CurrentPhase == GameState.RoundPhase.Prepare)
        {
            PublishPhase(GameState.RoundPhase.Combat);
        }
        else if (CurrentPhase == GameState.RoundPhase.Combat)
        {
            if (_roundMode is null)
            {
                ResolveCurrentRound();
            }
        }
        else if (CurrentPhase == GameState.RoundPhase.Result)
        {
            PublishPhase(GameState.RoundPhase.Prepare);
        }
    }

    private void PublishPhase(GameState.RoundPhase phase)
    {
        if (HasServerAuthority())
        {
            Rpc(MethodName.ReceivePhase, (int)phase);
            return;
        }

        ApplyPhase(phase);
    }

    [Rpc(
        MultiplayerApi.RpcMode.Authority,
        CallLocal = true,
        TransferMode = MultiplayerPeer.TransferModeEnum.Reliable)]
    private void ReceivePhase(int phaseValue)
    {
        if (!_matchActive || !Enum.IsDefined(typeof(GameState.RoundPhase), phaseValue))
        {
            return;
        }

        ApplyPhase((GameState.RoundPhase)phaseValue);
    }

    private void ApplyPhase(GameState.RoundPhase phase)
    {
        _roundPhase?.Apply(phase);
    }

    private void OnGameStatePhaseChanged(
        GameState.RoundPhase previousPhase,
        GameState.RoundPhase currentPhase)
    {
        string peerRole = !_matchActive ? "Local" : _isServer ? "Host" : "Client";
        GD.Print($"[Round][{peerRole}] Phase changed: {previousPhase} -> {currentPhase}.");

        _roundTimer?.Stop();
        if (currentPhase == GameState.RoundPhase.Prepare)
        {
            _arenaState?.SetPrepare();
        }
        else if (currentPhase == GameState.RoundPhase.Combat)
        {
            _arenaState?.SetCombat();
        }
        else
        {
            _arenaState?.SetPrepare();
        }

        if (currentPhase == GameState.RoundPhase.Prepare)
        {
            EndModeRound();
            if (HasServerAuthority())
            {
                ResetRoundParticipantStates();
            }
        }
        else if (currentPhase == GameState.RoundPhase.Combat && HasServerAuthority() && _roundMode is not null)
        {
            BeginModeRound();
        }
        else if (currentPhase is GameState.RoundPhase.Result or GameState.RoundPhase.Inactive)
        {
            EndModeRound();
        }

        if (!HasServerAuthority())
        {
            PhaseChanged?.Invoke(currentPhase);
            return;
        }

        double duration = currentPhase switch
        {
            GameState.RoundPhase.Prepare => PrepareDurationSeconds,
            GameState.RoundPhase.Combat => _roundMode is not null ? 0.0 : CombatDurationSeconds,
            GameState.RoundPhase.Result => ResultDurationSeconds,
            _ => 0.0
        };

        bool timerStarted = duration > 0.0
            && _roundTimer!.Start(duration, _gameState!.PhaseElapsedSeconds);

        // Notify after local phase effects and timer setup. A listener may immediately
        // resolve Combat and transition to Result; nothing from this phase may run afterward.
        PhaseChanged?.Invoke(currentPhase);
        if (_roundMode is null
            && currentPhase == GameState.RoundPhase.Combat
            && CurrentPhase == GameState.RoundPhase.Combat
            && HasTeamWithoutLivingPlayers())
        {
            ResolveCurrentRound();
        }

        if (timerStarted && CurrentPhase == currentPhase)
        {
            GD.Print($"[Round][Host] {currentPhase} countdown started: {_roundTimer!.RemainingSeconds:0.0}s.");
        }
        else if (duration > 0.0 && CurrentPhase == currentPhase)
        {
            OnRoundTimerTimeout();
        }
    }
}
