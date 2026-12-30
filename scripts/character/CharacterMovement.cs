using Godot;

/// <summary>
/// Applies movement to the Character body. Gameplay speed is supplied by CharacterRuntime.
/// </summary>
public partial class CharacterMovement : Node, ICharacterMotor
{
    private CharacterBody2D? _body;

    public float CurrentRotation => _body?.Rotation ?? 0.0f;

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

    public void Move(float directionX, float directionY, float targetRotation, float moveSpeed)
    {
        if (_body is null)
        {
            return;
        }

        _body.Rotation = targetRotation;
        Vector2 localDirection = new(directionX, directionY);
        Vector2 worldDirection = localDirection.Rotated(targetRotation);
        _body.Velocity = worldDirection * moveSpeed;
        _body.MoveAndSlide();
    }
}
