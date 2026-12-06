using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Reflection;
using Game.Modules;
using GourmetAbyss.CameraSystem;
using Newtonsoft.Json;
using UnityEditor;
using UnityEngine;
using UnityEngine.EventSystems;

// Focused regressions for rows 3-8 of the combat 3C bug list.
public static class CombatBugRegression
{
    public const string Output = "Tools/BugRegression/2026-12-06";
    const string Mines = "Assets/Environment/Vegetation/Prototype/Prefabs/caijiwu/";
    static readonly string[] GatherablePaths = {
        Mines + "Mine_lv1_S.prefab", Mines + "Mine_lv1_M.prefab", Mines + "Mine_lv1_L.prefab",
        "Assets/Prefabas/Plants/P_Pumkin.prefab", "Assets/Prefabas/Plants/P_Pumkin_M.prefab", "Assets/Prefabas/Plants/P_Pumkin_L.prefab"
    };
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    static readonly List<object> results = new List<object>();
    static int failed;
    static void Check(string name, bool condition, string detail = "")
    {
        results.Add(new { name, passed = condition, detail });
        if (!condition) failed++;
    }
    static void Save(string name)
    {
        Directory.CreateDirectory(Output);
        File.WriteAllText(Output + "/" + name + ".json", JsonConvert.SerializeObject(new
        { time = DateTimeOffset.Now.ToString("o"), checks = results.Count, failed, results }, Formatting.Indented));
        Debug.Log($"COMBAT_BUG_REGRESSION {name}: {results.Count - failed}/{results.Count}");
    }
    static void Set(object obj, string name, object value) => obj.GetType().GetField(name, Flags).SetValue(obj, value);
    static void Invoke(object obj, string name) => obj.GetType().GetMethod(name, Flags).Invoke(obj, null);
    static void Claim<T>(T value) where T : Game.Core.MonoSingleton<T>
        => typeof(Game.Core.MonoSingleton<T>).GetField("<Instance>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, value);

    [MenuItem("Tools/Player 2D/Bug list/1 - Configure gatherable contacts")]
    public static void ConfigureGatherables()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play first.");
        var changed = new List<string>();
        foreach (string path in GatherablePaths)
        {
            var root = PrefabUtility.LoadPrefabContents(path);
            try
            {
                var sprite = root.GetComponentInChildren<SpriteRenderer>(true);
                var facing = sprite.GetComponentInParent<CameraFacingVisual>();
                if (facing == null) throw new InvalidOperationException(path + ": missing visual branch");
                var anchor = facing.GetComponent<GroundedSpriteVisual>();
                if (anchor == null) anchor = facing.gameObject.AddComponent<GroundedSpriteVisual>();
                anchor.visual = sprite; anchor.contact = root.transform;
                anchor.normalizedContact = new Vector2(0.5f, 0);
                anchor.Refresh();
                PrefabUtility.SaveAsPrefabAsset(root, path);
                changed.Add(path);
            }
            finally { PrefabUtility.UnloadPrefabContents(root); }
        }
        Directory.CreateDirectory(Output);
        File.WriteAllText(Output + "/configured-gatherables.json", JsonConvert.SerializeObject(changed, Formatting.Indented));
    }

    [MenuItem("Tools/Player 2D/Bug list/2 - Edit regressions")]
    public static void RunEditor()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play first.");
        results.Clear(); failed = 0;
        var preview = UnityEditor.SceneManagement.EditorSceneManager.NewPreviewScene();
        var root = new GameObject("Bug regression preview");
        UnityEngine.SceneManagement.SceneManager.MoveGameObjectToScene(root, preview);
        try
        {
            var cam = new GameObject("Aim projection").AddComponent<Camera>(); cam.transform.SetParent(root.transform);
            cam.transform.rotation = Quaternion.Euler(45, 0, 0); cam.transform.position = -cam.transform.forward * 25;
            cam.fieldOfView = 40; cam.aspect = 16f / 9;
            foreach (bool perspective in new[] { false, true })
            {
                cam.orthographic = !perspective; cam.orthographicSize = 10;
                foreach (Vector3 point in new[] { new Vector3(3, .22f, 4), new Vector3(-2, .22f, -3), new Vector3(.1f, .22f, -.1f) })
                {
                    bool ok = CameraAimUtility.TryResolveGround(cam, cam.WorldToScreenPoint(point), point.y, out var aim);
                    Check("Pointer ground projection " + perspective + " " + point, ok && Vector3.Distance(aim, point) < .001f);
                }
            }
            Check("Missing camera returns no aim", !CameraAimUtility.TryResolveGround(null, Vector2.zero, 0, out _));
            var player = new GameObject("Player sorting"); player.transform.SetParent(root.transform);
            var frame = player.AddComponent<PlayerFrameVisual>(); frame.spriteRenderer = player.AddComponent<SpriteRenderer>();
            var tree = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(
                "Assets/Environment/Vegetation/Prototype/Prefabs/Prefab tree 1.prefab"), root.transform);
            var sort = tree.GetComponentInChildren<PlanarSprite>(true); sort.xzGround = true; sort.useWorldAxesWhenUnbound = true;
            foreach (float z in new[] { -20f, 0f, 20f, 100f })
            {
                tree.transform.position = new Vector3(0, 0, z); sort.Refresh();
                player.transform.position = new Vector3(0, 0, z + .5f); Invoke(frame, "LateUpdate");
                Check("Player behind tree at Z=" + z, frame.spriteRenderer.sortingOrder < sort.visual.sortingOrder);
                player.transform.position = new Vector3(0, 0, z - .5f); Invoke(frame, "LateUpdate");
                Check("Player in front of tree at Z=" + z, frame.spriteRenderer.sortingOrder > sort.visual.sortingOrder);
            }
            var editorPlayer = new GameObject("Editor player contact"); editorPlayer.transform.SetParent(root.transform);
            editorPlayer.AddComponent<TopDownController>();
            var visualNode = new GameObject("Sprite contact"); visualNode.transform.SetParent(editorPlayer.transform, false);
            var editorAnchor = visualNode.AddComponent<PlayerSpriteAnchor>();
            var editorArt = new GameObject("Art"); editorArt.transform.SetParent(visualNode.transform, false);
            editorAnchor.spriteRenderer = editorArt.AddComponent<SpriteRenderer>();
            editorAnchor.spriteRenderer.sprite = AssetDatabase.LoadAssetAtPath<PlayerFrameSet>("Assets/Modules/Player2D/LittleDevilFrames.asset").idleFront[0];
            foreach (float z in new[] { -20f, 0f, 20f, 100f })
            {
                editorPlayer.transform.position = Vector3.forward * z; editorAnchor.ApplyAlignment();
                Check("Editor player uses same foot depth at Z=" + z, editorAnchor.spriteRenderer.sortingOrder == PlanarSprite.WorldXZOrder(editorPlayer.transform.position));
            }
            foreach (string path in GatherablePaths)
            {
                string name = Path.GetFileNameWithoutExtension(path);
                var mine = UnityEngine.Object.Instantiate(AssetDatabase.LoadAssetAtPath<GameObject>(path), root.transform);
                var anchor = mine.GetComponentInChildren<GroundedSpriteVisual>(true);
                Check(name + " has contact binding", anchor != null);
                if (anchor == null) continue;
                foreach (float scale in new[] { .5f, 1f, 1.9137f }) foreach (float angle in new[] { 35f, 45f, 60f })
                {
                    mine.transform.position = new Vector3(5, .217142f, 9); mine.transform.localScale = Vector3.one * scale;
                    anchor.transform.rotation = Quaternion.Euler(angle, 0, 0); anchor.Refresh();
                    Sprite sprite = anchor.visual.sprite;
                    Vector2 pixel = Vector2.Scale(sprite.rect.size, anchor.normalizedContact) - sprite.pivot;
                    Vector3 contact = anchor.visual.transform.TransformPoint(new Vector3(pixel.x, pixel.y, 0) / sprite.pixelsPerUnit);
                    Check(name + " contact scale=" + scale + " camera=" + angle, Vector3.Distance(contact, mine.transform.position) < .001f);
                }
                UnityEngine.Object.DestroyImmediate(mine);
            }
            PlayerMeleeContactAcceptance.Run();
            Check("Existing 11 contact geometry checks", File.ReadAllText("Library/PlayerMeleeContactAcceptance/geometry.txt").StartsWith("PASS"));
        }
        catch (Exception ex) { Check("Unexpected exception", false, ex.ToString()); }
        finally { UnityEditor.SceneManagement.EditorSceneManager.ClosePreviewScene(preview); Save("edit-results"); }
    }

    [MenuItem("Tools/Player 2D/Bug list/3 - Play regressions")]
    public static void RunRuntime()
    {
        if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play first.");
        results.Clear(); failed = 0;
        var oldStats = WeaponStatsManager.Instance; var oldValues = BattleValManager.Instance;
        var oldState = PlayerStateManager.instance; var oldEvents = EventSystem.current;
        var root = new GameObject("Isolated bug regressions"); root.transform.position = new Vector3(20000, 0, 20000);
        try
        {
            var so = new GameObject("Inactive stats"); so.transform.SetParent(root.transform, false); so.SetActive(false);
            var stats = so.AddComponent<WeaponStatsManager>(); Claim(stats);
            stats.meleeDuration1 = .4f; stats.meleeHitFraction1 = .45f; stats.meleeLungeDistance1 = 0;
            stats.meleeDuration2 = .4f; stats.meleeLungeDistance2 = 0;
            var vo = new GameObject("Inactive values"); vo.transform.SetParent(root.transform, false); vo.SetActive(false);
            var values = vo.AddComponent<BattleValManager>(); Claim(values); Set(values, "primaryAmmoCurrent", 100); Set(values, "primaryReserveAmmoCurrent", 100);
            PlayerStateManager.instance = null; EventSystem.current = null;
            var po = new GameObject("Test player"); po.SetActive(false); po.transform.SetParent(root.transform, false);
            var controller = po.AddComponent<TopDownController>(); Set(controller, "mainCamera", Camera.main);
            var melee = po.AddComponent<PlayerMeleeCombat>(); var body = po.GetComponent<Rigidbody>(); body.isKinematic = true;
            var capsule = po.AddComponent<CapsuleCollider>(); capsule.center = Vector3.up * .8f; capsule.height = 1.6f; capsule.radius = .3f;
            po.SetActive(true);
            void ClearPause() { foreach (var p in root.GetComponentsInChildren<CombatHitPause>(true)) UnityEngine.Object.DestroyImmediate(p); }
            Check("Initial swing starts", melee.TryStartAttack(0, Vector3.forward));
            melee.Tick(false, false, .21f); melee.Tick(true, false, .01f); // A short click before the 65% queue threshold.
            melee.Tick(false, false, .05f); melee.Tick(false, false, .2f);
            Check("Short pre-window click chains once", melee.AttackSequence == 2 && melee.ComboStep == 1);
            melee.Cancel(); melee.TryStartAttack(0, Vector3.forward); int sequence = melee.AttackSequence;
            melee.Tick(false, false, .28f); CombatHitPause.Play(po, .05f); melee.Tick(true, false, 0);
            Check("Hit pause keeps attack frozen", melee.AttackSequence == sequence);
            ClearPause(); melee.Tick(false, false, .2f);
            Check("Click during hit pause survives release", melee.AttackSequence == sequence + 1);
            melee.Cancel(); melee.TryStartAttack(0, Vector3.forward); sequence = melee.AttackSequence;
            melee.Tick(true, false, .01f); Set(melee, "bufferedUntil", Time.unscaledTime - 1);
            melee.Tick(false, false, .5f);
            Check("Expired early click does not fire later", melee.AttackSequence == sequence && !melee.IsAttacking);
            melee.Cancel(); controller.canPlayerMove = false;
            Check("UI/movement lock rejects attack", !melee.TryStartAttack(0, Vector3.forward));
            controller.canPlayerMove = true;
            var wall = new GameObject("Solid wall within the full lunge");
            wall.transform.SetParent(root.transform, false);
            wall.transform.localPosition = new Vector3(0, .8f, .8f);
            wall.AddComponent<BoxCollider>().size = new Vector3(3, 2, .2f);
            body.isKinematic = false;
            body.useGravity = false;
            stats.meleeLungeDistance1 = .5f;
            wall.SetActive(false);
            Physics.SyncTransforms();
            Check("Empty ground still allows attack start", melee.TryStartAttack(0, Vector3.forward));
            melee.AdvanceLunge(body, .02f);
            Check("Empty swing never starts planar movement", Mathf.Abs(body.velocity.z) < .0001f, body.velocity.ToString());
            melee.Tick(false, false, .5f);
            Check("Empty swing completes", !melee.IsAttacking);

            var target = new GameObject("Melee lunge target");
            target.transform.SetParent(root.transform, false);
            target.transform.localPosition = Vector3.back;
            var hurtbox = target.AddComponent<BoxCollider>();
            hurtbox.isTrigger = true;
            hurtbox.center = Vector3.up * .65f;
            hurtbox.size = new Vector3(.2f, 1.25f, .2f);
            target.AddComponent<EnemyHealth>();
            Physics.SyncTransforms();
            Check("Target behind the player still allows attack start", melee.TryStartAttack(0, Vector3.forward));
            melee.AdvanceLunge(body, .02f);
            Check("Target outside the attack sector never starts a lunge", Mathf.Abs(body.velocity.z) < .0001f);
            melee.Cancel();

            target.transform.localPosition = Vector3.forward * .65f;
            wall.SetActive(true);
            Physics.SyncTransforms();
            Check("Wall is beyond the first step but inside the planned lunge",
                body.SweepTest(Vector3.forward, out var wallHit, .5f, QueryTriggerInteraction.Ignore) && wallHit.distance > .1f);
            Check("Short clearance still allows attack start", melee.TryStartAttack(0, Vector3.forward));
            melee.AdvanceLunge(body, .02f);
            Check("Short clearance never starts planar movement", Mathf.Abs(body.velocity.z) < .0001f, body.velocity.ToString());
            melee.Tick(false, false, .5f);
            Check("Swing completes with lunge blocked", !melee.IsAttacking);
            melee.Cancel();
            ClearPause();
            body.velocity = Vector3.zero;
            wall.SetActive(false);
            target.transform.localPosition = Vector3.forward * 2.55f;
            Physics.SyncTransforms();
            Check("Open path with a target in lunge reach allows attack start", melee.TryStartAttack(0, Vector3.forward));
            melee.AdvanceLunge(body, .02f);
            Check("Reachable target still starts the configured lunge", body.velocity.z > .1f);
            melee.Cancel();
            body.velocity = Vector3.zero;
            stats.meleeLungeDistance1 = 0;
            UnityEngine.Object.DestroyImmediate(wall);
            UnityEngine.Object.DestroyImmediate(target);
            var floor = new GameObject("Offset floor"); floor.transform.SetParent(root.transform, false); floor.layer = LayerMask.NameToLayer("Floor");
            floor.transform.localPosition = Vector3.down * .5f; floor.AddComponent<BoxCollider>().size = new Vector3(10, 1, 10);
            var gather = new GameObject("Gatherable at elevated spawn marker"); gather.transform.SetParent(root.transform, false); gather.transform.localPosition = Vector3.up * 1.17f;
            Physics.SyncTransforms(); Check("Gatherable finds floor", MonsterSpawner.GroundGatherable(gather.transform));
            Check("Gatherable root lands on floor", Mathf.Abs(gather.transform.position.y) < .001f);
            gather.transform.localPosition = Vector3.right * 30 + Vector3.up * 3; Physics.SyncTransforms();
            Check("Missing floor leaves authored position", !MonsterSpawner.GroundGatherable(gather.transform) && gather.transform.localPosition.y == 3);
        }
        catch (Exception ex) { Check("Unexpected exception", false, ex.ToString()); }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root); Claim(oldStats); Claim(oldValues);
            PlayerStateManager.instance = oldState; EventSystem.current = oldEvents;
        }
        try { PlayerMeleeContactAcceptance.RunRuntime(); Check("Existing 12 runtime contact checks", File.ReadAllText("Library/PlayerMeleeContactAcceptance/runtime.txt").StartsWith("PASS")); }
        catch (Exception ex) { Check("Existing runtime contact regressions", false, ex.ToString()); }
        Save("play-results");
    }

    public static void CaptureCamera(Camera camera, string file)
    {
        Directory.CreateDirectory(Output);
        var rt = RenderTexture.GetTemporary(1280, 720, 24);
        var old = camera.targetTexture; var active = RenderTexture.active;
        try
        {
            camera.targetTexture = rt; camera.Render(); RenderTexture.active = rt;
            var texture = new Texture2D(1280, 720, TextureFormat.RGB24, false);
            texture.ReadPixels(new Rect(0, 0, 1280, 720), 0, 0); texture.Apply();
            File.WriteAllBytes(Output + "/" + file + ".png", texture.EncodeToPNG());
            UnityEngine.Object.DestroyImmediate(texture);
        }
        finally { camera.targetTexture = old; RenderTexture.active = active; RenderTexture.ReleaseTemporary(rt); }
    }

    [MenuItem("Tools/Player 2D/Bug list/4 - Brush workflow regressions")]
    public static void RunBrush()
    {
        if (EditorApplication.isPlaying) throw new InvalidOperationException("Stop Play first.");
        if (string.IsNullOrEmpty(UnityEngine.SceneManagement.SceneManager.GetActiveScene().path))
            throw new InvalidOperationException("Open a saved scene before the additive brush fixtures.");
        results.Clear(); failed = 0;
        foreach (string method in new[] { "PlacementKeepsPrefabAndArtwork", "WholeStrokeUndoRedo", "EraseIsScopedAndUndoable",
            "SpacingAcrossStrokes", "SamplingIndependentOfEvents", "PaletteAndValidation", "ModuleCoordinatesAndPresetCopy",
            "SaveReopenRetainsOwnership", "WorkspaceBuildIsolation" })
        {
            try { typeof(Game.Modules.Editor.DecorationBrushAcceptance).GetMethod(method).Invoke(null, null); Check(method, true); }
            catch (Exception ex) { Check(method, false, (ex.InnerException ?? ex).ToString()); }
        }
        Save("brush-results");
    }
}
