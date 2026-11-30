using MiraAPI.GameOptions;
using MiraAPI.Hud;
using MiraAPI.Utilities.Assets;
using TownOfPlus.Assets;
using TownOfPlus.Modules;
using TownOfPlus.Networking;
using TownOfPlus.Options.Impostor.ImpostorKilling;
using TownOfPlus.Roles.Impostor.ImpostorKilling;
using TownOfUs.Assets;
using TownOfUs.Buttons;
using UnityEngine;

namespace TownOfPlus.Buttons.Impostor.ImpostorKilling;

/// <summary>
///     Botón DEJAR CUERPO del Residuo.
///
///     · Solo usable a MUY poca distancia de un ducto.
///     · Al pulsarlo el cuerpo entra al ducto y el jugador pasa a controlar un
///       limo independiente (inmune) durante <c>TiempoSlime</c>.
///     · Mientras el limo está activo el botón SIGUE visible mostrando la
///       cuenta atrás (modo efecto de MiraAPI) aunque el resto del HUD esté
///       bloqueado.
///     · Al terminar el limo (explosión) arranca el cooldown de
///       <c>CooldownDejarCuerpo</c>.
/// </summary>
public sealed class DejarCuerpoBoton : TownOfUsRoleButton<ResiduoRole>
{
    public override string Name => "Dejar Cuerpo";
    public override Color TextOutlineColor => ResiduoRole.ResiduoColor;
    public override ButtonLocation Location => ButtonLocation.BottomRight;
    public override LoadableAsset<Sprite> Sprite => TownofplusAssets.ResiduoDejarCuerpoButton;
    public override BaseKeybind Keybind => Keybinds.PrimaryAction;

    /// <summary>Cooldown que empieza al terminar el limo (option: 30 s).</summary>
    public override float Cooldown =>
        OptionGroupSingleton<ResiduoOptions>.Instance.CooldownDejarCuerpo.Value;

    /// <summary>Duración del limo = tiempo del efecto (option: 15 s).</summary>
    public override float EffectDuration =>
        OptionGroupSingleton<ResiduoOptions>.Instance.TiempoSlime.Value;

    /// <summary>
    ///     El cuerpo está DENTRO de un ducto mientras dura el limo: el
    ///     temporizador NO puede pausarse por ventilar o la cuenta atrás se
    ///     quedaría congelada.
    /// </summary>
    public override bool PauseTimerInVent => false;

    public override bool Enabled(RoleBehaviour? role) => role is ResiduoRole;

    public override bool CanUse()
    {
        // Sin usos en lobby ni en reunión (los RPC custom en lobby disparan
        // el aviso de anticheat de TOU Mira).
        if (LobbyBehaviour.Instance != null || MeetingHud.Instance != null)
        {
            return false;
        }

        var local = PlayerControl.LocalPlayer;
        if (local?.Data == null || local.Data.IsDead || !ResiduoManager.EsLocalResiduo)
        {
            return false;
        }

        // Limo ya activo o petición en curso: el botón no se puede pulsar.
        if (ResiduoManager.EsSlimeLocal || ResiduoManager.EsperandoSlime)
        {
            return false;
        }

        if (!base.CanUse())
        {
            return false;
        }

        // DEJAR CUERPO solo junto a un ducto.
        return ResiduoManager.VentCercano(local) != null;
    }

    protected override void OnClick()
    {
        var local = PlayerControl.LocalPlayer;
        if (local == null || !ResiduoManager.EsLocalResiduo || ResiduoManager.EsSlimeLocal)
        {
            return;
        }

        var vent = ResiduoManager.VentCercano(local);
        if (vent == null)
        {
            return;
        }

        // Flujo atómico: el cuerpo entra al ducto PRIMERO y solo si la entrada
        // funciona se pide el limo al host. Nada de efecto/cooldown aquí.
        ResiduoManager.SolicitarDejarCuerpoLocal(local, vent.Id);
    }

    /// <summary>
    ///     Sobrescrito para NO activar efecto ni cooldown al hacer clic: el
    ///     efecto solo empieza cuando el limo se crea de verdad.
    /// </summary>
    public override void ClickHandler()
    {
        if (!CanClick())
        {
            return;
        }

        OnClick();
    }

    /// <summary>Al acabar el limo, arranca el cooldown real de la option.</summary>
    public override void OnEffectEnd()
    {
        Timer = Cooldown;
    }

    protected override void FixedUpdate(PlayerControl playerControl)
    {
        // Con el limo activo el HUD vanilla está oculto (UseButton/PetButton
        // apagados), así que el FixedUpdate de TownOfUsButton escondería el
        // botón. Aquí se mantiene visible para poder mostrar la cuenta atrás.
        if (ResiduoManager.EsSlimeLocal)
        {
            if (Button != null && Button.gameObject != null)
            {
                Button.gameObject.SetActive(true);
            }

            return;
        }

        base.FixedUpdate(playerControl);
    }
}
