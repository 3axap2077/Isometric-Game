using UnityEngine;
using UnityEngine.Pool;

public class ProjectilePool : MonoBehaviour
{
    public static ProjectilePool Instance { get; private set; }

    [SerializeField] private int defaultCapacity = 32;
    [SerializeField] private int maxSize = 128;

    private ObjectPool<Projectile> pool;

    private void Awake()
    {
        if (Instance != null && Instance != this)
        {
            Destroy(gameObject);
            return;
        }
        Instance = this;

        pool = new ObjectPool<Projectile>(
            createFunc: CreateProjectile,
            actionOnGet: p => p.gameObject.SetActive(true),
            actionOnRelease: p => p.gameObject.SetActive(false),
            actionOnDestroy: p => { if (p != null) Destroy(p.gameObject); },
            collectionCheck: false,
            defaultCapacity: defaultCapacity,
            maxSize: maxSize
        );
    }

    public Projectile Spawn(Vector3 position, Vector3 direction, float speed, float damage, float lifetime,
        bool playerOwned, DamageSourceType sourceType)
    {
        var proj = pool.Get();
        proj.Launch(position, direction, speed, damage, lifetime, playerOwned, sourceType, Release);
        return proj;
    }

    private void Release(Projectile proj)
    {
        pool.Release(proj);
    }

    private Projectile CreateProjectile()
    {
        var go = GameObject.CreatePrimitive(PrimitiveType.Sphere);
        go.name = "PooledProjectile";
        go.transform.localScale = Vector3.one * 0.3f;
        go.transform.SetParent(transform);

        // Disable collider so projectile uses SphereCast cleanly without pushing CharacterController
        var col = go.GetComponent<Collider>();
        if (col != null) col.enabled = false;

        return go.AddComponent<Projectile>();
    }
}
