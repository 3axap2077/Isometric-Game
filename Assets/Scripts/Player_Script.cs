using System.Collections;
using UnityEngine;
using UnityEngine.InputSystem;
using UnityEngine.Rendering;
using UnityEngine.Rendering.Universal;

[RequireComponent(typeof(CharacterController))]
public class Player_Script : MonoBehaviour
{
    [Header("Movement Settings")]
    [SerializeField] private float moveSpeed = 7f;
    [SerializeField] private float rotationSpeed = 18f;
    [SerializeField] private float gravity = -20f;

    [Header("Dash Settings (FP-06)")]
    [SerializeField] private float dashSpeed = 20f;
    [SerializeField] private float dashDuration = 0.2f;
    [SerializeField] private float dashCooldown = 1f;

    [Header("Parry Settings (FP-06)")]
    [SerializeField] private float parryDuration = 0.5f;
    [SerializeField] private float parryCooldown = 1.2f;
    [SerializeField] private float parryMoveSlowMultiplier = 0.5f;
    [SerializeField] private float parryStunDuration = 1.8f;

    [Header("Melee Slot - LMB (FP-03)")]
    [SerializeField] private float meleeDamage = 25f;
    [SerializeField] private float meleeRange = 2.6f;
    [SerializeField] private float meleeArcDegrees = 130f;
    [SerializeField] private float meleeCooldown = 0.35f;

    [Header("Ranged Slot - RMB (FP-04)")]
    [SerializeField] private float rangedDamage = 15f;
    [SerializeField] private float rangedFireRate = 0.2f;
    [SerializeField] private float rangedProjectileSpeed = 24f;
    [SerializeField] private int magazineSize = 12;
    [SerializeField] private float reloadDuration = 1.2f;
    [SerializeField] private float reloadMoveSlowMultiplier = 0.8f;

    [Header("Spell Slot - Q/E (FP-05)")]
    [SerializeField] private float spellDamage = 22f;
    [SerializeField] private float spellBaseCooldown = 3.5f;
    [SerializeField] private float spellProjectileSpeed = 18f;

    [Header("Health & Vignette (FP-08)")]
    [SerializeField] private float maxHealth = 100f;
    [SerializeField] private float regenPerSecond = 3f;
    [SerializeField] private float regenDelay = 4f;

    [Header("References")]
    [SerializeField] private Animator animator;
    [SerializeField] private StyleRankManager styleRank;

    // Public read-only state for minimal UI
    public float CurrentHealth { get; private set; }
    public float MaxHealth => maxHealth;
    public int CurrentAmmo { get; private set; }
    public int MagazineSize => magazineSize;
    public bool IsReloading { get; private set; }
    public bool IsDashing => isDashing;
    public bool IsParrying => isParrying;
    public bool IsInvulnerable => isDashing;
    public float DashCooldownRemaining => Mathf.Max(0f, nextDashTime - Time.time);
    public float ParryCooldownRemaining => Mathf.Max(0f, nextParryTime - Time.time);
    public float SpellCooldownRemaining => Mathf.Max(0f, nextSpellTime - Time.time);
    public StyleRankManager StyleRank => styleRank;

    private CharacterController controller;
    private Camera mainCam;
    private Vignette bloodVignette;

    private Vector3 moveDirection;
    private Vector3 aimDirection = Vector3.forward;
    private float verticalVelocity;

    private bool isDashing;
    private bool isParrying;
    private float nextDashTime;
    private float nextParryTime;
    private float nextMeleeTime;
    private float nextRangedTime;
    private float nextSpellTime;
    private float lastDamagedTime;
    private Vector3 spawnPosition;

    private readonly Collider[] hitBuffer = new Collider[32];

    private void Awake()
    {
        controller = GetComponent<CharacterController>();
        if (animator == null) animator = GetComponentInChildren<Animator>();
        if (styleRank == null) styleRank = GetComponent<StyleRankManager>();
        if (styleRank == null) styleRank = gameObject.AddComponent<StyleRankManager>();

        CurrentHealth = maxHealth;
        CurrentAmmo = magazineSize;
        spawnPosition = transform.position;
    }

    private void Start()
    {
        mainCam = Camera.main;
        TryBindBloodVignette();
    }

    private void Update()
    {
        HandleHealthRegenAndVignette();
        UpdateAimDirection();

        if (isDashing)
        {
            UpdateAnimator(1f);
            return;
        }

        HandleMovementInput();
        HandleRotation();
        HandleDashInput();
        HandleParryInput();
        HandleCombatInput();
        UpdateAnimator(moveDirection.magnitude);
    }

    private void HandleMovementInput()
    {
        Vector2 input = Vector2.zero;
        if (Keyboard.current != null)
        {
            if (Keyboard.current.wKey.isPressed || Keyboard.current.upArrowKey.isPressed) input.y += 1f;
            if (Keyboard.current.sKey.isPressed || Keyboard.current.downArrowKey.isPressed) input.y -= 1f;
            if (Keyboard.current.aKey.isPressed || Keyboard.current.leftArrowKey.isPressed) input.x -= 1f;
            if (Keyboard.current.dKey.isPressed || Keyboard.current.rightArrowKey.isPressed) input.x += 1f;
        }

        moveDirection = new Vector3(input.x, 0f, input.y).normalized;

        float speedMult = styleRank != null ? styleRank.MoveSpeedMultiplier : 1f;
        if (isParrying) speedMult *= parryMoveSlowMultiplier;
        if (IsReloading) speedMult *= reloadMoveSlowMultiplier;

        if (controller.isGrounded && verticalVelocity < 0f)
            verticalVelocity = -2f;
        verticalVelocity += gravity * Time.deltaTime;

        Vector3 velocity = moveDirection * (moveSpeed * speedMult);
        velocity.y = verticalVelocity;
        controller.Move(velocity * Time.deltaTime);
    }

    private void UpdateAimDirection()
    {
        if (mainCam == null) mainCam = Camera.main;
        if (mainCam == null || Mouse.current == null) return;

        Ray ray = mainCam.ScreenPointToRay(Mouse.current.position.ReadValue());
        Plane groundPlane = new Plane(Vector3.up, new Vector3(0f, transform.position.y, 0f));
        if (groundPlane.Raycast(ray, out float enter))
        {
            Vector3 target = ray.GetPoint(enter);
            Vector3 dir = target - transform.position;
            dir.y = 0f;
            if (dir.sqrMagnitude > 0.01f)
            {
                aimDirection = dir.normalized;
            }
        }
    }

    private void HandleRotation()
    {
        Vector3 lookDir = aimDirection.sqrMagnitude > 0.01f ? aimDirection : moveDirection;
        if (lookDir.sqrMagnitude > 0.01f)
        {
            Quaternion targetRot = Quaternion.LookRotation(lookDir);
            transform.rotation = Quaternion.Slerp(transform.rotation, targetRot, rotationSpeed * Time.deltaTime);
        }
    }

    private void HandleDashInput()
    {
        if (Keyboard.current == null) return;
        bool dashPressed = Keyboard.current.spaceKey.wasPressedThisFrame || Keyboard.current.leftShiftKey.wasPressedThisFrame;
        if (dashPressed && Time.time >= nextDashTime)
        {
            Vector3 dir = moveDirection.sqrMagnitude > 0.01f ? moveDirection : transform.forward;
            StartCoroutine(PerformDash(dir));
        }
    }

    private IEnumerator PerformDash(Vector3 dashDir)
    {
        isDashing = true;
        isParrying = false;
        nextDashTime = Time.time + dashDuration + dashCooldown;
        TriggerAnim("Dash");

        float endTime = Time.time + dashDuration;
        while (Time.time < endTime)
        {
            controller.Move(dashDir * (dashSpeed * Time.deltaTime));
            yield return null;
        }

        isDashing = false;
    }

    private void HandleParryInput()
    {
        bool parryPressed = (Keyboard.current != null && Keyboard.current.fKey.wasPressedThisFrame)
                         || (Mouse.current != null && Mouse.current.middleButton.wasPressedThisFrame);

        if (parryPressed && !isParrying && Time.time >= nextParryTime)
        {
            StartCoroutine(PerformParry());
        }
    }

    private IEnumerator PerformParry()
    {
        isParrying = true;
        nextParryTime = Time.time + parryDuration + parryCooldown;
        yield return new WaitForSeconds(parryDuration);
        isParrying = false;
    }

    private void HandleCombatInput()
    {
        if (isParrying) return;

        // LMB: Melee (always allowed, even while reloading — thesis FP-04)
        if (Mouse.current != null && Mouse.current.leftButton.wasPressedThisFrame && Time.time >= nextMeleeTime)
        {
            PerformMelee();
        }

        // RMB: Ranged
        if (Mouse.current != null && Mouse.current.rightButton.isPressed && !IsReloading && Time.time >= nextRangedTime)
        {
            PerformRanged();
        }

        // R: Manual reload
        if (Keyboard.current != null && Keyboard.current.rKey.wasPressedThisFrame && !IsReloading && CurrentAmmo < magazineSize)
        {
            StartCoroutine(PerformReload());
        }

        // Q or E: Third-hand spell (blocked while reloading — thesis FP-04)
        bool spellPressed = Keyboard.current != null && (Keyboard.current.qKey.wasPressedThisFrame || Keyboard.current.eKey.wasPressedThisFrame);
        if (spellPressed && !IsReloading && Time.time >= nextSpellTime)
        {
            PerformSpell();
        }
    }

    private void PerformMelee()
    {
        nextMeleeTime = Time.time + meleeCooldown;
        TriggerAnim("AttackMelee");

        Vector3 origin = transform.position + Vector3.up * 1f;
        int count = Physics.OverlapSphereNonAlloc(origin, meleeRange, hitBuffer);
        float halfArc = meleeArcDegrees * 0.5f;

        for (int i = 0; i < count; i++)
        {
            Collider col = hitBuffer[i];
            if (col.GetComponentInParent<Player_Script>() != null) continue;

            Vector3 toTarget = col.transform.position - transform.position;
            toTarget.y = 0f;
            if (toTarget.sqrMagnitude > 0.001f && Vector3.Angle(transform.forward, toTarget) > halfArc)
                continue;

            var damageable = col.GetComponentInParent<IDamageable>();
            if (damageable != null && damageable.IsAlive)
            {
                if (damageable.CanBeExecuted)
                {
                    damageable.Execute();
                    NotifyHitDealt(DamageSourceType.Melee, true);
                }
                else
                {
                    damageable.TakeDamage(meleeDamage, DamageSourceType.Melee, col.transform.position, transform.forward);
                    NotifyHitDealt(DamageSourceType.Melee, false);
                }
            }
        }

        // Thesis FP-03: melee can also deflect nearby enemy projectiles in front arc
        foreach (var proj in FindObjectsByType<Projectile>())
        {
            if (proj.IsPlayerOwned) continue;
            Vector3 toProj = proj.transform.position - transform.position;
            toProj.y = 0f;
            if (toProj.magnitude <= meleeRange && Vector3.Angle(transform.forward, toProj) <= halfArc)
            {
                proj.Reflect(aimDirection, 1.4f, 1.5f);
                NotifyHitDealt(DamageSourceType.ParryReflect, false);
            }
        }
    }

    private void PerformRanged()
    {
        if (CurrentAmmo <= 0)
        {
            StartCoroutine(PerformReload());
            return;
        }

        nextRangedTime = Time.time + rangedFireRate;
        CurrentAmmo--;
        TriggerAnim("AttackRanged");

        if (ProjectilePool.Instance != null)
        {
            Vector3 muzzle = transform.position + Vector3.up * 1.15f + transform.forward * 0.8f;
            ProjectilePool.Instance.Spawn(muzzle, aimDirection, rangedProjectileSpeed, rangedDamage, 2.5f, true, DamageSourceType.Ranged);
        }

        if (CurrentAmmo <= 0)
        {
            StartCoroutine(PerformReload());
        }
    }

    private IEnumerator PerformReload()
    {
        IsReloading = true;
        yield return new WaitForSeconds(reloadDuration);
        CurrentAmmo = magazineSize;
        IsReloading = false;
    }

    private void PerformSpell()
    {
        float cdMult = styleRank != null ? styleRank.SpellCooldownMultiplier : 1f;
        nextSpellTime = Time.time + spellBaseCooldown * cdMult;
        TriggerAnim("CastSpell");

        if (ProjectilePool.Instance != null)
        {
            Vector3 origin = transform.position + Vector3.up * 1.2f + transform.forward * 0.8f;
            // 3-bolt arcane fan (third-hand spell)
            float[] angles = { -16f, 0f, 16f };
            foreach (float angle in angles)
            {
                Vector3 dir = Quaternion.Euler(0f, angle, 0f) * aimDirection;
                ProjectilePool.Instance.Spawn(origin, dir, spellProjectileSpeed, spellDamage, 2.2f, true, DamageSourceType.Spell);
            }
        }
    }

    public bool TryParryMelee(IDamageable attacker, Vector3 attackerPosition)
    {
        if (!isParrying) return false;
        Vector3 toAttacker = attackerPosition - transform.position;
        toAttacker.y = 0f;
        if (Vector3.Angle(transform.forward, toAttacker) <= 90f) // 180-degree front cone
        {
            attacker?.Stun(parryStunDuration);
            NotifyHitDealt(DamageSourceType.ParryReflect, false);
            return true;
        }
        return false;
    }

    public bool TryParryProjectile(Projectile projectile)
    {
        if (!isParrying) return false;
        Vector3 toProj = projectile.transform.position - transform.position;
        toProj.y = 0f;
        if (Vector3.Angle(transform.forward, toProj) <= 90f) // 180-degree front cone
        {
            projectile.Reflect(aimDirection, 1.8f, 2.2f);
            NotifyHitDealt(DamageSourceType.ParryReflect, false);
            return true;
        }
        return false;
    }

    public void TakePlayerDamage(float amount)
    {
        if (IsInvulnerable) return;

        CurrentHealth = Mathf.Max(0f, CurrentHealth - amount);
        lastDamagedTime = Time.time;
        styleRank?.RegisterPlayerDamaged();

        if (CurrentHealth <= 0f)
        {
            // Quick prototype respawn in arena
            controller.enabled = false;
            transform.position = spawnPosition;
            controller.enabled = true;
            CurrentHealth = maxHealth;
            CurrentAmmo = magazineSize;
            styleRank?.ResetStyle();
        }
    }

    public void NotifyHitDealt(DamageSourceType source, bool isExecution)
    {
        styleRank?.RegisterHit(source, isExecution);
    }

    private void HandleHealthRegenAndVignette()
    {
        if (CurrentHealth < maxHealth && Time.time - lastDamagedTime >= regenDelay)
        {
            CurrentHealth = Mathf.Min(maxHealth, CurrentHealth + regenPerSecond * Time.deltaTime);
        }

        if (bloodVignette != null)
        {
            float missingRatio = 1f - (CurrentHealth / maxHealth);
            bloodVignette.intensity.value = Mathf.Lerp(bloodVignette.intensity.value, missingRatio * 0.55f, Time.deltaTime * 6f);
        }
    }

    private void TryBindBloodVignette()
    {
        var volume = FindAnyObjectByType<Volume>();
        if (volume != null && volume.profile != null)
        {
            if (!volume.profile.TryGet(out bloodVignette))
            {
                bloodVignette = volume.profile.Add<Vignette>(true);
            }
            bloodVignette.color.Override(new Color(0.65f, 0.02f, 0.02f));
            bloodVignette.smoothness.Override(0.45f);
            bloodVignette.intensity.Override(0f);
        }
    }

    private void UpdateAnimator(float speed)
    {
        if (animator == null) return;
        SetAnimFloat("Speed", speed);
        SetAnimBool("IsDashing", isDashing);
        SetAnimBool("IsParrying", isParrying);
    }

    private void TriggerAnim(string paramName)
    {
        if (animator != null && HasAnimParam(paramName, AnimatorControllerParameterType.Trigger))
            animator.SetTrigger(paramName);
    }

    private void SetAnimFloat(string paramName, float value)
    {
        if (animator != null && HasAnimParam(paramName, AnimatorControllerParameterType.Float))
            animator.SetFloat(paramName, value, 0.08f, Time.deltaTime);
    }

    private void SetAnimBool(string paramName, bool value)
    {
        if (animator != null && HasAnimParam(paramName, AnimatorControllerParameterType.Bool))
            animator.SetBool(paramName, value);
    }

    private bool HasAnimParam(string name, AnimatorControllerParameterType type)
    {
        foreach (var p in animator.parameters)
        {
            if (p.name == name && p.type == type) return true;
        }
        return false;
    }
}
