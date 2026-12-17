using Godot;

/// <summary>
/// Minimal contract for an item that can be used from an aim origin.
/// </summary>
public interface IUsableItem
{
    void Initialize(CharacterBody2D owner);

    void Use(Vector2 origin, Vector2 direction);
}
