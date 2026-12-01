using System;
using System.IO;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

public static class PlayerSpriteAnchorAcceptance
{
    const string Source = "Assets/NewVersion/character/小恶魔动画合集";
    const string Prefab = "Assets/Prefabas/SceneItem/Player.prefab";

    [MenuItem("Tools/Player 2D/Verify Centered Sprite Alignment")]
    public static void Run()
    {
        int checks = 0;
        var scene = EditorSceneManager.NewPreviewScene();
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(Prefab);
            var player = (GameObject)PrefabUtility.InstantiatePrefab(prefab, scene);
            player.transform.SetPositionAndRotation(new Vector3(3f, 1f, -2f), Quaternion.Euler(0, 127, 0));
            var visual = player.GetComponent<PlayerFrameVisual>();
            var renderer = visual.spriteRenderer;
            var anchor = renderer.GetComponentInParent<PlayerSpriteAnchor>();
            if (anchor == null || anchor.spriteRenderer != renderer || renderer.transform.parent != anchor.transform ||
                anchor.transform.parent != player.transform.Find("VisualRoot2D"))
                throw new Exception("Expected VisualRoot2D/SpriteAnchor/Sprite hierarchy.");
            Vector3 scale = renderer.transform.localScale;
            Transform billboard = anchor.transform.parent;
            billboard.rotation = Quaternion.Euler(45, 17, 0);
            Vector3 rootPosition = player.transform.position;
            Quaternion rootRotation = player.transform.rotation;
            Vector3 rootScale = player.transform.localScale;
            foreach (string path in Directory.GetFiles(Source, "*.png", SearchOption.AllDirectories))
            {
                var sprite = AssetDatabase.LoadAssetAtPath<Sprite>(path.Replace('\\', '/'));
                if (sprite == null || (sprite.pivot - sprite.rect.size * 0.5f).sqrMagnitude > 0.0001f)
                    throw new Exception("Non-centered or missing Sprite: " + path + (sprite == null ? " (missing)" :
                        " pivot=" + sprite.pivot + " rect=" + sprite.rect));
                renderer.sprite = sprite;
                renderer.transform.localScale = scale * visual.frames.CanvasScale(sprite);
                foreach (bool flip in new[] { false, true })
                {
                    renderer.flipX = flip;
                    anchor.ApplyAlignment();
                    Vector2 point = Vector2.Scale(sprite.rect.size, anchor.normalizedAnchor) - sprite.pivot;
                    if (flip) point.x = -point.x;
                    Vector3 world = renderer.transform.TransformPoint(new Vector3(point.x, point.y, 0) / sprite.pixelsPerUnit);
                    if (Vector3.Distance(world, billboard.position) > 0.00001f)
                        throw new Exception("Canvas contact moved from the physical root: " + path);
                    // Compare all canvas corners with the former custom-pivot geometry, including mirrored artwork.
                    foreach (Vector2 corner in new[] { Vector2.zero, new Vector2(0, 1), Vector2.right, Vector2.one })
                    {
                        Vector2 centered = Vector2.Scale(sprite.rect.size, corner) - sprite.pivot;
                        Vector2 legacy = Vector2.Scale(sprite.rect.size, corner - anchor.normalizedAnchor);
                        if (flip) { centered.x = -centered.x; legacy.x = -legacy.x; }
                        Vector3 actual = renderer.transform.TransformPoint(new Vector3(centered.x, centered.y, 0) / sprite.pixelsPerUnit);
                        Vector3 expected = billboard.TransformPoint(Vector3.Scale(new Vector3(legacy.x, legacy.y, 0) / sprite.pixelsPerUnit,
                            renderer.transform.localScale));
                        if (Vector3.Distance(actual, expected) > 0.00001f)
                            throw new Exception("Frame geometry changed during node migration: " + path);
                        checks++;
                    }
                }
            }
            // Changing the node's configurable contact point and mirroring must also retain the root.
            anchor.normalizedAnchor = new Vector2(0.37f, 0.13f);
            renderer.flipX = true; renderer.flipY = true;
            renderer.transform.localRotation = Quaternion.Euler(0, 0, 13);
            anchor.transform.localRotation = Quaternion.Euler(0, 0, -8);
            anchor.transform.localScale = new Vector3(1.1f, 0.9f, 1);
            anchor.ApplyAlignment();
            Vector2 custom = (Vector2.Scale(renderer.sprite.rect.size, anchor.normalizedAnchor) - renderer.sprite.pivot)
                / renderer.sprite.pixelsPerUnit;
            Vector3 customWorld = renderer.transform.TransformPoint(new Vector3(-custom.x, -custom.y));
            if (Vector3.Distance(customWorld, billboard.position) > 0.00001f || player.transform.position != rootPosition ||
                player.transform.rotation != rootRotation || player.transform.localScale != rootScale)
                throw new Exception("Adjusting the anchor moved the physical player or failed to align.");
            checks++;
            Directory.CreateDirectory("Library/CharacterAnchorEvidence");
            File.WriteAllText("Library/CharacterAnchorEvidence/acceptance.txt", "PASS: " + checks +
                " geometry/contact checks; all source Sprites centered; physical root unchanged.\n");
            Debug.Log("PLAYER_SPRITE_ANCHOR_ACCEPTANCE_PASS: " + checks);
        }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }
}
