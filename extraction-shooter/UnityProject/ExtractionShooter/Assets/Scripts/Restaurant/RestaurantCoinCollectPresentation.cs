using System.Collections;
using System.Collections.Generic;
using UnityEngine;

/// <summary>Money is credited before this short visual; destroying a pile or leaving never cancels its income.</summary>
public sealed class RestaurantCoinCollectPresentation : MonoBehaviour
{
    public static void Show(Sprite icon, Vector3 worldPosition, int credited)
    {
        var home = FindObjectOfType<HomeUIManager>();
        Transform destination = home != null && home.textMoneyVal != null && home.textMoneyVal.gameObject.activeInHierarchy
            ? home.textMoneyVal.transform.parent : null;
        if (destination == null || icon == null) return;
        var sources = new List<InventoryManager.RestaurantTransferSource>
        {
            new InventoryManager.RestaurantTransferSource
            {
                type = ResourceType.Money, quantity = credited, icon = icon,
                screenPoint = Game.Modules.ModuleScreenFlight.ScreenPoint(null, worldPosition)
            }
        };
        GameObject host = RestaurantIngredientTransferPresentation.Create(sources);
        host.name = "RestaurantCoinCollection";
        var label = host.GetComponentInChildren<UnityEngine.UI.Text>();
        if (label != null) label.text = "+" + credited;
        host.AddComponent<RestaurantCoinCollectPresentation>().StartCoroutine(
            RestaurantIngredientTransferPresentation.Animate(host, sources, destination, .55f));
    }
}
