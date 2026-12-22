public interface IPlayerMotor
{
    void Move(float directionX, float directionY, float targetRotation, float moveSpeed);
    void Stop();
}
