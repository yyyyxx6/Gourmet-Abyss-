using Game.Core;
using UnityEngine;
using UnityEngine.UI;
using System.Collections.Generic;

[DefaultExecutionOrder(-10)]
public class CookUIManager : MonoSingleton<CookUIManager>
{
    protected override DuplicatePolicy Duplicate => DuplicatePolicy.OverwriteReference;

    public static CookUIManager instance => Instance;
    public Transform cookListParent;
    public CookUIItem cookItemPrefab;
    [SerializeField] private int maxCookCount = 3;

    private readonly List<CookUIItem> spawnedItems = new List<CookUIItem>();
    private Text emptyMessage;

    private void OnEnable()
    {
        RefreshUI();
    }

    public void SetMaxCookCount(int newMax)
    {
        maxCookCount = Mathf.Max(0, newMax);
        RefreshUI();
    }

    public bool CanRecruitMore()
    {
        if (CookManager.Instance == null) return true;
        int count = 0;
        foreach (var npc in CookManager.Instance.curCookList)
            if (npc != null && npc.data != null && npc.data.isCook) count++;
        return count < maxCookCount;
    }

    public void RefreshUI()
    {
        if (cookListParent == null || cookItemPrefab == null) return;
        foreach (var item in spawnedItems)
        {
            if (item == null) continue;
            item.gameObject.SetActive(false);
            Destroy(item.gameObject);
        }
        spawnedItems.Clear();

        if (CookManager.Instance != null)
        {
            foreach (var npc in CookManager.Instance.curCookList)
            {
                if (npc == null || npc.data == null || !npc.data.isCook) continue;
                var item = Instantiate(cookItemPrefab, cookListParent);
                item.Initialize(npc);
                spawnedItems.Add(item);
            }
        }

        UpdateEmptyMessage();
    }

    private void UpdateEmptyMessage()
    {
        if (emptyMessage == null)
        {
            var empty = new GameObject("Empty roster", typeof(RectTransform), typeof(Text));
            empty.transform.SetParent(transform, false);
            var rect = (RectTransform)empty.transform;
            rect.anchoredPosition = new Vector2(0f, -14f);
            rect.sizeDelta = new Vector2(435f, 58f);
            emptyMessage = empty.GetComponent<Text>();
            emptyMessage.font = cookItemPrefab.npcNameText != null
                ? cookItemPrefab.npcNameText.font
                : Resources.GetBuiltinResource<Font>("LegacyRuntime.ttf");
            emptyMessage.fontSize = 15;
            emptyMessage.alignment = TextAnchor.MiddleCenter;
            emptyMessage.color = new Color32(93, 61, 41, 255);
            emptyMessage.text = "还没有厨师\n与好感度达标的顾客交谈，再选择雇佣。";
            emptyMessage.raycastTarget = false;
        }
        emptyMessage.gameObject.SetActive(spawnedItems.Count == 0);
    }
}
