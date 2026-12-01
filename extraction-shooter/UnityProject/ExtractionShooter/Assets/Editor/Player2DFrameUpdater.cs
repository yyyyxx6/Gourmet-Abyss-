using System;
using System.Collections.Generic;
using System.IO;
using System.Linq;
using System.Security.Cryptography;
using System.Text;
using System.Text.RegularExpressions;
using UnityEditor;
using UnityEditor.SceneManagement;
using UnityEngine;
using UnityEngine.SceneManagement;

/// <summary>
/// Updates frame deliveries without running the scene/prefab migration.
/// Sources and gameplay configuration are never rewritten. Batch callers supply -quit.
/// </summary>
public static class Player2DFrameUpdater
{
    private const string Source = "Assets/NewVersion/character/小恶魔动画合集";
    private const string FrameSetPath = "Assets/Modules/Player2D/LittleDevilFrames.asset";
    private const string PrefabPath = "Assets/Prefabas/SceneItem/Player.prefab";
    private const string Evidence = "Library/AnimationUpdateEvidence";
    private const int PreviewSize = 320;
    private static readonly string[] FormalScenes =
    {
        "Assets/Scenes/UpGround.unity", "Assets/Scenes/Layer1.unity",
        "Assets/Scenes/Layer2.unity", "Assets/Scenes/Layer3.unity"
    };

    [Serializable]
    private sealed class SourceInfo
    {
        public string path;
        public string sha256;
        public int width, height;
        public int alphaMin = 255, alphaMax;
        public long transparentPixels, partialAlphaPixels, opaquePixels;
        public int visibleMinX, visibleMinY, visibleMaxX, visibleMaxY;
        public string[] correctedPlatformOverrides;
        public string spriteGuid;
        public int importedWidth, importedHeight;
        public string importedFormat;
    }

    [Serializable]
    private sealed class GroupInfo
    {
        public string slot, folder;
        public bool draft;
        public int count;
        public string[] paths;
        [NonSerialized] public Sprite[] sprites;
    }

    [Serializable]
    private sealed class PreviewInfo
    {
        public string file, slot, spritePath;
        public bool flipX;
        public int frameIndex;
        public Vector3 spriteScale;
        public Vector3 contactViewport;
    }

    [Serializable]
    private sealed class Report
    {
        public bool success;
        public string updatedAt, error;
        public string source = Source, frameSet = FrameSetPath, prefab = PrefabPath;
        public string frameSetGuidBefore, frameSetGuidAfter;
        public bool attacksAreDrafts;
        public int sourceFrameCount, boundFrameCount, deathFrameCount;
        public bool prefabInitialSpriteChanged;
        public string prefabInitialSpriteBefore, prefabInitialSpriteAfter;
        public bool sourceBytesUnchanged, importedCanvasSizesPreserved, formalScenesUnchanged;
        public string sceneStateBefore, sceneStateAfter;
        public float referenceCanvasHeight;
        public float idleFrontCanvasScale, walkFrontCanvasScale, walkBackCanvasScale;
        public bool canvasScaleChecksPassed;
        public bool previewNormalizesOnlySpriteScale = true;
        public string[] shaderErrors;
        public GroupInfo[] groups;
        public SourceInfo[] sourceFrames;
        public PreviewInfo[] previews;
        public string[] warnings;
    }

    [MenuItem("Tools/Player 2D/Update Frames and Preview")]
    public static void UpdateAndPreview()
    {
        Directory.CreateDirectory(Evidence);
        var report = new Report { updatedAt = DateTimeOffset.Now.ToString("o") };
        var sceneHashes = FormalScenes.Select(Hash).ToArray();
        report.sceneStateBefore = SceneState();
        var warnings = new List<string>();
        try
        {
            if (EditorApplication.isPlaying)
                throw new InvalidOperationException("Stop Play before updating frame assets.");
            var frameSet = AssetDatabase.LoadAssetAtPath<PlayerFrameSet>(FrameSetPath);
            if (frameSet == null) throw new InvalidOperationException("Existing PlayerFrameSet is missing; migration is not performed by this tool.");
            report.frameSetGuidBefore = AssetDatabase.AssetPathToGUID(FrameSetPath);
            report.groups = DiscoverGroups();
            string[] paths = report.groups.SelectMany(g => g.paths).ToArray();
            string[] allPng = Directory.GetFiles(Source, "*.png", SearchOption.AllDirectories)
                .Select(Normalize).OrderBy(p => p, StringComparer.Ordinal).ToArray();
            report.sourceFrameCount = allPng.Length;
            if (paths.Distinct().Count() != paths.Length)
                throw new InvalidOperationException("A source frame was assigned to multiple groups.");
            foreach (string unassigned in allPng.Except(paths)) warnings.Add("Unassigned PNG imported but not bound: " + unassigned);
            report.attacksAreDrafts = report.groups.Any(g => g.slot.StartsWith("attack", StringComparison.Ordinal) && g.draft);

            report.sourceFrames = allPng.Select(InspectSource).ToArray();
            foreach (SourceInfo source in report.sourceFrames)
            {
                ImportFrame(source);
                if (source.transparentPixels == 0 && source.partialAlphaPixels == 0)
                    warnings.Add("No transparent source pixels: " + source.path);
                if (source.alphaMax == 0) warnings.Add("Entirely transparent source frame: " + source.path);
            }

            foreach (GroupInfo group in report.groups)
            {
                group.sprites = group.paths.Select(AssetDatabase.LoadAssetAtPath<Sprite>).ToArray();
                if (group.sprites.Length == 0 || group.sprites.Any(s => s == null))
                    throw new InvalidOperationException("Missing imported Sprite in " + group.folder);
            }
            // Keep the GUID, FPS and orientation. The delivered mixed-size canvases share a 512px visual basis.
            frameSet.idleFront = report.groups[0].sprites;
            frameSet.idleBack = report.groups[1].sprites;
            frameSet.idleSide = report.groups[2].sprites;
            frameSet.walkFront = report.groups[3].sprites;
            frameSet.walkBack = report.groups[4].sprites;
            frameSet.walkSide = report.groups[5].sprites;
            frameSet.attack1 = report.groups[6].sprites;
            frameSet.attack2 = report.groups[7].sprites;
            frameSet.attack3 = report.groups[8].sprites;
            GroupInfo death = report.groups.FirstOrDefault(g => g.slot == "death");
            frameSet.death = death != null ? death.sprites : new Sprite[0];
            frameSet.referenceCanvasHeight = 512f;
            report.referenceCanvasHeight = frameSet.referenceCanvasHeight;
            report.idleFrontCanvasScale = frameSet.CanvasScale(frameSet.idleFront[0]);
            report.walkFrontCanvasScale = frameSet.CanvasScale(frameSet.walkFront[0]);
            report.walkBackCanvasScale = frameSet.CanvasScale(frameSet.walkBack[0]);
            report.canvasScaleChecksPassed = report.groups.SelectMany(g => g.sprites).All(s =>
                Mathf.Approximately(s.rect.height * frameSet.CanvasScale(s), frameSet.referenceCanvasHeight));
            if (!report.canvasScaleChecksPassed) throw new InvalidOperationException("FrameSet.CanvasScale did not preserve the configured display canvas height.");
            EditorUtility.SetDirty(frameSet);
            AssetDatabase.SaveAssetIfDirty(frameSet);
            report.frameSetGuidAfter = AssetDatabase.AssetPathToGUID(FrameSetPath);
            if (report.frameSetGuidAfter != report.frameSetGuidBefore)
                throw new InvalidOperationException("PlayerFrameSet GUID unexpectedly changed.");
            report.boundFrameCount = report.groups.Sum(g => g.sprites.Length);
            report.deathFrameCount = frameSet.death.Length;
            RepairInitialSprite(frameSet, report);
            report.previews = RenderPreviews(frameSet, report);
            report.importedCanvasSizesPreserved = report.sourceFrames.All(s => s.width == s.importedWidth && s.height == s.importedHeight);
            if (!report.importedCanvasSizesPreserved)
                throw new InvalidOperationException("An imported texture was resized; inspect platform override details.");
            if (report.shaderErrors.Length > 0)
                throw new InvalidOperationException("The player Sprite shader reported errors; see shaderErrors.");
            if (report.attacksAreDrafts) warnings.Add("One or more attack folders explicitly mark the artwork as draft; see groups[].draft.");
            if (report.deathFrameCount == 0) warnings.Add("Death artwork has not been delivered; death remains unbound.");
            warnings.Add("CSV timing, PlayerFrameSet FPS and gameplay/physics settings were not changed.");
            report.success = true;
        }
        catch (Exception error)
        {
            report.error = error.ToString();
            throw;
        }
        finally
        {
            report.sceneStateAfter = SceneState();
            report.formalScenesUnchanged = report.sceneStateBefore == report.sceneStateAfter &&
                FormalScenes.Select(Hash).SequenceEqual(sceneHashes);
            report.sourceBytesUnchanged = report.sourceFrames != null &&
                report.sourceFrames.All(s => Hash(s.path) == s.sha256);
            report.warnings = warnings.ToArray();
            report.success &= report.formalScenesUnchanged && report.sourceBytesUnchanged;
            File.WriteAllText(Evidence + "/frame-binding-result.json", JsonUtility.ToJson(report, true), Encoding.UTF8);
            if (report.success) Debug.Log("PLAYER_2D_FRAME_UPDATE_PASS: " + report.boundFrameCount + " Sprites bound; previews saved; formal scenes unchanged.");
            else Debug.LogError("PLAYER_2D_FRAME_UPDATE_FAILED: " + (report.error ?? "Source or scene state changed unexpectedly."));
        }
    }

    private static GroupInfo[] DiscoverGroups()
    {
        var groups = new List<GroupInfo>
        {
            Discover("idleFront", "待机正面"), Discover("idleBack", "待机背面"),
            Discover("idleSide", "待机侧面"), Discover("walkFront", "行走正面"),
            Discover("walkBack", "行走背面"), Discover("walkSide", Directory.GetDirectories(Source)
                .Any(p => Path.GetFileName(p).Contains("奔跑侧面序列")) ? "奔跑侧面序列" : "行走侧面"),
            Discover("attack1", "侧面普攻1"), Discover("attack2", "侧面普攻2"), Discover("attack3", "侧面普攻3")
        };
        if (Directory.GetDirectories(Source).Any(p => Path.GetFileName(p).Contains("死亡"))) groups.Add(Discover("death", "死亡"));
        return groups.ToArray();
    }

    private static GroupInfo Discover(string slot, string keyword)
    {
        string[] folders = Directory.GetDirectories(Source).Where(p => Path.GetFileName(p).Contains(keyword)).ToArray();
        if (folders.Length != 1) throw new InvalidOperationException("Expected one source folder for " + keyword);
        string[] files = Directory.GetFiles(folders[0], "*.png").Select(Normalize).OrderBy(FrameNumber).ToArray();
        if (files.Length == 0) throw new InvalidOperationException("No PNG frames in " + folders[0]);
        int[] numbers = files.Select(FrameNumber).ToArray();
        if (numbers.Distinct().Count() != files.Length || numbers.Zip(numbers.Skip(1), (a, b) => b - a).Any(d => d != 1))
            throw new InvalidOperationException("Frame sequence contains a duplicate or gap: " + folders[0]);
        bool draft = Path.GetFileName(folders[0]).Contains("草稿") || Path.GetFileName(folders[0]).IndexOf("draft", StringComparison.OrdinalIgnoreCase) >= 0;
        return new GroupInfo { slot = slot, folder = Normalize(folders[0]), count = files.Length, draft = draft, paths = files };
    }

    private static int FrameNumber(string path)
    {
        Match match = Regex.Match(Path.GetFileNameWithoutExtension(path), @"(\d+)(?=\D*$)");
        if (!match.Success) throw new InvalidOperationException("No sequence number in " + path);
        return int.Parse(match.Value);
    }

    private static SourceInfo InspectSource(string path)
    {
        var result = new SourceInfo { path = path, sha256 = Hash(path), visibleMinX = int.MaxValue, visibleMinY = int.MaxValue, visibleMaxX = -1, visibleMaxY = -1 };
        var texture = new Texture2D(2, 2, TextureFormat.RGBA32, false);
        try
        {
            if (!texture.LoadImage(File.ReadAllBytes(path))) throw new InvalidOperationException("PNG decode failed: " + path);
            result.width = texture.width; result.height = texture.height;
            Color32[] pixels = texture.GetPixels32();
            for (int i = 0; i < pixels.Length; i++)
            {
                byte alpha = pixels[i].a;
                result.alphaMin = Math.Min(result.alphaMin, alpha); result.alphaMax = Math.Max(result.alphaMax, alpha);
                if (alpha == 0) result.transparentPixels++;
                else
                {
                    if (alpha == 255) result.opaquePixels++; else result.partialAlphaPixels++;
                    int x = i % result.width, y = i / result.width;
                    result.visibleMinX = Math.Min(result.visibleMinX, x); result.visibleMaxX = Math.Max(result.visibleMaxX, x);
                    result.visibleMinY = Math.Min(result.visibleMinY, y); result.visibleMaxY = Math.Max(result.visibleMaxY, y);
                }
            }
        }
        finally { UnityEngine.Object.DestroyImmediate(texture); }
        return result;
    }

    private static void ImportFrame(SourceInfo source)
    {
        var importer = AssetImporter.GetAtPath(source.path) as TextureImporter;
        if (importer == null) throw new InvalidOperationException("Missing TextureImporter: " + source.path);
        importer.textureType = TextureImporterType.Sprite;
        importer.spriteImportMode = SpriteImportMode.Single;
        importer.spritePixelsPerUnit = 100f;
        importer.alphaSource = TextureImporterAlphaSource.FromInput;
        importer.alphaIsTransparency = true;
        importer.mipmapEnabled = false;
        importer.npotScale = TextureImporterNPOTScale.None;
        importer.filterMode = FilterMode.Bilinear;
        importer.textureCompression = TextureImporterCompression.Uncompressed;
        importer.crunchedCompression = false;
        int requiredSize = Mathf.NextPowerOfTwo(Math.Max(source.width, source.height));
        importer.maxTextureSize = Math.Max(importer.maxTextureSize, requiredSize);
        var settings = new TextureImporterSettings();
        importer.ReadTextureSettings(settings);
        settings.spriteAlignment = (int)SpriteAlignment.Center;
        settings.spritePivot = new Vector2(0.5f, 0.5f);
        importer.SetTextureSettings(settings);
        var corrected = new List<string>();
        foreach (string platform in new[] { "Standalone", "Android", "iPhone", "WebGL", "Windows Store Apps" })
        {
            TextureImporterPlatformSettings platformSettings = importer.GetPlatformTextureSettings(platform);
            if (!platformSettings.overridden) continue;
            platformSettings.maxTextureSize = Math.Max(platformSettings.maxTextureSize, requiredSize);
            platformSettings.format = TextureImporterFormat.RGBA32;
            platformSettings.textureCompression = TextureImporterCompression.Uncompressed;
            platformSettings.crunchedCompression = false;
            importer.SetPlatformTextureSettings(platformSettings);
            corrected.Add(platform + ": preserve source canvas and RGBA pixels");
        }
        source.correctedPlatformOverrides = corrected.ToArray();
        importer.SaveAndReimport();
        Sprite sprite = AssetDatabase.LoadAssetAtPath<Sprite>(source.path);
        if (sprite == null) throw new InvalidOperationException("Sprite import failed: " + source.path);
        source.spriteGuid = AssetDatabase.AssetPathToGUID(source.path);
        source.importedWidth = sprite.texture.width; source.importedHeight = sprite.texture.height;
        source.importedFormat = sprite.texture.format.ToString();
        if (source.width != source.importedWidth || source.height != source.importedHeight)
            throw new InvalidOperationException("Import resized source canvas: " + source.path);
    }

    private static void RepairInitialSprite(PlayerFrameSet frames, Report report)
    {
        GameObject contents = PrefabUtility.LoadPrefabContents(PrefabPath);
        try
        {
            PlayerFrameVisual visual = contents.GetComponent<PlayerFrameVisual>();
            SpriteRenderer renderer = visual != null ? visual.spriteRenderer : null;
            if (renderer == null || visual == null || visual.frames != frames)
                throw new InvalidOperationException("Existing Player prefab visual/frame-set binding is missing; not running migration.");
            report.prefabInitialSpriteBefore = renderer.sprite != null ? AssetDatabase.GetAssetPath(renderer.sprite) : "Missing";
            report.prefabInitialSpriteAfter = AssetDatabase.GetAssetPath(frames.idleFront[0]);
            report.prefabInitialSpriteChanged = renderer.sprite != frames.idleFront[0];
            if (report.prefabInitialSpriteChanged)
            {
                renderer.sprite = frames.idleFront[0];
                renderer.GetComponentInParent<PlayerSpriteAnchor>()?.ApplyAlignment();
                if (PrefabUtility.SaveAsPrefabAsset(contents, PrefabPath) == null)
                    throw new InvalidOperationException("Could not save the repaired initial Sprite reference.");
            }
        }
        finally { PrefabUtility.UnloadPrefabContents(contents); }
    }

    private static PreviewInfo[] RenderPreviews(PlayerFrameSet frames, Report report)
    {
        Scene preview = EditorSceneManager.NewPreviewScene();
        RenderTexture target = null;
        Texture2D readback = null;
        Material guideMaterial = null;
        RenderTexture previous = RenderTexture.active;
        try
        {
            var prefab = AssetDatabase.LoadAssetAtPath<GameObject>(PrefabPath);
            var player = (GameObject)PrefabUtility.InstantiatePrefab(prefab, preview);
            player.transform.SetPositionAndRotation(Vector3.zero, Quaternion.identity);
            var visual = player.GetComponent<PlayerFrameVisual>();
            SpriteRenderer renderer = visual.spriteRenderer;
            Transform art = renderer.transform;
            Vector3 authoredScale = art.localScale;
            foreach (Renderer other in player.GetComponentsInChildren<Renderer>(true)) other.enabled = other == renderer;
            foreach (Canvas canvas in player.GetComponentsInChildren<Canvas>(true)) canvas.enabled = false;
            foreach (ParticleSystem particles in player.GetComponentsInChildren<ParticleSystem>(true)) particles.Stop(true, ParticleSystemStopBehavior.StopEmittingAndClear);
            var cameraObject = new GameObject("Frame delivery preview camera");
            SceneManager.MoveGameObjectToScene(cameraObject, preview);
            Camera camera = cameraObject.AddComponent<Camera>();
            camera.scene = preview;
            camera.transform.rotation = Quaternion.Euler(45f, 0f, 0f);
            player.transform.Find("VisualRoot2D").rotation = camera.transform.rotation;
            camera.orthographic = true; camera.nearClipPlane = 0.1f; camera.farClipPlane = 100f;
            camera.clearFlags = CameraClearFlags.SolidColor;
            camera.backgroundColor = new Color(0.82f, 0.85f, 0.88f, 1f);
            camera.allowHDR = false; camera.allowMSAA = false;
            FrameCamera(camera, renderer, authoredScale, frames);
            target = new RenderTexture(PreviewSize, PreviewSize, 24, RenderTextureFormat.ARGB32);
            camera.targetTexture = target;
            readback = new Texture2D(PreviewSize, PreviewSize, TextureFormat.RGB24, false);

            var guide = new GameObject("Authored player contact guide");
            SceneManager.MoveGameObjectToScene(guide, preview);
            var line = guide.AddComponent<LineRenderer>();
            guideMaterial = new Material(Shader.Find("Sprites/Default"));
            line.sharedMaterial = guideMaterial; line.useWorldSpace = true; line.positionCount = 2;
            line.startWidth = line.endWidth = 0.012f;
            line.startColor = line.endColor = new Color(0.2f, 0.45f, 0.65f, 1f); line.sortingOrder = 1000;
            Vector3 contact = player.transform.position - camera.transform.forward * 0.02f;
            line.SetPosition(0, contact - camera.transform.right * 0.35f);
            line.SetPosition(1, contact + camera.transform.right * 0.35f);

            GroupInfo[] groups = report.groups.Where(g => g.slot == "idleFront" || g.slot == "idleSide" ||
                g.slot == "walkFront" || g.slot == "walkBack" || g.slot.StartsWith("attack", StringComparison.Ordinal)).ToArray();
            var results = new List<PreviewInfo>();
            foreach (GroupInfo group in groups)
            {
                int index = group.slot.StartsWith("attack", StringComparison.Ordinal) ? group.sprites.Length / 2 : 0;
                Sprite sprite = group.sprites[index];
                foreach (bool flip in new[] { false, true })
                {
                    renderer.sprite = sprite; renderer.flipX = flip; renderer.color = Color.white;
                    art.localScale = authoredScale * frames.CanvasScale(sprite);
                    renderer.GetComponentInParent<PlayerSpriteAnchor>()?.ApplyAlignment();
                    camera.Render(); camera.Render(); // Warm the SRP camera before capturing the evidence.
                    RenderTexture.active = target;
                    readback.ReadPixels(new Rect(0, 0, PreviewSize, PreviewSize), 0, 0); readback.Apply();
                    string file = Evidence + "/" + group.slot + "-middle-" + (flip ? "mirrored" : "source") + ".png";
                    File.WriteAllBytes(file, readback.EncodeToPNG());
                    results.Add(new PreviewInfo
                    {
                        file = file, slot = group.slot, spritePath = AssetDatabase.GetAssetPath(sprite), flipX = flip,
                        frameIndex = index, spriteScale = art.localScale, contactViewport = camera.WorldToViewportPoint(player.transform.position)
                    });
                }
            }
            report.shaderErrors = ShaderUtil.GetShaderMessages(renderer.sharedMaterial.shader)
                .Where(m => m.severity.ToString() == "Error").Select(m => m.message).ToArray();
            return results.ToArray();
        }
        finally
        {
            RenderTexture.active = previous;
            if (target != null) UnityEngine.Object.DestroyImmediate(target);
            if (readback != null) UnityEngine.Object.DestroyImmediate(readback);
            if (guideMaterial != null) UnityEngine.Object.DestroyImmediate(guideMaterial);
            EditorSceneManager.ClosePreviewScene(preview);
        }
    }

    private static void FrameCamera(Camera camera, SpriteRenderer renderer, Vector3 authoredScale, PlayerFrameSet frames)
    {
        Transform art = renderer.transform;
        Sprite initialSprite = renderer.sprite;
        var anchor = renderer.GetComponentInParent<PlayerSpriteAnchor>();
        float minX = float.MaxValue, minY = float.MaxValue, maxX = float.MinValue, maxY = float.MinValue;
        foreach (Sprite sprite in new[] { frames.idleFront, frames.idleSide, frames.walkFront, frames.walkBack,
            frames.attack1, frames.attack2, frames.attack3 }.SelectMany(s => s))
        {
            renderer.sprite = sprite;
            art.localScale = authoredScale * frames.CanvasScale(sprite);
            anchor?.ApplyAlignment();
            foreach (Vector2 pixel in new[] { Vector2.zero, sprite.rect.size })
            {
                Vector2 local = (pixel - sprite.pivot) / sprite.pixelsPerUnit;
                Vector3 corner = art.TransformPoint(new Vector3(local.x, local.y, 0f));
                float x = Vector3.Dot(corner, camera.transform.right), y = Vector3.Dot(corner, camera.transform.up);
                minX = Mathf.Min(minX, x); maxX = Mathf.Max(maxX, x);
                minY = Mathf.Min(minY, y); maxY = Mathf.Max(maxY, y);
            }
        }
        camera.orthographicSize = Mathf.Max(maxX - minX, maxY - minY) * 0.575f;
        camera.transform.position = camera.transform.right * ((minX + maxX) * 0.5f) +
            camera.transform.up * ((minY + maxY) * 0.5f) - camera.transform.forward * 10f;
        renderer.sprite = initialSprite;
        art.localScale = authoredScale;
        anchor?.ApplyAlignment();
    }

    private static string SceneState()
    {
        var states = new List<string>();
        for (int i = 0; i < SceneManager.sceneCount; i++)
        {
            Scene scene = SceneManager.GetSceneAt(i);
            states.Add(scene.path + ":" + scene.name + ":" + scene.isLoaded + ":" + scene.isDirty + ":" + (scene == SceneManager.GetActiveScene()));
        }
        return string.Join(";", states);
    }

    private static string Normalize(string path) => path.Replace('\\', '/');
    private static string Hash(string path)
    {
        using (SHA256 sha = SHA256.Create())
            return BitConverter.ToString(sha.ComputeHash(File.ReadAllBytes(path))).Replace("-", "").ToLowerInvariant();
    }
}
