using System;
using UnityEngine;

public class Projectile : MonoBehaviour
{
    public bool IsPlayerOwned { get; private set; }
    public DamageSourceType SourceType { get; private set; }
    public float Damage { get; private set; }

    private Vector3 direction;
    private float speed;
    private float lifeRemaining;
    private Action<Projectile> returnToPool;
    private Renderer cachedRenderer;

    private static readonly Color PlayerColor = new Color(0.25f, 0.85f, 1f);
    private static readonly Color SpellColor = new Color(0.85f, 0.35f, 1f);
    private static readonly Color EnemyColor = new Color(1f, 0.3f, 0.2f);
    private static readonly Color ReflectedColor = new Color(1f, 0.9f, 0.2f);

    private void Awake()
    {
        cachedRenderer = GetComponentInChildren<Renderer>();
    }

    public void Launch(Vector3 position, Vector3 dir, float moveSpeed, float damage, float lifetime,
        bool playerOwned, DamageSourceType sourceType, Action<Projectile> onRelease)
    {
        transform.position = position;
        direction = new Vector3(dir.x, 0f, dir.z).normalized;
        if (direction.sqrMagnitude < 0.001f) direction = Vector3.forward;
        transform.rotation = Quaternion.LookRotation(direction);

        speed = moveSpeed;
        Damage = damage;
        lifeRemaining = lifetime;
        IsPlayerOwned = playerOwned;
        SourceType = sourceType;
        returnToPool = onRelease;

        ApplyVisualColor(playerOwned
            ? (sourceType == DamageSourceType.Spell ? SpellColor : PlayerColor)
            : EnemyColor);
    }

    public void Reflect(Vector3 newDirection, float speedMultiplier = 1.6f, float damageMultiplier = 2f)
    {
        IsPlayerOwned = true;
        SourceType = DamageSourceType.ParryReflect;
        direction = new Vector3(newDirection.x, 0f, newDirection.z).normalized;
        if (direction.sqrMagnitude < 0.001f) direction = -direction;
        transform.rotation = Quaternion.LookRotation(direction);
        speed *= speedMultiplier;
        Damage *= damageMultiplier;
        lifeRemaining = 2.5f;
        ApplyVisualColor(ReflectedColor);
    }

    private void Update()
    {
        float step = speed * Time.deltaTime;
        Vector3 prevPos = transform.position;
        Vector3 nextPos = prevPos + direction * step;

        if (Physics.SphereCast(prevPos, 0.22f, direction, out RaycastHit hit, step, ~0, QueryTriggerInteraction.Collide))
        {
            if (HandleHit(hit.collider, hit.point))
            {
                Release();
                return;
            }
        }

        transform.position = nextPos;
        lifeRemaining -= Time.deltaTime;
        if (lifeRemaining <= 0f)
        {
            Release();
        }
    }

    private bool HandleHit(Collider col, Vector3 hitPoint)
    {
        if (IsPlayerOwned)
        {
            var enemy = col.GetComponentInParent<IDamageable>();
            if (enemy != null && enemy.IsAlive && col.GetComponentInParent<Player_Script>() == null)
            {
                enemy.TakeDamage(Damage, SourceType, hitPoint, direction);
                var player = FindAnyObjectByType<Player_Script>();
                player?.NotifyHitDealt(SourceType, false);
                return true;
            }
        }
        else
        {
            var player = col.GetComponentInParent<Player_Script>();
            if (player != null)
            {
                if (player.TryParryProjectile(this))
                {
                    return false; // Reflected, stays alive
                }
                player.TakePlayerDamage(Damage);
                return true;
            }
        }

        // Ignore floor/player/enemy triggers that didn't match; stop on solid walls
        if (!col.isTrigger && col.GetComponentInParent<Player_Script>() == null && col.GetComponentInParent<IDamageable>() == null)
        {
            return true;
        }
        return false;
    }

    private void ApplyVisualColor(Color c)
    {
        if (cachedRenderer != null)
        {
            cachedRenderer.material.color = c;
        }
    }

    private void Release()
    {
        if (returnToPool != null)
        {
            var cb = returnToPool;
            returnToPool = null;
            cb(this);
        }
        else
        {
            gameObject.SetActive(false);
        }
    }
}
