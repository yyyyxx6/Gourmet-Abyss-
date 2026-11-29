using System;
using System.IO;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

public static class PlayerInspectorAcceptance
{
    const string DirectoryPath = "Library/PlayerInspectorAcceptance";
    const string RetentionKey = "GourmetAbyss.PlayerInspector.KeepTuning";
    static int checks;
    static void Check(bool value, string reason) { checks++; if (!value) throw new Exception(reason); }
    static void Near(float a, float b, string reason) => Check(Mathf.Abs(a - b) < 0.001f, reason);

    [InitializeOnLoadMethod]
    static void RunIfRequested()
    {
        string request = DirectoryPath + "/run.request";
        if (!File.Exists(request)) return;
        File.Delete(request);
        EditorApplication.delayCall += Run;
    }

    [MenuItem("Tools/Player 2D/验证 Player 直接调参")]
    public static void Run()
    {
        checks = 0; Directory.CreateDirectory(DirectoryPath);
        string savedRetention = SessionState.GetString(RetentionKey, "");
        Scene preview = EditorSceneManager.NewPreviewScene();
        var root = new GameObject("Inspector tuning acceptance"); root.SetActive(false);
        SceneManager.MoveGameObjectToScene(root, preview);
        Editor inspector = null;
        var source = AssetDatabase.LoadAssetAtPath<PlayerFrameSet>("Assets/Modules/Player2D/LittleDevilFrames.asset");
        string originalFrames = EditorJsonUtility.ToJson(source);
        try
        {
            var player = root.AddComponent<TopDownController>();
            var visual = root.AddComponent<PlayerFrameVisual>(); visual.frames = source;
            inspector = Editor.CreateEditor(player);
            Check(inspector is PlayerTuningInspector, "Player uses the simplified Inspector");
            var serialized = new SerializedObject(player);
            serialized.FindProperty("moveSpeed").floatValue = 7.5f;
            serialized.FindProperty("turnSpeed").floatValue = 12f;
            serialized.ApplyModifiedPropertiesWithoutUndo();
            Near(player.TargetMoveSpeed, 7.5f, "Inspector move speed is read immediately");
            Near(player.CaptureMovementTuning().turnSpeed, 12f, "Inspector turn response is read immediately");
            Check(!visual.overrideAnimationTiming, "Existing Player inherits frame timing by default");
            var timing = visual.CaptureAnimationTuning();
            Near(timing.walkFps, source.PlaybackFps(true, source.referenceMoveSpeed), "Inherited FPS matches frame asset");
            timing.walkFps = 17; timing.idleFps = 8;
            visual.ApplyAnimationTuning(timing);
            Check(visual.overrideAnimationTiming, "Direct animation editing enables per-Player timing");
            Near(visual.PlaybackFps(true, timing.referenceMoveSpeed), 17, "Local walk FPS applies immediately");
            Near(visual.PlaybackFps(false, 0), 8, "Local idle FPS applies immediately");
            Check(visual.frames == source, "Animation tuning keeps the original frame reference");
            Check(EditorJsonUtility.ToJson(source) == originalFrames, "Local tuning never changes shared artwork");
            var captured = visual.CaptureAnimationTuning(); captured.walkFps = 99;
            Near(visual.PlaybackFps(true, timing.referenceMoveSpeed), 17, "Captured tuning is an independent copy");
            float deathDuration = visual.DeathDuration;
            visual.overrideAnimationTiming = false;
            Near(visual.PlaybackFps(true, source.referenceMoveSpeed), source.PlaybackFps(true, source.referenceMoveSpeed), "Restore-default action returns to resource FPS");
            Near(visual.DeathDuration, deathDuration, "Locomotion tuning does not change death duration");
            visual.ApplyAnimationTuning(timing);
            PlayerTuningRetention.Remember(player);
            Check(PlayerTuningRetention.HasRemembered, "Keep button stores parameters across domain reloads");
            player.ApplyMovementTuning(new PlayerMovementTuning()); visual.overrideAnimationTiming = false;
            PlayerTuningRetention.PasteTo(player);
            Near(player.TargetMoveSpeed, 7.5f, "Retained movement can be applied to a selected Player");
            Near(visual.PlaybackFps(true, timing.referenceMoveSpeed), 17, "Retained animation restores without touching frames");
            Check(!PlayerTuningRetention.HasRemembered, "Applied retention clears pending snapshot");
            Check(EditorJsonUtility.ToJson(source) == originalFrames, "Retention never modifies the shared frame asset");
            File.WriteAllText(DirectoryPath + "/result.txt", $"PASS: {checks} checks\n");
            Debug.Log($"PLAYER_INSPECTOR_ACCEPTANCE_PASS: {checks}");
        }
        catch (Exception e) { File.WriteAllText(DirectoryPath + "/result.txt", "FAIL: " + e); throw; }
        finally
        {
            if (inspector != null) UnityEngine.Object.DestroyImmediate(inspector);
            EditorSceneManager.ClosePreviewScene(preview);
            if (string.IsNullOrEmpty(savedRetention)) SessionState.EraseString(RetentionKey);
            else SessionState.SetString(RetentionKey, savedRetention);
        }
    }
}
