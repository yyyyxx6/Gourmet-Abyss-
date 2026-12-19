using System;
using UnityEngine;
using GourmetAbyss.CameraSystem;

[Serializable]
public sealed class PlayerAnimationTuning
{
    [Min(1f)] public float idleFps = 9f, walkFps = 14f;
    public bool scaleWalkWithSpeed = true;
    [Min(0.1f)] public float referenceMoveSpeed = 6.5f;
    [Range(0f, 0.4f)] public float directionHysteresis = 0.12f;

    public float PlaybackFps(bool moving, float speed) => PlayerFrameSet.ResolveFps(
        moving ? walkFps : idleFps, moving, speed, scaleWalkWithSpeed, referenceMoveSpeed);
}

[Serializable]
public sealed class PlayerMovementTuning
{
    [Min(0f)] public float moveSpeed = 6.5f;
    [Min(0f)] public float turnSpeed = 14f;
    [Min(0f)] public float accelerationTime = 0.06f;
    [Min(0f)] public float decelerationTime = 0.04f;
    [Min(0f)] public float reversalTime = 0.05f;
    [Min(0f)] public float mouseInactiveThreshold = 0.25f;
    public bool interpolate = true;
}

// Both the game and the editor sandbox advance this calculation at a fixed timestep.
public static class Player3CMath
{
    public static Vector3 StepVelocity(Vector3 velocity, Vector3 input, float speed,
        float acceleration, float deceleration, float reversal, float dt)
    {
        Vector3 desired = Vector3.ClampMagnitude(input, 1f) * Mathf.Max(0f, speed);
        float seconds = desired.sqrMagnitude < 0.0001f ? deceleration
            : Vector3.Dot(velocity, desired) < 0f ? reversal : acceleration;
        return seconds <= 0f ? desired : Vector3.MoveTowards(velocity, desired,
            Mathf.Max(speed, velocity.magnitude) / Mathf.Max(0.001f, seconds) * Mathf.Max(0f, dt));
    }

    public static Quaternion StepFacing(Quaternion current, Vector3 facing, float response, float dt)
        => facing.sqrMagnitude < 0.0001f ? current : Quaternion.Slerp(current,
            Quaternion.LookRotation(facing), 1f - Mathf.Exp(-Mathf.Max(0f, response) * dt));

    public static int Direction(float x, float z, int previous, float hysteresis)
    {
        float margin = Mathf.Clamp(hysteresis, 0f, 0.4f);
        bool side = previous == 2 ? Mathf.Abs(x) + margin >= Mathf.Abs(z)
            : Mathf.Abs(x) > Mathf.Abs(z) + margin;
        return side ? 2 : z > 0f ? 1 : 0;
    }

    public static int Frame(float phase, int count, bool loop)
        => count <= 0 ? 0 : loop ? Mathf.FloorToInt(Mathf.Repeat(phase, 1f) * count) % count
            : Mathf.Clamp(Mathf.FloorToInt(phase * count), 0, count - 1);
}

[Serializable]
public sealed class PlayerMeleeTuning
{
    public float duration1 = 0.4f, duration2 = 0.4f, duration3 = 0.6f;
    [Range(0f, 1f)] public float hit1 = 0.45f, hit2 = 0.45f, hit3 = 0.45f;
    [Min(0f)] public float lunge1, lunge2, lunge3;
    [Range(0f, 1f)] public float queueStart = 0.65f;
    [Min(0f)] public float comboWindow = 0.3f;
    [Min(0f)] public float range = 2.2f, slamRadius = 1.5f, slamOffset = 1.5f;
    [Range(0f, 360f)] public float arc = 120f;

    public static PlayerMeleeTuning Capture(WeaponStatsManager s) => new PlayerMeleeTuning
    {
        duration1 = s.MeleeBaseDuration(0), duration2 = s.MeleeBaseDuration(1), duration3 = s.MeleeBaseDuration(2),
        hit1 = s.MeleeHitFraction(0), hit2 = s.MeleeHitFraction(1), hit3 = s.MeleeHitFraction(2),
        lunge1 = s.MeleeLungeDistance(0), lunge2 = s.MeleeLungeDistance(1), lunge3 = s.MeleeLungeDistance(2),
        queueStart = s.MeleeQueueStartFraction, comboWindow = s.meleeComboWindow,
        range = s.meleeRange, slamRadius = s.meleeSlamRadius, slamOffset = s.meleeSlamOffset, arc = s.meleeArcAngle
    };

    public void Apply(WeaponStatsManager s)
    {
        s.meleeDuration1 = Mathf.Max(0.05f, duration1); s.meleeDuration2 = Mathf.Max(0.05f, duration2);
        s.meleeDuration3 = Mathf.Max(0.05f, duration3);
        s.meleeHitFraction1 = Mathf.Clamp01(hit1); s.meleeHitFraction2 = Mathf.Clamp01(hit2); s.meleeHitFraction3 = Mathf.Clamp01(hit3);
        s.meleeLungeDistance1 = Mathf.Max(0f, lunge1); s.meleeLungeDistance2 = Mathf.Max(0f, lunge2); s.meleeLungeDistance3 = Mathf.Max(0f, lunge3);
        s.meleeQueueStartFraction = Mathf.Clamp01(queueStart); s.meleeComboWindow = Mathf.Max(0f, comboWindow);
        s.meleeRange = Mathf.Max(0f, range); s.meleeSlamRadius = Mathf.Max(0f, slamRadius);
        s.meleeSlamOffset = Mathf.Max(0f, slamOffset); s.meleeArcAngle = Mathf.Clamp(arc, 0f, 360f);
    }
}

[Serializable]
public sealed class PlayerCameraTuning
{
    public bool perspective;
    [Range(0f, 70f)] public float pitch = 45f;
    [Range(10f, 70f)] public float fieldOfView = 40f;
    [Min(1f)] public float distance = 27.5f;
    [Min(0.1f)] public float orthographicSize = 8f;
    public CameraDamping damping = new CameraDamping(0.12f);
    [Range(0f, 0.95f)] public float deadZone = 0.1f;
    [Min(0f)] public float pointerOffset = 3f;
    [Range(0.25f, 4f)] public float responseExponent = 1.4f;
    [Min(0f)] public float pointerSmoothTime = 0.14f;
    [Min(0f)] public float lookAhead = 1.5f, lookAheadSmoothTime = 0.2f;
}
