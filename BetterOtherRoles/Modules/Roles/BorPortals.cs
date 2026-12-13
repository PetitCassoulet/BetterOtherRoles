using System.Collections;
using System.Text;
using BetterOtherRoles.Assets;
using BetterOtherRoles.Buttons.Crewmate;
using BetterOtherRoles.Options.Roles.Crewmate;
using BetterOtherRoles.Roles.Crewmate;
using BetterOtherRoles.Utilities;
using HarmonyLib;
using MiraAPI.Events;
using MiraAPI.Events.Vanilla.Gameplay;
using MiraAPI.GameOptions;
using MiraAPI.Hud;
using MiraAPI.Translation;
using MiraAPI.Utilities.Assets;
using Reactor.Networking.Attributes;
using Reactor.Networking.Rpc;
using Reactor.Utilities;
using UnityEngine;

namespace BetterOtherRoles.Modules.Roles;

/// <summary>
///     Portals of the Portalmaker (BetterOtherRoles 1.7.1 Portal, <see cref="PortalmakerRole"/>): two portals, seen only by
///     the Portalmaker until the next meeting, then by everyone. Going through one plays its animation in the color of the
///     player on both portals, and moves the player to the other portal halfway; a portal is used with the use button of
///     the game (<see cref="BorPortalUse"/>). The Portalmaker (and the dead who see the
///     other info) gets the log of the round in the chat when a meeting starts. The state is the same on every client.
/// </summary>
[HarmonyPatch]
public static class BorPortals
{
    /// <summary>
    ///     How long going through a portal takes (BetterOtherRoles 1.7.1).
    /// </summary>
    public const float TeleportDuration = 3.4166666667f;

    /// <summary>
    ///     How close to a portal a player must be to use it (BOR: 0.25, too short for the user).
    /// </summary>
    public const float UseDistance = 0.6f;

    private const int FrameCount = 205;
    private const string AnimationPath = "BetterOtherRoles.Resources.PortalAnimation.";

    private static readonly LoadableAsset<Sprite> PlatformAsset = BorAssets.Resource(AnimationPath + "plattform.png", 115f);
    private static readonly Sprite?[] Frames = new Sprite?[FrameCount];
    private static readonly List<LogEntry> Log = [];
    private static Sprite? _platform;

    /// <summary>
    ///     Gets the first portal placed, null before.
    /// </summary>
    public static Portal? First { get; private set; }

    /// <summary>
    ///     Gets the second portal placed, null before.
    /// </summary>
    public static Portal? Second { get; private set; }

    /// <summary>
    ///     Gets whether both portals are placed and open to everyone (after the meeting that follows the second one).
    /// </summary>
    public static bool Open { get; private set; }

    /// <summary>
    ///     Gets whether someone is going through the portals: one player at a time.
    /// </summary>
    public static bool Teleporting { get; private set; }

    /// <summary>
    ///     Gets whether a position is close enough to one of the open portals to use it.
    /// </summary>
    /// <param name="position">The position.</param>
    /// <returns>Whether it is.</returns>
    public static bool NearEntry(Vector2 position)
    {
        if (!Open || First == null || Second == null) return false;

        return Vector2.Distance(position, First.Position) <= UseDistance || Vector2.Distance(position, Second.Position) <= UseDistance;
    }

    /// <summary>
    ///     Gets the portal farther from a position: where a player near the other one comes out.
    /// </summary>
    /// <param name="position">The position.</param>
    /// <returns>The exit portal.</returns>
    public static Portal FindExit(Vector2 position) =>
        Vector2.Distance(position, First!.Position) < Vector2.Distance(position, Second!.Position) ? Second : First;

    /// <summary>
    ///     Gets the portal closer to a position.
    /// </summary>
    /// <param name="position">The position.</param>
    /// <returns>The entry portal.</returns>
    public static Portal FindEntry(Vector2 position) =>
        Vector2.Distance(position, First!.Position) > Vector2.Distance(position, Second!.Position) ? Second : First;

    /// <summary>
    ///     Sends to everyone that the Portalmaker places a portal.
    /// </summary>
    /// <param name="portalmaker">The Portalmaker.</param>
    /// <param name="position">The position of the portal.</param>
    [MethodRpc((uint)BorRpc.PortalmakerPlace, LocalHandling = RpcLocalHandling.Before)]
    public static void RpcPlace(PlayerControl portalmaker, Vector2 position)
    {
        Info($"[Portalmaker] Place RPC received from {(portalmaker && portalmaker.Data != null ? portalmaker.Data.PlayerName : "?")} at {position} (first {First != null}, second {Second != null})");
        if (!portalmaker || portalmaker.Data == null || portalmaker.Data.Role is not PortalmakerRole || Second != null || !ShipStatus.Instance) return;

        var portal = new Portal(position, First == null);
        if (First == null)
            First = portal;
        else
            Second = portal;
        Info($"[Portalmaker] Portal {(Second == null ? 1 : 2)} placed in {portal.Room}");
    }

    /// <summary>
    ///     Sends to everyone that a player goes through the portals: the animation, and the log.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="exit">The portals playing the animation: 0 both, 1 the first (Portalmaker from anywhere), 2 the second.</param>
    [MethodRpc((uint)BorRpc.PortalmakerUse, LocalHandling = RpcLocalHandling.Before)]
    public static void RpcUse(PlayerControl player, byte exit)
    {
        Info($"[Portalmaker] Use RPC received from {(player && player.Data != null ? player.Data.PlayerName : "?")}, exit {exit}");
        if (!player || player.Data == null) return;

        StartTeleport(player, exit);
    }

    /// <summary>
    ///     Plays the animation of a player going through the portals, on this client only (a dead player, BOR).
    /// </summary>
    /// <param name="player">The player.</param>
    /// <param name="exit">The portals playing the animation (see <see cref="RpcUse"/>).</param>
    public static void StartTeleport(PlayerControl player, byte exit)
    {
        if (First == null || Second == null) return;

        Teleporting = true;
        var flip = player.cosmetics && player.cosmetics.currentBodySprite != null && player.cosmetics.currentBodySprite.BodySprite.flipX;
        First.Foreground.flipX = flip;
        Second.Foreground.flipX = flip;

        if (!player.Data.IsDead)
            Log.Add(new LogEntry(LogName(player), Time.time));

        Coroutines.Start(CoAnimate(player, exit));
    }

    // The name in the log: the color type only (option), the morph target's while morphed, nobody while camouflaged.
    private static string LogName(PlayerControl player)
    {
        if (BorCamouflager.IsActive || BorCamouflager.MushroomMixupActive())
            return MiraLocaleManager.Get("BetterOtherRoles.Role.Portalmaker.LogCamouflaged", "A camouflaged player");

        var outfit = BorMorphling.GetMorphOutfit(player);
        if (!OptionGroupSingleton<PortalmakerOptions>.Instance.LogOnlyColorType.Value)
            return BorMorphling.GetName(player);

        var colorId = outfit?.ColorId ?? player.Data.DefaultOutfit.ColorId;
        var letter = BorColorType.IsLighter(colorId) ? "L" : "D";
        return string.Format(BetterOtherRolesPlugin.Culture, MiraLocaleManager.Get("BetterOtherRoles.Role.Portalmaker.LogPlayer", "A player ({0})"), letter);
    }

    private static IEnumerator CoAnimate(PlayerControl player, byte exit)
    {
        var first = First;
        var second = Second;
        for (var time = 0f; time < TeleportDuration; time += Time.deltaTime)
        {
            if (first == null || second == null || !first.Foreground || !second.Foreground) yield break;

            var frame = Frame((int)(time / TeleportDuration * FrameCount));
            if (exit is 0 or 1) first.Foreground.sprite = frame;
            if (exit is 0 or 2) second.Foreground.sprite = frame;
            if (player)
            {
                player.SetPlayerMaterialColors(first.Foreground);
                player.SetPlayerMaterialColors(second.Foreground);
            }

            yield return null;
        }

        if (first != null && first.Foreground) first.Foreground.sprite = null;
        if (second != null && second.Foreground) second.Foreground.sprite = null;
        Teleporting = false;
    }

    /// <summary>
    ///     Moves the local player through the portals (BetterOtherRoles 1.7.1 usePortalButton): it cannot move for the
    ///     animation, and comes out halfway, unless a meeting starts.
    /// </summary>
    /// <param name="exit">Where it comes out.</param>
    public static IEnumerator CoMoveLocal(Vector2 exit)
    {
        var local = PlayerControl.LocalPlayer;
        var moved = false;
        for (var time = 0f; time < TeleportDuration; time += Time.deltaTime)
        {
            if (!local) yield break;

            // Not NetTransform.Halt() each frame as BOR: in this game, each Halt moves the local sequence id on, so the
            // other clients dropped the snaps (and slid the player from one portal to the other).
            local.moveable = false;
            if (local.MyPhysics && local.MyPhysics.body)
                local.MyPhysics.body.velocity = Vector2.zero;
            if (!moved && time >= TeleportDuration / 2f && !MeetingHud.Instance)
            {
                local.NetTransform.RpcSnapTo(exit);
                moved = true;
            }

            yield return null;
        }

        if (local) local.moveable = true;
    }

    private static Sprite? Frame(int index)
    {
        index = Mathf.Clamp(index, 0, FrameCount - 1);
        if (Frames[index]) return Frames[index];

        var sprite = BorAssets.Resource($"{AnimationPath}portal_{index:000}.png", 115f).LoadAsset();
        BorSpriteUtils.KeepLoaded(sprite);
        Frames[index] = sprite;
        return sprite;
    }

    // Start of a game, on every client.
    [HarmonyPatch(typeof(AmongUsClient), "CoStartGame")]
    [HarmonyPrefix]
    public static void CoStartGamePrefix() => Reset("game start");

    // The map is gone, with its portals.
    [HarmonyPatch(typeof(ShipStatus), nameof(ShipStatus.OnDestroy))]
    [HarmonyPostfix]
    public static void ShipDestroyPostfix() => Reset("map destroyed");

    private static void Reset(string reason)
    {
        Info($"[Portalmaker] Reset ({reason}): first {First != null}, second {Second != null}, open {Open}");
        First = null;
        Second = null;
        Open = false;
        Teleporting = false;
        Log.Clear();
        BorPortalUse.Reset();
    }

    // A meeting starts: the log of the round in the chat of the living Portalmaker (and of the dead who see the other info).
    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.StartMeeting))]
    [HarmonyPostfix]
    public static void StartMeetingPostfix()
    {
        var local = PlayerControl.LocalPlayer;
        var portalmaker = PlayerControl.AllPlayerControls.ToArray().FirstOrDefault(x => x && x.Data != null && !x.Data.IsDead && x.Data.Role is PortalmakerRole);
        Info($"[Portalmaker] Meeting: {Log.Count} log entries, living Portalmaker {(portalmaker ? portalmaker!.Data.PlayerName : "none")}");
        if (!portalmaker || Log.Count == 0 || !local || (local != portalmaker && !BorGhostInfo.SeesTasks)) return;

        var showTime = OptionGroupSingleton<PortalmakerOptions>.Instance.LogShowsTime.Value;
        var text = new StringBuilder(MiraLocaleManager.Get("BetterOtherRoles.Role.Portalmaker.LogTitle", "Portal Log:"));
        foreach (var entry in Log)
        {
            text.Append('\n');
            if (showTime)
                text.Append(string.Format(BetterOtherRolesPlugin.Culture, MiraLocaleManager.Get("BetterOtherRoles.Role.Portalmaker.LogTime", "{0}s ago: "), (int)(Time.time - entry.Time)));
            text.Append(string.Format(BetterOtherRolesPlugin.Culture, MiraLocaleManager.Get("BetterOtherRoles.Role.Portalmaker.LogUsed", "{0} used the teleporter"), entry.Name));
        }

        BorChat.AddSystemMessage(text.ToString(), portalmaker);
    }

    // After a meeting: both portals open to everyone; the log starts again (BetterOtherRoles 1.7.1 meetingEndsUpdate).
    [RegisterEvent]
    public static void RoundStartHandler(RoundStartEvent @event)
    {
        Log.Clear();
        if (@event.TriggeredByIntro || Second == null || First == null) return;

        First.Root.SetActive(true);
        Second.Root.SetActive(true);
        Open = true;

        // The cooldown of the portals (use button) starts again with each round, as the buttons of the Portalmaker.
        BorPortalUse.StartCooldown();

        // MiraAPI shows the enabled buttons when the HUD comes back, before this: the buttons of the Portalmaker from
        // anywhere are shown here.
        var role = PlayerControl.LocalPlayer && PlayerControl.LocalPlayer.Data ? PlayerControl.LocalPlayer.Data.Role : null;
        if (role)
        {
            CustomButtonSingleton<UsePortalButton>.Instance.SetActive(true, role!);
            CustomButtonSingleton<PortalmakerMoveButton>.Instance.SetActive(true, role!);
        }

        Info($"[Portalmaker] Portals open: {First.Room} and {Second.Room}");
    }

    // Shows the portals placed to the Portalmaker only, until they open.
    [HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
    [HarmonyPostfix]
    public static void HudUpdatePostfix()
    {
        if (Open || First == null) return;

        var local = PlayerControl.LocalPlayer;
        var visible = local && local.Data != null && local.Data.Role is PortalmakerRole;
        foreach (var portal in new[] { First, Second })
        {
            if (portal != null && portal.Root && portal.Root.activeSelf != visible)
                portal.Root.SetActive(visible);
        }
    }

    /// <summary>
    ///     A portal: its platform, the animation in front of it, and the room it is in.
    /// </summary>
    public sealed class Portal
    {
        public Portal(Vector2 position, bool first)
        {
            var place = new Vector3(position.x, position.y, position.y / 1000f + 0.001f);

            // BetterOtherRoles 1.7.1: a first portal at this place of Polus (under the map) goes to the laboratory.
            if (first && ShipStatus.Instance && ShipStatus.Instance.Type == ShipStatus.MapType.Pb &&
                Mathf.Abs(place.x - 13.32f) < 0.01f && Mathf.Abs(place.y + 25.69f) < 0.01f)
            {
                place.x = 40.3f;
                place.y = -6.7f;
            }

            Root = new GameObject("Portal") { layer = 11 };
            Root.transform.position = place;
            Root.AddComponent<SpriteRenderer>().sprite = Platform();

            var foreground = new GameObject("PortalAnimationFG");
            foreground.transform.SetParent(Root.transform);
            foreground.transform.localPosition = new Vector3(0f, 0f, -1f);
            Foreground = foreground.AddComponent<SpriteRenderer>();
            Foreground.material = HatManager.Instance.PlayerMaterial;

            var local = PlayerControl.LocalPlayer;
            Root.SetActive(local && local.Data != null && local.Data.Role is PortalmakerRole);

            // The room of the portal from its position, the same on every client (not the room tracker of the local HUD).
            Room = TranslationController.Instance.GetString(FindRoom(position));
        }

        private static SystemTypes FindRoom(Vector2 position)
        {
            foreach (var room in ShipStatus.Instance.AllRooms)
            {
                if (room && room.RoomId != SystemTypes.Hallway && room.roomArea && room.roomArea.OverlapPoint(position))
                    return room.RoomId;
            }

            return SystemTypes.Outside;
        }

        public GameObject Root { get; }

        public SpriteRenderer Foreground { get; }

        public string Room { get; }

        public Vector2 Position => Root.transform.position;

        /// <summary>
        ///     Gets the half size of a portal as drawn (its platform), around its position.
        /// </summary>
        public static Vector2 Extents => Platform().bounds.extents;

        private static Sprite Platform()
        {
            if (_platform) return _platform!;

            _platform = PlatformAsset.LoadAsset();
            BorSpriteUtils.KeepLoaded(_platform);
            return _platform;
        }
    }

    private sealed record LogEntry(string Name, float Time);
}
