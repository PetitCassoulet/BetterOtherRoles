using BetterOtherRoles.Modules.Roles;
using BetterOtherRoles.Roles.Crewmate;
using HarmonyLib;
using MiraAPI.Patches.Options;
using MiraAPI.Roles;
using MiraAPI.Translation;

namespace BetterOtherRoles.Patches.Options;

/// <summary>
///     The Nice Guesser entry holds the settings of both Guessers: in the role settings, it is shown as "Guesser"
///     (<see cref="NiceGuesserRole.RoleName"/>). The header of its options in the lobby settings view reads the role
///     name id instead of the name: "Guesser" there too.
/// </summary>
[HarmonyPatch(typeof(LobbyViewPanePatches), nameof(LobbyViewPanePatches.SetModdedHeader))]
public static class GuesserSettingsNamePatches
{
    public static void Prefix(ref StringNames roleName)
    {
        if (BorRoleSelector.GetModRole(RoleId.Get<NiceGuesserRole>()) is not { } nice || roleName != nice.StringName) return;

        roleName = MiraLocaleManager.GetOrCreateLocaleString("BetterOtherRoles.Role.Guesser");
    }
}
