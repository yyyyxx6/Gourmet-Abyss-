using UnityEngine;
using GourmetAbyss.CameraSystem;

// The physical root keeps its XZ movement and aiming. Only VisualRoot billboards.
[DefaultExecutionOrder(1400), DisallowMultipleComponent]
public sealed class PlayerFrameVisual : MonoBehaviour
{
    public PlayerFrameSet frames;
    public SpriteRenderer spriteRenderer;
    private TopDownController controller;
    private PlayerMeleeCombat melee;
    private Sprite[] currentFrames;
    private float elapsed;
    private bool wasDead;
    private float flashUntil;
    private Vector3 spriteBaseScale;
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
        if (frames == null || spriteRenderer == null || controller == null) return;
        Camera camera = CameraService.Active != null ? CameraService.Active.Camera : Camera.main;
        if (camera == null) return;
        Vector3 facing = melee != null && melee.IsAttacking ? melee.AttackDirection : transform.forward;
        Vector3 right = camera.transform.right; right.y = 0f; right.Normalize();
        Vector3 forward = camera.transform.forward; forward.y = 0f; forward.Normalize();
        float x = Vector3.Dot(facing, right);
        float z = Vector3.Dot(facing, forward);
        int direction = Mathf.Abs(x) >= Mathf.Abs(z) ? 2 : z > 0f ? 1 : 0;
        Sprite[] selected;
        bool dead = controller.IsDead;
        bool attack = melee != null && melee.IsAttacking;
        if (dead) selected = frames.death;
        else if (attack) selected = frames.Attack(melee.ComboStep);
        else selected = frames.Locomotion(direction, controller.VisualMoveInput.sqrMagnitude > 0.01f);
        // Missing artwork stays visibly a placeholder; never claim an idle is an attack clip.
        if (selected == null || selected.Length == 0) selected = frames.Locomotion(attack ? 2 : direction, false);
        if (selected != currentFrames || dead != wasDead)
        {
            currentFrames = selected; elapsed = 0f; wasDead = dead;
        }
        if (!CombatHitPause.IsPaused(gameObject)) elapsed += dead ? Time.unscaledDeltaTime : Time.deltaTime;
        if (selected == null || selected.Length == 0) return;
        int index = attack && frames.Attack(melee.ComboStep) != null && frames.Attack(melee.ComboStep).Length > 0
            ? Mathf.Min(selected.Length - 1, (int)(melee.AttackProgress * selected.Length))
            : dead ? Mathf.Min(selected.Length - 1, (int)(elapsed * frames.framesPerSecond))
            : (int)(elapsed * frames.framesPerSecond) % selected.Length;
        spriteRenderer.sprite = selected[index];
        spriteRenderer.transform.localScale = spriteBaseScale * frames.CanvasScale(spriteRenderer.sprite);
        bool sourceFacesRight = attack ? frames.attackFacesRight : frames.sideFacesRight;
        spriteRenderer.flipX = (direction == 2 || attack) && (x < 0f) == sourceFacesRight;
        // A tint is kept until genuine hit/death frames arrive.
        spriteRenderer.color = dead ? new Color(0.55f, 0.55f, 0.55f, 1f)
            : Time.time < flashUntil ? new Color(1f, 0.55f, 0.55f, 1f) : Color.white;
    }
}
