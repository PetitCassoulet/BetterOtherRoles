using AmongUs.GameOptions;
using BetterOtherRoles.Modules.Spectators;
using BetterOtherRoles.Roles.Other;
using HarmonyLib;
using Il2CppInterop.Runtime.InteropTypes.Arrays;
using MiraAPI.Roles;
using UnityEngine;

namespace BetterOtherRoles.Patches.Roles;

/// <summary>
///     Spectators in the game (TOU-Mira 1.7.9 RoleManagerPatches.SetSpectatorsAndModifiers, IntroScenePatches,
///     <see cref="BorSpectators"/>): left out of the role assignment (<see cref="RoleAssignmentPatches"/>), then given
///     the Spectator role; no tasks; out of the team shown in the intro (a spectator sees the spectators); dead at the
///     end of the intro, as crewmate ghosts (seen by the spectators only: BorSpectatorCamera), without the cracked glass
///     of the dead in meetings; never among the winners,
///     but shown the screen of the winners.
/// </summary>
[HarmonyPatch]
public static class SpectatorPatches
{
    // After the roles are given (by the mod or by MiraAPI): the spectators get theirs.
    [HarmonyPatch(typeof(RoleManager), nameof(RoleManager.SelectRoles))]
    [HarmonyPostfix]
    [HarmonyPriority(Priority.Low)]
    public static void SelectRolesPostfix()
    {
        if (!AmongUsClient.Instance.AmHost || BorSpectators.Count == 0) return;

        // Not an override: the intro waits for every player to have a role assigned (PlayerControl.CoSetRole).
        var role = (RoleTypes)RoleId.Get<SpectatorRole>();
        Info($"[Spectator] Spectator role given to {BorSpectators.Count} spectators");
        foreach (var player in GameData.Instance.AllPlayers.ToArray().Where(x => x != null && x.Object && BorSpectators.IsSpectator(x)))
            player.Object.RpcSetRole(role);
    }

    // No tasks: they would count for the crew.
    [HarmonyPatch(typeof(ShipStatus), nameof(ShipStatus.Begin))]
    [HarmonyPostfix]
    public static void BeginPostfix()
    {
        if (!AmongUsClient.Instance.AmHost || BorSpectators.Count == 0) return;

        Info($"[Spectator] Tasks of {BorSpectators.Count} spectators removed");
        foreach (var player in GameData.Instance.AllPlayers.ToArray().Where(BorSpectators.IsSpectator))
            player.RpcSetTasks(new Il2CppStructArray<byte>(0));
    }

    // Out of the team shown in the intro; a spectator sees the spectators, itself first.
    [HarmonyPatch(typeof(IntroCutscene), nameof(IntroCutscene.BeginCrewmate))]
    [HarmonyPrefix]
    public static void BeginCrewmatePrefix(ref Il2CppSystem.Collections.Generic.List<PlayerControl> teamToDisplay)
    {
        if (BorSpectators.Count == 0) return;

        var spectators = PlayerControl.AllPlayerControls.ToArray().Where(x => x && BorSpectators.IsSpectator(x.Data)).ToList();
        if (BorSpectators.IsSpectator(PlayerControl.LocalPlayer.Data))
        {
            teamToDisplay = new Il2CppSystem.Collections.Generic.List<PlayerControl>();
            teamToDisplay.Add(PlayerControl.LocalPlayer);
            foreach (var player in spectators.Where(x => !x.AmOwner))
                teamToDisplay.Add(player);
            return;
        }

        foreach (var player in spectators)
            teamToDisplay.Remove(player);
    }

    // Color of the title before the game makes it red ("Defeat"): given back for a spectator.
    private static Color _winTextColor;

    [HarmonyPatch(typeof(EndGameManager), "SetEverythingUp")]
    [HarmonyPrefix]
    public static void SetEverythingUpPrefix(EndGameManager __instance)
    {
        _winTextColor = __instance.WinText.color;
    }

    // A spectator never wins, but sees the screen of the winners ("Victory", blue bar) instead of "Defeat". First, so
    // that the summary (EndGameSummaryPatches) keeps this title.
    [HarmonyPatch(typeof(EndGameManager), "SetEverythingUp")]
    [HarmonyPostfix]
    [HarmonyPriority(Priority.First)]
    public static void SetEverythingUpPostfix(EndGameManager __instance)
    {
        var local = EndGameResult.CachedLocalPlayer;
        var spectator = local != null && Modules.Summary.BorGameHistory.Players.Any(x => x.IsSpectator && x.PlayerName == local.PlayerName);        if (!spectator || EndGameResult.CachedGameOverReason == GameOverReason.ImpostorDisconnect) return;

        Info($"[Spectator] End screen of a spectator shown as a victory ({EndGameResult.CachedGameOverReason})");
        __instance.WinText.text = TranslationController.Instance.GetString(StringNames.Victory);
        __instance.WinText.color = _winTextColor;
        __instance.BackgroundBar.material.SetColor("_Color", Palette.CrewmateBlue);
    }

    // A spectator is shown as a ghost in the intro (team, then role), without its pet.
    [HarmonyPatch(typeof(IntroCutscene), nameof(IntroCutscene.CreatePlayer))]
    [HarmonyPostfix]
    public static void CreatePlayerPostfix(NetworkedPlayerInfo pData, PoolablePlayer __result)
    {
        if (!__result || !BorSpectators.IsSpectator(pData)) return;

        __result.SetBodyAsGhost();
        __result.Cosmetics.SetGhost();
        __result.Cosmetics.SetPetVisible(false);
    }

    // No tasks tab for a spectator (its role tab only).
    [HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
    [HarmonyPostfix]
    public static void HudUpdatePostfix(HudManager __instance)
    {
        if (BorSpectators.Count == 0 || !ShipStatus.Instance || !__instance.TaskPanel || !PlayerControl.LocalPlayer) return;

        if (__instance.TaskPanel.gameObject.activeSelf && BorSpectators.IsSpectator(PlayerControl.LocalPlayer.Data))
            __instance.TaskPanel.gameObject.SetActive(false);
    }

    // Dead at the end of the intro, on every client: the ghost role of the Spectator (crewmate ghost) given as for any
    // death.
    [HarmonyPatch(typeof(IntroCutscene), nameof(IntroCutscene.OnDestroy))]
    [HarmonyPostfix]
    public static void IntroOnDestroyPostfix()
    {
        Info($"[Spectator] End of the intro: {BorSpectators.Count} spectators made ghosts");
        foreach (var player in PlayerControl.AllPlayerControls.ToArray().Where(x => x && x.Data != null && !x.Data.IsDead && BorSpectators.IsSpectator(x.Data)))
            player.Die(DeathReason.Exile, true);
    }

    // Not in the meetings: the vote area of a spectator is hidden, the ones after it move up (after the order of the game
    // and the shuffle of BOR, which moves the living only).
    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.SortButtons))]
    [HarmonyPostfix]
    [HarmonyPriority(Priority.Low)]
    public static void SortButtonsPostfix(MeetingHud __instance)
    {
        if (BorSpectators.Count == 0) return;

        // Order shown: rows from the top, then from the left.
        var areas = __instance.playerStates.Where(x => x)
            .OrderByDescending(x => Math.Round(x.transform.localPosition.y, 2))
            .ThenBy(x => x.transform.localPosition.x)
            .ToList();
        var places = areas.Select(x => x.transform.localPosition).ToList();
        var shown = areas.Where(x => !BorSpectators.IsSpectator(x.PlayerId)).ToList();
        for (var i = 0; i < shown.Count; i++)
            shown[i].transform.localPosition = places[i];

        foreach (var area in areas.Where(x => BorSpectators.IsSpectator(x.PlayerId)))
            area.gameObject.SetActive(false);
    }

    // Kept hidden (the game can show the vote areas again during the meeting).
    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Update))]
    [HarmonyPostfix]
    public static void MeetingUpdatePostfix(MeetingHud __instance)
    {
        if (BorSpectators.Count == 0) return;

        foreach (var area in __instance.playerStates)
        {
            if (area && area.gameObject.activeSelf && BorSpectators.IsSpectator(area.PlayerId))
                area.gameObject.SetActive(false);
        }
    }

    // A spectator is not dead: no cracked glass in meetings, as for a dead player (the skip button still hidden, it does
    // not vote).
    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.SetForegroundForDead))]
    [HarmonyPrefix]
    public static bool SetForegroundForDeadPrefix(MeetingHud __instance)
    {
        if (!BorSpectators.IsSpectator(PlayerControl.LocalPlayer ? PlayerControl.LocalPlayer.Data : null)) return true;

        Info("[Spectator] Meeting: no cracked glass for the spectator"); // Development Debug Log
        __instance.hasForegroundForDeadBeenSet = true;
        __instance.SkipVoteButton.gameObject.SetActive(false);
        return false;
    }

    // A spectator, now a crewmate ghost, does not win with the crew.
    [HarmonyPatch(typeof(CrewmateGhostRole), nameof(CrewmateGhostRole.DidWin))]
    [HarmonyPostfix]
    public static void GhostDidWinPostfix(CrewmateGhostRole __instance, ref bool __result)
    {
        if (__result && __instance.Player && BorSpectators.IsSpectator(__instance.Player.Data)) // Development Debug Log
            Info($"[Spectator] {__instance.Player.Data.PlayerName} would win as a crewmate ghost: refused");
        if (__result && __instance.Player && BorSpectators.IsSpectator(__instance.Player.Data))
            __result = false;
    }
}
