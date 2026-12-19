using Godot;

/// <summary>
/// Applies the round-scoped reset to one existing Player character.
/// </summary>
public sealed class RoundReset
{
    public void ResetPlayer(
        PlayerController player,
        int teamId,
        Vector2 spawnPosition,
        bool controllable)
    {
        player.ResetForRound(teamId, spawnPosition, controllable);
    }
}
