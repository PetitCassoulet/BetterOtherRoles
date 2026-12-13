using MiraAPI.Keybinds;
using Rewired;

namespace BetterOtherRoles.Keybinds;

/// <summary>
///     Keybind of a role action. Its key can be shared with actions of other roles (only one of them is on screen),
///     but not with an action of the same role nor with a universal action (see <see cref="BorKeybindRules"/>).
/// </summary>
public sealed class BorKeybind : MiraKeybind
{
    /// <summary>
    ///     Initializes a new instance of the <see cref="BorKeybind"/> class.
    /// </summary>
    /// <param name="id">The Rewired action name (unique, saved with the player's mappings).</param>
    /// <param name="nameKey">The locale key of the action name.</param>
    /// <param name="defaultKey">The default keyboard key, or null for a controller only action.</param>
    /// <param name="defaultControllerButton">The default controller button.</param>
    /// <param name="roles">The roles that can have this action; the first one names its group in Remap Controls.</param>
    public BorKeybind(string id, string nameKey, KeyboardKeyCode? defaultKey, ControllerButton defaultControllerButton, params Type[] roles)
        : base(id, defaultKey, defaultControllerButton)
    {
        NameKey = nameKey;
        Roles = roles;
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="BorKeybind"/> class, for a key of the interface (chat, task list,
    ///     role tab, guide). Not exclusive: MiraAPI then leaves the game actions on the same button alone (the mod reads the
    ///     key itself, <see cref="BorPadKeys"/>).
    /// </summary>
    /// <param name="id">The Rewired action name (unique, saved with the player's mappings).</param>
    /// <param name="nameKey">The locale key of the action name.</param>
    /// <param name="defaultControllerButton">The default controller button.</param>
    /// <param name="defaultKey">The default keyboard key, or null for none.</param>
    public BorKeybind(string id, string nameKey, ControllerButton defaultControllerButton, KeyboardKeyCode? defaultKey = null)
        : base(id, defaultKey, defaultControllerButton, null, false)
    {
        NameKey = nameKey;
        Roles = [];
    }

    /// <summary>
    ///     Initializes a new instance of the <see cref="BorKeybind"/> class, with no controller button by default.
    /// </summary>
    /// <param name="id">The Rewired action name (unique, saved with the player's mappings).</param>
    /// <param name="nameKey">The locale key of the action name.</param>
    /// <param name="defaultKey">The default keyboard key.</param>
    /// <param name="roles">The roles that can have this action; the first one names its group in Remap Controls.</param>
    public BorKeybind(string id, string nameKey, KeyboardKeyCode defaultKey, params Type[] roles)
        : base(id, defaultKey)
    {
        NameKey = nameKey;
        Roles = roles;
    }

    /// <summary>
    ///     Gets the locale key of the action name.
    /// </summary>
    public string NameKey { get; }

    /// <summary>
    ///     Gets the roles that can have this action. Empty for a universal action.
    /// </summary>
    public IReadOnlyList<Type> Roles { get; }

    /// <summary>
    ///     Gets the role or modifier a universal action is listed with in Remap Controls (defuse with the Bomber), without
    ///     changing its conflicts; null to list it with the general keys of the mod.
    /// </summary>
    public Type? Group { get; init; }

    /// <summary>
    ///     Gets a value indicating whether the action is no longer used: kept in its place so that the actions after it
    ///     keep their ids (the mappings of the players are saved by id), hidden in Remap Controls, its mappings removed,
    ///     in conflict with nothing.
    /// </summary>
    public bool Retired { get; init; }
}
