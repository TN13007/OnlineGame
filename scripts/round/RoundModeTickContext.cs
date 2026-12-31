/// <summary>
/// Shared per-step facts. A Mode may use team continuation for its own rules or ignore it
/// when its objectives are independent of player elimination.
/// </summary>
public readonly record struct RoundModeTickContext(
    double DeltaSeconds,
    bool TeamACanContinue,
    bool TeamBCanContinue);
