using BetterOtherRoles.Keybinds;
using HarmonyLib;
using MiraAPI.Translation;
using Rewired;
using Rewired.UI.ControlMapper;
using UnityEngine;
using UnityEngine.EventSystems;
using UnityEngine.UI;

namespace BetterOtherRoles.Patches.Keybinds;

/// <summary>
///     Remap Controls (Rewired ControlMapper): role keybind names in the mod language, key names in the keyboard layout
///     (<see cref="RemapKeyNamesBehaviour"/>), no conflict window
///     when the key or button is only used by actions that can't be on screen together (<see cref="BorKeybindRules"/>),
///     and the keys saved after each change.
/// </summary>
[HarmonyPatch(typeof(ControlMapper))]
public static class ControlMapperPatches
{
    /// <summary>
    ///     Rewired creates the rows of Remap Controls once, when it initializes (in Awake, before the first opening, when
    ///     the menu is shown at once): the names and the order of the actions are set before.
    /// </summary>
    [HarmonyPrefix]
    [HarmonyPatch("Initialize")]
    public static void InitializePrefix(ControlMapper __instance)
    {
        Info("[Keybinds] Remap Controls initialized: names and order of the actions set"); // Development Debug Log
        BorKeybindRules.RefreshNames();
        BorKeybindRules.RefreshAdminKeybinds();
        SortActions(__instance);
    }

    [HarmonyPrefix]
    [HarmonyPatch("Open", typeof(bool))]
    public static void OpenPrefix(ControlMapper __instance)
    {
        Info($"[Keybinds] Remap Controls opened (Add button of the conflict window was {__instance.allowElementAssignmentConflicts}, now off)");
        // No "Add" in the conflict window: it would keep both actions on the key. The sharing the mod allows goes in
        // without the window (ShowElementAssignmentConflictWindowPrefix), so the window only opens for a real conflict:
        // the other actions lose the key (Replace, Swap) or the new one is not given (Cancel).
        __instance.allowElementAssignmentConflicts = false;
        BorKeybindRules.RefreshNames();
        BorKeybindRules.RefreshAdminKeybinds();
        if (__instance.GetComponent<RemapKeyNamesBehaviour>() == null)
            __instance.gameObject.AddComponent<RemapKeyNamesBehaviour>();
        SortActions(__instance);
    }

    /// <summary>
    ///     The keys saved at once after each change (a key given, replaced or removed, defaults restored: each ends when the
    ///     last window over the menu closes), not only when the menu is closed: kept if the game then stops without
    ///     closing it (crash, process killed).
    /// </summary>
    [HarmonyPostfix]
    [HarmonyPatch("ChildWindowClosed")]
    public static void ChildWindowClosedPostfix(ControlMapper __instance)
    {
        _windowClosedFrame = Time.frameCount;
        if (__instance.windowManager.isWindowOpen || ReInput.userDataStore == null) return;

        Info("[Keybinds] Window of Remap Controls closed: keys saved"); // Development Debug Log
        ReInput.userDataStore.Save();
    }

    /// <summary>
    ///     While Remap Controls waits for a button, the cancel of the menus (B on a controller) is a button like the others:
    ///     it is given to the action instead of closing the windows (the window still closes at the end of its countdown).
    ///     Not for a key of the keyboard: Escape still cancels. Otherwise Rewired closes its windows, then the menu.
    /// </summary>
    [HarmonyPrefix]
    [HarmonyPatch("OnUniversalCancelActionPressed")]
    public static bool UniversalCancelPrefix(ControlMapper __instance)
    {
        var polling = __instance.isPollingForInput && __instance.pendingInputMapping?.controllerType == ControllerType.Joystick;
        Info($"[Keybinds] Cancel pressed on Remap Controls: waiting for a controller button {polling}, window {__instance.windowManager.isWindowOpen}"); // Development Debug Log
        return !polling;
    }

    // Remap Controls closed (by Rewired): the press that closed it must not close the options menu too.
    [HarmonyPostfix]
    [HarmonyPatch("Close")]
    public static void ClosePostfix()
    {
        _windowClosedFrame = Time.frameCount;
    }

    /// <summary>
    ///     The navigation of the menus of the game (ControllerManager) clicks the back button of the open menu on B: over
    ///     Remap Controls, whose back button does not close it, it would close the options menu under it, or the whole menu
    ///     from a window over it (a button awaited, a conflict...). Not run while Remap Controls is open (Rewired handles it
    ///     and its windows itself), nor on the frame it or one of its windows closes and the next (the same press).
    /// </summary>
    [HarmonyPrefix]
    [HarmonyPatch(typeof(ControllerManager), "Update")]
    public static bool ControllerManagerUpdatePrefix()
    {
        var mapper = ControlMapper.current;
        var skip = (mapper && mapper.isOpen) || Time.frameCount - _windowClosedFrame <= 1;
        if (mapper && mapper.isOpen)
            KeepUpNavigation(mapper!);

        // The back action of the game (B) on Remap Controls itself, which Rewired does not close on it (its cancel action
        // is not on B here): back to the options menu, the keys saved. Not when a window was open or a button awaited on
        // this frame or the one before: the press was for it (given to an action, or closing the window), the window
        // being closed before or after this update. Followed here: the patch of ChildWindowClosed does not always run
        // (the game inlines it in some of its callers).
        if (mapper && mapper.isOpen && (mapper.isPollingForInput || mapper.windowManager.isWindowOpen))
            _busyFrame = Time.frameCount;
        if (mapper && mapper.isOpen && Time.frameCount - _busyFrame > 1 && Time.frameCount - _windowClosedFrame > 1 &&
            ReInput.players.GetPlayer(0).GetButtonDown(BackAction))
        {
            Info("[Keybinds] Back pressed on Remap Controls: closed, back to the options menu"); // Development Debug Log
            mapper.Close(true);
        }

        if (skip != _menusSkipped)
            Info($"[Keybinds] Navigation of the game menus {(skip ? "suspended" : "back")}: menu open {mapper && mapper.isOpen}, window {(mapper && mapper.windowManager.topWindow ? mapper.windowManager.topWindow.name : "none")}"); // Development Debug Log
        _menusSkipped = skip;
        return !skip;
    }

    // Navigation of the game menus suspended by ControllerManagerUpdatePrefix (for its log).
    private static bool _menusSkipped;

    // The selection on the frame before.
    private static GameObject? _selectedBefore;

    // The last press of a direction and its frame.
    private static MoveDirection _pressDirection = MoveDirection.None;
    private static int _pressFrame = -10;

    // A press the selection did not follow yet (Rewired may move it on the next frame): the selection, the direction, the
    // frame.
    private static GameObject? _pendingFrom;
    private static MoveDirection _pendingDirection;
    private static int _pendingFrame = -10;

    // Up or down pressed on "Done" or "Restore Defaults": the button, the direction, the frame.
    private static GameObject? _forcedFrom;
    private static MoveDirection _forcedDirection;
    private static int _forcedFrame = -10;

    /// <summary>
    ///     Navigation of Remap Controls finished, between its key fields, "Done" and "Restore Defaults". Rewired finds
    ///     nothing from some of them, or goes out of Remap Controls (the close button of the options menu under it), on the
    ///     frame of the press or the next one, before or after this update: then, from the element left (<see cref="Target"/>),
    ///     up or down on a key field with nothing there: "Done"; up on "Done" or "Restore Defaults": the first key field of
    ///     the last row; down on them: the first key field; left or right on one of them: the other; left or right on a key
    ///     field at the end of its row: the one at the other end. The navigation of the buttons is not changed (Rewired
    ///     has its own, out of reach of Harmony).
    /// </summary>
    private static void KeepUpNavigation(ControlMapper mapper)
    {
        var done = mapper.references.doneButton;
        var restore = mapper.references.restoreDefaultsButton;
        var eventSystem = EventSystem.current;
        var selected = eventSystem ? eventSystem.currentSelectedGameObject : null;
        if (!selected || !done || !restore) return;

        // Their selection seen (Rewired leaves the selected color as the normal one, white).
        ShowSelection(done);
        ShowSelection(restore);

        var before = _selectedBefore;
        _selectedBefore = selected;
        if (mapper.isPollingForInput || mapper.windowManager.isWindowOpen)
        {
            _pendingFrom = null;
            return;
        }

        var press = ReadPress();
        if (press != MoveDirection.None)
        {
            _pressDirection = press;
            _pressFrame = Time.frameCount;
            Info($"[Keybinds] Remap Controls press {press} on {selected!.name} (before {(before ? before!.name : "none")})"); // Development Debug Log
        }

        var inside = IsInRemap(mapper, selected!);

        // Up or down on "Done" or "Restore Defaults": decided here on the next frame, whatever Rewired does (the key
        // fields scrolled out of the grid are still there, under the buttons: Rewired went down to a hidden one).
        if (_forcedFrom && Time.frameCount > _forcedFrame)
        {
            var from = _forcedFrom!;
            _forcedFrom = null;
            _pendingFrom = null;
            Move(mapper, eventSystem!, from, _forcedDirection, $"from a button at the bottom, Rewired on {selected!.name}");
            return;
        }

        var pressedOn = before && before != selected ? before! : selected!;
        if (press is MoveDirection.Up or MoveDirection.Down && (pressedOn == done.gameObject || pressedOn == restore.gameObject))
        {
            _forcedFrom = pressedOn;
            _forcedDirection = press;
            _forcedFrame = Time.frameCount;
            return;
        }

        // Out of Remap Controls right after a press: from the element left.
        if (!inside && before && before != selected && IsInRemap(mapper, before!) && Time.frameCount - _pressFrame <= 1)
        {
            _pendingFrom = null;
            Move(mapper, eventSystem!, before!, _pressDirection, $"Rewired went to {selected!.name}");
            return;
        }

        // Out of Remap Controls, a direction pressed: back to "Done".
        if (!inside && press != MoveDirection.None)
        {
            Select(mapper, eventSystem!, done, $"pressed {press} on {selected!.name}, out of Remap Controls");
            return;
        }

        // A press the selection did not follow: nothing found by Rewired.
        if (_pendingFrom && Time.frameCount > _pendingFrame)
        {
            var from = _pendingFrom!;
            _pendingFrom = null;
            if (selected == from && NothingTowards(mapper, from, _pendingDirection))
            {
                Move(mapper, eventSystem!, from, _pendingDirection, "nothing found by Rewired");
                return;
            }
        }

        // The selection not moved by Rewired yet on this frame: checked on the next one.
        if (press != MoveDirection.None && inside && selected == before)
        {
            _pendingFrom = selected;
            _pendingDirection = press;
            _pendingFrame = Time.frameCount;
        }
    }

    private static MoveDirection ReadPress()
    {
        var player = ReInput.players.GetPlayer(0);
        if (player.GetButtonDown(MenuUp) || player.GetButtonDown(MenuVertical)) return MoveDirection.Up;
        if (player.GetButtonDown(MenuDown) || player.GetNegativeButtonDown(MenuVertical)) return MoveDirection.Down;
        if (player.GetButtonDown(MenuRight) || player.GetButtonDown(MenuHorizontal)) return MoveDirection.Right;
        return player.GetButtonDown(MenuLeft) || player.GetNegativeButtonDown(MenuHorizontal) ? MoveDirection.Left : MoveDirection.None;
    }

    // The element to go to from one of Remap Controls in a direction where Rewired finds nothing.
    private static Selectable? Target(ControlMapper mapper, GameObject from, MoveDirection direction)
    {
        var done = mapper.references.doneButton;
        var restore = mapper.references.restoreDefaultsButton;
        var bottom = from == done.gameObject || from == restore.gameObject;
        return direction switch
        {
            MoveDirection.Up when bottom => LastRowField(),
            MoveDirection.Down when bottom => FirstField(),
            MoveDirection.Up or MoveDirection.Down => done,
            _ when bottom => from == done.gameObject ? restore : done,
            _ => RowEnd(from, direction),
        };
    }

    private static void Move(ControlMapper mapper, EventSystem eventSystem, GameObject from, MoveDirection direction, string why)
    {
        var target = Target(mapper, from, direction);
        if (target && target!.gameObject.activeInHierarchy && target.IsInteractable())
            Select(mapper, eventSystem, target, $"{direction} from {from.name}, {why}");
    }

    private static void Select(ControlMapper mapper, EventSystem eventSystem, Selectable target, string why)
    {
        Info($"[Keybinds] Remap Controls: {target.name} selected ({why})"); // Development Debug Log
        eventSystem.SetSelectedGameObject(target.gameObject);
        ScrollTo(mapper, target);
        _selectedBefore = target.gameObject;
    }

    // Name of the key fields of Remap Controls.
    private const string KeyField = "InputGridFieldButton(Clone)";

    // The first key field (top left): down from "Done" or "Restore Defaults".
    private static Selectable? FirstField()
    {
        Selectable? first = null;
        foreach (var selectable in Selectable.allSelectablesArray)
        {
            if (!selectable || selectable.name != KeyField || !selectable.IsInteractable()) continue;

            var position = selectable.transform.position;
            var firstPosition = first ? first!.transform.position : Vector3.zero;
            if (!first || position.y > firstPosition.y + 0.01f || (Mathf.Abs(position.y - firstPosition.y) <= 0.01f && position.x < firstPosition.x))
                first = selectable;
        }

        return first;
    }

    // The first key field of the last row (bottom left): up from "Done" or "Restore Defaults".
    private static Selectable? LastRowField()
    {
        Selectable? last = null;
        foreach (var selectable in Selectable.allSelectablesArray)
        {
            if (!selectable || selectable.name != KeyField || !selectable.IsInteractable()) continue;

            var position = selectable.transform.position;
            var lastPosition = last ? last!.transform.position : Vector3.zero;
            if (!last || position.y < lastPosition.y - 0.01f || (Mathf.Abs(position.y - lastPosition.y) <= 0.01f && position.x < lastPosition.x))
                last = selectable;
        }

        return last;
    }

    // The key field at the other end of the row of a key field (right pressed on the last one: the first one, left on the
    // first one: the last one): those of the same height, the same kind of element.
    private static Selectable? RowEnd(GameObject selected, MoveDirection direction)
    {
        var rect = selected.GetComponent<RectTransform>();
        if (!rect) return null;

        var corners = Corners();
        rect!.GetWorldCorners(corners);
        var y = selected.transform.position.y;
        var halfHeight = (corners[1].y - corners[0].y) / 2f;
        Selectable? end = null;
        foreach (var selectable in Selectable.allSelectablesArray)
        {
            if (!selectable || selectable.gameObject == selected || selectable.name != selected.name || !selectable.IsInteractable() ||
                Mathf.Abs(selectable.transform.position.y - y) > halfHeight) continue;

            if (!end)
            {
                end = selectable;
                continue;
            }

            // Right: the leftmost one; left: the rightmost one.
            var x = selectable.transform.position.x;
            var endX = end!.transform.position.x;
            if (direction == MoveDirection.Right && x < endX)
                end = selectable;
            if (direction == MoveDirection.Left && x > endX)
                end = selectable;
        }

        return end;
    }

    // Whether Rewired finds nothing in Remap Controls from the selection in a direction: its navigation may move the
    // selection a few frames after the press, the selection not left yet is not enough.
    private static bool NothingTowards(ControlMapper mapper, GameObject selected, MoveDirection direction)
    {
        var selectable = selected.GetComponent<Selectable>();
        if (!selectable) return false;

        var next = direction switch
        {
            MoveDirection.Up => selectable!.FindSelectableOnUp(),
            MoveDirection.Left => selectable!.FindSelectableOnLeft(),
            MoveDirection.Right => selectable!.FindSelectableOnRight(),
            _ => selectable!.FindSelectableOnDown(),
        };
        var inside = next && IsInRemap(mapper, next!.gameObject);
        if (inside) // Development Debug Log
            Info($"[Keybinds] Rewired goes {direction} from {selected.name} to {next!.name}: left to it");
        return !inside;
    }

    // A key field, "Done" or "Restore Defaults": the elements of Remap Controls the navigation goes between.
    private static bool IsInRemap(ControlMapper mapper, GameObject element) =>
        element.name == KeyField || element == mapper.references.doneButton.gameObject || element == mapper.references.restoreDefaultsButton.gameObject;

    // The selected color of a button at the bottom: its highlighted one (green).
    private static void ShowSelection(Selectable button)
    {
        var colors = button.colors;
        if (colors.selectedColor == colors.highlightedColor) return;

        colors.selectedColor = colors.highlightedColor;
        button.colors = colors;
        Info($"[Keybinds] {button.name}: selected color set to the highlighted one {colors.highlightedColor}"); // Development Debug Log
    }

    // An array for GetWorldCorners: a managed array is copied for the game, which fills the copy (it stayed at zero).
    private static Il2CppInterop.Runtime.InteropTypes.Arrays.Il2CppStructArray<Vector3> Corners() => new(4);

    // The grid scrolled to a key field selected here out of its view (Rewired only scrolls on its own navigation).
    private static void ScrollTo(ControlMapper mapper, Selectable target)
    {
        var scroll = mapper.references.inputGridScrollRect;
        if (!scroll || target.name != KeyField || !scroll!.content) return;

        // The view: the viewport of the scroller, else the scroller itself (no viewport given by Rewired).
        var view = scroll.viewport ? scroll.viewport : scroll.GetComponent<RectTransform>();
        if (!view) return;

        var viewport = Corners();
        var content = Corners();
        view!.GetWorldCorners(viewport);
        scroll.content.GetWorldCorners(content);

        // In the view, a margin of half a field: seen whole.
        var targetRect = target.GetComponent<RectTransform>();
        var margin = targetRect ? targetRect!.rect.height * targetRect.lossyScale.y / 2f : 0f;
        var y = target.transform.position.y;
        if (y < viewport[1].y - margin && y > viewport[0].y + margin) return;

        // Distance from the top of the content to the field, the field put in the middle of the view.
        var scrollable = (content[1].y - content[0].y) - (viewport[1].y - viewport[0].y);
        if (scrollable <= 0f)
        {
            Info($"[Keybinds] Grid not scrolled: nothing to scroll (content {content[1].y - content[0].y:0.##}, view {viewport[1].y - viewport[0].y:0.##})"); // Development Debug Log
            return;
        }

        var fromTop = content[1].y - y - ((viewport[1].y - viewport[0].y) / 2f);
        scroll.verticalNormalizedPosition = 1f - Mathf.Clamp01(fromTop / scrollable);
        Info($"[Keybinds] Grid scrolled to the selected key field: {scroll.verticalNormalizedPosition:0.##}"); // Development Debug Log
    }

    // Rewired actions of the menus (RewiredConstsEnum.Action): the D-pad as buttons, the axes (D-pad, stick).
    private const int MenuHorizontal = 9;
    private const int MenuVertical = 10;
    private const int MenuUp = 25;
    private const int MenuDown = 26;
    private const int MenuRight = 27;
    private const int MenuLeft = 28;

    // Rewired action of the game going back in its menus (B on a controller, read by ControllerManager).
    private const int BackAction = 12;

    // Frame the last window over Remap Controls closed on.
    private static int _windowClosedFrame = -10;

    // Last frame a window was open over Remap Controls or a button awaited.
    private static int _busyFrame = -10;

    /// <summary>
    ///     Order of the actions in Remap Controls: Rewired lists them in the order of their ids (the order the keybinds were
    ///     added in), which cannot change (the mappings are saved by action id). Each list showing BOR keybinds lists its
    ///     actions one by one instead: the game actions first (in their order), then the general keys of the mod (by
    ///     name), then the keys of the modifiers, then those of the roles, by modifier or role name (the keys of each one
    ///     together, in their order); all in alphabetical order of the mod language (<see cref="BorKeybindRules.Section"/>).
    ///     Done before Rewired creates the rows (<see cref="InitializePrefix"/>), and again at each opening for a menu not
    ///     initialized yet.
    /// </summary>
    private static void SortActions(ControlMapper mapper)
    {
        var sets = mapper._mappingSets;
        if (sets == null) return;

        var keybinds = Keybinds();
        foreach (var set in sets)
        {
            if (set == null || set._actionCategoryIds == null || set._actionCategoryIds.Length == 0) continue;

            var ids = new List<int>();
            foreach (var categoryId in set._actionCategoryIds)
            {
                var actions = new Il2CppSystem.Collections.Generic.List<InputAction>(ReInput.mapping.UserAssignableActionsInCategory(categoryId, true)).ToArray();
                ids.AddRange(actions.Select(x => x.id));
            }

            if (!ids.Any(keybinds.ContainsKey)) continue;

            var mod = ids.Where(keybinds.ContainsKey).ToList();
            var sorted = ids.Where(x => !keybinds.ContainsKey(x))
                .Concat(mod
                    .OrderBy(x => BorKeybindRules.Section(keybinds[x]))
                    .ThenBy(x => BorKeybindRules.GroupName(keybinds[x]), StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(x => BorKeybindRules.Section(keybinds[x]) == 0 ? keybinds[x].NameKey.Translate() : string.Empty, StringComparer.CurrentCultureIgnoreCase)
                    .ThenBy(ids.IndexOf))
                .ToArray();
            set._actionListMode = ControlMapper.MappingSet.ActionListMode.Action;
            set._actionIds = sorted;
            set._actionIdsReadOnly = null;
            Info($"[Keybinds] Remap Controls list of map category {set._mapCategoryId}: {sorted.Length} actions; mod keys: " + // Development Debug Log
                 string.Join(", ", sorted.Where(keybinds.ContainsKey).Select(x => keybinds[x].Id)));
        }
    }

    // The keybinds of the mod, by Rewired action id.
    private static Dictionary<int, BorKeybind> Keybinds()
    {
        return BorKeybindRules.RoleKeybinds.Where(x => x.RewiredInputAction != null).ToDictionary(x => x.RewiredInputAction!.id);
    }

    /// <summary>
    ///     Action names of Remap Controls: the keys of the mod with their role or modifier (<see cref="BorKeybindRules.DisplayName"/>;
    ///     written here, by action id: the name given to the action of MiraAPI does not reach the action Rewired reads
    ///     with Among Us 2026.12.1), the others with spaces instead of "_".
    /// </summary>
    [HarmonyPatch(typeof(LanguageData), nameof(LanguageData.GetActionName), typeof(int))]
    [HarmonyPostfix]
    public static void ActionNamePostfix(int actionId, ref string __result)
    {
        __result = ActionName(actionId, __result);
    }

    [HarmonyPatch(typeof(LanguageData), nameof(LanguageData.GetActionName), typeof(int), typeof(AxisRange))]
    [HarmonyPostfix]
    public static void AxisActionNamePostfix(int actionId, ref string __result)
    {
        __result = ActionName(actionId, __result);
    }

    private static string ActionName(int actionId, string? name)
    {
        var keybind = BorKeybindRules.RoleKeybinds.FirstOrDefault(x => x.RewiredInputAction?.id == actionId);
        return keybind != null ? BorKeybindRules.DisplayName(keybind) : name?.Replace('_', ' ') ?? string.Empty;
    }

    /// <summary>
    ///     A controller button chosen in Remap Controls: Rewired only opens its conflict window when its own check finds a
    ///     conflict, and it finds none between the keys of the mod on a controller (a key for every player put on the button
    ///     of the role abilities went in without a word). When the button is taken by an action that
    ///     <see cref="BorKeybindRules"/> forbids to share it with, the conflict window opens (same polling as Rewired, which
    ///     reads the button pressed this frame; otherwise Rewired goes on as usual).
    /// </summary>
    [HarmonyPrefix]
    [HarmonyPatch("OnJoystickElementAssignmentPollingWindowUpdate")]
    public static bool JoystickPollingPrefix(ControlMapper __instance, int windowId)
    {
        var player = __instance.currentPlayer;
        var mapping = __instance.pendingInputMapping;
        if (player == null || windowId < 0 || mapping?.map == null || player.controllers.joystickCount == 0 || __instance.currentJoystick == null) return true;

        var window = __instance.windowManager.GetWindow(windowId);
        if (window == null || window.timer.finished) return true;

        var polling = ReInput.controllers.polling.PollControllerForFirstElementDown(ControllerType.Joystick, __instance.currentJoystick.id);
        if (!polling.success || !__instance.IsAllowedAssignment(mapping, polling)) return true;

        var assignment = mapping.ToElementAssignment(polling);
        var actionId = mapping.fieldInfo.actionId;
        var conflicting = FindActionsOnSameInput(player, mapping, assignment, actionId).Where(other => BorKeybindRules.Conflicts(actionId, other)).ToList();
        if (conflicting.Count == 0) return true;

        Info($"[Keybinds] Controller button for action {actionId} taken by [{string.Join(", ", conflicting)}]: conflict window"); // Development Debug Log
        // The name of the button in the window is read from the polling of the mapping (Rewired sets it the same way).
        mapping.pollingInfo = polling;
        Info($"[Keybinds] Conflict window data: menu {(bool)ControlMapper.current}, polled controller {polling.controller != null}, mapping controller {mapping.pollingInfo.controller != null}"); // Development Debug Log
        __instance.InputPollingStopped();
        try
        {
            __instance.ShowElementAssignmentConflictWindow(assignment, false);
        }
        catch (Exception e)
        {
            // Never left on the polling window (it would poll the same button each frame, then stay stuck).
            Warning($"[Keybinds] Conflict window failed, key not changed: {e.Message}");
            __instance.CloseWindow(windowId);
        }

        return false;
    }

    [HarmonyPostfix]
    [HarmonyPatch("HasElementAssignmentConflicts")]
    public static void HasElementAssignmentConflictsPostfix(Player player, ControlMapper.InputMapping mapping, ElementAssignment assignment, ref bool __result)
    {
        if (!__result || player == null || mapping?.map == null) return;

        var actionId = mapping.fieldInfo.actionId;
        var others = FindActionsOnSameInput(player, mapping, assignment, actionId);
        Info($"[Keybinds] Conflict check for action {actionId} ({mapping.controllerType}, key {assignment.keyboardKey}): other actions [{string.Join(", ", others)}], conflict kept {!(others.Count > 0 && others.All(other => !BorKeybindRules.Conflicts(actionId, other)))}");

        // Only when every action found allows the sharing: otherwise (or if Rewired found the conflict elsewhere),
        // its conflict window stays.
        if (others.Count > 0 && others.All(other => !BorKeybindRules.Conflicts(actionId, other)))
            __result = false;
    }

    /// <summary>
    ///     The conflict window of Rewired (HasElementAssignmentConflicts is inlined in the game, its postfix above never
    ///     runs): when every action already on the key or button allows the sharing, the key is added without the window,
    ///     the other actions keeping it.
    /// </summary>
    [HarmonyPrefix]
    [HarmonyPatch("ShowElementAssignmentConflictWindow")]
    public static bool ShowElementAssignmentConflictWindowPrefix(ControlMapper __instance, ElementAssignment assignment)
    {
        var mapping = __instance.pendingInputMapping;
        var player = __instance.currentPlayer;
        if (player == null || mapping?.map == null) return true;

        var actionId = mapping.fieldInfo.actionId;
        var others = FindActionsOnSameInput(player, mapping, assignment, actionId);
        var shared = others.Count > 0 && others.All(other => !BorKeybindRules.Conflicts(actionId, other));
        Info($"[Keybinds] Conflict window for action {actionId} ({mapping.controllerType}, key {assignment.keyboardKey}): other actions [{string.Join(", ", others)}], shared {shared}");
        if (!shared) return true;

        mapping.map.ReplaceOrCreateElementMap(assignment);
        __instance.CloseTopWindow();
        return false;
    }

    /// <summary>
    ///     "Replace" in the conflict window: Rewired would take the key or button from every action on it. When some of
    ///     them may share it (<see cref="BorKeybindRules"/>), only the conflicting ones lose it. The conflicting ones are
    ///     taken off here in every case: on a controller, Rewired does not see them (it would leave them). The swap is left
    ///     to Rewired.
    /// </summary>
    [HarmonyPrefix]
    [HarmonyPatch("OnElementAssignmentConflictReplaceConfirmed")]
    public static bool ReplaceConfirmedPrefix(ControlMapper __instance, int windowId, ControlMapper.InputMapping mapping, ElementAssignment assignment, bool allowSwap)
    {
        var player = __instance.currentPlayer;
        if (allowSwap || player == null || mapping?.map == null) return true;

        var actionId = mapping.fieldInfo.actionId;
        var onInput = FindElementMapsOnSameInput(player, mapping, assignment, actionId);
        var conflicting = onInput.Where(x => BorKeybindRules.Conflicts(actionId, x.ElementMap.actionId)).ToList();
        Info($"[Keybinds] Replace for action {actionId}: {onInput.Count} other bindings on the input, {conflicting.Count} removed " +
             $"(actions [{string.Join(", ", conflicting.Select(x => x.ElementMap.actionId))}])");
        foreach (var (map, elementMap) in conflicting)
        {
            map.DeleteElementMap(elementMap.id);
        }

        // All of them conflicting: Rewired goes on (the conflicts it sees elsewhere, then the new key).
        if (conflicting.Count == onInput.Count) return true;

        mapping.map.ReplaceOrCreateElementMap(assignment);
        __instance.CloseWindow(windowId);
        return false;
    }

    private static List<int> FindActionsOnSameInput(Player player, ControlMapper.InputMapping mapping, ElementAssignment assignment, int actionId)
    {
        return FindElementMapsOnSameInput(player, mapping, assignment, actionId).Select(x => x.ElementMap.actionId).Distinct().ToList();
    }

    // The bindings of other actions on the same key or button, in the same category.
    private static List<(ControllerMap Map, ActionElementMap ElementMap)> FindElementMapsOnSameInput(Player player, ControlMapper.InputMapping mapping,
        ElementAssignment assignment, int actionId)
    {
        var found = new List<(ControllerMap, ActionElementMap)>();
        var maps = new Il2CppSystem.Collections.Generic.List<ControllerMap>(
            player.controllers.maps.GetMaps(mapping.controllerType, mapping.controllerId)
                .Cast<Il2CppSystem.Collections.Generic.IEnumerable<ControllerMap>>()).ToArray();
        foreach (var map in maps)
        {
            if (map.categoryId != mapping.map.categoryId) continue;

            foreach (var elementMap in map.GetElementMaps())
            {
                if (elementMap.id == assignment.elementMapId || elementMap.actionId == actionId) continue;

                var sameInput = mapping.controllerType == ControllerType.Keyboard
                    ? elementMap.keyCode == assignment.keyboardKey && elementMap.modifierKeyFlags == assignment.modifierKeyFlags
                    : elementMap.elementIdentifierId == assignment.elementIdentifierId;
                if (sameInput)
                    found.Add((map, elementMap));
            }
        }

        return found;
    }
}
