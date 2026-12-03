using MiraAPI.Hud;
using MiraAPI.Utilities;
using MiraAPI.Utilities.Assets;
using TownOfPlus.Assets;
using TownOfPlus.Modules;
using TownOfPlus.Networking;
using TownOfPlus.Roles.Neutral.NeutralKilling;
using TownOfUs.Buttons;
using TownOfUs.Utilities;
using UnityEngine;

namespace TownOfPlus.Buttons.Neutral.NeutralKilling;

/// <summary>
///     Matar del culpable: un único asesinato contra cualquier jugador vivo
///     excepto el Monokuma y el propio culpable. Al usarlo el botón desaparece
///     para siempre.
/// </summary>
public sealed class MatarCulpableBoton : TownOfUsTargetButton<PlayerControl>
{
    private const float RangoMatar = 2f;

    public override string Name => "Matar";
    public override Color TextOutlineColor => MonokumaRole.MonokumaColor;
    public override ButtonLocation Location => ButtonLocation.BottomRight;
    public override LoadableAsset<Sprite> Sprite => TownofplusAssets.KillCulpableButton;
    public override BaseKeybind Keybind => Keybinds.PrimaryAction;
    public override float Distance => RangoMatar;
    public override float EffectDuration => 0f;
    public override float Cooldown => 0f;
    public override float InitialCooldown => 0f;

    public override bool ZeroIsInfinite => false;
    public override int MaxUses => 1;

    public override bool Enabled(RoleBehaviour? role)
    {
        var local = PlayerControl.LocalPlayer;
        return MonokumaManager.EsCulpable(local)
               && local?.Data != null
               && !local.Data.IsDead
               && !MonokumaManager.MatarUsado;
    }

    public override PlayerControl? GetTarget() =>
        PlayerControl.LocalPlayer.GetClosestPlayer(true, Distance, false);

    public override void SetOutline(bool active)
    {
        if (Target == null)
        {
            return;
        }

        Target.cosmetics.SetOutline(active,
            new Il2CppSystem.Nullable<Color>(MonokumaRole.MonokumaColor));
    }

    public override bool IsTargetValid(PlayerControl? target)
    {
        if (target == null || target.Data == null || target.Data.IsDead || target.Data.Disconnected)
        {
            return false;
        }

        if (target == PlayerControl.LocalPlayer)
        {
            return false;
        }

        return !MonokumaManager.EsMonokuma(target);
    }

    protected override void FixedUpdate(PlayerControl playerControl)
    {
        if (MonokumaManager.MatarUsado || !MonokumaManager.EsCulpable(PlayerControl.LocalPlayer))
        {
            if (Button != null)
            {
                Button.gameObject.SetActive(false);
            }

            return;
        }

        base.FixedUpdate(playerControl);
    }

    protected override void OnClick()
    {
        var local = PlayerControl.LocalPlayer;
        if (local == null || Target == null || !MonokumaManager.EsCulpable(local))
        {
            return;
        }

        if (MonokumaManager.MatarUsado)
        {
            return;
        }

        MonokumaRpc.EnviarMatar(local, Target);
        ResetTarget();
    }
}
