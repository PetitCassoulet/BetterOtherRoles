using System.Collections;
using System.Reflection;
using BepInEx.Unity.IL2CPP.Utils.Collections;
using BetterOtherRoles.Modules.Editions;
using CorsacCosmetics.Components;
using CorsacCosmetics.Cosmetics;
using HarmonyLib;
using UnityEngine;

namespace BetterOtherRoles.Patches.Misc;

/// <summary>
///     Page of the hats, visors and pets tabs (CorsacCosmetics groups) kept until the game closes: the page component
///     of CorsacCosmetics goes away with the customization menu, so the tab opened again showed the first page. When
///     the tab opens without it, the component is added with the page kept, before CorsacCosmetics fills the tab (it
///     uses the one already there).
/// </summary>
[HarmonyPatch]
public static class CosmeticPagePatches
{
    // Page kept per tab.
    private static readonly Dictionary<string, int> Pages = [];

    private static readonly PropertyInfo CurrentTab = AccessTools.Property(typeof(InventoryTabPaginationBehaviour), nameof(InventoryTabPaginationBehaviour.CurrentTab));

    /// <summary>
    ///     OnEnable of the three tabs (a class of its own: Harmony does not mix TargetMethods with annotated methods).
    /// </summary>
    [HarmonyPatch]
    public static class TabOnEnable
    {
        public static IEnumerable<MethodBase> TargetMethods()
        {
            yield return AccessTools.Method(typeof(HatsTab), nameof(HatsTab.OnEnable));
            yield return AccessTools.Method(typeof(VisorsTab), nameof(VisorsTab.OnEnable));
            yield return AccessTools.Method(typeof(PetsTab), nameof(PetsTab.OnEnable));
        }

        // Before CorsacCosmetics, which replaces OnEnable. Only when the menu was opened again: a change of page
        // enables the tab again with the component still there.
        [HarmonyPriority(Priority.First)]
        public static void Prefix(InventoryTab __instance)
        {
            var key = GetKey(__instance);
            if (key == nameof(HatsTab))
                BorEditions.HideEterzxPage();
            if (key == null || !Pages.TryGetValue(key, out var page) || __instance.GetComponent<InventoryTabPaginationBehaviour>()) return;

            // A page no longer there (the Eterzx one left out): the first page.
            if (key == nameof(HatsTab) && CosmeticsCatalog.Instance != null && page > CosmeticsCatalog.Instance.HatGroups.Count)
                page = 0;

            var pagination = __instance.gameObject.AddComponent<InventoryTabPaginationBehaviour>();
            Info($"[Cosmetics] {key} opened again on the kept page {page}");
            CurrentTab.SetValue(pagination, page);
        }

        // CorsacCosmetics fills the tab over several frames: the game only gives the gamepad the chips already there
        // when the tab opens, and none after a change of page, so the gamepad stopped before the last chips.
        public static void Postfix(InventoryTab __instance)
        {
            if (GetKey(__instance) != null)
                __instance.StartCoroutine(CoAddChips(__instance).WrapToIl2Cpp());
        }

        // The chips of the tab given to the gamepad as they come, until no chip was added during a frame
        // (CorsacCosmetics adds at least one after each frame it waits).
        private static IEnumerator CoAddChips(InventoryTab tab)
        {
            var count = -1;
            while (tab && tab.isActiveAndEnabled && tab.ColorChips.Count != count)
            {
                count = tab.ColorChips.Count;
                AddChips(tab);
                yield return null;
            }

            // Development Debug Log
            Info($"[Cosmetics] {GetKey(tab)} chips given to the gamepad: {count}");
        }

        private static void AddChips(InventoryTab tab)
        {
            var menu = PlayerCustomizationMenu.Instance;
            var controller = ControllerManager.Instance;
            if (!menu || !controller || controller.CurrentUiState == null || controller.CurrentUiState.MenuName != menu.name) return;

            controller.ClearDestroyedSelectableUiElements();
            foreach (var chip in tab.ColorChips)
            {
                if (chip)
                    controller.AddSelectableUiElement(chip.Button);
            }

            // The selected chip of the page left is gone: the first one of the new page.
            if (controller.CurrentUiState.CurrentSelection || tab.ColorChips.Count == 0 || !tab.ColorChips[0]) return;

            Info($"[Cosmetics] {GetKey(tab)}: first chip of the page selected"); // Development Debug Log
            controller.SetCurrentSelected(tab.ColorChips[0].Button);
        }
    }

    // Rewired actions of the menus: LB, RB (RewiredConstsEnum.Action MenuLB, MenuRB).
    private const int MenuLB = 52;
    private const int MenuRB = 53;

    /// <summary>
    ///     The pages with a controller: LB the page before, RB the next one. Their arrows shown: CorsacCosmetics makes them
    ///     from the back button of the menu, which the game turns off with a controller (the copies were made off).
    /// </summary>
    [HarmonyPatch(typeof(PlayerCustomizationMenu), nameof(PlayerCustomizationMenu.Update))]
    [HarmonyPostfix]
    public static void MenuUpdatePostfix(PlayerCustomizationMenu __instance)
    {
        if (__instance.selectedTab < 0 || __instance.selectedTab >= __instance.Tabs.Length) return;

        var pagination = __instance.Tabs[__instance.selectedTab].Tab.GetComponent<InventoryTabPaginationBehaviour>();
        if (!pagination) return;

        ShowArrow(pagination!.backButton, MenuLB);
        ShowArrow(pagination.nextButton, MenuRB);

        var controller = ControllerManager.Instance;
        if (!controller || controller.CurrentUiState == null || controller.CurrentUiState.MenuName != __instance.name) return;

        var player = Rewired.ReInput.players.GetPlayer(0);
        if (player.GetButtonDown(MenuLB))
            pagination.PreviousPage();
        else if (player.GetButtonDown(MenuRB))
            pagination.NextPage();
    }

    // Name of the controller icon put on a page arrow.
    private const string GlyphName = "BorPageGlyph";

    // The icon under its arrow (in the space of the arrow), and its height on the screen.
    private const float GlyphY = -0.45f;
    private const float GlyphHeight = 0.25f;

    private static void ShowArrow(PassiveButton? arrow, int action)
    {
        if (!arrow) return;

        if (!arrow!.gameObject.activeSelf)
        {
            Info($"[Cosmetics] Page arrow {arrow.name} shown (made off with a controller)"); // Development Debug Log
            arrow.gameObject.SetActive(true);
        }

        ShowGlyph(arrow, action);
    }

    // The controller button of an arrow (LB, RB) under it, as the game shows them (with a controller only).
    private static void ShowGlyph(PassiveButton arrow, int action)
    {
        var glyph = arrow.transform.Find(GlyphName);
        if (!glyph)
        {
            var arrowRenderer = arrow.GetComponent<SpriteRenderer>();
            var icon = new GameObject(GlyphName) { layer = arrow.gameObject.layer };
            icon.transform.SetParent(arrow.transform, false);
            icon.transform.localPosition = new Vector3(0f, GlyphY, -1f);
            var renderer = icon.AddComponent<SpriteRenderer>();
            if (arrowRenderer)
            {
                renderer.sortingLayerID = arrowRenderer!.sortingLayerID;
                renderer.sortingOrder = arrowRenderer.sortingOrder + 1;
            }

            var display = icon.AddComponent<ActionMapGlyphDisplay>();
            display.actionToDisplayMappedGlyphFor = (RewiredConstsEnum.Action)action;
            display.UpdateGlyphDisplay();
            glyph = icon.transform;
            Info($"[Cosmetics] Controller icon {action} put under the page arrow {arrow.name}"); // Development Debug Log
        }

        // One height on the screen, whatever the picture of the controller.
        var sprite = glyph!.GetComponent<SpriteRenderer>();
        var scale = arrow.transform.lossyScale.y;
        if (!sprite || !sprite!.sprite || sprite.sprite.bounds.size.y < 0.001f || Mathf.Approximately(scale, 0f)) return;

        var size = GlyphHeight / (sprite.sprite.bounds.size.y * scale);
        if (!Mathf.Approximately(glyph.localScale.y, size))
            glyph.localScale = new Vector3(size, size, 1f);
    }

    // CorsacCosmetics changes the page by disabling then enabling the tab, which does not stop its coroutines: the page
    // left still being filled went on adding its chips to the new one (and the hat names gave the scroller their
    // count, too small: the scrolling stopped halfway down).
    [HarmonyPatch(typeof(InventoryTabPaginationBehaviour), nameof(InventoryTabPaginationBehaviour.NextPage))]
    [HarmonyPatch(typeof(InventoryTabPaginationBehaviour), nameof(InventoryTabPaginationBehaviour.PreviousPage))]
    [HarmonyPrefix]
    public static void PageChangingPrefix(InventoryTabPaginationBehaviour __instance)
    {
        if (!__instance.tab) return;

        // Development Debug Log
        Info($"[Cosmetics] Page change: coroutines of the tab stopped ({__instance.tab.ColorChips.Count} chips)");
        __instance.tab.StopAllCoroutines();
    }

    [HarmonyPatch(typeof(InventoryTabPaginationBehaviour), nameof(InventoryTabPaginationBehaviour.NextPage))]
    [HarmonyPatch(typeof(InventoryTabPaginationBehaviour), nameof(InventoryTabPaginationBehaviour.PreviousPage))]
    [HarmonyPostfix]
    public static void PageChangedPostfix(InventoryTabPaginationBehaviour __instance)
    {
        var key = __instance.tab ? GetKey(__instance.tab) : null;
        if (key != null)
            Info($"[Cosmetics] {key} page kept: {__instance.CurrentTab}");
        if (key != null)
            Pages[key] = __instance.CurrentTab;
    }

    // The tab, from its real type (GetType() of a game object can give the base type).
    private static string? GetKey(InventoryTab tab)
    {
        if (tab.TryCast<HatsTab>()) return nameof(HatsTab);
        if (tab.TryCast<VisorsTab>()) return nameof(VisorsTab);
        return tab.TryCast<PetsTab>() ? nameof(PetsTab) : null;
    }
}
