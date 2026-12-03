using MiraAPI.GameOptions;
using MiraAPI.Hud;
using MiraAPI.Utilities.Assets;
using TownOfPlus.Assets;
using TownOfPlus.Modules;
using TownOfPlus.Networking;
using TownOfPlus.Options.Impostor.ImpostorSupport;
using TownOfPlus.Roles.Impostor.ImpostorSupport;
using TownOfUs.Buttons;
using UnityEngine;

namespace TownOfPlus.Buttons.Impostor.ImpostorSupport;

/// <summary>
///     Acecho: durante unos segundos el Cuervo ve una flecha hacia cada
///     jugador vivo. El botón entra en modo efecto (la duración es el tiempo
///     de Acecho) y, al terminar, aplica el cooldown configurado.
/// </summary>
public sealed class AcechoBoton : TownOfUsRoleButton<CuervoRole>
{
    public override string Name => "Acecho";
    public override Color TextOutlineColor => CuervoRole.CuervoColor;
    public override ButtonLocation Location => ButtonLocation.BottomRight;
    public override LoadableAsset<Sprite> Sprite => TownofplusAssets.CuervoAcechoButton;

    // Acción secundaria: la primaria es el botón de matar del impostor.
    public override BaseKeybind Keybind => Keybinds.SecondaryAction;

    public override float Cooldown =>
        OptionGroupSingleton<CuervoOptions>.Instance.CooldownAcecho.Value;

    /// <summary>Duración del efecto = tiempo de Acecho (5–20 s).</summary>
    public override float EffectDuration =>
        OptionGroupSingleton<CuervoOptions>.Instance.DuracionAcecho.Value;

    public override bool Enabled(RoleBehaviour? role) => base.Enabled(role);

    public override bool CanUse()
    {
        // Las habilidades del Cuervo NO se usan en el lobby ni en reunión.
        if (LobbyBehaviour.Instance != null || MeetingHud.Instance != null)
        {
            return false;
        }

        if (!CuervoManager.EsLocalCuervo)
        {
            return false;
        }

        return base.CanUse();
    }

    protected override void OnClick()
    {
        var local = PlayerControl.LocalPlayer;
        if (local == null || !CuervoManager.EsLocalCuervo)
        {
            return;
        }

        // El modo efecto del botón pone Timer = EffectDuration; el RPC
        // arranca las flechas SOLO en el cliente del Cuervo.
        CuervoRpc.EnviarAcecho(local, EffectDuration);
    }

    /// <summary>Al acabar Acecho, arranca el cooldown real (option).</summary>
    public override void OnEffectEnd()
    {
        Timer = Cooldown;
    }
}
