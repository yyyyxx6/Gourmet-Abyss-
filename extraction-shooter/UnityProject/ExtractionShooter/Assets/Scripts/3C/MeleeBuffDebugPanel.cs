#if UNITY_EDITOR
using UnityEditor;
using UnityEngine;
using UnityEngine.SceneManagement;
using UnityEngine.UI;

[DisallowMultipleComponent]
public sealed class MeleeBuffDebugPanel : MonoBehaviour
{
    private const float PanelWidth = 440f;
    private const float PopupDuration = 1f;
    private static readonly Color PanelColor = new Color(0.08f, 0.10f, 0.14f, 0.94f);
    private static readonly Color Highlight = new Color(1f, 0.78f, 0.32f);
    private static bool showDetails;

    private TopDownController controller;
    private RectTransform canvasRoot;
    private RectTransform panel;
    private Font font;
    private Text statsText;
    private Text criticalText;
    private Vector3 criticalPoint;
    private float criticalUntil;
    private float nextStatsRefresh;

    [RuntimeInitializeOnLoadMethod(RuntimeInitializeLoadType.SubsystemRegistration)]
    private static void ResetSelection() => showDetails = false;

    private void Awake()
    {
        controller = GetComponent<TopDownController>();
        font = AssetDatabase.LoadAssetAtPath<Font>("Assets/Font/HYPixel11pxU-2.ttf")
            ?? Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");

        var canvasObject = new GameObject("Melee Buff Debug Canvas", typeof(RectTransform),
            typeof(Canvas), typeof(CanvasScaler), typeof(GraphicRaycaster));
        if (gameObject.scene != canvasObject.scene)
            SceneManager.MoveGameObjectToScene(canvasObject, gameObject.scene);
        canvasRoot = canvasObject.GetComponent<RectTransform>();
        Canvas canvas = canvasObject.GetComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 32000;
        CanvasScaler scaler = canvasObject.GetComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1280f, 720f);
        scaler.matchWidthOrHeight = 0.5f;

        panel = Place(canvasRoot, "近战 Buff 调试", Vector2.one, new Vector2(-16f, -16f), new Vector2(PanelWidth, 72f));
        AddImage(panel, PanelColor).raycastTarget = false;
        AddText(panel, "近战 Buff 调试", 20, new Vector2(14f, -6f), new Vector2(PanelWidth - 28f, 26f));
        AddToggle();

        statsText = AddText(panel, "", 18, new Vector2(14f, -76f), new Vector2(PanelWidth - 28f, 128f));
        statsText.alignment = TextAnchor.UpperLeft;
        statsText.lineSpacing = 1.05f;

        criticalText = AddText(canvasRoot, "", 28, Vector2.zero, new Vector2(320f, 42f));
        criticalText.color = Highlight;
        criticalText.alignment = TextAnchor.MiddleCenter;
        criticalText.rectTransform.anchorMin = criticalText.rectTransform.anchorMax = new Vector2(0.5f, 0.5f);
        criticalText.rectTransform.pivot = new Vector2(0.5f, 0.5f);
        var outline = criticalText.gameObject.AddComponent<Outline>();
        outline.effectColor = new Color(0.10f, 0.06f, 0.04f, 1f);
        outline.effectDistance = new Vector2(2f, -2f);
        ClearCriticalHit();
        SetShowDetails(showDetails);
        canvasObject.SetActive(false);
    }

    private void AddToggle()
    {
        RectTransform row = Place(panel, "显示 Buff 与暴击提示", Vector2.up,
            new Vector2(12f, -35f), new Vector2(PanelWidth - 24f, 29f));
        Image hitArea = AddImage(row, new Color(0.17f, 0.21f, 0.28f));
        var toggle = row.gameObject.AddComponent<Toggle>();
        toggle.targetGraphic = hitArea;
        RectTransform box = Place(row, "复选框", Vector2.up, new Vector2(8f, -5f), new Vector2(19f, 19f));
        AddImage(box, new Color(0.39f, 0.44f, 0.52f)).raycastTarget = false;
        RectTransform fill = Place(box, "勾选", Vector2.up, new Vector2(3f, -3f), new Vector2(13f, 13f));
        toggle.graphic = AddImage(fill, Highlight);
        toggle.graphic.raycastTarget = false;
        toggle.isOn = showDetails;
        toggle.onValueChanged.AddListener(SetShowDetails);
        AddText(row, "显示 Buff 与暴击提示", 18, new Vector2(34f, 0f), new Vector2(PanelWidth - 64f, 29f));
    }

    private void SetShowDetails(bool value)
    {
        showDetails = value;
        panel.sizeDelta = new Vector2(PanelWidth, value ? 212f : 72f);
        statsText.gameObject.SetActive(value);
        if (value) RefreshStats();
        else ClearCriticalHit();
    }

    internal static void ReportCriticalHit(Transform fighter, Vector3 point, float damage, string attack)
    {
        if (!showDetails || damage <= 0f ||
            !fighter.TryGetComponent(out MeleeBuffDebugPanel debug) || !debug.controller.ShowMeleeBuffDebugPanel)
            return;

        debug.criticalPoint = point + Vector3.up * 0.65f;
        debug.criticalUntil = Time.unscaledTime + PopupDuration;
        debug.criticalText.text = $"暴击 {damage:0.##}   {attack}";
        debug.criticalText.gameObject.SetActive(true);
        debug.PositionCriticalHit();
    }

    private void LateUpdate()
    {
        bool visible = controller.ShowMeleeBuffDebugPanel;
        if (canvasRoot.gameObject.activeSelf != visible) canvasRoot.gameObject.SetActive(visible);
        if (!visible)
        {
            ClearCriticalHit();
            return;
        }
        if (!showDetails) return;

        if (Time.unscaledTime >= nextStatsRefresh) RefreshStats();
        if (criticalText.gameObject.activeSelf)
        {
            if (Time.unscaledTime >= criticalUntil) ClearCriticalHit();
            else PositionCriticalHit();
        }
    }

    private void RefreshStats()
    {
        nextStatsRefresh = Time.unscaledTime + 0.25f;
        var stats = WeaponStatsManager.Instance;
        if (stats == null)
        {
            statsText.text = "等待近战数值初始化";
            return;
        }

        float damageMultiplier = Mathf.Max(0f, stats.meleeDamageMultiplier);
        statsText.text =
            $"暴击率 {stats.EffectiveMeleeCriticalChance:0.##%}    暴击倍率 ×{stats.EffectiveMeleeCriticalMultiplier:0.##}\n" +
            $"三段伤害（暴击前） {stats.MeleeDamage(0) * damageMultiplier:0.##} / {stats.MeleeDamage(1) * damageMultiplier:0.##} / {stats.MeleeDamage(2) * damageMultiplier:0.##}\n" +
            $"三段耗时 {stats.MeleeDuration(0):0.##} / {stats.MeleeDuration(1):0.##} / {stats.MeleeDuration(2):0.##} 秒\n" +
            $"挥砍半径 {stats.MeleeAttackRadius(0):0.##}    角度 {stats.MeleeSwingAngle:0.#}°    下砸半径 {stats.MeleeAttackRadius(2):0.##}\n" +
            $"耐久上限 {stats.EffectiveMeleeDurabilityMax}    刀光 {stats.EffectiveMeleeBladeCount} 道\n" +
            $"刀光伤害 {stats.EffectiveMeleeBladeDamage:0.##}    射程 {stats.EffectiveMeleeBladeRange:0.##}    尺寸 ×{stats.EffectiveMeleeBladeSize:0.##}";
    }

    private void PositionCriticalHit()
    {
        Rect area = canvasRoot.rect;
        Vector2 position = new Vector2(0f, area.height * 0.26f);
        Camera camera = Camera.main;
        if (camera != null)
        {
            Vector3 screenPoint = camera.WorldToScreenPoint(criticalPoint);
            if (screenPoint.z > 0f && camera.pixelRect.Contains(screenPoint))
                RectTransformUtility.ScreenPointToLocalPointInRectangle(canvasRoot, screenPoint, null, out position);
        }

        float progress = 1f - Mathf.Clamp01((criticalUntil - Time.unscaledTime) / PopupDuration);
        position.y += Mathf.Lerp(8f, 32f, progress);
        float halfWidth = Mathf.Max(0f, (area.width - criticalText.rectTransform.rect.width) * 0.5f);
        float halfHeight = Mathf.Max(0f, (area.height - criticalText.rectTransform.rect.height) * 0.5f);
        criticalText.rectTransform.anchoredPosition = new Vector2(
            Mathf.Clamp(position.x, -halfWidth, halfWidth), Mathf.Clamp(position.y, -halfHeight, halfHeight));
    }

    private void ClearCriticalHit()
    {
        criticalUntil = 0f;
        criticalText.gameObject.SetActive(false);
    }

    private void OnDisable()
    {
        if (canvasRoot == null) return;
        canvasRoot.gameObject.SetActive(false);
        ClearCriticalHit();
    }

    private void OnDestroy()
    {
        if (canvasRoot != null) Destroy(canvasRoot.gameObject);
    }

    private static RectTransform Place(Transform parent, string name, Vector2 anchor, Vector2 position, Vector2 size)
    {
        var rect = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>();
        rect.SetParent(parent, false);
        rect.anchorMin = rect.anchorMax = rect.pivot = anchor;
        rect.anchoredPosition = position;
        rect.sizeDelta = size;
        return rect;
    }

    private static Image AddImage(RectTransform rect, Color color)
    {
        var image = rect.gameObject.AddComponent<Image>();
        image.color = color;
        return image;
    }

    private Text AddText(Transform parent, string value, int size, Vector2 position, Vector2 bounds)
    {
        var text = Place(parent, value.Length > 0 ? value : "提示文字", Vector2.up, position, bounds).gameObject.AddComponent<Text>();
        text.text = value;
        text.font = font;
        text.fontSize = size;
        text.color = Color.white;
        text.alignment = TextAnchor.MiddleLeft;
        text.raycastTarget = false;
        return text;
    }
}
#endif
