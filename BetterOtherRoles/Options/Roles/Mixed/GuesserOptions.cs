using BetterOtherRoles.Roles.Crewmate;
using MiraAPI.GameOptions;
using MiraAPI.GameOptions.OptionTypes;
using MiraAPI.Translation;
using MiraAPI.Utilities;

namespace BetterOtherRoles.Options.Roles.Mixed;

/// <summary>
///     Guesser options, as BetterOtherRoles 1.7.0 / 1.7.1 (ids 310 to 318): one Guesser, crewmate (Nice Guesser) or
///     impostor (Evil Guesser), drawn by <see cref="Modules.Roles.BorGuesserSpawn"/>. The spawn chance is the one of the
///     Nice Guesser in MiraAPI (<see cref="NiceGuesserRole.Configuration"/>), shown as "Guesser" in the mixed roles
///     section; the Evil Guesser has no settings of its own.
/// </summary>
public sealed class GuesserOptions : AbstractRoleOptionGroup<NiceGuesserRole>
{
    public override string GroupName => MiraLocaleManager.Get("BetterOtherRoles.Role.Guesser", "Guesser");

    /// <summary>
    ///     Gets the chance that the Guesser is an Evil Guesser (BetterOtherRoles 1.7.1 id 311).
    /// </summary>
    public ModdedNumberOption ImpostorChance { get; } =
        new("BetterOtherRoles.Option.Guesser.ImpostorChance", 0f, 0f, 100f, 10f, MiraNumberSuffixes.Percent);

    /// <summary>
    ///     Gets the chance that the Guesser drawn brings a Guesser of the other faction (BetterOtherRoles 1.7.1 id 317).
    /// </summary>
    public ModdedNumberOption BothChance { get; } =
        new("BetterOtherRoles.Option.Guesser.BothChance", 50f, 0f, 100f, 10f, MiraNumberSuffixes.Percent);

    /// <summary>
    ///     Gets the number of guesses in the game (BetterOtherRoles 1.7.1 id 312).
    /// </summary>
    public ModdedNumberOption NumberOfShots { get; } =
        new("BetterOtherRoles.Option.Guesser.NumberOfShots", 2f, 1f, 15f, 1f, MiraNumberSuffixes.None, "0");

    /// <summary>
    ///     Gets whether several guesses can be made in the same meeting (BetterOtherRoles 1.7.1 id 313).
    /// </summary>
    public ModdedToggleOption MultipleShotsPerMeeting { get; } = new("BetterOtherRoles.Option.Guesser.MultipleShotsPerMeeting", false);

    /// <summary>
    ///     Gets whether a right guess kills a shielded player (BetterOtherRoles 1.7.1 id 315).
    /// </summary>
    public ModdedToggleOption KillsThroughShield { get; } = new("BetterOtherRoles.Option.Guesser.KillsThroughShield", true);

    /// <summary>
    ///     Gets whether the Spy is in the guess list of the Evil Guesser (BetterOtherRoles 1.7.1 id 316).
    /// </summary>
    public ModdedToggleOption EvilCanGuessSpy { get; } = new("BetterOtherRoles.Option.Guesser.EvilCanGuessSpy", false);

    /// <summary>
    ///     Gets whether the Snitch leaves the guess list once a Snitch has done all its tasks (BetterOtherRoles 1.7.1 id 318).
    /// </summary>
    public ModdedToggleOption CantGuessSnitchTasksDone { get; } = new("BetterOtherRoles.Option.Guesser.CantGuessSnitchTasksDone", true);
}
