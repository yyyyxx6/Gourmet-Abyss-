using System.Collections.Generic;
using Game.Modules;
using UnityEngine;
using UnityEngine.UI;

/// <summary>Shows purchase controls at the positions used by the restaurant module.</summary>
[DefaultExecutionOrder(1400)]
public sealed class RestaurantFacilityMarkers : MonoBehaviour
{
    private sealed class Marker
    {
        public FacilityUnlockable Facility;
        public Transform Anchor;
        public RectTransform Control;
    }

    private readonly List<Marker> markers = new List<Marker>();
    private RectTransform canvas;

    public void Bind(ModulePair pair)
    {
        canvas = (RectTransform)transform;
        var bindings = pair.GetComponent<ModuleAnchorBindings>();
        if (bindings == null) return;

        var cookButton = pair.hud.GetAction("cooking");
        var style = cookButton != null ? cookButton.image : null;
        var labelStyle = cookButton != null ? cookButton.GetComponentInChildren<Text>(true) : null;
        foreach (var binding in bindings.bindings)
        {
            var facility = binding.target != null ? binding.target.GetComponent<FacilityUnlockable>() : null;
            var anchor = pair.world.GetAnchor(binding.anchorId);
            if (facility == null || anchor == null) continue;

            var control = new GameObject("Unlock " + binding.anchorId.Replace('/', '-'), typeof(RectTransform), typeof(Image), typeof(Button));
            control.transform.SetParent(canvas, false);
            var rect = (RectTransform)control.transform;
            rect.sizeDelta = new Vector2(154, 44);
            var image = control.GetComponent<Image>();
            image.sprite = style != null ? style.sprite : null;
            image.type = style != null ? style.type : Image.Type.Simple;
            image.color = image.sprite != null ? Color.white : new Color32(89, 54, 27, 255);

            var label = new GameObject("Label", typeof(RectTransform), typeof(Text));
            label.transform.SetParent(rect, false);
            var labelRect = (RectTransform)label.transform;
            labelRect.anchorMin = Vector2.zero;
            labelRect.anchorMax = Vector2.one;
            labelRect.offsetMin = new Vector2(6, 0);
            labelRect.offsetMax = new Vector2(-6, 0);
            var text = label.GetComponent<Text>();
            text.font = labelStyle != null ? labelStyle.font : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            text.fontSize = 21;
            text.resizeTextForBestFit = true;
            text.resizeTextMinSize = 14;
            text.resizeTextMaxSize = 21;
            text.alignment = TextAnchor.MiddleCenter;
            text.color = new Color32(255, 247, 220, 255);
            text.raycastTarget = false;
            string labelName = facility.Type switch
            {
                FacilityType.Pot => "灶台",
                FacilityType.Plate => "摆菜台",
                _ => facility.DisplayName
            };
            text.text = "解锁" + labelName;
            var button = control.GetComponent<Button>();
            button.targetGraphic = image;
            button.onClick.AddListener(() => facility.OnUnlockClickTargetClicked());

            markers.Add(new Marker { Facility = facility, Anchor = anchor, Control = rect });
            control.SetActive(false);
            if (isActiveAndEnabled)
                facility.UseRestaurantMarker(true);
        }
    }

    private void OnEnable()
    {
        foreach (var marker in markers)
            if (marker.Facility != null) marker.Facility.UseRestaurantMarker(true);
    }

    private void OnDisable()
    {
        foreach (var marker in markers)
        {
            if (marker.Facility != null) marker.Facility.UseRestaurantMarker(false);
            if (marker.Control != null) marker.Control.gameObject.SetActive(false);
        }
    }

    private void OnDestroy()
    {
        foreach (var marker in markers)
            if (marker.Control != null) Destroy(marker.Control.gameObject);
    }

    private void LateUpdate()
    {
        var camera = Camera.main;
        foreach (var marker in markers)
        {
            if (marker.Control == null) continue;
            bool show = false;
            if (camera != null && marker.Anchor != null && marker.Facility != null
                && marker.Facility.isActiveAndEnabled && !marker.Facility.IsUnlocked)
            {
                Vector3 point = camera.WorldToScreenPoint(marker.Anchor.position);
                if (point.z > 0 && camera.pixelRect.Contains(point)
                    && RectTransformUtility.ScreenPointToLocalPointInRectangle(canvas, point, null, out var local))
                {
                    marker.Control.anchoredPosition = local + new Vector2(0, 46);
                    show = true;
                }
            }

            if (marker.Control.gameObject.activeSelf != show)
                marker.Control.gameObject.SetActive(show);
        }
    }
}
