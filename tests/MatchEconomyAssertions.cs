using System;
using System.Collections.Generic;

/// <summary>Deterministic Match wallet, reward and Bomb-action attribution assertions.</summary>
public static class MatchEconomyAssertions
{
    public static void Run()
    {
        MatchRoster roster = MatchRoster.CreateCandidate(new[]
        {
            new MatchPlayerSeed(11, 0, 0),
            new MatchPlayerSeed(12, 0, 1),
            new MatchPlayerSeed(13, 1, 0),
            new MatchPlayerSeed(14, 1, 1)
        });
        MatchEconomyRuntime economy = new(roster);
        AssertRewardTable();

        foreach (MatchPlayer player in roster.Players)
        {
            AssertBalance(economy, player.MatchPlayerId, MatchEconomyRules.StartingBalance);
        }

        if (economy.BeginRound(2) || !economy.BeginRound(1) || economy.BeginRound(1))
        {
            throw new InvalidOperationException("Economy accepted an out-of-order or duplicate active Round.");
        }

        if (!economy.TryRecordKillReward(1, 1, 3, "pistol")
            || economy.TryRecordKillReward(1, 1, 3, "sniper")
            || economy.TryRecordKillReward(1, 1, 4, "unknown")
            || economy.TryRecordKillReward(1, 2, 4, "looted-light-rifle-instance-42")
            || !economy.TryRecordKillReward(1, 2, 4, "light_rifle")
            || economy.TryRecordKillReward(1, 1, 1, "pistol")
            || !economy.TryRecordBombReward(1, 1, MatchEconomyAction.BombPlant)
            || economy.TryRecordBombReward(1, 3, MatchEconomyAction.BombPlant)
            || !economy.TryRecordBombReward(1, 3, MatchEconomyAction.BombDefuse)
            || economy.TryRecordBombReward(1, 3, (MatchEconomyAction)99))
        {
            throw new InvalidOperationException("Economy did not validate or deduplicate authoritative personal reward events.");
        }

        RoundResult firstWin = RoundResult.TeamWin(1, 0, RoundOutcomeReason.TeamCannotContinue);
        if (economy.TrySettleRound(firstWin, new[] { 1, 1, 3, 4 })
            || economy.ActiveRoundIndex != 1)
        {
            throw new InvalidOperationException("Economy accepted a duplicate participant or changed Round state after rejecting settlement.");
        }
        AssertBalance(economy, 1, MatchEconomyRules.StartingBalance);
        AssertStreaks(economy, teamA: 0, teamB: 0);

        if (!economy.TrySettleRound(
                firstWin,
                new[] { 1, 2, 3, 4 },
                out MatchEconomySettlement? firstSettlement)
            || firstSettlement is null
            || economy.TrySettleRound(firstWin, new[] { 1, 2, 3, 4 })
            || economy.ActiveRoundIndex is not null
            || economy.TryRecordBombReward(1, 1, MatchEconomyAction.BombPlant)
            || economy.TryRecordKillReward(1, 2, 4, "light_rifle"))
        {
            throw new InvalidOperationException("Round settlement was not exactly once or accepted a late action.");
        }
        AssertSettlementReport(firstSettlement);

        AssertBalance(economy, 1, 4400);
        AssertBalance(economy, 2, 4100);
        AssertBalance(economy, 3, 3000);
        AssertBalance(economy, 4, 2700);
        AssertStreaks(economy, teamA: 0, teamB: 1);

        if (!economy.BeginRound(2)
            || !economy.TrySettleRound(
                RoundResult.Draw(2, RoundOutcomeReason.BothTeamsCannotContinue),
                new[] { 1, 2, 3, 4 }))
        {
            throw new InvalidOperationException("Economy failed to settle a Draw.");
        }

        AssertBalance(economy, 1, 6400);
        AssertBalance(economy, 2, 6100);
        AssertBalance(economy, 3, 5000);
        AssertBalance(economy, 4, 4700);
        AssertStreaks(economy, teamA: 0, teamB: 1);

        if (!roster.TryMarkForfeited(4)
            || !economy.BeginRound(3))
        {
            throw new InvalidOperationException("Could not establish the terminal Forfeit test state.");
        }

        RoundResult thirdResult = RoundResult.TeamWin(3, 1, RoundOutcomeReason.TeamCannotContinue);
        if (economy.TryRecordBombReward(3, 4, MatchEconomyAction.BombPlant)
            || economy.TrySettleRound(thirdResult, new[] { 1, 2, 3, 4 })
            || !economy.TrySettleRound(thirdResult, new[] { 1, 2, 3 }))
        {
            throw new InvalidOperationException("Forfeit eligibility or participant validation was handled incorrectly.");
        }

        AssertBalance(economy, 1, 8300);
        AssertBalance(economy, 2, 8000);
        AssertBalance(economy, 3, 8000);
        AssertBalance(economy, 4, 4700);
        AssertStreaks(economy, teamA: 1, teamB: 0);

        if (!economy.BeginRound(4)
            || !economy.TrySettleRound(
                RoundResult.TeamWin(4, 1, RoundOutcomeReason.TeamCannotContinue),
                new[] { 1, 2, 3 })
            || !economy.BeginRound(5)
            || !economy.TrySettleRound(
                RoundResult.TeamWin(5, 1, RoundOutcomeReason.TeamCannotContinue),
                new[] { 1, 2, 3 }))
        {
            throw new InvalidOperationException("Economy failed consecutive-loss payout progression.");
        }

        AssertBalance(economy, 1, 13600);
        AssertBalance(economy, 2, 13300);
        AssertBalance(economy, 3, 14000);
        AssertBalance(economy, 4, 4700);
        AssertStreaks(economy, teamA: 3, teamB: 0);

        if (!economy.BeginRound(6)
            || !economy.TrySettleRound(
                RoundResult.TeamWin(6, 0, RoundOutcomeReason.TeamCannotContinue),
                new[] { 1, 2, 3 }))
        {
            throw new InvalidOperationException("Economy failed to reset the losing streak after a Team win.");
        }

        AssertBalance(economy, 1, 16600);
        AssertBalance(economy, 2, 16300);
        AssertBalance(economy, 3, 15900);
        AssertBalance(economy, 4, 4700);
        AssertStreaks(economy, teamA: 0, teamB: 1);

        MatchRoster nextRoster = MatchRoster.CreateCandidate(new[]
        {
            new MatchPlayerSeed(21, 0, 0),
            new MatchPlayerSeed(22, 1, 0)
        });
        MatchEconomyRuntime nextMatchEconomy = new(nextRoster);
        AssertBalance(nextMatchEconomy, 1, MatchEconomyRules.StartingBalance);
        AssertBalance(nextMatchEconomy, 2, MatchEconomyRules.StartingBalance);

        AssertWalletSpending();
        AssertBombActionAttribution();
    }

    private static void AssertWalletSpending()
    {
        MatchRoster roster = MatchRoster.CreateCandidate(new[]
        {
            new MatchPlayerSeed(31, 0, 0),
            new MatchPlayerSeed(32, 1, 0)
        });
        MatchEconomyRuntime economy = new(roster);

        if (!economy.TrySpend(1, 300)
            || !economy.TryGetBalance(1, out long balance)
            || balance != 500
            || economy.TrySpend(1, 501)
            || economy.TrySpend(1, 0)
            || economy.TrySpend(1, -1)
            || !economy.TryGetBalance(1, out balance)
            || balance != 500)
        {
            throw new InvalidOperationException("Wallet spending did not enforce positive, affordable, all-or-nothing debits.");
        }

        if (!roster.TryMarkForfeited(1)
            || economy.TrySpend(1, 100)
            || !economy.TryGetBalance(1, out balance)
            || balance != 500)
        {
            throw new InvalidOperationException("A forfeited MatchPlayer was able to spend or had its balance changed.");
        }
    }

    private static void AssertRewardTable()
    {
        (string ItemId, long Reward)[] expected =
        {
            ("pistol", 300),
            ("dagger", 600),
            ("light_rifle", 300),
            ("heavy_rifle", 300),
            ("sniper", 100)
        };

        foreach ((string itemId, long reward) in expected)
        {
            if (!MatchEconomyRules.TryGetKillReward(itemId, out long actual) || actual != reward)
            {
                throw new InvalidOperationException($"Kill reward for '{itemId}' expected ${reward}, got ${actual}.");
            }
        }

        if (MatchEconomyRules.TryGetKillReward("unknown", out _))
        {
            throw new InvalidOperationException("An unknown WeaponDefinition item ID produced a kill reward.");
        }

        DamageInfo damageInfo = new(
            20,
            null,
            Godot.Vector2.Zero,
            Godot.Vector2.Zero,
            sourceMatchPlayerId: 7,
            sourceItemId: "light_rifle");
        if (damageInfo.SourceMatchPlayerId != 7 || damageInfo.SourceItemId != "light_rifle")
        {
            throw new InvalidOperationException("Authoritative DamageInfo did not preserve MatchPlayer and weapon identity.");
        }
    }

    private static void AssertSettlementReport(MatchEconomySettlement settlement)
    {
        if (settlement.RoundIndex != 1
            || settlement.WinningTeamId != 0
            || settlement.TeamALossStreakBefore != 0
            || settlement.TeamALossStreakAfter != 0
            || settlement.TeamBLossStreakBefore != 0
            || settlement.TeamBLossStreakAfter != 1
            || settlement.Players.Count != 4)
        {
            throw new InvalidOperationException("Settlement report omitted the Round result or Team loss-streak transition.");
        }

        AssertPlayerSettlement(settlement, 1, 0, 800, 3000, 600, 4400);
        AssertPlayerSettlement(settlement, 2, 0, 800, 3000, 300, 4100);
        AssertPlayerSettlement(settlement, 3, 1, 800, 1900, 300, 3000);
        AssertPlayerSettlement(settlement, 4, 1, 800, 1900, 0, 2700);
    }

    private static void AssertPlayerSettlement(
        MatchEconomySettlement settlement,
        int matchPlayerId,
        int teamId,
        long balanceBefore,
        long teamPayout,
        long personalReward,
        long balanceAfter)
    {
        foreach (MatchEconomyPlayerSettlement player in settlement.Players)
        {
            if (player.MatchPlayerId != matchPlayerId)
            {
                continue;
            }

            if (player.TeamId == teamId
                && player.BalanceBefore == balanceBefore
                && player.TeamPayout == teamPayout
                && player.PersonalReward == personalReward
                && player.BalanceAfter == balanceAfter)
            {
                return;
            }

            throw new InvalidOperationException(
                $"Incorrect settlement breakdown for MatchPlayerId {matchPlayerId}.");
        }

        throw new InvalidOperationException(
            $"Settlement report omitted MatchPlayerId {matchPlayerId}.");
    }

    private static void AssertBombActionAttribution()
    {
        BombObjectiveRuntime objective = new(new BombObjectiveRules(1.0, 1.0, 20.0));
        List<(BombObjectiveEvent Action, int ActorId)> actions = new();
        objective.SuccessfulActionCompleted += (action, actorId) => actions.Add((action, actorId));

        BombActorSnapshot attacker = CreateActor(1, CombatRole.Attacker);
        BombActorSnapshot defender = CreateActor(3, CombatRole.Defender);
        if (!objective.SpawnAt(System.Numerics.Vector2.Zero)
            || !objective.TryPickup(attacker)
            || objective.Tick(attacker, 1.1) != BombObjectiveEvent.BombPlanted
            || objective.State.CarrierMatchPlayerId is not null
            || objective.Tick(defender, 1.1) != BombObjectiveEvent.BombDefused
            || objective.State.ActiveInteractorMatchPlayerId is not null
            || actions.Count != 2
            || actions[0] != (BombObjectiveEvent.BombPlanted, 1)
            || actions[1] != (BombObjectiveEvent.BombDefused, 3))
        {
            throw new InvalidOperationException(
                "BombObjectiveRuntime did not preserve the successful Plant/Defuse actor after clearing transient objective identity.");
        }

        objective.Tick(defender, 1.1);
        if (actions.Count != 2)
        {
            throw new InvalidOperationException("A completed Bomb action emitted a duplicate reward attribution.");
        }

        objective.ResetForRound();
        if (objective.Tick(defender, 1.1) != BombObjectiveEvent.None || actions.Count != 2)
        {
            throw new InvalidOperationException("A previous Round's Bomb actor leaked into the next Round.");
        }
    }

    private static BombActorSnapshot CreateActor(int matchPlayerId, CombatRole role)
    {
        return new BombActorSnapshot(
            matchPlayerId,
            role,
            isAlive: true,
            isConnected: true,
            position: System.Numerics.Vector2.Zero,
            isStationary: true,
            isInsideBombSite: true,
            isNearBomb: true,
            isHoldingInteract: true);
    }

    private static void AssertBalance(MatchEconomyRuntime economy, int matchPlayerId, long expected)
    {
        if (!economy.TryGetBalance(matchPlayerId, out long actual) || actual != expected)
        {
            throw new InvalidOperationException(
                $"MatchPlayerId {matchPlayerId} wallet expected ${expected}, got ${actual}.");
        }
    }

    private static void AssertStreaks(MatchEconomyRuntime economy, int teamA, int teamB)
    {
        if (economy.GetTeamLossStreak(0) != teamA || economy.GetTeamLossStreak(1) != teamB)
        {
            throw new InvalidOperationException(
                $"Unexpected loss streaks: Team A {economy.GetTeamLossStreak(0)}, Team B {economy.GetTeamLossStreak(1)}.");
        }
    }
}
