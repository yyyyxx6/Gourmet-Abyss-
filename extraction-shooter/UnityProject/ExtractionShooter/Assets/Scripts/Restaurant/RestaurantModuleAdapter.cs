using Game.Modules;
using UnityEngine;
using UnityEngine.Events;

// Only this adapter knows restaurant services. Module prefabs have no scene/service references.
public sealed class RestaurantModuleAdapter : MonoBehaviour, IQueueIngredientPresentation
{
    public ModulePair pair;
    public RestaurantEntryPoint entry;
    public RestaurantPanel restaurant;
    public GameObject legacyHUD;
    public ShopInteraction shop;
    public RestaurantDecorationPanelUI decoration;
    public ModuleLegacyPopup recipesPopup;
    public ModuleLegacyPopup decorationPopup;
    private bool wasOpen;
    private RunIngredientDebugUI runtimeDebug;
    private IQueueIngredientPresentation previousFlightPresentation;
    private ModuleLegacyPopup facilityPopup;
    private RestaurantFacilityMarkers facilityMarkers;
    private ModuleLegacyPopup managementPopup;
    private CookUIManager cookManagement;

    private void OnEnable()
    {
        if (restaurant == null) return;
        previousFlightPresentation = restaurant.QueueIngredientPresentation;
        restaurant.QueueIngredientPresentation = this;
    }

    public bool CanPresentQueueIngredients => isActiveAndEnabled && entry != null && entry.IsEntered;

    public System.Collections.IEnumerator PlayQueueIngredients(
        System.Collections.Generic.List<InventoryManager.IngredientFlySource> sources, DishQueueSlot target,
        float duration = .6f, float spawnInterval = 0f, float landingDuration = .2f)
    {
        // Keep coroutine ownership with the existing business host: closing HUD must not cancel an order.
        yield return RestaurantIngredientTransferPresentation.PlayQueue(sources, target.transform, duration, spawnInterval);
        yield return new WaitForSecondsRealtime(Mathf.Max(.01f, landingDuration));
    }

    private void Start()
    {
        Connect("exit", Exit);
        Connect("decoration", Decoration);
        Connect("recipes", Recipes);
        Connect("cooking", OpenRecipes);
        Connect("management", Management);
        var cookingStatus = pair.hud.GetComponentInChildren<RestaurantCookingStatusUI>(true);
        if (cookingStatus != null) cookingStatus.Bind(restaurant);
        facilityPopup = gameObject.AddComponent<ModuleLegacyPopup>();
        facilityMarkers = pair.hud.gameObject.AddComponent<RestaurantFacilityMarkers>();
        facilityMarkers.Bind(pair);
        if(decorationPopup!=null)decorationPopup.Closed+=OnDecorationClosed;
        if (recipesPopup != null && recipesPopup.content != null)
            cookManagement = recipesPopup.content.GetComponentInChildren<CookUIManager>(true);
        if (cookManagement != null)
        {
            managementPopup = gameObject.AddComponent<ModuleLegacyPopup>();
            managementPopup.content = (RectTransform)cookManagement.transform;
            managementPopup.referenceSize = new Vector2(1120, 630);
            managementPopup.Closed += HideManagementContent;
        }
        var management = pair.hud.GetAction("management");
        if (management != null) management.interactable = managementPopup != null;
        if (CookManager.Instance != null)
            CookManager.Instance.BindRestaurant(cookManagement, pair.world.GetAnchor("cook/0"), pair.world.GetAnchor("cook/1"));
        pair.SetOpen(false);
    }
    private void Connect(string id, UnityAction callback)
    {
        var button = pair.hud.GetAction(id);
        if (button != null) button.onClick.AddListener(callback);
    }
    private void Disconnect(string id, UnityAction callback)
    {
        if (pair == null || pair.hud == null) return;
        var button = pair.hud.GetAction(id);
        if (button != null) button.onClick.RemoveListener(callback);
    }
    private void LateUpdate()
    {
        bool open = entry != null && entry.IsEntered;
        if (open != wasOpen)
        {
            if (!open && recipesPopup != null) recipesPopup.Close();
            if (!open && decorationPopup != null) decorationPopup.Close();
            if (!open && managementPopup != null) managementPopup.Close();
            if (FacilityUnlockPanelUI.Instance != null)
                FacilityUnlockPanelUI.Instance.UseRestaurantPopup(open ? facilityPopup : null);
            pair.SetOpen(open); wasOpen = open;
        }
        if (!open) return;
        // The decorative module bag also follows the entry transfer lifecycle.
        if (pair != null && pair.hud != null)
        {
            foreach (Transform candidate in pair.hud.GetComponentsInChildren<Transform>(true))
            {
                if (candidate.name != "Bag") continue;
                bool showBag = entry.IsTransferringIngredients;
                if (candidate.gameObject.activeSelf != showBag) candidate.gameObject.SetActive(showBag);
                break;
            }
        }
        if(runtimeDebug==null)runtimeDebug=FindObjectOfType<RunIngredientDebugUI>(true);
        if(runtimeDebug!=null&&pair.presentation!=null)pair.presentation.RegisterSuspended(runtimeDebug.GetComponent<Canvas>());
        var money=pair.hud.GetText("money");
        if (money != null && GameValManager.Instance != null)
            money.text = GameValManager.Instance.GetResourceCount(ResourceType.Money).ToString();
    }
    private void Exit() { entry.LeaveRestaurant(); }
    private void Decoration()
    {
        if(decorationPopup==null||decoration==null)return;
        if (managementPopup != null) managementPopup.Close();
        HideFacilityPopup();
        if(decorationPopup.IsOpen)decorationPopup.Close();
        else {if(recipesPopup!=null)recipesPopup.Close();decoration.ShowPanel();decorationPopup.Open();}
    }
    private void OnDecorationClosed(){if(decoration!=null)decoration.HidePanel();}
    private void Recipes()
    {
        if (managementPopup != null) managementPopup.Close();
        HideFacilityPopup();
        if (decorationPopup != null) decorationPopup.Close();
        if (recipesPopup != null) recipesPopup.Toggle();
    }
    private void OpenRecipes()
    {
        if (managementPopup != null) managementPopup.Close();
        HideFacilityPopup();
        if (decorationPopup != null) decorationPopup.Close();
        if (restaurant != null) restaurant.RefreshOnOpen();
        if (recipesPopup != null && !recipesPopup.IsOpen) recipesPopup.Open();
    }

    private void Management()
    {
        if (managementPopup == null || cookManagement == null || entry == null || !entry.IsEntered) return;
        if (managementPopup.IsOpen)
        {
            managementPopup.Close();
            return;
        }
        if (recipesPopup != null) recipesPopup.Close();
        if (decorationPopup != null) decorationPopup.Close();
        HideFacilityPopup();
        cookManagement.gameObject.SetActive(true);
        Canvas.ForceUpdateCanvases();
        managementPopup.Open();
    }

    private void HideManagementContent()
    {
        if (cookManagement != null) cookManagement.gameObject.SetActive(false);
    }

    private void HideFacilityPopup()
    {
        if (facilityPopup != null && facilityPopup.IsOpen && FacilityUnlockPanelUI.Instance != null)
            FacilityUnlockPanelUI.Instance.Hide();
    }

    private void OnDisable()
    {
        if (restaurant != null && ReferenceEquals(restaurant.QueueIngredientPresentation, this))
            restaurant.QueueIngredientPresentation = previousFlightPresentation;
        if (pair != null) pair.SetOpen(false);
        if (recipesPopup != null) recipesPopup.Close();
        if (decorationPopup != null) decorationPopup.Close();
        if (managementPopup != null) managementPopup.Close();
        if (wasOpen && FacilityUnlockPanelUI.Instance != null)
            FacilityUnlockPanelUI.Instance.UseRestaurantPopup(null);
        if (entry != null && entry.IsEntered) entry.LeaveRestaurant();
        wasOpen = false;
    }
    private void OnDestroy()
    {
        if (facilityMarkers != null) Destroy(facilityMarkers);
        if (facilityPopup != null) Destroy(facilityPopup);
        if (managementPopup != null)
        {
            managementPopup.Closed -= HideManagementContent;
            Destroy(managementPopup);
        }
        Disconnect("exit", Exit); Disconnect("decoration", Decoration);
        Disconnect("recipes", Recipes);
        Disconnect("cooking", OpenRecipes);
        Disconnect("management", Management);
        if(decorationPopup!=null)decorationPopup.Closed-=OnDecorationClosed;
    }
}
