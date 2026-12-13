using BetterOtherRoles.Roles.Crewmate;
using BetterOtherRoles.Roles.Impostor;
using BetterOtherRoles.Roles.Neutral;
using BetterOtherRoles.Roles.Other;
using MiraAPI.Keybinds;
using Rewired;

namespace BetterOtherRoles.Keybinds;

/// <summary>
///     BetterOtherRoles keybinds, registered by MiraAPI in Rewired (menu Remap Controls, keyboard and controller).
///     Killing actions have no keybind of their own: they use the vanilla Kill key (see <see cref="BorKeybindRules"/>).
///     Defaults follow BetterOtherRoles 1.7.1: abilities on the role ability key (F / Right trigger),
///     then G / East for a second ability.
///     Rewired saves the player's mappings by action id, given in this order: always add new keybinds at the end.
/// </summary>
[RegisterCustomKeybinds]
public static class BorKeybinds
{
    /// <summary>
    ///     Gets the Deputy handcuff keybind (also used by a promoted Sheriff who keeps the handcuffs).
    /// </summary>
    public static MiraKeybind DeputyHandcuff { get; } = new BorKeybind(
        "bor_deputy_handcuff",
        "BetterOtherRoles.Role.DeputyHandcuff",
        KeyboardKeyCode.F,
        ControllerButton.RightTrigger,
        typeof(DeputyRole),
        typeof(SheriffRole));

    /// <summary>
    ///     Gets the keybind opening (or closing) the Debug menu, shown in Remap Controls to the admins only. No controller
    ///     button by default: a tool of the admins, R3 is left to the players (zoom).
    /// </summary>
    public static MiraKeybind DebugMenu { get; } = new BorKeybind(
        "bor_debug_menu",
        "BetterOtherRoles.Debug.Menu.Keybind",
        KeyboardKeyCode.F8);

    /// <summary>
    ///     Gets the zoom keybind of the dead (<see cref="Modules.Display.BorZoom"/>): zooms out as far as the mouse wheel
    ///     when the view is normal, back to normal when it is zoomed out. The dead have no role action: R3 is free for it.
    ///     The action of the former "zoom out" key, the id kept.
    /// </summary>
    public static MiraKeybind Zoom { get; } = new BorKeybind(
        "bor_zoom_out",
        "BetterOtherRoles.Zoom.Toggle",
        KeyboardKeyCode.KeypadPlus,
        ControllerButton.RightStick);

    /// <summary>
    ///     Gets the former "zoom in" key, no longer used (<see cref="Zoom"/> does both): kept for the ids of the next keys.
    /// </summary>
    public static MiraKeybind RetiredZoomIn { get; } = new BorKeybind(
        "bor_zoom_in",
        "BetterOtherRoles.Zoom.In",
        KeyboardKeyCode.None) { Retired = true };

    /// <summary>
    ///     Gets the keybind of a spectator putting the camera on the previous player (<see cref="Modules.Spectators.BorSpectatorCamera"/>):
    ///     J, left on the D-pad. The keys of the spectators only conflict with the general keys of the mod and the actions of
    ///     a ghost (map on LT, haunt on RT), except the tab of the role, the task list and the garlic, which a spectator has
    ///     not (<see cref="BorKeybindRules"/>).
    /// </summary>
    public static MiraKeybind SpectatorPrevious { get; } = new BorKeybind(
        "bor_spectator_previous",
        "BetterOtherRoles.Spectator.Camera.Previous",
        KeyboardKeyCode.J,
        ControllerButton.DPadLeft,
        typeof(SpectatorRole));

    /// <summary>
    ///     Gets the keybind of a spectator putting the camera on the next player: L, right on the D-pad.
    /// </summary>
    public static MiraKeybind SpectatorNext { get; } = new BorKeybind(
        "bor_spectator_next",
        "BetterOtherRoles.Spectator.Camera.Next",
        KeyboardKeyCode.L,
        ControllerButton.DPadRight,
        typeof(SpectatorRole));

    /// <summary>
    ///     Gets the keybind of a spectator putting the camera back on itself: K, down on the D-pad.
    /// </summary>
    public static MiraKeybind SpectatorSelf { get; } = new BorKeybind(
        "bor_spectator_self",
        "BetterOtherRoles.Spectator.Camera.Self",
        KeyboardKeyCode.K,
        ControllerButton.DPadDown,
        typeof(SpectatorRole));

    /// <summary>
    ///     Gets the keybind of a spectator hiding (or showing) the interface.
    /// </summary>
    public static MiraKeybind SpectatorHud { get; } = new BorKeybind(
        "bor_spectator_hud",
        "BetterOtherRoles.Spectator.Camera.Hud",
        KeyboardKeyCode.I,
        ControllerButton.DPadUp,
        typeof(SpectatorRole));

    /// <summary>
    ///     Gets the keybind of a spectator switching the camera between fixed on its target and the smooth one of the game
    ///     (M of an AZERTY keyboard, Semicolon for Rewired, as the Shifter: F1 is the role guide).
    /// </summary>
    public static MiraKeybind SpectatorFixedCamera { get; } = new BorKeybind(
        "bor_spectator_fixed_camera",
        "BetterOtherRoles.Spectator.Camera.Fixed",
        KeyboardKeyCode.Semicolon,
        ControllerButton.North,
        typeof(SpectatorRole));

    /// <summary>
    ///     Gets the Arsonist douse (then ignite) keybind, on the role ability key as in BetterOtherRoles 1.7.1
    ///     (ActionQuaternary).
    /// </summary>
    public static MiraKeybind ArsonistDouse { get; } = new BorKeybind(
        "bor_arsonist_douse",
        "BetterOtherRoles.Role.ArsonistDouse",
        KeyboardKeyCode.F,
        ControllerButton.RightTrigger,
        typeof(ArsonistRole));

    /// <summary>
    ///     Gets the Vulture eat keybind, on the role ability key as in BetterOtherRoles 1.7.1 (ActionQuaternary).
    /// </summary>
    public static MiraKeybind VultureEat { get; } = new BorKeybind(
        "bor_vulture_eat",
        "BetterOtherRoles.Role.VultureEat",
        KeyboardKeyCode.F,
        ControllerButton.RightTrigger,
        typeof(VultureRole));

    /// <summary>
    ///     Gets the Undertaker drag / drop keybind, on the role ability key as in BetterOtherRoles 1.7.1 (ActionQuaternary).
    /// </summary>
    public static MiraKeybind UndertakerDrag { get; } = new BorKeybind(
        "bor_undertaker_drag",
        "BetterOtherRoles.Role.UndertakerDrag",
        KeyboardKeyCode.F,
        ControllerButton.RightTrigger,
        typeof(UndertakerRole));

    /// <summary>
    ///     Gets the Ninja mark / assassinate keybind, on the role ability key as in BetterOtherRoles 1.7.1 (ActionQuaternary).
    /// </summary>
    public static MiraKeybind NinjaMark { get; } = new BorKeybind(
        "bor_ninja_mark",
        "BetterOtherRoles.Role.NinjaMark",
        KeyboardKeyCode.F,
        ControllerButton.RightTrigger,
        typeof(NinjaRole));

    /// <summary>
    ///     Gets the Yo-Yo mark / blink keybind, on the role ability key as in BetterOtherRoles 1.7.1 (ActionQuaternary).
    /// </summary>
    public static MiraKeybind Yoyo { get; } = new BorKeybind(
        "bor_yoyo_action",
        "BetterOtherRoles.Role.YoyoAction",
        KeyboardKeyCode.F,
        ControllerButton.RightTrigger,
        typeof(YoyoRole));

    /// <summary>
    ///     Gets the Yo-Yo admin table keybind (second ability: G / East; BetterOtherRoles 1.7.1 used N).
    /// </summary>
    public static MiraKeybind YoyoAdmin { get; } = new BorKeybind(
        "bor_yoyo_admin",
        "BetterOtherRoles.Role.YoyoAdmin",
        KeyboardKeyCode.G,
        ControllerButton.East,
        typeof(YoyoRole));

    /// <summary>
    ///     Gets the Trickster place box keybind (BetterOtherRoles 1.7.1 ActionQuaternary).
    /// </summary>
    public static MiraKeybind TricksterBox { get; } = new BorKeybind(
        "bor_trickster_box",
        "BetterOtherRoles.Role.TricksterBox",
        KeyboardKeyCode.F,
        ControllerButton.RightTrigger,
        typeof(TricksterRole));

    /// <summary>
    ///     Gets the Trickster lights out keybind, on the second ability key.
    /// </summary>
    public static MiraKeybind TricksterLightsOut { get; } = new BorKeybind(
        "bor_trickster_lights_out",
        "BetterOtherRoles.Role.TricksterLightsOut",
        KeyboardKeyCode.G,
        ControllerButton.East,
        typeof(TricksterRole));

    /// <summary>
    ///     Gets the keybind placing a garlic, for every player (BetterOtherRoles 1.7.1 ActionPlaceGarlic, G there: X here,
    ///     G being the second ability key of the roles, which a universal action cannot share; X is at the same place on
    ///     QWERTY and AZERTY); down on the D-pad (the D-pad does not move the player with the mod).
    /// </summary>
    public static MiraKeybind PlaceGarlic { get; } = new BorKeybind(
        "bor_place_garlic",
        "BetterOtherRoles.Role.GarlicAction",
        KeyboardKeyCode.X,
        ControllerButton.DPadDown);

    /// <summary>
    ///     Gets the Camouflager camouflage keybind, on the role ability key as in BetterOtherRoles 1.7.1 (ActionQuaternary).
    /// </summary>
    public static MiraKeybind CamouflagerCamo { get; } = new BorKeybind(
        "bor_camouflager_camo",
        "BetterOtherRoles.Role.CamouflagerAction",
        KeyboardKeyCode.F,
        ControllerButton.RightTrigger,
        typeof(CamouflagerRole));

    /// <summary>
    ///     Gets the Morphling sample / morph keybind, on the role ability key as in BetterOtherRoles 1.7.1 (ActionQuaternary).
    /// </summary>
    public static MiraKeybind MorphlingMorph { get; } = new BorKeybind(
        "bor_morphling_morph",
        "BetterOtherRoles.Role.MorphlingMorph",
        KeyboardKeyCode.F,
        ControllerButton.RightTrigger,
        typeof(MorphlingRole));

    /// <summary>
    ///     Gets the Cleaner clean keybind, on the role ability key as in BetterOtherRoles 1.7.1 (ActionQuaternary).
    /// </summary>
    public static MiraKeybind CleanerClean { get; } = new BorKeybind(
        "bor_cleaner_clean",
        "BetterOtherRoles.Role.CleanerClean",
        KeyboardKeyCode.F,
        ControllerButton.RightTrigger,
        typeof(CleanerRole));

    /// <summary>
    ///     Gets the Witch spell keybind, on the role ability key as in BetterOtherRoles 1.7.1 (ActionQuaternary).
    /// </summary>
    public static MiraKeybind WitchSpell { get; } = new BorKeybind(
        "bor_witch_spell",
        "BetterOtherRoles.Role.WitchAction",
        KeyboardKeyCode.F,
        ControllerButton.RightTrigger,
        typeof(WitchRole));

    /// <summary>
    ///     Gets the Bomber plant keybind, on the role ability key as in BetterOtherRoles 1.7.1 (ActionQuaternary).
    /// </summary>
    public static MiraKeybind BomberPlant { get; } = new BorKeybind(
        "bor_bomber_plant",
        "BetterOtherRoles.Role.BomberPlant",
        KeyboardKeyCode.F,
        ControllerButton.RightTrigger,
        typeof(BomberRole));

    /// <summary>
    ///     Gets the defuse keybind: any player can defuse a bomb (BetterOtherRoles 1.7.1 ActionDefuseBomb, G there: C here,
    ///     G / East being the second ability key of the roles, which a universal action cannot share), so no role. L3 on a
    ///     controller, shared with the Shifter, the defuse first (<see cref="BorKeybindRules"/>).
    /// </summary>
    public static MiraKeybind BomberDefuse { get; } = new BorKeybind(
        "bor_bomber_defuse",
        "BetterOtherRoles.Role.BomberDefuse",
        KeyboardKeyCode.C,
        ControllerButton.LeftStick) { Group = typeof(BomberRole) };

    /// <summary>
    ///     Gets the Sticky Bomber bomb keybind, on the role ability key as in BetterOtherRoles 1.7.1 (ActionQuaternary).
    /// </summary>
    public static MiraKeybind StickyBomb { get; } = new BorKeybind(
        "bor_sticky_bomb",
        "BetterOtherRoles.Role.StickyBomberAction",
        KeyboardKeyCode.F,
        ControllerButton.RightTrigger,
        typeof(StickyBomberRole));

    /// <summary>
    ///     Gets the keybind to give the bomb to another player, second ability key (G / East).
    /// </summary>
    public static MiraKeybind StickyBombTransfer { get; } = new BorKeybind(
        "bor_sticky_bomb_transfer",
        "BetterOtherRoles.Role.StickyBomberTransfer",
        KeyboardKeyCode.G,
        ControllerButton.East,
        typeof(StickyBomberRole));

    /// <summary>
    ///     Gets the Mayor mobile emergency button keybind, on the role ability key as in BetterOtherRoles 1.7.1
    ///     (ActionQuaternary).
    /// </summary>
    public static MiraKeybind MayorMeeting { get; } = new BorKeybind(
        "bor_mayor_meeting",
        "BetterOtherRoles.Role.MayorMeeting",
        KeyboardKeyCode.F,
        ControllerButton.RightTrigger,
        typeof(MayorRole));

    /// <summary>
    ///     Gets the Portalmaker place portal keybind, on the role ability key as in BetterOtherRoles 1.7.1
    ///     (ActionQuaternary).
    /// </summary>
    public static MiraKeybind PortalmakerPlace { get; } = new BorKeybind(
        "bor_portalmaker_place",
        "BetterOtherRoles.Role.PortalmakerPlace",
        KeyboardKeyCode.F,
        ControllerButton.RightTrigger,
        typeof(PortalmakerRole));

    /// <summary>
    ///     Gets the former "use portal" key, no longer used: the portals are used with the use button of the game
    ///     (<see cref="Modules.Roles.BorPortalUse"/>). Kept for the ids of the next keys.
    /// </summary>
    public static MiraKeybind RetiredUsePortal { get; } = new BorKeybind(
        "bor_use_portal",
        "BetterOtherRoles.Role.PortalUse",
        KeyboardKeyCode.None) { Retired = true };

    /// <summary>
    ///     Gets the Engineer repair keybind, on the role ability key as in BetterOtherRoles 1.7.1 (ActionQuaternary).
    /// </summary>
    public static MiraKeybind EngineerRepair { get; } = new BorKeybind(
        "bor_engineer_repair",
        "BetterOtherRoles.Role.EngineerRepair",
        KeyboardKeyCode.F,
        ControllerButton.RightTrigger,
        typeof(BorEngineerRole));

    /// <summary>
    ///     Gets the Medic shield keybind, on the role ability key as in BetterOtherRoles 1.7.1 (ActionQuaternary).
    /// </summary>
    public static MiraKeybind MedicShield { get; } = new BorKeybind(
        "bor_medic_shield",
        "BetterOtherRoles.Role.MedicShield",
        KeyboardKeyCode.F,
        ControllerButton.RightTrigger,
        typeof(MedicRole));

    /// <summary>
    ///     Gets the Tracker track keybind, on the role ability key as in BetterOtherRoles 1.7.1 (ActionQuaternary).
    /// </summary>
    public static MiraKeybind TrackerTrack { get; } = new BorKeybind(
        "bor_tracker_track",
        "BetterOtherRoles.Role.TrackerTrack",
        KeyboardKeyCode.F,
        ControllerButton.RightTrigger,
        typeof(BorTrackerRole));

    /// <summary>
    ///     Gets the Tracker corpses tracking keybind, on the second ability key.
    /// </summary>
    public static MiraKeybind TrackerCorpses { get; } = new BorKeybind(
        "bor_tracker_corpses",
        "BetterOtherRoles.Role.TrackerCorpses",
        KeyboardKeyCode.G,
        ControllerButton.East,
        typeof(BorTrackerRole));

    /// <summary>
    ///     Gets the Security Guard screw keybind (seal a vent, place a camera): G on the keyboard (chosen by the owner,
    ///     BetterOtherRoles 1.7.1 had it on F, ActionQuaternary), the role ability key on a controller.
    /// </summary>
    public static MiraKeybind SecurityGuardScrew { get; } = new BorKeybind(
        "bor_security_guard_screw",
        "BetterOtherRoles.Role.SecurityGuardCamera",
        KeyboardKeyCode.G,
        ControllerButton.RightTrigger,
        typeof(SecurityGuardRole));

    /// <summary>
    ///     Gets the Security Guard cameras keybind: F on the keyboard (swapped with the screw), the second ability key
    ///     on a controller.
    /// </summary>
    public static MiraKeybind SecurityGuardCams { get; } = new BorKeybind(
        "bor_security_guard_cams",
        "BetterOtherRoles.Role.SecurityGuardCams",
        KeyboardKeyCode.F,
        ControllerButton.East,
        typeof(SecurityGuardRole));

    /// <summary>
    ///     Gets the Medium question keybind, on the role ability key as in BetterOtherRoles 1.7.1 (ActionQuaternary).
    /// </summary>
    public static MiraKeybind MediumQuestion { get; } = new BorKeybind(
        "bor_medium_question",
        "BetterOtherRoles.Role.MediumQuestion",
        KeyboardKeyCode.F,
        ControllerButton.RightTrigger,
        typeof(MediumRole));

    /// <summary>
    ///     Gets the Trapper trap keybind, on the role ability key as in BetterOtherRoles 1.7.1 (ActionQuaternary).
    /// </summary>
    public static MiraKeybind TrapperPlace { get; } = new BorKeybind(
        "bor_trapper_place",
        "BetterOtherRoles.Role.TrapperPlace",
        KeyboardKeyCode.F,
        ControllerButton.RightTrigger,
        typeof(TrapperRole));

    /// <summary>
    ///     Gets the Shifter shift keybind, on the modifier ability key of BetterOtherRoles 1.7.1 (ActionModifier, M: the M
    ///     of an AZERTY keyboard, Semicolon for Rewired, which names the keys by their place on a QWERTY keyboard). A
    ///     modifier comes with any role: its key is shared with no role key. L3 on a controller, shared with the defuse,
    ///     which goes first when a bomb can be defused.
    /// </summary>
    public static MiraKeybind ShifterShift { get; } = new BorKeybind(
        "bor_shifter_shift",
        "BetterOtherRoles.Modifier.ShifterShift",
        KeyboardKeyCode.Semicolon,
        ControllerButton.LeftStick) { Group = typeof(Modifiers.Crewmate.ShifterModifier) };

    /// <summary>
    ///     Gets the keybind going back from a role or modifier page of the role guide to its list (the back arrow,
    ///     <see cref="Patches.Misc.RoleGuidePatches.GamepadNavigation"/>): Y, Backspace (not while typing a search).
    /// </summary>
    public static MiraKeybind GuideBack { get; } = new BorKeybind(
        "bor_guide_back",
        "BetterOtherRoles.Guide.Back",
        ControllerButton.North,
        KeyboardKeyCode.Backspace);

    /// <summary>
    ///     Gets the keybind opening or closing the tab of the role in a game (<see cref="BorPadKeys"/>): right on the D-pad
    ///     (RB is the vent button), H.
    /// </summary>
    public static MiraKeybind RoleTab { get; } = new BorKeybind(
        "bor_role_tab",
        "BetterOtherRoles.Pad.RoleTab",
        ControllerButton.DPadRight,
        KeyboardKeyCode.H);

    /// <summary>
    ///     Gets the keybind opening or closing the chat, instead of the button of the game (RB, the vent button too): LB,
    ///     the task list of the game going to the D-pad; T (not while typing in the chat).
    /// </summary>
    public static MiraKeybind Chat { get; } = new BorKeybind(
        "bor_chat",
        "BetterOtherRoles.Pad.Chat",
        ControllerButton.LeftBumper,
        KeyboardKeyCode.T);

    /// <summary>
    ///     Gets the keybind opening or closing the task list, instead of the action of the game (LB): left on the D-pad, Y.
    /// </summary>
    public static MiraKeybind TaskList { get; } = new BorKeybind(
        "bor_task_list",
        "BetterOtherRoles.Pad.TaskList",
        ControllerButton.DPadLeft,
        KeyboardKeyCode.Y);

    /// <summary>
    ///     Gets the keybind opening or closing the role guide in a game, instead of the action of the game (View); F1.
    /// </summary>
    public static MiraKeybind Guide { get; } = new BorKeybind(
        "bor_guide",
        "BetterOtherRoles.Pad.Guide",
        ControllerButton.Back,
        KeyboardKeyCode.F1);

    /// <summary>
    ///     Gets the keybind of the Portalmaker going to the first portal from anywhere ("1. room" button, option
    ///     <see cref="Options.Roles.Crewmate.PortalmakerOptions.CanPortalFromAnywhere"/>): 1 of the row of the digits, B.
    /// </summary>
    public static MiraKeybind UsePortal1 { get; } = new BorKeybind(
        "bor_use_portal_1",
        "BetterOtherRoles.Role.PortalUse1",
        KeyboardKeyCode.Alpha1,
        ControllerButton.East,
        typeof(PortalmakerRole));

    /// <summary>
    ///     Gets the keybind of the Portalmaker going to the second portal from anywhere ("2. room" button): 2, up on the
    ///     D-pad.
    /// </summary>
    public static MiraKeybind UsePortal2 { get; } = new BorKeybind(
        "bor_use_portal_2",
        "BetterOtherRoles.Role.PortalUse2",
        KeyboardKeyCode.Alpha2,
        ControllerButton.DPadUp,
        typeof(PortalmakerRole));
}
