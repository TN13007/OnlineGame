using System;

/// <summary>
/// Engine-independent Bomb Mode application runtime for one Round. Life/Ability supplies
/// team-continuation facts after its own resolution; this runtime owns outcome ordering and
/// the active Round clock. One instance represents exactly one Bomb Round.
/// </summary>
public sealed class BombRoundRuntime
{
    private readonly int _roundIndex;
    private readonly int _playedRoundsBeforeRound;
    private readonly RoleAssignmentRules _roleAssignment;
    private readonly BombObjectiveRuntime _bombObjective;
    private readonly BombRoundOutcomeEvaluator _outcomeEvaluator;
    private double _roundRemainingSeconds;

    public BombRoundRuntime(
        int roundIndex,
        int playedRoundsBeforeRound,
        RoleAssignmentRules roleAssignment,
        BombObjectiveRuntime bombObjective,
        double roundDurationSeconds,
        BombRoundOutcomeEvaluator? outcomeEvaluator = null)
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
        _outcomeEvaluator = outcomeEvaluator ?? new BombRoundOutcomeEvaluator();
        _roundRemainingSeconds = roundDurationSeconds;
    }

    public double RemainingRoundSeconds => _roundRemainingSeconds;
    public RoundResult? Result { get; private set; }
    public bool IsComplete => Result is not null;

    /// <summary>
    /// Runs one ordered Host simulation step:
    /// 1) team viability using the objective state at step start (pre-plant outcomes, or the
    ///    immediate Attacker win when no Defender can continue after planting);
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
        RoundResult? eliminationResult = _outcomeEvaluator.Resolve(
            _roundIndex,
            _playedRoundsBeforeRound,
            _roleAssignment,
            bombIsPlanted: wasPlantedAtStepStart,
            teamACanContinue,
            teamBCanContinue,
            BombRoundTerminalEvent.None);

        if (eliminationResult is not null)
        {
            return Commit(eliminationResult);
        }

        BombObjectiveEvent objectiveEvent = _bombObjective.Tick(interactingActor, deltaSeconds);
        if (objectiveEvent == BombObjectiveEvent.BombDefused)
        {
            return Commit(_outcomeEvaluator.Resolve(
                _roundIndex,
                _playedRoundsBeforeRound,
                _roleAssignment,
                bombIsPlanted: true,
                teamACanContinue,
                teamBCanContinue,
                BombRoundTerminalEvent.BombDefused)!);
        }

        if (objectiveEvent == BombObjectiveEvent.BombDetonated)
        {
            return Commit(_outcomeEvaluator.Resolve(
                _roundIndex,
                _playedRoundsBeforeRound,
                _roleAssignment,
                bombIsPlanted: true,
                teamACanContinue,
                teamBCanContinue,
                BombRoundTerminalEvent.BombDetonated)!);
        }

        // A plant completing on this step switches the active clock before Round timeout.
        if (!IsBombPlanted)
        {
            _roundRemainingSeconds = Math.Max(0.0, _roundRemainingSeconds - deltaSeconds);
            if (_roundRemainingSeconds <= 0.0)
            {
                RoundResult? timeoutResult = _outcomeEvaluator.Resolve(
                    _roundIndex,
                    _playedRoundsBeforeRound,
                    _roleAssignment,
                    bombIsPlanted: false,
                    teamACanContinue,
                    teamBCanContinue,
                    BombRoundTerminalEvent.RoundClockExpired);

                if (timeoutResult is not null)
                {
                    return Commit(timeoutResult);
                }
            }
        }

        return null;
    }

    private RoundResult Commit(RoundResult result)
    {
        Result ??= result;
        return Result!;
    }

    private bool IsBombPlanted =>
        _bombObjective.State.Phase is BombObjectivePhase.Planted
            or BombObjectivePhase.Defusing
            or BombObjectivePhase.Defused
            or BombObjectivePhase.Detonated;
}
