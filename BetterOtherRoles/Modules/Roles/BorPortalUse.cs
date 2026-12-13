using BetterOtherRoles.Assets;
using BetterOtherRoles.Buttons.Crewmate;
using BetterOtherRoles.Modules.Spectators;
using BetterOtherRoles.Options.Roles.Crewmate;
using BetterOtherRoles.Utilities;
using HarmonyLib;
using MiraAPI.GameOptions;
using MiraAPI.Translation;
using UnityEngine;

namespace BetterOtherRoles.Modules.Roles;

/// <summary>
///     The open portals are used with the use button of the game (key Use: E, A on a controller) instead of a button of
///     their own (BetterOtherRoles 1.7.1 usePortalButton): next to a portal, with nothing else to use (or closer to the
///     portal than to the cameras, the admin... <see cref="PortalComesFirst"/>), the use button shows
///     the icon of the portals, with their cooldown, and goes through them. A portal is placed away from the objects used
///     with the same button (<see cref="FindPlace"/>), so that the key always means the portal next to it; next to a task,
///     the task comes first, then the portal once it is done.
/// </summary>
[HarmonyPatch]
public static class BorPortalUse
{
    // A portal stands just out of reach of an object used with the use button: farther from it than its usable distance
    // (from its position, as the game measures it) plus this. Between the two, the player picks by going closer to one.
    private const float Margin = 0.1f;

    // Share of that distance kept (chosen in game: the whole distance moved the portal too far).
    private const float Clearance = 0.75f;

    // A portal as drawn stays this far from the image of such an object, measured from this share of its size around its
    // center (chosen in game: the whole portal off the image moved it too far).
    private const float ImageMargin = 0.05f;
    private const float PortalShare = 0.5f;

    // Objects looked for this far around a place (their usable distance stays under it).
    private const float LookAround = 4f;

    // Search of a free place, away from the object too close: by steps this long, up to this far.
    private const float SearchStep = 0.05f;
    private const float SearchMax = 4f;

    // Moved down: this much further.
    private const float DownExtra = 0.1f;

    private static float _readyAt;
    private static Sprite? _icon;

    private static float Cooldown => OptionGroupSingleton<PortalmakerOptions>.Instance.UsePortalCooldown.Value;

    /// <summary>
    ///     Starts the cooldown of the portals for the local player.
    /// </summary>
    public static void StartCooldown() => _readyAt = Time.time + Cooldown;

    /// <summary>
    ///     Clears the cooldown (start of a game).
    /// </summary>
    public static void Reset() => _readyAt = 0f;

    // Next to an open portal and able to go through (the dead too, as in BOR; not the spectators).
    private static bool IsNearUsablePortal(PlayerControl local)
    {
        return local && local.Data != null && local.CanMove && !BorPortals.Teleporting && !BorSpectators.IsSpectator(local.Data) &&
               BorPortals.NearEntry(local.transform.position);
    }

    // Whether the use button means the portal next to the player rather than the object the game found (target): with
    // no object; with one a portal is moved away from (cameras, admin...), when the player is closer to the portal, each
    // distance taken as a share of its range (the player picks by going closer to one). A task, a vent, a door... first.
    private static bool PortalComesFirst(PlayerControl local, IUsable? target)
    {
        if (!IsNearUsablePortal(local)) return false;
        if (target == null) return true;

        var component = target.TryCast<MonoBehaviour>();
        var collider = component ? component!.GetComponent<Collider2D>() : null;
        SpriteRenderer? image = null;
        var usableDistance = collider ? UsableDistance(collider!, out image) : -1f;
        if (usableDistance <= 0f) return false;

        // The object measured up to its image as drawn (touching the vitals: 0), not to its position, which the game
        // may put far on it (the vitals: high on the wall, never close enough for the player standing against them).
        Vector2 position = local.transform.position;
        var feet = local.GetTruePosition();
        var portalShare = Vector2.Distance(position, BorPortals.FindEntry(position).Position) / BorPortals.UseDistance;
        var objectDistance = image ? DistanceToImage(feet, image!.bounds) : Vector2.Distance(feet, component!.transform.position);
        return portalShare < objectDistance / usableDistance;
    }

    // The game sets the use button after looking for the closest object: the portal instead when it comes first.
    [HarmonyPatch(typeof(HudManager), nameof(HudManager.ToggleUseAndPetButton))]
    [HarmonyPostfix]
    public static void ToggleUseAndPetButtonPostfix(HudManager __instance, IUsable useTarget)
    {
        if (MapBehaviour.Instance && MapBehaviour.Instance.gameObject.activeSelf) return;

        var local = PlayerControl.LocalPlayer;
        if (!PortalComesFirst(local, useTarget)) return;

        var button = __instance.UseButton;
        button.ToggleVisible(true);
        __instance.PetButton.ToggleVisible(false);

        if (!_icon)
        {
            _icon = BorAssets.UsePortalButton.LoadAsset();
            BorSpriteUtils.KeepLoaded(_icon);
        }

        if (button.graphic.sprite != _icon)
        {
            Info($"[Portalmaker] Use button shows the portal (cooldown {Mathf.Max(0f, _readyAt - Time.time):0.#} s, instead of {(useTarget != null ? useTarget.TryCast<MonoBehaviour>()?.name : "nothing")})"); // Development Debug Log
            button.graphic.sprite = _icon;
            button.graphic.SetCooldownNormalizedUvs();
        }

        // The text keeps the font of the last object aimed at (the cameras: purple outline): the one of the use button.
        var settings = button.fastUseSettings;
        if (settings != null && settings.ContainsKey(ImageNames.UseButton) && button.buttonLabelText.fontSharedMaterial != settings[ImageNames.UseButton].FontMaterial)
        {
            Info("[Portalmaker] Use button text: font of the use button"); // Development Debug Log
            button.buttonLabelText.fontSharedMaterial = settings[ImageNames.UseButton].FontMaterial;
        }

        button.buttonLabelText.text = MiraLocaleManager.Get("BetterOtherRoles.Role.PortalUse", "Use Portal");
        var remaining = _readyAt - Time.time;
        if (remaining > 0f)
        {
            button.SetCoolDown(remaining, Cooldown);
            return;
        }

        // ResetCoolDown leaves the fill full (the icon grey): the game then sets the fill of its target, here none.
        button.ResetCoolDown();
        button.SetCooldownFill(0f);
        button.SetEnabled();
    }

    // The use key or a click on the use button: the portal, when it is what the button shows.
    [HarmonyPatch(typeof(UseButton), nameof(UseButton.DoClick))]
    [HarmonyPrefix]
    public static bool UseButtonDoClickPrefix(UseButton __instance)
    {
        var local = PlayerControl.LocalPlayer;
        if (!__instance.isActiveAndEnabled || !local || !PortalComesFirst(local, local.closest)) return true;

        if (Time.time < _readyAt)
        {
            Info($"[Portalmaker] Use button on the portal: cooling down ({_readyAt - Time.time:0.#} s)"); // Development Debug Log
            return false;
        }

        Vector2 position = local.transform.position;
        var exit = BorPortals.FindExit(position).Position;
        var entry = BorPortals.FindEntry(position).Position;
        Info($"[Portalmaker] Use button on the portal by {local.Data.PlayerName}: entry {entry}, exit {exit}, dead {local.Data.IsDead}");
        UsePortalButton.Go(entry, exit, 0);
        return false;
    }

    /// <summary>
    ///     Gets the place of a new portal: where the Portalmaker stands, or, when objects used with the use button are too
    ///     close, moved away from them, just far enough: up when an object is below (or the player on it), left when it is
    ///     on the right, and so on (for each object, from the edges of its image); several objects combine (one above, one on the right:
    ///     down and left), opposite sides cancel out. The other portal does not count. The move stops at a wall or at the
    ///     edge of the room, then goes the opposite way; with no place far enough, the farthest place reached.
    /// </summary>
    /// <param name="portalmaker">The Portalmaker.</param>
    /// <returns>The place of the portal.</returns>
    public static Vector2 FindPlace(PlayerControl portalmaker)
    {
        // Measured from the feet, as the game measures the distance to an object; the portal is placed at the same
        // distance above them as the player.
        Vector2 position = portalmaker.transform.position;
        var feet = portalmaker.GetTruePosition();
        var lift = position - feet;
        var slack = Slack(feet, lift, true, out var direction);
        if (slack > 0f) return position;

        if (direction == Vector2.zero)
        {
            Info($"[Portalmaker] Objects too close on opposite sides of {feet}: portal where the Portalmaker stands");
            return position;
        }

        // The side of an object is guessed from its image: when that side is blocked, the opposite one.
        var room = RoomAt(feet);
        var best = feet;
        var bestSlack = slack;
        if (TryMove(portalmaker, feet, lift, room, direction, ref best, ref bestSlack) || TryMove(portalmaker, feet, lift, room, -direction, ref best, ref bestSlack))
            return best + lift;

        Info($"[Portalmaker] No place far enough {direction} nor {-direction} of {feet}: the farthest from the objects, {best} (short by {-bestSlack:0.##})");
        return best + lift;
    }

    // Moves the place away from the feet in a direction, step by step, until it is far enough from the objects (true,
    // best set to it), a wall or the edge of the room; best: the place the farthest from them so far.
    private static bool TryMove(PlayerControl portalmaker, Vector2 feet, Vector2 lift, Collider2D? room, Vector2 direction, ref Vector2 best, ref float bestSlack)
    {
        for (var distance = SearchStep; distance <= SearchMax + 0.001f; distance += SearchStep)
        {
            var place = feet + (direction * distance);
            if ((room && !room!.OverlapPoint(place)) || !CanGo(portalmaker, feet, place))
            {
                Info($"[Portalmaker] Move {direction} stopped by a wall or the edge of the room after {distance - SearchStep:0.##}"); // Development Debug Log
                return false;
            }

            var placeSlack = Slack(place, lift, false, out _);
            if (placeSlack > 0f)
            {
                place = MoveDownFurther(portalmaker, feet, room, direction, place);
                Info($"[Portalmaker] Portal moved {direction} away from the objects used with the use button: {feet} -> {place} ({distance:0.##} on each axis)");
                best = place;
                return true;
            }

            if (placeSlack <= bestSlack) continue;

            best = place;
            bestSlack = placeSlack;
        }

        return false;
    }

    // A portal moved down goes a little further (it sits on the object above it, the vitals of Polus): unless a wall or
    // the edge of the room is there.
    private static Vector2 MoveDownFurther(PlayerControl portalmaker, Vector2 feet, Collider2D? room, Vector2 direction, Vector2 place)
    {
        if (direction.y >= 0f) return place;

        var further = place + (Vector2.down * DownExtra);
        if ((room && !room!.OverlapPoint(further)) || !CanGo(portalmaker, feet, further)) return place;

        Info($"[Portalmaker] Portal moved down by {DownExtra} more: {place} -> {further}"); // Development Debug Log
        return further;
    }

    // The axis away from an object drawn in these bounds: aside when the feet are beyond its left or right edge; else down
    // when they are below its bottom edge, up otherwise (over it or on it: a piece of furniture is drawn in front of a
    // player standing on its image, so it is below him on the screen).
    private static Vector2 AwayFrom(Vector2 feet, Bounds bounds)
    {
        if (feet.x < bounds.min.x) return Vector2.left;
        if (feet.x > bounds.max.x) return Vector2.right;

        return feet.y < bounds.min.y ? Vector2.down : Vector2.up;
    }

    // The room (or hallway) at a place, to keep the portal in it.
    private static Collider2D? RoomAt(Vector2 place)
    {
        if (!ShipStatus.Instance) return null;

        foreach (var room in ShipStatus.Instance.AllRooms)
        {
            if (room && room.roomArea && room.roomArea.OverlapPoint(place))
                return room.roomArea;
        }

        return null;
    }

    // The player can go to a place in a straight line: its own collider cast there hits no wall nor object, and no wall
    // that blocks the view stands between (the edge of a room drawn on the wall, as the top of O2 on Polus).
    private static bool CanGo(PlayerControl player, Vector2 from, Vector2 to)
    {
        if (player.Collider && PhysicsHelpers.AnythingBetween(player.Collider, from, to, Constants.ShipAndObjectsMask, false)) return false;

        return !PhysicsHelpers.AnythingBetween(from, to, Constants.ShadowMask, false);
    }

    // How much farther than needed a place (of the feet) is from the objects used with the use button: positive when the
    // portal can stand there. Far enough from each one (its usable distance) and, drawn there (lift: from the feet to the
    // portal), not over its image (the vitals: far enough from their position, the portal drawn above the feet went on
    // them). Direction: away from the objects too close, on the axes only (each side -1, 0 or 1).
    private static float Slack(Vector2 feet, Vector2 lift, bool log, out Vector2 direction)
    {
        var slack = float.MaxValue;
        var away = Vector2.zero;
        foreach (var collider in Physics2D.OverlapCircleAll(feet, LookAround, Constants.Usables))
        {
            var usableDistance = UsableDistance(collider, out var image);
            if (usableDistance < 0f) continue;

            var distance = Vector2.Distance(feet, collider.transform.position);
            var objectSlack = distance - ((usableDistance + Margin) * Clearance);
            if (image)
                objectSlack = Mathf.Min(objectSlack, ImageGap(feet + lift, image!.bounds) - ImageMargin);
            slack = Mathf.Min(slack, objectSlack);
            if (objectSlack > 0f) continue;

            // The side of the object from the edges of its image (the piece of furniture drawn, outlined when usable), not
            // from its position nor its collider, which the game may put anywhere on it (the panel of the cameras: at the
            // feet of a player in front of the desk); the collider without an image.
            var bounds = image ? image!.bounds : collider.bounds;
            var side = AwayFrom(feet, bounds);
            away += side;
            if (log)
                Info($"[Portalmaker] Object used with the use button next to the place: {collider.name} ({distance:0.##} away, used from {usableDistance:0.##}, {(image ? "image" : "collider")} from {(Vector2)bounds.min} to {(Vector2)bounds.max}, portal gap {(image ? ImageGap(feet + lift, bounds) : 0f):0.##}, away {side})"); // Development Debug Log
        }

        direction = new Vector2(Sign(away.x), Sign(away.y));
        return slack;
    }

    // The gap between the middle of a portal drawn at this place (PortalShare of its size) and an image: positive when
    // apart, negative when over it (by the smallest overlap).
    private static float ImageGap(Vector2 portal, Bounds image)
    {
        var extents = BorPortals.Portal.Extents * PortalShare;
        var gapX = Mathf.Abs(portal.x - image.center.x) - (extents.x + image.extents.x);
        var gapY = Mathf.Abs(portal.y - image.center.y) - (extents.y + image.extents.y);
        return Mathf.Max(gapX, gapY);
    }

    // The distance from a place to an image, on the screen plane: 0 on it.
    private static float DistanceToImage(Vector2 place, Bounds image)
    {
        var dx = Mathf.Max(0f, Mathf.Abs(place.x - image.center.x) - image.extents.x);
        var dy = Mathf.Max(0f, Mathf.Abs(place.y - image.center.y) - image.extents.y);
        return Mathf.Sqrt((dx * dx) + (dy * dy));
    }

    // -1, 0 or 1 (Mathf.Sign gives 1 for 0).
    private static float Sign(float value)
    {
        if (value > 0f) return 1f;

        return value < 0f ? -1f : 0f;
    }

    // The usable distance of an object a portal is moved away from, -1 for anything else: cameras, vitals, admin,
    // ladders, platforms, ziplines, the laptop of the lobby. Not the consoles of the tasks (the use button takes the task
    // first, the portal is shown only with nothing else to use, then the portal once it is done), nor the vents, the
    // doors and the decontamination doors, where a portal stays where it is. Image: the one outlined when it is usable.
    private static float UsableDistance(Collider2D collider, out SpriteRenderer? image)
    {
        image = null;
        if (!collider) return -1f;

        if (collider.GetComponent<SystemConsole>() is { } system && system)
        {
            image = system.Image;
            return system.UsableDistance;
        }

        if (collider.GetComponent<MapConsole>() is { } map && map)
        {
            image = map.Image;
            return map.UsableDistance;
        }

        if (collider.GetComponent<Ladder>() is { } ladder && ladder)
        {
            image = ladder.Image;
            return ladder.UsableDistance;
        }

        if (collider.GetComponent<PlatformConsole>() is { } platform && platform)
        {
            image = platform.Image;
            return platform.UsableDistance;
        }

        if (collider.GetComponent<ZiplineConsole>() is { } zipline && zipline)
        {
            image = zipline.image;
            return zipline.UsableDistance;
        }

        if (collider.GetComponent<OptionsConsole>() is { } options && options)
        {
            image = options.Outline;
            return options.UsableDistance;
        }

        return -1f;
    }
}
