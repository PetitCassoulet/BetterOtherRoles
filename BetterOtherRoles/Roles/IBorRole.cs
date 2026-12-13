using MiraAPI.Roles;

namespace BetterOtherRoles.Roles;

/// <summary>
///     Base interface of every BetterOtherRoles role.
/// </summary>
public interface IBorRole : ICustomRole
{
    /// <summary>
    ///     Gets the prefix of the role translation keys: BetterOtherRoles.Role.{IdPart}[.Suffix].
    /// </summary>
    string ICustomRole.IdPrefix => "BetterOtherRoles.Role";

    /// <summary>
    ///     Gets the team intro of a neutral role: "NEUTRAL" without the "You are Neutral. You do not have a team." of
    ///     MiraAPI (as the spectator); the game's intro for the crew and the impostors.
    /// </summary>
    TeamIntroConfiguration? ICustomRole.IntroConfiguration =>
        Team == ModdedRoleTeams.Custom ? TeamIntroConfiguration.Neutral with { IntroTeamDescription = string.Empty } : null;

    /// <summary>
    ///     Gets the section of the role in the Roles tab: the crewmate one before the mixed roles (<see cref="BorRoleGroups"/>).
    /// </summary>
    RoleOptionsGroup ICustomRole.RoleOptionsGroup => Team switch
    {
        ModdedRoleTeams.Crewmate => BorRoleGroups.Crewmate,
        ModdedRoleTeams.Impostor => RoleOptionsGroup.Impostor,
        _ => RoleOptionsGroup.Neutral,
    };

    /// <summary>
    ///     Gets the alignment of the role inside its faction, for the role list slots.
    /// </summary>
    BorRoleAlignment Alignment { get; }

    /// <summary>
    ///     Gets whether the role has a task list: not the neutral roles, whose tasks are fake (a neutral with real tasks,
    ///     as the Thief, says so). Hidden by <see cref="Patches.Roles.TaskListPatches"/>.
    /// </summary>
    bool HasTaskList => Team != ModdedRoleTeams.Custom;
}
