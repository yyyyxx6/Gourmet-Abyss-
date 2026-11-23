using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Only coins respond to held-pointer sweeps. NPCs and facilities keep their one-click interaction.</summary>
public sealed class RestaurantCoinSweep
{
    private bool wasHeld;
    private Vector2 previousPosition;
    private Camera previousCamera;
    private EventSystem eventSystem;
    private PointerEventData pointer;
    private readonly List<RaycastResult> uiHits = new List<RaycastResult>();

    public void Reset() { wasHeld = false; previousCamera = null; }

    public bool ProcessPointer(Vector2 screenPosition, bool held, Camera camera)
    {
        if (!held || camera == null || !new Rect(0, 0, Screen.width, Screen.height).Contains(screenPosition) || Time.timeScale <= 0f ||
            (PlayerStateManager.instance != null && PlayerStateManager.instance.isSettingUIActive) ||
            (LevelManager.instance != null && (LevelManager.instance.IsTransitioning() || !string.IsNullOrEmpty(LevelManager.instance.CurrentLevelId))) ||
            (RunSessionManager.Instance != null && RunSessionManager.Instance.IsEndingRun))
        {
            Reset();
            return false;
        }

        Vector2 from = wasHeld && previousCamera == camera ? previousPosition : screenPosition;
        int steps = Mathf.Clamp(Mathf.CeilToInt(Vector2.Distance(from, screenPosition) / Mathf.Max(6f, 8f * Screen.height / 1080f)), 0, 1024);
        bool touchedCoin = false;
        // Sample the full motion so fast dragging does not skip small piles between rendered frames.
        for (int i = 0; i <= steps; i++)
        {
            Vector2 point = steps == 0 ? screenPosition : Vector2.Lerp(from, screenPosition, (float)i / steps);
            if (BlockedByUI(point)) continue;
            RaycastHit[] hits = Physics.RaycastAll(camera.ScreenPointToRay(point), 10000f, ~0, QueryTriggerInteraction.Collide);
            System.Array.Sort(hits, (a, b) => a.distance.CompareTo(b.distance));
            foreach (var hit in hits)
            {
                if (hit.collider == null) continue;
                var coin = hit.collider.GetComponentInParent<RestaurantCoinPickup>();
                if (coin == null || !coin.isActiveAndEnabled) continue;
                touchedCoin = true;
                coin.TryCollect();
                break;
            }
        }
        wasHeld = true;
        previousPosition = screenPosition;
        previousCamera = camera;
        return touchedCoin;
    }

    private bool BlockedByUI(Vector2 position)
    {
        if (EventSystem.current == null) return false;
        if (eventSystem != EventSystem.current)
        {
            eventSystem = EventSystem.current;
            pointer = new PointerEventData(eventSystem);
        }
        pointer.position = position;
        uiHits.Clear();
        eventSystem.RaycastAll(pointer, uiHits);
        foreach (var hit in uiHits)
        {
            var graphic = hit.gameObject != null ? hit.gameObject.GetComponent<Graphic>() : null;
            if (graphic != null && graphic.enabled && graphic.raycastTarget) return true;
        }
        return false;
    }
}
