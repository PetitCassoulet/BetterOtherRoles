using System.Reflection;
using BetterOtherRoles.Keybinds;
using BetterOtherRoles.Modules.Debug;
using BetterOtherRoles.Modules.Display;
using HarmonyLib;
using MiraAPI.Keybinds;
using Rewired;
using UnityEngine;

namespace BetterOtherRoles.Patches.Keybinds;

/// <summary>
///     Adapts MiraAPI's keybinds to BetterOtherRoles: removes MiraAPI's generic ability keybinds (each role has its own),
///     and applies <see cref="BorKeybindRules"/> to the conflicts shown in red.
/// </summary>
[HarmonyPatch(typeof(KeybindManager))]
public static class KeybindManagerPatches
{
    [HarmonyPrefix]
    [HarmonyPatch("RewiredInit")]
    public static void RewiredInitPrefix()
    {
        MiraKeybind[] generic =
        [
            MiraGlobalKeybinds.PrimaryAbility,
            MiraGlobalKeybinds.SecondaryAbility,
            MiraGlobalKeybinds.TertiaryAbility,
            MiraGlobalKeybinds.ModifierPrimaryAbility,
            MiraGlobalKeybinds.ModifierSecondaryAbility,
            MiraGlobalKeybinds.ModifierTertiaryAbility,
        ];
        KeybindManager.Keybinds.RemoveAll(generic.Contains);
        Info($"[Keybinds] Rewired init: generic MiraAPI keybinds removed, {KeybindManager.Keybinds.Count} keybinds left");
    }

    [HarmonyPostfix]
    [HarmonyPatch("RewiredInit")]
    public static void RewiredInitPostfix()
    {
        BorKeybindRules.RefreshAdminKeybinds();
        BorKeybinds.DebugMenu.OnActivate(BorDebugMenu.Toggle);
        BorKeybinds.Zoom.OnActivate(BorZoom.ToggleFromKey);
        Modules.Spectators.BorSpectatorCamera.RegisterKeys();
        BorPadKeys.RemoveDefaultGameMappings();
        BorPadKeys.SetDefaultGameKeys();
        Info("[Keybinds] Rewired init done: Debug menu, zoom and spectator camera keys registered");
    }

    // The role names are written when Remap Controls opens (ControlMapperPatches), not here: Rewired starts
    // before the RoleManager (see BorKeybindRules.RefreshNames).

    [HarmonyPostfix]
    [HarmonyPatch(nameof(KeybindManager.GetConflicts))]
    public static void GetConflictsPostfix(Dictionary<KeyboardKeyCode, List<MiraKeybind>> __result)
    {
        foreach (var key in __result.Keys.ToList())
        {
            var keybinds = __result[key];
            var conflicting = keybinds.Where(keybind => keybinds.Any(other => BorKeybindRules.Conflicts(keybind, other))).ToList();
            if (conflicting.Count > 0)
            {
                __result[key] = conflicting;
            }
            else
            {
                __result.Remove(key);
            }
        }
    }

    private static readonly MethodInfo IsControllerActionActiveMethod = AccessTools.Method(typeof(KeybindUtils), "IsControllerActionActive");

    // MiraAPI asks for the conflicts at each frame while the settings menu is open: kept this long.
    private const float ConflictsCacheTime = 0.5f;

    private static List<ActionElementMap>? _conflicts;
    private static bool _conflictsEnabledOnly;
    private static float _conflictsTime;

    /// <summary>
    ///     The controller conflicts of MiraAPI with <see cref="BorKeybindRules"/>, computed another way: MiraAPI compares
    ///     every mapping of every map with all the others, through the game, then the rules did it again; with the keys of
    ///     the mod (added to every controller model) the settings menu ran at 1 FPS (12/12). The mappings are read once,
    ///     grouped by controller and element, and only the mappings of the same element are compared. Same result as
    ///     MiraAPI followed by the rules: same categories (or 0), exclusive actions, Rewired assignment conflict.
    /// </summary>
    [HarmonyPrefix]
    [HarmonyPatch(nameof(KeybindManager.GetControllerConflicts))]
    public static bool GetControllerConflictsPrefix(bool enabledOnly, ref List<ActionElementMap> __result)
    {
        if (_conflicts != null && _conflictsEnabledOnly == enabledOnly && Time.unscaledTime < _conflictsTime + ConflictsCacheTime)
        {
            __result = [.. _conflicts];
            return false;
        }

        // The exclusive keys of MiraAPI, and every key of the mod: the keys of the interface (chat, task list, tab of the
        // role, guide) are not exclusive (MiraAPI then leaves the game actions on their button alone), yet they conflict
        // as the others (the tab of the role on the vent button).
        var exclusive = KeybindManager.Keybinds
            .Where(x => x.RewiredInputAction != null && (x.Exclusive || x is BorKeybind) &&
                        (!enabledOnly || (bool)IsControllerActionActiveMethod.Invoke(null, [x.RewiredInputAction.id])!))
            .Select(x => x.RewiredInputAction!.id)
            .ToHashSet();

        var player = ReInput.players.GetPlayer(0);
        var mappings = new List<(ActionElementMap Map, int Joystick, int Category, bool MapEnabled, int Action, int Element, ControllerElementType Type)>();
        for (var i = 0; i < player.controllers.joystickCount; i++)
        {
            var joystick = player.controllers.Joysticks[i];
            var maps = new Il2CppSystem.Collections.Generic.List<ControllerMap>(
                player.controllers.maps.GetMaps(joystick).Cast<Il2CppSystem.Collections.Generic.IEnumerable<ControllerMap>>()).ToArray();
            foreach (var map in maps)
            {
                var category = map.categoryId;
                var mapEnabled = map.enabled;
                foreach (var element in map.GetElementMaps())
                {
                    if (!element.enabled || !exclusive.Contains(element.actionId)) continue;

                    mappings.Add((element, i, category, mapEnabled, element.actionId, element.elementIdentifierId, element.elementType));
                }
            }
        }

        var conflicts = new List<ActionElementMap>();
        var added = new HashSet<IntPtr>();
        var pairs = new List<string>(); // Development Debug Log
        foreach (var group in mappings.GroupBy(x => (x.Joystick, x.Element, x.Type)).Where(x => x.Count() > 1))
        {
            var list = group.ToList();
            foreach (var a in list)
            {
                if (added.Contains(a.Map.Pointer) || (enabledOnly && !a.MapEnabled)) continue;

                var other = list.FirstOrDefault(b =>
                    b.Action != a.Action &&
                    (enabledOnly ? b.MapEnabled : a.Category == b.Category || a.Category == 0 || b.Category == 0) &&
                    BorKeybindRules.Conflicts(a.Action, b.Action) &&
                    a.Map.CheckForAssignmentConflict(b.Map));
                if (other.Map == null) continue;

                added.Add(a.Map.Pointer);
                conflicts.Add(a.Map);
                pairs.Add($"{ActionName(a.Action)} (cat {a.Category}) / {ActionName(other.Action)} (cat {other.Category}) on element {a.Element}"); // Development Debug Log
            }
        }

        Info($"[Keybinds] Controller conflicts: {conflicts.Count} of {mappings.Count} mappings (enabled only {enabledOnly})"); // Development Debug Log
        if (pairs.Count > 0) Info($"[Keybinds] Conflicting: {string.Join(", ", pairs)}"); // Development Debug Log
        _conflicts = conflicts;
        _conflictsEnabledOnly = enabledOnly;
        _conflictsTime = Time.unscaledTime;
        __result = [.. conflicts];
        return false;
    }

    // Development Debug Log: the name of a Rewired action, for the conflicts (looked for by id: GetAction of Rewired
    // here took a place in the list, which gave the name of another action).
    private static string ActionName(int action)
    {
        var name = KeybindUtils.RewiredInputManager?.userData.actions.ToArray().FirstOrDefault(x => x.id == action)?.name;
        return $"{name ?? "?"}#{action.ToString(System.Globalization.CultureInfo.InvariantCulture)}";
    }
}
