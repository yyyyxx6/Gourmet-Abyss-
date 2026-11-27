using Game.Core;
using System.Collections.Generic;
using UnityEngine;

[DefaultExecutionOrder(-20)] // 早一点初始化，方便其它系统引用
public class CookManager : MonoSingleton<CookManager>
{
    // 每个场景各一份，后加载的接管——沿用原来的裸赋值语义。
    protected override DuplicatePolicy Duplicate => DuplicatePolicy.OverwriteReference;

    /// <summary>兼容旧调用点的别名，等价于 <see cref="Instance"/>。</summary>
    public static CookManager cookManager => Instance;
    public List<CustomerNPC> curCookList = new List<CustomerNPC>();
    public Transform kitchenLeftPoint;
    public Transform kitchenRightPoint;

    private CustomerNPC preferredCook;
    private CookUIManager managementView;
    private Transform moduleKitchenLeft;
    private Transform moduleKitchenRight;
    private const float StoveFrontOffset = 1.2f;

    public void BindRestaurant(CookUIManager view, Transform left, Transform right)
    {
        managementView = view;
        moduleKitchenLeft = left;
        moduleKitchenRight = right;
    }

    public Vector3 GetKitchenPosition(bool left, Vector3 fallback)
    {
        var modulePoint = left ? moduleKitchenLeft : moduleKitchenRight;
        if (modulePoint != null) return modulePoint.position - Vector3.up * StoveFrontOffset;
        var legacyPoint = left ? kitchenLeftPoint : kitchenRightPoint;
        return legacyPoint != null ? legacyPoint.position : fallback;
    }

    public Vector3 GetWorkPosition(Pot pot, Vector3 currentPosition)
    {
        if (moduleKitchenLeft != null)
            return pot.transform.position - Vector3.up * StoveFrontOffset;
        currentPosition.x = pot.transform.position.x;
        return currentPosition;
    }

    public bool CanRecruitMore()
    {
        var view = managementView != null ? managementView : CookUIManager.Instance;
        return view == null || view.CanRecruitMore();
    }

    public void RegisterCook(CustomerNPC cook)
    {
        if (cook == null || curCookList.Contains(cook)) return;
        curCookList.Add(cook);
        RefreshManagement();
    }

    public void UnregisterCook(CustomerNPC cook)
    {
        if (ReferenceEquals(preferredCook, cook)) preferredCook = null;
        if (curCookList.Remove(cook)) RefreshManagement();
    }

    private void RefreshManagement()
    {
        var view = managementView != null ? managementView : CookUIManager.Instance;
        if (view != null && view.isActiveAndEnabled) view.RefreshUI();
    }

    public bool IsPreferredCook(CustomerNPC cook) => cook != null && preferredCook == cook;

    public void PreferCook(CustomerNPC cook)
    {
        if (cook == null || !cook.IsOnDuty || cook.IsAwaitingDismissal || !curCookList.Contains(cook)) return;
        preferredCook = cook;
    }

    /// <summary>获取 <see cref="RestaurantPanel.potsList"/> 中第一个空闲锅。</summary>
    public Pot GetAvailableCookingPot()
    {
        if (RestaurantPanel.instance == null) return null;
        foreach (Pot pot in RestaurantPanel.instance.potsList)
        {
            if (pot != null && pot.isActiveAndEnabled && pot.IsAvailable())
                return pot;
        }
        return null;
    }

    /// <summary>按菜谱可接受锅型，从 potsList 中取第一个空闲锅。</summary>
    public Pot GetAvailableCookingPotForRecipe(List<potType> acceptablePotTypes)
    {
        if (RestaurantPanel.instance == null) return null;
        return RestaurantPanel.instance.FindAvailablePotForRecipe(acceptablePotTypes);
    }

    // 雇佣指定顾客为厨师
    public void RecruitCook(CustomerNPC npc)
    {
        if (npc == null) return;
        npc.ConvertToCook();
    }

    // 解雇指定厨师
    public void FireCook(CustomerNPC npc)
    {
        if (npc == null) return;
        npc.FireCook();
    }

    // 返回所有厨师Data
    public List<CustomerData> GetAllCookData()
    {
        List<CustomerData> list = new List<CustomerData>();
        foreach (var npc in curCookList)
        {
            if (npc != null && npc.data != null) list.Add(npc.data);
        }
        return list;
    }

    // A preferred cook only gets priority when they can accept a new job.
    public CustomerNPC GetAvailableCook()
    {
        if (preferredCook != null && preferredCook.CanAssistCooking)
            return preferredCook;
        foreach (var cook in curCookList)
            if (cook != null && cook.CanAssistCooking) return cook;
        return null;
    }

    public static float GetTimeMultiplier(CustomerData data) => Mathf.Max(.01f, data.timeReductionRate);
    public static float GetPriceMultiplier(CustomerData data) => Mathf.Max(0f, data.priceIncreaseRate);
    public static int GetPortionCount(CustomerData data) => Mathf.Max(1, (int)data.outputIncreaseRate);

    // 根据厨师添加Buff，返回 Buff 后的菜谱副本
    public DishRecipe ApplyCookBuff(DishRecipe originalRecipe, CustomerNPC cook)
    {
        if (originalRecipe == null || cook == null || cook.data == null)
            return originalRecipe;

        // 创建副本，不直接修改原菜谱（防止被全局污染）
        DishRecipe modified = new DishRecipe();
        modified.dishID = originalRecipe.dishID;
        modified.dishName = originalRecipe.dishName;
        modified.dishIcon = originalRecipe.dishIcon;
        modified.ingredients = new List<DishIngredient>(originalRecipe.ingredients ?? new List<DishIngredient>());
        modified.acceptablePot = new List<potType>(originalRecipe.acceptablePot ?? new List<potType>());
        modified.category = originalRecipe.category;
        modified.locked = originalRecipe.locked;
        modified.sellTime = originalRecipe.sellTime;

        modified.cookTime = originalRecipe.cookTime * GetTimeMultiplier(cook.data);
        modified.baseDishPrice = originalRecipe.baseDishPrice * GetPriceMultiplier(cook.data);
        return modified;
    }
}
