using UnityEngine;

// Ground-space geometry matches the exact damaging sector / slam disk.
public sealed class MeleeRangeEffect : MonoBehaviour
{
    private float age;
    private Mesh mesh;
    private Material material;
    private PlayerMeleeCombat combat;
    private int attackSequence;
    private float builtRadius, builtAngle;
    private Vector3[] vertices;
    public static void Track(PlayerMeleeCombat combat, Material template)
    {
        if (template == null) return;
        var root = new GameObject("Melee Range Effect");
        var effect = root.AddComponent<MeleeRangeEffect>(); effect.combat = combat; effect.attackSequence = combat.AttackSequence;
        effect.material = new Material(template); effect.mesh = new Mesh();
        root.AddComponent<MeshFilter>().sharedMesh = effect.mesh;
        root.AddComponent<MeshRenderer>().sharedMaterial = effect.material;
        effect.UpdateTracked();
    }

    private void UpdateTracked()
    {
        if (combat == null || !combat.IsAttacking || combat.AttackSequence != attackSequence) { Destroy(gameObject); return; }
        transform.SetPositionAndRotation(combat.AttackCenter + Vector3.up * 0.06f, Quaternion.LookRotation(combat.AttackDirection));
        if (vertices == null || !Mathf.Approximately(builtRadius, combat.AttackRadius) || !Mathf.Approximately(builtAngle, combat.AttackAngle))
        {
            const int segments = 36;
            vertices = new Vector3[segments + 2]; var triangles = new int[segments * 3];
            builtRadius = combat.AttackRadius; builtAngle = combat.AttackAngle;
            for (int i = 0; i <= segments; i++)
            {
                float a = (-builtAngle * 0.5f + builtAngle * i / segments) * Mathf.Deg2Rad;
                vertices[i + 1] = new Vector3(Mathf.Sin(a) * builtRadius, 0f, Mathf.Cos(a) * builtRadius);
                if (i < segments) { triangles[i * 3] = 0; triangles[i * 3 + 1] = i + 1; triangles[i * 3 + 2] = i + 2; }
            }
            mesh.Clear(); mesh.vertices = vertices; mesh.triangles = triangles; mesh.RecalculateNormals(); mesh.RecalculateBounds();
        }
        // The pale windup telegraphs the locked direction; only the bright window deals damage.
        float alpha = combat.IsDamageWindow ? 0.4f : combat.IsWindingUp ? 0.09f : 0.03f;
        material.SetColor("_BaseColor", new Color(1f, 0.7f, 0.25f, alpha));
    }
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
        if (combat != null) { UpdateTracked(); return; }
        age += Time.deltaTime;
        material.SetColor("_BaseColor", new Color(1f, 0.7f, 0.25f, 0.45f * (1f - age / 0.2f)));
        if (age >= 0.2f) Destroy(gameObject);
    }
    private void OnDestroy() { if (mesh != null) Destroy(mesh); if (material != null) Destroy(material); }
}
