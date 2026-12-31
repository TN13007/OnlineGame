/// <summary>
/// Defines a subsystem that releases its session-scoped state in its own domain.
/// The session lifecycle coordinator controls ordering and failure isolation.
/// </summary>
public interface ISessionResettable
{
    void ResetSession();
}

/// <summary>
/// A session reset that can preserve a validated resume token across connection loss.
/// This option is intentionally limited to the Room owner.
/// </summary>
public interface IResumeTokenPreservingSessionResettable : ISessionResettable
{
    void ResetSession(bool preserveResumeToken);
}
