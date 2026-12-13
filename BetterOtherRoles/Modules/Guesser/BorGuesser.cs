using System.Globalization;
using AmongUs.GameOptions;
using BetterOtherRoles.Assets;
using BetterOtherRoles.Modifiers.Universal;
using BetterOtherRoles.Modules.Debug;
using BetterOtherRoles.Modules.Meeting;
using BetterOtherRoles.Modules.Spectators;
using BetterOtherRoles.Modules.Roles;
using BetterOtherRoles.Options.Roles.Mixed;
using BetterOtherRoles.Patches.Roles;
using BetterOtherRoles.Roles;
using BetterOtherRoles.Roles.Crewmate;
using BetterOtherRoles.Roles.Impostor;
using BetterOtherRoles.Roles.Other;
using HarmonyLib;
using MiraAPI.GameOptions;
using MiraAPI.Modifiers;
using MiraAPI.Networking;
using MiraAPI.Roles;
using MiraAPI.Translation;
using Reactor.Networking.Attributes;
using Reactor.Networking.Rpc;
using UnityEngine;
using Object = UnityEngine.Object;

namespace BetterOtherRoles.Modules.Guesser;

/// <summary>
///     Guess of a role in a meeting (BetterOtherRoles 1.7.1 Guesser: MeetingHudPatch.guesserOnClick, RPC guesserShoot),
///     for every guesser role (<see cref="GetSettings"/>; the <see cref="EvilGuesserRole"/> and the <see cref="NiceGuesserRole"/>). A target button on
///     each living line opens a phone with the roles that can spawn; a role, then its confirmation, makes the guess.
///     Right, the player dies; wrong, the guesser dies. The death in the meeting is handled by
///     <see cref="Meeting.BorMeetingDeaths"/> (votes given back, line set dead).
/// </summary>
[HarmonyPatch]
public static class BorGuesser
{
    private const string ButtonName = "BorShootButton";

    // Guesses made in the game, per guesser, on every client.
    private static readonly Dictionary<byte, int> ShotsUsed = [];

    // Death animation waiting for the murder, per dying player.
    private static readonly Dictionary<byte, byte> PendingAnimations = [];

    private static bool _shotThisMeeting;
    private static byte _currentTarget = byte.MaxValue;
    private static BorPhoneMenu? _menu;

    /// <summary>
    ///     Guess settings of a player, or null when it is not a living guesser.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns>The settings, or null.</returns>
    public static BorGuesserSettings? GetSettings(PlayerControl player)
    {
        if (!player || player.Data == null || player.Data.IsDead || !BorGuesserSpawn.IsGuesser(player.Data.Role)) return null;

        // Both Guessers share the Guesser settings; only the Evil Guesser may be kept from guessing the Spy.
        var options = OptionGroupSingleton<GuesserOptions>.Instance;
        return new BorGuesserSettings((int)options.NumberOfShots.Value, options.MultipleShotsPerMeeting.Value, options.KillsThroughShield.Value,
            player.Data.Role is NiceGuesserRole || options.EvilCanGuessSpy.Value);
    }

    /// <summary>
    ///     Guesses left in the game for a guesser.
    /// </summary>
    /// <param name="player">The guesser.</param>
    /// <param name="settings">Its settings.</param>
    /// <returns>The guesses left.</returns>
    public static int ShotsLeft(PlayerControl player, BorGuesserSettings settings)
    {
        var used = ShotsUsed.TryGetValue(player.PlayerId, out var count) ? count : 0;
        return Math.Max(0, settings.Shots - used);
    }

    /// <summary>
    ///     The Shifter and the chosen player swap their roles: the guesses used go with the role.
    /// </summary>
    /// <param name="first">The Shifter.</param>
    /// <param name="second">The chosen player.</param>
    public static void SwapOwners(byte first, byte second) => Modifiers.BorShiftState.SwapKeys(ShotsUsed, first, second);

    /// <summary>
    ///     Roles shown in the guess list: Crewmate, Impostor and the mod roles that can spawn (chance and count above 0,
    ///     with the roles that come with them, the spawn condition of the role met), without the role of the guesser.
    ///     As in BetterOtherRoles 1.7.1 (MeetingPatch): the Spy only if the guesser may guess it, the Snitch not once a
    ///     Snitch has done all its tasks (<see cref="GuesserOptions.CantGuessSnitchTasksDone"/>). The Guessers come from
    ///     the Guesser setting (<see cref="BorGuesserSpawn"/>), not from their own chance.
    /// </summary>
    /// <param name="guesser">The guesser.</param>
    /// <returns>The roles.</returns>
    public static List<RoleBehaviour> GetGuessableRoles(PlayerControl guesser)
    {
        var roleOptions = GameOptionsManager.Instance.CurrentGameOptions.RoleOptions;
        var own = guesser.Data.Role.Role;
        var settings = GetSettings(guesser);
        var impostors = PlayerControl.AllPlayerControls.ToArray().Count(x => x && Patches.Roles.AliveRolePatches.GetRole(x) is { IsImpostor: true });
        var hideSnitch = OptionGroupSingleton<GuesserOptions>.Instance.CantGuessSnitchTasksDone.Value && Roles.BorSnitch.AnySnitchTasksDone();
        Info($"[Guesser] Snitch in the guess list: {!hideSnitch}"); // Development Debug Log
        var ids = new HashSet<RoleTypes> { RoleTypes.Crewmate, RoleTypes.Impostor };
        foreach (var role in CustomRoleManager.CustomRoleBehaviours)
        {
            if (role is not ICustomRole || role.IsDead || role is FallenRole or SpectatorRole) continue;
            if (!CustomRoleUtils.CanSpawnOnCurrentMode(role)) continue;
            if (role is ISpawnConditionRole condition && !condition.CanSpawn(impostors)) continue;
            if (role is SpyRole && settings is { CanGuessSpy: false }) continue;
            if (role is SnitchRole && hideSnitch) continue;
            if (BorGuesserSpawn.IsGuesser(role))
            {
                if (role is NiceGuesserRole ? BorGuesserSpawn.CanBeNice : BorGuesserSpawn.CanBeEvil)
                    ids.Add(role.Role);

                continue;
            }

            if (roleOptions.GetChancePerGame(role.Role) <= 0 || roleOptions.GetNumPerGame(role.Role) <= 0) continue;

            ids.Add(role.Role);
            if (role is IHasDependentRole { DependentRoleId: { } dependentId, DependentRoleChance: > 0 })
                ids.Add((RoleTypes)dependentId);
        }

        ids.Remove(own);
        return ids.Select(GetRole).OfType<RoleBehaviour>().Where(x => (bool)x).ToList();
    }

    // Each meeting: the target buttons of the local guesser.
    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Start))]
    [HarmonyPostfix]
    public static void MeetingStartPostfix(MeetingHud __instance)
    {
        _shotThisMeeting = false;
        _currentTarget = byte.MaxValue;
        var local = PlayerControl.LocalPlayer;
        var settings = GetSettings(local);
        if (settings == null) return;

        var left = ShotsLeft(local, settings);
        Info($"[Guesser] Meeting: {local.Data.PlayerName} is a guesser, {left} guess(es) left");
        if (left <= 0) return;

        foreach (var area in __instance.playerStates)
        {
            if (!area || area.AmDead) continue;

            var targetId = (byte)area.PlayerId;
            if (targetId == local.PlayerId || BorSpectators.IsSpectator(targetId)) continue;

            AddButton(area, targetId);
        }
    }

    // Results of the vote: the guess phone closes.
    [HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.VotingComplete))]
    [HarmonyPostfix]
    public static void VotingCompletePostfix()
    {
        CloseMenu("votes complete");
    }

    [HarmonyPatch(typeof(AmongUsClient), "CoStartGame")]
    [HarmonyPrefix]
    public static void CoStartGamePrefix()
    {
        Info("[Guesser] Reset: no guess made");
        ShotsUsed.Clear();
        PendingAnimations.Clear();
        _shotThisMeeting = false;
        _currentTarget = byte.MaxValue;
        _menu = null;
    }

    /// <summary>
    ///     A guess, sent by the guesser: the guess is counted, the dying player sees the kill, the dead read the guess in
    ///     the chat (BetterOtherRoles 1.7.1), and the host kills (<see cref="HostKill"/>). Handled after it is sent, and
    ///     the kill last: everyone gets the guess (its death animation) before the murder, the guesser being the host or
    ///     not.
    /// </summary>
    [MethodRpc((uint)BorRpc.GuesserShoot, LocalHandling = RpcLocalHandling.After)]
    public static void RpcGuesserShoot(this PlayerControl guesser, byte targetId, byte dyingId, ushort roleId, byte animation, bool ignoreDefense)
    {
        if (!guesser || guesser.Data == null) return;

        // The death animation plays on the line when the murder comes (AfterMurderHandler).
        PendingAnimations[dyingId] = animation;

        var used = ShotsUsed.TryGetValue(guesser.PlayerId, out var count) ? count + 1 : 1;
        ShotsUsed[guesser.PlayerId] = used;

        var target = GameData.Instance.GetPlayerById(targetId);
        var dying = GameData.Instance.GetPlayerById(dyingId);
        var role = GetRole((RoleTypes)roleId);
        var roleName = role ? GetRoleName(role!) : roleId.ToString(CultureInfo.InvariantCulture);
        Info($"[Guesser] Guess RPC received: {guesser.Data.PlayerName} guessed {roleName} for {(target != null ? target.PlayerName : "?")}, " +
             $"{(dying != null ? dying.PlayerName : "?")} dies, {used} guess(es) used");

        if (role && dyingId == guesser.PlayerId)
            Summary.BorGameHistory.SetMisguess(guesser, role!.Role, roleName, GetRoleColor(role));

        if (dying != null && dying.Object && dying.Object.AmOwner && HudManager.Instance)
            HudManager.Instance.KillOverlay.ShowKillAnimation(guesser.Data, dying);

        var local = PlayerControl.LocalPlayer;
        if (target != null && local && local.Data != null && local.Data.IsDead && HudManager.Instance)
        {
            var text = string.Format(CultureInfo.CurrentCulture, MiraLocaleManager.Get("BetterOtherRoles.Guesser.DeadChat", "{0} guessed the role {1} for {2}!"),
                guesser.Data.PlayerName, roleName, target.PlayerName);
            HudManager.Instance.Chat.AddChat(guesser, text, false);
        }

        if (AmongUsClient.Instance.AmHost)
            HostKill(guesser, targetId, dyingId, ignoreDefense);
    }

    // The host confirms the kill of a guess itself, for everyone: MiraAPI's confirmation of RpcAdvancedCustomMurder was
    // not sent when the host handled it (no death for the others, 07/12). In a meeting only, the guesser alive, the
    // dying player the guesser or its target.
    private static void HostKill(PlayerControl guesser, byte targetId, byte dyingId, bool ignoreDefense)
    {
        var dying = GameData.Instance.GetPlayerById(dyingId);
        var valid = MeetingHud.Instance && !guesser.Data.IsDead && !guesser.Data.Disconnected && (dyingId == targetId || dyingId == guesser.PlayerId) &&
                    dying != null && dying.Object && !dying.IsDead && !dying.Disconnected;
        Info($"[Guesser] Host kill for the guess of {guesser.Data.PlayerName}: {(dying != null ? dying.PlayerName : "?")} dies, valid {valid}, through shields {ignoreDefense}");
        if (!valid) return;

        PlayerControl.LocalPlayer.RpcConfirmAdvancedCustomMurder(guesser, dying!.Object, isIndirect: false, ignoreDefense, MurderResultFlags.Succeeded,
            resetKillTimer: false, createDeadBody: false, teleportMurderer: false, showKillAnim: false);
    }

    /// <summary>
    ///     A death in the meeting, once on every client (<see cref="BorMeetingDeaths"/>): its death animation, the target
    ///     button of the dead player goes away, and the guess phone closes if it was open on them; all of them when the
    ///     local guesser dies.
    /// </summary>
    /// <param name="target">The dead player.</param>
    public static void OnMeetingDeath(PlayerControl target)
    {
        var meeting = MeetingHud.Instance;
        if (!meeting || !target) return;

        if (PendingAnimations.Remove(target.PlayerId, out var animation))
            BorMeetingDeathAnimation.Play(target.PlayerId, animation);

        if (target.AmOwner)
        {
            RemoveButtons(meeting, null);
            CloseMenu("local player died");
            return;
        }

        RemoveButtons(meeting, target.PlayerId);
        if (_currentTarget == target.PlayerId)
            CloseMenu("target died");
    }

    private static void AddButton(PlayerVoteArea area, byte targetId)
    {
        var template = area.Buttons ? area.Buttons.transform.Find("CancelButton") : null;
        if (!template) return;

        var button = Object.Instantiate(template!.gameObject, area.transform);
        button.name = ButtonName;
        button.transform.localPosition = new Vector3(-0.95f, 0.03f, -1.3f);
        button.SetActive(true);
        var renderer = button.GetComponent<SpriteRenderer>();
        if (renderer)
            renderer.sprite = BorAssets.GuesserTarget.LoadAsset();

        var passive = button.GetComponent<PassiveButton>();
        if (!passive) return;

        // A new event: RemoveAllListeners keeps the action saved in the prefab (the action of the copied button).
        passive.OnClick = new UnityEngine.UI.Button.ButtonClickedEvent();
        passive.OnClick.AddListener((Action)(() => OpenRoles(targetId)));
    }

    private static void OpenRoles(byte targetId)
    {
        var meeting = MeetingHud.Instance;
        var local = PlayerControl.LocalPlayer;
        var target = GameData.Instance.GetPlayerById(targetId);
        Info($"[Guesser] Target button of {(target != null ? target.PlayerName : "?")} clicked (state {(meeting ? meeting.state.ToString() : "none")})");
        if (!CanGuess(meeting, local, target, out _)) return;
        if (Minigame.Instance) return;

        _currentTarget = targetId;
        var player = target!.Object;
        var entries = GetGuessableRoles(local)
            .Select(role => new BorPhoneMenu.Entry(GetRoleName(role), GetRoleColor(role), _ => Guess(player, role), Confirm: true))
            .OrderBy(x => x.Text, StringComparer.CurrentCultureIgnoreCase);
        _menu = BorPhoneMenu.Open(entries);
    }

    private static void Guess(PlayerControl target, RoleBehaviour role)
    {
        _menu = null;
        _currentTarget = byte.MaxValue;
        var meeting = MeetingHud.Instance;
        var local = PlayerControl.LocalPlayer;
        if (!target || !CanGuess(meeting, local, target.Data, out var settings)) return;

        if (!settings!.KillsThroughShield && (target.HasModifier<FirstKillShieldModifier>() || Roles.BorMedic.IsShielded(target)))
        {
            Info($"[Guesser] Guess on {target.Data.PlayerName} refused: shielded");
            BorSounds.Play("fail");

            // The Medic's shield tells of the kill attempt (BOR ShieldedMurderAttempt: the flash for whom the options say).
            if (Roles.BorMedic.IsShielded(target)) Roles.BorMedic.RpcAttempt(local, target.PlayerId);
            return;
        }

        var actual = AliveRolePatches.Get(target) ?? target.Data.Role.Role;
        var right = actual == role.Role;
        var dying = right ? target : local;
        Info($"[Guesser] Decision: {local.Data.PlayerName} guesses {role.Role} for {target.Data.PlayerName} (actual {actual}): " +
             $"{(right ? "right" : "wrong")}, {dying.Data.PlayerName} dies");

        // No other guess this meeting, or none on the dead player when several are allowed.
        var multiple = settings.MultipleShotsPerMeeting && ShotsLeft(local, settings) > 1 && right;
        if (multiple)
            RemoveButtons(meeting!, target.PlayerId);
        else
            RemoveButtons(meeting!, null);
        _shotThisMeeting = !multiple;

        // The host kills when it gets the guess (HostKill).
        local.RpcGuesserShoot(target.PlayerId, dying.PlayerId, (ushort)role.Role, BorMeetingDeathAnimation.RandomId(), settings.KillsThroughShield);
    }

    private static bool CanGuess(MeetingHud? meeting, PlayerControl local, NetworkedPlayerInfo? target, out BorGuesserSettings? settings)
    {
        settings = GetSettings(local);
        var reason = string.Empty;
        if (!meeting)
            reason = "no meeting";
        else if (meeting!.state is not (MeetingHud.MeetingStates.Discussion or MeetingHud.MeetingStates.NotVoted or MeetingHud.MeetingStates.Voted))
            reason = $"meeting state {meeting.state}";
        else if (settings == null)
            reason = "not a living guesser";
        else if (ShotsLeft(local, settings) <= 0)
            reason = "no guess left";
        else if (_shotThisMeeting)
            reason = "already guessed this meeting";
        else if (target == null || target.IsDead || target.Disconnected || !target.Object)
            reason = "target gone or dead";

        if (reason.Length > 0) Info($"[Guesser] Guess refused: {reason}");
        return reason.Length == 0;
    }

    private static void RemoveButtons(MeetingHud meeting, byte? playerId)
    {
        foreach (var area in meeting.playerStates)
        {
            if (!area || (playerId != null && (byte)area.PlayerId != playerId)) continue;

            var button = area.transform.Find(ButtonName);
            if (button)
                Object.Destroy(button.gameObject);
        }
    }

    private static void CloseMenu(string reason)
    {
        var menu = BorPhoneMenu.Current;
        var open = _menu != null && menu == _menu;
        _menu = null;
        _currentTarget = byte.MaxValue;
        if (!open) return;

        Info($"[Guesser] Guess phone closed: {reason}");
        menu!.Close();
    }

    private static RoleBehaviour? GetRole(RoleTypes roleType)
    {
        var role = CustomRoleManager.CustomRoleBehaviours.FirstOrDefault(x => x.Role == roleType);
        return role ? role : RoleManager.Instance.GetRole(roleType);
    }

    private static string GetRoleName(RoleBehaviour role)
    {
        return role is ICustomRole custom ? custom.RoleName : TranslationController.Instance.GetString(role.StringName);
    }

    private static Color GetRoleColor(RoleBehaviour role)
    {
        return role is ICustomRole custom ? custom.RoleColor : role.TeamColor;
    }
}

/// <summary>
///     Guess settings of a guesser role.
/// </summary>
/// <param name="Shots">Guesses in the game.</param>
/// <param name="MultipleShotsPerMeeting">Whether several guesses can be made in the same meeting.</param>
/// <param name="KillsThroughShield">Whether a right guess kills a shielded player.</param>
/// <param name="CanGuessSpy">Whether the Spy is in the guess list.</param>
public sealed record BorGuesserSettings(
    int Shots,
    bool MultipleShotsPerMeeting,
    bool KillsThroughShield,
    bool CanGuessSpy);
