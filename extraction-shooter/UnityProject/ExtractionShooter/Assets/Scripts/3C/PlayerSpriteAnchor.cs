using UnityEngine;

// Keep source sprites centered. This separate visual node places their canvas contact point at its parent origin.
[ExecuteAlways, DefaultExecutionOrder(1500), DisallowMultipleComponent]
public sealed class PlayerSpriteAnchor : MonoBehaviour
{
    public static readonly Vector2 DefaultAnchor = new Vector2(0.5f, 0.2f);

    [InspectorName("角色图片")] public SpriteRenderer spriteRenderer;
    [Tooltip("角色画布的落地点（左下角为 0,0）。统一在这个节点调整，不修改 PNG 的中心 Pivot。")]
    [InspectorName("画布落地点")] public Vector2 normalizedAnchor = DefaultAnchor;

    private void Reset() => spriteRenderer = GetComponentInChildren<SpriteRenderer>();
    private void OnEnable() => ApplyAlignment();
    private void LateUpdate() => ApplyAlignment();

    public void ApplyAlignment()
    {
        if (spriteRenderer == null || spriteRenderer.sprite == null || spriteRenderer.transform.parent != transform) return;
        if (!Application.isPlaying)
        {
            var player = GetComponentInParent<TopDownController>();
            if (player != null) spriteRenderer.sortingOrder = Game.Modules.PlanarSprite.WorldXZOrder(player.transform.position);
        }
        Sprite sprite = spriteRenderer.sprite;
        Vector2 pixel = Vector2.Scale(sprite.rect.size, normalizedAnchor) - sprite.pivot;
        if (spriteRenderer.flipX) pixel.x = -pixel.x;
        if (spriteRenderer.flipY) pixel.y = -pixel.y;
        Vector3 point = new Vector3(pixel.x, pixel.y, 0f) / sprite.pixelsPerUnit;
        Transform art = spriteRenderer.transform;
        Vector3 pointInNode = art.localPosition + art.localRotation * Vector3.Scale(point, art.localScale);
        Vector3 offset = -(transform.localRotation * Vector3.Scale(pointInNode, transform.localScale));
        if (transform.localPosition != offset) transform.localPosition = offset;
    }
}
