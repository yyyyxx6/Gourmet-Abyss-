using System;
using System.Linq;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;

// The scene/prefab Player remains the everyday tuning surface.
[CustomEditor(typeof(TopDownController)), CanEditMultipleObjects]
public sealed class PlayerTuningInspector : Editor
{
    static readonly string[] CommonFields = { "m_Script", "moveSpeed", "turnSpeed", "accelerationTime",
        "decelerationTime", "reversalTime", "interpolateMovement", "mouseInactiveThreshold" };
    bool responseDetails, animationDetails, otherSettings;

    public override bool RequiresConstantRepaint() => EditorApplication.isPlaying;

    public override void OnInspectorGUI()
    {
        serializedObject.Update();
        EditorGUILayout.LabelField("角色手感 · 直接调整", EditorStyles.boldLabel);
        Draw("moveSpeed", "移动速度"); Draw("turnSpeed", "转向响应");
        responseDetails = EditorGUILayout.Foldout(responseDetails, "起步 / 停步等细调", true);
        if (responseDetails)
        {
            EditorGUI.indentLevel++;
            Draw("accelerationTime", "起步时间（秒）"); Draw("decelerationTime", "停步时间（秒）");
            Draw("reversalTime", "反向响应（秒）"); Draw("mouseInactiveThreshold", "鼠标静止宽限（秒）");
            Draw("interpolateMovement", "物理插值"); EditorGUI.indentLevel--;
        }
        if (serializedObject.ApplyModifiedProperties())
            foreach (UnityEngine.Object obj in targets) Player3CWorkbench.ReleaseForInspector((TopDownController)obj);
        var controller = (TopDownController)target;
        if (targets.Length == 1)
        {
            DrawAnimation(controller.GetComponent<PlayerFrameVisual>());
            if (EditorApplication.isPlaying && !EditorUtility.IsPersistent(controller))
            {
                EditorGUILayout.LabelField($"实际速度 {controller.ActualPlanarSpeed:F2} / 目标 {controller.TargetMoveSpeed:F2}");
                if (GUILayout.Button("保留本次调整（退出 Play 后应用）")) PlayerTuningRetention.Remember(controller);
                EditorGUILayout.HelpBox("修改后直接回 Game 看效果。停止播放默认回退；需要保留时点击上方按钮。", MessageType.None);
            }
            else
            {
                EditorGUILayout.HelpBox(EditorUtility.IsPersistent(controller)
                    ? "这里修改预制体默认值；运行时请选 Hierarchy 中正在使用的 Player 看即时效果。"
                    : "运行后继续选中这个 Player，直接修改即可看效果。", MessageType.None);
                if (PlayerTuningRetention.HasRemembered && GUILayout.Button("应用上次保留的参数")) PlayerTuningRetention.PasteTo(controller);
            }
        }
        otherSettings = EditorGUILayout.Foldout(otherSettings, "其他设置（原有参数）", true);
        if (otherSettings)
        {
            serializedObject.Update(); DrawPropertiesExcluding(serializedObject, CommonFields);
            serializedObject.ApplyModifiedProperties();
        }
    }

    void Draw(string name, string label) => EditorGUILayout.PropertyField(serializedObject.FindProperty(name), new GUIContent(label));

    void DrawAnimation(PlayerFrameVisual visual)
    {
        if (visual == null) return;
        var settings = visual.CaptureAnimationTuning();
        EditorGUI.BeginChangeCheck();
        settings.walkFps = Mathf.Max(1f, EditorGUILayout.FloatField("行走动画 FPS", settings.walkFps));
        settings.idleFps = Mathf.Max(1f, EditorGUILayout.FloatField("待机动画 FPS", settings.idleFps));
        bool changed = EditorGUI.EndChangeCheck();
        animationDetails = EditorGUILayout.Foldout(animationDetails, "动画细调", true);
        if (animationDetails)
        {
            EditorGUI.BeginChangeCheck();
            EditorGUI.indentLevel++;
            settings.scaleWalkWithSpeed = EditorGUILayout.Toggle("步频随移速变化", settings.scaleWalkWithSpeed);
            settings.referenceMoveSpeed = Mathf.Max(0.1f, EditorGUILayout.FloatField("参考移速", settings.referenceMoveSpeed));
            settings.directionHysteresis = EditorGUILayout.Slider("方向切换滞回", settings.directionHysteresis, 0f, 0.4f);
            EditorGUI.indentLevel--;
            changed |= EditorGUI.EndChangeCheck();
        }
        if (changed)
        {
            Player3CWorkbench.ReleaseForInspector(visual.GetComponent<TopDownController>());
            Undo.RecordObject(visual, "调整 Player 动画播放"); visual.ApplyAnimationTuning(settings); MarkChanged(visual);
        }
        if (animationDetails && visual.overrideAnimationTiming && GUILayout.Button("恢复帧素材默认播放参数"))
        { Player3CWorkbench.ReleaseForInspector(visual.GetComponent<TopDownController>()); Undo.RecordObject(visual, "恢复帧素材播放参数"); visual.overrideAnimationTiming = false; MarkChanged(visual); }
        if (GUILayout.Button("美术：打开帧动画预览")) Player3CWorkbench.OpenAnimationPreview(visual.frames);
    }

    internal static void MarkChanged(Component component)
    {
        EditorUtility.SetDirty(component);
        if (PrefabUtility.IsPartOfPrefabInstance(component)) PrefabUtility.RecordPrefabInstancePropertyModifications(component);
        if (!EditorApplication.isPlaying && component.gameObject.scene.IsValid()
            && !EditorSceneManager.IsPreviewScene(component.gameObject.scene)) EditorSceneManager.MarkSceneDirty(component.gameObject.scene);
    }
}

[InitializeOnLoad]
internal static class PlayerTuningRetention
{
    const string Key = "GourmetAbyss.PlayerInspector.KeepTuning";
    const string TargetsKey = Key + ".EditTargets";
    [Serializable] sealed class EditTarget
    { public string id, name, scene, hierarchy; public bool active; }
    [Serializable] sealed class EditTargets { public EditTarget[] items; }
    [Serializable] sealed class Saved
    {
        public string objectId;
        public PlayerMovementTuning movement;
        public PlayerAnimationTuning animation;
        public bool overrideAnimation;
    }
    static PlayerTuningRetention() { EditorApplication.playModeStateChanged += OnPlayState; }
    internal static bool HasRemembered => !string.IsNullOrEmpty(SessionState.GetString(Key, ""));

    internal static void Remember(TopDownController player)
    {
        var visual = player.GetComponent<PlayerFrameVisual>();
        var data = new Saved
        {
            objectId = ResolveEditTarget(player),
            movement = player.CaptureMovementTuning(), animation = visual != null ? visual.CaptureAnimationTuning() : null,
            overrideAnimation = visual != null && visual.overrideAnimationTiming
        };
        SessionState.SetString(Key, JsonUtility.ToJson(data));
        Debug.Log("已记录 Player 手感参数；退出 Play 后应用到原场景对象，随后保存场景。", player);
    }

    static void OnPlayState(PlayModeStateChange state)
    {
        if (state == PlayModeStateChange.ExitingEditMode)
        {
            // The gameplay Player may move into DontDestroyOnLoad, changing its GlobalObjectId.
            var targets = Resources.FindObjectsOfTypeAll<TopDownController>()
                .Where(p => !EditorUtility.IsPersistent(p) && p.gameObject.scene.IsValid()
                    && !EditorSceneManager.IsPreviewScene(p.gameObject.scene))
                .Select(p => new EditTarget { id = GlobalObjectId.GetGlobalObjectIdSlow(p).ToString(),
                    name = p.name, scene = p.gameObject.scene.path, hierarchy = HierarchyPath(p.transform), active = p.gameObject.activeInHierarchy }).ToArray();
            SessionState.SetString(TargetsKey, JsonUtility.ToJson(new EditTargets { items = targets }));
        }
        if (state == PlayModeStateChange.EnteredEditMode) EditorApplication.delayCall += ApplyRemembered;
    }

    static string HierarchyPath(Transform transform)
        => transform.parent != null ? HierarchyPath(transform.parent) + "/" + transform.name : transform.name;

    static string ResolveEditTarget(TopDownController player)
    {
        string current = GlobalObjectId.GetGlobalObjectIdSlow(player).ToString();
        string json = SessionState.GetString(TargetsKey, "");
        if (string.IsNullOrEmpty(json)) return current;
        var items = JsonUtility.FromJson<EditTargets>(json)?.items;
        if (items == null) return current;
        var exact = items.Where(t => t.id == current || (t.scene == player.gameObject.scene.path && t.hierarchy == HierarchyPath(player.transform))).ToArray();
        if (exact.Length == 1) return exact[0].id;
        // Only infer the single active Player, never choose among ambiguous scene objects.
        var named = items.Where(t => t.name == player.name && t.active).ToArray();
        return named.Length == 1 ? named[0].id : current;
    }

    internal static void ApplyRemembered()
    {
        string json = SessionState.GetString(Key, ""); if (string.IsNullOrEmpty(json)) return;
        var data = JsonUtility.FromJson<Saved>(json);
        TopDownController target = null;
        if (GlobalObjectId.TryParse(data.objectId, out var id)) target = GlobalObjectId.GlobalObjectIdentifierToObjectSlow(id) as TopDownController;
        if (target == null)
        {
            // A dynamically spawned player has no edit-mode scene object. Keep the snapshot for manual paste.
            Debug.LogWarning("运行中的 Player 没有对应的编辑态对象。参数已保留，请选中目标 Player，点击“应用上次保留的参数”。");
            return;
        }
        ApplyTo(target, data); SessionState.EraseString(Key);
    }

    static void ApplyTo(TopDownController target, Saved data)
    {
        Undo.RecordObject(target, "保留运行时 Player 参数"); target.ApplyMovementTuning(data.movement); PlayerTuningInspector.MarkChanged(target);
        var visual = target.GetComponent<PlayerFrameVisual>();
        if (visual != null && data.animation != null)
        {
            Undo.RecordObject(visual, "保留运行时动画播放参数"); visual.ApplyAnimationTuning(data.animation);
            visual.overrideAnimationTiming = data.overrideAnimation; PlayerTuningInspector.MarkChanged(visual);
        }
    }

    [MenuItem("CONTEXT/TopDownController/应用上次保留的手感参数")]
    static void Paste(MenuCommand command)
        => PasteTo((TopDownController)command.context);

    internal static void PasteTo(TopDownController target)
    {
        string json = SessionState.GetString(Key, "");
        if (string.IsNullOrEmpty(json)) { Debug.Log("没有待应用的手感参数。"); return; }
        ApplyTo(target, JsonUtility.FromJson<Saved>(json));
        SessionState.EraseString(Key);
    }
}
