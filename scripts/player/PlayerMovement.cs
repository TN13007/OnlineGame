using Godot;

/// <summary>
/// Applies movement to the player body supplied by its composition root.
/// </summary>
public partial class PlayerMovement : Node, IPlayerMotor
{
    [Export(PropertyHint.Range, "40, 600, 10")]
    public float MoveSpeed { get; set; } = 240.0f;

    private CharacterBody2D? _body;

    public void Initialize(CharacterBody2D body)
    {
        _body = body;
    }

    public void Stop()
    {
        if (_body is not null)
        {
            _body.Velocity = Vector2.Zero;
        }
    }

    public void Move(float directionX, float directionY, float targetRotation)
    {
        if (_body is null)
        {
            return;
        }

        _body.Rotation = targetRotation;
        Vector2 localDirection = new(directionX, directionY);
        Vector2 worldDirection = localDirection.Rotated(targetRotation);
        _body.Velocity = worldDirection * MoveSpeed;
        _body.MoveAndSlide();
    }

    public void Move(Vector2 localDirection, float cameraRotation)
    {
        if (_body is null)
        {
            return;
        }

        Vector2 worldDirection = localDirection.Rotated(cameraRotation);
        _body.Velocity = worldDirection * MoveSpeed;
        _body.MoveAndSlide();
    }
}
