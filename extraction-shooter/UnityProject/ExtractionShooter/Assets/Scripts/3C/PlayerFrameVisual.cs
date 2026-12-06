using UnityEngine;
using GourmetAbyss.CameraSystem;

// The physical root keeps its XZ movement and aiming. Only VisualRoot billboards.
[DefaultExecutionOrder(1400), DisallowMultipleComponent]
public sealed class PlayerFrameVisual : MonoBehaviour
{
    public PlayerFrameSet frames;
    public SpriteRenderer spriteRenderer;
    [Tooltip("当前 Player 独立的播放参数，不改共享帧素材。可在 TopDownController Inspector 直接调整。")]
    public bool overrideAnimationTiming;
    public PlayerAnimationTuning animationTuning = new PlayerAnimationTuning();

    public PlayerAnimationTuning CaptureAnimationTuning()
    {
        if (overrideAnimationTiming && animationTuning != null)
            return JsonUtility.FromJson<PlayerAnimationTuning>(JsonUtility.ToJson(animationTuning));
        if (frames == null) return new PlayerAnimationTuning();
        return new PlayerAnimationTuning
        {
            idleFps = frames.PlaybackFps(false, frames.referenceMoveSpeed),
            walkFps = PlayerFrameSet.ResolveFps(frames.walkFramesPerSecond > 0f ? frames.walkFramesPerSecond : frames.framesPerSecond,
                true, frames.referenceMoveSpeed, false, frames.referenceMoveSpeed),
            scaleWalkWithSpeed = frames.scaleWalkWithSpeed,
            referenceMoveSpeed = frames.referenceMoveSpeed, directionHysteresis = frames.directionHysteresis
        };
    }

    public void ApplyAnimationTuning(PlayerAnimationTuning value)
    {
        animationTuning = JsonUtility.FromJson<PlayerAnimationTuning>(JsonUtility.ToJson(value));
        overrideAnimationTiming = true;
    }

    public float PlaybackFps(bool moving, float speed) => overrideAnimationTiming && animationTuning != null
        ? animationTuning.PlaybackFps(moving, speed) : frames != null ? frames.PlaybackFps(moving, speed) : 0f;
    private TopDownController controller;
    private PlayerMeleeCombat melee;
    private float elapsed;
    private float flashUntil;
    private Vector3 spriteBaseScale;
    private int direction = 2, lastState = -1;
    public int CurrentFrame { get; private set; }
    public string CurrentAction { get; private set; }
    public float DeathDuration => frames != null && frames.death != null
        ? frames.death.Length / Mathf.Max(1f, frames.framesPerSecond) : 0f;

    private void Awake()
    {
        controller = GetComponent<TopDownController>();
        melee = GetComponent<PlayerMeleeCombat>();
        if (spriteRenderer != null) spriteBaseScale = spriteRenderer.transform.localScale;
    }

    public void Flash() => flashUntil = Time.time + 0.12f;

    private void LateUpdate()
    {
        // Use the same foot-depth scale as the XZ decoration brush, including after
        // moving across world Z=0. A fixed order makes the player always win/lose.
        if (spriteRenderer != null) spriteRenderer.sortingOrder = Game.Modules.PlanarSprite.WorldXZOrder(transform.position);
        if (frames == null || spriteRenderer == null || controller == null) return;
        Camera camera = CameraService.Active != null ? CameraService.Active.Camera : Camera.main;
        if (camera == null) return;
        Vector3 facing = melee != null && melee.IsAttacking ? melee.AttackDirection : transform.forward;
        Vector3 right = camera.transform.right; right.y = 0f; right.Normalize();
        Vector3 forward = camera.transform.forward; forward.y = 0f; forward.Normalize();
        float x = Vector3.Dot(facing, right);
        float z = Vector3.Dot(facing, forward);
        direction = Player3CMath.Direction(x, z, direction, overrideAnimationTiming && animationTuning != null
            ? animationTuning.directionHysteresis : frames.directionHysteresis);
        Sprite[] selected;
        bool dead = controller.IsDead;
        bool attack = melee != null && melee.IsAttacking;
        bool moving = controller.ActualPlanarSpeed > 0.05f && !controller.MovementLocked;
        int state = dead ? 3 : attack ? 2 : moving ? 1 : 0;
        if (dead) selected = frames.death;
        else if (attack) selected = frames.Attack(melee.ComboStep);
        else selected = frames.Locomotion(direction, moving);
        // Missing artwork stays visibly a placeholder; never claim an idle is an attack clip.
        if (selected == null || selected.Length == 0) selected = frames.Locomotion(attack ? 2 : direction, false);
        if (state != lastState)
        {
            elapsed = 0f; lastState = state;
        }
        if (selected == null || selected.Length == 0) return;
        if (!CombatHitPause.IsPaused(gameObject)) elapsed += (dead ? Time.unscaledDeltaTime : Time.deltaTime)
            * (dead ? Mathf.Max(1f, frames.framesPerSecond) : PlaybackFps(moving, controller.ActualPlanarSpeed)) / selected.Length;
        int index = attack && frames.Attack(melee.ComboStep) != null && frames.Attack(melee.ComboStep).Length > 0
            ? Mathf.Min(selected.Length - 1, (int)(melee.AttackProgress * selected.Length))
            : Player3CMath.Frame(elapsed, selected.Length, !dead);
        CurrentFrame = index;
        CurrentAction = dead ? "死亡" : attack ? "攻击 " + (melee.ComboStep + 1) : moving ? "行走" : "待机";
        spriteRenderer.sprite = selected[index];
        spriteRenderer.transform.localScale = spriteBaseScale * frames.CanvasScale(spriteRenderer.sprite);
        bool sourceFacesRight = attack ? frames.attackFacesRight : frames.sideFacesRight;
        spriteRenderer.flipX = (direction == 2 || attack) && (x < 0f) == sourceFacesRight;
        // A tint is kept until genuine hit/death frames arrive.
        spriteRenderer.color = dead ? new Color(0.55f, 0.55f, 0.55f, 1f)
            : Time.time < flashUntil ? new Color(1f, 0.55f, 0.55f, 1f) : Color.white;
    }
}
