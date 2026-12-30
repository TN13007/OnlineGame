/// <summary>
/// Defines an actor that can receive damage and synchronously report whether state changed.
/// </summary>
public interface IDamageable
{
    DamageApplicationResult TakeDamage(DamageInfo damageInfo);
}
