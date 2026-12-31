using System;
using System.Collections.Generic;
using Godot;
using Timer = Godot.Timer;

/// <summary>
/// Coordinates round phase, timers and its low-level outcome, reset and arena systems.
/// GameState remains the shared read-only snapshot consumed by other systems.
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
    public event Action<BombEntityEvent, int>? BombActionCompleted;
    public event Action<BombModeSnapshot>? BombSnapshotReady;

    private GameState? _gameState;
    private RoundPhase? _roundPhase;
    private RoundTimer? _roundTimer;
    private ArenaState? _arenaState;
    private readonly RoundOutcome _roundOutcome = new();
    private readonly Dictionary<int, RoundParticipantState> _participantStates = new();
    private MatchRoster? _matchRoster;
    private BombMode? _bombMode;
    private BombEntity? _activeBombEntity;
    private BombRoundOutcomeEvaluator _bombOutcomeEvaluator = new();
    private RoleAssignmentRules? _bombRoleAssignment;
    private BombRoundTerminalEvent _pendingBombTerminalEvent;
    private double _bombCombatRemainingSeconds;
    private bool _matchActive;
    private bool _isServer;
    private bool _combatResolutionOwnedExternally;
    private int _completedRounds;

    public int CompletedRounds => _completedRounds;

    public int CurrentRoundIndex =>
        CurrentPhase == GameState.RoundPhase.Result && _completedRounds > 0
            ? _completedRounds
            : _completedRounds + 1;

    public double RemainingCombatSeconds =>
        _bombMode is not null ? _bombCombatRemainingSeconds : _roundTimer?.RemainingSeconds ?? 0.0;

    public bool InitializeBombMode(
        MatchController matchController,
        MatchCharacterManager characterManager,
        IEnumerable<BombSiteArea> bombSites,
        Marker2D? bombSpawnPoint,
        BombWorldObject worldObject)
    {
        if (_bombMode is null)
        {
            throw new InvalidOperationException("RoundController has no child BombMode runtime.");
        }

        if (_bombMode.SnapshotReady is not null)
        {
            // The event is subscribed once by RoundController; reinitialization is not supported.
        }

        _bombMode.SnapshotReady += OnBombModeSnapshotReady;
        return _bombMode.Initialize(
            matchController,
            characterManager,
            bombSites,
            bombSpawnPoint,
            worldObject);
    }

    private void OnBombModeSnapshotReady(BombModeSnapshot snapshot)
    {
        BombSnapshotReady?.Invoke(snapshot);
    }

    public bool ValidateBombMapSites(out string error)
    {
        if (_bombMode is null)
        {
            error = "RoundController has no child BombMode runtime.";
            return false;
        }

        return _bombMode.ValidateMapSites(out error);
    }

    public void ConfigureBombModeRules(BombModeRuleset ruleset)
    {
        if (_matchActive)
        {
            throw new InvalidOperationException("Bomb Mode rules cannot change during an active Match.");
        }

        ArgumentNullException.ThrowIfNull(ruleset);
        if (_bombMode is null)
        {
            throw new InvalidOperationException("RoundController has no child BombMode runtime.");
        }

        _bombMode.ConfigureMatchRules(ruleset);
        _bombRoleAssignment = ruleset.MatchRules.RoleAssignment;
    }

    public void NotifyBombParticipantUnavailable(int matchPlayerId, Vector2 lastAuthoritativePosition)
    {
        _bombMode?.NotifyParticipantUnavailable(matchPlayerId, lastAuthoritativePosition);
    }

    public void SetBombInteractionHeld(int matchPlayerId, bool isHeld)
    {
        if (HasServerAuthority() && CurrentPhase == GameState.RoundPhase.Combat)
        {
            _bombMode?.SetInteractionHeld(matchPlayerId, isHeld);
        }
    }

    public bool TryDropBomb(int matchPlayerId)
    {
        return HasServerAuthority()
            && CurrentPhase == GameState.RoundPhase.Combat
            && _bombMode?.TryDropBomb(matchPlayerId) == true;
    }

    public BombModeSnapshot CreateBombSnapshot()
    {
        return _bombMode?.CreateSnapshot(CurrentRoundIndex, _bombCombatRemainingSeconds)
            ?? BombModeSnapshot.Inactive(CurrentRoundIndex);
    }

    public void ApplyBombSnapshot(BombModeSnapshot snapshot)
    {
        _bombMode?.ApplyReplicatedSnapshot(snapshot);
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
        _bombMode = GetNodeOrNull<BombMode>("BombMode");
    }

    public override void _ExitTree()
    {
        if (_bombMode is not null)
        {
            _bombMode.SnapshotReady -= OnBombModeSnapshotReady;
        }

        EndBombRound();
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
        _bombMode?.SetMatchActive(true);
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

    public void SetCombatResolutionOwnedExternally(bool enabled)
    {
        _combatResolutionOwnedExternally = enabled;
        if (enabled && CurrentPhase == GameState.RoundPhase.Combat)
        {
            _roundTimer?.Stop();
        }
    }

    public void ResetSession()
    {
        EndBombRound();
        _bombMode?.SetMatchActive(false);
        _matchActive = false;
        _isServer = false;
        _combatResolutionOwnedExternally = false;
        _completedRounds = 0;
        _bombCombatRemainingSeconds = 0.0;
        _pendingBombTerminalEvent = BombRoundTerminalEvent.None;
        _bombRoleAssignment = null;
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
        if (_bombMode is null
            && !_combatResolutionOwnedExternally
            && CurrentPhase == GameState.RoundPhase.Combat
            && HasTeamWithoutLivingPlayers())
        {
            ResolveCurrentRound();
        }

        return true;
    }

    public bool ResolveCurrentRound()
    {
        if (_bombMode is not null
            || _combatResolutionOwnedExternally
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
        if (_bombMode is null
            || _activeBombEntity is null
            || !HasServerAuthority()
            || CurrentPhase != GameState.RoundPhase.Combat
            || !double.IsFinite(delta)
            || delta <= 0.0)
        {
            return;
        }

        bool bombWasPlantedAtStepStart = _activeBombEntity.IsPlanted;
        RoundResult? viabilityResult = ResolveBombOutcome(
            bombWasPlantedAtStepStart,
            BombRoundTerminalEvent.None);
        if (viabilityResult is not null)
        {
            TryCommitRoundResult(viabilityResult);
            return;
        }

        _pendingBombTerminalEvent = BombRoundTerminalEvent.None;
        _bombMode.Tick(delta, CurrentRoundIndex, _bombCombatRemainingSeconds);

        if (_pendingBombTerminalEvent != BombRoundTerminalEvent.None)
        {
            RoundResult? objectiveResult = ResolveBombOutcome(
                bombIsPlanted: true,
                _pendingBombTerminalEvent);
            if (objectiveResult is not null)
            {
                TryCommitRoundResult(objectiveResult);
                return;
            }
        }

        // The Round clock stops on the same simulation step that planting completes.
        if (!_bombMode.IsBombPlanted)
        {
            _bombCombatRemainingSeconds = Math.Max(0.0, _bombCombatRemainingSeconds - delta);
            if (_bombCombatRemainingSeconds <= 0.0)
            {
                RoundResult? timeoutResult = ResolveBombOutcome(
                    bombIsPlanted: false,
                    BombRoundTerminalEvent.RoundClockExpired);
                if (timeoutResult is not null)
                {
                    TryCommitRoundResult(timeoutResult);
                }
            }
        }
    }

    private RoundResult? ResolveBombOutcome(
        bool bombIsPlanted,
        BombRoundTerminalEvent terminalEvent)
    {
        if (_bombRoleAssignment is null)
        {
            GD.PushError("[Round][Host] Bomb Mode is active without frozen RoleAssignmentRules.");
            return null;
        }

        return _bombOutcomeEvaluator.Resolve(
            CurrentRoundIndex,
            _completedRounds,
            _bombRoleAssignment,
            bombIsPlanted,
            CanTeamContinue(0),
            CanTeamContinue(1),
            terminalEvent);
    }

    private void StartBombRound()
    {
        if (_bombMode is null)
        {
            return;
        }

        _bombCombatRemainingSeconds = CombatDurationSeconds;
        _pendingBombTerminalEvent = BombRoundTerminalEvent.None;
        _activeBombEntity = _bombMode.BeginRound(CurrentRoundIndex, _bombCombatRemainingSeconds);
        if (_activeBombEntity is null)
        {
            GD.PushError("[Round][Host] Bomb Mode failed to create its Bomb entity for this Round.");
            return;
        }

        _activeBombEntity.EventEmitted += OnBombEntityEventEmitted;
    }

    private void EndBombRound()
    {
        if (_activeBombEntity is not null)
        {
            _activeBombEntity.EventEmitted -= OnBombEntityEventEmitted;
            _activeBombEntity = null;
        }

        _bombMode?.EndRound();
        _pendingBombTerminalEvent = BombRoundTerminalEvent.None;
        _bombCombatRemainingSeconds = 0.0;
    }

    private void OnBombEntityEventEmitted(BombEntityEvent entityEvent, int actorMatchPlayerId)
    {
        if (!HasServerAuthority() || CurrentPhase != GameState.RoundPhase.Combat)
        {
            return;
        }

        if (entityEvent is BombEntityEvent.BombPlanted or BombEntityEvent.BombDefused)
        {
            BombActionCompleted?.Invoke(entityEvent, actorMatchPlayerId);
        }

        if (entityEvent == BombEntityEvent.BombDefused)
        {
            _pendingBombTerminalEvent = BombRoundTerminalEvent.BombDefused;
        }
        else if (entityEvent == BombEntityEvent.BombExploded)
        {
            _pendingBombTerminalEvent = BombRoundTerminalEvent.BombExploded;
        }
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
            if (_bombMode is null && !_combatResolutionOwnedExternally)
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

        if (currentPhase == GameState.RoundPhase.Prepare && HasServerAuthority())
        {
            EndBombRound();
            ResetRoundParticipantStates();
        }
        else if (currentPhase == GameState.RoundPhase.Combat && HasServerAuthority() && _bombMode is not null)
        {
            StartBombRound();
        }
        else if (currentPhase is GameState.RoundPhase.Result or GameState.RoundPhase.Inactive)
        {
            EndBombRound();
        }

        if (!HasServerAuthority())
        {
            PhaseChanged?.Invoke(currentPhase);
            return;
        }

        double duration = currentPhase switch
        {
            GameState.RoundPhase.Prepare => PrepareDurationSeconds,
            GameState.RoundPhase.Combat => (_combatResolutionOwnedExternally || _bombMode is not null) ? 0.0 : CombatDurationSeconds,
            GameState.RoundPhase.Result => ResultDurationSeconds,
            _ => 0.0
        };

        bool timerStarted = duration > 0.0
            && _roundTimer!.Start(duration, _gameState!.PhaseElapsedSeconds);

        // Notify after local phase effects and timer setup. A listener may immediately
        // resolve Combat and transition to Result; nothing from this phase may run afterward.
        PhaseChanged?.Invoke(currentPhase);
        if (_bombMode is null
            && !_combatResolutionOwnedExternally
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
