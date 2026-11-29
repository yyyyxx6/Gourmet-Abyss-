using UnityEngine;
using UnityEngine.UI;

// Lengthens the slanted sides of the supplied art while keeping the top and bottom strokes at source height.
[AddComponentMenu("")]
public sealed class WeaponCardArt : RawImage
{
    public const float SideSlope = .25f;
    private const float BottomSlice = 8f;
    private const float TopSlice = 10f;

    private float sourceHeight;

    public void SetArt(Texture2D art, float nativeHeight)
    {
        sourceHeight = nativeHeight;
        texture = art;
        raycastTarget = false;
        if (art != null)
        {
            Vector2 halfTexel = art.texelSize * .5f;
            uvRect = new Rect(halfTexel, Vector2.one - 2 * halfTexel);
        }
        SetVerticesDirty();
    }

    protected override void OnPopulateMesh(VertexHelper mesh)
    {
        Rect bounds = GetPixelAdjustedRect();
        if (sourceHeight <= BottomSlice + TopSlice || bounds.height <= BottomSlice + TopSlice)
        {
            base.OnPopulateMesh(mesh);
            return;
        }

        mesh.Clear();
        float sourceUpper = sourceHeight - TopSlice;
        float targetUpper = bounds.height - TopSlice;
        AddBand(mesh, bounds, 0, BottomSlice, 0, BottomSlice);
        AddBand(mesh, bounds, BottomSlice, sourceUpper, BottomSlice, targetUpper);
        AddBand(mesh, bounds, sourceUpper, sourceHeight, targetUpper, bounds.height);
    }

    private void AddBand(VertexHelper mesh, Rect bounds, float sourceBottom, float sourceTop, float bottom, float top)
    {
        float bottomOffset = (bottom - sourceBottom) * SideSlope;
        float topOffset = (top - sourceTop) * SideSlope;
        Rect uv = uvRect;
        float uvBottom = uv.yMin + uv.height * sourceBottom / sourceHeight;
        float uvTop = uv.yMin + uv.height * sourceTop / sourceHeight;
        int first = mesh.currentVertCount;
        mesh.AddVert(new Vector3(bounds.xMin + bottomOffset, bounds.yMin + bottom), color, new Vector4(uv.xMin, uvBottom));
        mesh.AddVert(new Vector3(bounds.xMin + topOffset, bounds.yMin + top), color, new Vector4(uv.xMin, uvTop));
        mesh.AddVert(new Vector3(bounds.xMax + topOffset, bounds.yMin + top), color, new Vector4(uv.xMax, uvTop));
        mesh.AddVert(new Vector3(bounds.xMax + bottomOffset, bounds.yMin + bottom), color, new Vector4(uv.xMax, uvBottom));
        mesh.AddTriangle(first, first + 1, first + 2);
        mesh.AddTriangle(first + 2, first + 3, first);
    }
}
