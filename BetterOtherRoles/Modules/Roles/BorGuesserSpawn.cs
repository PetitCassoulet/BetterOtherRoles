using AmongUs.GameOptions;
using BetterOtherRoles.Options.Roles.Mixed;
using BetterOtherRoles.Roles.Crewmate;
using BetterOtherRoles.Roles.Impostor;
using MiraAPI.GameOptions;
using MiraAPI.Roles;
using Object = UnityEngine.Object;

namespace BetterOtherRoles.Modules.Roles;

/// <summary>
///     The Guesser draw, as BetterOtherRoles 1.7.1 (selectFactionForFactionIndependentRoles, assignDependentRoles):
///     one Guesser, whose chance is the one of the Nice Guesser in MiraAPI (shown as "Guesser" in the mixed roles
///     section, count 1). Its faction is drawn first (<see cref="GuesserOptions.ImpostorChance"/>); once drawn, it
///     brings the Guesser of the other faction at <see cref="GuesserOptions.BothChance"/>, as the Sheriff its Deputy.
///     The Evil Guesser is never drawn on its own: its MiraAPI chance is not used.
/// </summary>
public static class BorGuesserSpawn
{
    /// <summary>
    ///     Gets the Guesser chance, in percent: 0 when its count is 0.
    /// </summary>
    public static int Chance
    {
        get
        {
            var roleOptions = GameOptionsManager.Instance.CurrentGameOptions.RoleOptions;
            var nice = (RoleTypes)RoleId.Get<NiceGuesserRole>();
            return roleOptions.GetNumPerGame(nice) > 0 ? roleOptions.GetChancePerGame(nice) : 0;
        }
    }

    /// <summary>
    ///     Gets whether a Nice Guesser can be in the game.
    /// </summary>
    public static bool CanBeNice => Chance > 0 && (Options.ImpostorChance.Value < 100 || Options.BothChance.Value > 0);

    /// <summary>
    ///     Gets whether an Evil Guesser can be in the game.
    /// </summary>
    public static bool CanBeEvil => Chance > 0 && (Options.ImpostorChance.Value > 0 || Options.BothChance.Value > 0);

    /// <summary>
    ///     Gets whether the role settings are open (settings menu or lobby settings view): the Nice Guesser is then shown
    ///     as "Guesser", the setting of both Guessers.
    /// </summary>
    public static bool IsSettingsOpen =>
        LobbyBehaviour.Instance && (GameSettingMenu.Instance || Object.FindObjectOfType<LobbyViewSettingsPane>());

    private static GuesserOptions Options => OptionGroupSingleton<GuesserOptions>.Instance;

    /// <summary>
    ///     Checks whether a role is one of the two Guessers.
    /// </summary>
    public static bool IsGuesser(RoleBehaviour? role) => role is NiceGuesserRole or EvilGuesserRole;

    /// <summary>
    ///     Draws the faction of the Guesser: the Evil Guesser at <see cref="GuesserOptions.ImpostorChance"/>, otherwise
    ///     the Nice Guesser.
    /// </summary>
    /// <returns>The role id of the Guesser.</returns>
    public static ushort RollRoleId()
    {
        var impostorChance = (int)Options.ImpostorChance.Value;
        var evil = BorRoleSelector.NextInt(100) < impostorChance;
        Info($"[Guesser] faction drawn: {(evil ? "Evil" : "Nice")} Guesser ({impostorChance} % impostor)"); // Development Debug Log
        return evil ? RoleId.Get<EvilGuesserRole>() : RoleId.Get<NiceGuesserRole>();
    }

    /// <summary>
    ///     Gets the role that comes with a drawn role: the Deputy of the Sheriff (<see cref="BetterOtherRoles.Roles.IHasDependentRole"/>),
    ///     the Guesser of the other faction for a Guesser.
    /// </summary>
    /// <param name="roleId">The drawn role.</param>
    /// <param name="companionId">The role that comes with it.</param>
    /// <param name="chance">Its chance, in percent.</param>
    /// <returns>Whether the drawn role has one.</returns>
    public static bool TryGetCompanion(ushort roleId, out ushort companionId, out int chance)
    {
        var role = BorRoleSelector.GetModRole(roleId);
        if (IsGuesser(role))
        {
            companionId = role is NiceGuesserRole ? RoleId.Get<EvilGuesserRole>() : RoleId.Get<NiceGuesserRole>();
            chance = (int)Options.BothChance.Value;
            return chance > 0;
        }

        if (role is BetterOtherRoles.Roles.IHasDependentRole { DependentRoleId: { } dependentId } mainRole && mainRole.DependentRoleChance > 0)
        {
            companionId = dependentId;
            chance = mainRole.DependentRoleChance;
            return true;
        }

        companionId = 0;
        chance = 0;
        return false;
    }
}
