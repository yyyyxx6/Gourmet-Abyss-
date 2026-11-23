using UnityEngine;

/// <summary>
/// 顾客就餐后留在座位旁的可点击金币；被玩家点击后增加 Money 资源并销毁。
/// </summary>
[RequireComponent(typeof(Collider))]
public class RestaurantCoinPickup : MonoBehaviour
{
    [SerializeField] private int goldAmount = 1;
    [SerializeField, Min(2)] private int mediumPaymentCount = 2;
    [SerializeField, Min(3)] private int largePaymentCount = 3;
    [SerializeField] private SpriteRenderer[] coinVisuals;
    private RestaurantPaymentPile pile = new RestaurantPaymentPile();
    private bool collecting;
    private bool collected;
    private int paymentAnchorId;
    private Vector3 paymentOrigin;
    private static float nextCapacityNotice;

    public int GoldAmount => (int)System.Math.Min(int.MaxValue, pile.TotalGold);
    public long TotalGoldAmount => pile.TotalGold;
    public int PaymentCount => pile.PaymentCount;
    public int VisualTier => pile.GetTier(mediumPaymentCount, largePaymentCount);
    public bool CanReceivePayment => !collecting && !collected && isActiveAndEnabled;

    private void Awake() { Initialize(goldAmount); }

    public void Initialize(int amount)
    {
        if (collecting) return;
        goldAmount = Mathf.Max(0, amount);
        pile = new RestaurantPaymentPile();
        pile.AddPayment(goldAmount);
        collected = false;
        RefreshVisuals();
    }

    public void SetPaymentOrigin(Transform anchor, Vector3 worldPosition)
    {
        paymentAnchorId = anchor != null ? anchor.GetInstanceID() : 0;
        paymentOrigin = worldPosition;
    }

    public bool MatchesPaymentOrigin(Transform anchor, Vector3 worldPosition, float tolerance)
    {
        if (anchor != null || paymentAnchorId != 0) return anchor != null && paymentAnchorId == anchor.GetInstanceID();
        return (paymentOrigin - worldPosition).sqrMagnitude <= tolerance * tolerance;
    }

    public bool TryAddPayment(int amount)
    {
        if (!CanReceivePayment || !pile.AddPayment(amount)) return false;
        RefreshVisuals();
        return true;
    }

    public void ConfigureTiers(int medium, int large)
    {
        mediumPaymentCount = Mathf.Clamp(medium, 2, int.MaxValue - 1);
        largePaymentCount = Mathf.Max(mediumPaymentCount + 1, large);
        RefreshVisuals();
    }

    private void RefreshVisuals()
    {
        if (coinVisuals == null) return;
        for (int i = 0; i < coinVisuals.Length; i++)
            if (coinVisuals[i] != null) coinVisuals[i].gameObject.SetActive(i < VisualTier);
    }

    /// <summary>由 <see cref="PlayerInteractionController"/> 射线点击调用。</summary>
    public void OnClicked() { TryCollect(); }

    public int TryCollect()
    {
        if (collecting || collected || !isActiveAndEnabled || pile.TotalGold <= 0) return 0;
        var bank = GameValManager.Instance;
        ResourceItem money = bank != null ? bank.GetResourceInfo(ResourceType.Money) : null;
        if (money == null) return 0;
        long free = System.Math.Max(0L, (long)money.maxCapacity - money.count);
        int credit = (int)System.Math.Min(free, System.Math.Min(int.MaxValue, pile.TotalGold));
        if (credit == 0)
        {
            if (Time.unscaledTime >= nextCapacityNotice)
            {
                nextCapacityNotice = Time.unscaledTime + 2f;
                GlobalMessageUI.Show("金币已满，剩余收益留在钱堆中");
            }
            return 0;
        }
        collecting = true;
        try
        {
            Vector3 origin = transform.position;
            Sprite icon = coinVisuals != null && coinVisuals.Length > 0 && coinVisuals[0] != null ? coinVisuals[0].sprite : null;
            if (!bank.TryAddResourceExact(ResourceType.Money, credit)) return 0;
            pile.Take(credit);
            collected = pile.TotalGold == 0;
            RefreshVisuals();
            if (collected)
            {
                foreach (var collider in GetComponentsInChildren<Collider>()) collider.enabled = false;
                gameObject.SetActive(false);
                Destroy(gameObject);
            }
            RestaurantCoinCollectPresentation.Show(icon, origin, credit);
            return credit;
        }
        finally { collecting = false; }
    }

    private void Reset()
    {
        Collider col = GetComponent<Collider>();
        if (col != null)
            col.isTrigger = false;
    }
}
