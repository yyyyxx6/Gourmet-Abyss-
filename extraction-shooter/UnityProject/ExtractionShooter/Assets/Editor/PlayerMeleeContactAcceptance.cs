using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class PlayerMeleeContactAcceptance
{
    const string Output = "Library/PlayerMeleeContactAcceptance";
    static int checks;
    const BindingFlags Flags = BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public;
    static void Check(bool condition, string reason) { checks++; if (!condition) throw new Exception(reason); }
    static void Set(object obj, string name, object value) => obj.GetType().GetField(name, Flags).SetValue(obj, value);
    static float Health(EnemyHealth enemy) => (float)typeof(EnemyHealth).GetField("currentHealth", Flags).GetValue(enemy);
    static void Claim<T>(T value) where T : Game.Core.MonoSingleton<T>
        => typeof(Game.Core.MonoSingleton<T>).GetField("<Instance>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, value);

    [MenuItem("Tools/Player 2D/验证近战碰撞体接触")]
    public static void Run()
    {
        checks = 0; Directory.CreateDirectory(Output);
        Scene scene = EditorSceneManager.NewPreviewScene();
        var target = new GameObject("Contact geometry"); SceneManager.MoveGameObjectToScene(target, scene);
        var collider = target.AddComponent<BoxCollider>(); collider.size = new Vector3(1, 2, 1);
        try
        {
            target.transform.position = new Vector3(0, 0, 2.5f); Physics.SyncTransforms();
            Check(!PlayerMeleeCombat.InSector(target.transform.position, Vector3.forward, 2.2f, 120), "root remains outside nominal radius");
            Check(PlayerMeleeCombat.TryContact(collider, Vector3.zero, Vector3.forward, 2.2f, 120, 0.8f, out var contact), "body overlapping radius is hittable");
            Check(PlayerMeleeCombat.InSector(contact, Vector3.forward, 2.2f, 120), "reported contact is inside the visible sector");
            target.transform.position = new Vector3(0, 0, 3.2f); Physics.SyncTransforms();
            Check(!PlayerMeleeCombat.TryContact(collider, Vector3.zero, Vector3.forward, 2.2f, 120, 0.8f, out _), "fully outside body is not hit");
            target.transform.position = new Vector3(0, 0, -2); Physics.SyncTransforms();
            Check(!PlayerMeleeCombat.TryContact(collider, Vector3.zero, Vector3.forward, 2.2f, 120, 0.8f, out _), "enemy behind the player is not hit");
            target.transform.position = new Vector3(1.93f, 0, 0.517f); collider.size = new Vector3(0.8f, 2, 0.8f); Physics.SyncTransforms();
            Check(!PlayerMeleeCombat.InSector(collider.ClosestPoint(new Vector3(0, 0.8f, 0)), Vector3.forward, 2.2f, 120), "nearest point alone misses an angular-edge overlap");
            Check(PlayerMeleeCombat.TryContact(collider, Vector3.zero, Vector3.forward, 2.2f, 120, 0.8f, out contact), "radial boundary catches angular-edge overlap");
            Check(PlayerMeleeCombat.InSector(contact, Vector3.forward, 2.201f, 120.1f), "angular-edge contact lies on sector boundary");
            target.transform.position = new Vector3(0, 0, 3.3f); collider.size = new Vector3(1, 2, 0.8f); Physics.SyncTransforms();
            Check(PlayerMeleeCombat.TryContact(collider, Vector3.forward * 1.5f, Vector3.forward, 1.5f, 360, 0.8f, out _), "slam hits body overlap beyond target pivot");
            target.transform.position = Vector3.forward * 4; Physics.SyncTransforms();
            Check(!PlayerMeleeCombat.TryContact(collider, Vector3.forward * 1.5f, Vector3.forward, 1.5f, 360, 0.8f, out _), "slam rejects body wholly beyond disk");
            collider.enabled = false;
            Check(!PlayerMeleeCombat.TryContact(collider, Vector3.zero, Vector3.forward, 5, 360, 0.8f, out _), "disabled hurtbox ignored");
            File.WriteAllText(Output + "/geometry.txt", $"PASS: {checks} geometry checks\n");
            Debug.Log($"PLAYER_MELEE_CONTACT_GEOMETRY_PASS: {checks}");
        }
        catch (Exception e) { File.WriteAllText(Output + "/geometry.txt", "FAIL: " + e); throw; }
        finally { EditorSceneManager.ClosePreviewScene(scene); }
    }

    public static void RunRuntime()
    {
        if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play first.");
        checks = 0; Directory.CreateDirectory(Output);
        var originalStats = WeaponStatsManager.Instance; var originalValues = BattleValManager.Instance;
        var originalState = PlayerStateManager.instance;
        var root = new GameObject("Isolated melee acceptance"); root.transform.position = new Vector3(10000, 0, 10000);
        try
        {
            var so = new GameObject("Inactive test stats"); so.transform.SetParent(root.transform, false); so.SetActive(false);
            var stats = so.AddComponent<WeaponStatsManager>(); Claim(stats);
            stats.meleeDuration1 = 0.4f; stats.meleeHitFraction1 = 0.45f; stats.meleeLungeDistance1 = 0f;
            var vo = new GameObject("Inactive test values"); vo.transform.SetParent(root.transform, false); vo.SetActive(false);
            var values = vo.AddComponent<BattleValManager>(); Claim(values); Set(values, "primaryAmmoCurrent", 100); Set(values, "primaryReserveAmmoCurrent", 100);
            PlayerStateManager.instance = null;
            var po = new GameObject("Test player"); po.SetActive(false); po.transform.SetParent(root.transform, false);
            var controller = po.AddComponent<TopDownController>(); Set(controller, "mainCamera", Camera.main);
            var melee = po.AddComponent<PlayerMeleeCombat>(); po.GetComponent<Rigidbody>().isKinematic = true; po.SetActive(true);
            EnemyHealth Target(string name, Vector3 position, Vector3 size)
            {
                var go = new GameObject(name); go.transform.SetParent(root.transform, false); go.transform.localPosition = position;
                var c = go.AddComponent<BoxCollider>(); c.size = size; c.center = Vector3.up * 0.8f;
                return go.AddComponent<EnemyHealth>();
            }
            void ClearPause()
            { foreach (var p in root.GetComponentsInChildren<CombatHitPause>(true)) UnityEngine.Object.DestroyImmediate(p); }
            var edge = Target("Body at radius edge", Vector3.forward * 2.5f, new Vector3(1, 1.6f, 1));
            var extra = new GameObject("Second hurtbox"); extra.transform.SetParent(edge.transform, false); extra.AddComponent<BoxCollider>();
            var behind = Target("Behind", Vector3.back * 2, Vector3.one);
            var upper = Target("Other floor", Vector3.up * 4 + Vector3.forward, Vector3.one);
            Physics.SyncTransforms();
            Check(melee.TryStartAttack(0, Vector3.forward), "first contact swing starts");
            melee.Tick(false, false, 0.18f);
            Check(Health(edge) == 90, "root outside radius takes body-contact damage");
            Check(Health(behind) == 100, "behind target stays unhurt");
            Check(Health(upper) == 100, "other floor stays unhurt");
            ClearPause(); melee.Tick(false, false, 0.03f);
            Check(Health(edge) == 90, "multiple colliders and repeated active samples deal damage once");
            ClearPause(); melee.Cancel(); edge.transform.localPosition = Vector3.right * 8; Physics.SyncTransforms();
            var entering = Target("Entering during active frames", Vector3.forward * 4, Vector3.one); Physics.SyncTransforms();
            Check(melee.TryStartAttack(0, Vector3.forward), "second swing starts");
            melee.Tick(false, false, 0.18f); Check(Health(entering) == 100, "out-of-range target misses the initial sample");
            entering.transform.localPosition = Vector3.forward * 2.3f; Physics.SyncTransforms(); melee.Tick(false, false, 0.04f);
            Check(Health(entering) == 90, "target entering during active window is hit");
            ClearPause(); melee.Cancel(); entering.transform.localPosition = Vector3.right * 8; Physics.SyncTransforms();
            var late = Target("Entering after active frames", Vector3.forward * 4, Vector3.one); Physics.SyncTransforms();
            melee.TryStartAttack(0, Vector3.forward); melee.Tick(false, false, 0.18f); melee.Tick(false, false, 0.11f);
            late.transform.localPosition = Vector3.forward; Physics.SyncTransforms(); melee.Tick(false, false, 0.02f);
            Check(Health(late) == 100, "late recovery frames cannot deal damage");
            ClearPause(); melee.Cancel(); late.transform.localPosition = Vector3.right * 8;
            var wallTarget = Target("Target behind wall", Vector3.forward * 1.8f, Vector3.one);
            var wall = new GameObject("Blocking terrain"); wall.transform.SetParent(root.transform, false); wall.transform.localPosition = new Vector3(0, 0.8f, 0.8f);
            wall.layer = LayerMask.NameToLayer("Mountain"); var wc = wall.AddComponent<BoxCollider>(); wc.size = new Vector3(2, 2, 0.2f);
            melee.obstacleLayers = LayerMask.GetMask("Mountain"); Physics.SyncTransforms(); melee.TryStartAttack(0, Vector3.forward); melee.Tick(false, false, 0.18f);
            Check(Health(wallTarget) == 100, "body-based contact still respects walls");
            melee.Cancel(); UnityEngine.Object.DestroyImmediate(wall); wallTarget.transform.localPosition = Vector3.right * 8;
            var slow = Target("Slow frame target", Vector3.forward, Vector3.one); Physics.SyncTransforms();
            melee.TryStartAttack(0, Vector3.forward); melee.Tick(false, false, 0.5f);
            Check(Health(slow) == 90, "a frame crossing the whole active window still resolves once");
            ClearPause(); melee.Cancel(); slow.transform.localPosition = Vector3.right * 8;
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabas/Enemy/EnemtMush2D.prefab");
            var monster = UnityEngine.Object.Instantiate(prefab, root.transform);
            monster.transform.localPosition = Vector3.forward * 2.7f;
            var ai = monster.GetComponent<EnemyAI>(); if (ai != null) ai.enabled = false;
            var monsterHealth = monster.GetComponent<EnemyHealth>(); float before = Health(monsterHealth);
            Physics.SyncTransforms(); melee.TryStartAttack(0, Vector3.forward); melee.Tick(false, false, 0.18f);
            Check(Health(monsterHealth) == before - 10f, "production mushroom hurtbox is hit even with pivot beyond range");
            File.WriteAllText(Output + "/runtime.txt", $"PASS: {checks} runtime checks\n");
            Debug.Log($"PLAYER_MELEE_CONTACT_RUNTIME_PASS: {checks}");
        }
        catch (Exception e) { File.WriteAllText(Output + "/runtime.txt", "FAIL: " + e); throw; }
        finally
        {
            UnityEngine.Object.DestroyImmediate(root);
            Claim(originalStats); Claim(originalValues); PlayerStateManager.instance = originalState;
        }
    }
}
