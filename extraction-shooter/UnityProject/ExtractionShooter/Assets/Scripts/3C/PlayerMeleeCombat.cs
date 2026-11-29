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
    public float verticalTolerance = 1.5f;
    [Tooltip("从命中帧开始持续检测的秒数；同一敌人每段仍只扣血一次。")]
    [Min(0f)] public float hitWindowDuration = 0.09f;
    public bool IsAttacking { get; private set; }
    public int ComboStep { get; private set; }
    public int AttackSequence { get; private set; }
    public Vector3 AttackDirection { get; private set; } = Vector3.forward;
    public float AttackProgress => duration > 0f ? Mathf.Clamp01(elapsed / duration) : 0f;
    public bool LocksMovement => IsAttacking;
    public float AttackRadius => (Stats != null ? (ComboStep == 2 ? Stats.meleeSlamRadius : Stats.meleeRange) : 2.2f)
        * (1f + Mathf.Max(0f, controller != null ? controller.currentAttackRangeRate : 0f));
    public float AttackAngle => ComboStep == 2 ? 360f : Stats != null ? Stats.meleeArcAngle : 120f;
    public Vector3 AttackCenter => transform.position + (ComboStep == 2 ? AttackDirection
        * (Stats != null ? Stats.meleeSlamOffset : 1.5f) * (1f + Mathf.Max(0f, controller != null ? controller.currentAttackRangeRate : 0f)) : Vector3.zero);
    public bool IsDamageWindow => IsAttacking && lungeRemaining <= 0f && elapsed >= hitTime && !hitApplied;
    public bool IsWindingUp => IsAttacking && (elapsed < hitTime || lungeRemaining > 0f);
    private TopDownController controller;
    private float elapsed, duration, hitTime, chainUntil;
    private float lungeRemaining, lungeSpeed;
    private bool hitApplied, queued, sampledHit, hitFeedbackPlayed;
    private float hitWindowEnd;
    private int nextStep;
    private readonly HashSet<EnemyHealth> hitTargets = new HashSet<EnemyHealth>();
    private WeaponStatsManager Stats => WeaponStatsManager.Instance;

    private void Awake() => controller = GetComponent<TopDownController>();
    public void Cancel()
    {
        IsAttacking = false; queued = false; nextStep = 0; chainUntil = 0f;
        lungeRemaining = 0f;
    }

    // Called by the existing controller after aim resolution, never from a second input loop.
    public void Tick(bool pressed, bool held, float deltaTime)
    {
        if (controller == null || !controller.CanUseCombatActions) { Cancel(); return; }
        if (CombatHitPause.IsPaused(gameObject)) return;
        bool overUI = EventSystem.current != null && EventSystem.current.IsPointerOverGameObject();
        if (overUI) { pressed = false; held = false; queued = false; }
        if (IsAttacking)
        {
            elapsed += deltaTime;
            // Keep the contact pose in sync with the final physics step of the lunge.
            bool lunging = lungeRemaining > 0f;
            if (lunging) elapsed = Mathf.Min(elapsed, hitTime);
            if (pressed && AttackProgress >= (Stats != null ? Stats.MeleeQueueStartFraction : 0.65f)) queued = true;
            if (!hitApplied && !lunging && elapsed >= hitTime)
            {
                // Sample at least once even if a slow frame steps across the entire active window.
                if (!sampledHit || elapsed <= hitWindowEnd) { ResolveHit(); sampledHit = true; }
                if (elapsed >= hitWindowEnd) hitApplied = true;
            }
            if (elapsed < duration || lunging) return;
            IsAttacking = false;
            nextStep = (ComboStep + 1) % 3;
            chainUntil = Time.time + (Stats != null ? Stats.meleeComboWindow : 0.3f);
        }
        if ((pressed || held || queued) && !overUI)
        {
            queued = false;
            TryStartAttack(Time.time <= chainUntil ? nextStep : 0, controller.GetAimPoint() - transform.position);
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
        lungeRemaining = Stats != null ? Stats.MeleeLungeDistance(ComboStep) : 0f;
        lungeSpeed = lungeRemaining / Mathf.Max(hitTime, Time.fixedDeltaTime);
        elapsed = 0f; hitApplied = false; sampledHit = false; hitFeedbackPlayed = false;
        IsAttacking = true; hitTargets.Clear();
        AttackSequence++;
        MeleeRangeEffect.Track(this, effectMaterial);
        return true;
    }

    public void AdvanceLunge(Rigidbody body, float deltaTime)
    {
        if (deltaTime <= 0f || lungeRemaining <= 0f || !controller.CanUseCombatActions) return;

        float distance = Mathf.Min(lungeRemaining, lungeSpeed * deltaTime);
        if (body.SweepTest(AttackDirection, out var hit, distance, QueryTriggerInteraction.Ignore))
        {
            distance = Mathf.Max(0f, hit.distance - Physics.defaultContactOffset);
            lungeRemaining = 0f;
        }
        else
        {
            lungeRemaining -= distance;
        }

        if (distance <= 0f) return;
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

    private void ResolveHit()
    {
        float radius = AttackRadius;
        float angle = AttackAngle;
        Vector3 origin = transform.position;
        Vector3 center = AttackCenter;
        Vector3 hitCenter = center + Vector3.up * hitHeight;
        Collider[] colliders = Physics.OverlapSphere(hitCenter, radius + verticalTolerance, targetLayers, QueryTriggerInteraction.Collide);
        bool hit = false;
        foreach (Collider candidate in colliders)
        {
            EnemyHealth target = candidate.GetComponentInParent<EnemyHealth>();
            if (target == null || target.IsDead || target.transform.IsChildOf(transform) || hitTargets.Contains(target)) continue;
            Vector3 targetPosition = target.transform.position;
            if (Mathf.Abs(targetPosition.y - origin.y) > verticalTolerance) continue;
            if (!TryContact(candidate, center, AttackDirection, radius, angle, hitCenter.y, out Vector3 contact)) continue;
            if (Physics.Linecast(origin + Vector3.up * hitHeight, contact, obstacleLayers, QueryTriggerInteraction.Ignore)) continue;
            hitTargets.Add(target);
            float damage = Stats != null ? Stats.MeleeDamage(ComboStep) * Stats.meleeDamageMultiplier : 10f;
            Vector3 push = targetPosition - origin; push.y = 0f; push.Normalize();
            target.TakeDamage(damage, contact, -push);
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
