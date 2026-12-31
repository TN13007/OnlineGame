using System;
using System.Collections.Generic;
using System.Threading.Tasks;
using Godot;

/// <summary>
/// Exercises Bomb Host integration through the composed Main scene and public subsystem contracts.
/// Synthetic remote PeerIds keep the scenario deterministic; no RPC or second-process behavior is claimed.
/// </summary>
public static class BombHostWorkflowAssertions
{
    private const int ForfeitedAttackerMatchPlayerId = 2;
    private const int SecondAttackerMatchPlayerId = 3;
    private const int LowDefenderMatchPlayerId = 4;
    private const int MiddleDefenderMatchPlayerId = 5;
    private const int HighDefenderMatchPlayerId = 6;
    private const int DeadDefenderMatchPlayerId = 7;
    private const int MissingDefenderMatchPlayerId = 8;

    public static async Task RunAsync(Node runner, Node main)
    {
        ArgumentNullException.ThrowIfNull(runner);
        ArgumentNullException.ThrowIfNull(main);

        MatchController match = main.GetNode<MatchController>("MatchController");
        MatchCharacterManager characters = main.GetNode<MatchCharacterManager>("MatchCharacterManager");
        RoundController round = main.GetNode<RoundController>("RoundController");
        BombModeController bomb = main.GetNode<BombModeController>("BombModeController");
        BombWorldObject worldObject = main.GetNode<BombWorldObject>("TestArena/BombWorldObject");
        BombSiteArea siteA = main.GetNode<BombSiteArea>("TestArena/BombSites/SiteA");
        Marker2D bombSpawn = main.GetNode<Marker2D>("TestArena/BombSpawnPoint");

        Require(main.Multiplayer.HasMultiplayerPeer() && main.Multiplayer.IsServer(),
            "Bomb Host workflow requires the already-hosted Main scene.");
        Require(characters.CharacterCount == 0 && !match.HasRoster
            && round.CurrentPhase == GameState.RoundPhase.Inactive,
            "Bomb Host workflow must start with an empty Match and Character registry.");

        double previousPrepareDuration = round.PrepareDurationSeconds;
        double previousCombatDuration = round.CombatDurationSeconds;
        double previousResultDuration = round.ResultDurationSeconds;
        double previousInteractionTimeout = bomb.InteractionTimeoutSeconds;
        double previousSnapshotInterval = bomb.SnapshotIntervalSeconds;

        List<BombModeSnapshot> snapshots = new();
        List<(BombObjectiveEvent Event, int ActorMatchPlayerId)> successfulActions = new();
        List<RoundResult> committedResults = new();
        Action<GameState.RoundPhase>? phaseHandler = null;
        string? phaseFailure = null;
        bool matchPrepared = false;

        try
        {
            int hostPeerId = main.Multiplayer.GetUniqueId();
            const int forfeitedAttackerPeerId = 91001;
            const int secondAttackerPeerId = 91002;
            const int lowDefenderPeerId = 92001;
            const int middleDefenderPeerId = 92002;
            const int highDefenderPeerId = 92003;
            const int deadDefenderPeerId = 92004;
            const int missingDefenderPeerId = 92005;

            List<MatchPlayerSeed> seeds = new()
            {
                new MatchPlayerSeed(hostPeerId, 0, 0),
                new MatchPlayerSeed(forfeitedAttackerPeerId, 0, 1),
                new MatchPlayerSeed(secondAttackerPeerId, 0, 2),
                new MatchPlayerSeed(lowDefenderPeerId, 1, 0),
                new MatchPlayerSeed(middleDefenderPeerId, 1, 1),
                new MatchPlayerSeed(highDefenderPeerId, 1, 2),
                new MatchPlayerSeed(deadDefenderPeerId, 1, 3),
                new MatchPlayerSeed(missingDefenderPeerId, 1, 4)
            };
            MatchRoster roster = MatchRoster.CreateCandidate(seeds);
            List<RoomParticipant> participants = new()
            {
                CreateParticipant(hostPeerId, 0, 0),
                CreateParticipant(forfeitedAttackerPeerId, 0, 1),
                CreateParticipant(secondAttackerPeerId, 0, 2),
                CreateParticipant(lowDefenderPeerId, 1, 0),
                CreateParticipant(middleDefenderPeerId, 1, 1),
                CreateParticipant(highDefenderPeerId, 1, 2),
                CreateParticipant(deadDefenderPeerId, 1, 3),
                CreateParticipant(missingDefenderPeerId, 1, 4)
            };

            BombModeRuleset rules = BombModeRuleset.CreatePreset(
                mapId: "test_arena",
                startingAttackerTeamId: 0,
                roomRoundTimeSeconds: 30,
                prepareDurationSeconds: 0.1,
                resultDurationSeconds: 5.0,
                objectiveRules: new BombObjectiveRules(
                    plantDurationSeconds: 0.2,
                    defuseDurationSeconds: 0.25,
                    fuseDurationSeconds: 10.0));

            Require(match.PrepareMatchStart(rules.MatchRules),
                "Could not prepare the synthetic Bomb Match.");
            matchPrepared = true;

            Require(characters.CreateCharactersForMatch(
                    roster,
                    participants,
                    (team, slot) => ResolveSpawnPosition(team, slot, bombSpawn.GlobalPosition, siteA.GlobalPosition)),
                "Could not create the real Character nodes for the Bomb Host workflow.");
            Require(match.CommitMatchStart(roster),
                "Could not commit the synthetic MatchRoster.");

            round.ConfigureMatchTiming(
                prepareDurationSeconds: 0.1,
                combatDurationSeconds: 30.0,
                resultDurationSeconds: 5.0);
            round.SetCombatResolutionOwnedExternally(true);
            bomb.ConfigureMatchRules(rules);
            bomb.InteractionTimeoutSeconds = 2.0;
            bomb.SnapshotIntervalSeconds = 0.05;

            bomb.SnapshotReady += snapshots.Add;
            bomb.SuccessfulActionCompleted += OnSuccessfulActionCompleted;
            round.RoundResultCommitted += OnRoundResultCommitted;

            phaseHandler = phase =>
            {
                if (phase == GameState.RoundPhase.Combat)
                {
                    if (match.Economy is not MatchEconomyRuntime economy
                        || !economy.BeginRound(match.PlayedRounds + 1))
                    {
                        phaseFailure = "MatchEconomy did not begin the Bomb Round.";
                    }
                }

                bomb.OnRoundPhaseChanged(phase);
            };
            round.PhaseChanged += phaseHandler;

            bomb.SetMatchActive(true);
            round.SetMatchActive(true, roster);

            await WaitUntil(
                runner,
                () => round.CurrentPhase == GameState.RoundPhase.Combat
                    && bomb.CreateSnapshot().Phase == BombObjectivePhase.Dropped,
                "Host Bomb objective spawning at Combat start");

            Require(phaseFailure is null, phaseFailure ?? string.Empty);
            Require(round.CompletedRounds == 0 && match.PlayedRounds == 0,
                "Match/Round counters changed before the Bomb objective resolved.");

            Require(match.TryMarkForfeited(ForfeitedAttackerMatchPlayerId),
                "Could not mark the test Attacker as forfeited.");
            Require(!match.TryGetPeerId(ForfeitedAttackerMatchPlayerId, out _)
                && characters.ReleaseCharacterForMatchPlayer(ForfeitedAttackerMatchPlayerId)
                && !characters.TryGetCharacterByMatchPlayerId(ForfeitedAttackerMatchPlayerId, out _),
                "Forfeiture did not remove the Player's PeerId and registered Character.");

            Require(characters.ReleaseCharacterForMatchPlayer(MissingDefenderMatchPlayerId)
                && !characters.TryGetCharacterByMatchPlayerId(MissingDefenderMatchPlayerId, out _),
                "The missing-Character fixture was not removed from the Host registry.");

            CharacterController deadDefender = GetCharacter(characters, DeadDefenderMatchPlayerId);
            deadDefender.TakeDamage(new DamageInfo(
                500,
                null,
                deadDefender.GlobalPosition,
                Vector2.Zero,
                1,
                "pistol"));
            Require(!deadDefender.IsAlive
                && round.TryMarkEliminated(DeadDefenderMatchPlayerId),
                "The dead-Player fixture did not become eliminated in Round state.");

            CharacterController originalCarrier = GetCharacter(characters, 1);
            CharacterController nextCarrier = GetCharacter(characters, SecondAttackerMatchPlayerId);
            Require(originalCarrier.GlobalPosition.DistanceTo(bombSpawn.GlobalPosition) < 1.0f,
                "The Host carrier was not created at the authored Bomb spawn.");

            await WaitUntil(
                runner,
                () => bomb.CreateSnapshot().Phase == BombObjectivePhase.Carried
                    && bomb.CreateSnapshot().CarrierPeerId == hostPeerId,
                "Host pickup through the production BombWorldObject overlap");
            Require(originalCarrier.Inventory.HasBombItem
                && originalCarrier.Inventory.UsedSlots == 3
                && !nextCarrier.Inventory.HasBombItem,
                "Host pickup did not project exactly one Bomb into the carrier's shared Inventory.");

            originalCarrier.GlobalPosition = siteA.GlobalPosition;
            originalCarrier.Velocity = Vector2.Zero;
            await WaitUntil(runner, () => siteA.ContainsBody(originalCarrier),
                "Host carrier entering the authored Bomb Site");

            Require(originalCarrier.Inventory.TrySelectItem(CharacterInventory.BombInstanceId),
                "Host could not select the carried objective Bomb.");
            Require(bomb.TryDropBomb(1),
                "Host drop request was rejected for the valid carrier.");
            Require(!originalCarrier.Inventory.HasBombItem
                && originalCarrier.Inventory.UsedSlots == 2
                && originalCarrier.Inventory.SelectedItemInstanceId == "starting_pistol"
                && bomb.CreateSnapshot().Phase == BombObjectivePhase.Dropped,
                "Dropping the Bomb did not remove its slot and restore a valid firearm selection.");

            originalCarrier.GlobalPosition = bombSpawn.GlobalPosition + new Vector2(150.0f, 150.0f);
            originalCarrier.Velocity = Vector2.Zero;
            nextCarrier.GlobalPosition = siteA.GlobalPosition;
            nextCarrier.Velocity = Vector2.Zero;

            await WaitUntil(
                runner,
                () => bomb.CreateSnapshot().Phase == BombObjectivePhase.Carried
                    && bomb.CreateSnapshot().CarrierPeerId == secondAttackerPeerId,
                "second Attacker picking up the dropped Bomb through the Host overlap");
            Require(nextCarrier.Inventory.HasBombItem
                && nextCarrier.Inventory.UsedSlots == 3
                && !originalCarrier.Inventory.HasBombItem
                && !GetCharacter(characters, LowDefenderMatchPlayerId).Inventory.HasBombItem,
                "Bomb pickup projection was not exclusive to the new carrier.");

            Require(nextCarrier.Inventory.TrySelectItem(CharacterInventory.BombInstanceId),
                "The replacement carrier could not select the objective Bomb.");
            bomb.SetInteractionHeld(SecondAttackerMatchPlayerId, true);

            await WaitUntil(
                runner,
                () => bomb.CreateSnapshot().Phase == BombObjectivePhase.Planted
                    && successfulActions.Exists(action =>
                        action.Event == BombObjectiveEvent.BombPlanted
                        && action.ActorMatchPlayerId == SecondAttackerMatchPlayerId),
                "Bomb plant completion and successful-action notification");
            Require(!nextCarrier.Inventory.HasBombItem
                && nextCarrier.Inventory.UsedSlots == 2
                && nextCarrier.Inventory.SelectedItemInstanceId == "starting_pistol",
                "Planting did not remove the objective Bomb from the carrier Inventory.");

            CharacterController lowDefender = GetCharacter(characters, LowDefenderMatchPlayerId);
            CharacterController middleDefender = GetCharacter(characters, MiddleDefenderMatchPlayerId);
            CharacterController highDefender = GetCharacter(characters, HighDefenderMatchPlayerId);
            await WaitUntil(
                runner,
                () => worldObject.IsBodyInsideDefuseArea(lowDefender)
                    && worldObject.IsBodyInsideDefuseArea(middleDefender)
                    && worldObject.IsBodyInsideDefuseArea(highDefender),
                "live Defenders entering the production DefuseArea");

            bomb.SetInteractionHeld(DeadDefenderMatchPlayerId, true);
            bomb.SetInteractionHeld(MissingDefenderMatchPlayerId, true);
            await WaitFrames(runner, 4);
            Require(bomb.CreateSnapshot().Phase == BombObjectivePhase.Planted
                && bomb.CreateSnapshot().InteractorPeerId == 0,
                "A dead or missing Character was selected as the active Defuser.");

            bomb.SetInteractionHeld(HighDefenderMatchPlayerId, true);
            await WaitUntil(
                runner,
                () => bomb.CreateSnapshot().Phase == BombObjectivePhase.Defusing
                    && bomb.CreateSnapshot().InteractorPeerId == highDefenderPeerId,
                "higher MatchPlayerId becoming the first active Defuser");

            bomb.SetInteractionHeld(LowDefenderMatchPlayerId, true);
            bomb.SetInteractionHeld(MiddleDefenderMatchPlayerId, true);
            bomb.SetInteractionHeld(DeadDefenderMatchPlayerId, true);
            bomb.SetInteractionHeld(MissingDefenderMatchPlayerId, true);
            await WaitFrames(runner, 4);
            Require(bomb.CreateSnapshot().InteractorPeerId == highDefenderPeerId,
                "A valid active Defuser was replaced when lower-ID and ineligible Players also held Interact.");

            highDefender.ControlBinding.IsOwnerConnected = false;
            bomb.SetInteractionHeld(HighDefenderMatchPlayerId, false);
            await WaitUntil(
                runner,
                () => bomb.CreateSnapshot().Phase == BombObjectivePhase.Defusing
                    && bomb.CreateSnapshot().InteractorPeerId == lowDefenderPeerId,
                "lower MatchPlayerId taking over after the active Defuser disconnects");

            await WaitFrames(runner, 4);
            Require(bomb.CreateSnapshot().InteractorPeerId == lowDefenderPeerId,
                "Defuser arbitration changed away from the still-valid active Defuser.");

            Require(characters.ReleaseCharacterForMatchPlayer(LowDefenderMatchPlayerId)
                && !characters.TryGetCharacterByMatchPlayerId(LowDefenderMatchPlayerId, out _),
                "Could not remove the active Defuser Character for the missing-actor case.");
            await WaitUntil(
                runner,
                () => bomb.CreateSnapshot().Phase == BombObjectivePhase.Defusing
                    && bomb.CreateSnapshot().InteractorPeerId == middleDefenderPeerId,
                "next valid Defender taking over after the active Character disappears");

            await WaitUntil(
                runner,
                () => round.CurrentPhase == GameState.RoundPhase.Result
                    && round.CompletedRounds == 1
                    && match.PlayedRounds == 1,
                "Bomb Defuse committing one RoundResult through RoundController and Match");

            Require(committedResults.Count == 1
                && committedResults[0].RoundIndex == 1
                && committedResults[0].WinningTeamId == 1
                && committedResults[0].Reason == RoundOutcomeReason.ObjectiveSecured
                && match.TeamBScore == 1,
                "Bomb Defuse did not hand one Defender-win result through the Round/Match boundary.");

            Require(successfulActions.Exists(action =>
                    action.Event == BombObjectiveEvent.BombPlanted
                    && action.ActorMatchPlayerId == SecondAttackerMatchPlayerId)
                && successfulActions.Exists(action =>
                    action.Event == BombObjectiveEvent.BombDefused
                    && action.ActorMatchPlayerId == MiddleDefenderMatchPlayerId),
                "Successful Plant/Defuse notifications did not preserve their authoritative actor identities.");

            Require(snapshots.Exists(snapshot => snapshot.Phase == BombObjectivePhase.Dropped)
                && snapshots.Exists(snapshot => snapshot.Phase == BombObjectivePhase.Carried)
                && snapshots.Exists(snapshot => snapshot.Phase == BombObjectivePhase.Planted)
                && snapshots.Exists(snapshot => snapshot.Phase == BombObjectivePhase.Defusing)
                && snapshots.Exists(snapshot => snapshot.Phase == BombObjectivePhase.Inactive),
                "Bomb snapshot notifications missed an expected objective/terminal phase.");

            Require(bomb.CreateSnapshot().Phase == BombObjectivePhase.Inactive
                && !worldObject.Visible
                && characters.CharacterCount == 5
                && !nextCarrier.Inventory.HasBombItem
                && !middleDefender.Inventory.HasBombItem,
                "Bomb objective presentation/Inventory did not stop when Round entered Result.");

            GD.Print("PASS: Host Bomb workflow (pickup/drop/re-pick/plant/defuse, actor arbitration, Round handoff).");
        }
        finally
        {
            if (phaseHandler is not null)
            {
                round.PhaseChanged -= phaseHandler;
            }

            bomb.SnapshotReady -= snapshots.Add;
            bomb.SuccessfulActionCompleted -= OnSuccessfulActionCompleted;
            round.RoundResultCommitted -= OnRoundResultCommitted;

            bomb.SetMatchActive(false);
            round.SetMatchActive(false);
            if (matchPrepared)
            {
                match.ResetSession();
            }

            characters.ReleaseAllCharacters();
            round.PrepareDurationSeconds = previousPrepareDuration;
            round.CombatDurationSeconds = previousCombatDuration;
            round.ResultDurationSeconds = previousResultDuration;
            bomb.InteractionTimeoutSeconds = previousInteractionTimeout;
            bomb.SnapshotIntervalSeconds = previousSnapshotInterval;

            await runner.ToSignal(runner.GetTree(), SceneTree.SignalName.ProcessFrame);
            Require(characters.CharacterCount == 0
                && round.CurrentPhase == GameState.RoundPhase.Inactive
                && match.Runtime is null
                && match.Economy is null
                && bomb.CreateSnapshot().Phase == BombObjectivePhase.Inactive,
                "Bomb Host workflow teardown left Match, Round, Character or objective state active.");
        }

        void OnSuccessfulActionCompleted(BombObjectiveEvent objectiveEvent, int actorMatchPlayerId)
        {
            successfulActions.Add((objectiveEvent, actorMatchPlayerId));
        }

        void OnRoundResultCommitted(RoundResult result)
        {
            committedResults.Add(result);
        }
    }

    private static RoomParticipant CreateParticipant(int peerId, int team, int slot)
    {
        return new RoomParticipant
        {
            PeerId = peerId,
            Role = RoomRoles.Player,
            Team = team,
            Slot = slot,
            IsConnected = true
        };
    }

    private static Vector2 ResolveSpawnPosition(int team, int slot, Vector2 bombSpawn, Vector2 site)
    {
        if (team == 0)
        {
            return slot switch
            {
                0 => bombSpawn,
                1 => bombSpawn + new Vector2(100.0f, 0.0f),
                2 => bombSpawn + new Vector2(200.0f, 0.0f),
                _ => bombSpawn
            };
        }

        return slot switch
        {
            0 => site + new Vector2(-50.0f, 0.0f),
            1 => site + new Vector2(50.0f, 0.0f),
            2 => site + new Vector2(0.0f, 65.0f),
            3 => site + new Vector2(65.0f, 0.0f),
            4 => site + new Vector2(0.0f, -100.0f),
            _ => site
        };
    }

    private static CharacterController GetCharacter(MatchCharacterManager characters, int matchPlayerId)
    {
        return characters.TryGetCharacterByMatchPlayerId(matchPlayerId, out CharacterController? character)
            && character is not null
                ? character
                : throw new InvalidOperationException(
                    $"No Host-registered Character exists for MatchPlayerId {matchPlayerId}.");
    }

    private static async Task WaitUntil(
        Node runner,
        Func<bool> condition,
        string description,
        int timeoutMilliseconds = 10_000)
    {
        ulong deadline = Time.GetTicksMsec() + (ulong)timeoutMilliseconds;
        while (!condition())
        {
            if (Time.GetTicksMsec() >= deadline)
            {
                throw new TimeoutException($"Timed out waiting for {description}.");
            }

            await runner.ToSignal(runner.GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
    }

    private static async Task WaitFrames(Node runner, int count)
    {
        for (int frame = 0; frame < count; frame++)
        {
            await runner.ToSignal(runner.GetTree(), SceneTree.SignalName.PhysicsFrame);
        }
    }

    private static void Require(bool condition, string message)
    {
        if (!condition)
        {
            throw new InvalidOperationException(message);
        }
    }
}
