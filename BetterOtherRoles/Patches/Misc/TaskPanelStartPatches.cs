using BetterOtherRoles.LocalSettings;
using HarmonyLib;
using MiraAPI.LocalSettings;
using MiraHudPatches = MiraAPI.Patches.Roles.HudManagerPatches;

namespace BetterOtherRoles.Patches.Misc;

/// <summary>
///     The task list and the tab of the role open or closed at the start of a game, as set in the local settings
///     (<see cref="BorLocalSettingsTab.TaskListOpenAtStart"/>, <see cref="BorLocalSettingsTab.RoleTabOpenAtStart"/>, both
///     closed by default): the game starts with the task list open (and keeps it as it was from one game to the next),
///     MiraAPI makes the tab of the role closed. The tab of the role is set each time MiraAPI makes it for a living
///     player (start of the game, change of role), not when it is made again for the ghost.
/// </summary>
[HarmonyPatch]
public static class TaskPanelStartPatches
{
    private static BorLocalSettingsTab Settings => LocalSettingsTabSingleton<BorLocalSettingsTab>.Instance;

    // The tab of the role already set (its instance).
    private static int _roleTabSet;

    // The start of the intro: the task list as set.
    [HarmonyPatch(typeof(HudManager), nameof(HudManager.CoShowIntro))]
    [HarmonyPrefix]
    public static void CoShowIntroPrefix(HudManager __instance)
    {
        if (!__instance.TaskPanel) return;

        __instance.TaskPanel.open = Settings.TaskListOpenAtStart.Value;
        Info($"[TaskPanel] Start of the game: task list open {__instance.TaskPanel.open}"); // Development Debug Log
    }

    // After MiraAPI, which makes the tab of the role in its update.
    [HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
    [HarmonyPostfix]
    [HarmonyAfter("mira.api")]
    public static void UpdatePostfix()
    {
        var roleTab = MiraHudPatches.RoleTab;
        if (!roleTab || roleTab!.GetInstanceID() == _roleTabSet) return;

        _roleTabSet = roleTab.GetInstanceID();
        var local = PlayerControl.LocalPlayer;
        if (!local || !local.Data || local.Data.IsDead) return;

        roleTab.open = Settings.RoleTabOpenAtStart.Value;
        Info($"[TaskPanel] Tab of the role made: open {roleTab.open}"); // Development Debug Log
    }
}
