/// <summary>
/// Defines a node that can receive damage with its source and hit context.
/// </summary>
public interface IDamageable
{
    void TakeDamage(DamageInfo damageInfo);
}
