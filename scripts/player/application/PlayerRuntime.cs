using System;

public sealed class PlayerRuntime
{
    private const float InputTimeoutSeconds = 0.3f;

    private readonly IPlayerMotor _motor;
    private float _directionX;
    private float _directionY;
    private float _targetRotation;
    private float _secondsSinceInput = InputTimeoutSeconds;

    public PlayerState State { get; }

    public event Action<PlayerState>? StateChanged;
    public event Action? Eliminated;

    public PlayerRuntime(PlayerState state, IPlayerMotor motor)
    {
        State = state ?? throw new ArgumentNullException(nameof(state));
        _motor = motor ?? throw new ArgumentNullException(nameof(motor));
    }

    public PlayerDamageResult ApplyDamage(int amount)
    {
        PlayerDamageResult result = State.ApplyDamage(amount);
        if (!result.Changed)
        {
            return result;
        }

        if (!State.IsAlive)
        {
            ClearMovement();
        }

        StateChanged?.Invoke(State);
        if (result.WasDepleted)
        {
            Eliminated?.Invoke();
        }

        return result;
    }

    public void Restore()
    {
        State.Restore();
        ClearMovement();
        StateChanged?.Invoke(State);
    }

    public void SetCurrentHealth(int currentHealth)
    {
        if (!State.SetCurrentHealth(currentHealth))
        {
            return;
        }

        if (!State.IsAlive)
        {
            ClearMovement();
        }

        StateChanged?.Invoke(State);
    }

    public bool ReceiveMovement(PlayerMovementCommand command)
    {
        if (!State.IsAlive || !command.IsFinite)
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
        if (!State.IsAlive)
        {
            return;
        }

        if (!float.IsFinite(deltaSeconds) || deltaSeconds < 0.0f)
        {
            return;
        }

        _secondsSinceInput += deltaSeconds;
        if (_secondsSinceInput > InputTimeoutSeconds)
        {
            _directionX = 0.0f;
            _directionY = 0.0f;
        }

        _motor.Move(_directionX, _directionY, _targetRotation, State.Configuration.MoveSpeed);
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
