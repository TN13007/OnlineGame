using System;

public static class MatchEconomyRules
{
    public const long StartingBalance = 800;

    public const long TeamWinPayout = 3000;
    public const long FirstConsecutiveLossPayout = 1900;
    public const long SecondConsecutiveLossPayout = 2400;
    public const long ThirdOrLaterConsecutiveLossPayout = 2900;
    public const long DrawPayout = 2000;

    public const long PistolKillReward = 300;
    public const long DaggerKillReward = 600;
    public const long LightRifleKillReward = 300;
    public const long HeavyRifleKillReward = 300;
    public const long SniperKillReward = 100;
    public const long BombPlantReward = 300;
    public const long BombDefuseReward = 300;

    public static bool TryGetKillReward(string weaponItemId, out long reward)
    {
        reward = weaponItemId switch
        {
            "pistol" => PistolKillReward,
            "dagger" => DaggerKillReward,
            "light_rifle" => LightRifleKillReward,
            "heavy_rifle" => HeavyRifleKillReward,
            "sniper" => SniperKillReward,
            _ => 0
        };

        return reward > 0;
    }

    public static long GetBombActionReward(MatchEconomyAction action)
    {
        return action switch
        {
            MatchEconomyAction.BombPlant => BombPlantReward,
            MatchEconomyAction.BombDefuse => BombDefuseReward,
            _ => throw new ArgumentOutOfRangeException(nameof(action))
        };
    }

    public static long GetTeamRoundPayout(
        int teamId,
        int? winningTeamId,
        int previousConsecutiveLosses,
        out int nextConsecutiveLosses)
    {
        if (teamId is not 0 and not 1)
        {
            throw new ArgumentOutOfRangeException(nameof(teamId));
        }

        if (winningTeamId is not null && winningTeamId is not 0 and not 1)
        {
            throw new ArgumentOutOfRangeException(nameof(winningTeamId));
        }

        if (previousConsecutiveLosses < 0)
        {
            throw new ArgumentOutOfRangeException(nameof(previousConsecutiveLosses));
        }

        if (winningTeamId is null)
        {
            nextConsecutiveLosses = previousConsecutiveLosses;
            return DrawPayout;
        }

        if (winningTeamId == teamId)
        {
            nextConsecutiveLosses = 0;
            return TeamWinPayout;
        }

        nextConsecutiveLosses = previousConsecutiveLosses >= 3
            ? 3
            : previousConsecutiveLosses + 1;

        return nextConsecutiveLosses switch
        {
            1 => FirstConsecutiveLossPayout,
            2 => SecondConsecutiveLossPayout,
            _ => ThirdOrLaterConsecutiveLossPayout
        };
    }
}

public enum MatchEconomyAction
{
    BombPlant = 0,
    BombDefuse = 1
}
