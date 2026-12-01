using System;
using System.IO;
using System.Linq;
using System.Collections.Generic;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditorInternal;
using UnityEngine;
using GourmetAbyss.CameraSystem;

public sealed class Player3CWorkbench : EditorWindow
{
    const string DraftPath = "Library/Player3CWorkbench/draft.json";
    const string DefaultFrames = "Assets/Modules/Player2D/LittleDevilFrames.asset";
    const string PlayerPrefab = "Assets/Prefabas/SceneItem/Player.prefab";
    static readonly string[] Slots = { "idleFront", "idleBack", "idleSide", "walkFront", "walkBack", "walkSide", "attack1", "attack2", "attack3", "death" };
    static readonly string[] SlotNames = { "待机·正面", "待机·背面", "待机·侧面", "行走·正面", "行走·背面", "行走·侧面", "攻击一", "攻击二", "攻击三", "死亡" };
    static readonly string[] Scenarios = { "直线", "往返", "绕圈", "急停", "反向", "边走边瞄准", "三连击", "死亡" };
    [Serializable] sealed class DraftData
    {
        public string presetJson, framesJson, sourceGuid, aJson, aFramesJson;
    }
    [SerializeField] Player3CPreset draft, baselineA;
    [SerializeField] PlayerFrameSet sourceFrames;
    [SerializeField] Player3CPreset loadPreset;
    [SerializeField] CameraSourceProfile cameraSaveTarget;
    [SerializeField] TopDownController player;
    [SerializeField] int slot = 3, scenario;
    [SerializeField] bool previewInitialized;
    [SerializeField] bool advancedTools, frameDetails, showFrameList;
    [SerializeField] int aimMode;
    Vector2 previewPointer;
    [SerializeField] bool playing = true, sandbox = true, compare, follow = true, mirrored, ghosts = true;
    [SerializeField] float timeScale = 1f, visualScale = 0.3f;
    Vector2 scroll;
    double lastTick;
    float accumulator, clock;
    ReorderableList frameList;
    SerializedObject frameObject;
    PreviewStage stageA, stageB;
    Simulation simA = new Simulation(), simB = new Simulation();
    TopDownController boundPlayer;
    PlayerFrameVisual boundVisual;
    PlayerFrameSet originalFrames;
    bool originalAnimationOverride;
    PlayerMovementTuning originalMovement;
    WeaponStatsManager boundStats;
    PlayerMeleeTuning originalMelee;
    Vector3 originalHitFractions;
    CameraFollow boundCamera;
    string lastCameraJson;
    string message;

    [MenuItem("Tools/Player 2D/角色 3C 调试台")]
    public static void Open()
    {
        var window = GetWindow<Player3CWorkbench>("角色 3C 调试台");
        Rect main = EditorGUIUtility.GetMainWindowPosition();
        window.position = new Rect(main.x + 40, main.y + 80,
            Mathf.Min(1200, main.width - 80), Mathf.Min(820, main.height - 130));
        window.advancedTools = false; window.sandbox = false; window.compare = false;
        window.Show(); window.Focus();
    }

    public static void OpenAnimationPreview(PlayerFrameSet frames)
    {
        Open(); var window = GetWindow<Player3CWorkbench>();
        window.Detach();
        if (frames != null)
        {
            window.sourceFrames = frames; CopyFrames(frames, window.draft.frames); window.frameList = null;
        }
        window.slot = 5; window.SaveDraft(); window.ResetSimulation();
    }

    // Direct Inspector edits take over the currently applied movement/animation values.
    public static void ReleaseForInspector(TopDownController player)
    {
        if (player == null) return;
        foreach (var window in Resources.FindObjectsOfTypeAll<Player3CWorkbench>())
        {
            if (window.boundPlayer != player) continue;
            var movement = player.CaptureMovementTuning();
            var visual = player.GetComponent<PlayerFrameVisual>();
            var animation = visual != null ? visual.CaptureAnimationTuning() : null;
            window.Detach(); player.ApplyMovementTuning(movement);
            if (visual != null && animation != null) visual.ApplyAnimationTuning(animation);
            window.message = "已切换为 Player Inspector 直接调参；美术预览仍可使用。";
        }
    }

    static void CopyFrames(PlayerFrameSet source, PlayerFrameSet target)
    {
        string name = target.name; HideFlags flags = target.hideFlags;
        EditorUtility.CopySerialized(source, target); target.name = name; target.hideFlags = flags;
    }

    static T Copy<T>(T value) => JsonUtility.FromJson<T>(JsonUtility.ToJson(value));
    static Player3CPreset NewDraft(PlayerFrameSet frames)
    {
        var p = CreateInstance<Player3CPreset>(); p.hideFlags = HideFlags.HideAndDontSave;
        p.frames = frames != null ? Instantiate(frames) : CreateInstance<PlayerFrameSet>();
        p.frames.hideFlags = HideFlags.HideAndDontSave;
        return p;
    }
    static void DisposeDraft(Player3CPreset p)
    {
        if (p == null) return;
        if (p.frames != null && !EditorUtility.IsPersistent(p.frames)) DestroyImmediate(p.frames);
        if (!EditorUtility.IsPersistent(p)) DestroyImmediate(p);
    }

    void OnEnable()
    {
        minSize = new Vector2(980, 680);
        if (draft == null) RestoreDraft();
        lastTick = EditorApplication.timeSinceStartup;
        EditorApplication.update += Tick;
        EditorApplication.playModeStateChanged += PlayState;
        Undo.undoRedoPerformed += UndoChanged;
        if (!previewInitialized)
        {
            ReadBattlePreviewCamera();
            previewInitialized = true;
        }
        if (baselineA == null) SnapshotA();
    }

    void ReadBattlePreviewCamera()
    {
        var p = AssetDatabase.LoadAssetAtPath<DungeonPerspectiveProfile>("Assets/Modules/Combat/DungeonPerspective.asset");
        if (p == null) return;
        draft.cameraTuning = new PlayerCameraTuning
        {
            perspective = true, pitch = p.EffectivePitch, fieldOfView = p.EffectiveFieldOfView,
            distance = p.distance, orthographicSize = p.orthographicSize > 0 ? p.orthographicSize : 8f,
            damping = p.damping, deadZone = p.centerDeadZone, pointerOffset = p.maxPointerOffset,
            responseExponent = p.responseExponent, pointerSmoothTime = p.pointerSmoothTime
        };
    }
    void OnDisable()
    {
        SaveDraft(); Detach();
        EditorApplication.update -= Tick;
        EditorApplication.playModeStateChanged -= PlayState;
        Undo.undoRedoPerformed -= UndoChanged;
        stageA?.Dispose(); stageB?.Dispose(); stageA = stageB = null;
    }
    void OnDestroy() { DisposeDraft(draft); DisposeDraft(baselineA); }
    void UndoChanged() { frameList = null; SaveDraft(); ApplyRuntime(); Repaint(); }
    void PlayState(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingPlayMode || state == PlayModeStateChange.ExitingEditMode)
        { SaveDraft(); Detach(); }
    }

    void RestoreDraft()
    {
        sourceFrames = AssetDatabase.LoadAssetAtPath<PlayerFrameSet>(DefaultFrames);
        draft = NewDraft(sourceFrames);
        var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefab);
        if (prefab != null)
        {
            var c = prefab.GetComponent<TopDownController>();
            if (c != null) draft.movement = c.CaptureMovementTuning();
            var v = prefab.GetComponent<PlayerFrameVisual>();
            if (v != null && v.spriteRenderer != null) visualScale = v.spriteRenderer.transform.lossyScale.y;
        }
        if (!File.Exists(DraftPath)) return;
        try
        {
            var data = JsonUtility.FromJson<DraftData>(File.ReadAllText(DraftPath));
            var f = draft.frames;
            EditorJsonUtility.FromJsonOverwrite(data.presetJson, draft); draft.frames = f;
            EditorJsonUtility.FromJsonOverwrite(data.framesJson, f);
            sourceFrames = AssetDatabase.LoadAssetAtPath<PlayerFrameSet>(AssetDatabase.GUIDToAssetPath(data.sourceGuid));
            previewInitialized = true;
            if (!string.IsNullOrEmpty(data.aJson))
            {
                baselineA = NewDraft(null); var af = baselineA.frames;
                EditorJsonUtility.FromJsonOverwrite(data.aJson, baselineA); baselineA.frames = af;
                EditorJsonUtility.FromJsonOverwrite(data.aFramesJson, af);
            }
        }
        catch (Exception e) { message = "草稿恢复失败，已使用默认配置：" + e.Message; }
    }
    void SaveDraft()
    {
        if (draft == null || draft.frames == null) return;
        Directory.CreateDirectory(Path.GetDirectoryName(DraftPath));
        File.WriteAllText(DraftPath, JsonUtility.ToJson(new DraftData
        {
            presetJson = EditorJsonUtility.ToJson(draft), framesJson = EditorJsonUtility.ToJson(draft.frames),
            sourceGuid = sourceFrames != null ? AssetDatabase.AssetPathToGUID(AssetDatabase.GetAssetPath(sourceFrames)) : "",
            aJson = baselineA != null ? EditorJsonUtility.ToJson(baselineA) : null,
            aFramesJson = baselineA != null ? EditorJsonUtility.ToJson(baselineA.frames) : null
        }, true));
    }
    void SnapshotA()
    {
        DisposeDraft(baselineA); baselineA = NewDraft(draft.frames);
        baselineA.movement = Copy(draft.movement); baselineA.melee = Copy(draft.melee);
        baselineA.cameraTuning = Copy(draft.cameraTuning); ResetSimulation();
    }
    void ResetSimulation()
    { clock = accumulator = 0f; simA = new Simulation(); simB = new Simulation(); Repaint(); }
    void Tick()
    {
        double now = EditorApplication.timeSinceStartup;
        float dt = Mathf.Min(0.1f, (float)(now - lastTick)); lastTick = now;
        if (playing && draft != null && baselineA != null)
        {
            accumulator += dt * timeScale;
            while (accumulator >= 0.02f)
            {
                accumulator -= 0.02f; clock += 0.02f;
                if (sandbox && clock >= 6f) { clock = 0f; simA = new Simulation(); simB = new Simulation(); }
                simA.Step(baselineA, scenario, clock, 0.02f, previewPointer, aimMode);
                simB.Step(draft, scenario, clock, 0.02f, previewPointer, aimMode);
            }
            Repaint();
        }
        if (boundPlayer != null) Repaint();
    }

    void OnGUI()
    {
        if (draft == null) return;
        EditorGUILayout.BeginHorizontal(EditorStyles.toolbar);
        if (advancedTools)
        {
            sandbox = GUILayout.Toggle(sandbox, "3C 路线预览", EditorStyles.toolbarButton);
            sandbox = !GUILayout.Toggle(!sandbox, "单动作预览", EditorStyles.toolbarButton);
        }
        else GUILayout.Label("帧动画预览", GUILayout.Width(100));
        playing = GUILayout.Toggle(playing, playing ? "暂停" : "播放", EditorStyles.toolbarButton);
        if (GUILayout.Button("重置", EditorStyles.toolbarButton)) ResetSimulation();
        timeScale = EditorGUILayout.Slider(timeScale, 0.1f, 2f, GUILayout.Width(150));
        GUILayout.Label("倍速", GUILayout.Width(36));
        if (advancedTools)
        {
        compare = GUILayout.Toggle(compare, "A/B 对比", EditorStyles.toolbarButton);
        if (GUILayout.Button("将当前记为 A", EditorStyles.toolbarButton)) { SnapshotA(); SaveDraft(); }
        if (GUILayout.Button("恢复 A", EditorStyles.toolbarButton))
        {
            Undo.RecordObject(draft, "恢复对照配置"); Undo.RecordObject(draft.frames, "恢复对照动画");
            draft.movement = Copy(baselineA.movement); draft.melee = Copy(baselineA.melee); draft.cameraTuning = Copy(baselineA.cameraTuning);
            CopyFrames(baselineA.frames, draft.frames); frameList = null; SaveDraft(); ResetSimulation(); ApplyRuntime();
        }
        }
        GUILayout.FlexibleSpace();
        bool advanced = GUILayout.Toggle(advancedTools, "高级调试", EditorStyles.toolbarButton);
        if (advanced != advancedTools)
        { advancedTools = advanced; if (!advanced) { Detach(); sandbox = false; compare = false; } }
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.BeginHorizontal();
        EditorGUILayout.BeginVertical(GUILayout.Width(365));
        scroll = EditorGUILayout.BeginScrollView(scroll);
        if (advancedTools) DrawAssets(); else DrawSimpleAssets();
        DrawFrames();
        if (advancedTools)
        {
        EditorGUI.BeginChangeCheck();
        var settings = new SerializedObject(draft); settings.Update();
        DrawGroup(settings, "movement", "移动（立即生效）");
        DrawGroup(settings, "melee", "近战（时长、命中点、突进从下次出招生效）");
        DrawGroup(settings, "cameraTuning", "镜头（立即刷新）");
        bool changed = EditorGUI.EndChangeCheck(); settings.ApplyModifiedProperties();
        if (changed) { SaveDraft(); ApplyRuntime(); }
        DrawRuntime(); DrawSave();
        }
        else
        {
            using (new EditorGUI.DisabledScope(sourceFrames == null || EditorApplication.isPlaying))
                if (GUILayout.Button("保存到当前帧资源")) SaveFrameDraft();
            EditorGUILayout.HelpBox("游戏手感：Play 后直接选 Hierarchy 的 Player，在 Inspector 改移速和动画 FPS。", MessageType.None);
        }
        if (!string.IsNullOrEmpty(message)) EditorGUILayout.HelpBox(message, MessageType.Info);
        EditorGUILayout.EndScrollView(); EditorGUILayout.EndVertical();
        EditorGUILayout.BeginVertical();
        if (sandbox) scenario = EditorGUILayout.Popup("测试路线（6 秒循环）", scenario, Scenarios);
        else slot = EditorGUILayout.Popup("预览动作", slot, SlotNames);
        EditorGUILayout.BeginHorizontal();
        if (advancedTools) follow = GUILayout.Toggle(follow, "镜头跟随");
        mirrored = GUILayout.Toggle(mirrored, "镜像");
        ghosts = GUILayout.Toggle(ghosts, "残影 / 脚底基线");
        EditorGUILayout.EndHorizontal();
        if (advancedTools) aimMode = EditorGUILayout.Popup("预览朝向", aimMode, new[] { "跟随路线", "跟随预览区鼠标" });
        visualScale = EditorGUILayout.Slider("预览角色缩放", visualScale, 0.05f, 1f);
        Rect area = GUILayoutUtility.GetRect(100, 100, GUILayout.ExpandWidth(true), GUILayout.ExpandHeight(true));
        if (area.Contains(Event.current.mousePosition))
        {
            float width = compare ? area.width * 0.5f : area.width;
            float localX = (Event.current.mousePosition.x - area.x) % width;
            previewPointer = Vector2.ClampMagnitude(new Vector2(localX / width * 2f - 1f,
                1f - (Event.current.mousePosition.y - area.y) / area.height * 2f), 1f);
        }
        if (compare)
        {
            float half = (area.width - 4) * 0.5f;
            DrawPreview(new Rect(area.x, area.y, half, area.height), baselineA, simA, ref stageA, "A · 对照");
            DrawPreview(new Rect(area.x + half + 4, area.y, half, area.height), draft, simB, ref stageB, "B · 当前草稿");
        }
        else DrawPreview(area, draft, simB, ref stageB, "当前草稿");
        DrawTimeline();
        if (compare) EditorGUILayout.LabelField($"A → B：移速 {baselineA.movement.moveSpeed:F1} → {draft.movement.moveSpeed:F1}；行走 FPS {baselineA.frames.PlaybackFps(true, baselineA.movement.moveSpeed):F1} → {draft.frames.PlaybackFps(true, draft.movement.moveSpeed):F1}；起步 {baselineA.movement.accelerationTime:F2}s → {draft.movement.accelerationTime:F2}s");
        EditorGUILayout.HelpBox("独立预览：网格 1 格 = 1 世界单位。移动和选帧复用游戏计算；碰撞、伤害、Buff 和最终镜头仲裁请在 Play 模式验收。", MessageType.None);
        EditorGUILayout.EndVertical(); EditorGUILayout.EndHorizontal();
    }

    void DrawSimpleAssets()
    {
        EditorGUI.BeginChangeCheck();
        var selected = (PlayerFrameSet)EditorGUILayout.ObjectField("帧素材", sourceFrames, typeof(PlayerFrameSet), false);
        if (EditorGUI.EndChangeCheck())
        {
            sourceFrames = selected;
            if (selected != null) { Undo.RecordObject(draft.frames, "读取帧素材"); CopyFrames(selected, draft.frames); frameList = null; }
            SaveDraft(); ResetSimulation();
        }
    }

    void SaveFrameDraft()
    {
        Undo.RecordObject(sourceFrames, "写回动画草稿"); CopyFrames(draft.frames, sourceFrames);
        EditorUtility.SetDirty(sourceFrames); AssetDatabase.SaveAssetIfDirty(sourceFrames);
        message = "帧资源已保存。";
    }

    void DrawAssets()
    {
        EditorGUILayout.LabelField("素材 / 预设", EditorStyles.boldLabel);
        sourceFrames = (PlayerFrameSet)EditorGUILayout.ObjectField("帧资源写回目标", sourceFrames, typeof(PlayerFrameSet), false);
        using (new EditorGUI.DisabledScope(sourceFrames == null))
            if (GUILayout.Button("从帧资源读取到草稿"))
            { Undo.RecordObject(draft.frames, "读取帧资源"); CopyFrames(sourceFrames, draft.frames); frameList = null; SaveDraft(); ApplyRuntime(); }
        loadPreset = (Player3CPreset)EditorGUILayout.ObjectField("配置预设", loadPreset, typeof(Player3CPreset), false);
        using (new EditorGUI.DisabledScope(loadPreset == null))
            if (GUILayout.Button("读取预设到草稿"))
            {
                Undo.RecordObject(draft, "读取3C预设"); Undo.RecordObject(draft.frames, "读取动画预设");
                draft.movement = Copy(loadPreset.movement); draft.melee = Copy(loadPreset.melee);
                draft.cameraTuning = Copy(loadPreset.cameraTuning);
                if (loadPreset.frames != null) CopyFrames(loadPreset.frames, draft.frames);
                frameList = null; SaveDraft(); ResetSimulation(); ApplyRuntime();
            }
        if (GUILayout.Button("载入建议起始值（保留素材和镜头）"))
        {
            Undo.RecordObject(draft, "建议移动参数"); Undo.RecordObject(draft.frames, "建议步频");
            draft.movement = new PlayerMovementTuning();
            draft.frames.idleFramesPerSecond = 9f; draft.frames.walkFramesPerSecond = 14f;
            draft.frames.referenceMoveSpeed = 6.5f; draft.frames.scaleWalkWithSpeed = true;
            draft.frames.directionHysteresis = 0.12f;
            SaveDraft(); ResetSimulation(); ApplyRuntime();
        }
        if (GUILayout.Button("读取战斗镜头到预览草稿"))
        { Undo.RecordObject(draft, "读取战斗镜头"); ReadBattlePreviewCamera(); SaveDraft(); ResetSimulation(); ApplyRuntime(); }
    }

    static readonly Dictionary<string, string> Labels = new Dictionary<string, string>
    {
        {"moveSpeed","基础移速"}, {"turnSpeed","转向响应"}, {"accelerationTime","起步时间（秒）"},
        {"decelerationTime","停步时间（秒）"}, {"reversalTime","反向响应（秒）"}, {"mouseInactiveThreshold","鼠标静止宽限（秒）"}, {"interpolate","物理插值"},
        {"duration1","第一段时长"}, {"duration2","第二段时长"}, {"duration3","第三段时长"},
        {"hit1","第一段命中进度"}, {"hit2","第二段命中进度"}, {"hit3","第三段命中进度"},
        {"lunge1","第一段突进距离"}, {"lunge2","第二段突进距离"}, {"lunge3","第三段突进距离"},
        {"queueStart","预输入起始进度"}, {"comboWindow","连击窗口（秒）"}, {"range","近战距离"},
        {"slamRadius","重击半径"}, {"slamOffset","重击偏移"}, {"arc","攻击夹角"},
        {"perspective","透视镜头"}, {"pitch","俯角"}, {"fieldOfView","视野 FOV"}, {"distance","镜头距离"},
        {"orthographicSize","正交尺寸"}, {"damping","跟随阻尼（秒）"}, {"deadZone","鼠标死区"},
        {"pointerOffset","鼠标最大偏移"}, {"responseExponent","鼠标响应曲线指数"}, {"pointerSmoothTime","鼠标平滑时间"},
        {"lookAhead","小镇前瞻距离"}, {"lookAheadSmoothTime","小镇前瞻平滑时间"}
    };
    static void DrawGroup(SerializedObject obj, string name, string title)
    {
        var group = obj.FindProperty(name);
        group.isExpanded = EditorGUILayout.Foldout(group.isExpanded, title, true);
        if (!group.isExpanded) return;
        EditorGUI.indentLevel++;
        var child = group.Copy(); var end = child.GetEndProperty();
        bool enter = true;
        while (child.NextVisible(enter) && !SerializedProperty.EqualContents(child, end))
        {
            enter = false;
            EditorGUILayout.PropertyField(child, new GUIContent(Labels.TryGetValue(child.name, out var label) ? label : child.displayName), true);
        }
        EditorGUI.indentLevel--;
    }

    void DrawFrames()
    {
        EditorGUILayout.Space(); EditorGUILayout.LabelField("帧动画草稿", EditorStyles.boldLabel);
        int selected = EditorGUILayout.Popup("编辑槽位", slot, SlotNames);
        if (selected != slot) { slot = selected; frameList = null; }
        if (frameObject == null || frameObject.targetObject != draft.frames) { frameObject = new SerializedObject(draft.frames); frameList = null; }
        frameObject.Update();
        EditorGUI.BeginChangeCheck();
        EditorGUILayout.PropertyField(frameObject.FindProperty("idleFramesPerSecond"), new GUIContent("待机 FPS（0 沿用）"));
        EditorGUILayout.PropertyField(frameObject.FindProperty("walkFramesPerSecond"), new GUIContent("行走 FPS（0 沿用）"));
        frameDetails = EditorGUILayout.Foldout(frameDetails, "尺寸 / 朝向等细调", true);
        if (frameDetails || advancedTools)
        foreach (var pair in new[] { ("framesPerSecond", "原始 / 死亡 FPS"), ("scaleWalkWithSpeed", "步频随实际速度变化"), ("referenceMoveSpeed", "步频参考移速"),
            ("directionHysteresis", "方向切换滞回"), ("sideFacesRight", "侧面素材朝右"), ("attackFacesRight", "攻击素材朝右"), ("referenceCanvasHeight", "统一画布高度（0 保持）") })
            EditorGUILayout.PropertyField(frameObject.FindProperty(pair.Item1), new GUIContent(pair.Item2));
        if (frameList == null || frameList.serializedProperty.propertyPath != Slots[slot])
        {
            frameList = new ReorderableList(frameObject, frameObject.FindProperty(Slots[slot]), true, true, true, true);
            frameList.drawHeaderCallback = r => EditorGUI.LabelField(r, "拖动行排序；多帧 / 文件夹拖到下方替换");
            frameList.elementHeight = 32;
            frameList.drawElementCallback = (r, i, active, focused) =>
            {
                r.height = 28; EditorGUI.LabelField(new Rect(r.x, r.y, 28, 28), (i + 1).ToString());
                EditorGUI.PropertyField(new Rect(r.x + 28, r.y, r.width - 28, 28), frameList.serializedProperty.GetArrayElementAtIndex(i), GUIContent.none);
            };
        }
        showFrameList = EditorGUILayout.Foldout(showFrameList, $"帧列表（{frameList.serializedProperty.arraySize} 帧，可拖动排序）", true);
        if (showFrameList) frameList.DoLayoutList();
        bool changed = EditorGUI.EndChangeCheck(); frameObject.ApplyModifiedProperties();
        Rect drop = GUILayoutUtility.GetRect(100, 42); GUI.Box(drop, "拖入 Sprite / 图集 / 帧文件夹 / 单个 .anim\n替换当前槽位，图片按数字自然排序");
        if (drop.Contains(Event.current.mousePosition) && (Event.current.type == EventType.DragUpdated || Event.current.type == EventType.DragPerform))
        {
            DragAndDrop.visualMode = DragAndDropVisualMode.Copy;
            if (Event.current.type == EventType.DragPerform)
            {
                DragAndDrop.AcceptDrag();
                Sprite[] sprites = CollectSprites(DragAndDrop.objectReferences);
                if (sprites.Length > 0)
                {
                    Undo.RecordObject(draft.frames, "替换动作帧");
                    frameObject.Update(); var array = frameObject.FindProperty(Slots[slot]); array.arraySize = sprites.Length;
                    for (int i = 0; i < sprites.Length; i++) array.GetArrayElementAtIndex(i).objectReferenceValue = sprites[i];
                    frameObject.ApplyModifiedProperties(); changed = true; ResetSimulation();
                    if (DragAndDrop.objectReferences.Length == 1 && DragAndDrop.objectReferences[0] is AnimationClip clip)
                    {
                        var keys = AnimationUtility.GetObjectReferenceCurveBindings(clip)
                            .Where(b => b.type == typeof(SpriteRenderer) && b.propertyName == "m_Sprite")
                            .SelectMany(b => AnimationUtility.GetObjectReferenceCurve(clip, b)).OrderBy(k => k.time).ToArray();
                        float interval = keys.Length > 1 ? keys[1].time - keys[0].time : 0f;
                        bool uniform = interval > 0f && keys.Zip(keys.Skip(1), (a, b) => Mathf.Abs((b.time - a.time) - interval)).All(d => d < 0.001f);
                        if (uniform && slot < 6)
                        {
                            if (slot < 3) draft.frames.idleFramesPerSecond = 1f / interval;
                            else draft.frames.walkFramesPerSecond = 1f / interval;
                        }
                        message = uniform ? "已按 .anim 的时间顺序提取帧；攻击时长仍由近战配置控制。"
                            : "已按 .anim 时间顺序提取帧；不等时停留和动画事件不会导入，请逐帧确认节奏。";
                    }
                }
                else message = "没有找到 Sprite；请先将图片的 Texture Type 设置为 Sprite。";
            }
            Event.current.Use();
        }
        var current = GetFrames(draft.frames, slot);
        string warning = ValidateFrames(current);
        if (warning != null) EditorGUILayout.HelpBox(warning, MessageType.Warning);
        if (changed) { SaveDraft(); ApplyRuntime(); }
    }

    internal static Sprite[] CollectSprites(UnityEngine.Object[] objects)
    {
        if (objects.Length == 1 && objects[0] is AnimationClip clip)
            return AnimationUtility.GetObjectReferenceCurveBindings(clip)
                .Where(b => b.type == typeof(SpriteRenderer) && b.propertyName == "m_Sprite")
                .SelectMany(b => AnimationUtility.GetObjectReferenceCurve(clip, b)).OrderBy(k => k.time)
                .Select(k => k.value as Sprite).ToArray();
        var result = new HashSet<Sprite>();
        foreach (var obj in objects)
        {
            if (obj is Sprite sprite) { result.Add(sprite); continue; }
            string path = AssetDatabase.GetAssetPath(obj);
            IEnumerable<string> paths = AssetDatabase.IsValidFolder(path)
                ? AssetDatabase.FindAssets("t:Texture2D", new[] { path }).Select(AssetDatabase.GUIDToAssetPath)
                : new[] { path };
            foreach (string p in paths)
                foreach (var s in AssetDatabase.LoadAllAssetsAtPath(p).OfType<Sprite>()) result.Add(s);
        }
        return result.OrderBy(s => NaturalKey(s.name), StringComparer.OrdinalIgnoreCase)
            .ThenBy(s => AssetDatabase.GetAssetPath(s), StringComparer.Ordinal).ToArray();
    }
    static string NaturalKey(string name) => Regex.Replace(name, @"\d+", m => m.Value.PadLeft(16, '0'));
    internal static string ValidateFrames(Sprite[] frames)
    {
        if (frames == null || frames.Length == 0) return "当前槽位为空；正式游戏会按既有规则回退待机。";
        if (frames.Any(s => s == null)) return "存在空帧，请补齐或删除。";
        if (frames.Distinct().Count() != frames.Length) return "存在重复帧，请确认是否有意延长停顿。";
        if (frames.Select(s => s.pixelsPerUnit).Distinct().Count() > 1) return "帧的 PPU 不一致，可能产生尺寸跳动。";
        if (frames.Select(s => s.pivot / s.rect.size).Distinct().Count() > 1) return "帧的归一化 Pivot 不一致，检查脚底漂移。";
        var numbers = frames.Select(s => Regex.Match(s.name, @"(\d+)(?=\D*$)")).ToArray();
        if (numbers.All(m => m.Success))
        {
            var n = numbers.Select(m => long.TryParse(m.Value, out long v) ? v : -1L).ToArray();
            if (n.Zip(n.Skip(1), (a, b) => b - a).Any(d => d != 1)) return "帧编号有缺口、重复或手动重排；请检查时间轴。";
        }
        return null;
    }
    static Sprite[] GetFrames(PlayerFrameSet f, int i) => i < 3 ? f.Locomotion(i, false)
        : i < 6 ? (i == 3 ? f.walkFront : i == 4 ? f.walkBack : f.walkSide)
        : i < 9 ? f.Attack(i - 6) : f.death;

    void DrawTimeline()
    {
        if (sandbox)
        {
            EditorGUILayout.LabelField($"路线时间 {clock:F2}s / 6s · B 速度 {simB.velocity.magnitude:F2} · 距离 {simB.distance:F2}");
            return;
        }
        var frames = GetFrames(draft.frames, slot); int count = frames != null ? frames.Length : 0;
        float duration = ClipDuration(draft, slot, count);
        float clipTime = slot == 9 ? Mathf.Min(clock, duration) : Mathf.Repeat(clock, duration);
        int index = Player3CMath.Frame(clipTime / duration, count, slot < 9);
        EditorGUILayout.BeginHorizontal();
        using (new EditorGUI.DisabledScope(count == 0))
        {
            if (GUILayout.Button("上一帧", GUILayout.Width(70))) { playing = false; clock = ((index + count - 1) % count + 0.01f) * duration / count; }
            int next = EditorGUILayout.IntSlider(index + 1, 1, Mathf.Max(1, count));
            if (next != index + 1) { playing = false; clock = (next - 1 + 0.01f) * duration / count; }
            if (GUILayout.Button("下一帧", GUILayout.Width(70))) { playing = false; clock = ((index + 1) % count + 0.01f) * duration / count; }
        }
        EditorGUILayout.EndHorizontal();
        EditorGUILayout.LabelField($"第 {index + 1}/{count} 帧 · 单次 {duration:F3}s" +
            (slot >= 6 && slot < 9 ? $" · 命中点 {HitFraction(draft, slot - 6):P0}（时间轴红线）" : ""));
        if (slot >= 6 && slot < 9)
        {
            Rect r = GUILayoutUtility.GetRect(10, 9); EditorGUI.DrawRect(r, new Color(0.2f, 0.2f, 0.2f));
            EditorGUI.DrawRect(new Rect(r.x + r.width * Mathf.Repeat(clock / duration, 1f), r.y, 2, r.height), Color.white);
            EditorGUI.DrawRect(new Rect(r.x + r.width * HitFraction(draft, slot - 6), r.y, 3, r.height), Color.red);
        }
    }
    static float HitFraction(Player3CPreset p, int step) => step == 0 ? p.melee.hit1 : step == 1 ? p.melee.hit2 : p.melee.hit3;
    static float ClipDuration(Player3CPreset p, int i, int count) => i >= 6 && i < 9
        ? Mathf.Max(0.05f, i == 6 ? p.melee.duration1 : i == 7 ? p.melee.duration2 : p.melee.duration3)
        : Mathf.Max(0.01f, count / (i == 9 ? Mathf.Max(1f, p.frames.framesPerSecond) : p.frames.PlaybackFps(i >= 3, p.movement.moveSpeed)));

    void DrawRuntime()
    {
        EditorGUILayout.Space(); EditorGUILayout.LabelField("运行时 Player", EditorStyles.boldLabel);
        player = (TopDownController)EditorGUILayout.ObjectField("目标", player, typeof(TopDownController), true);
        using (new EditorGUI.DisabledScope(!EditorApplication.isPlaying))
        {
            if (GUILayout.Button("绑定并读取当前 Player")) Bind();
            using (new EditorGUI.DisabledScope(boundPlayer == null))
                if (GUILayout.Button("解除绑定并恢复原参数")) Detach();
        }
        if (boundPlayer == null) return;
        EditorGUILayout.LabelField($"基础 {boundPlayer.CaptureMovementTuning().moveSpeed:F2} · Buff {boundPlayer.currentSpeedBonus:P0}");
        EditorGUILayout.LabelField($"目标 {boundPlayer.TargetMoveSpeed:F2} · 实际 {boundPlayer.ActualPlanarSpeed:F2}");
        EditorGUILayout.LabelField($"移动锁定：{boundPlayer.MovementLocked} · {boundVisual?.CurrentAction} · 帧 {(boundVisual != null ? boundVisual.CurrentFrame + 1 : 0)}");
        EditorGUILayout.HelpBox("已绑定：草稿改动自动生效。近战数值作用于当前全局 WeaponStatsManager。退出 Play 或关闭窗口会恢复；草稿留在 Library。", MessageType.Info);
    }
    void Bind()
    {
        Detach();
        if (player == null) player = FindObjectsOfType<TopDownController>().FirstOrDefault(p => p.isActiveAndEnabled);
        if (player == null || EditorUtility.IsPersistent(player)) { message = "请进入 Play 并选择场景内 Player。"; return; }
        boundPlayer = player; boundVisual = player.GetComponent<PlayerFrameVisual>();
        originalMovement = player.CaptureMovementTuning(); draft.movement = Copy(originalMovement);
        if (boundVisual != null)
        {
            originalFrames = boundVisual.frames;
            originalAnimationOverride = boundVisual.overrideAnimationTiming;
            if (originalFrames != null) { sourceFrames = originalFrames; CopyFrames(originalFrames, draft.frames); }
            boundVisual.frames = draft.frames;
            boundVisual.overrideAnimationTiming = false;
        }
        boundStats = WeaponStatsManager.Instance;
        if (boundStats != null)
        {
            originalMelee = PlayerMeleeTuning.Capture(boundStats); draft.melee = Copy(originalMelee);
            originalHitFractions = new Vector3(boundStats.meleeHitFraction1, boundStats.meleeHitFraction2, boundStats.meleeHitFraction3);
        }
        var camera = CameraService.Active != null ? CameraService.Active.Camera : Camera.main;
        boundCamera = camera != null ? camera.GetComponent<CameraFollow>() : null;
        if (boundCamera != null) draft.cameraTuning = boundCamera.CaptureTuning();
        lastCameraJson = null; frameList = null; SaveDraft();
        message = "已读取当前实际配置。修改左侧草稿即可实时试调；建议先记为 A。";
    }
    void ApplyRuntime()
    {
        if (!EditorApplication.isPlaying || boundPlayer == null) return;
        boundPlayer.ApplyMovementTuning(draft.movement);
        if (boundVisual != null) boundVisual.frames = draft.frames;
        if (boundStats != null) draft.melee.Apply(boundStats);
        string cameraJson = JsonUtility.ToJson(draft.cameraTuning);
        if (boundCamera != null && cameraJson != lastCameraJson)
        { boundCamera.ApplyTuning(Copy(draft.cameraTuning)); lastCameraJson = cameraJson; }
    }
    void Detach()
    {
        if (boundPlayer != null && originalMovement != null) boundPlayer.ApplyMovementTuning(originalMovement);
        if (boundVisual != null) { boundVisual.frames = originalFrames; boundVisual.overrideAnimationTiming = originalAnimationOverride; }
        if (boundStats != null && originalMelee != null)
        {
            originalMelee.Apply(boundStats);
            boundStats.meleeHitFraction1 = originalHitFractions.x; boundStats.meleeHitFraction2 = originalHitFractions.y; boundStats.meleeHitFraction3 = originalHitFractions.z;
        }
        if (boundCamera != null) boundCamera.ClearTuning();
        boundPlayer = null; boundVisual = null; boundStats = null; boundCamera = null; lastCameraJson = null;
    }

    void DrawSave()
    {
        EditorGUILayout.Space(); EditorGUILayout.LabelField("保存与写回（显式操作）", EditorStyles.boldLabel);
        if (GUILayout.Button("另存完整 3C 预设…"))
        {
            string path = EditorUtility.SaveFilePanelInProject("保存 3C 预设", "Player3CPreset", "asset", "包含移动、近战、镜头和独立帧资源");
            if (!string.IsNullOrEmpty(path))
            {
                var p = CreateInstance<Player3CPreset>(); p.movement = Copy(draft.movement); p.melee = Copy(draft.melee); p.cameraTuning = Copy(draft.cameraTuning);
                p.frames = Instantiate(draft.frames); p.frames.name = "Frames"; p.frames.hideFlags = HideFlags.None;
                AssetDatabase.CreateAsset(p, path); AssetDatabase.AddObjectToAsset(p.frames, p); EditorUtility.SetDirty(p); AssetDatabase.SaveAssets(); loadPreset = p;
            }
        }
        using (new EditorGUI.DisabledScope(EditorApplication.isPlaying))
        {
            using (new EditorGUI.DisabledScope(sourceFrames == null))
                if (GUILayout.Button("将动画草稿写回指定帧资源"))
                    SaveFrameDraft();
            if (GUILayout.Button("将移动参数写回选中 Player（场景或预制体）"))
            {
                var selected = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<TopDownController>() : null;
                if (selected == null) message = "请在 Hierarchy / Project 选中带 TopDownController 的 Player。";
                else { Undo.RecordObject(selected, "写回移动参数"); selected.ApplyMovementTuning(draft.movement); EditorUtility.SetDirty(selected); if (PrefabUtility.IsPartOfPrefabInstance(selected)) PrefabUtility.RecordPrefabInstancePropertyModifications(selected); AssetDatabase.SaveAssets(); }
            }
            if (GUILayout.Button("将近战参数写回选中 WeaponStatsManager"))
            {
                var selected = Selection.activeGameObject != null ? Selection.activeGameObject.GetComponent<WeaponStatsManager>() : null;
                if (selected == null) message = "请选中带 WeaponStatsManager 的对象；仅写回近战调参字段。";
                else { Undo.RecordObject(selected, "写回近战参数"); draft.melee.Apply(selected); EditorUtility.SetDirty(selected); if (PrefabUtility.IsPartOfPrefabInstance(selected)) PrefabUtility.RecordPrefabInstancePropertyModifications(selected); AssetDatabase.SaveAssets(); }
            }
            cameraSaveTarget = (CameraSourceProfile)EditorGUILayout.ObjectField("镜头写回目标", cameraSaveTarget, typeof(CameraSourceProfile), false);
            using (new EditorGUI.DisabledScope(cameraSaveTarget == null))
                if (GUILayout.Button("将镜头参数写回指定 Profile")) SaveCamera();
        }
        EditorGUILayout.HelpBox("先保存预设，停止 Play 后再按需写回正式对象。场景改动支持 Undo，随后保存场景；共享视角规范由原有场景镜头面板管理。", MessageType.None);
    }
    void SaveCamera()
    {
        var t = draft.cameraTuning; Undo.RecordObject(cameraSaveTarget, "写回镜头参数");
        cameraSaveTarget.orthographicSize = t.orthographicSize; cameraSaveTarget.damping = t.damping;
        if (cameraSaveTarget is DungeonCameraProfile d)
        { d.centerDeadZone = t.deadZone; d.maxPointerOffset = t.pointerOffset; d.responseExponent = t.responseExponent; d.pointerSmoothTime = t.pointerSmoothTime; }
        if (cameraSaveTarget is TownCameraProfile town) { town.lookAheadDistance = t.lookAhead; town.lookAheadSmoothTime = t.lookAheadSmoothTime; }
        if (cameraSaveTarget is DungeonPerspectiveProfile p)
        { p.distance = t.distance; if (p.viewStandard == null) { p.pitch = t.pitch; p.fieldOfView = t.fieldOfView; } else message = "镜头距离和跟随已写回；俯角/FOV 由共享 WorldViewStandard 控制，请通过原有镜头面板保存。"; }
        EditorUtility.SetDirty(cameraSaveTarget); AssetDatabase.SaveAssetIfDirty(cameraSaveTarget);
    }

    sealed class Simulation
    {
        public Vector3 position, velocity, cameraTarget, cameraVelocity, facing = Vector3.forward;
        Vector2 pointerOffset, pointerVelocity;
        public Quaternion rotation = Quaternion.identity;
        public float phase, distance;
        public int direction = 2;
        bool wasMoving;
        public void Step(Player3CPreset p, int scenario, float time, float dt, Vector2 pointer, int aimMode)
        {
            Vector3 input;
            switch (scenario)
            {
                case 1: input = time % 3f < 1.5f ? Vector3.right : Vector3.left; break;
                case 2: input = new Vector3(Mathf.Cos(time * 2f), 0, Mathf.Sin(time * 2f)); break;
                case 3: input = time % 3f < 1.5f ? Vector3.right : Vector3.zero; break;
                case 4: input = time % 1.2f < 0.6f ? Vector3.right : Vector3.left; break;
                case 5: input = time % 3f < 1.5f ? Vector3.right : Vector3.left; break;
                case 6: case 7: input = Vector3.zero; break;
                default: input = Vector3.right; break;
            }
            var m = p.movement;
            velocity = Player3CMath.StepVelocity(velocity, input, m.moveSpeed, m.accelerationTime, m.decelerationTime, m.reversalTime, dt);
            position += velocity * dt; distance += velocity.magnitude * dt;
            facing = scenario == 5 ? Vector3.forward : input.sqrMagnitude > 0f ? input : facing;
            if (aimMode == 1 && pointer.sqrMagnitude > 0.01f) facing = new Vector3(pointer.x, 0f, pointer.y).normalized;
            rotation = Player3CMath.StepFacing(rotation, facing, m.turnSpeed, dt);
            bool moving = velocity.magnitude > 0.05f;
            if (moving != wasMoving) phase = 0f;
            wasMoving = moving;
            Vector3 forward = rotation * Vector3.forward;
            direction = Player3CMath.Direction(forward.x, forward.z, direction, p.frames.directionHysteresis);
            var frames = p.frames.Locomotion(direction, moving);
            if (frames != null && frames.Length > 0) phase += dt * p.frames.PlaybackFps(moving, velocity.magnitude) / frames.Length;
            var camera = p.cameraTuning;
            float magnitude = pointer.magnitude;
            float strength = Mathf.InverseLerp(camera.deadZone, 1f, magnitude);
            Vector2 desired = magnitude > camera.deadZone ? pointer.normalized * Mathf.Pow(strength, camera.responseExponent) * camera.pointerOffset : Vector2.zero;
            pointerOffset = camera.pointerSmoothTime <= 0f ? desired : Vector2.SmoothDamp(pointerOffset, desired, ref pointerVelocity, camera.pointerSmoothTime, Mathf.Infinity, dt);
            var view = Quaternion.Euler(camera.pitch, 0, 0);
            var plane = CameraPlane.FromRotation(view, position);
            Vector3 target = position + plane.Right * pointerOffset.x + plane.Up * pointerOffset.y;
            cameraTarget = camera.damping.PositionSmoothTime <= 0f ? target : Vector3.SmoothDamp(cameraTarget, target,
                ref cameraVelocity, camera.damping.PositionSmoothTime, Mathf.Infinity, dt);
        }
    }

    void DrawPreview(Rect rect, Player3CPreset p, Simulation sim, ref PreviewStage stage, string title)
    {
        if (Event.current.type != EventType.Repaint || rect.width < 5 || rect.height < 5) return;
        if (stage == null) stage = new PreviewStage();
        int selected = slot; float phase = 0f; Vector3 pos = sandbox ? sim.position : Vector3.zero;
        if (sandbox)
        {
            selected = sim.velocity.magnitude > 0.05f ? sim.direction + 3 : sim.direction;
            phase = sim.phase;
            if (scenario == 6)
            {
                float total = Mathf.Max(0.05f, p.melee.duration1) + Mathf.Max(0.05f, p.melee.duration2) + Mathf.Max(0.05f, p.melee.duration3);
                float t = clock % total; int step = t < p.melee.duration1 ? 0 : t < p.melee.duration1 + p.melee.duration2 ? 1 : 2;
                float start = step == 0 ? 0f : step == 1 ? p.melee.duration1 : p.melee.duration1 + p.melee.duration2;
                selected = 6 + step; phase = (t - start) / ClipDuration(p, selected, 1);
                float lunge = step == 0 ? p.melee.lunge1 : step == 1 ? p.melee.lunge2 : p.melee.lunge3;
                pos += Vector3.right * lunge * Mathf.Clamp01(phase / Mathf.Max(0.001f, HitFraction(p, step)));
            }
            if (scenario == 7) { selected = 9; phase = clock / ClipDuration(p, 9, p.frames.death != null ? p.frames.death.Length : 0); }
        }
        var sprites = GetFrames(p.frames, selected); int count = sprites != null ? sprites.Length : 0;
        if (!sandbox) phase = clock / ClipDuration(p, selected, count);
        int index = Player3CMath.Frame(phase, count, selected < 9);
        bool flip = mirrored || (sandbox && sim.direction == 2 && (sim.rotation * Vector3.forward).x < 0f);
        if (sandbox && sim.direction == 2) flip ^= !p.frames.sideFacesRight;
        if (selected >= 6 && selected < 9) flip = mirrored ^ !p.frames.attackFacesRight;
        stage.Draw(rect, p, sprites, index, pos, flip, visualScale,
            sandbox && follow ? sim.cameraTarget : Vector3.zero, ghosts, null, !sandbox);
        GUI.Label(new Rect(rect.x + 10, rect.y + 8, rect.width - 20, 45), $"{title}\n{SlotNames[selected]} · {index + 1}/{count} · {p.movement.moveSpeed:F1} 单位/秒", EditorStyles.whiteLabel);
    }

    sealed class PreviewStage : IDisposable
    {
        readonly PreviewRenderUtility preview = new PreviewRenderUtility();
        readonly GameObject root;
        readonly SpriteRenderer sprite, ghost;
        readonly Transform spritePose, ghostPose;
        readonly PlayerSpriteAnchor spriteAnchor, ghostAnchor, authoredAnchor;
        readonly Material lineMaterial;
        readonly List<LineRenderer> grid = new List<LineRenderer>();
        public PreviewStage()
        {
            root = new GameObject("3C preview only") { hideFlags = HideFlags.HideAndDontSave };
            spritePose = new GameObject("Frame pose").transform; spritePose.SetParent(root.transform, false);
            ghostPose = new GameObject("Previous frame pose").transform; ghostPose.SetParent(root.transform, false);
            spriteAnchor = CreateAnchor(spritePose, "Sprite", out sprite);
            ghostAnchor = CreateAnchor(ghostPose, "Previous frame", out ghost);
            authoredAnchor = AssetDatabase.LoadAssetAtPath<GameObject>(PlayerPrefab)?.GetComponentInChildren<PlayerSpriteAnchor>(true);
            ghost.color = new Color(0.3f, 0.7f, 1f, 0.23f); ghost.sortingOrder = -1;
            lineMaterial = new Material(Shader.Find("Sprites/Default")) { hideFlags = HideFlags.HideAndDontSave };
            for (int i = 0; i < 47; i++)
            {
                var line = new GameObject("Grid").AddComponent<LineRenderer>(); line.transform.SetParent(root.transform);
                line.sharedMaterial = lineMaterial; line.positionCount = 2; line.startWidth = line.endWidth = i == 42 ? 0.035f : 0.015f;
                line.startColor = line.endColor = i == 42 ? Color.cyan : new Color(0.32f, 0.36f, 0.4f);
                grid.Add(line);
            }
            preview.AddSingleGO(root); preview.camera.nearClipPlane = 0.05f; preview.camera.farClipPlane = 300f;
            preview.camera.clearFlags = CameraClearFlags.SolidColor; preview.camera.backgroundColor = new Color(0.12f, 0.14f, 0.17f);
        }
        static PlayerSpriteAnchor CreateAnchor(Transform parent, string name, out SpriteRenderer renderer)
        {
            var node = new GameObject("SpriteAnchor"); node.transform.SetParent(parent, false);
            renderer = new GameObject(name).AddComponent<SpriteRenderer>(); renderer.transform.SetParent(node.transform, false);
            var anchor = node.AddComponent<PlayerSpriteAnchor>(); anchor.spriteRenderer = renderer; return anchor;
        }
        public void Draw(Rect rect, Player3CPreset p, Sprite[] frames, int index, Vector3 position, bool flip, float scale, Vector3 cameraTarget, bool showGhost, string capturePath = null, bool inspect = false)
        {
            var t = p.cameraTuning; Camera camera = preview.camera;
            Quaternion rotation = Quaternion.Euler(t.pitch, 0f, 0f);
            camera.orthographic = !t.perspective; camera.orthographicSize = Mathf.Max(0.1f, t.orthographicSize);
            camera.fieldOfView = t.fieldOfView; camera.aspect = rect.width / rect.height;
            camera.transform.SetPositionAndRotation(cameraTarget - rotation * Vector3.forward * Mathf.Max(1f, t.distance), rotation);
            sprite.sprite = frames != null && frames.Length > 0 ? frames[index] : null;
            sprite.flipX = flip; spritePose.SetPositionAndRotation(position, rotation);
            sprite.transform.localScale = Vector3.one * scale * p.frames.CanvasScale(sprite.sprite);
            spriteAnchor.normalizedAnchor = authoredAnchor != null ? authoredAnchor.normalizedAnchor : PlayerSpriteAnchor.DefaultAnchor;
            spriteAnchor.ApplyAlignment();
            if (inspect && frames != null && frames.Length > 0)
            {
                camera.orthographic = true;
                float height = 0.1f, width = 0.1f;
                foreach (var frame in frames)
                {
                    if (frame == null) continue;
                    float factor = scale * p.frames.CanvasScale(frame) / frame.pixelsPerUnit;
                    height = Mathf.Max(height, frame.rect.height * factor);
                    width = Mathf.Max(width, frame.rect.width * factor);
                }
                camera.orthographicSize = Mathf.Max(height, width / camera.aspect) * 0.65f;
                camera.transform.position += camera.transform.up * height * 0.3f;
            }
            ghost.enabled = showGhost && frames != null && frames.Length > 1;
            ghost.sprite = ghost.enabled ? frames[(index + frames.Length - 1) % frames.Length] : null;
            ghost.flipX = flip; ghostPose.SetPositionAndRotation(position - camera.transform.forward * 0.005f, rotation);
            ghost.transform.localScale = Vector3.one * scale * p.frames.CanvasScale(ghost.sprite);
            ghostAnchor.normalizedAnchor = spriteAnchor.normalizedAnchor;
            ghostAnchor.ApplyAlignment();
            float cx = Mathf.Floor(cameraTarget.x), cz = Mathf.Floor(cameraTarget.z);
            for (int i = 0; i < 21; i++)
            {
                grid[i].SetPosition(0, new Vector3(cx + i - 10, 0, cz - 10)); grid[i].SetPosition(1, new Vector3(cx + i - 10, 0, cz + 10));
                grid[i + 21].SetPosition(0, new Vector3(cx - 10, 0, cz + i - 10)); grid[i + 21].SetPosition(1, new Vector3(cx + 10, 0, cz + i - 10));
            }
            grid[42].enabled = showGhost;
            grid[42].SetPosition(0, position - Vector3.right * 0.6f + Vector3.up * 0.01f);
            grid[42].SetPosition(1, position + Vector3.right * 0.6f + Vector3.up * 0.01f);
            for (int i = 0; i < 4; i++) grid[43 + i].enabled = showGhost && sprite.sprite != null;
            if (sprite.sprite != null && showGhost)
            {
                var s = sprite.sprite;
                Vector2 min = -s.pivot / s.pixelsPerUnit, max = (s.rect.size - s.pivot) / s.pixelsPerUnit;
                var corners = new[] { new Vector3(min.x, min.y), new Vector3(max.x, min.y), new Vector3(max.x, max.y), new Vector3(min.x, max.y) };
                for (int i = 0; i < 4; i++)
                {
                    grid[43 + i].SetPosition(0, sprite.transform.TransformPoint(corners[i]));
                    grid[43 + i].SetPosition(1, sprite.transform.TransformPoint(corners[(i + 1) % 4]));
                }
            }
            if (capturePath != null)
            {
                preview.BeginStaticPreview(rect); preview.Render(true);
                var result = preview.EndStaticPreview(); File.WriteAllBytes(capturePath, result.EncodeToPNG()); DestroyImmediate(result);
            }
            else
            {
                preview.BeginPreview(rect, GUIStyle.none); preview.Render(true); Texture result = preview.EndPreview();
                GUI.DrawTexture(rect, result, ScaleMode.StretchToFill, false);
            }
        }
        public void Dispose() { preview.Cleanup(); if (lineMaterial != null) DestroyImmediate(lineMaterial); }
    }

    public static void CaptureAcceptancePreview()
    {
        var p = NewDraft(AssetDatabase.LoadAssetAtPath<PlayerFrameSet>(DefaultFrames));
        try
        {
            p.cameraTuning.orthographicSize = 3.5f;
            using (var stage = new PreviewStage())
                stage.Draw(new Rect(0, 0, 960, 640), p, p.frames.walkSide, 2, Vector3.zero,
                    false, 0.3f, Vector3.zero, true, "Library/Player3CWorkbench/preview.png");
        }
        finally { DisposeDraft(p); }
    }
}
