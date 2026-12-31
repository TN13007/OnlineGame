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
        AssertBombObjectiveRuntime();
        AssertBombRoundRuntimeOrdering();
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
            BombRoundTerminalEvent.BombDetonated);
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

private static void AssertBombObjectiveRuntime()
    {
        BombObjectiveRules rules = new(3, 5, 40);
        BombObjectiveRuntime runtime = new(rules);
        System.Numerics.Vector2 spawnPosition = new(25.0f, 50.0f);
        if (!runtime.SpawnAt(spawnPosition)
            || runtime.State.Phase != BombObjectivePhase.Dropped
            || runtime.State.CarrierMatchPlayerId is not null
            || runtime.State.BombPosition != spawnPosition
            || runtime.SpawnAt(System.Numerics.Vector2.Zero))
        {
            throw new InvalidOperationException("Round start did not spawn exactly one unclaimed Bomb at its authored position.");
        }

        BombActorSnapshot attackerA = CreateBombActor(1, CombatRole.Attacker, position: spawnPosition);
        BombActorSnapshot attackerB = CreateBombActor(2, CombatRole.Attacker, position: spawnPosition);
        BombActorSnapshot defender = CreateBombActor(3, CombatRole.Defender, position: spawnPosition);
        if (runtime.TryPickup(defender)
            || runtime.State.Phase != BombObjectivePhase.Dropped
            || runtime.State.CarrierMatchPlayerId is not null)
        {
            throw new InvalidOperationException("A Defender pickup attempt must leave the Bomb unclaimed and Dropped.");
        }

        if (!runtime.TryPickup(attackerA)
            || runtime.State.CarrierMatchPlayerId != 1
            || runtime.State.Phase != BombObjectivePhase.Carried
            || runtime.TryPickup(attackerB))
        {
            throw new InvalidOperationException("Only one eligible Attacker may claim the Dropped Bomb.");
        }

        System.Numerics.Vector2 droppedPosition = new(45.0f, 60.0f);
        if (runtime.TryDrop(2, droppedPosition) != BombObjectiveEvent.None
            || runtime.TryDrop(1, droppedPosition) != BombObjectiveEvent.BombDropped
            || runtime.State.Phase != BombObjectivePhase.Dropped
            || runtime.State.CarrierMatchPlayerId is not null
            || runtime.State.BombPosition != droppedPosition
            || !runtime.TryPickup(attackerB)
            || runtime.State.CarrierMatchPlayerId != 2)
        {
            throw new InvalidOperationException("Only the carrier could drop the Bomb or another Attacker could not recover it.");
        }

        BombActorSnapshot plantingCarrier = CreateBombActor(2, CombatRole.Attacker);
        if (runtime.Tick(plantingCarrier, 2.0) != BombObjectiveEvent.PlantProgressed
            || Math.Abs(runtime.State.PlantProgressSeconds - 2.0) > 0.001)
        {
            throw new InvalidOperationException("A current Attacker carrier holding Interact did not accumulate plant progress.");
        }

        FirearmDefinition pistolDefinition = GD.Load<FirearmDefinition>("res://resources/weapons/pistol.tres")
            ?? throw new InvalidOperationException("Could not load the Pistol definition for Bomb Inventory assertions.");
        InventoryItemDefinition bombDefinition = GD.Load<InventoryItemDefinition>("res://resources/items/bomb.tres")
            ?? throw new InvalidOperationException("Could not load the Bomb definition for Bomb Inventory assertions.");
        CharacterInventory slotSelection = new()
        {
            BombDefinition = bombDefinition
        };
        if (!slotSelection.TryAddInstance(pistolDefinition, "test_pistol") || !slotSelection.AddBombItem())
        {
            throw new InvalidOperationException("Test Inventory could not be initialized with a firearm and Bomb.");
        }

        BombObjectiveRuntime slotIndependentRuntime = new(rules);
        if (!slotIndependentRuntime.SpawnAt(System.Numerics.Vector2.Zero)
            || !slotIndependentRuntime.TryPickup(plantingCarrier)
            || slotSelection.SelectedItemInstanceId != "test_pistol"
            || slotIndependentRuntime.Tick(plantingCarrier, 1.0) != BombObjectiveEvent.PlantProgressed
            || !slotSelection.TrySelectItem(CharacterInventory.BombInstanceId)
            || slotIndependentRuntime.Tick(plantingCarrier, 1.0) != BombObjectiveEvent.PlantProgressed
            || !slotSelection.TrySelectItem("test_pistol")
            || slotIndependentRuntime.Tick(plantingCarrier, 1.0) != BombObjectiveEvent.BombPlanted
            || slotIndependentRuntime.State.Phase != BombObjectivePhase.Planted
            || slotIndependentRuntime.State.SuccessfulPlantCount != 1)
        {
            throw new InvalidOperationException(
                "Planting while holding Interact must progress across Inventory item selection changes and complete.");
        }

        BombActorSnapshot movingCarrier = CreateBombActor(2, CombatRole.Attacker, isStationary: false);
        if (runtime.Tick(movingCarrier, 0.1) != BombObjectiveEvent.PlantCancelled
            || runtime.State.Phase != BombObjectivePhase.Carried
            || runtime.State.PlantProgressSeconds != 0.0)
        {
            throw new InvalidOperationException("Movement did not cancel and reset plant progress.");
        }

        if (runtime.Tick(plantingCarrier, 3.0) != BombObjectiveEvent.BombPlanted
            || runtime.State.Phase != BombObjectivePhase.Planted
            || runtime.State.SuccessfulPlantCount != 1
            || Math.Abs(runtime.State.FuseRemainingSeconds - 40.0) > 0.001
            || runtime.TryPickup(attackerB))
        {
            throw new InvalidOperationException("A valid plant did not transition once to BombPlanted and start the fuse.");
        }

        if (runtime.Tick(defender, 5.0) != BombObjectiveEvent.BombDefused
            || runtime.State.Phase != BombObjectivePhase.Defused
            || runtime.State.FuseRemainingSeconds != 0.0
            || runtime.Tick(defender, 5.0) != BombObjectiveEvent.None)
        {
            throw new InvalidOperationException("A completed defuse did not win once and stop the fuse.");
        }

        BombObjectiveRules deadlineRules = new(1, 5, 5);
        BombActorSnapshot deadlineCarrier = CreateBombActor(1, CombatRole.Attacker);
        BombObjectiveRuntime deadlineRuntime = new(deadlineRules);
        if (!SpawnAndPickUp(deadlineRuntime, deadlineCarrier)
            || deadlineRuntime.Tick(deadlineCarrier, 1.0) != BombObjectiveEvent.BombPlanted
            || deadlineRuntime.Tick(defender, 5.0) != BombObjectiveEvent.BombDefused)
        {
            throw new InvalidOperationException("Defuse did not take priority over fuse expiry at the exact same deadline.");
        }

        BombObjectiveRuntime detonationRuntime = new(deadlineRules);
        if (!SpawnAndPickUp(detonationRuntime, deadlineCarrier)
            || detonationRuntime.Tick(deadlineCarrier, 1.0) != BombObjectiveEvent.BombPlanted
            || detonationRuntime.Tick(null, 5.0) != BombObjectiveEvent.BombDetonated
            || detonationRuntime.State.Phase != BombObjectivePhase.Detonated
            || detonationRuntime.Tick(null, 1.0) != BombObjectiveEvent.None)
        {
            throw new InvalidOperationException("Fuse expiry did not detonate once or reject later objective ticks.");
        }

        BombObjectiveRuntime cancelledDefuseRuntime = new(rules);
        if (!SpawnAndPickUp(cancelledDefuseRuntime, deadlineCarrier)
            || cancelledDefuseRuntime.Tick(deadlineCarrier, 3.0) != BombObjectiveEvent.BombPlanted
            || cancelledDefuseRuntime.Tick(defender, 2.0) != BombObjectiveEvent.DefuseProgressed
            || cancelledDefuseRuntime.Tick(
                CreateBombActor(3, CombatRole.Defender, isNearBomb: false),
                1.0) != BombObjectiveEvent.DefuseCancelled
            || cancelledDefuseRuntime.State.Phase != BombObjectivePhase.Planted
            || cancelledDefuseRuntime.State.DefuseProgressSeconds != 0.0)
        {
            throw new InvalidOperationException("Invalid defuse conditions did not cancel and reset defuse progress.");
        }

        BombObjectiveRuntime attackerCannotDefuseRuntime = new(rules);
        if (!SpawnAndPickUp(attackerCannotDefuseRuntime, deadlineCarrier)
            || attackerCannotDefuseRuntime.Tick(deadlineCarrier, 3.0) != BombObjectiveEvent.BombPlanted
            || attackerCannotDefuseRuntime.Tick(attackerA, 0.25) != BombObjectiveEvent.None
            || attackerCannotDefuseRuntime.State.Phase != BombObjectivePhase.Planted
            || attackerCannotDefuseRuntime.State.ActiveInteractorMatchPlayerId is not null
            || attackerCannotDefuseRuntime.State.DefuseProgressSeconds != 0.0)
        {
            throw new InvalidOperationException("An Attacker was allowed to interact with the Defuse objective.");
        }

        BombActorSnapshot firstDefender = CreateBombActor(3, CombatRole.Defender);
        BombActorSnapshot secondDefender = CreateBombActor(4, CombatRole.Defender);
        BombObjectiveRuntime handedOffDefuseRuntime = new(rules);
        if (!SpawnAndPickUp(handedOffDefuseRuntime, deadlineCarrier)
            || handedOffDefuseRuntime.Tick(deadlineCarrier, 3.0) != BombObjectiveEvent.BombPlanted
            || handedOffDefuseRuntime.Tick(firstDefender, 2.0) != BombObjectiveEvent.DefuseProgressed
            || handedOffDefuseRuntime.State.ActiveInteractorMatchPlayerId != 3
            || Math.Abs(handedOffDefuseRuntime.State.DefuseProgressSeconds - 2.0) > 0.001
            || handedOffDefuseRuntime.Tick(
                CreateBombActor(3, CombatRole.Defender, isHoldingInteract: false),
                0.1) != BombObjectiveEvent.DefuseCancelled
            || handedOffDefuseRuntime.State.ActiveInteractorMatchPlayerId is not null
            || handedOffDefuseRuntime.State.DefuseProgressSeconds != 0.0
            || handedOffDefuseRuntime.Tick(secondDefender, 2.0) != BombObjectiveEvent.DefuseProgressed
            || handedOffDefuseRuntime.State.ActiveInteractorMatchPlayerId != 4
            || Math.Abs(handedOffDefuseRuntime.State.DefuseProgressSeconds - 2.0) > 0.001
            || handedOffDefuseRuntime.Tick(secondDefender, 3.0) != BombObjectiveEvent.BombDefused)
        {
            throw new InvalidOperationException(
                "Defuse release did not cancel/reset the first Defender or let the next Defender finish from zero.");
        }

        BombObjectiveRuntime unavailableDefuserRuntime = new(rules);
        if (!SpawnAndPickUp(unavailableDefuserRuntime, deadlineCarrier)
            || unavailableDefuserRuntime.Tick(deadlineCarrier, 3.0) != BombObjectiveEvent.BombPlanted
            || unavailableDefuserRuntime.Tick(firstDefender, 2.0) != BombObjectiveEvent.DefuseProgressed
            || unavailableDefuserRuntime.NotifyParticipantUnavailable(
                3, new System.Numerics.Vector2(10.0f, 20.0f)) != BombObjectiveEvent.DefuseCancelled
            || unavailableDefuserRuntime.State.Phase != BombObjectivePhase.Planted
            || unavailableDefuserRuntime.State.ActiveInteractorMatchPlayerId is not null
            || unavailableDefuserRuntime.State.DefuseProgressSeconds != 0.0)
        {
            throw new InvalidOperationException("An unavailable active Defender did not cancel and reset their defuse.");
        }

        BombObjectiveRuntime disconnectedPlanterRuntime = new(rules);
        if (!SpawnAndPickUp(disconnectedPlanterRuntime, deadlineCarrier)
            || disconnectedPlanterRuntime.Tick(deadlineCarrier, 1.0) != BombObjectiveEvent.PlantProgressed
            || disconnectedPlanterRuntime.NotifyParticipantUnavailable(
                1, new System.Numerics.Vector2(10.0f, 20.0f)) != BombObjectiveEvent.BombDropped
            || disconnectedPlanterRuntime.State.PlantProgressSeconds != 0.0
            || disconnectedPlanterRuntime.State.Phase != BombObjectivePhase.Dropped)
        {
            throw new InvalidOperationException("Carrier disconnection during plant did not drop the Bomb and reset progress.");
        }

        runtime.ResetForRound();
        if (runtime.State.Phase != BombObjectivePhase.Inactive
            || runtime.State.CarrierMatchPlayerId is not null
            || runtime.State.SuccessfulPlantCount != 0)
        {
            throw new InvalidOperationException("Bomb objective state was not reset for the next Round.");
        }
    }

private static BombActorSnapshot CreateBombActor(
        int matchPlayerId,
        CombatRole role,
        bool isAlive = true,
        bool isConnected = true,
        bool isStationary = true,
        bool isInsideBombSite = true,
        bool isNearBomb = true,
        bool isHoldingInteract = true,
        System.Numerics.Vector2? position = null)
    {
        return new BombActorSnapshot(
            matchPlayerId,
            role,
            isAlive,
            isConnected,
            position ?? System.Numerics.Vector2.Zero,
            isStationary,
            isInsideBombSite,
            isNearBomb,
            isHoldingInteract);
    }

private static bool SpawnAndPickUp(BombObjectiveRuntime runtime, BombActorSnapshot carrier)
    {
        return runtime.SpawnAt(System.Numerics.Vector2.Zero) && runtime.TryPickup(carrier);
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
                1, BombObjectivePhase.Dropped, bombSpawnPoint.GlobalPosition,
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
                1, BombObjectivePhase.Dropped, bombSpawnPoint.GlobalPosition,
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
                1, BombObjectivePhase.Planted, bombObject.GlobalPosition,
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
                1, BombObjectivePhase.Defused, bombObject.GlobalPosition,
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

private static void AssertBombRoundRuntimeOrdering()
    {
        RoleAssignmentRules roles = new(startingAttackerTeamId: 0, roundsPerSwitch: 3);
        BombObjectiveRules boundaryRules = new(
            plantDurationSeconds: 1,
            defuseDurationSeconds: 5,
            fuseDurationSeconds: 40);
        BombActorSnapshot attacker = CreateBombActor(1, CombatRole.Attacker);
        BombActorSnapshot defender = CreateBombActor(2, CombatRole.Defender);

        BombObjectiveRuntime plantAtDeadlineBomb = new(boundaryRules);
        if (!SpawnAndPickUp(plantAtDeadlineBomb, attacker))
        {
            throw new InvalidOperationException("Could not start Bomb objective for plant/timeout ordering test.");
        }

        BombRoundRuntime plantAtDeadlineRound = new(
            roundIndex: 1,
            playedRoundsBeforeRound: 0,
            roleAssignment: roles,
            bombObjective: plantAtDeadlineBomb,
            roundDurationSeconds: 1);
        if (plantAtDeadlineRound.TickBombRound(
                1,
                attacker,
                teamACanContinue: true,
                teamBCanContinue: true) is not null
            || plantAtDeadlineBomb.State.Phase != BombObjectivePhase.Planted
            || Math.Abs(plantAtDeadlineRound.RemainingRoundSeconds - 1.0) > 0.001)
        {
            throw new InvalidOperationException(
                "Plant completion at the Round-clock boundary did not switch to BombPlanted before timeout advancement.");
        }

        BombObjectiveRuntime defuseWinBomb = new(boundaryRules);
        if (!SpawnAndPickUp(defuseWinBomb, attacker))
        {
            throw new InvalidOperationException("Could not start Bomb objective for successful defuse Round test.");
        }

        BombRoundRuntime defuseWinRound = new(
            roundIndex: 1,
            playedRoundsBeforeRound: 0,
            roleAssignment: roles,
            bombObjective: defuseWinBomb,
            roundDurationSeconds: 1);
        if (defuseWinRound.TickBombRound(
                1,
                attacker,
                teamACanContinue: true,
                teamBCanContinue: true) is not null
            || defuseWinBomb.State.Phase != BombObjectivePhase.Planted)
        {
            throw new InvalidOperationException("The Bomb did not enter Planted before the Defuse Round test.");
        }

        RoundResult? defuseResult = defuseWinRound.TickBombRound(
            5,
            defender,
            teamACanContinue: true,
            teamBCanContinue: true);
        if (defuseResult?.WinningTeamId != 1
            || defuseResult.Reason != RoundOutcomeReason.ObjectiveSecured
            || defuseWinBomb.State.Phase != BombObjectivePhase.Defused
            || defuseWinBomb.State.FuseRemainingSeconds != 0.0
            || Math.Abs(defuseWinRound.RemainingRoundSeconds - 1.0) > 0.001)
        {
            throw new InvalidOperationException(
                "A completed Defuse did not resolve the Round for Defenders while keeping the Round clock stopped.");
        }

        BombObjectiveRules tiedDeadlineRules = new(
            plantDurationSeconds: 1,
            defuseDurationSeconds: 5,
            fuseDurationSeconds: 5);
        BombObjectiveRuntime tiedDefuseAndFuseBomb = new(tiedDeadlineRules);
        if (!SpawnAndPickUp(tiedDefuseAndFuseBomb, attacker))
        {
            throw new InvalidOperationException("Could not start the same-tick Defuse/Fuse boundary test.");
        }

        BombRoundRuntime tiedDefuseAndFuseRound = new(
            roundIndex: 1,
            playedRoundsBeforeRound: 0,
            roleAssignment: roles,
            bombObjective: tiedDefuseAndFuseBomb,
            roundDurationSeconds: 1);
        if (tiedDefuseAndFuseRound.TickBombRound(
                1,
                attacker,
                teamACanContinue: true,
                teamBCanContinue: true) is not null
            || tiedDefuseAndFuseBomb.State.Phase != BombObjectivePhase.Planted
            || Math.Abs(tiedDefuseAndFuseBomb.State.FuseRemainingSeconds - 5.0) > 0.001)
        {
            throw new InvalidOperationException("The tied-deadline test did not plant the Bomb with a five-second fuse.");
        }

        RoundResult? tiedDeadlineResult = tiedDefuseAndFuseRound.TickBombRound(
            5,
            defender,
            teamACanContinue: true,
            teamBCanContinue: true);
        if (tiedDeadlineResult?.WinningTeamId != 1
            || tiedDeadlineResult.Reason != RoundOutcomeReason.ObjectiveSecured
            || tiedDefuseAndFuseBomb.State.Phase != BombObjectivePhase.Defused
            || tiedDefuseAndFuseBomb.State.FuseRemainingSeconds != 0.0)
        {
            throw new InvalidOperationException(
                "Defuse completion did not win over Fuse expiry when both deadlines were reached in the same simulation step.");
        }

        RoundResult? lateTiedDeadlineResult = tiedDefuseAndFuseRound.TickBombRound(
            100,
            null,
            teamACanContinue: false,
            teamBCanContinue: false);
        if (lateTiedDeadlineResult?.WinningTeamId != 1
            || lateTiedDeadlineResult.Reason != RoundOutcomeReason.ObjectiveSecured
            || tiedDefuseAndFuseBomb.State.Phase != BombObjectivePhase.Defused)
        {
            throw new InvalidOperationException(
                "A late tick overwrote the committed same-step Defuse/Fuse result.");
        }

        BombObjectiveRuntime eliminationAtPlantBomb = new(boundaryRules);
        if (!SpawnAndPickUp(eliminationAtPlantBomb, attacker))
        {
            throw new InvalidOperationException("Could not start Bomb objective for elimination/plant ordering test.");
        }

        BombRoundRuntime eliminationAtPlantRound = new(
            roundIndex: 1,
            playedRoundsBeforeRound: 0,
            roleAssignment: roles,
            bombObjective: eliminationAtPlantBomb,
            roundDurationSeconds: 1);
        RoundResult? eliminationResult = eliminationAtPlantRound.TickBombRound(
            1,
            attacker,
            teamACanContinue: false,
            teamBCanContinue: true);
        if (eliminationResult?.WinningTeamId != 1
            || eliminationResult.Reason != RoundOutcomeReason.TeamCannotContinue
            || eliminationAtPlantBomb.State.Phase != BombObjectivePhase.Carried
            || eliminationAtPlantBomb.State.PlantProgressSeconds != 0.0)
        {
            throw new InvalidOperationException(
                "Pre-plant team viability did not resolve before same-step plant progress.");
        }

        BombObjectiveRuntime plantedDefenderEliminationBomb = new(boundaryRules);
        if (!SpawnAndPickUp(plantedDefenderEliminationBomb, attacker))
        {
            throw new InvalidOperationException("Could not start Bomb objective for post-plant Defender elimination test.");
        }

        BombRoundRuntime plantedDefenderEliminationRound = new(
            roundIndex: 1,
            playedRoundsBeforeRound: 0,
            roleAssignment: roles,
            bombObjective: plantedDefenderEliminationBomb,
            roundDurationSeconds: 1);
        plantedDefenderEliminationRound.TickBombRound(
            1,
            attacker,
            teamACanContinue: true,
            teamBCanContinue: true);
        RoundResult? afterDefenderElimination = plantedDefenderEliminationRound.TickBombRound(
            1,
            null,
            teamACanContinue: true,
            teamBCanContinue: false);
        if (afterDefenderElimination?.WinningTeamId != 0
            || afterDefenderElimination?.Reason != RoundOutcomeReason.ObjectiveUncontested
            || plantedDefenderEliminationBomb.State.Phase != BombObjectivePhase.Planted
            || Math.Abs(plantedDefenderEliminationBomb.State.FuseRemainingSeconds - 40.0) > 0.001
            || Math.Abs(plantedDefenderEliminationRound.RemainingRoundSeconds - 1.0) > 0.001)
        {
            throw new InvalidOperationException(
                "Eliminating the last Defender after plant did not award Attackers before the next objective/fuse tick.");
        }

        BombObjectiveRuntime plantedAttackerEliminationBomb = new(boundaryRules);
        if (!SpawnAndPickUp(plantedAttackerEliminationBomb, attacker))
        {
            throw new InvalidOperationException("Could not start Bomb objective for post-plant Attacker elimination test.");
        }

        BombRoundRuntime plantedAttackerEliminationRound = new(
            roundIndex: 1,
            playedRoundsBeforeRound: 0,
            roleAssignment: roles,
            bombObjective: plantedAttackerEliminationBomb,
            roundDurationSeconds: 1);
        plantedAttackerEliminationRound.TickBombRound(
            1,
            attacker,
            teamACanContinue: true,
            teamBCanContinue: true);
        RoundResult? afterAttackerElimination = plantedAttackerEliminationRound.TickBombRound(
            1,
            null,
            teamACanContinue: false,
            teamBCanContinue: true);
        if (afterAttackerElimination is not null
            || plantedAttackerEliminationBomb.State.Phase != BombObjectivePhase.Planted
            || Math.Abs(plantedAttackerEliminationBomb.State.FuseRemainingSeconds - 39.0) > 0.001
            || Math.Abs(plantedAttackerEliminationRound.RemainingRoundSeconds - 1.0) > 0.001)
        {
            throw new InvalidOperationException(
                "Eliminating all Attackers after plant incorrectly ended the Round or stopped the Bomb fuse.");
        }

        BombObjectiveRuntime timeoutBomb = new(boundaryRules);
        if (!SpawnAndPickUp(timeoutBomb, attacker))
        {
            throw new InvalidOperationException("Could not start Bomb objective for timeout test.");
        }

        BombRoundRuntime timeoutRound = new(
            roundIndex: 1,
            playedRoundsBeforeRound: 0,
            roleAssignment: roles,
            bombObjective: timeoutBomb,
            roundDurationSeconds: 1);
        RoundResult? timeout = timeoutRound.TickBombRound(
            1,
            null,
            teamACanContinue: true,
            teamBCanContinue: true);
        if (timeout?.WinningTeamId != 1
            || timeout.Reason != RoundOutcomeReason.RoundClockExpired)
        {
            throw new InvalidOperationException("Unplanted Round timeout did not award the Defender.");
        }
    }
}
