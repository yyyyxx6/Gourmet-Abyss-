using System.Collections.Generic;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>A piercing ground-plane blade with a swept volume for same-floor targets.</summary>
[DisallowMultipleComponent]
public sealed class MeleeBladeWave : MonoBehaviour
{
    private Transform owner;
    private TopDownController ownerController;
    private Vector3 direction;
    private float speed, remainingRange, radius, damage, criticalChance, criticalMultiplier;
    private MeleeHitQuery hitQuery;
    private bool initialized;
    private Material visualMaterial;
    private readonly HashSet<EnemyHealth> hitTargets = new HashSet<EnemyHealth>();

    public bool IsFinished { get; private set; }
    public float RemainingRange => remainingRange;

    internal static void Emit(PlayerMeleeCombat combat, WeaponStatsManager stats)
    {
        if (stats == null || combat.ComboStep >= 2) return;
        int count = stats.EffectiveMeleeBladeCount;
        float range = stats.EffectiveMeleeBladeRange;
        float size = stats.EffectiveMeleeBladeSize;
        if (count <= 0 || range <= 0f || size <= 0f) return;

        float spread = Mathf.Clamp(stats.meleeBladeSpreadAngle, 0f, 180f);
        float damage = stats.EffectiveMeleeBladeDamage;
        float chance = stats.EffectiveMeleeCriticalChance;
        float multiplier = stats.EffectiveMeleeCriticalMultiplier;
        Scene scene = combat.gameObject.scene;
        for (int index = 0; index < count; index++)
        {
            float angle = count == 1 ? 0f : spread * (index / (float)(count - 1) - 0.5f);
            Vector3 aim = Quaternion.AngleAxis(angle, Vector3.up) * combat.AttackDirection;
            var root = new GameObject("Melee Blade Wave");
            if (scene != root.scene && scene.IsValid() && scene.isLoaded && scene.name != "DontDestroyOnLoad")
                SceneManager.MoveGameObjectToScene(root, scene);
            root.transform.position = combat.transform.position + Vector3.up * combat.hitHeight;
            root.AddComponent<MeleeBladeWave>().Initialize(combat, aim, stats.meleeBladeSpeed,
                range, size, damage, chance, multiplier);
        }
    }

    private void Initialize(PlayerMeleeCombat combat, Vector3 aim, float flightSpeed, float range, float size,
        float baseDamage, float critChance, float critMultiplier)
    {
        owner = combat.transform;
        ownerController = combat.GetComponent<TopDownController>();
        direction = aim.normalized;
        speed = Mathf.Max(0.1f, flightSpeed);
        remainingRange = range;
        radius = size * 0.35f;
        damage = baseDamage;
        criticalChance = critChance;
        criticalMultiplier = critMultiplier;
        hitQuery = combat.GetHitQuery(owner.position.y);
        initialized = true;
        transform.rotation = Quaternion.LookRotation(direction);
        CreatePlaceholderVisual(combat.effectMaterial);
    }

    private void CreatePlaceholderVisual(Material material)
    {
        if (material == null)
        {
            Shader shader = Shader.Find("Sprites/Default");
            if (shader == null) return;
            material = visualMaterial = new Material(shader);
        }

        var line = gameObject.AddComponent<LineRenderer>();
        line.sharedMaterial = material;
        line.useWorldSpace = false;
        line.positionCount = 5;
        line.startWidth = line.endWidth = Mathf.Max(0.02f, radius * 0.3f);
        line.shadowCastingMode = UnityEngine.Rendering.ShadowCastingMode.Off;
        line.receiveShadows = false;
        Color color = new Color(1f, 0.85f, 0.35f, 0.9f);
        line.startColor = line.endColor = color;
        var properties = new MaterialPropertyBlock();
        properties.SetColor("_BaseColor", color);
        line.SetPropertyBlock(properties);
        for (int index = 0; index < 5; index++)
        {
            float x = (index / 4f * 2f - 1f) * radius;
            float z = Mathf.Sqrt(Mathf.Max(0f, radius * radius - x * x)) * 0.5f;
            line.SetPosition(index, new Vector3(x, 0f, z));
        }
    }

    private void FixedUpdate() => Advance(Time.fixedDeltaTime);

    public void Advance(float deltaTime)
    {
        if (!initialized || IsFinished || deltaTime <= 0f) return;
        if (owner == null || !owner.gameObject.activeInHierarchy || (ownerController != null && ownerController.IsDead) ||
            (PlayerStateManager.instance != null &&
             PlayerStateManager.instance.currentState != PlayerState.Battle))
        {
            Finish();
            return;
        }

        Vector3 origin = transform.position;
        // The blade meets terrain at its flight height. Its taller hurtbox sweep lets it
        // contact short or raised bodies on the same floor without widening the flight path.
        foreach (Collider candidate in Physics.OverlapSphere(origin, radius, hitQuery.ObstacleLayers,
                     QueryTriggerInteraction.Ignore))
        {
            if (hitQuery.IsObstacle(candidate)) { Finish(); return; }
        }

        float distance = Mathf.Min(remainingRange, speed * deltaTime);
        bool blocked = false;
        foreach (RaycastHit contact in Physics.SphereCastAll(origin, radius, direction, distance,
                     hitQuery.ObstacleLayers, QueryTriggerInteraction.Ignore))
        {
            if (contact.distance <= distance && hitQuery.IsObstacle(contact.collider))
            {
                distance = contact.distance;
                blocked = true;
            }
        }
        if (distance > 0f) SweepTargets(origin, distance, blocked);

        transform.position = origin + direction * distance;
        remainingRange = Mathf.Max(0f, remainingRange - distance);
        if (blocked || remainingRange <= 0.0001f) Finish();
    }

    private void SweepTargets(Vector3 origin, float distance, bool blocked)
    {
        Vector3 axis = hitQuery.BladeCapsuleAxis(radius);
        bool spherical = axis.sqrMagnitude == 0f;
        Vector3 bottom = origin - axis;
        Vector3 top = origin + axis;
        Collider[] overlaps = spherical
            ? Physics.OverlapSphere(origin, radius, hitQuery.TargetLayers, QueryTriggerInteraction.Collide)
            : Physics.OverlapCapsule(bottom, top, radius, hitQuery.TargetLayers, QueryTriggerInteraction.Collide);
        foreach (Collider candidate in overlaps)
        {
            EnemyHealth target = hitQuery.GetTarget(candidate);
            if (target != null) TryHit(target, candidate.ClosestPoint(origin));
        }
        RaycastHit[] contacts = spherical
            ? Physics.SphereCastAll(origin, radius, direction, distance, hitQuery.TargetLayers, QueryTriggerInteraction.Collide)
            : Physics.CapsuleCastAll(bottom, top, radius, direction, distance, hitQuery.TargetLayers, QueryTriggerInteraction.Collide);
        foreach (RaycastHit contact in contacts)
        {
            if (!blocked || contact.distance < distance) TryHit(hitQuery.GetTarget(contact.collider), contact.point);
        }
    }

    private void TryHit(EnemyHealth target, Vector3 point)
    {
        if (target == null || damage <= 0f || !hitTargets.Add(target)) return;
        float finalDamage = WeaponStatsManager.RollMeleeCriticalDamage(damage, criticalChance, criticalMultiplier, out bool critical);
        target.TakeDamage(finalDamage, point, -direction);
#if UNITY_EDITOR
        if (critical) MeleeBuffDebugPanel.ReportCriticalHit(owner, point, finalDamage, "刀光");
#endif
    }

    private void Finish()
    {
        IsFinished = true;
        enabled = false;
        Destroy(gameObject);
    }

    private void OnDestroy()
    {
        if (visualMaterial != null) Destroy(visualMaterial);
    }
}
