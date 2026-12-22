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

    private GameState? _gameState;
    private RoundPhase? _roundPhase;
    private RoundTimer? _roundTimer;
    private ArenaState? _arenaState;
    private readonly RoundOutcome _roundOutcome = new();
    private readonly RoundReset _roundReset = new();
    private readonly Dictionary<int, RoundParticipantState> _participantStates = new();
    private MatchRoster? _matchRoster;
    private bool _matchActive;
    private bool _isServer;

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
    }

    public override void _ExitTree()
    {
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
        if (_isServer)
        {
            StartPrepare();
        }
    }

    public void ResetSession()
    {
        _matchActive = false;
        _isServer = false;
        _matchRoster = null;
        _participantStates.Clear();
        _roundTimer?.Stop();
        _arenaState?.SetPrepare();
        ApplyPhase(GameState.RoundPhase.Inactive);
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
            || _matchRoster.IsForfeited(matchPlayerId)
            || !_participantStates.TryGetValue(matchPlayerId, out RoundParticipantState? state)
            || !state.TryEliminate())
        {
            return false;
        }

        // Preserve elimination throughout every active Match phase. Only Combat may
        // immediately resolve an outcome; Prepare/Result deaths are still Round state.
        if (CurrentPhase == GameState.RoundPhase.Combat
            && HasTeamWithoutLivingPlayers())
        {
            ResolveCurrentRound();
        }

        return true;
    }

    public bool ResolveCurrentRound()
    {
        if (!HasServerAuthority()
            || CurrentPhase != GameState.RoundPhase.Combat
            || _matchRoster is null)
        {
            return false;
        }

        GetLivingPlayerCounts(out int teamAAlive, out int teamBAlive);
        int winnerTeam = _roundOutcome.Resolve(teamAAlive, teamBAlive);
        PublishPhase(GameState.RoundPhase.Result);
        RoundResolved?.Invoke(winnerTeam);
        return true;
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

    public void ResetPlayerForRound(
        PlayerController player,
        int teamId,
        Vector2 spawnPosition,
        bool controllable)
    {
        _roundReset.ResetPlayer(player, teamId, spawnPosition, controllable);
    }

    public void BroadcastCurrentPhase()
    {
        if (!HasServerAuthority())
        {
            return;
        }

        Rpc(MethodName.ReceivePhase, (int)CurrentPhase);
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
            ResolveCurrentRound();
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
            ResetRoundParticipantStates();
        }

        if (!HasServerAuthority())
        {
            PhaseChanged?.Invoke(currentPhase);
            return;
        }

        double duration = currentPhase switch
        {
            GameState.RoundPhase.Prepare => PrepareDurationSeconds,
            GameState.RoundPhase.Combat => CombatDurationSeconds,
            GameState.RoundPhase.Result => ResultDurationSeconds,
            _ => 0.0
        };

        bool timerStarted = duration > 0.0
            && _roundTimer!.Start(duration, _gameState!.PhaseElapsedSeconds);

        // Notify after local phase effects and timer setup. A listener may immediately
        // resolve Combat and transition to Result; nothing from this phase may run afterward.
        PhaseChanged?.Invoke(currentPhase);
        if (currentPhase == GameState.RoundPhase.Combat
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
