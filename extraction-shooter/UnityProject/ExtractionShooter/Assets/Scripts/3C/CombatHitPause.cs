using UnityEngine;
using UnityEngine.AI;

// Local hit stop: does not freeze UI, other monsters or the global clock.
[DisallowMultipleComponent]
public sealed class CombatHitPause : MonoBehaviour
{
    private float until;
    private Animator animator;
    private float animatorSpeed;
    private NavMeshAgent agent;
    private bool wasStopped;
    private bool applied;

    public static bool IsPaused(GameObject target)
    {
        var pause = target.GetComponent<CombatHitPause>();
        return pause != null && pause.applied;
    }

    public static void Play(GameObject target, float duration)
    {
        var pause = target.GetComponent<CombatHitPause>();
        if (pause == null) pause = target.AddComponent<CombatHitPause>();
        pause.until = Mathf.Max(pause.until, Time.unscaledTime + duration);
        if (pause.applied) return;
        pause.animator = target.GetComponentInChildren<Animator>();
        if (pause.animator != null) { pause.animatorSpeed = pause.animator.speed; pause.animator.speed = 0f; }
        pause.agent = target.GetComponent<NavMeshAgent>();
        if (pause.agent != null && pause.agent.isActiveAndEnabled && pause.agent.isOnNavMesh)
        { pause.wasStopped = pause.agent.isStopped; pause.agent.isStopped = true; }
        pause.applied = true;
    }

    private void Update() { if (applied && Time.unscaledTime >= until) Restore(); }
    private void OnDisable() => Restore();
    private void Restore()
    {
        if (!applied) return;
        if (animator != null) animator.speed = animatorSpeed;
        if (agent != null && agent.isActiveAndEnabled && agent.isOnNavMesh) agent.isStopped = wasStopped;
        applied = false;
    }
}
