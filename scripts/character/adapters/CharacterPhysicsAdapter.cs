using Godot;

/// <summary>
/// Applies the Character Domain life state to Godot collision configuration.
/// The gameplay rule is not owned by the physics adapter.
/// </summary>
public partial class CharacterPhysicsAdapter : Node
{
    private CollisionShape2D? _collisionShape;

    public override void _Ready()
    {
        _collisionShape = GetParent().GetNode<CollisionShape2D>("CollisionShape2D");
    }

    public void SetAlive(bool alive)
    {
        _collisionShape?.SetDeferred(CollisionShape2D.PropertyName.Disabled, !alive);
    }
}
