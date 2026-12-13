using BetterOtherRoles.Patches.Misc;
using HarmonyLib;
using MiraAPI.Hud;
using MiraAPI.Keybinds;
using Rewired;
using UnityEngine;
using MiraHudPatches = MiraAPI.Patches.Roles.HudManagerPatches;

namespace BetterOtherRoles.Keybinds;

/// <summary>
///     Keys of the interface, remappable in Remap Controls: chat (LB / T), task list (D-pad left / Y), tab of the role
///     (D-pad right / H), role guide (View / F1), with their icons on the buttons of the HUD; the Debug button shows the
///     key of the Debug menu. The keyboard keys are not read while typing in a text box. The D-pad does not move the player (<see cref="RemoveDefaultGameMappings"/>).
///     MiraAPI puts the mod keys in the gameplay category of Rewired, which the menus and the meetings may turn off: the
///     button mapped to each key is read on the controller itself (<see cref="GetButtonDown"/>). The game actions they
///     replace are turned off: the chat button of the game (RB), ToggleTasks (LB) and TogglePlayerList (View, the guide in
///     a game).
/// </summary>
[HarmonyPatch]
public static class BorPadKeys
{
    // The controller elements of a key are looked for again this often (the player may remap them).
    private const float MappingRefresh = 1f;

    // A trigger (axis) counts as pressed from this value.
    private const float AxisPressed = 0.5f;

    // The icons of the HUD buttons are checked this often.
    private const float GlyphRefresh = 1f;

    private static readonly Dictionary<int, List<(int Joystick, int Element, bool Axis)>> Mappings = [];
    private static readonly Dictionary<int, bool> AxisDown = [];
    private static readonly Dictionary<int, (int Frame, bool Down)> Results = [];
    private static float _mappingsTime = -MappingRefresh;
    private static float _glyphsTime = -GlyphRefresh;

    // Keyboard elements: no joystick.
    private const int KeyboardSource = -1;

    // The text box being typed in, if any (its keys are letters for it, not keys of the mod).
    private static TextBoxTMP? _typingBox;

    /// <summary>
    ///     Gets whether a text box is being typed in (chat, search of the role guide...).
    /// </summary>
    public static bool IsTyping => _typingBox && _typingBox!.hasFocus && _typingBox.isActiveAndEnabled;

    [HarmonyPatch(typeof(TextBoxTMP), nameof(TextBoxTMP.GiveFocus))]
    [HarmonyPostfix]
    public static void GiveFocusPostfix(TextBoxTMP __instance)
    {
        if (__instance.hasFocus)
            _typingBox = __instance;
    }

    [HarmonyPatch(typeof(TextBoxTMP), nameof(TextBoxTMP.LoseFocus))]
    [HarmonyPostfix]
    public static void LoseFocusPostfix(TextBoxTMP __instance)
    {
        if (_typingBox == __instance && !__instance.hasFocus)
            _typingBox = null;
    }

    /// <summary>
    ///     Gets whether the controller button or the keyboard key mapped to a key was pressed this frame, whatever the
    ///     Rewired categories on; the keyboard not while typing in a text box.
    /// </summary>
    /// <param name="keybind">The key.</param>
    /// <returns>Whether it was pressed this frame.</returns>
    public static bool GetButtonDown(MiraKeybind keybind)
    {
        var action = keybind.RewiredInputAction;
        if (action == null) return false;

        if (Results.TryGetValue(action.id, out var result) && result.Frame == Time.frameCount) return result.Down;

        if (Time.unscaledTime >= _mappingsTime + MappingRefresh)
        {
            _mappingsTime = Time.unscaledTime;
            Mappings.Clear();
        }

        if (!Mappings.TryGetValue(action.id, out var elements))
        {
            elements = FindElements(action.id);
            Mappings[action.id] = elements;
        }

        var player = ReInput.players.GetPlayer(0);
        var down = false;
        var held = false;
        var typing = IsTyping;
        foreach (var (joystick, element, axis) in elements)
        {
            if (joystick == KeyboardSource)
            {
                if (!typing && Input.GetKeyDown((KeyCode)element))
                {
                    Info($"[PadKeys] Keyboard key {(KeyCode)element} of {keybind.Id} pressed"); // Development Debug Log
                    down = true;
                }

                continue;
            }

            if (joystick >= player.controllers.joystickCount) continue;

            var controller = player.controllers.Joysticks[joystick];
            if (axis)
                held |= controller.GetAxisRawById(element) >= AxisPressed;
            else
                down |= controller.GetButtonDownById(element);
        }

        // A trigger: pressed when it goes past the threshold.
        if (held && !AxisDown.GetValueOrDefault(action.id)) down = true;
        AxisDown[action.id] = held;

        Results[action.id] = (Time.frameCount, down);
        return down;
    }

    // The controller elements mapped to an action, in every map of every controller of the player; the keyboard keys
    // (with no modifier key) as their Unity key code.
    private static List<(int Joystick, int Element, bool Axis)> FindElements(int actionId)
    {
        var elements = new List<(int Joystick, int Element, bool Axis)>();
        var player = ReInput.players.GetPlayer(0);
        var keyboardMaps = new Il2CppSystem.Collections.Generic.List<ControllerMap>(
            player.controllers.maps.GetMaps(ControllerType.Keyboard, 0).Cast<Il2CppSystem.Collections.Generic.IEnumerable<ControllerMap>>()).ToArray();
        foreach (var map in keyboardMaps)
        {
            foreach (var element in map.GetElementMaps())
            {
                if (element.enabled && element.actionId == actionId && element.keyboardKeyCode != KeyboardKeyCode.None && element.modifierKeyFlags == ModifierKeyFlags.None)
                    elements.Add((KeyboardSource, (int)element.keyboardKeyCode, false));
            }
        }

        for (var i = 0; i < player.controllers.joystickCount; i++)
        {
            var maps = new Il2CppSystem.Collections.Generic.List<ControllerMap>(
                player.controllers.maps.GetMaps(player.controllers.Joysticks[i]).Cast<Il2CppSystem.Collections.Generic.IEnumerable<ControllerMap>>()).ToArray();
            foreach (var map in maps)
            {
                foreach (var element in map.GetElementMaps())
                {
                    if (element.enabled && element.actionId == actionId)
                        elements.Add((i, element.elementIdentifierId, element.elementType == ControllerElementType.Axis));
                }
            }
        }

        return elements;
    }

    private static bool GuideOpen => MatchInfoGuide.Instance && MatchInfoGuide.Instance.IsActive;

    // After MiraAPI: it shows the keys of its buttons again each frame (ShowButtonGlyphs hides them with a controller).
    [HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
    [HarmonyPostfix]
    [HarmonyAfter("mira.api")]
    public static void HudUpdatePostfix(HudManager __instance)
    {
        var refresh = Time.unscaledTime >= _glyphsTime + GlyphRefresh;
        if (refresh)
        {
            _glyphsTime = Time.unscaledTime;
            CompleteKeyboard();
        }

        // The icons and the controller defaults: with a controller only.
        if (ReInput.players.GetPlayer(0).controllers.joystickCount > 0)
        {
            if (refresh)
            {
                AddMissingDefaults();
                UpdateGlyphs(__instance);
            }

            ShowButtonGlyphs(__instance, refresh);
            if (refresh)
            {
                ResizeGlyphs(__instance);
                ArrangeTopGlyphs(__instance);
            }

            HideGlyphsDuringIntro(__instance);
            ResizeChatGlyphs(__instance);
        }

        if (__instance.GameMenu && __instance.GameMenu.IsOpen) return;

        // The Debug menu open: the gameplay category may be off, MiraAPI then misses the key that closes it.
        if (Modules.Debug.BorPhoneMenu.Current != null && GetButtonDown(BorKeybinds.DebugMenu))
            Modules.Debug.BorDebugMenu.Toggle();

        var chat = __instance.Chat;
        if (GetButtonDown(BorKeybinds.Chat) && chat && chat.chatButton && chat.chatButton.gameObject.activeInHierarchy && !GuideOpen)
        {
            Info("[PadKeys] Chat key: chat toggled"); // Development Debug Log
            chat.Toggle();
        }

        if (GetButtonDown(BorKeybinds.Guide) && MatchInfoGuide.Instance && ShipStatus.Instance && ShipStatus.Instance.CosmeticsCache.initialized)
        {
            Info("[PadKeys] Guide key: guide toggled"); // Development Debug Log
            MatchInfoGuide.Instance.ToggleActive();
        }

        if (GuideOpen || (chat && chat.IsOpenOrOpening)) return;

        if (GetButtonDown(BorKeybinds.TaskList) && __instance.TaskPanel && __instance.TaskPanel.gameObject.activeInHierarchy)
        {
            Info("[PadKeys] Task list key: task list toggled"); // Development Debug Log
            __instance.TaskPanel.ToggleOpen();
        }

        var roleTab = MiraHudPatches.RoleTab;
        if (GetButtonDown(BorKeybinds.RoleTab) && roleTab && roleTab!.gameObject.activeInHierarchy)
        {
            Info("[PadKeys] Role tab key: role tab toggled"); // Development Debug Log
            roleTab.ToggleOpen();
        }
    }

    // The icons of the HUD buttons show the keys of the mod; the controller behaviours of the game on these buttons
    // (which pressed them with their own action) are turned off.
    private static void UpdateGlyphs(HudManager hud)
    {
        if (hud.Chat && hud.Chat.chatButton)
            Retarget(hud.Chat.chatButton.transform, BorKeybinds.Chat);
        if (hud.TaskPanel)
            Retarget(hud.TaskPanel.transform, BorKeybinds.TaskList);

        // MiraAPI clones the task list for the tab of the role: the game only turns on the icon of the original, so the
        // icon of the copy follows it.
        var roleTab = MiraHudPatches.RoleTab;
        if (roleTab)
        {
            var shown = hud.TaskPanel && hud.TaskPanel.GetComponentInChildren<ActionMapGlyphDisplay>(false);
            foreach (var glyph in roleTab!.GetComponentsInChildren<ActionMapGlyphDisplay>(true))
            {
                if (glyph.gameObject.activeSelf != shown)
                    glyph.gameObject.SetActive(shown);
            }

            Retarget(roleTab.transform, BorKeybinds.RoleTab);
        }

        // The Debug and zoom buttons (copies of the guide button) are placed under the guide button: each one keeps its
        // own icon.
        var debug = TestModePatches.DebugButton;
        var zoom = Modules.Display.BorZoom.Button;
        if (hud.MatchInfoButton)
            Retarget(hud.MatchInfoButton.transform, BorKeybinds.Guide, debug ? debug!.transform : null, zoom ? zoom!.transform : null);
        if (debug)
            Retarget(debug!.transform, BorKeybinds.DebugMenu);
        if (zoom)
            Retarget(zoom!.transform, BorKeybinds.Zoom);
    }

    /// <summary>
    ///     The buttons of MiraAPI (copies of the ability button of the game) show their controller button as a text in
    ///     a keyboard key ("X"), MiraAPI taking the picture off the controller icon of the copy. With a controller, the
    ///     icon of the game is shown instead, as on the buttons of the game: its picture is given back, with the action of
    ///     the key of the button, and the key of MiraAPI is hidden (each frame: MiraAPI shows it again when the input
    ///     changes). The icon draws itself only with a controller.
    /// </summary>
    private static void ShowButtonGlyphs(HudManager hud, bool refresh)
    {
        var pad = ActiveInputManager.currentControlType == ActiveInputManager.InputType.Joystick;
        var model = hud.AbilityButton && hud.AbilityButton.glyph ? hud.AbilityButton.glyph.GetComponent<SpriteRenderer>() : null;
        foreach (var button in CustomButtonManager.Buttons)
        {
            var actionButton = button.Button;
            var action = button.Keybind?.RewiredInputAction;
            if (!actionButton || action == null) continue;

            if (pad && button.KeybindIcon && button.KeybindIcon!.activeSelf)
                button.KeybindIcon.SetActive(false);

            var glyph = actionButton!.glyph;
            if (!glyph) continue;

            if (!glyph.spriteRenderer)
            {
                // Destroyed by MiraAPI at the end of the frame of the copy: until then, the old picture is still there.
                if (glyph.GetComponent<SpriteRenderer>() || !model) continue;

                var renderer = glyph.gameObject.AddComponent<SpriteRenderer>();
                renderer.sortingLayerID = model!.sortingLayerID;
                renderer.sortingOrder = model.sortingOrder;
                renderer.sharedMaterial = model.sharedMaterial;
                glyph.spriteRenderer = renderer;
                Info($"[PadKeys] Controller icon given back to the button {actionButton.name} (action {action.id})"); // Development Debug Log
                refresh = true;
            }

            if ((int)glyph.actionToDisplayMappedGlyphFor != action.id)
            {
                glyph.actionToDisplayMappedGlyphFor = (RewiredConstsEnum.Action)action.id;
                refresh = true;
            }

            // Again from time to time: the key may have been remapped (the game only redraws it when the input changes).
            if (refresh)
                glyph.UpdateGlyphDisplay();
        }
    }

    // Icons hidden from the start of the game (end of the countdown, the map still loading) to the end of the intro:
    // they are in front of its black screen (the HUD buttons are behind it).
    private static readonly List<SpriteRenderer> IntroHidden = [];

    // The game started, its intro not shown yet.
    private static bool _introComing;

    private static void HideGlyphsDuringIntro(HudManager hud)
    {
        var started = AmongUsClient.Instance && AmongUsClient.Instance.GameState == InnerNet.InnerNetClient.GameStates.Started;
        if (started && !ShipStatus.Instance)
            _introComing = true;
        if (!started || hud.IsIntroDisplayed)
            _introComing = false;

        if (hud.IsIntroDisplayed || _introComing)
        {
            foreach (var glyph in hud.GetComponentsInChildren<ActionMapGlyphDisplay>(false))
            {
                var renderer = glyph.GetComponent<SpriteRenderer>();
                if (!renderer || !renderer.enabled) continue;

                renderer.enabled = false;
                IntroHidden.Add(renderer);
            }

            return;
        }

        if (IntroHidden.Count == 0) return;

        Info($"[PadKeys] Intro over: {IntroHidden.Count} controller icons shown again"); // Development Debug Log
        foreach (var renderer in IntroHidden)
        {
            if (renderer)
                renderer.enabled = true;
        }

        IntroHidden.Clear();
    }

    /// <summary>
    ///     The controller icons of the HUD in one size: those of the action buttons (Use, Report, Vent, Kill, the buttons
    ///     of the roles) and of the tabs are much smaller than those of the buttons at the top (chat, map), and hard to
    ///     see. Every icon smaller than the one of the chat button is given its size (same scale in the world). The icons
    ///     of the chat window (shown while it is open) keep theirs.
    /// </summary>
    private static void ResizeGlyphs(HudManager hud)
    {
        var chat = hud.Chat && hud.Chat.chatButton ? hud.Chat.chatButton.GetComponentInChildren<ActionMapGlyphDisplay>(true) : null;
        var model = chat ? chat!.GetComponent<SpriteRenderer>() : null;
        if (!model) return;

        var size = model!.transform.lossyScale;
        var chatWindow = hud.Chat ? hud.Chat.transform : null;
        var chatButton = hud.Chat.chatButton.transform;
        foreach (var glyph in hud.GetComponentsInChildren<ActionMapGlyphDisplay>(true))
        {
            var renderer = glyph.GetComponent<SpriteRenderer>();
            var parent = glyph.transform.parent;
            if (!renderer || !parent) continue;
            if (chatWindow && glyph.transform.IsChildOf(chatWindow!) && !glyph.transform.IsChildOf(chatButton)) continue;

            var scale = glyph.transform.lossyScale;
            if (Mathf.Abs(scale.y) >= Mathf.Abs(size.y) - 0.001f) continue;

            var parentScale = parent!.lossyScale;
            if (Mathf.Approximately(parentScale.x, 0f) || Mathf.Approximately(parentScale.y, 0f)) continue;

            glyph.transform.localScale = new Vector3(size.x / parentScale.x, size.y / parentScale.y, glyph.transform.localScale.z);
            Info($"[PadKeys] Controller icon of {parent.name} resized: {scale.y:0.###} -> {size.y:0.###}"); // Development Debug Log
        }
    }

    // The icons of the chat window, this much higher than the one of the chat button (as high, they looked small).
    private const float ChatGlyphScale = 1.25f;

    // Icons of the chat window already resized.
    private static readonly HashSet<int> ChatGlyphsResized = [];

    /// <summary>
    ///     The icons of the chat window as high on the screen as the one of the chat button (their pictures are not of the
    ///     same size: the same scale made them huge), once each, as soon as the window is open: not while it opens (it
    ///     grows, the icons would be measured too small).
    /// </summary>
    private static void ResizeChatGlyphs(HudManager hud)
    {
        var chat = hud.Chat;
        if (!chat || !chat.chatButton || !chat.IsOpenOrOpening || chat.IsAnimating) return;

        var chatGlyph = chat.chatButton.GetComponentInChildren<ActionMapGlyphDisplay>(true);
        var model = chatGlyph ? chatGlyph!.GetComponent<SpriteRenderer>() : null;
        if (!model || !model!.sprite) return;

        var target = model.bounds.size.y * ChatGlyphScale;
        foreach (var glyph in chat.GetComponentsInChildren<ActionMapGlyphDisplay>(false))
        {
            var renderer = glyph.GetComponent<SpriteRenderer>();
            if (!renderer || !renderer!.sprite || glyph.transform.IsChildOf(chat.chatButton.transform) || ChatGlyphsResized.Contains(glyph.GetInstanceID())) continue;

            var height = renderer.bounds.size.y;
            if (height < 0.001f) continue;

            ChatGlyphsResized.Add(glyph.GetInstanceID());
            if (height >= target - 0.005f) continue;

            glyph.transform.localScale *= target / height;
            Info($"[PadKeys] Controller icon of the chat window {glyph.transform.parent?.name} resized: {height:0.###} -> {target:0.###} high"); // Development Debug Log
        }
    }

    /// <summary>
    ///     The controller icons of the buttons at the top: the one of the chat button (lower than the others) is put as far
    ///     under its button as theirs, those of the top right group (chat, menu, friends) are given the size of the one of
    ///     the chat button, and all of them are drawn over the pictures of these buttons (the icon of the friends list,
    ///     far behind, was hidden by the frame of the gear).
    /// </summary>
    private static void ArrangeTopGlyphs(HudManager hud)
    {
        var chatButton = hud.Chat ? hud.Chat.chatButton : null;
        var chatGlyph = chatButton ? chatButton!.GetComponentInChildren<ActionMapGlyphDisplay>(true) : null;
        if (!chatGlyph) return;

        var group = chatButton!.transform.parent;
        var roots = new List<Transform> { group ? group! : chatButton.transform };
        if (group)
        {
            SameSize(group!, chatGlyph!.transform);
            PlaceLikeMenu(hud, group!, chatGlyph.transform);
        }
        if (hud.SettingsButton && !hud.SettingsButton.transform.IsChildOf(roots[0]))
            roots.Add(hud.SettingsButton.transform);
        if (hud.MapButton)
            roots.Add(hud.MapButton.transform);
        if (hud.MatchInfoButton)
            roots.Add(hud.MatchInfoButton.transform);
        if (TestModePatches.DebugButton)
            roots.Add(TestModePatches.DebugButton!.transform);

        // The chat button is lower than the others, its icon the same height as theirs: it is put as far under its button.
        var guideGlyph = hud.MatchInfoButton ? hud.MatchInfoButton.GetComponentInChildren<ActionMapGlyphDisplay>(true) : null;
        if (guideGlyph)
        {
            var y = chatButton.transform.position.y + (guideGlyph!.transform.position.y - hud.MatchInfoButton.transform.position.y);
            var position = chatGlyph!.transform.position;
            if (Mathf.Abs(position.y - y) > 0.001f)
            {
                chatGlyph.transform.position = new Vector3(position.x, y, position.z);
                Info($"[PadKeys] Chat icon moved as far under its button as the guide icon: {position.y:0.###} -> {y:0.###}"); // Development Debug Log
            }
        }

        // The highest picture of these buttons (layer, then order), icons left out.
        SpriteRenderer? top = null;
        var glyphs = new List<SpriteRenderer>();
        foreach (var root in roots)
        {
            foreach (var renderer in root.GetComponentsInChildren<SpriteRenderer>(true))
            {
                if (renderer.GetComponent<ActionMapGlyphDisplay>())
                {
                    glyphs.Add(renderer);
                    continue;
                }

                if (!top || Above(renderer, top!))
                    top = renderer;
            }
        }

        DumpTopGlyphs(hud, glyphs); // Development Debug Log

        if (!top) return;

        foreach (var glyph in glyphs)
        {
            if (glyph.sortingLayerID == top!.sortingLayerID && glyph.sortingOrder > top.sortingOrder) continue;

            glyph.sortingLayerID = top!.sortingLayerID;
            glyph.sortingOrder = top.sortingOrder + 1;
            Info($"[PadKeys] Controller icon of {glyph.transform.parent?.name} drawn over the buttons at the top (order {glyph.sortingOrder})"); // Development Debug Log
        }
    }

    private static readonly HashSet<int> DumpedGlyphs = []; // Development Debug Log

    // Development Debug Log: places of the icons at the top once shown, and of every picture of the HUD over them.
    private static void DumpTopGlyphs(HudManager hud, List<SpriteRenderer> glyphs)
    {
        SpriteRenderer[]? all = null;
        foreach (var glyph in glyphs)
        {
            if (!glyph.gameObject.activeInHierarchy || !glyph.enabled || !glyph.sprite || !DumpedGlyphs.Add(glyph.GetInstanceID())) continue;

            all ??= hud.GetComponentsInChildren<SpriteRenderer>(false);
            var b = glyph.bounds;
            var parent = glyph.transform.parent;
            Info($"[PadKeys] Top icon {parent?.name}/{glyph.name} ({glyph.sprite.name}): pos {glyph.transform.position}, bounds {b.min}-{b.max}, button pos {parent?.position}, layer {SortingLayer.IDToName(glyph.sortingLayerID)}/{glyph.sortingOrder}, queue {(glyph.sharedMaterial ? glyph.sharedMaterial.renderQueue : -1)}");

            foreach (var other in all)
            {
                if (other == glyph || !other.enabled || !other.sprite) continue;

                var o = other.bounds;
                if (o.max.x < b.min.x || o.min.x > b.max.x || o.max.y < b.min.y || o.min.y > b.max.y) continue;

                Info($"[PadKeys]    over it: {other.transform.parent?.name}/{other.name} ({other.sprite.name}), pos {other.transform.position}, bounds {other.bounds.min}-{other.bounds.max}, layer {SortingLayer.IDToName(other.sortingLayerID)}/{other.sortingOrder}, mask {other.maskInteraction}, queue {(other.sharedMaterial ? other.sharedMaterial.renderQueue : -1)}");
            }
        }
    }

    // Every icon under the root is given the scale in the world of the model.
    private static void SameSize(Transform root, Transform model)
    {
        var size = model.lossyScale;
        foreach (var glyph in root.GetComponentsInChildren<ActionMapGlyphDisplay>(true))
        {
            var parent = glyph.transform.parent;
            if (glyph.transform == model || !parent) continue;

            var scale = glyph.transform.lossyScale;
            if (Mathf.Abs(scale.x - size.x) < 0.001f && Mathf.Abs(scale.y - size.y) < 0.001f) continue;

            var parentScale = parent!.lossyScale;
            if (Mathf.Approximately(parentScale.x, 0f) || Mathf.Approximately(parentScale.y, 0f)) continue;

            glyph.transform.localScale = new Vector3(size.x / parentScale.x, size.y / parentScale.y, glyph.transform.localScale.z);
            Info($"[PadKeys] Controller icon of {parent.name} given the size of the chat icon: {scale.y:0.###} -> {size.y:0.###}"); // Development Debug Log
        }
    }

    // The other icons of the group (friends list) are put as far left of their button as the one of the menu, the
    // smaller size having left them too far left.
    private static void PlaceLikeMenu(HudManager hud, Transform group, Transform chatGlyph)
    {
        if (!hud.SettingsButton) return;

        var menuGlyph = hud.SettingsButton.GetComponentInChildren<ActionMapGlyphDisplay>(true);
        if (!menuGlyph) return;

        var offset = menuGlyph!.transform.position.x - hud.SettingsButton.transform.position.x;
        foreach (var glyph in group.GetComponentsInChildren<ActionMapGlyphDisplay>(true))
        {
            var button = glyph.transform.parent;
            if (glyph == menuGlyph || glyph.transform == chatGlyph || !button || button == group) continue;

            var x = button!.position.x + offset;
            var position = glyph.transform.position;
            if (Mathf.Abs(position.x - x) < 0.001f) continue;

            glyph.transform.position = new Vector3(x, position.y, position.z);
            Info($"[PadKeys] Controller icon of {button.name} moved as far left of its button as the menu icon: {position.x:0.###} -> {x:0.###}"); // Development Debug Log
        }
    }

    private static bool Above(Renderer a, Renderer b)
    {
        var layerA = SortingLayer.GetLayerValueFromID(a.sortingLayerID);
        var layerB = SortingLayer.GetLayerValueFromID(b.sortingLayerID);
        if (layerA != layerB) return layerA > layerB;

        return a.sortingOrder > b.sortingOrder;
    }

    private static void Retarget(Transform root, MiraKeybind keybind, Transform? skip = null, Transform? skip2 = null)
    {
        var action = keybind.RewiredInputAction;
        if (action == null) return;

        bool Skipped(Transform x) => (skip && x.IsChildOf(skip)) || (skip2 && x.IsChildOf(skip2));

        foreach (var behaviour in root.GetComponentsInChildren<ControllerButtonBehavior>(true))
        {
            if (behaviour.enabled && !Skipped(behaviour.transform))
                behaviour.enabled = false;
        }

        foreach (var glyph in root.GetComponentsInChildren<ActionMapGlyphDisplay>(true))
        {
            if (Skipped(glyph.transform)) continue;

            if ((int)glyph.actionToDisplayMappedGlyphFor != action.id)
            {
                Info($"[PadKeys] Icon of {root.name}: action {glyph.actionToDisplayMappedGlyphFor} -> {keybind.Id}"); // Development Debug Log
                glyph.actionToDisplayMappedGlyphFor = (RewiredConstsEnum.Action)action.id;
            }

            // Again each time: the key may have been remapped since (the game only redraws it when the input changes).
            glyph.UpdateGlyphDisplay();

            // The copy of the task list made by MiraAPI for the tab of the role may have its icon drawing turned off.
            var renderer = glyph.GetComponent<SpriteRenderer>();
            if (renderer && renderer!.sprite && !renderer.enabled)
                renderer.enabled = true;
            if (keybind == BorKeybinds.RoleTab) // Development Debug Log
                Info($"[PadKeys] Role tab icon: active {glyph.gameObject.activeInHierarchy} (self {glyph.gameObject.activeSelf}), drawn {renderer && renderer!.enabled}, sprite {(renderer && renderer!.sprite ? renderer.sprite.name : "none")}, at {glyph.transform.position}, scale {glyph.transform.lossyScale}, parent {glyph.transform.parent?.name}");
        }
    }

    // Keys of the mod and joysticks already completed this launch (by joystick id).
    private static readonly HashSet<int> CompletedJoysticks = [];

    /// <summary>
    ///     The default controller buttons of the keys of the interface, added when the saved mappings of the player have
    ///     none: Rewired only adds the default of a new action on a free button (RB was taken by the chat of the game,
    ///     ButtonChat, which the mod no longer uses), and never to an action that existed before (the Debug menu had no
    ///     controller button). Done once a launch for each joystick; the mappings are saved by the game with the others.
    /// </summary>
    private static void AddMissingDefaults()
    {
        var player = ReInput.players.GetPlayer(0);
        var editorMaps = KeybindUtils.RewiredInputManager?.userData.joystickMaps;
        if (editorMaps == null) return;

        var keys = CompletedKeys;
        for (var i = 0; i < player.controllers.joystickCount; i++)
        {
            var joystick = player.controllers.Joysticks[i];
            if (!CompletedJoysticks.Add(joystick.id)) continue;

            var maps = new Il2CppSystem.Collections.Generic.List<ControllerMap>(
                player.controllers.maps.GetMaps(joystick).Cast<Il2CppSystem.Collections.Generic.IEnumerable<ControllerMap>>()).ToArray();
            foreach (var map in maps.Where(x => x.categoryId == 1))
            {
                Info($"[PadKeys] {joystick.name}: keys already mapped: " + // Development Debug Log
                     string.Join(", ", keys.Where(k => k.RewiredInputAction != null && map.GetElementMaps().Any(x => x.actionId == k.RewiredInputAction.id)).Select(k => k.Id)));

                // The chat of the game on its own button (RB): the chat key of the mod replaces it.
                var chatRemoved = map.DeleteElementMapsWithAction((int)RewiredConstsEnum.Action.ButtonChat);
                RemoveRetired(map);
                foreach (var key in keys)
                {
                    var action = key.RewiredInputAction;
                    if (action == null || key.DefaultControllerButton == null || map.GetElementMaps().Any(x => x.actionId == action.id)) continue;
                    if (DefaultElement(map.hardwareGuid, key, editorMaps) is not { } element) continue;

                    // The D-pad no longer moves the player: the move on this button goes.
                    var moves = map.GetElementMaps().Where(x => IsMove(x.actionId) && x.elementIdentifierId == element.Id).ToList();
                    foreach (var move in moves)
                        map.DeleteElementMap(move.id);

                    // Not on a button the player gave to an action it would conflict with.
                    var taken = map.GetElementMaps().FirstOrDefault(x => x.enabled && x.elementIdentifierId == element.Id && BorKeybindRules.Conflicts(action.id, x.actionId));
                    if (taken != null)
                    {
                        Info($"[PadKeys] {joystick.name}: default button {element.Id} of {key.Id} not given, taken by action {taken.actionId}"); // Development Debug Log
                        continue;
                    }

                    var added = map.CreateElementMap(action.id, Pole.Positive, element.Id, element.Type, element.Range, false);
                    Info($"[PadKeys] {joystick.name}: default button {element.Id} given to {key.Id} ({added}), chat of the game removed {chatRemoved}, moves removed {moves.Count}"); // Development Debug Log
                }
            }
        }

        Mappings.Clear();
    }

    // The keys whose default keys are added when the saved mappings have none (keys of the interface, keys given a
    // default since they were made).
    private static MiraKeybind[] CompletedKeys =>
    [
        BorKeybinds.RoleTab, BorKeybinds.Chat, BorKeybinds.TaskList, BorKeybinds.Guide, BorKeybinds.GuideBack,
        BorKeybinds.PlaceGarlic, BorKeybinds.Zoom, BorKeybinds.BomberDefuse, BorKeybinds.ShifterShift,
        BorKeybinds.SpectatorPrevious, BorKeybinds.SpectatorNext, BorKeybinds.SpectatorSelf, BorKeybinds.SpectatorHud,
        BorKeybinds.SpectatorFixedCamera, BorKeybinds.UsePortal1, BorKeybinds.UsePortal2,
    ];

    private static bool _keyboardCompleted;

    /// <summary>
    ///     The default keyboard keys of <see cref="CompletedKeys"/> added when the saved mappings of the player have none
    ///     (Rewired never adds the default of an action that existed before), unless the key is taken by an action they
    ///     would conflict with; the mappings of the retired keys removed. Once a launch.
    /// </summary>
    private static void CompleteKeyboard()
    {
        if (_keyboardCompleted) return;

        var player = ReInput.players?.GetPlayer(0);
        if (player == null) return;

        _keyboardCompleted = true;
        var maps = new Il2CppSystem.Collections.Generic.List<ControllerMap>(
            player.controllers.maps.GetMaps(ControllerType.Keyboard, 0).Cast<Il2CppSystem.Collections.Generic.IEnumerable<ControllerMap>>()).ToArray();
        foreach (var map in maps)
            RemoveRetired(map);

        foreach (var key in CompletedKeys)
        {
            var action = key.RewiredInputAction;
            if (action == null || key.DefaultKey == KeyboardKeyCode.None) continue;

            var all = maps.SelectMany(x => x.GetElementMaps().ToArray()).ToList();
            if (all.Any(x => x.actionId == action.id && x.keyboardKeyCode != KeyboardKeyCode.None)) continue;

            var taken = all.FirstOrDefault(x => x.enabled && x.keyboardKeyCode == key.DefaultKey && BorKeybindRules.Conflicts(action.id, x.actionId));
            if (taken != null)
            {
                Info($"[PadKeys] Keyboard: default key {key.DefaultKey} of {key.Id} not given, taken by action {taken.actionId}"); // Development Debug Log
                continue;
            }

            // In the map holding the action (an empty mapping), else in the first map of its category.
            var map = maps.FirstOrDefault(x => x.GetElementMaps().Any(e => e.actionId == action.id))
                      ?? maps.FirstOrDefault(x => x.categoryId == action.categoryId);
            if (map == null) continue;

            foreach (var empty in map.GetElementMaps().Where(x => x.actionId == action.id).ToList())
                map.DeleteElementMap(empty.id);

            var added = map.CreateElementMap(action.id, Pole.Positive, (KeyCode)(int)key.DefaultKey, ModifierKeyFlags.None);
            Info($"[PadKeys] Keyboard: default key {key.DefaultKey} given to {key.Id} ({added})"); // Development Debug Log
        }

        Mappings.Clear();
    }

    // The mappings of the retired keys, taken out of a map.
    private static void RemoveRetired(ControllerMap map)
    {
        foreach (var keybind in BorKeybindRules.RoleKeybinds.Where(x => x.Retired && x.RewiredInputAction != null))
        {
            if (map.DeleteElementMapsWithAction(keybind.RewiredInputAction!.id))
                Info($"[PadKeys] Mappings of the retired key {keybind.Id} removed from a {map.controllerType} map"); // Development Debug Log
        }
    }

    private static bool IsMove(int actionId)
    {
        return actionId is (int)RewiredConstsEnum.Action.MoveHorizontal or (int)RewiredConstsEnum.Action.MoveVertical;
    }

    /// <summary>
    ///     The default controller mappings of the game that the mod replaces, taken out of the defaults Rewired starts
    ///     from (new players, "Restore Defaults" in Remap Controls): the chat button of the game (RB, the vent button too,
    ///     replaced by the chat key) and the moves on the D-pad (the D-pad holds keys of the mod; the stick moves). Called
    ///     once MiraAPI has added the keys of the mod to these defaults.
    /// </summary>
    public static void RemoveDefaultGameMappings()
    {
        var input = KeybindUtils.RewiredInputManager;
        if (input == null) return;

        var data = input.dataFiles;
        var template = data?.GetJoystickTemplate(GamepadTemplate.typeGuid);
        var dpad = new[] { ControllerButton.DPadUp, ControllerButton.DPadRight, ControllerButton.DPadDown, ControllerButton.DPadLeft };
        var removed = 0;
        foreach (var map in input.userData.joystickMaps.ToArray().Where(x => x.categoryId == 1))
        {
            // The D-pad of this controller model: the gamepad template itself, or its elements converted to the model.
            var isTemplate = map.hardwareGuid.ToString() == GamepadTemplate.typeGuid.ToString();
            var entry = isTemplate ? null : template?.joysticks.ToArray().FirstOrDefault(x => x.JoystickGuid.ToString() == map.hardwareGuid.ToString());
            var dpadElements = dpad.Select(x => isTemplate ? (int)x : entry?.GetJoystickElementId((int)x) ?? -1).Where(x => x >= 0).ToHashSet();

            var elements = map.actionElementMaps;
            for (var i = elements.Count - 1; i >= 0; i--)
            {
                var element = elements[i];
                if (element.actionId != (int)RewiredConstsEnum.Action.ButtonChat &&
                    !(IsMove(element.actionId) && dpadElements.Contains(element.elementIdentifierId))) continue;

                elements.RemoveAt(i);
                removed++;
            }
        }

        Info($"[PadKeys] Default mappings of the game removed (chat button, moves on the D-pad): {removed}"); // Development Debug Log
    }

    // The default keyboard keys of the game actions with the mod (the setup of the owner, 12/12): action, key, and the
    // element of the keyboard of Rewired for this key. E use, Space and V vent, F role ability, Q kill, R report, Tab map,
    // WASD (ZQSD on AZERTY) and the arrows to move.
    private static readonly (int Action, KeyboardKeyCode Key, int Element)[] GameKeyboardDefaults =
    [
        (40, KeyboardKeyCode.D, 4), (40, KeyboardKeyCode.RightArrow, 91),
        (39, KeyboardKeyCode.A, 1), (39, KeyboardKeyCode.LeftArrow, 92),
        (44, KeyboardKeyCode.W, 23), (44, KeyboardKeyCode.UpArrow, 89),
        (42, KeyboardKeyCode.S, 19), (42, KeyboardKeyCode.DownArrow, 90),
        ((int)RewiredConstsEnum.Action.ActionPrimary, KeyboardKeyCode.E, 5),
        ((int)RewiredConstsEnum.Action.ActionTertiary, KeyboardKeyCode.R, 18),
        ((int)RewiredConstsEnum.Action.ToggleMap, KeyboardKeyCode.Tab, 56),
        ((int)RewiredConstsEnum.Action.ActionSecondary, KeyboardKeyCode.Q, 17),
        ((int)RewiredConstsEnum.Action.ActionQuaternary, KeyboardKeyCode.F, 6),
        ((int)RewiredConstsEnum.Action.UseVent, KeyboardKeyCode.Space, 54),
        ((int)RewiredConstsEnum.Action.UseVent, KeyboardKeyCode.V, 22),
    ];

    /// <summary>
    ///     The default keyboard keys of the game actions (gameplay, category 0) set to <see cref="GameKeyboardDefaults"/>, in
    ///     the defaults Rewired starts from (new players, "Restore Defaults" in Remap Controls). The keys of the mod and
    ///     the actions of the other categories (Escape) are left alone.
    /// </summary>
    public static void SetDefaultGameKeys()
    {
        var input = KeybindUtils.RewiredInputManager;
        if (input == null) return;

        var gameActions = GameKeyboardDefaults.Select(x => x.Action).ToHashSet();
        foreach (var map in input.userData.keyboardMaps.ToArray().Where(x => x.categoryId == 0))
        {
            var elements = map.actionElementMaps;
            var model = elements.ToArray().FirstOrDefault(x => gameActions.Contains(x.actionId));
            Info($"[PadKeys] Default game keys before: " + // Development Debug Log
                 string.Join(", ", elements.ToArray().Where(x => x.actionId < 78).Select(x => $"{x.actionId}={x.keyboardKeyCode}")));
            if (model == null) continue;

            for (var i = elements.Count - 1; i >= 0; i--)
            {
                if (gameActions.Contains(elements[i].actionId))
                    elements.RemoveAt(i);
            }

            foreach (var (action, key, element) in GameKeyboardDefaults)
            {
                elements.Add(new ActionElementMap
                {
                    _actionCategoryId = model._actionCategoryId,
                    _actionId = action,
                    _elementIdentifierId = element,
                    _elementType = ControllerElementType.Button,
                    _axisRange = model.axisRange,
                    _axisContribution = Pole.Positive,
                    _keyboardKeyCode = key,
                });
            }

            Info($"[PadKeys] Default game keys after: " + // Development Debug Log
                 string.Join(", ", elements.ToArray().Where(x => x.actionId < 78).Select(x => $"{x.actionId}={x.keyboardKeyCode}")));
        }
    }

    // The controller element of the default button of a key for a controller model: the one MiraAPI gave for this model,
    // else its default button (an element of the gamepad template) converted to this model, as MiraAPI does.
    private static (int Id, ControllerElementType Type, AxisRange Range)? DefaultElement(
        Il2CppSystem.Guid hardwareGuid, MiraKeybind key, Il2CppSystem.Collections.Generic.List<Rewired.Data.Mapping.ControllerMap_Editor> editorMaps)
    {
        var action = key.RewiredInputAction!;
        var given = editorMaps.ToArray()
            .Where(x => x.categoryId == 1 && x.hardwareGuid.ToString() == hardwareGuid.ToString())
            .SelectMany(x => x.actionElementMaps.ToArray())
            .FirstOrDefault(x => x.actionId == action.id);
        if (given != null) return (given.elementIdentifierId, given.elementType, given.axisRange);

        if (key.DefaultControllerButton is not { } button) return null;

        var templateId = (int)button;
        var trigger = button is ControllerButton.LeftTrigger or ControllerButton.RightTrigger;
        if (hardwareGuid.ToString() == GamepadTemplate.typeGuid.ToString())
            return (templateId, trigger ? ControllerElementType.Axis : ControllerElementType.Button, AxisRange.Positive);

        var data = KeybindUtils.RewiredInputManager?.dataFiles;
        var entry = data?.GetJoystickTemplate(GamepadTemplate.typeGuid)?.joysticks.ToArray().FirstOrDefault(x => x.JoystickGuid.ToString() == hardwareGuid.ToString());
        var id = entry?.GetJoystickElementId(templateId) ?? -1;
        var identifier = id >= 0 ? data!.GetHardwareJoystickMap(hardwareGuid)?.GetElementIdentifier(id) : null;
        Info($"[PadKeys] Default of {key.Id} for {hardwareGuid}: template {templateId} -> element {id} ({identifier?.elementType})"); // Development Debug Log
        return identifier == null ? null : (id, identifier.elementType, AxisRange.Positive);
    }

    /// <summary>
    ///     The game actions replaced by the keys of the mod, turned off: ToggleTasks always, TogglePlayerList (the guide) in a
    ///     game.
    /// </summary>
    [HarmonyPatch(typeof(Player), nameof(Player.GetButtonDown), typeof(int))]
    [HarmonyPostfix]
    public static void GetButtonDownPostfix(int __0, ref bool __result)
    {
        if (!__result) return;

        if (__0 == (int)RewiredConstsEnum.Action.ToggleTasks ||
            (__0 == (int)RewiredConstsEnum.Action.TogglePlayerList && ShipStatus.Instance))
            __result = false;
    }
}
