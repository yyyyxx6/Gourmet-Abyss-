using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using GourmetAbyss.CameraSystem;

[DisallowMultipleComponent]
public sealed class PlayerMeleeCombat : MonoBehaviour
{
    [Tooltip("仅命中具备 EnemyHealth 的怪物/采集物；同一目标每段只结算一次")]
    public LayerMask targetLayers = ~0;
    public LayerMask obstacleLayers;
    public Material effectMaterial;
    public float hitHeight = 0.8f;
    [Tooltip("以出刀高度为基准，上下各覆盖的距离。")]
    [Min(0.05f)] public float hitVerticalReach = 1.5f;
    [Tooltip("允许受击目标与玩家逻辑根节点之间的最大高度差。")]
    [Min(0f)]
    public float verticalTolerance = 1.5f;
    [Tooltip("从命中帧开始持续检测的秒数；同一敌人每段仍只扣血一次。")]
    [Min(0f)] public float hitWindowDuration = 0.09f;
    [Tooltip("短按可在连击窗口前或命中停顿中缓存的秒数；只缓存下一次攻击。")]
    [Min(0f)] public float inputBufferDuration = 0.2f;
    public bool IsAttacking { get; private set; }
    public int ComboStep { get; private set; }
    public int AttackSequence { get; private set; }
    public Vector3 AttackDirection { get; private set; } = Vector3.forward;
    public float AttackProgress => duration > 0f ? Mathf.Clamp01(elapsed / duration) : 0f;
    public bool LocksMovement => IsAttacking;
    public float AttackRadius => (Stats != null ? Stats.MeleeAttackRadius(ComboStep) : 2.2f)
        * (1f + Mathf.Max(0f, controller != null ? controller.currentAttackRangeRate : 0f));
    public float AttackAngle => ComboStep == 2 ? 360f : Stats != null ? Stats.MeleeSwingAngle : 120f;
    public Vector3 AttackCenter => GetAttackCenter(transform.position);
    public bool IsDamageWindow => IsAttacking && lungeRemaining <= 0f && elapsed >= hitTime && !hitApplied;
    public bool IsWindingUp => IsAttacking && (elapsed < hitTime || lungeRemaining > 0f);
    private TopDownController controller;
    private float elapsed, duration, hitTime, chainUntil;
    private float lungeRemaining, lungeSpeed;
    private bool hitApplied, queued, sampledHit, hitFeedbackPlayed;
    private float hitWindowEnd;
    private int nextStep;
    private float bufferedUntil = float.NegativeInfinity;
    private readonly HashSet<EnemyHealth> hitTargets = new HashSet<EnemyHealth>();
    private WeaponStatsManager Stats => WeaponStatsManager.Instance;

    private void Awake()
    {
        controller = GetComponent<TopDownController>();
#if UNITY_EDITOR
        if (controller != null) gameObject.AddComponent<MeleeBuffDebugPanel>();
#endif
    }
    public void Cancel()
    {
        IsAttacking = false; queued = false; nextStep = 0; chainUntil = 0f;
        lungeRemaining = 0f;
        bufferedUntil = float.NegativeInfinity;
    }

    // Called by the existing controller after aim resolution, never from a second input loop.
    public void Tick(bool pressed, bool held, float deltaTime)
    {
        if (controller == null || !controller.CanUseCombatActions) { Cancel(); return; }
        bool overUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        if (overUI) { pressed = false; held = false; queued = false; bufferedUntil = float.NegativeInfinity; }
        if (pressed) bufferedUntil = Time.unscaledTime + Mathf.Max(0f, inputBufferDuration);
        if (CombatHitPause.IsPaused(gameObject)) return;
        bool buffered = Time.unscaledTime <= bufferedUntil;
        if (IsAttacking)
        {
            elapsed += deltaTime;
            // Keep the contact pose in sync with the final physics step of the lunge.
            bool lunging = lungeRemaining > 0f;
            if (lunging) elapsed = Mathf.Min(elapsed, hitTime);
            if (buffered && AttackProgress >= (Stats != null ? Stats.MeleeQueueStartFraction : 0.65f))
            {
                queued = true;
                bufferedUntil = float.NegativeInfinity;
            }
            if (!hitApplied && !lunging && elapsed >= hitTime)
            {
                // Sample at least once even if a slow frame steps across the entire active window.
                if (!sampledHit || elapsed <= hitWindowEnd)
                {
                    if (!sampledHit) MeleeBladeWave.Emit(this, Stats);
                    ResolveHit(); sampledHit = true;
                }
                if (elapsed >= hitWindowEnd) hitApplied = true;
            }
            if (elapsed < duration || lunging) return;
            IsAttacking = false;
            nextStep = (ComboStep + 1) % 3;
            chainUntil = Time.time + (Stats != null ? Stats.meleeComboWindow : 0.3f);
        }
        if ((buffered || held || queued) && !overUI)
        {
            queued = false;
            bufferedUntil = float.NegativeInfinity;
            TryStartAttack(Time.time <= chainUntil ? nextStep : 0, controller.GetMeleeAimPoint() - transform.position);
        }
    }

    public bool TryStartAttack(int step, Vector3 direction)
    {
        if (IsAttacking || controller == null || !controller.CanUseCombatActions) return false;
        if (Stats != null && !Stats.isPrimaryEnable) return false;
        if (BattleValManager.Instance == null || !BattleValManager.Instance.TryConsumeMeleeDurability()) return false;
        ComboStep = Mathf.Clamp(step, 0, 2);
        direction.y = 0f;
        AttackDirection = direction.sqrMagnitude > 0.001f ? direction.normalized : transform.forward;
        duration = Stats != null ? Stats.MeleeDuration(ComboStep) : 0.4f;
        hitTime = duration * (Stats != null ? Stats.MeleeHitFraction(ComboStep) : 0.45f);
        hitWindowEnd = Mathf.Min(duration, hitTime + Mathf.Max(0f, hitWindowDuration));
        hitTargets.Clear();
        lungeRemaining = Stats != null ? Stats.MeleeLungeDistance(ComboStep) : 0f;
        // An empty swing still animates and resolves hits, but doesn't move the player.
        if (lungeRemaining > 0f && !HasHittableTarget(transform.position + AttackDirection * lungeRemaining))
            lungeRemaining = 0f;
        lungeSpeed = lungeRemaining / Mathf.Max(hitTime, Time.fixedDeltaTime);
        elapsed = 0f; hitApplied = false; sampledHit = false; hitFeedbackPlayed = false;
        IsAttacking = true;
        AttackSequence++;
        MeleeRangeEffect.Track(this, effectMaterial);
        return true;
    }

    public void AdvanceLunge(Rigidbody body, float deltaTime)
    {
        if (deltaTime <= 0f || lungeRemaining <= 0f || !controller.CanUseCombatActions) return;

        // A lunge needs room for the full remaining distance. Cancel movement
        // when blocked so the swing plays from the player's current position.
        if (body.SweepTest(AttackDirection, out _, lungeRemaining + Physics.defaultContactOffset,
                QueryTriggerInteraction.Ignore))
        {
            lungeRemaining = 0f;
            return;
        }

        float distance = Mathf.Min(lungeRemaining, lungeSpeed * deltaTime);
        if (distance <= 0f) return;
        lungeRemaining -= distance;
        if (body.isKinematic)
            body.MovePosition(body.position + AttackDirection * distance);
        else
        {
            // Match normal dynamic locomotion so rendering can interpolate the lunge too.
            Vector3 velocity = AttackDirection * (distance / deltaTime);
            body.velocity = new Vector3(velocity.x, body.velocity.y, velocity.z);
        }
    }

    public static bool InSector(Vector3 delta, Vector3 forward, float radius, float angle)
    {
        delta.y = 0f; forward.y = 0f;
        return delta.sqrMagnitude <= radius * radius &&
            (delta.sqrMagnitude < 0.0001f || Vector3.Dot(delta.normalized, forward.normalized) >= Mathf.Cos(angle * 0.5f * Mathf.Deg2Rad));
    }

    // A root pivot outside the sector does not make the part of its body inside it unhittable.
    // For a convex sector, the nearest collider surface or either radial edge covers intersection.
    public static bool TryContact(Collider candidate, Vector3 center, Vector3 forward,
        float radius, float angle, float height, out Vector3 contact)
    {
        contact = center;
        if (candidate == null || !candidate.enabled || radius <= 0f) return false;
        Vector3 sample = center; sample.y = Mathf.Clamp(height, candidate.bounds.min.y, candidate.bounds.max.y);
        Vector3 nearest = candidate.ClosestPoint(sample);
        if (InSector(nearest - center, forward, radius, angle)) { contact = nearest; return true; }
        if (angle >= 359.9f) return false;
        forward.y = 0f;
        if (forward.sqrMagnitude < 0.0001f) return false;
        forward.Normalize();
        for (int i = 0; i < 2; i++)
        {
            float sign = i == 0 ? -1f : 1f;
            Vector3 edge = Quaternion.AngleAxis(sign * angle * 0.5f, Vector3.up) * forward;
            if (candidate.Raycast(new Ray(sample, edge), out var hit, radius)) { contact = hit.point; return true; }
        }
        return false;
    }

    private Vector3 GetAttackCenter(Vector3 origin)
    {
        if (ComboStep != 2) return origin;
        float offset = Stats != null ? Stats.meleeSlamOffset : 1.5f;
        float rangeRate = controller != null ? controller.currentAttackRangeRate : 0f;
        return origin + AttackDirection * offset * (1f + Mathf.Max(0f, rangeRate));
    }

    internal MeleeHitQuery GetHitQuery(float groundY)
        => new MeleeHitQuery(this, groundY);

    private bool TryGetHitContact(MeleeHitQuery query, Collider candidate, Vector3 origin, Vector3 center,
        float radius, float angle, out EnemyHealth target, out Vector3 contact)
    {
        target = query.GetTarget(candidate);
        contact = center;
        if (target == null || hitTargets.Contains(target)) return false;
        return TryContact(candidate, center, AttackDirection, radius, angle, center.y + hitHeight, out contact)
            && !query.IsBlocked(origin + Vector3.up * hitHeight, contact);
    }

    private bool HasHittableTarget(Vector3 origin)
    {
        Vector3 center = GetAttackCenter(origin);
        float radius = AttackRadius;
        float angle = AttackAngle;
        MeleeHitQuery query = GetHitQuery(origin.y);
        foreach (Collider candidate in query.OverlapSwing(center, radius))
        {
            if (TryGetHitContact(query, candidate, origin, center, radius, angle, out _, out _)) return true;
        }
        return false;
    }

    private void ResolveHit()
    {
        float radius = AttackRadius;
        float angle = AttackAngle;
        Vector3 origin = transform.position;
        Vector3 center = AttackCenter;
        MeleeHitQuery query = GetHitQuery(origin.y);
        bool hit = false;
        foreach (Collider candidate in query.OverlapSwing(center, radius))
        {
            if (!TryGetHitContact(query, candidate, origin, center, radius, angle, out var target, out var contact)) continue;
            hitTargets.Add(target);
            bool critical = false;
            float damage = Stats != null ? Stats.MeleeAttackDamage(ComboStep, out critical) : 10f;
            Vector3 push = target.transform.position - origin; push.y = 0f; push.Normalize();
            target.TakeDamage(damage, contact, -push);
#if UNITY_EDITOR
            if (critical) MeleeBuffDebugPanel.ReportCriticalHit(transform, contact, damage, $"第 {ComboStep + 1} 段");
#endif
            Rigidbody body = target.GetComponent<Rigidbody>();
            if (body != null && !body.isKinematic) body.AddForce(push * 1.5f, ForceMode.Impulse);
            else target.ApplyMeleeKnockback(push, 0.12f);
            CombatHitPause.Play(target.gameObject, 0.05f);
            hit = true;
        }
        if (hit && !hitFeedbackPlayed)
        {
            hitFeedbackPlayed = true;
            CombatHitPause.Play(gameObject, 0.05f);
            CameraService.PlayImpulse(0.1f, 0.08f);
            if (AudioManager.Instance != null) AudioManager.Instance.PlayAudio("0");
        }
    }

    private void OnDisable() => Cancel();
}
