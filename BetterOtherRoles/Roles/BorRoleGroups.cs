using MiraAPI.Roles;
using UnityEngine;

namespace BetterOtherRoles.Roles;

/// <summary>
///     Sections of the Roles tab (MiraAPI sorts them by priority): crewmate roles, mixed roles (crewmate or impostor,
///     the Guesser), impostor roles (MiraAPI -1), then neutral roles (MiraAPI 0).
/// </summary>
public static class BorRoleGroups
{
    /// <summary>
    ///     Gets the crewmate section, moved before the mixed one (MiraAPI -2).
    /// </summary>
    public static RoleOptionsGroup Crewmate { get; } = RoleOptionsGroup.Crewmate with { Priority = -3 };

    /// <summary>
    ///     Gets the section of the roles that are crewmate or impostor, between the crewmate and the impostor ones.
    /// </summary>
    public static RoleOptionsGroup Mixed { get; } =
        new("BetterOtherRoles.RoleGroup.Mixed", Color.Lerp(Palette.CrewmateBlue, Palette.ImpostorRed, 0.5f), -2);
}
