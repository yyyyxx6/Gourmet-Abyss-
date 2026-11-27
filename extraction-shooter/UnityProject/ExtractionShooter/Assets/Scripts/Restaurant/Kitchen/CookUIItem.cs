using UnityEngine;
using UnityEngine.UI;

public class CookUIItem : MonoBehaviour
{
    public Image npcIconImage;
    public Text npcNameText;
    public Text npcDescriptionText;
    public Text npcSkillDescriptionText;
    public CustomerNPC currentChefNPC;

    public Button fireButton;
    public Button preferButton;
    public Button dutyButton;

    private Text fireLabel;
    private Text preferLabel;
    private Text dutyLabel;

    public void Initialize(CustomerNPC chefNpc)
    {
        currentChefNPC = chefNpc;
        if (chefNpc == null || chefNpc.data == null) return;
        CustomerData data = chefNpc.data;
        if (npcIconImage != null)
        {
            npcIconImage.sprite = data.NPCIcon;
            npcIconImage.enabled = data.NPCIcon != null;
        }
        if (data.NPCIcon == null)
        {
            CenterWithoutPortrait(npcNameText);
            CenterWithoutPortrait(npcDescriptionText);
        }
        if (npcNameText != null) npcNameText.text = data.customerName;
        if (npcSkillDescriptionText != null)
        {
            npcSkillDescriptionText.text =
                $"耗时 ×{CookManager.GetTimeMultiplier(data):0.##}   产量 ×{CookManager.GetPortionCount(data)}\n售价 ×{CookManager.GetPriceMultiplier(data):0.##}";
        }

        if (fireButton != null)
        {
            fireLabel = fireButton.GetComponentInChildren<Text>(true);
            fireButton.onClick.AddListener(chefNpc.FireCook);
        }
        if (preferButton != null)
        {
            preferLabel = preferButton.GetComponentInChildren<Text>(true);
            preferButton.onClick.AddListener(() =>
            {
                if (CookManager.Instance != null) CookManager.Instance.PreferCook(chefNpc);
            });
        }
        if (dutyButton != null)
        {
            dutyLabel = dutyButton.GetComponentInChildren<Text>(true);
            dutyButton.onClick.AddListener(() => chefNpc.SetCookOnDuty(!chefNpc.IsOnDuty));
        }
        RefreshStatus();
    }

    private void LateUpdate() { RefreshStatus(); }

    private static void CenterWithoutPortrait(Text label)
    {
        if (label == null) return;
        var rect = label.rectTransform;
        rect.anchoredPosition = new Vector2(-2f, rect.anchoredPosition.y);
        rect.sizeDelta = new Vector2(138f, rect.sizeDelta.y);
    }

    private void RefreshStatus()
    {
        var cook = currentChefNPC;
        if (cook == null) return;
        bool busy = cook.AssignedPot != null;
        bool dismissing = cook.IsAwaitingDismissal;
        bool onDuty = cook.IsOnDuty;
        bool preferred = CookManager.Instance != null && CookManager.Instance.IsPreferredCook(cook);
        string status;
        if (dismissing) status = "做完后解雇";
        else if (busy) status = onDuty ? "烹饪中" : "做完后休息";
        else status = onDuty ? "空闲" : "休息中";
        if (npcDescriptionText != null) npcDescriptionText.text = status;
        if (fireLabel != null) fireLabel.text = dismissing ? "待解雇" : "解雇";
        if (preferLabel != null) preferLabel.text = preferred ? "已优先" : "优先";
        if (dutyLabel != null) dutyLabel.text = onDuty ? "休息" : "上岗";
        if (fireButton != null) fireButton.interactable = !dismissing;
        if (preferButton != null) preferButton.interactable = onDuty && !preferred && !dismissing;
        if (dutyButton != null) dutyButton.interactable = !dismissing;
    }
}
