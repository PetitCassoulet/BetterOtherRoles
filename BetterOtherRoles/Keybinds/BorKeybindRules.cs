using BetterOtherRoles.Modules.Admin;
using BetterOtherRoles.Roles.Crewmate;
using MiraAPI.Keybinds;
using MiraAPI.Modifiers;
using MiraAPI.Modifiers.Types;
using MiraAPI.Roles;
using MiraAPI.Translation;
using UnityEngine;

namespace BetterOtherRoles.Keybinds;

/// <summary>
///     Conflict rule between keybinds, and their names in Remap Controls.
///     Two actions on the same key conflict unless they can't be on screen together:
///     - role actions (<see cref="BorKeybind"/>) of different roles don't conflict;
///     - vanilla Kill and Sabotage only conflict with the actions of impostor team roles and of the roles using the
///       Kill key for their own killing button (Sheriff);
///     - vanilla Role Ability only conflicts with vanilla actions (our roles don't have this button);
///     - the quick chat clear and right stick press of the game conflict with no key of the mod;
///     - the keys of the spectators only conflict with the general keys of the mod (not the role tab, the task list and
///       the garlic, which a spectator has not), with each other and with the map and the haunt menu of a ghost;
///     - defuse and shift may share a key (the defuse first); the retired keys conflict with nothing;
///     - any other action (Use, Report, Vent, movement, other mods...) is universal: it conflicts with everything.
/// </summary>
public static class BorKeybindRules
{
    // Vanilla Rewired action ids.
    private const int SabotageAction = 4;
    private const int KillAction = 8;
    private const int RoleAbilityAction = 49;

    // Game actions that never block a key of the mod: on the controller, those that are not actions of a player in a
    // game yet given by the game to its gameplay category (on RT after "Restore Defaults"), and those the keys of the
    // mod replace (turned off by BorPadKeys: task list, chat button, guide).
    private static readonly HashSet<int> NotGameplayActions =
    [
        (int)RewiredConstsEnum.Action.QuickChatClear,
        (int)RewiredConstsEnum.Action.RightStickPress,
        (int)RewiredConstsEnum.Action.ToggleTasks,
        (int)RewiredConstsEnum.Action.ButtonChat,
        (int)RewiredConstsEnum.Action.TogglePlayerList,
    ];

    // Game actions a spectator (a ghost) still has: the map, the haunt menu (role ability key).
    private static readonly HashSet<int> GhostActions = [SabotageAction, RoleAbilityAction];

    // General keys of the mod a spectator has no use for: no role tab (GhostRoleTabPatches), no task list
    // (SpectatorPatches), no garlic (the living only), so its camera keys may share them (the D-pad).
    private static readonly HashSet<MiraKeybind> SpectatorUnusedKeys = [BorKeybinds.RoleTab, BorKeybinds.TaskList, BorKeybinds.PlaceGarlic];

    // Roles outside the impostor team whose killing button uses the vanilla Kill key.
    private static readonly HashSet<Type> KillKeyRoles = [typeof(SheriffRole)];

    private enum Scope
    {
        Universal,
        Roles,
        ImpostorRoles,
        VanillaRoles,
    }

    /// <summary>
    ///     Gets the BetterOtherRoles role keybinds.
    /// </summary>
    public static IEnumerable<BorKeybind> RoleKeybinds => KeybindManager.Keybinds.OfType<BorKeybind>();

    /// <summary>
    ///     Gets a value indicating whether two Rewired actions can't share the same key or button.
    /// </summary>
    public static bool Conflicts(int actionA, int actionB)
    {
        if (actionA == actionB) return false;

        var scopeA = GetScope(actionA, out var keybindA);
        var scopeB = GetScope(actionB, out var keybindB);
        if (keybindA is { Retired: true } || keybindB is { Retired: true }) return false;
        if ((keybindA != null && NotGameplayActions.Contains(actionB)) || (keybindB != null && NotGameplayActions.Contains(actionA))) return false;

        // Back in the role guide: only read while the guide is open, where no action of a game is used.
        if (keybindA == BorKeybinds.GuideBack || keybindB == BorKeybinds.GuideBack) return false;

        // Defuse and shift share a key: the defuse goes first when a bomb can be defused (ShifterShiftButton.CanClick).
        if ((keybindA == BorKeybinds.BomberDefuse && keybindB == BorKeybinds.ShifterShift) ||
            (keybindA == BorKeybinds.ShifterShift && keybindB == BorKeybinds.BomberDefuse)) return false;

        // A spectator does not play (no modifier, no bomb, only the actions of a ghost: the map and the haunt menu): its
        // keys only conflict with the general keys of the mod it uses, with each other and with these actions.
        if (IsSpectatorKey(keybindA) || IsSpectatorKey(keybindB))
        {
            var spectatorA = IsSpectatorKey(keybindA);
            var other = spectatorA ? keybindB : keybindA;
            if (other == null) return GhostActions.Contains(spectatorA ? actionB : actionA);

            return IsSpectatorKey(other) || (IsGeneralKey(other) && !SpectatorUnusedKeys.Contains(other));
        }
        if (scopeA == Scope.Universal || scopeB == Scope.Universal) return true;

        if (scopeA == Scope.Roles && scopeB == Scope.Roles) return keybindA!.Roles.Intersect(keybindB!.Roles).Any();

        if (scopeA == Scope.Roles) return scopeB == Scope.ImpostorRoles && keybindA!.Roles.Any(UsesKillKey);

        if (scopeB == Scope.Roles) return scopeA == Scope.ImpostorRoles && keybindB!.Roles.Any(UsesKillKey);

        // Two vanilla actions bound to roles: vanilla impostor roles have Kill, Sabotage and Role Ability.
        return true;
    }

    /// <summary>
    ///     Gets a value indicating whether two keybinds can't share the same key or button.
    /// </summary>
    public static bool Conflicts(MiraKeybind keybindA, MiraKeybind keybindB)
    {
        return keybindA.RewiredInputAction is { } actionA &&
               keybindB.RewiredInputAction is { } actionB &&
               Conflicts(actionA.id, actionB.id);
    }

    /// <summary>
    ///     Writes the role keybind names shown in Remap Controls: the role name (in its color) above the action name,
    ///     in the mod language.
    ///     Does nothing before the RoleManager exists: reading a role name would make DestroyableSingleton register
    ///     the RoleManager before its Awake, which then skips DontDestroyOnLoad (no RoleManager in game, black screen).
    /// </summary>
    public static void RefreshNames()
    {
        Info($"[Keybinds] Role keybind names refreshed: RoleManager ready {DestroyableSingleton<RoleManager>.InstanceExists}, {RoleKeybinds.Count()} role keybinds");
        if (!DestroyableSingleton<RoleManager>.InstanceExists) return;

        foreach (var keybind in RoleKeybinds)
        {
            if (keybind.RewiredInputAction != null)
                keybind.RewiredInputAction.descriptiveName = DisplayName(keybind);
        }
    }

    /// <summary>
    ///     Gets the name of a keybind in Remap Controls: its role or modifier (in its color), or the mod for a general key,
    ///     above the action name, in the mod language.
    /// </summary>
    public static string DisplayName(BorKeybind keybind)
    {
        var (name, color) = GroupOf(keybind);
        var header = name != null
            ? $"<color=#{ColorUtility.ToHtmlStringRGB(color)}>{name}</color>"
            : MiraLocaleManager.Get("BetterOtherRoles.LocalSettings.Tab", "Better Other Roles");
        return $"<b>{HeaderMarker}{header}</size></b>\n{keybind.NameKey.Translate()}";
    }

    /// <summary>
    ///     Start of the header of the names of the keys of the mod in Remap Controls (<see cref="DisplayName"/>).
    /// </summary>
    public const string HeaderMarker = "<size=70%>";

    /// <summary>
    ///     Gets the section of a keybind in Remap Controls: 0 for the general keys of the mod, 1 for the keys of the
    ///     spectators (not a role of a game), 2 for the keys of a modifier, 3 for the keys of a role.
    /// </summary>
    public static int Section(BorKeybind keybind)
    {
        var type = GroupType(keybind);
        if (type == null) return 0;
        if (type == typeof(Roles.Other.SpectatorRole)) return 1;

        return typeof(BaseModifier).IsAssignableFrom(type) ? 2 : 3;
    }

    /// <summary>
    ///     Gets the name of the role or modifier a keybind is listed with, in the mod language (the name of its type when it
    ///     cannot be found yet); empty for a general key.
    /// </summary>
    public static string GroupName(BorKeybind keybind)
    {
        return GroupOf(keybind).Name ?? GroupType(keybind)?.Name ?? string.Empty;
    }

    private static Type? GroupType(BorKeybind keybind)
    {
        return keybind.Roles.Count > 0 ? keybind.Roles[0] : keybind.Group;
    }

    private static (string? Name, Color Color) GroupOf(BorKeybind keybind)
    {
        var type = GroupType(keybind);
        if (type == null) return (null, Color.white);

        if (typeof(BaseModifier).IsAssignableFrom(type))
        {
            var modifier = ModifierManager.Modifiers.OfType<GameModifier>().FirstOrDefault(x => x.GetType() == type);
            return modifier != null ? (modifier.ModifierName, modifier.FreeplayFileColor) : (null, Color.white);
        }

        var role = DestroyableSingleton<RoleManager>.InstanceExists ? FindRole(type) : null;
        return role != null ? (role.RoleName, role.RoleColor) : (null, Color.white);
    }

    /// <summary>
    ///     Shows the admin keybinds (Debug menu) in Remap Controls to the admins only; they still work for nobody else.
    /// </summary>
    public static void RefreshAdminKeybinds()
    {
        Info($"[Keybinds] Debug menu keybind assignable in Remap Controls: {BorAdmin.IsAdmin} (action found {BorKeybinds.DebugMenu.RewiredInputAction != null})");
        if (BorKeybinds.DebugMenu.RewiredInputAction is { } action)
            action.userAssignable = BorAdmin.IsAdmin;

        // The retired keys are never shown.
        foreach (var keybind in RoleKeybinds.Where(x => x.Retired && x.RewiredInputAction != null))
            keybind.RewiredInputAction!.userAssignable = false;
    }

    private static Scope GetScope(int actionId, out BorKeybind? keybind)
    {
        keybind = RoleKeybinds.FirstOrDefault(x => x.RewiredInputAction?.id == actionId);
        if (keybind != null) return keybind.Roles.Count > 0 ? Scope.Roles : Scope.Universal;

        return actionId switch
        {
            KillAction or SabotageAction => Scope.ImpostorRoles,
            RoleAbilityAction => Scope.VanillaRoles,
            _ => Scope.Universal,
        };
    }

    private static ICustomRole? FindRole(Type roleType)
    {
        return CustomRoleManager.CustomMiraRoles.FirstOrDefault(role => role.GetType() == roleType);
    }

    private static bool IsSpectatorKey(BorKeybind? keybind) => keybind != null && keybind.Roles.Contains(typeof(Roles.Other.SpectatorRole));

    // A key of the mod for every player, listed with no role nor modifier (not the defuse, listed with the Bomber).
    private static bool IsGeneralKey(BorKeybind keybind) => keybind.Roles.Count == 0 && keybind.Group == null;

    private static bool UsesKillKey(Type roleType)
    {
        return KillKeyRoles.Contains(roleType) || FindRole(roleType)?.Team == ModdedRoleTeams.Impostor;
    }
}
