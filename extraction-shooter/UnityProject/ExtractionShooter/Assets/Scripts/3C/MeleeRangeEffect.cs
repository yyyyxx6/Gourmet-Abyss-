using UnityEngine;

// Ground-space geometry matches the exact damaging sector / slam disk.
public sealed class MeleeRangeEffect : MonoBehaviour
{
    private float age;
    private Mesh mesh;
    private Material material;
    public static void Show(Vector3 center, Vector3 forward, float radius, float angle, Material template)
    {
        if (template == null) return;
        var root = new GameObject("Melee Range Effect");
        root.transform.SetPositionAndRotation(center + Vector3.up * 0.06f, Quaternion.LookRotation(forward));
        var effect = root.AddComponent<MeleeRangeEffect>();
        const int segments = 36;
        var vertices = new Vector3[segments + 2];
        var triangles = new int[segments * 3];
        for (int i = 0; i <= segments; i++)
        {
            float a = (-angle * 0.5f + angle * i / segments) * Mathf.Deg2Rad;
            vertices[i + 1] = new Vector3(Mathf.Sin(a) * radius, 0f, Mathf.Cos(a) * radius);
            if (i < segments) { triangles[i * 3] = 0; triangles[i * 3 + 1] = i + 1; triangles[i * 3 + 2] = i + 2; }
        }
        effect.mesh = new Mesh { vertices = vertices, triangles = triangles };
        effect.mesh.RecalculateNormals();
        root.AddComponent<MeshFilter>().sharedMesh = effect.mesh;
        effect.material = new Material(template);
        root.AddComponent<MeshRenderer>().sharedMaterial = effect.material;
    }
    private void Update()
    {
        age += Time.deltaTime;
        material.SetColor("_BaseColor", new Color(1f, 0.7f, 0.25f, 0.45f * (1f - age / 0.2f)));
        if (age >= 0.2f) Destroy(gameObject);
    }
    private void OnDestroy() { if (mesh != null) Destroy(mesh); if (material != null) Destroy(material); }
}
