using BetterOtherRoles.Assets;
using BetterOtherRoles.Modules.Admin;
using BetterOtherRoles.Modules.Debug;
using BetterOtherRoles.Options;
using HarmonyLib;
using MiraAPI.GameEnd;
using MiraAPI.GameOptions;
using Reactor.Networking.Attributes;
using UnityEngine;

namespace BetterOtherRoles.Patches.Misc;

/// <summary>
///     Debug Mode (<see cref="BorDevOptions.TestMode"/>), for the host with the admin key:
///     - game rules: start with less than 4 players, and no game end (unless allowed in the Debug menu for the game);
///     - chat kept during the game, for the Debug commands (Modules/Commands/Debug);
///     - Debug button under the role guide button, opening the Debug menu (<see cref="BorDebugMenu"/>).
/// </summary>
[HarmonyPatch]
public static class TestModePatches
{
    private static int _vanillaMinPlayers = -1;
    private static bool _forceEndGame;
    private static GameOverReason? _forcedReason;
    private static GameObject? _debugButton;

    /// <summary>
    ///     Gets the Debug button of the HUD (copy of the guide button), once made.
    /// </summary>
    public static GameObject? DebugButton => _debugButton;

    /// <summary>
    ///     Gets a value indicating whether the game ends are allowed in this game despite the Debug Mode (Debug menu):
    ///     the real end of a game can be tested (Jester voted out, tasks...). Back to blocked at each game.
    /// </summary>
    public static bool GameEndsAllowed { get; private set; }

    // ---------------------------------------------------------------------------------------------------------------
    // Game rules
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///     Ends the game despite the test mode (/endgame command, Debug menu).
    /// </summary>
    public static void ForceEndGame(GameOverReason reason)
    {
        Info($"[TestMode] Forced game end: {reason}");
        _forceEndGame = true;
        try
        {
            GameManager.Instance.RpcEndGame(reason, false);
        }
        finally
        {
            _forceEndGame = false;
        }
    }

    /// <summary>
    ///     Ends the game with a MiraAPI game over despite the test mode (Debug menu): MiraAPI ends it later, through its
    ///     RPC; only this end is let through.
    /// </summary>
    /// <typeparam name="T">The game over.</typeparam>
    /// <param name="winners">The winners.</param>
    public static void ForceCustomGameOver<T>(IEnumerable<NetworkedPlayerInfo> winners)
        where T : CustomGameOver
    {
        _forcedReason = CustomGameOver.GameOverReason<T>();
        Info($"[TestMode] Forced custom game over {typeof(T).Name} (reason {_forcedReason})");
        CustomGameOver.Trigger<T>(winners);
    }

    /// <summary>
    ///     Allows or blocks again the game ends in this game (Debug menu).
    /// </summary>
    public static void ToggleGameEnds() => RpcSetGameEnds(PlayerControl.LocalPlayer, !GameEndsAllowed);

    // Sent by the host to everyone: each client knows whether the game will end (an ejection that ends the game does
    // not give the control back, BorJester).
    [MethodRpc((uint)BorRpc.DebugGameEnds)]
    private static void RpcSetGameEnds(PlayerControl host, bool allowed)
    {
        Info($"[TestMode] GameEnds RPC from {(host ? host.Data?.PlayerName : "?")}: allowed {allowed}, from the host {host && host.OwnerId == AmongUsClient.Instance.HostId}");
        if (!host || host.OwnerId != AmongUsClient.Instance.HostId) return;

        GameEndsAllowed = allowed;
        Info($"[Debug] game ends {(GameEndsAllowed ? "allowed" : "blocked")}");
    }

    // Each game starts with the game ends blocked.
    [HarmonyPatch(typeof(AmongUsClient), "CoStartGame")]
    [HarmonyPrefix]
    public static void CoStartGamePrefix()
    {
        Info($"[TestMode] Game start: game ends blocked again, Debug Mode active {BorDevOptions.IsTestModeActive}");
        GameEndsAllowed = false;
        _forcedReason = null;
        _lastBlocked = null;
    }

    [HarmonyPatch(typeof(GameStartManager), nameof(GameStartManager.Update))]
    [HarmonyPrefix]
    public static void GameStartManagerUpdatePrefix(GameStartManager __instance)
    {
        if (_vanillaMinPlayers < 0)
            _vanillaMinPlayers = __instance.MinPlayers;

        TurnOffWithoutAdminKey();

        var minPlayers = BorDevOptions.IsTestModeActive ? 1 : _vanillaMinPlayers;
        if (__instance.MinPlayers == minPlayers) return;

        // The start button is only refreshed when the player count changes: force it.
        Info($"[TestMode] Minimum players {__instance.MinPlayers} -> {minPlayers} (Debug Mode active {BorDevOptions.IsTestModeActive})");
        __instance.MinPlayers = minPlayers;
        __instance.LastPlayerCount = -1;
    }

    // A host without the admin key cannot use the Debug Mode: the saved value goes back to false.
    // Once the local player exists: SetValue sends the new value through it.
    private static void TurnOffWithoutAdminKey()
    {
        var option = OptionGroupSingleton<BorDevOptions>.Instance.TestMode;
        if (AmongUsClient.Instance.AmHost && !BorAdmin.IsAdmin && option.Value && PlayerControl.LocalPlayer)
            Info("[TestMode] Debug Mode turned off: host without the admin key");
        if (AmongUsClient.Instance.AmHost && !BorAdmin.IsAdmin && option.Value && PlayerControl.LocalPlayer)
            option.SetValue(false);
    }

    /// <summary>
    ///     Game end checks that always say "no" in test mode, the game end being blocked:
    ///     - after an ejection, the game only gives the control back if the game is not lost by deaths (impostors as many
    ///       as the crewmates): it then waited for the game end and stayed on a black screen;
    ///     - before opening a meeting, the host checks the task win: alone as an impostor, there is no crewmate task, so
    ///       the tasks counted as done and the meeting never opened ("Waiting for host").
    /// </summary>
    [HarmonyPatch(typeof(LogicGameFlowNormal), nameof(LogicGameFlowNormal.IsGameOverDueToDeath))]
    [HarmonyPatch(typeof(GameManager), nameof(GameManager.CheckTaskCompletion))]
    [HarmonyPrefix]
    [HarmonyPriority(Priority.First)]
    public static bool NoGameEndCheckPrefix(ref bool __result)
    {
        if (!BorDevOptions.IsTestModeActive || GameEndsAllowed) return true;

        __result = false;
        return false;
    }

    /// <summary>
    ///     Every game end (votes, kills, tasks, sabotages, MiraAPI game overs) goes through RpcEndGame: blocked in test
    ///     mode, except a forced end and the ends allowed in the Debug menu. A blocked end is written in the log.
    /// </summary>
    [HarmonyPatch(typeof(GameManager), nameof(GameManager.RpcEndGame))]
    [HarmonyPrefix]
    public static bool RpcEndGamePrefix(GameOverReason endReason)
    {
        if (_forceEndGame || GameEndsAllowed || !BorDevOptions.IsTestModeActive) return true;

        if (_forcedReason == endReason)
        {
            Info($"[TestMode] Forced game end let through: {endReason}");
            _forcedReason = null;
            return true;
        }

        // Once per reason (the game asks again at each frame).
        if (_lastBlocked != endReason)
            Info($"[Debug] game end blocked by the Debug Mode: {endReason}");
        _lastBlocked = endReason;
        return false;
    }

    private static GameOverReason? _lastBlocked;

    // Development Debug Log
    private static bool? _loggedSpawnWindow;

    // ---------------------------------------------------------------------------------------------------------------
    // Chat kept during the game (the commands are in Modules/Commands)
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///     Shows the chat to the host once the intro is over, except over the window of the spawn room choice
    ///     (Airship or <see cref="Modules.Spawn.BorSpawnChoice"/>), as for the other players.
    /// </summary>
    [HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
    [HarmonyPostfix]
    public static void HudManagerUpdatePostfix(HudManager __instance)
    {
        if (!IntroStatePatches.IntroEnded || !BorDebugActions.CanUse) return;

        var chatShown = __instance.Chat.chatButton.gameObject.activeInHierarchy;
        var spawnWindow = Minigame.Instance && Minigame.Instance.TryCast<SpawnInMinigame>();
        if (_loggedSpawnWindow != spawnWindow)
            Info($"[TestMode] Host chat in game: spawn room window {spawnWindow}, chat shown {chatShown}");
        _loggedSpawnWindow = spawnWindow; // Development Debug Log
        if (spawnWindow && chatShown)
            __instance.Chat.SetVisible(false);
        else if (!spawnWindow && !chatShown)
            __instance.Chat.SetVisible(true);
    }

    // ---------------------------------------------------------------------------------------------------------------
    // Debug button
    // ---------------------------------------------------------------------------------------------------------------

    /// <summary>
    ///     Debug button under the role guide button (copy of it): opens the Debug menu. Created once per HUD; shown only
    ///     to the host with the admin key, in game after the intro, with the Debug Mode (<see cref="BorDebugActions.CanUse"/>).
    ///     Called by <see cref="VerticalButtonGroupPatches"/>, which places it.
    /// </summary>
    /// <param name="guide">The role guide button.</param>
    public static void RefreshDebugButton(Transform guide)
    {
        if (!_debugButton)
            _debugButton = CreateDebugButton(guide);

        var visible = BorDebugActions.CanUse && IntroStatePatches.IntroEnded;
        if (_debugButton!.activeSelf != visible)
            Info($"[TestMode] Debug button visible: {visible}");
        if (_debugButton!.activeSelf != visible)
            _debugButton.SetActive(visible);
    }

    // No Selected sprite: the button is hidden once the menu opens.
    private static GameObject CreateDebugButton(Transform guide) =>
        VerticalButtonGroupPatches.CreateButton(guide, "BorDebugButton", BorAssets.DebugButton, BorAssets.DebugButtonActive, BorDebugMenu.Open);
}
