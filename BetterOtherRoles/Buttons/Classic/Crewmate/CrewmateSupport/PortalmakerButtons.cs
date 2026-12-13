using BetterOtherRoles.Assets;
using BetterOtherRoles.Keybinds;
using BetterOtherRoles.Modules.Roles;
using BetterOtherRoles.Options.Roles.Crewmate;
using BetterOtherRoles.Roles.Crewmate;
using MiraAPI.GameOptions;
using MiraAPI.Hud;
using MiraAPI.Keybinds;
using MiraAPI.Translation;
using MiraAPI.Utilities.Assets;
using Reactor.Utilities;
using UnityEngine;

namespace BetterOtherRoles.Buttons.Crewmate;

/// <summary>
///     Place portal button of the Portalmaker (BetterOtherRoles 1.7.1 portalmakerPlacePortalButton): places a portal where
///     it stands, twice per game (<see cref="BorPortals"/>).
/// </summary>
public sealed class PortalmakerPlaceButton : BorTargetButton<PlayerControl>
{
    private static PortalmakerOptions Options => OptionGroupSingleton<PortalmakerOptions>.Instance;

    public override string Name => MiraLocaleManager.Get("BetterOtherRoles.Role.PortalmakerPlace", "Place Portal");

    public override float Cooldown => Options.Cooldown.Value;

    public override float InitialCooldown => Options.StartCooldown.Value;

    public override ButtonLocation Location => ButtonLocation.BottomRight;

    // Role ability key, as in BetterOtherRoles 1.7.1 (ActionQuaternary).
    public override BaseKeybind Keybind => BorKeybinds.PortalmakerPlace;

    public override Color TextOutlineColor => BorColors.Portalmaker;

    public override LoadableAsset<Sprite> Sprite => BorAssets.PortalmakerPlaceButton;

    public override bool Enabled(RoleBehaviour? role) => role is PortalmakerRole && BorPortals.Second == null;

    // No target: the button works on its own.
    public override PlayerControl? GetTarget() => PlayerControl.LocalPlayer;

    public override void SetOutline(bool active)
    {
    }

    public override bool CanUse() => base.CanUse() && PlayerControl.LocalPlayer.CanMove && BorPortals.Second == null;

    protected override void OnClick()
    {
        var standing = (Vector2)PlayerControl.LocalPlayer.transform.position;
        var position = BorPortalUse.FindPlace(PlayerControl.LocalPlayer);
        Info($"[Portalmaker] Place button clicked at {standing}, portal at {position}");
        BorPortals.RpcPlace(PlayerControl.LocalPlayer, position);
        BorSounds.Play("tricksterPlaceBox");
    }
}

/// <summary>
///     First portal button of the Portalmaker (BetterOtherRoles 1.7.1 usePortalButton from anywhere), with
///     <see cref="PortalmakerOptions.CanPortalFromAnywhere"/>: from anywhere away from the portals, goes to the first one.
///     Next to a portal, every player uses it with the use button of the game (<see cref="BorPortalUse"/>). The dead may
///     use the portals too, with the animation on their screen only.
/// </summary>
public sealed class UsePortalButton : BorTargetButton<PlayerControl>
{
    private string? _shownName;

    // "1. room" (BOR portalmakerButtonText1).
    public override string Name => BorPortals.First != null ? $"1. {BorPortals.First.Room}" : MiraLocaleManager.Get("BetterOtherRoles.Role.PortalUse", "Use Portal");

    public override float Cooldown => OptionGroupSingleton<PortalmakerOptions>.Instance.UsePortalCooldown.Value;

    public override float InitialCooldown => Cooldown;

    // Left of the screen, as in BetterOtherRoles 1.7.1.
    public override ButtonLocation Location => ButtonLocation.BottomLeft;

    public override BaseKeybind Keybind => BorKeybinds.UsePortal1;

    public override Color TextOutlineColor => BorColors.Portalmaker;

    public override LoadableAsset<Sprite> Sprite => BorAssets.UsePortalButton;

    public override bool Enabled(RoleBehaviour? role) => role is PortalmakerRole && PortalmakerMoveButton.FromAnywhere(PlayerControl.LocalPlayer);

    public override PlayerControl? GetTarget() => PlayerControl.LocalPlayer;

    public override void SetOutline(bool active)
    {
    }

    public override bool CanUse()
    {
        var local = PlayerControl.LocalPlayer;
        return base.CanUse() && local.CanMove && !BorPortals.Teleporting && !BorPortals.NearEntry(local.transform.position);
    }

    protected override void FixedUpdate(PlayerControl playerControl)
    {
        if (Name == _shownName) return;

        _shownName = Name;
        OverrideName(Name);
    }

    protected override void OnClick()
    {
        // From anywhere: to the first portal, only its animation.
        var local = PlayerControl.LocalPlayer;
        Vector2 position = local.transform.position;
        Info($"[Portalmaker] Move to the first portal clicked by {local.Data.PlayerName}: from {position}, dead {local.Data.IsDead}");
        Go(position, BorPortals.First!.Position, 1);
    }

    /// <summary>
    ///     Moves the local player through the portals, and starts the cooldown of the portals (use button and both portal
    ///     buttons of the Portalmaker).
    /// </summary>
    /// <param name="entry">Where it goes in.</param>
    /// <param name="exit">Where it comes out.</param>
    /// <param name="animation">The portals playing the animation (see <see cref="BorPortals.RpcUse"/>).</param>
    public static void Go(Vector2 entry, Vector2 exit, byte animation)
    {
        var local = PlayerControl.LocalPlayer;
        local.NetTransform.RpcSnapTo(entry);

        // The dead go through too, with the animation on their screen only (BOR).
        if (local.Data.IsDead)
            BorPortals.StartTeleport(local, animation);
        else
            BorPortals.RpcUse(local, animation);

        var cooldown = OptionGroupSingleton<PortalmakerOptions>.Instance.UsePortalCooldown.Value;
        CustomButtonSingleton<UsePortalButton>.Instance.SetTimer(cooldown);
        CustomButtonSingleton<PortalmakerMoveButton>.Instance.SetTimer(cooldown);
        BorPortalUse.StartCooldown();
        BorSounds.Play("portalUse");
        Coroutines.Start(BorPortals.CoMoveLocal(exit));
    }
}

/// <summary>
///     Second portal button of the Portalmaker (BetterOtherRoles 1.7.1 portalmakerMoveToPortalButton), with
///     <see cref="PortalmakerOptions.CanPortalFromAnywhere"/>: from anywhere away from the portals, goes to the second one.
/// </summary>
public sealed class PortalmakerMoveButton : BorTargetButton<PlayerControl>
{
    private string? _shownName;

    public override string Name => BorPortals.Second != null ? $"2. {BorPortals.Second.Room}" : MiraLocaleManager.Get("BetterOtherRoles.Role.PortalUse", "Use Portal");

    public override float Cooldown => OptionGroupSingleton<PortalmakerOptions>.Instance.UsePortalCooldown.Value;

    public override float InitialCooldown => Cooldown;

    public override ButtonLocation Location => ButtonLocation.BottomLeft;

    public override BaseKeybind Keybind => BorKeybinds.UsePortal2;

    public override Color TextOutlineColor => BorColors.Portalmaker;

    public override LoadableAsset<Sprite> Sprite => BorAssets.UsePortalButton;

    public override bool Enabled(RoleBehaviour? role) => role is PortalmakerRole && FromAnywhere(PlayerControl.LocalPlayer);

    /// <summary>
    ///     Gets whether a player is the Portalmaker who may use the open portals from anywhere.
    /// </summary>
    /// <param name="player">The player.</param>
    /// <returns>Whether it is.</returns>
    public static bool FromAnywhere(PlayerControl player) =>
        BorPortals.Open && player && player.Data != null && player.Data.Role is PortalmakerRole &&
        OptionGroupSingleton<PortalmakerOptions>.Instance.CanPortalFromAnywhere.Value;

    public override PlayerControl? GetTarget() => PlayerControl.LocalPlayer;

    public override void SetOutline(bool active)
    {
    }

    public override bool CanUse()
    {
        var local = PlayerControl.LocalPlayer;
        return base.CanUse() && local.CanMove && !BorPortals.Teleporting && !BorPortals.NearEntry(local.transform.position);
    }

    protected override void FixedUpdate(PlayerControl playerControl)
    {
        if (Name == _shownName) return;

        _shownName = Name;
        OverrideName(Name);
    }

    protected override void OnClick()
    {
        var local = PlayerControl.LocalPlayer;
        Info($"[Portalmaker] Move to the second portal clicked by {local.Data.PlayerName}");
        UsePortalButton.Go(local.transform.position, BorPortals.Second!.Position, 2);
    }
}
