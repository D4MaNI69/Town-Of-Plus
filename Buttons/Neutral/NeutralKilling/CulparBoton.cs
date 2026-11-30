using MiraAPI.GameOptions;
using MiraAPI.Hud;
using MiraAPI.Utilities;
using MiraAPI.Utilities.Assets;
using TownOfPlus.Assets;
using TownOfPlus.Modules;
using TownOfPlus.Networking;
using TownOfPlus.Options.Neutral.NeutralKilling;
using TownOfPlus.Roles.Neutral.NeutralKilling;
using TownOfUs.Buttons;
using TownOfUs.Utilities;
using UnityEngine;

namespace TownOfPlus.Buttons.Neutral.NeutralKilling;

/// <summary>
///     Culpar: el Monokuma marca a UN jugador vivo cercano como su culpable.
///     Es de un solo uso por partida: al usarlo el botón desaparece para
///     siempre. Si el ajuste de primera ronda está apagado, queda bloqueado en
///     la ronda 1 igual que el Sheriff de TOU Mira.
/// </summary>
public sealed class CulparBoton : TownOfUsTargetButton<PlayerControl>
{
    private const float RangoCulpar = 2.5f;

    public override string Name => "Culpar";
    public override Color TextOutlineColor => MonokumaRole.MonokumaColor;
    public override ButtonLocation Location => ButtonLocation.BottomRight;
    public override LoadableAsset<Sprite> Sprite => TownofplusAssets.CulparButton;
    public override BaseKeybind Keybind => Keybinds.PrimaryAction;
    public override float Distance => RangoCulpar;
    public override float EffectDuration => 0f;

    public override float Cooldown =>
        OptionGroupSingleton<MonokumaOptions>.Instance.CooldownCulpar.Value;

    public override float InitialCooldown => Cooldown;

    public override bool UsableFirstRound =>
        OptionGroupSingleton<MonokumaOptions>.Instance.PuedeActuarPrimeraRonda.Value;

    public override bool ZeroIsInfinite => false;
    public override int MaxUses => 1;

    public override bool Enabled(RoleBehaviour? role)
    {
        var local = PlayerControl.LocalPlayer;
        return role is MonokumaRole
               && local?.Data != null
               && !local.Data.IsDead
               && !MonokumaManager.CulparUsado;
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

        return target.Data.Role is not MonokumaRole;
    }

    protected override void FixedUpdate(PlayerControl playerControl)
    {
        if (MonokumaManager.CulparUsado)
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
        if (local == null || Target == null || local.Data?.Role is not MonokumaRole)
        {
            return;
        }

        if (MonokumaManager.CulparUsado)
        {
            return;
        }

        MonokumaRpc.EnviarCulpar(local, Target);
        ResetTarget();
    }
}
