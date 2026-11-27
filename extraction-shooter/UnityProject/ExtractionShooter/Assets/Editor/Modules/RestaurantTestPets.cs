using System.Collections.Generic;
using System.Linq;
using UnityEditor;
using UnityEngine;
using UnityEngine.UI;

namespace Game.Modules.Editor
{
    public static class RestaurantTestPets
    {
        private const string MenuPath = "Tools/Modules/Seed Restaurant Test Pets (Play)";
        private const int TestServings = 8;

        [MenuItem(MenuPath, true)]
        private static bool CanSeed() => EditorApplication.isPlaying;

        [MenuItem(MenuPath)]
        public static void Seed()
        {
            if (!EditorApplication.isPlaying) return;

            var adapter = Object.FindObjectOfType<RestaurantModuleAdapter>();
            var customers = CustomerManager.Instance;
            var cooks = CookManager.Instance;
            var player = Object.FindObjectsOfType<TopDownController>().FirstOrDefault(x => x.CompareTag("Player"));
            if (adapter == null || adapter.pair == null || adapter.restaurant == null ||
                adapter.entry == null || !adapter.entry.IsEntered ||
                customers == null || cooks == null || player == null)
            {
                Debug.LogWarning("请在 Play 模式进入餐厅后，再生成测试宠物。");
                return;
            }

            var templates = customers.customerPrefabs.Where(x => x != null)
                .Select(x => x.GetComponent<CustomerNPC>())
                .Where(x => x != null && x.data != null && x.hireButton != null)
                .Take(3)
                .ToArray();
            if (templates.Length == 0)
            {
                Debug.LogWarning("餐厅顾客列表里没有带雇佣按钮的宠物预制体。");
                return;
            }

            Vector3 origin = player.transform.position;
            SpawnPet(customers.transform, templates[0], "测试宠物·快手", origin + new Vector3(-1.5f, -1.2f, 0f), .65f, 1f, 1f, true);
            SpawnPet(customers.transform, templates[1 % templates.Length], "测试宠物·多产", origin + new Vector3(.5f, -1.5f, 0f), 1f, 2f, 1f, true);
            SpawnPet(customers.transform, templates[2 % templates.Length], "测试宠物·待雇佣", origin + new Vector3(2.2f, -1.3f, 0f), 1f, 1f, 1.2f, false);

            PrepareCooking(adapter);
        }

        private static void SpawnPet(Transform parent, CustomerNPC template, string name, Vector3 position,
            float timeMultiplier, float portions, float priceMultiplier, bool hire)
        {
            if (parent.Find(name) != null) return;

            var pet = Object.Instantiate(template, position, Quaternion.identity, parent);
            pet.gameObject.name = name;
            var data = Object.Instantiate(template.data);
            data.hideFlags = HideFlags.DontSaveInEditor | HideFlags.DontSaveInBuild;
            data.customerName = name;
            data.isCook = false;
            data.affectionLevel = Mathf.Max(data.affectionLevel, data.recruitCookRequiredAffectionLevel);
            data.timeReductionRate = timeMultiplier;
            data.outputIncreaseRate = portions;
            data.priceIncreaseRate = priceMultiplier;
            pet.data = data;
            pet.Init();
            pet.SetTarget(pet.transform.position, applySpawnLaneOffset: false);
            if (hire)
            {
                pet.OnHireButtonClicked();
                return;
            }

            var hireCanvas = pet.hireButton.GetComponentInParent<Canvas>(includeInactive: true);
            if (hireCanvas != null && hireCanvas.renderMode == RenderMode.WorldSpace)
            {
                hireCanvas.worldCamera = Camera.main;
                if (hireCanvas.TryGetComponent<GraphicRaycaster>(out var raycaster))
                    raycaster.ignoreReversedGraphics = false;
            }
        }

        private static void PrepareCooking(RestaurantModuleAdapter adapter)
        {
            var bindings = adapter.pair.GetComponent<ModuleAnchorBindings>();
            var second = bindings != null ? bindings.bindings.FirstOrDefault(x => x.anchorId == "cook/1").target : null;
            if (second != null && second.TryGetComponent<FacilityUnlockable>(out var facility) && !facility.IsUnlocked)
                facility.SetUnlocked(true);
            adapter.restaurant.RefreshRestaurantUnits();

            var pots = adapter.restaurant.potsList.Where(pot => pot != null && pot.isActiveAndEnabled)
                .Select(pot => pot.potType).Take(2).ToArray();
            var recipe = adapter.restaurant.dishRecipes.FirstOrDefault(candidate =>
                candidate != null && !candidate.locked && candidate.acceptablePot != null &&
                pots.Length > 0 && pots.All(candidate.acceptablePot.Contains) &&
                RestaurantIngredientStorage.TryGetRecipeCosts(candidate, out _));
            if (recipe == null || !RestaurantIngredientStorage.TryGetRecipeCosts(recipe, out var costs))
            {
                Debug.LogWarning("测试宠物已生成。当前灶台找不到已解锁的适用菜谱。");
                return;
            }

            var storage = RestaurantIngredientStorage.EnsureExists();
            var missing = new Dictionary<ResourceType, long>();
            foreach (var cost in costs)
            {
                long target = cost.Value > long.MaxValue / TestServings ? long.MaxValue : cost.Value * TestServings;
                if (storage.GetCount(cost.Key) < target)
                    missing.Add(cost.Key, target - storage.GetCount(cost.Key));
            }
            if (missing.Count > 0 && !storage.TryDeposit(missing))
            {
                Debug.LogWarning("测试宠物已生成，食材补充未成功。");
                return;
            }

            Debug.Log($"测试宠物已就位。打开「管理」查看已雇佣的宠物，或点击玩家旁边的「待雇佣」。可以用「{recipe.dishName}」测试派工。");
        }
    }
}
