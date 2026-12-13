using BetterOtherRoles.Assets;
using BetterOtherRoles.Keybinds;
using BetterOtherRoles.Modifiers.Crewmate;
using BetterOtherRoles.Modules.Modifiers;
using MiraAPI.Hud;
using MiraAPI.Keybinds;
using MiraAPI.Modifiers;
using MiraAPI.Translation;
using MiraAPI.Utilities;
using MiraAPI.Utilities.Assets;
using UnityEngine;

namespace BetterOtherRoles.Buttons.Modifiers;

/// <summary>
///     Shifter shift button (BetterOtherRoles 1.7.1): chooses the closest player, once, outlined in yellow; the shift
///     happens at the next ejection (<see cref="BorShifter"/>). No cooldown.
/// </summary>
public sealed class ShifterShiftButton : BorTargetButton<PlayerControl>
{
    public override string Name => MiraLocaleManager.Get("BetterOtherRoles.Modifier.ShifterShift", "Shift");

    public override float Cooldown => 0f;

    public override ButtonLocation Location => ButtonLocation.BottomRight;

    public override BaseKeybind Keybind => BorKeybinds.ShifterShift;

    public override Color TextOutlineColor => BorColors.Shifter;

    public override LoadableAsset<Sprite> Sprite => BorAssets.ShifterShiftButton;

    // The usual distance of the buttons of BOR (setTarget: kill distance).
    public override float Distance => GameManager.Instance.LogicOptions.GetKillDistance();

    public override bool Enabled(RoleBehaviour? role)
    {
        var local = PlayerControl.LocalPlayer;
        return local && local.Data != null && !local.Data.IsDead && local.HasModifier<ShifterModifier>() && !BorShifter.HasChosen(local);
    }

    public override PlayerControl? GetTarget() => PlayerControl.LocalPlayer.GetClosestPlayer(true, Distance);

    // The game shows the buttons only with the HUD (role set, end of a meeting, map closed): a button of a modifier
    // given after it stays hidden. Shown again while the HUD is shown (the report button is).
    protected override void FixedUpdate(PlayerControl playerControl)
    {
        base.FixedUpdate(playerControl);
        var hud = HudManager.Instance;
        if (!Button || Button!.gameObject.activeSelf || !hud || !hud.ReportButton || !hud.ReportButton.gameObject.activeSelf) return;

        Info("[Shifter] Shift button hidden while the HUD is shown: shown again"); // Development Debug Log
        SetActive(true, playerControl.Data.Role);
    }

    // Defuse and shift may share a key (L3): the defuse goes first when a bomb can be defused.
    public override bool CanClick()
    {
        if (!base.CanClick()) return false;

        var defuseAction = BorKeybinds.BomberDefuse.RewiredInputAction;
        var defuse = CustomButtonSingleton<Impostor.BomberDefuseButton>.Instance;
        if (defuseAction == null || defuse == null || !Rewired.ReInput.players.GetPlayer(0).GetButtonDown(defuseAction.id)) return true;
        // Enabled: a bomb to defuse, or the defuse just started by the same press.
        if (!defuse.Enabled(PlayerControl.LocalPlayer.Data.Role)) return true;

        Info("[Shifter] Shift key ignored: the same key defuses the bomb next to the player"); // Development Debug Log
        return false;
    }

    public override void SetOutline(bool active)
    {
        // The previous target may be gone (left the game) when MiraAPI removes its outline.
        if (Target && Target!.cosmetics)
            Target.cosmetics.SetOutline(active, new Il2CppSystem.Nullable<Color>(BorColors.Shifter));
    }

    protected override void OnClick()
    {
        Info($"[Shifter] Shift button clicked: target {(Target ? Target!.Data.PlayerName : "none")}");
        if (Target == null) return;

        BorShifter.RpcFutureShift(PlayerControl.LocalPlayer, Target.PlayerId);
        BorSounds.Play("shifterShift");
        ResetTarget();
    }
}
