using UnityEngine;
using GourmetAbyss.CameraSystem;

namespace Game.Modules
{
    // Sorting only. Authored layout stays in the normal 2D plane; an optional
    // CameraFacingVisual on VisualRoot owns runtime visual orientation.
    [ExecuteAlways]
    public sealed class PlanarSprite : MonoBehaviour
    {
        public const string GroundSortingLayer = "SceneGround";

        public Transform frame;
        [HideInInspector] public PlanarPerspectiveProfile profile; // Legacy serialized reference; no longer controls artwork orientation.
        public SpriteRenderer visual;
        public bool ground;
        public float orderOffset;
        public Transform contactPoint;
        public bool useWorldAxesWhenUnbound;
        public bool xzGround;
        private void OnEnable() { Refresh(); }
        private void LateUpdate() { Refresh(); }
        public static int WorldXZOrder(Vector3 contact) => Mathf.Clamp(Mathf.RoundToInt(-contact.z * 100f), -31000, 31000);
        public void Refresh()
        {
            if (visual == null) return;
            // Ground belongs below the object layer regardless of world depth or orderOffset.
            // Keep custom artwork layers; only release our ground layer when changing roles.
            if (ground)
            {
                if (visual.sortingLayerName != GroundSortingLayer)
                    visual.sortingLayerName = GroundSortingLayer;
            }
            else if (visual.sortingLayerID != 0 && visual.sortingLayerName == GroundSortingLayer)
                visual.sortingLayerID = 0;

            var effectiveFrame = frame;
            if (effectiveFrame == null && useWorldAxesWhenUnbound)
            {
                var world = GetComponentInParent<ModuleWorld>();
                if (world != null && world.view != null) effectiveFrame = world.view.frame;
            }
            if (effectiveFrame == null && !useWorldAxesWhenUnbound) return;
            Vector3 point = contactPoint != null ? contactPoint.position : transform.position;
            float depth = effectiveFrame != null ? Vector3.Dot(point - effectiveFrame.position, effectiveFrame.up)
                : Vector3.Dot(point, xzGround ? Vector3.forward : Vector3.up);
            // A standalone XZ/XY template has no restaurant-local origin. Do not clamp all objects
            // beyond nine world units to the same order. Module-bound legacy layers retain their range.
            int limit = effectiveFrame == null ? 31000 : 900;
            int groundOrder = effectiveFrame == null ? -32000 : -1000;
            visual.sortingOrder = ground ? groundOrder + Mathf.RoundToInt(orderOffset)
                : Mathf.Clamp(Mathf.RoundToInt(-depth * 100f + orderOffset), -limit, limit);
        }
    }
}
