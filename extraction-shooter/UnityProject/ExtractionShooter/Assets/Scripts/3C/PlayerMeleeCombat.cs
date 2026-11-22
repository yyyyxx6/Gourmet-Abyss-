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
    public bool IsAttacking { get; private set; }
    public int ComboStep { get; private set; }
    public Vector3 AttackDirection { get; private set; } = Vector3.forward;
    public float AttackProgress => duration > 0f ? Mathf.Clamp01(elapsed / duration) : 0f;
    public bool LocksMovement => IsAttacking;
    private TopDownController controller;
    private float elapsed, duration, hitTime, chainUntil;
    private float lungeRemaining, lungeSpeed;
    private bool hitApplied, queued;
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
            if (!hitApplied && !lunging && elapsed >= hitTime) { hitApplied = true; ResolveHit(); }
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
        lungeRemaining = Stats != null ? Stats.MeleeLungeDistance(ComboStep) : 0f;
        lungeSpeed = lungeRemaining / Mathf.Max(hitTime, Time.fixedDeltaTime);
        elapsed = 0f; hitApplied = false; IsAttacking = true; hitTargets.Clear();
        return true;
    }

    public void AdvanceLunge(Rigidbody body, float deltaTime)
    {
        if (lungeRemaining <= 0f || !controller.CanUseCombatActions) return;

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

        if (distance > 0f) body.MovePosition(body.position + AttackDirection * distance);
    }

    public static bool InSector(Vector3 delta, Vector3 forward, float radius, float angle)
    {
        delta.y = 0f; forward.y = 0f;
        return delta.sqrMagnitude <= radius * radius &&
            (delta.sqrMagnitude < 0.0001f || Vector3.Dot(delta.normalized, forward.normalized) >= Mathf.Cos(angle * 0.5f * Mathf.Deg2Rad));
    }

    private void ResolveHit()
    {
        float scale = 1f + Mathf.Max(0f, controller.currentAttackRangeRate);
        float radius = (Stats != null ? (ComboStep == 2 ? Stats.meleeSlamRadius : Stats.meleeRange) : 2f) * scale;
        float angle = Stats != null ? Stats.meleeArcAngle : 110f;
        Vector3 origin = transform.position;
        Vector3 center = origin + (ComboStep == 2 ? AttackDirection * (Stats != null ? Stats.meleeSlamOffset : 1.5f) * scale : Vector3.zero);
        Vector3 hitCenter = center + Vector3.up * hitHeight;
        MeleeRangeEffect.Show(center, AttackDirection, radius, ComboStep == 2 ? 360f : angle, effectMaterial);
        Collider[] colliders = Physics.OverlapSphere(hitCenter, radius + verticalTolerance, targetLayers, QueryTriggerInteraction.Collide);
        bool hit = false;
        foreach (Collider candidate in colliders)
        {
            EnemyHealth target = candidate.GetComponentInParent<EnemyHealth>();
            if (target == null || target.IsDead || target.transform.IsChildOf(transform) || hitTargets.Contains(target)) continue;
            Vector3 targetPosition = target.transform.position;
            if (Mathf.Abs(targetPosition.y - origin.y) > verticalTolerance) continue;
            Vector3 delta = targetPosition - center; delta.y = 0f;
            if (ComboStep == 2 ? delta.sqrMagnitude > radius * radius : !InSector(delta, AttackDirection, radius, angle)) continue;
            Vector3 contact = candidate.ClosestPoint(hitCenter);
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
        if (hit)
        {
            CombatHitPause.Play(gameObject, 0.05f);
            CameraService.PlayImpulse(0.1f, 0.08f);
            if (AudioManager.Instance != null) AudioManager.Instance.PlayAudio("0");
        }
    }

    private void OnDisable() => Cancel();
}
