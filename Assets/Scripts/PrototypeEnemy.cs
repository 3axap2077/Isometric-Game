using System.Collections;
using UnityEngine;

public enum EnemyArchetype
{
    MeleeChaser,
    RangedShooter
}

public class PrototypeEnemy : MonoBehaviour, IDamageable
{
    [SerializeField] private EnemyArchetype archetype = EnemyArchetype.MeleeChaser;
    [SerializeField] private float maxHealth = 80f;
    [SerializeField] private float moveSpeed = 3.8f;
    [SerializeField] private float attackRange = 2.1f;
    [SerializeField] private float preferredRangedDistance = 9f;
    [SerializeField] private float attackCooldown = 1.6f;
    [SerializeField] private float attackDamage = 18f;
    [SerializeField] private float projectileSpeed = 13f;
    [SerializeField] private float respawnDelay = 4f;

    public bool IsAlive { get; private set; } = true;
    public bool CanBeExecuted => IsAlive && currentHealth <= maxHealth * 0.25f;

    private float currentHealth;
    private float stunRemaining;
    private float nextAttackTime;
    private Vector3 spawnPos;
    private Player_Script player;
    private Renderer cachedRenderer;
    private Collider cachedCollider;
    private Color baseColor;

    public void Configure(EnemyArchetype type)
    {
        archetype = type;
        if (type == EnemyArchetype.RangedShooter)
        {
            maxHealth = 60f;
            moveSpeed = 3.0f;
            attackRange = 13f;
            attackCooldown = 2.0f;
            attackDamage = 15f;
        }
        else
        {
            maxHealth = 80f;
            moveSpeed = 4.0f;
            attackRange = 2.1f;
            attackCooldown = 1.4f;
            attackDamage = 20f;
        }
    }

    private void Awake()
    {
        spawnPos = transform.position;
        currentHealth = maxHealth;
        cachedRenderer = GetComponentInChildren<Renderer>();
        cachedCollider = GetComponent<Collider>();
        baseColor = archetype == EnemyArchetype.RangedShooter
            ? new Color(0.75f, 0.25f, 0.75f)
            : new Color(0.8f, 0.22f, 0.22f);
        ApplyColor(baseColor);
    }

    private void Start()
    {
        player = FindAnyObjectByType<Player_Script>();
    }

    private void Update()
    {
        if (!IsAlive || player == null) return;

        if (stunRemaining > 0f)
        {
            stunRemaining -= Time.deltaTime;
            ApplyColor(Color.yellow);
            if (stunRemaining <= 0f) ApplyColor(CanBeExecuted ? new Color(1f, 0.45f, 0f) : baseColor);
            return;
        }

        Vector3 toPlayer = player.transform.position - transform.position;
        toPlayer.y = 0f;
        float dist = toPlayer.magnitude;
        Vector3 dir = dist > 0.01f ? toPlayer / dist : transform.forward;

        transform.rotation = Quaternion.Slerp(transform.rotation, Quaternion.LookRotation(dir), 10f * Time.deltaTime);

        if (archetype == EnemyArchetype.MeleeChaser)
        {
            if (dist > attackRange * 0.85f)
            {
                transform.position += dir * (moveSpeed * Time.deltaTime);
            }
            else if (Time.time >= nextAttackTime)
            {
                nextAttackTime = Time.time + attackCooldown;
                if (!player.TryParryMelee(this, transform.position))
                {
                    player.TakePlayerDamage(attackDamage);
                }
            }
        }
        else
        {
            if (dist > preferredRangedDistance + 1.5f)
            {
                transform.position += dir * (moveSpeed * Time.deltaTime);
            }
            else if (dist < preferredRangedDistance - 2.5f)
            {
                transform.position -= dir * (moveSpeed * 0.7f * Time.deltaTime);
            }

            if (dist <= attackRange && Time.time >= nextAttackTime && ProjectilePool.Instance != null)
            {
                nextAttackTime = Time.time + attackCooldown;
                Vector3 muzzle = transform.position + Vector3.up * 1.1f + dir * 0.8f;
                ProjectilePool.Instance.Spawn(muzzle, dir, projectileSpeed, attackDamage, 3.5f, false, DamageSourceType.Ranged);
            }
        }
    }

    public void TakeDamage(float amount, DamageSourceType source, Vector3 hitPoint, Vector3 hitDirection)
    {
        if (!IsAlive) return;
        currentHealth -= amount;
        StartCoroutine(HitFlash());

        if (currentHealth <= 0f)
        {
            Die();
        }
    }

    public void Execute()
    {
        if (!IsAlive) return;
        currentHealth = 0f;
        Die();
    }

    public void Stun(float duration)
    {
        if (!IsAlive) return;
        stunRemaining = Mathf.Max(stunRemaining, duration);
        ApplyColor(Color.yellow);
    }

    private void Die()
    {
        IsAlive = false;
        if (cachedRenderer != null) cachedRenderer.enabled = false;
        if (cachedCollider != null) cachedCollider.enabled = false;
        StartCoroutine(RespawnRoutine());
    }

    private IEnumerator RespawnRoutine()
    {
        yield return new WaitForSeconds(respawnDelay);
        transform.position = spawnPos;
        currentHealth = maxHealth;
        stunRemaining = 0f;
        IsAlive = true;
        if (cachedRenderer != null) cachedRenderer.enabled = true;
        if (cachedCollider != null) cachedCollider.enabled = true;
        ApplyColor(baseColor);
    }

    private IEnumerator HitFlash()
    {
        ApplyColor(Color.white);
        yield return new WaitForSeconds(0.08f);
        if (IsAlive && stunRemaining <= 0f)
        {
            ApplyColor(CanBeExecuted ? new Color(1f, 0.45f, 0f) : baseColor);
        }
    }

    private void ApplyColor(Color c)
    {
        if (cachedRenderer != null)
        {
            cachedRenderer.material.color = c;
        }
    }
}
