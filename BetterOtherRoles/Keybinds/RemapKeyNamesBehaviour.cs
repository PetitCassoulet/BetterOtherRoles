using System.Globalization;
using System.Text.RegularExpressions;
using BetterOtherRoles.Utilities;
using Reactor.Utilities.Attributes;
using Rewired;
using Rewired.UI.ControlMapper;
using TMPro;
using UnityEngine;
using UnityEngine.UI;

namespace BetterOtherRoles.Keybinds;

/// <summary>
///     Added to Remap Controls (Rewired ControlMapper): its keyboard fields show the key name in the player's
///     keyboard layout (see <see cref="BorKeyNames"/>).
///     Rewired writes the US name in native code during the frame (no managed call to patch): the displayed text
///     is fixed in LateUpdate, after it. Each field has an InputFieldInfo giving its element map
///     (as MiraAPI does to color the conflicts). The role names of the keys of the mod get a dark outline.
/// </summary>
[RegisterInIl2Cpp]
public sealed class RemapKeyNamesBehaviour(nint cppPtr) : MonoBehaviour(cppPtr)
{
    // Dark outline of the role or modifier names of the keys of the mod: the light colors of some roles (Deputy,
    // Security Guard, Spectator) cannot be read on the light background otherwise.
    private const float OutlineWidth = 0.2f;
    private const float OutlineRefresh = 0.5f;
    private const string HeaderCopyName = "BorKeyHeader";
    private const float HeaderScale = 0.7f;

    // Transparent text: keeps its place in the layout.
    private const string Hidden = "<color=#00000000>";
    private static readonly Regex ColorTags = new("</?color[^>]*>", RegexOptions.Compiled);
    private float _nextOutline;

    private void LateUpdate()
    {
        if (Time.unscaledTime >= _nextOutline)
        {
            _nextOutline = Time.unscaledTime + OutlineRefresh;
            OutlineModKeyNames();
        }

        foreach (var field in GetComponentsInChildren<InputFieldInfo>())
        {
            var elementMap = ReInput.mapping.GetActionElementMap(field.actionElementMapId);
            if (elementMap?.controllerMap?.controllerType != ControllerType.Keyboard) continue;

            var text = field.GetComponentInChildren<TMP_Text>();
            if (text == null) continue;

            var localized = BorKeyNames.Localize(text.text, elementMap.keyCode.ToString());
            if (localized != text.text)
                text.text = localized;
        }
    }

    /// <summary>
    ///     The labels of the keys of the mod (<see cref="BorKeybindRules.DisplayName"/>): the role or modifier name above
    ///     the action name, in one text. TextMeshPro outlines a whole text: an outlined copy of the label is put over it,
    ///     showing only the role name, while the label only shows the action name. The hidden parts stay transparent, so
    ///     both texts keep the same layout (and the same size when the game shrinks a long name). Done once a label.
    /// </summary>
    private void OutlineModKeyNames()
    {
        var labels = GetComponentsInChildren<TMP_Text>()
            .Where(x => x.name != HeaderCopyName && x.text.Contains(BorKeybindRules.HeaderMarker, StringComparison.Ordinal) &&
                        !x.text.Contains(Hidden, StringComparison.Ordinal))
            .ToList();
        if (labels.Count == 0) return;

        // The role names in one size: the game shrinks the long labels, and their role name (70 % of the label) with
        // them. 70 % of the largest label instead, in points.
        var size = $"<size={(labels.Max(x => x.fontSize) * HeaderScale).ToString("0.##", CultureInfo.InvariantCulture)}>";
        foreach (var text in labels)
        {
            var full = text.text;
            var cut = full.IndexOf('\n', StringComparison.Ordinal);
            if (cut < 0) continue;

            var header = full[..cut].Replace(BorKeybindRules.HeaderMarker, size, StringComparison.Ordinal);
            var action = full[(cut + 1)..];

            var copy = Instantiate(text.gameObject, text.transform.parent);
            copy.name = HeaderCopyName;
            copy.transform.SetSiblingIndex(text.transform.GetSiblingIndex() + 1);
            foreach (var component in copy.GetComponents<MonoBehaviour>())
            {
                if (component.TryCast<TMP_Text>() == null)
                    DestroyImmediate(component);
            }

            copy.AddComponent<LayoutElement>().ignoreLayout = true;

            var outlined = copy.GetComponent<TMP_Text>();
            outlined.text = $"{header}\n{Hidden}{action}</color>";

            // The outline of the material is turned on too: the width alone draws nothing when it is off.
            var material = outlined.fontMaterial;
            material.EnableKeyword("OUTLINE_ON");
            outlined.outlineWidth = OutlineWidth;
            outlined.outlineColor = new Color32(0, 0, 0, 255);
            outlined.UpdateMeshPadding();

            var hiddenHeader = ColorTags.Replace(header, string.Empty)
                .Replace(size, size + Hidden, StringComparison.Ordinal)
                .Replace("</size>", "</color></size>", StringComparison.Ordinal);
            text.text = $"{hiddenHeader}\n{action}";
            Info($"[Keybinds] Outlined header over \"{action}\""); // Development Debug Log
        }
    }
}
