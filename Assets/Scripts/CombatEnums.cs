using UnityEngine;

public enum DamageSourceType
{
    Melee,
    Ranged,
    Spell,
    ParryReflect
}

public enum StyleRank
{
    D = 0,
    C = 1,
    B = 2,
    A = 3,
    S = 4,
    P = 5
}

public interface IDamageable
{
    bool IsAlive { get; }
    bool CanBeExecuted { get; }
    void TakeDamage(float amount, DamageSourceType source, Vector3 hitPoint, Vector3 hitDirection);
    void Execute();
    void Stun(float duration);
}
