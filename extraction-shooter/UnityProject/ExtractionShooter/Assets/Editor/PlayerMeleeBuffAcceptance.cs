using System;
using System.Linq;
using System.Reflection;
using GourmetAbyss.CameraSystem;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

internal static class PlayerMeleeBuffAcceptance
{
    private const string DemoMenu = "Tools/Player 2D/近战 Buff 验收样例 (54)";
    private const int DemoSkill = -54;
    private const int DemoStackingSkill = -5401;
    private const BindingFlags Fields = BindingFlags.Instance | BindingFlags.Public | BindingFlags.NonPublic;
    private static int checks;

    [MenuItem(DemoMenu, true)]
    private static bool CanToggleDemo()
    {
        var stats = WeaponStatsManager.Instance;
        bool available = EditorApplication.isPlaying && stats != null;
        Menu.SetChecked(DemoMenu, available && stats.GetMeleeSkillLevel(DemoSkill) > 0);
        return available;
    }

    [MenuItem(DemoMenu)]
    private static void ToggleDemo()
    {
        var stats = WeaponStatsManager.Instance;
        int level = stats.GetMeleeSkillLevel(DemoSkill) == 0 ? 1 : 0;
        stats.SetMeleeSkillBuffs(DemoSkill,
            "(72,0.2);(73,0.2);(74,0.2);(75,20);(76,0.2);(77,15);(78,0.2);" +
            "(80,0.2);(81,0.2);(82,0.2);(93,1);(94,0.5);(95,1);(96,0.2);(97,0.2);(98,0.2)", level);
        stats.SetMeleeSkillBuffs(DemoStackingSkill, "(72,0.5);(73,0.5);(74,0.5)", level);
        Debug.Log(level > 0 ? "已启用近战 Buff 验收样例（伤害 +70%，必定暴击，第一、二段各一道刀光）。"
            : "已清除近战 Buff 验收样例。");
    }

    private static void Check(bool condition, string description)
    {
        checks++;
        if (!condition) throw new InvalidOperationException(description);
    }

    private static void Near(float actual, float expected, string description)
        => Check(Mathf.Abs(actual - expected) < 0.001f, $"{description}: expected {expected}, got {actual}");

    private static void Set(object instance, string field, object value)
        => instance.GetType().GetField(field, Fields).SetValue(instance, value);

    private static T Get<T>(object instance, string field)
        => (T)instance.GetType().GetField(field, Fields).GetValue(instance);

    private static void Invoke(object instance, string method)
        => instance.GetType().GetMethod(method, Fields).Invoke(instance, null);

    private static void Claim<T>(T instance) where T : Game.Core.MonoSingleton<T>
        => typeof(Game.Core.MonoSingleton<T>).GetField("<Instance>k__BackingField",
            BindingFlags.Static | BindingFlags.NonPublic).SetValue(null, instance);

    private static float Health(EnemyHealth target) => (float)typeof(EnemyHealth)
        .GetField("currentHealth", Fields).GetValue(target);

    private static MeleeBladeWave[] FlyingWaves()
        => UnityEngine.Object.FindObjectsOfType<MeleeBladeWave>().Where(wave => !wave.IsFinished).ToArray();

    public static int Run()
    {
        checks = 0;
        var managers = new GameObject("Isolated melee Buff managers");
        managers.SetActive(false);
        var stats = managers.AddComponent<WeaponStatsManager>();
        var values = managers.AddComponent<BattleValManager>();
        var reader = managers.AddComponent<ExcelConfigReader>();
        Claim(stats);
        Claim(values);
        Claim(reader);

        values.mainUIAnimator = managers.AddComponent<Animator>();
        var healthTip = new GameObject("Test health tip", typeof(RectTransform), typeof(Image));
        healthTip.transform.SetParent(managers.transform, false);
        values.oxgImage = healthTip.GetComponent<Image>();
        Set(values, "healthTips", healthTip);

        reader.initialStatsCSV = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/CSV/初始数值配置.csv");
        reader.skillConfigCSV = AssetDatabase.LoadAssetAtPath<TextAsset>("Assets/CSV/近战Buff配置示例.csv");
        Check(reader.initialStatsCSV != null && reader.skillConfigCSV != null, "Both CSV assets must import as TextAssets");
        Invoke(reader, "LoadInitialStats");
        Invoke(reader, "ApplyInitialStats");
        Invoke(reader, "LoadSkillConfigs");
        var configs = reader.GetSkillConfigs();
        Check(configs.Count == 11 && configs.All(row => row.levelCosts.Count == row.maxLevel),
            "Example rows did not use the normal skill CSV format");
        configs.Add(new SkillConfigData
        {
            skillID = 5499, skillName = "Stacking test", maxLevel = 2,
            position = "3,-8", buffEffects = "(72,0.5)", iconPath = "icon_sk_weaponA_increaseATK"
        });

        var tree = managers.AddComponent<SkillTree>();
        var initializer = managers.AddComponent<SkillTreeInitializer>();
        initializer.skillTree = tree;
        initializer.nodesParent = new GameObject("Test nodes", typeof(RectTransform)).GetComponent<RectTransform>();
        initializer.nodesParent.SetParent(managers.transform, false);
        var gameManagerPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabas/GameManager.prefab");
        initializer.skillNodePrefab = gameManagerPrefab.GetComponentInChildren<SkillTreeInitializer>(true).skillNodePrefab;
        Invoke(initializer, "GenerateSkillTreeFromConfig");
        void Learn(int id) => tree.GetSkillNode(id.ToString()).skillData.Learn();

        float magicDamage = stats.primaryBaseDamage;
        values.ResetValues();
        Check(values.PrimaryAmmoCurrent == 100 && stats.EffectiveMeleeBladeCount == 0,
            "Existing loadout should start with 100 durability and no blade");
        values.TryConsumeMeleeDurability();
        Learn(5402);
        Check(values.PrimaryAmmoCurrent == 99 && values.PrimaryAmmoMax == 120,
            "Durability upgrade must update the cap without replenishing the current amount");
        values.ResetValues();
        Check(values.PrimaryAmmoCurrent == 120, "The next run must refill upgraded durability");

        Learn(5401);
        Learn(5499);
        Near(stats.MeleeDamage(0), 17f, "20% and 50% add to 70% on the same base");
        Learn(5401);
        var damageNode = tree.GetSkillNode("5401");
        damageNode.skillData.onSkillLearned.Invoke();
        Near(stats.MeleeDamage(0), 19f, "Level two replaces level one and replaying it is idempotent");
        tree.GetSkillNode("5499").ResetNode();
        Near(stats.MeleeDamage(0), 14f, "Reset removes only the reset skill's contribution");
        Near(stats.primaryBaseDamage, magicDamage, "Melee Buffs cannot modify magic missile damage");

        var rebuiltTree = managers.AddComponent<SkillTree>();
        initializer.skillTree = rebuiltTree;
        initializer.nodesParent = new GameObject("Rebuilt nodes", typeof(RectTransform)).GetComponent<RectTransform>();
        initializer.nodesParent.SetParent(managers.transform, false);
        Invoke(initializer, "GenerateSkillTreeFromConfig");
        tree = rebuiltTree;
        damageNode = tree.GetSkillNode("5401");
        Check(damageNode.skillData.currentLevel == 2 && damageNode.skillData.CanLearn(),
            "Rebuilt nodes must preserve a partially learned level and allow further upgrades");
        Near(stats.MeleeDamage(1), 16.8f, "Rebuilding the tree must not reapply the skill");

        for (int id = 5403; id <= 5407; id++) Learn(id);
        Near(stats.MeleeAttackRadius(0), 2.64f, "Swing radius grows");
        Near(stats.MeleeAttackRadius(2), 1.8f, "Slam radius grows");
        Near(stats.MeleeSwingAngle, 135f, "Swing angle gains degrees");
        Near(stats.MeleeDuration(0), 0.3333333f / 1.2f, "Attack speed shortens swing duration");
        Near(stats.MeleeDuration(2), 0.5f / 1.2f, "Attack speed shortens slam duration");
        Near(stats.EffectiveMeleeCriticalChance, 0.05f, "Critical bonus adds percentage points");
        Near(stats.EffectiveMeleeCriticalMultiplier, 2.5f, "Critical damage multiplier adds the flat bonus");
        stats.SetMeleeSkillBuffs(5497, "(93,1)", 1);
        stats.meleeLungeDistance1 = stats.meleeLungeDistance2 = stats.meleeLungeDistance3 = 0f;

        var player = new GameObject("Test fighter");
        player.SetActive(false);
        var controller = player.AddComponent<TopDownController>();
        var melee = player.AddComponent<PlayerMeleeCombat>();
        melee.obstacleLayers = LayerMask.GetMask("Mountain");
        player.SetActive(true);
        var debug = player.GetComponent<MeleeBuffDebugPanel>();
        Check(debug != null, "The normal melee controller must attach the Play Mode debug panel");
        Invoke(debug, "LateUpdate");
        GameObject debugCanvas = Get<RectTransform>(debug, "canvasRoot").gameObject;
        Toggle showHints = debugCanvas.GetComponentInChildren<Toggle>();
        Text statsText = Get<Text>(debug, "statsText");
        Text criticalText = Get<Text>(debug, "criticalText");
        Check(debugCanvas.activeSelf && showHints != null && !showHints.isOn && !statsText.gameObject.activeSelf,
            "Battle stance must show the checkbox with details initially hidden");
        showHints.isOn = true;
        Check(statsText.gameObject.activeSelf && statsText.text.Contains("100%") && statsText.text.Contains("×2.5"),
            "Checked details must read the effective melee crit chance and multiplier");

        void ResetAttack()
        {
            foreach (var pause in UnityEngine.Object.FindObjectsOfType<CombatHitPause>())
                UnityEngine.Object.DestroyImmediate(pause);
            melee.Cancel();
        }

        EnemyHealth Target(string name, Vector3 position, bool gatherable = false)
        {
            var target = new GameObject(name);
            target.transform.position = position;
            var hitbox = target.AddComponent<BoxCollider>();
            hitbox.center = Vector3.up * melee.hitHeight;
            hitbox.size = new Vector3(0.18f, 1.2f, 0.18f);
            var health = target.AddComponent<EnemyHealth>();
            if (gatherable) Set(health, "healthBarType", EnemyHealth.HealthBarType.Gatherable);
            return health;
        }

        var close = Target("Critical at buffed reach", Vector3.forward * 2.6f);
        Physics.SyncTransforms();
        Check(melee.TryStartAttack(0, Vector3.forward), "Buffed attack did not start");
        float hitTime = stats.MeleeDuration(0) * stats.MeleeHitFraction(0);
        melee.Tick(false, false, hitTime - 0.01f);
        Near(Health(close), 100f, "Wind-up did damage before the sped-up contact frame");
        Check(!criticalText.gameObject.activeSelf, "Wind-up must not display a critical hit");
        melee.Tick(false, false, 0.02f);
        Near(Health(close), 65f, "Buffed range, damage, timing and critical multiplier must reach the actual target");
        Check(criticalText.gameObject.activeSelf && criticalText.text.Contains("暴击 35") && criticalText.text.Contains("第 1 段"),
            "The direct hit popup must use the damage of the same critical roll");
        Check(FlyingWaves().Length == 0, "Zero blade count must preserve normal melee");
        ResetAttack();

        showHints.isOn = false;
        Check(!criticalText.gameObject.activeSelf && !statsText.gameObject.activeSelf,
            "Unchecking must immediately hide the stats and the current popup");
        Check(melee.TryStartAttack(0, Vector3.forward), "Attack with hints disabled did not start");
        melee.Tick(false, false, hitTime + 0.01f);
        Near(Health(close), 30f, "Disabling hints must not change critical damage");
        Check(!criticalText.gameObject.activeSelf, "A critical hit must stay hidden with hints disabled");
        ResetAttack();

        showHints.isOn = true;
        stats.SetMeleeSkillBuffs(5497, "(93,-1)", 1);
        Check(melee.TryStartAttack(0, Vector3.forward), "Noncritical attack did not start");
        melee.Tick(false, false, hitTime + 0.01f);
        Near(Health(close), 16f, "The zero-crit buff setup must deal only the ordinary hit");
        Check(!criticalText.gameObject.activeSelf, "An ordinary hit must not display a critical hit");
        ResetAttack();
        stats.SetMeleeSkillBuffs(5497, "(93,1)", 1);

        controller.ToggleCombatState();
        Invoke(debug, "LateUpdate");
        Check(!debugCanvas.activeSelf, "Leaving combat stance must hide the debug panel");
        controller.ToggleCombatState();
        Invoke(debug, "LateUpdate");
        Check(debugCanvas.activeSelf && showHints.isOn, "Re-entering combat must restore the current checkbox");
        UnityEngine.Object.DestroyImmediate(close.gameObject);

        for (int id = 5408; id <= 5411; id++) Learn(id);
        melee.hitVerticalReach = 2f;
        var mushroomPrefab = AssetDatabase.LoadAssetAtPath<GameObject>("Assets/Prefabas/Enemy/EnemtMush2D.prefab");
        // Layer1 mushrooms can spawn about 0.95 units above the ground. Scale the real
        // body to exercise both the upper-body pointer and a collider above the blade.
        var mushroom = UnityEngine.Object.Instantiate(mushroomPrefab, new Vector3(0f, 0.953f, 6f), Quaternion.identity);
        mushroom.transform.localScale *= 1.5f;
        mushroom.GetComponent<EnemyAI>().enabled = false;
        var monster = mushroom.GetComponent<EnemyHealth>();
        var body = mushroom.GetComponent<BoxCollider>();
        float monsterHealth = Health(monster);
        var resource = Target("Short gatherable on the path", new Vector3(0.48f, 0f, 7f), true);
        var resourceBody = resource.GetComponent<BoxCollider>();
        resourceBody.center = Vector3.up * 0.12f;
        resourceBody.size = new Vector3(0.18f, 0.24f, 0.18f);
        var extraCollider = resource.gameObject.AddComponent<SphereCollider>();
        extraCollider.center = resourceBody.center;
        extraCollider.radius = 0.09f;
        var raisedBody = Target("High hitbox on a same-floor actor", Vector3.forward * 5f);
        var raisedCollider = raisedBody.GetComponent<BoxCollider>();
        raisedCollider.center = Vector3.up * 2.65f;
        raisedCollider.size = new Vector3(0.18f, 0.2f, 0.18f);
        var upperFloor = Target("Target on a different floor", new Vector3(0f, 1.8f, 7.7f));
        var blockedTarget = Target("Target beyond wall", Vector3.forward * 9f);
        var wall = new GameObject("Blocking terrain");
        wall.layer = LayerMask.NameToLayer("Mountain");
        wall.transform.position = Vector3.forward * 8.4f + Vector3.up * melee.hitHeight;
        wall.AddComponent<BoxCollider>().size = new Vector3(2f, 2f, 0.2f);
        var camera = new GameObject("Upper body aim camera").AddComponent<Camera>();
        camera.orthographic = true;
        camera.orthographicSize = 8f;
        Vector3 cameraPosition = new Vector3(-12f, 12f, 6f);
        Quaternion cameraRotation = Quaternion.Euler(45f, 90f, 0f);
        camera.transform.SetPositionAndRotation(cameraPosition, cameraRotation);
        Set(controller, "mainCamera", camera);

        bool AimsWithinBody(Bounds bounds, Vector3 point)
        {
            bounds.Expand(0.02f);
            return Mathf.Abs(point.y) < 0.001f && bounds.Contains(new Vector3(point.x, bounds.center.y, point.z));
        }

        Physics.SyncTransforms();
        Bounds bodyBounds = body.bounds;
        Vector3 upperBody = bodyBounds.center + Vector3.up * (bodyBounds.extents.y * 0.65f);
        Vector2 pointer = camera.WorldToScreenPoint(upperBody);
        Check(CameraAimUtility.TryResolveGround(camera, pointer, 0f, out var oldAim)
            && oldAim.x > bodyBounds.max.x + 0.5f, "The old ground ray must overshoot this upper-body hit");
        Check(bodyBounds.min.y > melee.hitHeight + stats.EffectiveMeleeBladeSize * 0.35f,
            "The stock collider must sit above the old blade sphere at this spawn height");
        Check(controller.TryResolveMeleeAimPoint(pointer, out var aim) && AimsWithinBody(bodyBounds, aim),
            "Aiming at the upper body must resolve to the hitbox on the attack plane");

        foreach (bool orthographic in new[] { true, false })
        {
            camera.orthographic = orthographic;
            foreach (float pitch in new[] { 35f, 75f })
            {
                float yaw = orthographic ? 45f : 135f;
                Quaternion rotation = Quaternion.Euler(pitch, yaw, 0f);
                camera.transform.SetPositionAndRotation(bodyBounds.center - rotation * Vector3.forward * 18f, rotation);
                Check(controller.TryResolveMeleeAimPoint(camera.WorldToScreenPoint(upperBody), out var cameraAim)
                    && AimsWithinBody(bodyBounds, cameraAim),
                    $"Upper-body aim must work at {pitch} degrees (orthographic: {orthographic})");
            }
        }
        camera.orthographic = true;
        camera.transform.SetPositionAndRotation(cameraPosition, cameraRotation);

        var compound = Target("Wide body with a separate high hitbox", new Vector3(2f, 0f, -1f));
        compound.transform.rotation = Quaternion.Euler(0f, 35f, 0f);
        var wideBody = compound.GetComponent<BoxCollider>();
        wideBody.center = new Vector3(-0.65f, 0.3f, 0.75f);
        wideBody.size = new Vector3(2.2f, 0.6f, 1.1f);
        var highPart = new GameObject("High capsule hitbox").AddComponent<CapsuleCollider>();
        highPart.transform.SetParent(compound.transform, false);
        highPart.center = new Vector3(1.1f, 3.6f, 0.75f);
        highPart.radius = 0.35f;
        highPart.height = 1.45f;
        Physics.SyncTransforms();
        Check(controller.TryResolveMeleeAimPoint(camera.WorldToScreenPoint(highPart.bounds.center), out var highAim)
            && AimsWithinBody(wideBody.bounds, highAim),
            "A separate high hitbox must aim at the reachable body of the same target");
        UnityEngine.Object.DestroyImmediate(compound.gameObject);

        Vector3 ground = new Vector3(-3f, 0f, 4f);
        Check(controller.TryResolveMeleeAimPoint(camera.WorldToScreenPoint(ground), out var emptyAim)
            && Vector3.Distance(emptyAim, ground) < 0.001f, "Aiming at open ground must still follow the cursor");

        var aimWall = new GameObject("Camera ray blocker");
        aimWall.layer = wall.layer;
        aimWall.transform.position = upperBody - camera.transform.forward * 3f;
        aimWall.AddComponent<BoxCollider>();
        Physics.SyncTransforms();
        Check(controller.TryResolveMeleeAimPoint(pointer, out var occludedAim)
            && Vector3.Distance(occludedAim, oldAim) < 0.001f, "A wall must hide the body's aim surface");
        UnityEngine.Object.DestroyImmediate(aimWall);

        Vector3 facing = (aim - player.transform.position).normalized;
        resource.transform.position = facing * 7f + Vector3.Cross(Vector3.up, facing) * 0.48f;
        raisedBody.transform.position = facing * 5f;
        upperFloor.transform.position = facing * 7.7f + Vector3.up * 1.8f;
        blockedTarget.transform.position = facing * 9f;
        wall.transform.SetPositionAndRotation(facing * 8.4f + Vector3.up * melee.hitHeight,
            Quaternion.LookRotation(facing));
        Physics.SyncTransforms();
        Check(melee.TryStartAttack(0, facing), "First combo attack with blade did not start");
        melee.Tick(false, false, hitTime + 0.01f);
        melee.Tick(false, false, 0.02f);
        var waves = FlyingWaves();
        Check(waves.Length == 1, "A multi-frame hit window should emit exactly one first-stage blade");
        Near(waves[0].RemainingRange, 9.6f, "Blade receives the boosted flight range");
        Near(Health(monster), monsterHealth, "The mushroom must be outside direct swing range");
        for (int frame = 0; frame < 120 && !waves[0].IsFinished; frame++)
            waves[0].Advance(Time.fixedDeltaTime);
        Near(Health(monster), monsterHealth - 30f, "A blade aimed at the upper body must damage the raised mushroom");
        Near(mushroom.transform.localScale.x, 1.5f, "A hit must not resize the body or its colliders");
        Near(Health(raisedBody), 70f, "Extra vertical reach must cover higher hitboxes on the same floor");
        Near(Health(resource), 70f, "A wide blade must pierce through to the short gatherable and hit both colliders only once");
        Check(criticalText.gameObject.activeSelf && criticalText.text.Contains("暴击 30") && criticalText.text.Contains("刀光"),
            "A critical blade hit must report its own applied damage");
        Near(Health(upperFloor), 100f, "The taller blade sweep must not damage targets on a different floor");
        Check(waves[0].IsFinished && Health(blockedTarget) == 100f, "A wall must stop the blade and protect targets behind it");

        melee.Cancel();
        Learn(5408);
        stats.SetMeleeSkillBuffs(5498, "(98,6)", 1);
        var wideBladeTarget = Target("Target passed by two widened blades", Vector3.back * 5f);
        Physics.SyncTransforms();
        Check(melee.TryStartAttack(1, Vector3.back), "Second combo attack with blade did not start");
        melee.Tick(false, false, 1f);
        waves = FlyingWaves();
        Check(waves.Length == 2, "Blade-count upgrade must emit two blades on the second swing");
        foreach (var wave in waves)
        {
            wave.Advance(1f);
            Check(wave.IsFinished && wave.RemainingRange == 0f, "Unblocked blade must expire at its range");
        }
        Near(Health(wideBladeTarget), 40f, "Blades wider than their height band must still damage targets");

        Check(melee.TryStartAttack(2, Vector3.back), "Third combo attack did not start");
        melee.Tick(false, false, 1f);
        Check(FlyingWaves().Length == 0, "Slam must not emit a blade");
        return checks;
    }
}
