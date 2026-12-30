using Godot;

/// <summary>
/// Optional initialization capability for a runtime attached to a Player.
/// </summary>
public interface ICharacterOwnedItemRuntime
{
    void Initialize(CharacterBody2D owner);
}
