using System;

/// <summary>
/// Engine-independent Round application runtime for the Bomb ruleset. Life/Ability supplies
/// team-continuation facts after its own resolution; this runtime owns outcome ordering and
/// the single active Round clock.
/// </summary>
public sealed class RoundRuntime
{
    private readonly int _roundIndex;
    private readonly int _playedRoundsBeforeRound;
    private readonly RoleAssignmentRules _roleAssignment;
    private readonly BombObjectiveRuntime _bombObjective;
    private readonly RoundOutcomeEvaluator _outcomeEvaluator;
    private readonly double _roundDurationSeconds;
    private double _roundRemainingSeconds;

    public RoundRuntime(
        int roundIndex,
        int playedRoundsBeforeRound,
        RoleAssignmentRules roleAssignment,
        BombObjectiveRuntime bombObjective,
        double roundDurationSeconds,
        RoundOutcomeEvaluator? outcomeEvaluator = null)
    {
        if (roundIndex < 1)
        {
            throw new ArgumentOutOfRangeException(nameof(roundIndex));
        }

        if (playedRoundsBeforeRound < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(playedRoundsBeforeRound));
        }

        if (!double.IsFinite(roundDurationSeconds) || roundDurationSeconds <= 0.0)
        {
            throw new ArgumentOutOfRangeException(nameof(roundDurationSeconds));
        }

        _roundIndex = roundIndex;
        _playedRoundsBeforeRound = playedRoundsBeforeRound;
        _roleAssignment = roleAssignment ?? throw new ArgumentNullException(nameof(roleAssignment));
        _bombObjective = bombObjective ?? throw new ArgumentNullException(nameof(bombObjective));
        _outcomeEvaluator = outcomeEvaluator ?? new RoundOutcomeEvaluator();
        _roundDurationSeconds = roundDurationSeconds;
        _roundRemainingSeconds = roundDurationSeconds;
    }

    public double RemainingRoundSeconds => _roundRemainingSeconds;
    public RoundResult? Result { get; private set; }
    public bool IsComplete => Result is not null;

    /// <summary>
    /// Runs one ordered Host simulation step:
    /// 1) pre-plant team viability using the objective state at step start;
    /// 2) objective interaction (plant/defuse) and Bomb fuse;
    /// 3) generic Round clock only if the Bomb is still unplanted.
    /// </summary>
    public RoundResult? TickBombRound(
        double deltaSeconds,
        BombActorSnapshot? interactingActor,
        bool teamACanContinue,
        bool teamBCanContinue)
    {
        if (Result is not null)
        {
            return Result;
        }

        if (!double.IsFinite(deltaSeconds) || deltaSeconds < 0.0)
        {
            return null;
        }

        bool wasPlantedAtStepStart = IsBombPlanted;
        if (!wasPlantedAtStepStart)
        {
            RoundResult? eliminationResult = _outcomeEvaluator.ResolveBomb(
                _roundIndex,
                _playedRoundsBeforeRound,
                _roleAssignment,
                bombIsPlanted: false,
                teamACanContinue,
                teamBCanContinue,
                RoundTerminalEvent.None);

            if (eliminationResult is not null)
            {
                return Commit(eliminationResult);
            }
        }

        BombObjectiveEvent objectiveEvent = _bombObjective.Tick(interactingActor, deltaSeconds);
        if (objectiveEvent == BombObjectiveEvent.BombDefused)
        {
            return Commit(_outcomeEvaluator.ResolveBomb(
                _roundIndex,
                _playedRoundsBeforeRound,
                _roleAssignment,
                bombIsPlanted: true,
                teamACanContinue,
                teamBCanContinue,
                RoundTerminalEvent.BombDefused)!);
        }

        if (objectiveEvent == BombObjectiveEvent.BombDetonated)
        {
            return Commit(_outcomeEvaluator.ResolveBomb(
                _roundIndex,
                _playedRoundsBeforeRound,
                _roleAssignment,
                bombIsPlanted: true,
                teamACanContinue,
                teamBCanContinue,
                RoundTerminalEvent.BombDetonated)!);
        }

        // A plant completing on this step switches the active clock before Round timeout.
        if (!IsBombPlanted)
        {
            _roundRemainingSeconds = Math.Max(0.0, _roundRemainingSeconds - deltaSeconds);
            if (_roundRemainingSeconds <= 0.0)
            {
                RoundResult? timeoutResult = _outcomeEvaluator.ResolveBomb(
                    _roundIndex,
                    _playedRoundsBeforeRound,
                    _roleAssignment,
                    bombIsPlanted: false,
                    teamACanContinue,
                    teamBCanContinue,
                    RoundTerminalEvent.RoundClockExpired);

                if (timeoutResult is not null)
                {
                    return Commit(timeoutResult);
                }
            }
        }

        return null;
    }

    public void ResetForRound()
    {
        _bombObjective.ResetForRound();
        _roundRemainingSeconds = _roundDurationSeconds;
        Result = null;
    }

    private RoundResult Commit(RoundResult result)
    {
        Result ??= result;
        return Result;
    }

    private bool IsBombPlanted =>
        _bombObjective.State.Phase is BombObjectivePhase.Planted
            or BombObjectivePhase.Defusing
            or BombObjectivePhase.Defused
            or BombObjectivePhase.Detonated;
}
