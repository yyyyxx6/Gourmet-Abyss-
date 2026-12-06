using UnityEngine;

namespace Game.Modules
{
    // The visual node can billboard/sway while its authored sprite contact stays at
    // its parent origin. Physics, health bars and loot anchors remain on the root.
    [ExecuteAlways, DefaultExecutionOrder(1500), DisallowMultipleComponent]
    public sealed class GroundedSpriteVisual : MonoBehaviour
    {
        public SpriteRenderer visual;
        public Transform contact;
        public Vector2 normalizedContact = new Vector2(0.5f, 0f);
        private void OnEnable() => Refresh();
        private void LateUpdate() => Refresh();
        public void Refresh()
        {
            if (visual == null || visual.sprite == null || contact == null) return;
            Sprite sprite = visual.sprite;
            Vector2 pixel = Vector2.Scale(sprite.rect.size, normalizedContact) - sprite.pivot;
            if (visual.flipX) pixel.x = -pixel.x;
            if (visual.flipY) pixel.y = -pixel.y;
            Vector3 local = new Vector3(pixel.x, pixel.y, 0f) / sprite.pixelsPerUnit;
            transform.position += contact.position - visual.transform.TransformPoint(local);
            visual.sortingOrder = PlanarSprite.WorldXZOrder(contact.position);
        }
    }
}
