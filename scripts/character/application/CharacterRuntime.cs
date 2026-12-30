using System;

public sealed class CharacterRuntime
{
    private const float InputTimeoutSeconds = 0.3f;

    private readonly CharacterHealthService _health;
    private readonly ICharacterMotor _motor;
    private float _directionX;
    private float _directionY;
    private float _targetRotation;
    private float _secondsSinceInput = InputTimeoutSeconds;

    public CharacterRuntime(CharacterHealthService health, ICharacterMotor motor)
    {
        _health = health ?? throw new ArgumentNullException(nameof(health));
        _motor = motor ?? throw new ArgumentNullException(nameof(motor));
        _health.HealthChanged += OnHealthChanged;
    }

    public bool ReceiveMovement(CharacterMovementCommand command)
    {
        if (!_health.IsAlive || !command.IsFinite)
        {
            return false;
        }

        float x = command.DirectionX;
        float y = command.DirectionY;
        float lengthSquared = x * x + y * y;
        if (lengthSquared > 1.0f)
        {
            float inverseLength = 1.0f / MathF.Sqrt(lengthSquared);
            x *= inverseLength;
            y *= inverseLength;
        }

        _directionX = x;
        _directionY = y;
        _targetRotation = WrapAngle(command.TargetRotation);
        _secondsSinceInput = 0.0f;
        return true;
    }

    public void ClearMovement()
    {
        _directionX = 0.0f;
        _directionY = 0.0f;
        _targetRotation = WrapAngle(_motor.CurrentRotation);
        _secondsSinceInput = InputTimeoutSeconds;
        _motor.Stop();
    }

    public void ResetMovement(float targetRotation)
    {
        _directionX = 0.0f;
        _directionY = 0.0f;
        _targetRotation = WrapAngle(targetRotation);
        _secondsSinceInput = InputTimeoutSeconds;
        _motor.Stop();
    }

    public void Tick(float deltaSeconds)
    {
        if (!_health.IsAlive
            || !float.IsFinite(deltaSeconds)
            || deltaSeconds < 0.0f)
        {
            return;
        }

        _secondsSinceInput += deltaSeconds;
        if (_secondsSinceInput > InputTimeoutSeconds)
        {
            _directionX = 0.0f;
            _directionY = 0.0f;
        }

        _motor.Move(
            _directionX,
            _directionY,
            _targetRotation,
            _health.Configuration.MoveSpeed);
    }

    private void OnHealthChanged(int currentHealth, int maximumHealth)
    {
        if (!_health.IsAlive)
        {
            ClearMovement();
        }
    }

    private static float WrapAngle(float angle)
    {
        float twoPi = MathF.PI * 2.0f;
        float wrapped = (angle + MathF.PI) % twoPi;
        if (wrapped < 0.0f)
        {
            wrapped += twoPi;
        }

        return wrapped - MathF.PI;
    }
}
