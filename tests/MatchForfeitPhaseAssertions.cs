using System;
using Godot;

/// <summary>
/// Focused regression assertions for the interaction between Match-scoped Forfeit and
/// Round-scoped elimination. The generic Round-to-Mode result contract is covered too.
/// </summary>
public static class MatchForfeitPhaseAssertions
{
    public static void Run(Node runner)
    {
        ArgumentNullException.ThrowIfNull(runner);
        if (!runner.Multiplayer.HasMultiplayerPeer() || !runner.Multiplayer.IsServer())
        {
            throw new InvalidOperationException(
                "Match Forfeit phase assertions require the active Host test session.");
        }

        Fixture fixture = new(runner);
        try
        {
            AssertForfeitDuringPrepare(fixture);
            AssertForfeitDuringCombat(fixture);
            AssertForfeitDuringResult(fixture);
        }
        finally
        {
            fixture.Dispose();
        }

        AssertModeOwnsRoundResolution(runner);
    }

    private static void AssertForfeitDuringPrepare(Fixture fixture)
    {
        fixture.StartMatch();
        fixture.ForfeitAndEliminate(1);

        if (fixture.Round.CurrentPhase != GameState.RoundPhase.Prepare
            || fixture.CommittedResultCount != 0
            || fixture.Round.CanTeamContinue(0)
            || !fixture.Round.CanTeamContinue(1))
        {
            throw new InvalidOperationException(
                "A Prepare-phase Forfeit resolved Combat early or remained eligible for its Team.");
        }

        fixture.SetPhase(GameState.RoundPhase.Combat);
        AssertWinner(fixture, expectedTeam: 1, expectedResultCount: 1, context: "Forfeit during Prepare entering Combat");

        fixture.SetPhase(GameState.RoundPhase.Prepare);
        if (!fixture.Roster.IsForfeited(1)
            || !fixture.Round.IsEliminated(1)
            || fixture.Round.CanTeamContinue(0)
            || !fixture.Round.CanTeamContinue(1))
        {
            throw new InvalidOperationException(
                "The next Prepare reset cleared a permanent Forfeit or restored its Round eligibility.");
        }
    }

    private static void AssertForfeitDuringCombat(Fixture fixture)
    {
        fixture.StartMatch();
        fixture.SetPhase(GameState.RoundPhase.Combat);
        fixture.ForfeitAndEliminate(1);

        AssertWinner(fixture, expectedTeam: 1, expectedResultCount: 1, context: "Forfeit during Combat");
    }

    private static void AssertForfeitDuringResult(Fixture fixture)
    {
        fixture.StartMatch();
        fixture.SetPhase(GameState.RoundPhase.Combat);
        if (!fixture.Round.TryCommitRoundResult(
                RoundResult.TeamWin(1, 1, RoundOutcomeReason.TeamCannotContinue)))
        {
            throw new InvalidOperationException("Could not enter Result for the Forfeit regression case.");
        }

        fixture.ForfeitAndEliminate(1);
        if (fixture.Round.CurrentPhase != GameState.RoundPhase.Result
            || fixture.Round.CompletedRounds != 1
            || fixture.CommittedResultCount != 1
            || fixture.Round.CanTeamContinue(0))
        {
            throw new InvalidOperationException(
                "A Result-phase Forfeit overwrote the committed Round result or remained eligible.");
        }

        if (fixture.Roster.TryMarkForfeited(1)
            || fixture.Round.TryMarkEliminated(1)
            || fixture.CommittedResultCount != 1)
        {
            throw new InvalidOperationException(
                "Duplicate Result-phase Forfeit/elimination was not rejected idempotently.");
        }
    }

    private static void AssertModeOwnsRoundResolution(Node runner)
    {
        Fixture fixture = new(runner, attachMode: true);
        try
        {
            fixture.StartMatch();
            fixture.SetPhase(GameState.RoundPhase.Combat);
            fixture.ForfeitAndEliminate(1);
            fixture.ForfeitAndEliminate(2);

            if (fixture.Round.CurrentPhase != GameState.RoundPhase.Combat
                || fixture.Round.CanTeamContinue(0)
                || fixture.Round.CanTeamContinue(1)
                || fixture.CommittedResultCount != 0
                || fixture.Mode is null
                || !fixture.Mode.MatchIsActive
                || !fixture.Mode.HasBegunRound
                || fixture.Mode.LastStartContext.RoundIndex != 1
                || fixture.Mode.LastStartContext.PlayedRoundsBeforeRound != 0
                || fixture.Mode.LastStartContext.TimeLimitSeconds != fixture.Round.CombatDurationSeconds)
            {
                throw new InvalidOperationException(
                    "RoundController resolved Combat itself or failed to start the attached IRoundMode.");
            }

            fixture.Round._PhysicsProcess(0.25);
            if (fixture.Mode.TickCount != 1
                || fixture.Mode.LastTickContext.DeltaSeconds != 0.25
                || fixture.Mode.LastTickContext.TeamACanContinue
                || fixture.Mode.LastTickContext.TeamBCanContinue)
            {
                throw new InvalidOperationException(
                    "RoundController did not forward the shared tick delta and current Team-continuation facts to IRoundMode.");
            }

            fixture.Mode.ReportResult(
                RoundResult.Draw(2, RoundOutcomeReason.BothTeamsCannotContinue));
            if (fixture.Round.CurrentPhase != GameState.RoundPhase.Combat
                || fixture.CommittedResultCount != 0)
            {
                throw new InvalidOperationException("RoundController accepted a stale/non-sequential Mode result.");
            }

            RoundResult acceptedResult = RoundResult.Draw(
                1,
                RoundOutcomeReason.BothTeamsCannotContinue);
            fixture.Mode.ReportResult(acceptedResult);
            fixture.Mode.ReportResult(acceptedResult);

            if (fixture.Round.CurrentPhase != GameState.RoundPhase.Result
                || fixture.CommittedResultCount != 1
                || fixture.LastResult is not { IsDraw: true })
            {
                throw new InvalidOperationException(
                    "RoundController did not accept and commit the one sequential result emitted by IRoundMode.");
            }
        }
        finally
        {
            fixture.Dispose();
        }
    }

    private static void AssertWinner(
        Fixture fixture,
        int expectedTeam,
        int expectedResultCount,
        string context)
    {
        if (fixture.Round.CurrentPhase != GameState.RoundPhase.Result
            || fixture.Round.CompletedRounds != 1
            || fixture.CommittedResultCount != expectedResultCount
            || fixture.LastResult?.WinningTeamId != expectedTeam
            || fixture.LastResult?.Reason != RoundOutcomeReason.TeamCannotContinue)
        {
            throw new InvalidOperationException(
                $"{context}: expected one Team {expectedTeam} result, got phase={fixture.Round.CurrentPhase}, " +
                $"results={fixture.CommittedResultCount}, winner={fixture.LastResult?.WinningTeamId}, " +
                $"reason={fixture.LastResult?.Reason}.");
        }
    }

    private sealed class Fixture
    {
        private readonly GameState _gameState;
        private readonly RoundController _round;
        private readonly StaticBody2D _teamABarrier;
        private readonly StaticBody2D _teamBBarrier;
        public PassiveRoundMode? Mode { get; }

        public MatchRoster Roster { get; private set; } = null!;
        public int CommittedResultCount { get; private set; }
        public RoundResult? LastResult { get; private set; }
        public RoundController Round => _round;

        public Fixture(Node runner, bool attachMode = false)
        {
            _gameState = new GameState { Name = "ForfeitTestGameState" };
            _teamABarrier = CreateBarrier("ForfeitTestTeamABarrier");
            _teamBBarrier = CreateBarrier("ForfeitTestTeamBBarrier");
            _round = new RoundController { Name = "ForfeitTestRoundController" };
            _round.AddChild(new ArenaState { Name = "ArenaState" });
            if (attachMode)
            {
                Mode = new PassiveRoundMode { Name = "Mode" };
                _round.AddChild(Mode);
            }

            runner.AddChild(_gameState);
            runner.AddChild(_teamABarrier);
            runner.AddChild(_teamBBarrier);
            runner.AddChild(_round);

            _round.Initialize(_gameState, _teamABarrier, _teamBBarrier);
            _round.RoundResultCommitted += OnRoundResultCommitted;
        }

        public void StartMatch()
        {
            _round.ResetSession();
            CommittedResultCount = 0;
            LastResult = null;
            Roster = MatchRoster.CreateCandidate(new[]
            {
                new MatchPlayerSeed(1001, 0, 0),
                new MatchPlayerSeed(1002, 1, 0)
            });
            _round.SetMatchActive(true, Roster);
            if (_round.CurrentPhase != GameState.RoundPhase.Prepare)
            {
                throw new InvalidOperationException(
                    $"The isolated Round fixture did not start in Prepare: {_round.CurrentPhase}.");
            }
        }

        public void SetPhase(GameState.RoundPhase phase)
        {
            bool changed = _gameState.TrySetPhase(phase);
            bool reachedExpectedPhase = _round.CurrentPhase == phase
                || (phase == GameState.RoundPhase.Combat
                    && _round.CurrentPhase == GameState.RoundPhase.Result);

            // Entering Combat may synchronously resolve to Result when the roster already
            // has a Forfeit from Prepare. That is the behavior this fixture is asserting.
            if (!changed || !reachedExpectedPhase)
            {
                throw new InvalidOperationException(
                    $"Could not transition the isolated Round fixture to {phase}; current phase is {_round.CurrentPhase}.");
            }
        }

        public void ForfeitAndEliminate(int matchPlayerId)
        {
            if (!Roster.TryMarkForfeited(matchPlayerId)
                || !_round.TryMarkEliminated(matchPlayerId))
            {
                throw new InvalidOperationException(
                    $"Could not apply Forfeit and Round elimination for MatchPlayerId {matchPlayerId}.");
            }
        }

        public void Dispose()
        {
            _round.RoundResultCommitted -= OnRoundResultCommitted;
            _round.ResetSession();
            _round.QueueFree();
            _gameState.QueueFree();
            _teamABarrier.QueueFree();
            _teamBBarrier.QueueFree();
        }

        private void OnRoundResultCommitted(RoundResult result)
        {
            CommittedResultCount++;
            LastResult = result;
        }

        private static StaticBody2D CreateBarrier(string name)
        {
            StaticBody2D barrier = new() { Name = name };
            barrier.AddChild(new CollisionShape2D { Name = "CollisionShape2D" });
            barrier.AddChild(new Polygon2D { Name = "Visual" });
            return barrier;
        }
    }
}

/// <summary>Passive test Mode used to verify the generic Round-to-Mode contract.</summary>
public partial class PassiveRoundMode : Node, IRoundMode
{
    public event Action<RoundResult>? RoundResultReady;

    public bool MatchIsActive { get; private set; }
    public bool HasBegunRound { get; private set; }
    public RoundModeStartContext LastStartContext { get; private set; }
    public RoundModeTickContext LastTickContext { get; private set; }
    public int TickCount { get; private set; }

    public void SetMatchActive(bool active)
    {
        MatchIsActive = active;
        if (!active)
        {
            EndRound();
        }
    }

    public void BeginRound(RoundModeStartContext context)
    {
        LastStartContext = context;
        HasBegunRound = context.RoundIndex > 0;
    }

    public void Tick(RoundModeTickContext context)
    {
        LastTickContext = context;
        TickCount++;
    }

    public void EndRound()
    {
        HasBegunRound = false;
    }

    public void NotifyParticipantUnavailable(int matchPlayerId)
    {
    }

    public void ReportResult(RoundResult result)
    {
        RoundResultReady?.Invoke(result);
    }
}
