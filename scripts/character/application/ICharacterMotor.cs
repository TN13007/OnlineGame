public interface ICharacterMotor
{
    float CurrentRotation { get; }
    void Move(float directionX, float directionY, float targetRotation, float moveSpeed);
    void Stop();
}
