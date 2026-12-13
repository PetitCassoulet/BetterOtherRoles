using BetterOtherRoles.Modules.Guesser;
using BetterOtherRoles.Modules.Roles;
using BetterOtherRoles.Options.Roles.Mixed;
using BetterOtherRoles.Utilities;
using MiraAPI.GameOptions;
using MiraAPI.Roles;
using MiraAPI.Translation;
using UnityEngine;

namespace BetterOtherRoles.Roles.Impostor;

/// <summary>
///     Evil Guesser (BetterOtherRoles 1.7.1 Guesser, impostor side): in a meeting, it guesses the role of a player from
///     a target button on the player's line (<see cref="BorGuesser"/>). Right, the player dies; wrong, the Evil Guesser
///     dies. Not drawn by MiraAPI: the Guesser of the mixed roles section is an Evil Guesser at its impostor chance
///     (<see cref="BorGuesserSpawn"/>), and its settings are the ones of the Guesser (<see cref="GuesserOptions"/>).
/// </summary>
public sealed class EvilGuesserRole(IntPtr cppPtr) : ImpostorRole(cppPtr), IBorRole
{
    public string IdPart => "EvilGuesser";

    public Color RoleColor => BorColors.EvilGuesser;

    public ModdedRoleTeams Team => ModdedRoleTeams.Impostor;

    public BorRoleAlignment Alignment => BorRoleAlignment.ImpostorKilling;

    public CustomRoleConfiguration Configuration => new(this)
    {
        HideSettings = true,
        MaxRoleCount = 0,
        DefaultRoleCount = 0,
        DefaultChance = 0,
        CanModifyChance = false,
    };

    /// <summary>
    ///     Gets the wiki description, with the Guesser options (they are in the Guesser group).
    /// </summary>
    public string RoleWikiDescription
    {
        get
        {
            var role = (ICustomRole)this;
            return MiraLocaleManager.Get(role.RoleWikiDescriptionLocale, role.RoleLongDescription) +
                   BorWikiUtils.GetOptionsText(OptionGroupSingleton<GuesserOptions>.Instance.Children);
        }
    }
}
