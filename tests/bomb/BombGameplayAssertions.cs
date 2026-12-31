using System;
using System.Collections.Generic;
using System.Linq;
using System.Threading.Tasks;
using Godot;

/// <summary>Isolated Bomb objective domain, scene and Round integration assertions.</summary>
public static class BombGameplayAssertions
{
    public static async Task RunAsync(Node runner)
    {
        ArgumentNullException.ThrowIfNull(runner);

        AssertBombRoundOutcomeEvaluator();
        AssertBombEntity();
        AssertBombInteractionInputBuffer();
        await AssertBombSiteScene(runner);
    }

private static void AssertBombInteractionInputBuffer()
    {
        const ulong timeoutMilliseconds = 350;
        BombInteractionInputBuffer buffer = new();

        buffer.Refresh(1, 1_000);
        buffer.Refresh(1, 1_200);
        buffer.Refresh(2, 1_250);
        buffer.Refresh(0, 1_250);
        buffer.Refresh(-1, 1_250);

        if (!buffer.IsHeld(1, 1_450, timeoutMilliseconds)
            || !buffer.IsHeld(2, 1_600, timeoutMilliseconds)
            || buffer.IsHeld(0, 1_600, timeoutMilliseconds))
        {
            throw new InvalidOperationException(
                "Interact input refresh, per-Player isolation or invalid MatchPlayerId handling failed.");
        }

        buffer.Expire(1_600, timeoutMilliseconds);
        if (buffer.IsHeld(1, 1_600, timeoutMilliseconds)
            || !buffer.IsHeld(2, 1_600, timeoutMilliseconds))
        {
            throw new InvalidOperationException(
                "Interact input expiry must remove stale entries but preserve the exact timeout boundary.");
        }

        buffer.Expire(1_601, timeoutMilliseconds);
        if (buffer.IsHeld(2, 1_601, timeoutMilliseconds))
        {
            throw new InvalidOperationException("Interact input remained held after its heartbeat timeout.");
        }

        buffer.Refresh(3, 2_000);
        buffer.Refresh(4, 2_000);
        buffer.Remove(3);
        if (buffer.IsHeld(3, 2_000, timeoutMilliseconds)
            || !buffer.IsHeld(4, 2_000, timeoutMilliseconds))
        {
            throw new InvalidOperationException("Removing one unavailable/released Player changed another Player's held input.");
        }

        buffer.Refresh(5, 2_100);
        buffer.Expire(2_099, timeoutMilliseconds);
        if (!buffer.IsHeld(5, 2_100, timeoutMilliseconds))
        {
            throw new InvalidOperationException("An earlier clock sample incorrectly expired a newer Interact timestamp.");
        }

        buffer.Clear();
        if (buffer.IsHeld(4, 2_000, timeoutMilliseconds)
            || buffer.IsHeld(5, 2_100, timeoutMilliseconds))
        {
            throw new InvalidOperationException("Round/session reset did not clear every Interact input state.");
        }
    }

private static void AssertBombRoundOutcomeEvaluator()
    {
        BombRoundOutcomeEvaluator evaluator = new();
        RoleAssignmentRules roleAssignment = new(startingAttackerTeamId: 0, roundsPerSwitch: 3);

        if (evaluator.Resolve(
                1, 0, roleAssignment, bombIsPlanted: false,
                teamACanContinue: true, teamBCanContinue: true,
                BombRoundTerminalEvent.None) is not null)
        {
            throw new InvalidOperationException("Bomb outcome resolved before a terminal fact existed.");
        }

        RoundResult? teamAEliminated = evaluator.Resolve(
            1, 0, roleAssignment, bombIsPlanted: false,
            teamACanContinue: false, teamBCanContinue: true,
            BombRoundTerminalEvent.None);
        RoundResult? teamBEliminated = evaluator.Resolve(
            1, 0, roleAssignment, bombIsPlanted: false,
            teamACanContinue: true, teamBCanContinue: false,
            BombRoundTerminalEvent.None);
        RoundResult? mutualElimination = evaluator.Resolve(
            1, 0, roleAssignment, bombIsPlanted: false,
            teamACanContinue: false, teamBCanContinue: false,
            BombRoundTerminalEvent.None);
        RoundResult? timeout = evaluator.Resolve(
            1, 0, roleAssignment, bombIsPlanted: false,
            teamACanContinue: true, teamBCanContinue: true,
            BombRoundTerminalEvent.RoundClockExpired);

        if (teamAEliminated?.WinningTeamId != 1
            || teamBEliminated?.WinningTeamId != 0
            || mutualElimination is not { IsDraw: true }
            || timeout?.WinningTeamId != 1
            || timeout.Reason != RoundOutcomeReason.RoundClockExpired)
        {
            throw new InvalidOperationException(
                "Bomb pre-plant elimination, mutual elimination or Defender timeout outcomes were incorrect.");
        }

        RoundResult? plantedDefuse = evaluator.Resolve(
            2, 0, roleAssignment, bombIsPlanted: true,
            teamACanContinue: true, teamBCanContinue: true,
            BombRoundTerminalEvent.BombDefused);
        RoundResult? plantedDetonation = evaluator.Resolve(
            2, 0, roleAssignment, bombIsPlanted: true,
            teamACanContinue: true, teamBCanContinue: true,
            BombRoundTerminalEvent.BombExploded);
        RoundResult? plantedAttackerElimination = evaluator.Resolve(
            2, 0, roleAssignment, bombIsPlanted: true,
            teamACanContinue: false, teamBCanContinue: true,
            BombRoundTerminalEvent.None);
        RoundResult? plantedDefenderElimination = evaluator.Resolve(
            2, 0, roleAssignment, bombIsPlanted: true,
            teamACanContinue: true, teamBCanContinue: false,
            BombRoundTerminalEvent.None);
        RoundResult? plantedMutualElimination = evaluator.Resolve(
            2, 0, roleAssignment, bombIsPlanted: true,
            teamACanContinue: false, teamBCanContinue: false,
            BombRoundTerminalEvent.None);
        RoundResult? plantedRoundTimeout = evaluator.Resolve(
            2, 0, roleAssignment, bombIsPlanted: true,
            teamACanContinue: true, teamBCanContinue: true,
            BombRoundTerminalEvent.RoundClockExpired);
        RoundResult? rotatedDefenderElimination = evaluator.Resolve(
            4, 3, roleAssignment, bombIsPlanted: true,
            teamACanContinue: false, teamBCanContinue: true,
            BombRoundTerminalEvent.None);

        if (plantedDefuse?.WinningTeamId != 1
            || plantedDetonation?.WinningTeamId != 0
            || plantedAttackerElimination is not null
            || plantedDefenderElimination?.WinningTeamId != 0
            || plantedDefenderElimination?.Reason != RoundOutcomeReason.ObjectiveUncontested
            || plantedMutualElimination?.WinningTeamId != 0
            || plantedMutualElimination?.Reason != RoundOutcomeReason.ObjectiveUncontested
            || plantedRoundTimeout is not null
            || rotatedDefenderElimination?.WinningTeamId != 1
            || rotatedDefenderElimination?.Reason != RoundOutcomeReason.ObjectiveUncontested)
        {
            throw new InvalidOperationException(
                "Post-plant outcome must end immediately for Attackers only when no Defender can continue; attacker elimination alone must not end the Round.");
        }

        RoundResult? rotatedTimeout = evaluator.Resolve(
            4, 3, roleAssignment, bombIsPlanted: false,
            teamACanContinue: true, teamBCanContinue: true,
            BombRoundTerminalEvent.RoundClockExpired);
        if (rotatedTimeout?.WinningTeamId != 0)
        {
            throw new InvalidOperationException("Bomb timeout did not follow the CombatRole rotation after three played Rounds.");
        }
    }

    private static void AssertBombEntity()
    {
        BombEntity entity = new(new BombEntityRules(3.0, 5.0, 40.0));
        List<(BombEntityEvent Event, int ActorId)> events = new();
        entity.EventEmitted += (entityEvent, actorId) => events.Add((entityEvent, actorId));

        System.Numerics.Vector2 spawnPosition = new(5.0f, 7.0f);
        if (!entity.SpawnAt(spawnPosition)
            || entity.State.Phase != BombEntityPhase.Dropped
            || entity.State.BombPosition != spawnPosition
            || entity.SpawnAt(spawnPosition))
        {
            throw new InvalidOperationException("Bomb entity did not enforce its one-time spawn transition.");
        }

        if (!entity.TryPickup(10, spawnPosition)
            || entity.State.Phase != BombEntityPhase.Carried
            || entity.State.CarrierMatchPlayerId != 10
            || entity.TryPickup(11, spawnPosition))
        {
            throw new InvalidOperationException("Bomb entity did not enforce exclusive pickup ownership.");
        }

        System.Numerics.Vector2 droppedPosition = new(12.0f, 14.0f);
        if (entity.TryDrop(11, droppedPosition)
            || !entity.TryDrop(10, droppedPosition)
            || entity.State.Phase != BombEntityPhase.Dropped
            || entity.State.CarrierMatchPlayerId is not null
            || entity.State.BombPosition != droppedPosition
            || !entity.TryPickup(20, droppedPosition))
        {
            throw new InvalidOperationException("Bomb entity did not enforce carrier-only drop and subsequent pickup.");
        }

        System.Numerics.Vector2 carrierPosition = new(20.0f, 30.0f);
        entity.TickPlant(20, carrierPosition, canPlant: true, deltaSeconds: 2.0);
        if (entity.State.Phase != BombEntityPhase.Planting
            || Math.Abs(entity.State.PlantProgressSeconds - 2.0) > 0.001
            || entity.State.BombPosition != carrierPosition)
        {
            throw new InvalidOperationException("Bomb entity did not advance its own plant clock.");
        }

        entity.TickPlant(20, carrierPosition, canPlant: false, deltaSeconds: 0.1);
        if (entity.State.Phase != BombEntityPhase.Carried
            || entity.State.PlantProgressSeconds != 0.0
            || entity.State.CarrierMatchPlayerId != 20
            || !events.Exists(item => item.Event == BombEntityEvent.PlantCancelled && item.ActorId == 20))
        {
            throw new InvalidOperationException("Invalid planting input did not cancel and reset plant progress.");
        }

        entity.TickPlant(20, carrierPosition, canPlant: true, deltaSeconds: 3.0);
        if (entity.State.Phase != BombEntityPhase.Planted
            || entity.State.CarrierMatchPlayerId is not null
            || entity.State.FuseRemainingSeconds != 40.0
            || entity.State.SuccessfulPlantCount != 1
            || !events.Exists(item => item.Event == BombEntityEvent.BombPlanted && item.ActorId == 20))
        {
            throw new InvalidOperationException("Bomb entity did not emit the completed plant with the original actor identity.");
        }

        entity.TickDefuse(30, 2.0);
        if (entity.State.Phase != BombEntityPhase.Defusing
            || entity.State.ActiveInteractorMatchPlayerId != 30
            || Math.Abs(entity.State.DefuseProgressSeconds - 2.0) > 0.001)
        {
            throw new InvalidOperationException("Bomb entity did not advance the defuse clock for the submitted actor.");
        }

        entity.TickDefuse(null, 0.1);
        if (entity.State.Phase != BombEntityPhase.Planted
            || entity.State.ActiveInteractorMatchPlayerId is not null
            || entity.State.DefuseProgressSeconds != 0.0
            || !events.Exists(item => item.Event == BombEntityEvent.DefuseCancelled && item.ActorId == 30))
        {
            throw new InvalidOperationException("An invalid defuse command did not cancel the active defuser.");
        }

        entity.TickDefuse(31, 5.0);
        if (entity.State.Phase != BombEntityPhase.Defused
            || entity.State.FuseRemainingSeconds != 0.0
            || !events.Exists(item => item.Event == BombEntityEvent.BombDefused && item.ActorId == 31))
        {
            throw new InvalidOperationException("Bomb entity did not prioritize completed defuse and preserve its actor.");
        }

        entity.TickDefuse(null, 10.0);
        if (entity.State.Phase != BombEntityPhase.Defused)
        {
            throw new InvalidOperationException("A terminal Bomb entity accepted additional fuse/defuse ticks.");
        }

        BombEntity unavailableCarrier = new(new BombEntityRules(1.0, 1.0, 10.0));
        List<(BombEntityEvent Event, int ActorId)> unavailableEvents = new();
        unavailableCarrier.EventEmitted += (entityEvent, actorId) => unavailableEvents.Add((entityEvent, actorId));
        if (!unavailableCarrier.SpawnAt(spawnPosition)
            || !unavailableCarrier.TryPickup(40, spawnPosition))
        {
            throw new InvalidOperationException("Could not prepare Bomb unavailable-carrier test.");
        }

        unavailableCarrier.NotifyParticipantUnavailable(40, droppedPosition);
        if (unavailableCarrier.State.Phase != BombEntityPhase.Dropped
            || unavailableCarrier.State.CarrierMatchPlayerId is not null
            || unavailableCarrier.State.BombPosition != droppedPosition
            || !unavailableEvents.Exists(item => item.Event == BombEntityEvent.BombDropped && item.ActorId == 40))
        {
            throw new InvalidOperationException("An unavailable carrier did not drop the Bomb at its last authoritative position.");
        }

        BombEntity unavailableDefuser = new(new BombEntityRules(1.0, 1.0, 10.0));
        List<(BombEntityEvent Event, int ActorId)> defuserEvents = new();
        unavailableDefuser.EventEmitted += (entityEvent, actorId) => defuserEvents.Add((entityEvent, actorId));
        if (!unavailableDefuser.SpawnAt(spawnPosition)
            || !unavailableDefuser.TryPickup(50, spawnPosition))
        {
            throw new InvalidOperationException("Could not prepare Bomb unavailable-defuser test.");
        }

        unavailableDefuser.TickPlant(50, spawnPosition, canPlant: true, deltaSeconds: 1.0);
        unavailableDefuser.TickDefuse(60, 0.25);
        unavailableDefuser.NotifyParticipantUnavailable(60, droppedPosition);
        if (unavailableDefuser.State.Phase != BombEntityPhase.Planted
            || unavailableDefuser.State.ActiveInteractorMatchPlayerId is not null
            || unavailableDefuser.State.DefuseProgressSeconds != 0.0
            || !defuserEvents.Exists(item => item.Event == BombEntityEvent.DefuseCancelled && item.ActorId == 60))
        {
            throw new InvalidOperationException("An unavailable Defuser did not cancel the defuse interaction.");
        }

        BombEntity deadlineDefuse = new(new BombEntityRules(1.0, 5.0, 5.0));
        List<BombEntityEvent> deadlineEvents = new();
        deadlineDefuse.EventEmitted += (entityEvent, _) => deadlineEvents.Add(entityEvent);
        deadlineDefuse.SpawnAt(spawnPosition);
        deadlineDefuse.TryPickup(70, spawnPosition);
        deadlineDefuse.TickPlant(70, spawnPosition, canPlant: true, deltaSeconds: 1.0);
        deadlineDefuse.TickDefuse(71, 5.0);
        if (deadlineDefuse.State.Phase != BombEntityPhase.Defused
            || deadlineEvents.Contains(BombEntityEvent.BombExploded))
        {
            throw new InvalidOperationException("Defuse completion did not win over fuse expiry at the same deadline.");
        }

        BombEntity timedOut = new(new BombEntityRules(1.0, 5.0, 5.0));
        List<BombEntityEvent> timeoutEvents = new();
        timedOut.EventEmitted += (entityEvent, _) => timeoutEvents.Add(entityEvent);
        timedOut.SpawnAt(spawnPosition);
        timedOut.TryPickup(80, spawnPosition);
        timedOut.TickPlant(80, spawnPosition, canPlant: true, deltaSeconds: 1.0);
        timedOut.TickDefuse(null, 5.0);
        if (timedOut.State.Phase != BombEntityPhase.Detonated
            || !timeoutEvents.Contains(BombEntityEvent.BombExploded))
        {
            throw new InvalidOperationException("Fuse expiry did not emit the BombExploded entity event.");
        }

        entity.ResetForRound();
        if (entity.State.Phase != BombEntityPhase.Inactive
            || entity.State.CarrierMatchPlayerId is not null
            || entity.State.ActiveInteractorMatchPlayerId is not null)
        {
            throw new InvalidOperationException("Bomb entity did not clear its state at Round teardown.");
        }
    }

    private static async Task AssertBombSiteScene(Node runner)
    {
        PackedScene arenaScene = GD.Load<PackedScene>("res://scenes/arena/test_arena.tscn")
            ?? throw new InvalidOperationException("Could not load the test arena scene.");
        Node2D arena = arenaScene.Instantiate<Node2D>();
        runner.AddChild(arena);

        try
        {
            Marker2D bombSpawnPoint = arena.GetNodeOrNull<Marker2D>("BombSpawnPoint")
                ?? throw new InvalidOperationException("TestArena is missing its authored BombSpawnPoint.");
            BombWorldObject bombObject = arena.GetNode<BombWorldObject>("BombWorldObject");
            Node2D bombSites = arena.GetNode<Node2D>("BombSites");
            BombSiteArea siteA = bombSites.GetNode<BombSiteArea>("SiteA");
            BombSiteArea siteB = bombSites.GetNode<BombSiteArea>("SiteB");

            if (siteA.SiteId != "A"
                || siteB.SiteId != "B"
                || string.IsNullOrWhiteSpace(siteA.SiteId)
                || string.IsNullOrWhiteSpace(siteB.SiteId))
            {
                throw new InvalidOperationException(
                    "The test arena Bomb Sites do not have distinct, configured SiteIds.");
            }

            if (siteA.SiteShape is not RectangleShape2D shapeA
                || siteB.SiteShape is not RectangleShape2D shapeB)
            {
                throw new InvalidOperationException(
                    "The test arena Bomb Sites must expose editable RectangleShape2D resources.");
            }

            if (shapeA.GetInstanceId() == shapeB.GetInstanceId())
            {
                throw new InvalidOperationException(
                    "Bomb Site shape resources are shared between map instances.");
            }

            Vector2 siteBOriginalSize = shapeB.Size;
            shapeA.Size = new Vector2(180.0f, 200.0f);
            if (shapeB.Size != siteBOriginalSize)
            {
                throw new InvalidOperationException(
                    "Resizing one Bomb Site also changed the other site's shape resource.");
            }

            PackedScene characterScene = GD.Load<PackedScene>("res://scenes/character/character.tscn")
                ?? throw new InvalidOperationException("Could not load the Player scene for Bomb Site overlap testing.");
            CharacterController player = characterScene.Instantiate<CharacterController>();
            arena.GetNode<Node2D>("SpawnedCharacters").AddChild(player);

            player.GlobalPosition = siteA.GlobalPosition;
            await runner.ToSignal(runner.GetTree(), SceneTree.SignalName.PhysicsFrame);
            await runner.ToSignal(runner.GetTree(), SceneTree.SignalName.PhysicsFrame);
            if (!siteA.ContainsBody(player))
            {
                throw new InvalidOperationException(
                    "Bomb Site A did not detect a Player body inside its authored region.");
            }

            player.GlobalPosition = Vector2.Zero;
            await runner.ToSignal(runner.GetTree(), SceneTree.SignalName.PhysicsFrame);
            await runner.ToSignal(runner.GetTree(), SceneTree.SignalName.PhysicsFrame);
            if (siteA.ContainsBody(player) || siteB.ContainsBody(player))
            {
                throw new InvalidOperationException(
                    "A Bomb Site continued reporting a Player after it moved outside both regions.");
            }

            int pickupRequests = 0;
            Action<Node2D> pickupHandler = candidate =>
            {
                if (candidate == player) pickupRequests++;
            };
            bombObject.PickupCandidateDetected += pickupHandler;
            bombObject.ConfigureAuthority(true);
            bombObject.ApplySnapshot(new BombModeSnapshot(
                1, BombEntityPhase.Dropped, bombSpawnPoint.GlobalPosition,
                0, 0, 0.0f, 0.0f, 0.0f, 100.0f));
            for (int frame = 0; frame < 4; frame++)
            {
                await runner.ToSignal(runner.GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            if (pickupRequests != 1)
            {
                throw new InvalidOperationException(
                    $"BombWorldObject did not emit exactly one pickup candidate from its Area2D; got {pickupRequests}.");
            }

            bombObject.SuppressPickupUntilExit(player);
            bombObject.ApplySnapshot(new BombModeSnapshot(
                1, BombEntityPhase.Dropped, bombSpawnPoint.GlobalPosition,
                0, 0, 0.0f, 0.0f, 0.0f, 100.0f));
            for (int frame = 0; frame < 3; frame++)
            {
                await runner.ToSignal(runner.GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            if (pickupRequests != 1)
            {
                throw new InvalidOperationException("The previous carrier could immediately pick up the Bomb without leaving its Area2D.");
            }

            player.GlobalPosition = bombSpawnPoint.GlobalPosition + new Vector2(120.0f, 0.0f);
            for (int frame = 0; frame < 3; frame++)
            {
                await runner.ToSignal(runner.GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            player.GlobalPosition = bombSpawnPoint.GlobalPosition;
            for (int frame = 0; frame < 4; frame++)
            {
                await runner.ToSignal(runner.GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            if (pickupRequests != 2)
            {
                throw new InvalidOperationException("The previous carrier could not repick the Bomb after leaving and re-entering its Area2D.");
            }

            Area2D defuseArea = bombObject.GetNode<Area2D>("DefuseArea");
            if (defuseArea.Monitoring)
            {
                throw new InvalidOperationException("DefuseArea must not monitor Players while the Bomb is only Dropped.");
            }

            bombObject.PickupCandidateDetected -= pickupHandler;
            bombObject.ConfigureAuthority(false);
            for (int frame = 0; frame < 3; frame++)
            {
                await runner.ToSignal(runner.GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            player.GlobalPosition = bombObject.GlobalPosition;
            bombObject.ApplySnapshot(new BombModeSnapshot(
                1, BombEntityPhase.Planted, bombObject.GlobalPosition,
                0, 0, 0.0f, 0.0f, 40.0f, 0.0f));
            for (int frame = 0; frame < 3; frame++)
            {
                await runner.ToSignal(runner.GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            if (defuseArea.Monitoring || bombObject.IsBodyInsideDefuseArea(player)
                || !bombObject.GetNode<Label>("Status").Text.Contains("HOLD E TO DEFUSE", StringComparison.Ordinal))
            {
                throw new InvalidOperationException(
                    "A client-side Bomb replica enabled DefuseArea or failed to present the defuse interaction prompt.");
            }

            bombObject.ConfigureAuthority(true);
            for (int frame = 0; frame < 3; frame++)
            {
                await runner.ToSignal(runner.GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            if (!defuseArea.Monitoring || !bombObject.IsBodyInsideDefuseArea(player))
            {
                throw new InvalidOperationException("Host DefuseArea did not detect a Player standing inside its authored radius.");
            }

            player.GlobalPosition = bombObject.GlobalPosition + new Vector2(120.0f, 0.0f);
            for (int frame = 0; frame < 3; frame++)
            {
                await runner.ToSignal(runner.GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            if (bombObject.IsBodyInsideDefuseArea(player))
            {
                throw new InvalidOperationException("DefuseArea continued detecting a Player after they left its radius.");
            }

            player.GlobalPosition = bombObject.GlobalPosition;
            for (int frame = 0; frame < 3; frame++)
            {
                await runner.ToSignal(runner.GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            if (!bombObject.IsBodyInsideDefuseArea(player))
            {
                throw new InvalidOperationException("A Player could not re-enter the DefuseArea after returning to the Bomb.");
            }

            bombObject.ApplySnapshot(new BombModeSnapshot(
                1, BombEntityPhase.Defused, bombObject.GlobalPosition,
                0, 0, 0.0f, 0.0f, 0.0f, 0.0f));
            for (int frame = 0; frame < 3; frame++)
            {
                await runner.ToSignal(runner.GetTree(), SceneTree.SignalName.PhysicsFrame);
            }

            if (defuseArea.Monitoring || bombObject.IsBodyInsideDefuseArea(player))
            {
                throw new InvalidOperationException("DefuseArea remained active after the Bomb reached a terminal Defused state.");
            }

            bombObject.ConfigureAuthority(false);

            player.GlobalPosition = siteB.GlobalPosition;
            await runner.ToSignal(runner.GetTree(), SceneTree.SignalName.PhysicsFrame);
            await runner.ToSignal(runner.GetTree(), SceneTree.SignalName.PhysicsFrame);
            if (!siteB.ContainsBody(player) || siteA.ContainsBody(player))
            {
                throw new InvalidOperationException(
                    "Bomb Site B overlap detection did not stay independent from Bomb Site A.");
            }
        }
        finally
        {
            arena.QueueFree();
            await runner.ToSignal(runner.GetTree(), SceneTree.SignalName.ProcessFrame);
        }
    }

}
