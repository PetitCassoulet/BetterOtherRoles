using BetterOtherRoles.Modules.Guesser;
using BetterOtherRoles.Modules.Roles;
using BetterOtherRoles.Options.Roles.Mixed;
using MiraAPI.Roles;
using MiraAPI.Translation;
using UnityEngine;

namespace BetterOtherRoles.Roles.Crewmate;

/// <summary>
///     Nice Guesser (BetterOtherRoles 1.7.1 Guesser, crew side): in a meeting, it guesses the role of a player from a
///     target button on the player's line (<see cref="BorGuesser"/>). Right, the player dies; wrong, the Nice Guesser
///     dies. Its settings are the ones of the Guesser, both factions (<see cref="GuesserOptions"/>): shown as "Guesser"
///     in the mixed roles section, count 1, the faction drawn by <see cref="BorGuesserSpawn"/>.
/// </summary>
public sealed class NiceGuesserRole(IntPtr cppPtr) : CrewmateRole(cppPtr), IBorRole
{
    public string IdPart => "NiceGuesser";

    public Color RoleColor => BorColors.Guesser;

    public ModdedRoleTeams Team => ModdedRoleTeams.Crewmate;

    public BorRoleAlignment Alignment => BorRoleAlignment.CrewmateKilling;

    /// <summary>
    ///     Gets the section of the role: the mixed roles, between the crewmate and the impostor ones.
    /// </summary>
    public RoleOptionsGroup RoleOptionsGroup => BorRoleGroups.Mixed;

    /// <summary>
    ///     Gets the name of the role: "Guesser" in the role settings, which are the ones of both Guessers.
    /// </summary>
    public string RoleName => BorGuesserSpawn.IsSettingsOpen
        ? MiraLocaleManager.Get("BetterOtherRoles.Role.Guesser", "Guesser")
        : MiraLocaleManager.Get(((ICustomRole)this).RoleNameLocale);

    public CustomRoleConfiguration Configuration => new(this)
    {
        MaxRoleCount = 1,
        DefaultRoleCount = 1,
        DefaultChance = 0,
    };
}
