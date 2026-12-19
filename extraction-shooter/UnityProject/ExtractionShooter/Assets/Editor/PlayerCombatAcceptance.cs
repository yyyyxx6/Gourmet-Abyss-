using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class PlayerCombatAcceptance
{
    private const string Key = "GourmetAbyss.PlayerCombatAcceptance";
    private const string MeleeBuffKey = "GourmetAbyss.PlayerCombatAcceptance.MeleeBuffs";
    private const string ReviewSceneCount = MeleeBuffKey + ".SceneCount";
    private const string ReviewMenu = "Tools/Player 2D/运行近战 Buff 回归 (54)";
    private static int assertions;
    [InitializeOnLoadMethod]
    private static void Resume()
    {
        if (SessionState.GetBool(Key, false)) EditorApplication.update += OnUpdate;
        if (SessionState.GetInt(ReviewSceneCount, 0) > 0) EditorApplication.playModeStateChanged += RestoreReviewScenes;
    }

    // Run without -quit: exits after the actual Play Mode assertions.
    public static void Begin()
    {
        EditorSceneManager.NewScene(NewSceneSetup.EmptyScene, NewSceneMode.Single);
        SessionState.SetBool(Key, true);
        EditorApplication.update += OnUpdate;
        EditorApplication.isPlaying = true;
    }

    [MenuItem(ReviewMenu, true)]
    private static bool CanRunMeleeBuffs()
        => !EditorApplication.isPlayingOrWillChangePlaymode && !EditorApplication.isCompiling;

    [MenuItem(ReviewMenu)]
    public static void BeginMeleeBuffs()
    {
        if (!Application.isBatchMode)
        {
            for (int i = 0; i < SceneManager.sceneCount; i++)
            {
                if (!SceneManager.GetSceneAt(i).isDirty) continue;
                Debug.LogWarning("当前场景有未保存的改动。请保存场景，再运行近战 Buff 回归。");
                return;
            }

            var scenes = EditorSceneManager.GetSceneManagerSetup();
            SessionState.SetInt(ReviewSceneCount, scenes.Length);
            for (int i = 0; i < scenes.Length; i++)
            {
                SessionState.SetString(ReviewSceneCount + ".Path" + i, scenes[i].path);
                SessionState.SetBool(ReviewSceneCount + ".Loaded" + i, scenes[i].isLoaded);
                SessionState.SetBool(ReviewSceneCount + ".Active" + i, scenes[i].isActive);
            }
            EditorApplication.playModeStateChanged += RestoreReviewScenes;
        }
        SessionState.SetBool(MeleeBuffKey, true);
        Begin();
    }

    private static void RestoreReviewScenes(PlayModeStateChange change)
    {
        if (change != PlayModeStateChange.EnteredEditMode) return;
        EditorApplication.playModeStateChanged -= RestoreReviewScenes;
        int count = SessionState.GetInt(ReviewSceneCount, 0);
        SessionState.EraseInt(ReviewSceneCount);
        var scenes = new SceneSetup[count];
        for (int i = 0; i < count; i++)
        {
            string pathKey = ReviewSceneCount + ".Path" + i;
            string loadedKey = ReviewSceneCount + ".Loaded" + i;
            string activeKey = ReviewSceneCount + ".Active" + i;
            scenes[i] = new SceneSetup
            {
                path = SessionState.GetString(pathKey, ""),
                isLoaded = SessionState.GetBool(loadedKey, false),
                isActive = SessionState.GetBool(activeKey, false)
            };
            SessionState.EraseString(pathKey);
            SessionState.EraseBool(loadedKey);
            SessionState.EraseBool(activeKey);
        }
        if (count > 0 && Array.TrueForAll(scenes, scene => !string.IsNullOrEmpty(scene.path)))
            EditorApplication.delayCall += () => EditorSceneManager.RestoreSceneManagerSetup(scenes);
    }

    private static void OnUpdate()
    {
        if (!EditorApplication.isPlaying || EditorApplication.isCompiling) return;
        EditorApplication.update -= OnUpdate;
        SessionState.SetBool(Key, false);
        bool meleeBuffs = SessionState.GetBool(MeleeBuffKey, false);
        SessionState.SetBool(MeleeBuffKey, false);
        string resultPath = meleeBuffs ? "Library/MeleeBuff54-acceptance.txt" : "Library/PlayerCombat-acceptance.txt";
        try
        {
            if (meleeBuffs)
                assertions = PlayerMeleeBuffAcceptance.Run();
            else
                Run();
            File.WriteAllText(resultPath, "PASS: " + assertions + " Play Mode assertions.\n");
            Debug.Log((meleeBuffs ? "MELEE_BUFF_ACCEPTANCE_PASS: " : "PLAYER_COMBAT_ACCEPTANCE_PASS: ") + assertions);
            if (meleeBuffs && !Application.isBatchMode) EditorApplication.isPlaying = false;
            else EditorApplication.Exit(0);
        }
        catch (Exception e)
        {
            Debug.LogException(e);
            File.WriteAllText(resultPath, "FAIL: " + e);
            if (meleeBuffs && !Application.isBatchMode) EditorApplication.isPlaying = false;
            else EditorApplication.Exit(1);
        }
    }

    private static void Set(object obj, string field, object value) => obj.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).SetValue(obj, value);
    private static T Get<T>(object obj, string field) => (T)obj.GetType().GetField(field, BindingFlags.Instance | BindingFlags.NonPublic | BindingFlags.Public).GetValue(obj);
    private static void Claim<T>(T manager) where T : Game.Core.MonoSingleton<T>
        => typeof(Game.Core.MonoSingleton<T>).GetField("<Instance>k__BackingField", BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, manager);
    private static void Check(bool value, string message) { assertions++; if (!value) throw new Exception(message); }

    private static EnemyHealth Target(string name, Vector3 position, bool gatherable = false)
    {
        var obj = new GameObject(name);
        obj.transform.position = position;
        obj.AddComponent<BoxCollider>();
        var health = obj.AddComponent<EnemyHealth>();
        if (gatherable) Set(health, "healthBarType", EnemyHealth.HealthBarType.Gatherable);
        return health;
    }

    private static void ClearPauses()
    {
        foreach (var pause in UnityEngine.Object.FindObjectsOfType<CombatHitPause>()) UnityEngine.Object.DestroyImmediate(pause);
    }

    private static void Run()
    {
        // Isolated managers deliberately remain inactive: no UI/save/scene boot or real account data.
        var statsObject = new GameObject("Acceptance stats"); statsObject.SetActive(false);
        var stats = statsObject.AddComponent<WeaponStatsManager>(); Claim(stats);
        var valuesObject = new GameObject("Acceptance values"); valuesObject.SetActive(false);
        var values = valuesObject.AddComponent<BattleValManager>(); Claim(values);
        Set(values, "primaryAmmoCurrent", 100); Set(values, "primaryReserveAmmoCurrent", 100);
        Set(values, "secondaryAmmoCurrent", 50); Set(values, "secondaryReserveAmmoCurrent", 50);
        PlayerStateManager.instance = null;
        var cameraObject = new GameObject("Acceptance Camera"); cameraObject.tag = "MainCamera";
        var camera = cameraObject.AddComponent<Camera>();
        var playerObject = new GameObject("Acceptance Player"); playerObject.SetActive(false);
        var controller = playerObject.AddComponent<TopDownController>();
        Set(controller, "mainCamera", camera);
        var melee = playerObject.AddComponent<PlayerMeleeCombat>();
        playerObject.SetActive(true);
        stats.meleeDamage1 = 10f; stats.meleeDamage2 = 12f; stats.meleeDamage3 = 20f;
        stats.meleeComboWindow = 0.3f;
        var front = Target("Front multi collider", Vector3.forward);
        var child = new GameObject("Extra collider"); child.transform.SetParent(front.transform, false); child.AddComponent<BoxCollider>();
        var back = Target("Back", Vector3.back);
        var far = Target("Out of reach", Vector3.forward * 4f);
        var high = Target("Wrong floor", Vector3.up * 4f + Vector3.forward);
        var resource = Target("Gatherable", new Vector3(0.5f, 0f, 1f), true);
        Physics.SyncTransforms();

        Check(melee.TryStartAttack(0, Vector3.forward), "First attack cannot start");
        Check(values.PrimaryAmmoCurrent == 99, "Swing must consume exactly one durability");
        Check(!melee.TryStartAttack(1, Vector3.forward), "Cannot start a second simultaneous swing");
        melee.Tick(false, false, 0.2f);
        Check(Get<float>(front, "currentHealth") == 90f, "Multi collider target must take one hit");
        Check(Get<float>(resource, "currentHealth") == 90f, "Melee must hit gatherables");
        Check(Get<float>(back, "currentHealth") == 100f, "Sector hit behind player");
        Check(Get<float>(far, "currentHealth") == 100f, "Sector exceeded its radius");
        Check(Get<float>(high, "currentHealth") == 100f, "Melee hit another floor");
        Check(CombatHitPause.IsPaused(playerObject) && CombatHitPause.IsPaused(front.gameObject), "Hit stop missing");
        Check(Time.timeScale == 1f, "Hit stop must not change global time");
        ClearPauses();
        melee.Tick(false, false, 0.25f);
        Check(Get<float>(front, "currentHealth") == 90f, "One swing damaged the same enemy twice");
        melee.Tick(true, true, 0f);
        Check(melee.ComboStep == 1 && melee.IsAttacking, "Combo did not advance to second swing");
        Set(melee, "hitApplied", true); melee.Tick(false, true, 0.5f);
        Check(melee.ComboStep == 2 && melee.IsAttacking, "Held attack did not advance to slam");
        Set(melee, "hitApplied", true); melee.Tick(false, true, 0.7f);
        Check(melee.ComboStep == 0 && melee.IsAttacking, "Full combo did not wrap to first swing");
        melee.Cancel();
        Set(melee, "nextStep", 2); Set(melee, "chainUntil", Time.time - 1f);
        melee.Tick(true, false, 0f);
        Check(melee.ComboStep == 0, "Expired combo window must restart from first swing");
        melee.Cancel();
        Set(values, "primaryAmmoCurrent", 0);
        Check(!melee.TryStartAttack(0, Vector3.forward), "Zero durability must prevent attack");
        Check(values.SecondaryAmmoCurrent == 50, "Melee consumed projectile ammunition");
        Set(values, "primaryAmmoCurrent", 100);
        controller.SetPlayerMovementEnabled(false);
        Check(!melee.TryStartAttack(0, Vector3.forward), "UI movement lock did not block combat");
        controller.SetPlayerMovementEnabled(true);
        Set(controller, "currentAimPoint", Vector3.forward * 5f);
        var slamTarget = Target("Slam disk edge", new Vector3(0f, 0f, 2.7f));
        var outsideSlam = Target("Outside slam", new Vector3(0f, 0f, 3.8f));
        Physics.SyncTransforms();
        Check(melee.TryStartAttack(2, Vector3.forward), "Slam could not start");
        melee.Tick(false, false, 0.3f);
        Check(Get<float>(slamTarget, "currentHealth") == 80f, "Slam must hit a forward-offset circular area");
        Check(Get<float>(outsideSlam, "currentHealth") == 100f, "Slam exceeded its disk radius");
        ClearPauses(); melee.Cancel();
        controller.isDead = true;
        Check(!melee.TryStartAttack(0, Vector3.forward), "Dead player could attack");
        controller.isDead = false;
        var rangedObject = new GameObject("Ranged ammunition channel"); rangedObject.SetActive(false);
        var ranged = rangedObject.AddComponent<PrimaryWeapon>(); ranged.usesSecondarySlot = true;
        int durabilityBefore = values.PrimaryAmmoCurrent;
        bool consumed = (bool)typeof(PrimaryWeapon).GetMethod("ConsumeAmmo", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(ranged, null);
        Check(consumed && Get<int>(values, "secondaryReserveAmmoCurrent") == 49, "Magic projectile used the wrong ammunition channel");
        Check(values.PrimaryAmmoCurrent == durabilityBefore, "Magic projectile consumed melee durability");
        var magicObject = new GameObject("Magic projectile filter"); magicObject.SetActive(false);
        var magic = magicObject.AddComponent<Projectile>(); magic.monstersOnly = true;
        float resourceHealth = Get<float>(resource, "currentHealth");
        typeof(Projectile).GetMethod("HandleCollision", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(magic, new object[] { resource.gameObject, resource.transform.position });
        Check(Get<float>(resource, "currentHealth") == resourceHealth, "Magic projectile damaged a gatherable");
        var wallTarget = Target("Occluded target", Vector3.right * 1.5f);
        var wall = new GameObject("Mountain obstacle"); wall.layer = LayerMask.NameToLayer("Mountain");
        wall.transform.position = new Vector3(0.7f, 0.8f, 0f); wall.AddComponent<BoxCollider>();
        melee.obstacleLayers = LayerMask.GetMask("Mountain"); Physics.SyncTransforms();
        Check(melee.TryStartAttack(0, Vector3.right), "Occlusion test attack could not start");
        melee.Tick(false, false, 0.2f);
        Check(Get<float>(wallTarget, "currentHealth") == 100f, "Melee passed through blocking terrain");
        ClearPauses(); melee.Cancel(); UnityEngine.Object.DestroyImmediate(wall);
        controller.currentAttackRangeRate = 1f;
        var enlargedTarget = Target("Range buff target", new Vector3(0f, 0f, 3.7f));
        Physics.SyncTransforms();
        Check(melee.TryStartAttack(0, Vector3.forward), "Range buff test attack could not start");
        melee.Tick(false, false, 0.2f);
        Check(Get<float>(enlargedTarget, "currentHealth") == 90f, "Range buff failed to scale melee collision");
        ClearPauses();
        controller.enabled = false;
        Check(!melee.IsAttacking, "Disabling controller must cancel attack");
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabas/SceneItem/Player.prefab");
        var realPlayer = UnityEngine.Object.Instantiate(prefab);
        var realController = realPlayer.GetComponent<TopDownController>();
        var realFrames = realPlayer.GetComponent<PlayerFrameVisual>();
        Check(realFrames != null && realFrames.frames.idleFront.Length == 14 && realFrames.frames.walkBack.Length == 10,
            "Production prefab lost its frame bindings");
        foreach (var mesh in realPlayer.GetComponentsInChildren<SkinnedMeshRenderer>(true))
            Check(!mesh.enabled, "Production prefab still shows the 3D body");
        var realRanged = Get<PrimaryWeapon>(realController, "primaryWeapon");
        Check(realRanged != null && realRanged.usesSecondarySlot, "Production prefab ranged slot is wrong");
        Check(realRanged.GetFirePoint().parent == realPlayer.transform, "Ranged muzzle still follows hidden 3D bones");
        realRanged.SetShooting(true);
        typeof(PrimaryWeapon).GetMethod("Shoot", BindingFlags.Instance | BindingFlags.NonPublic)
            .Invoke(realRanged, new object[] { realPlayer.transform.position + Vector3.forward * 5f, false });
        bool foundMagic = false;
        foreach (var shot in UnityEngine.Object.FindObjectsOfType<Projectile>()) if (shot.monstersOnly) foundMagic = true;
        Check(foundMagic, "Production prefab failed to launch its magic projectile");
    }
}
