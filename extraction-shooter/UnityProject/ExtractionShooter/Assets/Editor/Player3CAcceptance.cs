using System;
using System.IO;
using System.Reflection;
using UnityEditor;
using UnityEngine;

// Batch: -executeMethod Player3CAcceptance.Run -quit (omit -nographics for the preview capture).
public static class Player3CAcceptance
{
    static int checks;
    static void Check(bool value, string message)
    { checks++; if (!value) throw new Exception(message); }
    static void Near(float a, float b, string message) => Check(Mathf.Abs(a - b) < 0.001f, message + $" ({a} vs {b})");
    public static void RunRuntime()
    {
        if (!EditorApplication.isPlaying) throw new InvalidOperationException("Enter Play first.");
        checks = 0;
        var window = EditorWindow.GetWindow<Player3CWorkbench>();
        const BindingFlags flags = BindingFlags.Instance | BindingFlags.NonPublic;
        var type = typeof(Player3CWorkbench);
        var draft = (Player3CPreset)type.GetField("draft", flags).GetValue(window);
        string saved = EditorJsonUtility.ToJson(draft), savedFrames = EditorJsonUtility.ToJson(draft.frames);
        var frameCopy = draft.frames;
        try
        {
            type.GetMethod("Bind", flags).Invoke(window, null);
            var player = (TopDownController)type.GetField("boundPlayer", flags).GetValue(window);
            Check(player != null, "bind active Player");
            var movement = player.CaptureMovementTuning(); string originalMovement = JsonUtility.ToJson(movement);
            var visual = player.GetComponent<PlayerFrameVisual>();
            var originalFrames = (PlayerFrameSet)type.GetField("originalFrames", flags).GetValue(window);
            Check(visual != null && visual.frames == draft.frames && visual.frames != originalFrames, "runtime uses independent frame clone");
            string originalArt = originalFrames != null ? EditorJsonUtility.ToJson(originalFrames) : null;
            var stats = WeaponStatsManager.Instance;
            float duration = stats != null ? stats.meleeDuration1 : 0f, hit = stats != null ? stats.meleeHitFraction1 : 0f;
            var cam = (CameraFollow)type.GetField("boundCamera", flags).GetValue(window);
            var sourceField = typeof(CameraFollow).GetField("_baseSource", flags);
            object source = cam != null ? sourceField.GetValue(cam) : null;
            draft.movement.moveSpeed += 1.5f; draft.frames.walkFramesPerSecond += 3f;
            draft.melee.duration1 += 0.1f; draft.cameraTuning.pointerOffset += 0.5f;
            type.GetMethod("ApplyRuntime", flags).Invoke(window, null);
            Near(player.CaptureMovementTuning().moveSpeed, movement.moveSpeed + 1.5f, "move speed hot applies");
            Check(player.GetComponent<Rigidbody>().interpolation == (draft.movement.interpolate ? RigidbodyInterpolation.Interpolate : RigidbodyInterpolation.None), "interpolation hot applies");
            if (stats != null) Near(stats.meleeDuration1, draft.melee.duration1, "melee config hot applies");
            if (cam != null) Check(!ReferenceEquals(source, sourceField.GetValue(cam)), "camera source refreshes");
            type.GetMethod("Detach", flags).Invoke(window, null);
            Check(JsonUtility.ToJson(player.CaptureMovementTuning()) == originalMovement, "movement restores exactly");
            Check(visual.frames == originalFrames, "original frame reference restored");
            if (originalFrames != null) Check(EditorJsonUtility.ToJson(originalFrames) == originalArt, "shared frame asset untouched");
            if (stats != null) { Near(stats.meleeDuration1, duration, "melee duration restores"); Near(stats.meleeHitFraction1, hit, "inherited hit sentinel restores"); }
            if (cam != null) Check(ReferenceEquals(source, sourceField.GetValue(cam)), "original camera source and smoothing state restored");
            File.WriteAllText("Library/Player3CWorkbench/runtime-acceptance.txt", $"PASS: {checks} runtime checks\n");
            Debug.Log($"PLAYER_3C_RUNTIME_ACCEPTANCE_PASS: {checks}");
        }
        catch (Exception e) { File.WriteAllText("Library/Player3CWorkbench/runtime-acceptance.txt", "FAIL: " + e); throw; }
        finally
        {
            type.GetMethod("Detach", flags).Invoke(window, null);
            EditorJsonUtility.FromJsonOverwrite(saved, draft); draft.frames = frameCopy;
            EditorJsonUtility.FromJsonOverwrite(savedFrames, frameCopy);
            type.GetMethod("SaveDraft", flags).Invoke(window, null);
        }
    }
    public static void Run()
    {
        checks = 0;
        Directory.CreateDirectory("Library/Player3CWorkbench");
        const string draftPath = "Library/Player3CWorkbench/draft.json";
        string draftBefore = File.Exists(draftPath) ? File.ReadAllText(draftPath) : null;
        var frames = ScriptableObject.CreateInstance<PlayerFrameSet>();
        var texture = new Texture2D(8, 8);
        var one = Sprite.Create(texture, new Rect(0, 0, 8, 8), Vector2.one * 0.5f); one.name = "frame_1";
        var two = Sprite.Create(texture, new Rect(0, 0, 8, 8), Vector2.one * 0.5f); two.name = "frame_2";
        var ten = Sprite.Create(texture, new Rect(0, 0, 8, 8), Vector2.one * 0.5f); ten.name = "frame_10";
        var clip = new AnimationClip();
        var root = new GameObject("3C acceptance");
        Player3CWorkbench window = null;
        try
        {
            Vector3 velocity = Vector3.zero;
            for (int i = 0; i < 4; i++) velocity = Player3CMath.StepVelocity(velocity, Vector3.right, 8, 0.08f, 0.06f, 0.06f, 0.02f);
            Near(velocity.x, 8, "0.08s reaches configured speed");
            for (int i = 0; i < 3; i++) velocity = Player3CMath.StepVelocity(velocity, Vector3.zero, 8, 0.08f, 0.06f, 0.06f, 0.02f);
            Near(velocity.magnitude, 0, "0.06s deceleration stops");
            velocity = Player3CMath.StepVelocity(Vector3.right * 8, Vector3.left, 8, 0.08f, 0.06f, 0.06f, 0.02f);
            Check(velocity.x < 8 && velocity.x > -8, "reverse is gradual");
            Near(Player3CMath.StepVelocity(Vector3.zero, Vector3.right, 8, 0, 0, 0, 0.02f).x, 8, "zero time preserves instant response");
            Check(Player3CMath.StepVelocity(Vector3.zero, Vector3.one, 8, 0, 0, 0, 0.02f).magnitude <= 8.001f, "diagonal input capped");
            Near(Player3CMath.StepVelocity(Vector3.right, Vector3.zero, 0, 0.08f, 0.06f, 0.06f, 0.02f).x, 2f / 3f, "zero target can decelerate");
            Check(Player3CMath.Direction(0.7f, 0.72f, 2, 0.1f) == 2, "hysteresis retains side");
            Check(Player3CMath.Direction(0.7f, 0.72f, 1, 0.1f) == 1, "hysteresis retains back");
            Check(Player3CMath.Direction(1, 0.1f, 1, 0.1f) == 2, "decisive direction switches");
            Near(Quaternion.Angle(Player3CMath.StepFacing(Quaternion.identity, Vector3.right, 10, 0.1f),
                Player3CMath.StepFacing(Player3CMath.StepFacing(Quaternion.identity, Vector3.right, 10, 0.05f), Vector3.right, 10, 0.05f)), 0, "turn response independent of update frequency");
            Check(Player3CMath.Frame(0.6f, 10, true) == 6 && Player3CMath.Frame(0.6f, 20, true) == 12, "phase retained across different direction lengths");
            Check(Player3CMath.Frame(2f, 10, false) == 9, "death holds final frame");
            Check(Player3CMath.Frame(2f, 0, true) == 0, "empty frames safe");
            frames.framesPerSecond = 9; Near(frames.PlaybackFps(true, 8), 9, "legacy FPS fallback");
            frames.walkFramesPerSecond = 12; frames.idleFramesPerSecond = 9; frames.scaleWalkWithSpeed = true;
            Near(frames.PlaybackFps(true, 8), 12, "reference step rate");
            Near(frames.PlaybackFps(true, 4), 6, "half speed step rate");
            Near(frames.PlaybackFps(true, 0), 0, "stationary walk does not advance");
            Near(frames.PlaybackFps(false, 0), 9, "idle independent of speed");
            var sorted = Player3CWorkbench.CollectSprites(new UnityEngine.Object[] { ten, two, one, two });
            Check(sorted.Length == 3 && sorted[0] == one && sorted[1] == two && sorted[2] == ten, "natural sort and deduplication");
            AnimationUtility.SetObjectReferenceCurve(clip, new EditorCurveBinding { path = "", type = typeof(SpriteRenderer), propertyName = "m_Sprite" },
                new[] { new ObjectReferenceKeyframe { time = 0f, value = ten }, new ObjectReferenceKeyframe { time = 0.1f, value = one }, new ObjectReferenceKeyframe { time = 0.2f, value = ten } });
            var imported = Player3CWorkbench.CollectSprites(new UnityEngine.Object[] { clip });
            Check(imported.Length == 3 && imported[0] == ten && imported[1] == one && imported[2] == ten, "AnimationClip preserves temporal order and intentional repetitions");
            Check(Player3CWorkbench.ValidateFrames(new[] { one, two }) == null, "contiguous frames valid");
            Check(Player3CWorkbench.ValidateFrames(new[] { one, ten }) != null, "missing frame number detected");
            Check(Player3CWorkbench.ValidateFrames(new[] { one, one }) != null, "duplicate frame detected");
            Check(Player3CWorkbench.ValidateFrames(new Sprite[] { null }) != null, "null frame detected");
            root.SetActive(false); var controller = root.AddComponent<TopDownController>();
            controller.ApplyMovementTuning(new PlayerMovementTuning());
            var movement = controller.CaptureMovementTuning();
            Near(movement.moveSpeed, 6.5f, "movement snapshot roundtrip");
            Near(movement.accelerationTime, 0.06f, "acceleration snapshot roundtrip");
            // The window must clone frames, persist a local draft, and keep production assets byte-identical.
            string path = "Assets/Modules/Player2D/LittleDevilFrames.asset";
            string before = File.ReadAllText(path);
            window = ScriptableObject.CreateInstance<Player3CWorkbench>();
            var draft = (Player3CPreset)typeof(Player3CWorkbench).GetField("draft", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(window);
            Check(draft != null && draft.frames != null && !EditorUtility.IsPersistent(draft.frames), "editor uses isolated frame copy");
            draft.frames.walkFramesPerSecond = 17f;
            typeof(Player3CWorkbench).GetMethod("SaveDraft", BindingFlags.Instance | BindingFlags.NonPublic).Invoke(window, null);
            Check(File.Exists("Library/Player3CWorkbench/draft.json"), "draft persisted");
            Check(File.ReadAllText(path) == before, "editing draft does not write production asset");
            Check(MonoScript.FromScriptableObject(draft) != null, "preset has a serializable MonoScript");
            UnityEngine.Object.DestroyImmediate(window); window = null;
            window = ScriptableObject.CreateInstance<Player3CWorkbench>();
            draft = (Player3CPreset)typeof(Player3CWorkbench).GetField("draft", BindingFlags.Instance | BindingFlags.NonPublic).GetValue(window);
            Near(draft.frames.walkFramesPerSecond, 17f, "draft survives window reopen");
            if (SystemInfo.graphicsDeviceType != UnityEngine.Rendering.GraphicsDeviceType.Null) Player3CWorkbench.CaptureAcceptancePreview();
            File.WriteAllText("Library/Player3CWorkbench/acceptance.txt", $"PASS: {checks} checks\n");
            Debug.Log($"PLAYER_3C_ACCEPTANCE_PASS: {checks}");
        }
        catch (Exception e) { File.WriteAllText("Library/Player3CWorkbench/acceptance.txt", "FAIL: " + e); throw; }
        finally
        {
            if (window != null) UnityEngine.Object.DestroyImmediate(window);
            UnityEngine.Object.DestroyImmediate(root); UnityEngine.Object.DestroyImmediate(frames);
            UnityEngine.Object.DestroyImmediate(one); UnityEngine.Object.DestroyImmediate(two); UnityEngine.Object.DestroyImmediate(ten); UnityEngine.Object.DestroyImmediate(texture);
            UnityEngine.Object.DestroyImmediate(clip);
            if (draftBefore != null) File.WriteAllText(draftPath, draftBefore);
            else if (File.Exists(draftPath)) File.Delete(draftPath);
        }
    }
}
