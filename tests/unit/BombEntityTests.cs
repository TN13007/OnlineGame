using System;
using System.Collections.Generic;
using System.Linq;
using Xunit;

/// <summary>Engine-free tests for the Bomb domain Entity.</summary>
public sealed class BombEntityTests
{
    [Fact]
    public void ExistingEntityTransitionAssertionsPass()
    {
        BombEntityAssertions.AssertEntityTransitions();
    }

    [Fact]
    public void StateContractExposesOnlyGetterProperties()
    {
        var stateProperty = typeof(BombEntity).GetProperty(nameof(BombEntity.State));
        Assert.NotNull(stateProperty);
        Assert.Equal(typeof(IBombEntityState), stateProperty.PropertyType);
        Assert.All(typeof(IBombEntityState).GetProperties(), property => Assert.Null(property.SetMethod));
    }
}

internal static class BombEntityAssertions
{
    public static void AssertEntityTransitions()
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
}
