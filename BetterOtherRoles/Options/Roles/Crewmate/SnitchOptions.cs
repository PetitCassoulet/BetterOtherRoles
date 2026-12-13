using AmongUs.GameOptions;
using BetterOtherRoles.Roles.Crewmate;
using MiraAPI.GameOptions;
using MiraAPI.GameOptions.OptionTypes;
using MiraAPI.Translation;
using MiraAPI.Utilities;

namespace BetterOtherRoles.Options.Roles.Crewmate;

/// <summary>
///     Snitch options, taken from BetterOtherRoles 1.7.1 (ids 219, 211, 212). The spawn chance is handled by MiraAPI
///     (<see cref="SnitchRole.Configuration"/>).
/// </summary>
public sealed class SnitchOptions : AbstractRoleOptionGroup<SnitchRole>
{
    public override string GroupName => MiraLocaleManager.Get("BetterOtherRoles.Role.Snitch", "Snitch");

    /// <summary>
    ///     Gets the tasks left at which the Snitch is revealed to its targets, at most the tasks of the game
    ///     (<see cref="ClampToTasks"/>).
    /// </summary>
    public ModdedNumberOption LeftTasksForReveal { get; } =
        new("BetterOtherRoles.Option.Snitch.LeftTasksForReveal", 5f, 0f, 25f, 1f, MiraNumberSuffixes.None, "0")
        {
            ChangedEvent = _ => ClampToTasks(),
        };

    /// <summary>
    ///     Gets the tasks left for the reveal, never above the tasks of the game (also for a value from the config).
    /// </summary>
    [MiraIgnore]
    public int LeftTasksForRevealCount => Math.Min((int)LeftTasksForReveal.Value, TotalTasks());

    /// <summary>
    ///     Gets how the Snitch learns about its targets.
    /// </summary>
    public ModdedEnumOption<SnitchMode> Mode { get; } =
        new("BetterOtherRoles.Option.Snitch.Mode", SnitchMode.Chat,
            ["BetterOtherRoles.Option.Snitch.ModeChat", "BetterOtherRoles.Option.Snitch.ModeMap", "BetterOtherRoles.Option.Snitch.ModeChatAndMap",
                "BetterOtherRoles.Option.Snitch.ModeNone"]);

    /// <summary>
    ///     Gets who the targets of the Snitch are.
    /// </summary>
    public ModdedEnumOption<SnitchTargets> Targets { get; } =
        new("BetterOtherRoles.Option.Snitch.Targets", SnitchTargets.EvilPlayers,
            ["BetterOtherRoles.Option.Snitch.TargetsEvil", "BetterOtherRoles.Option.Snitch.TargetsKillers"]);

    /// <summary>
    ///     Gets whether the living Snitch who did all its tasks sees an arrow to each living target (Town of Us).
    /// </summary>
    public ModdedToggleOption Arrows { get; } = new("BetterOtherRoles.Option.Snitch.Arrows", false);

    /// <summary>
    ///     Gets whether the living Snitch who did all its tasks sees the names of its targets in red, in game and in
    ///     meetings (Town of Us).
    /// </summary>
    public ModdedToggleOption RedNames { get; } = new("BetterOtherRoles.Option.Snitch.RedNames", false);

    /// <summary>
    ///     Brings <see cref="LeftTasksForReveal"/> down to the tasks of the game (the host only: it sends the option to the
    ///     others). Called when it changes, and when a number of tasks changes (<see cref="Patches.Options.TaskRangePatches"/>).
    /// </summary>
    public static void ClampToTasks()
    {
        if (!AmongUsClient.Instance || !AmongUsClient.Instance.AmHost) return;

        var option = OptionGroupSingleton<SnitchOptions>.Instance.LeftTasksForReveal;
        var total = TotalTasks();
        if (option.Value <= total) return;

        Info($"[Snitch] Tasks left for the reveal {option.Value} above the tasks of the game {total}: brought down"); // Development Debug Log
        option.SetValue(total);
    }

    // The common, long and short tasks of the game settings.
    private static int TotalTasks()
    {
        var options = GameOptionsManager.Instance?.CurrentGameOptions;
        if (options == null) return int.MaxValue;

        return options.GetInt(Int32OptionNames.NumCommonTasks) + options.GetInt(Int32OptionNames.NumLongTasks) + options.GetInt(Int32OptionNames.NumShortTasks);
    }
}

/// <summary>
///     How the Snitch learns about its targets.
/// </summary>
public enum SnitchMode
{
    Chat,
    Map,
    ChatAndMap,

    /// <summary>Neither in the chat nor on the map (last, so the saved choices keep their value).</summary>
    None,
}

/// <summary>
///     Who the targets of the Snitch are.
/// </summary>
public enum SnitchTargets
{
    /// <summary>The impostors and the neutrals.</summary>
    EvilPlayers,

    /// <summary>The impostors and the neutrals who kill.</summary>
    Killers,
}
