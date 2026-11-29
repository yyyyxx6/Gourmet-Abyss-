using System.Collections.Generic;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

/// <summary>Battle presentation only. Values and inventory actions remain owned by existing managers.</summary>
[DefaultExecutionOrder(100)]
public sealed class CombatHUD : MonoBehaviour
{
    public Texture2D health, healthBackground, healthFrame, healthTip, portrait, portraitFrame;
    public Texture2D weaponBackground, weaponFrame, durability, magazine, reserve, weaponBarFrame;
    public Texture2D meleeIcon, rangedIcon, backpack, backpackIcon;
    public Texture2D goldIcon;
    public Vector2 meleeSourceSize = new Vector2(146, 65);
    public Vector2 rangedSourceSize = new Vector2(160, 50);
    private RectTransform healthRoot, bagRoot, bagBody, grid;
    private RawImage healthFill, durabilityFill, magazineFill, reserveFill;
    private Image warning;
    private Text healthText, ammoText, fullText;
    private CanvasGroup healthGroup;
    private RectTransform healthMarker;
    private GameObject content;
    private bool expanded, wasFull, wasBattle;
    private int previousCount = -1;
    private readonly List<Image> slotIcons = new List<Image>();
    private readonly List<Text> slotCounts = new List<Text>();
    private readonly List<Sprite> ownedSprites = new List<Sprite>();
    private readonly Dictionary<Graphic, bool> hiddenGraphics = new Dictionary<Graphic, bool>();
    private readonly Dictionary<UITapBounce, bool> oldTaps = new Dictionary<UITapBounce, bool>();
    private readonly List<Graphic> oldBattleGraphics = new List<Graphic>();
    private Vector2 healthPosition = new Vector2(0, 68);
    private InventoryManager displayedInventory;
    private Image currencyImage;
    private Sprite previousCurrencySprite;
    private bool previousCurrencyAspect;
    // Source sizes and the row positions in the weapon HUD reference, in design pixels.
    private const float WeaponFrameHeight = 79f;
    private const float WeaponRowHeight = 20f;
    private const float FirstWeaponDividerDepth = 24f;
    private const float WeaponFillWidth = 187f;
    private const float WeaponFillHeight = 24f;
    private const float WeaponDividerHeight = 6f;
    private static readonly Rect WeaponDividerUv = new Rect(0, 1f / 28, 1, WeaponDividerHeight / 28);

    private struct FillLayout
    {
        public Vector2 size, position;
        public Rect uv;
    }
    private readonly Dictionary<RawImage, FillLayout> fillLayouts = new Dictionary<RawImage, FillLayout>();

    private void Awake()
    {
        var canvas = gameObject.AddComponent<Canvas>();
        canvas.renderMode = RenderMode.ScreenSpaceOverlay;
        canvas.sortingOrder = 30;
        var scaler = gameObject.AddComponent<CanvasScaler>();
        scaler.uiScaleMode = CanvasScaler.ScaleMode.ScaleWithScreenSize;
        scaler.referenceResolution = new Vector2(1920, 1080);
        scaler.matchWidthOrHeight = 0.5f;
        gameObject.AddComponent<GraphicRaycaster>();
        var root = (RectTransform)transform;
        content = Rect("Content", root, Vector2.zero, Vector2.zero, Vector2.zero).gameObject;
        Stretch((RectTransform)content.transform);
        warning = Panel("Low health screen", content.transform, new Color(1, 0, 0, 0));
        Stretch(warning.rectTransform);

        healthRoot = Rect("Health", content.transform, new Vector2(.5f, 0), healthPosition, new Vector2(670, 100));
        healthGroup = healthRoot.gameObject.AddComponent<CanvasGroup>();
        Art("Background", healthRoot, healthBackground, new Vector2(36, 0), new Vector2(582, 26));
        healthFill = Art("Health fill", healthRoot, health, new Vector2(36, 0), new Vector2(582, 26));
        Art("Frame", healthRoot, healthFrame, new Vector2(36, 0), new Vector2(592, 31));
        healthMarker = Art("Health marker", healthRoot, healthTip, new Vector2(327, 0), new Vector2(16, 35)).rectTransform;
        Art("Portrait", healthRoot, portrait, new Vector2(-296, 0), new Vector2(98, 98));
        Art("Portrait frame", healthRoot, portraitFrame, new Vector2(-296, 0), new Vector2(104, 104));
        healthText = Label("Health value", healthRoot, new Vector2(36, 0), new Vector2(560, 30), 22);

        var weapons = Rect("Weapons", content.transform, new Vector2(1, 0), new Vector2(-270, 94), new Vector2(464, 152));
        durabilityFill = Weapon(weapons, "Melee", new Vector2(-120, 0), meleeIcon, meleeSourceSize, durability, false, out _);
        magazineFill = Weapon(weapons, "Ranged", new Vector2(120, 0), rangedIcon, rangedSourceSize, magazine, true, out var ranged);
        ammoText = Label("Ammo value", ranged, new Vector2(76, -56), new Vector2(110, 28), 20);
        ammoText.rectTransform.pivot = new Vector2(1, 0);
        ammoText.alignment = TextAnchor.LowerRight;

        bagRoot = Rect("Backpack", content.transform, Vector2.one, new Vector2(-32, -30), new Vector2(140, 90));
        bagRoot.pivot = Vector2.one;
        var toggle = Art("Toggle backpack", bagRoot, backpackIcon, new Vector2(0, 0), new Vector2(72, 64));
        toggle.rectTransform.anchorMin = toggle.rectTransform.anchorMax = new Vector2(.5f, .5f);
        toggle.raycastTarget = true;
        toggle.gameObject.AddComponent<Button>().onClick.AddListener(ToggleBackpack);
        var hint = Label("TAB hint", bagRoot, new Vector2(0, -48), new Vector2(130, 28), 23);
        hint.text = "TAB";
        bagBody = Rect("Scroll", bagRoot, new Vector2(1, 0), new Vector2(0, -16), new Vector2(200, 200));
        bagBody.pivot = Vector2.one;
        var paper = bagBody.gameObject.AddComponent<Image>();
        paper.sprite = FullSprite(backpack, new Vector4(65, 65, 65, 80));
        paper.type = Image.Type.Sliced;
        paper.raycastTarget = false;
        // Cover the baked example slots; fixed-size runtime slots are drawn over the parchment.
        var inside = Panel("Parchment", bagBody, new Color(.85f, .77f, .60f));
        Stretch(inside.rectTransform); inside.rectTransform.offsetMin = new Vector2(42, 40); inside.rectTransform.offsetMax = new Vector2(-42, -40);
        grid = Rect("Slots", bagBody, new Vector2(.5f, 1), new Vector2(0, -42), Vector2.zero);
        grid.pivot = new Vector2(.5f, 1);
        fullText = Label("Backpack full", bagBody, new Vector2(0, -20), new Vector2(300, 32), 26);
        fullText.rectTransform.anchorMin = fullText.rectTransform.anchorMax = new Vector2(.5f, 0);
        fullText.text = "背包已满";
        fullText.color = new Color(1f, .35f, .2f);
        SetExpanded(false);
        content.SetActive(false);
        ApplyCurrencyIcon();
    }

    private RawImage Weapon(Transform parent, string name, Vector2 position, Texture2D icon, Vector2 sourceSize, Texture2D bar, bool ranged, out RectTransform root)
    {
        root = Rect(name, parent, new Vector2(.5f, .5f), position, new Vector2(224, 152));
        // The outer frame supplies the only top and side strokes. The background clips
        // the rows to the same slanted silhouette, including at different canvas scales.
        float height = WeaponFrameHeight + WeaponRowHeight * (ranged ? 2 : 1);
        var center = new Vector2(0, -62 + height * .5f);
        var rows = CardArt("Background", root, weaponBackground, center, new Vector2(200, height - 2), 77);
        rows.gameObject.AddComponent<Mask>();
        var fill = WeaponFill("Fill", rows, bar, height, 6, FirstWeaponDividerDepth);
        float reserveDividerDepth = FirstWeaponDividerDepth + WeaponRowHeight;
        if (ranged)
            reserveFill = WeaponFill("Reserve", rows, reserve, height, FirstWeaponDividerDepth, reserveDividerDepth);
        // Draw both dividers above the fills so the lower fill cannot cover the first line.
        WeaponDivider("Fill divider", rows, height, FirstWeaponDividerDepth);
        if (ranged)
            WeaponDivider("Reserve divider", rows, height, reserveDividerDepth);

        // Use original art dimensions; NPOT importer resampling must not resize the UI icon.
        Vector2 iconSize = sourceSize.x > 0 && sourceSize.y > 0 ? sourceSize : new Vector2(146, 65);
        Art("Icon", root, icon, new Vector2(0, -20), iconSize);
        CardArt("Frame", root, weaponFrame, center, new Vector2(207, height), WeaponFrameHeight);
        return fill;
    }

    private static RawImage WeaponFill(string name, RectTransform background, Texture2D texture, float cardHeight, float topDepth, float bottomDepth)
    {
        float depth = (topDepth + bottomDepth) * .5f;
        float height = bottomDepth - topDepth;
        var position = new Vector2(WeaponRowX(cardHeight, depth), cardHeight * .5f - depth);
        var fill = Art(name, background, texture, position, new Vector2(WeaponFillWidth, height));
        // Match the displayed height to the sampled source pixels. Only the visible region changes.
        float uvHeight = height / WeaponFillHeight;
        fill.uvRect = new Rect(0, (1 - uvHeight) * .5f, 1, uvHeight);
        return fill;
    }

    private void WeaponDivider(string name, RectTransform background, float cardHeight, float depth)
    {
        var position = new Vector2(WeaponRowX(cardHeight, depth), cardHeight * .5f - depth);
        var divider = Art(name, background, weaponBarFrame, position, new Vector2(195, WeaponDividerHeight));
        divider.uvRect = WeaponDividerUv;
    }

    private static float WeaponRowX(float cardHeight, float depth)
    {
        return 12f + (cardHeight - WeaponFrameHeight - depth) * WeaponCardArt.SideSlope;
    }

    private static RectTransform CardArt(string name, Transform parent, Texture2D texture, Vector2 position, Vector2 size, float nativeHeight)
    {
        var rect = Rect(name, parent, Vector2.one * .5f, position, size);
        rect.gameObject.AddComponent<WeaponCardArt>().SetArt(texture, nativeHeight);
        return rect;
    }

    private void LateUpdate()
    {
        bool battle = PlayerStateManager.instance != null && PlayerStateManager.instance.currentState == PlayerState.Battle;
        if (battle != wasBattle)
        {
            wasBattle = battle;
            content.SetActive(battle);
            if (battle) { expanded = false; wasFull = false; previousCount = -1; CaptureLegacy(); }
            else RestoreLegacy();
        }
        if (!battle) return;
        var safe = Screen.safeArea;
        var safeRoot = (RectTransform)content.transform;
        safeRoot.anchorMin = new Vector2(safe.xMin / Screen.width, safe.yMin / Screen.height);
        safeRoot.anchorMax = new Vector2(safe.xMax / Screen.width, safe.yMax / Screen.height);
        healthRoot.localScale = Vector3.one * Mathf.Clamp((safeRoot.rect.width - 500) / 1300, .65f, 1);
        if (Input.GetKeyDown(KeyCode.Tab) && !(EventSystem.current != null && EventSystem.current.currentSelectedGameObject != null &&
            EventSystem.current.currentSelectedGameObject.GetComponent<InputField>() != null)) ToggleBackpack();
        var values = BattleValManager.Instance;
        if (values != null)
        {
            float fraction = Mathf.Clamp01(values.OxygenPercentage);
            Fill(healthFill, fraction);
            healthMarker.anchoredPosition = new Vector2(-255 + 582 * fraction, 0);
            healthText.text = $"{Mathf.CeilToInt(values.OxygenCurrent)} / {Mathf.CeilToInt(values.OxygenMax)}";
            bool critical = fraction < .25f && fraction > 0;
            float pulse = (Mathf.Sin(Time.unscaledTime * 9) + 1) * .5f;
            healthGroup.alpha = critical ? Mathf.Lerp(.45f, 1, pulse) : 1;
            healthRoot.anchoredPosition = healthPosition + (critical ? new Vector2(Mathf.Sin(Time.unscaledTime * 47) * 3, Mathf.Cos(Time.unscaledTime * 39) * 2) : Vector2.zero);
            warning.color = new Color(.85f, 0, 0, critical ? Mathf.Lerp(.02f, .14f, pulse) : 0);
            bool melee = WeaponStatsManager.Instance != null && WeaponStatsManager.Instance.useMeleeLoadout;
            Fill(durabilityFill, values.PrimaryAmmoPercentage);
            int rounds = melee ? values.SecondaryMagazineCurrent : values.PrimaryMagazineCurrent;
            int capacity = melee ? values.SecondaryMagazineCapacity : values.PrimaryMagazineCapacity;
            int remaining = melee ? values.SecondaryAmmoCurrent : values.PrimaryAmmoCurrent;
            int maximum = melee ? values.SecondaryAmmoMax : values.PrimaryAmmoMax;
            Fill(magazineFill, capacity > 0 ? (float)rounds / capacity : 0);
            Fill(reserveFill, maximum > 0 ? (float)remaining / maximum : 0);
            ammoText.text = $"{rounds} / {remaining}";
        }
        UpdateBackpack();
        // Inventory upgrades create legacy slot graphics in this frame; suppress them before rendering.
        HideLegacy();
    }

    private void UpdateBackpack()
    {
        var inventory = InventoryManager.instance;
        if (inventory == null) return;
        if (inventory != displayedInventory)
        {
            displayedInventory = inventory;
            previousCount = -1;
            wasFull = false;
            CaptureLegacy();
        }
        int count = inventory.GetSlotCount();
        if (count != previousCount)
        {
            LayoutSlots(count); previousCount = count;
            CaptureLegacy();
        }
        bool full = count > 0 && inventory.IsInventoryFull();
        if (full && !wasFull) SetExpanded(true);
        wasFull = full;
        fullText.gameObject.SetActive(full);
        for (int i = 0; i < count; i++)
        {
            var slot = inventory.GetSlot(i);
            slotIcons[i].sprite = slot != null ? slot.DisplayIcon : null;
            slotIcons[i].enabled = slot != null && !slot.IsEmpty() && slot.DisplayIcon != null;
            slotCounts[i].text = slot == null || slot.IsEmpty() ? "" : slot.GetCurrentCount().ToString();
        }
    }

    public static Vector2Int GridSize(int count)
    {
        if (count <= 4) return new Vector2Int(Mathf.Max(1, count), 1);
        int columns = count <= 6 ? 3 : 4;
        return new Vector2Int(columns, Mathf.CeilToInt(count / (float)columns));
    }

    private void LayoutSlots(int count)
    {
        foreach (Transform child in grid)
        {
            child.gameObject.SetActive(false);
            Destroy(child.gameObject);
        }
        slotIcons.Clear(); slotCounts.Clear();
        Vector2Int dimensions = GridSize(count);
        grid.sizeDelta = new Vector2(dimensions.x * 90 - 10, dimensions.y * 90 - 10);
        bagBody.sizeDelta = grid.sizeDelta + new Vector2(100, 96);
        for (int i = 0; i < count; i++)
        {
            int index = i;
            var slot = Panel("Slot " + i, grid, new Color(.35f, .29f, .20f));
            var rt = slot.rectTransform;
            rt.anchorMin = rt.anchorMax = Vector2.up; rt.pivot = Vector2.up;
            rt.sizeDelta = new Vector2(80, 80); rt.anchoredPosition = new Vector2(i % dimensions.x * 90, -(i / dimensions.x) * 90);
            slot.raycastTarget = true;
            slot.gameObject.AddComponent<Button>().onClick.AddListener(() => InventoryManager.instance?.GetSlot(index)?.OnPointerClick(new PointerEventData(EventSystem.current) { button = PointerEventData.InputButton.Left }));
            var inset = Panel("Inset", rt, new Color(.78f, .68f, .49f));
            inset.rectTransform.sizeDelta = new Vector2(72, 72);
            var icon = Panel("Item", rt, Color.white); icon.rectTransform.sizeDelta = new Vector2(60, 60); icon.preserveAspect = true;
            slotIcons.Add(icon);
            var text = Label("Count", rt, new Vector2(0, -23), new Vector2(66, 22), 20);
            text.alignment = TextAnchor.MiddleRight; slotCounts.Add(text);
        }
        SetExpanded(expanded);
    }

    public void ToggleBackpack() => SetExpanded(!expanded);
    public void SetExpanded(bool value) { expanded = value; if (bagBody != null) bagBody.gameObject.SetActive(value); }

    private void CaptureLegacy()
    {
        oldBattleGraphics.Clear();
        var inventory = InventoryManager.instance;
        if (inventory != null && inventory.PresentationRoot != null)
            oldBattleGraphics.AddRange(inventory.PresentationRoot.GetComponentsInChildren<Graphic>(true));
        if (UIManager.instance != null && UIManager.instance.BattleUI != null)
            foreach (var root in UIManager.instance.BattleUI)
                if (root != null) oldBattleGraphics.AddRange(root.GetComponentsInChildren<Graphic>(true));
        foreach (var tap in FindObjectsOfType<UITapBounce>(true))
        {
            if (!oldTaps.ContainsKey(tap)) oldTaps[tap] = tap.enabled;
            oldBattleGraphics.AddRange(tap.GetComponentsInChildren<Graphic>(true));
        }
    }
    private void HideLegacy()
    {
        foreach (var graphic in oldBattleGraphics)
        {
            if (graphic == null || graphic.transform.IsChildOf(transform)) continue;
            if (!hiddenGraphics.ContainsKey(graphic)) hiddenGraphics[graphic] = graphic.enabled;
            graphic.enabled = false;
        }
        foreach (var tap in oldTaps.Keys) if (tap != null) tap.enabled = false;
    }
    private void RestoreLegacy()
    {
        foreach (var pair in hiddenGraphics) if (pair.Key != null) pair.Key.enabled = pair.Value;
        foreach (var pair in oldTaps) if (pair.Key != null) pair.Key.enabled = pair.Value;
        hiddenGraphics.Clear(); oldTaps.Clear(); oldBattleGraphics.Clear();
    }
    private void ApplyCurrencyIcon()
    {
        if (goldIcon == null) return;
        var home = FindObjectOfType<HomeUIManager>(true);
        if (home == null || home.textMoneyVal == null) return;
        currencyImage = home.textMoneyVal.transform.parent.GetComponent<Image>();
        if (currencyImage == null) return;
        previousCurrencySprite = currencyImage.sprite;
        previousCurrencyAspect = currencyImage.preserveAspect;
        currencyImage.sprite = FullSprite(goldIcon, Vector4.zero);
        currencyImage.preserveAspect = true;
    }
    private void OnDestroy()
    {
        RestoreLegacy();
        if (currencyImage != null)
        {
            currencyImage.sprite = previousCurrencySprite;
            currencyImage.preserveAspect = previousCurrencyAspect;
        }
        foreach (var sprite in ownedSprites) if (sprite != null) Destroy(sprite);
    }

    private Sprite FullSprite(Texture2D texture, Vector4 border)
    {
        if (texture == null) return null;
        var sprite = Sprite.Create(texture, new Rect(0, 0, texture.width, texture.height), Vector2.one * .5f, 100, 0, SpriteMeshType.FullRect, border);
        ownedSprites.Add(sprite); return sprite;
    }
    private void Fill(RawImage image, float value)
    {
        if (image == null) return;
        if (!fillLayouts.TryGetValue(image, out var layout))
        {
            layout = new FillLayout
            {
                size = image.rectTransform.sizeDelta,
                position = image.rectTransform.anchoredPosition,
                uv = image.uvRect
            };
            fillLayouts.Add(image, layout);
        }
        float fraction = Mathf.Clamp01(value);
        image.rectTransform.sizeDelta = new Vector2(layout.size.x * fraction, layout.size.y);
        image.rectTransform.pivot = new Vector2(0, .5f);
        image.rectTransform.anchoredPosition = new Vector2(layout.position.x - layout.size.x * .5f, layout.position.y);
        image.uvRect = new Rect(layout.uv.x, layout.uv.y, layout.uv.width * fraction, layout.uv.height);
    }
    private static RectTransform Rect(string name, Transform parent, Vector2 anchor, Vector2 position, Vector2 size)
    {
        var rt = new GameObject(name, typeof(RectTransform)).GetComponent<RectTransform>(); rt.SetParent(parent, false);
        rt.anchorMin = rt.anchorMax = anchor; rt.anchoredPosition = position; rt.sizeDelta = size; return rt;
    }
    private static void Stretch(RectTransform rt) { rt.anchorMin = Vector2.zero; rt.anchorMax = Vector2.one; rt.offsetMin = rt.offsetMax = Vector2.zero; }
    private static RawImage Art(string name, Transform parent, Texture2D texture, Vector2 position, Vector2 size)
    {
        var image = Rect(name, parent, Vector2.one * .5f, position, size).gameObject.AddComponent<RawImage>();
        image.texture = texture; image.raycastTarget = false; return image;
    }
    private static Image Panel(string name, Transform parent, Color color)
    {
        var image = Rect(name, parent, Vector2.one * .5f, Vector2.zero, Vector2.zero).gameObject.AddComponent<Image>(); image.color = color; image.raycastTarget = false; return image;
    }
    private static Text Label(string name, Transform parent, Vector2 position, Vector2 size, int fontSize)
    {
        var text = Rect(name, parent, Vector2.one * .5f, position, size).gameObject.AddComponent<Text>();
        text.font = Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf"); text.fontSize = fontSize; text.alignment = TextAnchor.MiddleCenter; text.raycastTarget = false;
        var outline = text.gameObject.AddComponent<Outline>(); outline.effectColor = new Color(0, 0, 0, .8f); outline.effectDistance = new Vector2(1, -1); return text;
    }
}
