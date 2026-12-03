using HarmonyLib;
using MiraAPI.Events;
using MiraAPI.Events.Vanilla.Gameplay;
using MiraAPI.Events.Vanilla.Player;
using MiraAPI.Roles;
using TownOfPlus.Modules;
using TownOfPlus.Networking;
using TownOfPlus.Roles.Crewmate.CrewmateAfterlife;
using TownOfUs.Roles;
using UnityEngine;

namespace TownOfPlus.Patches;

/// <summary>Ciclo de vida del estado del Benefactor (partida).</summary>
public static class BenefactorCicloVidaEvents
{
    [RegisterEvent]
    public static void AlEmpezarPartida(IntroBeginEvent _)
    {
        try { BenefactorManager.ReiniciarPartida(); } catch { }
    }

    [RegisterEvent]
    public static void AlTerminarPartida(GameEndEvent _)
    {
        try { BenefactorManager.ReiniciarPartida(); } catch { }
    }
}

/// <summary>
///     Detección de tareas completadas del Benefactor.
///     CompleteTaskEvent se dispara en TODOS los clientes (por eso Haunter y
///     los eventos de Divani lo escuchan sin RPC), así que se filtra con
///     <c>AmOwner</c> para que SOLO el cliente del Benefactor pida la
///     recompensa; el host decide y aplica. Mismo patrón que Clockstopper de
///     Divani.
/// </summary>
public static class BenefactorTareaEvents
{
    [RegisterEvent]
    public static void AlCompletarTarea(CompleteTaskEvent @event)
    {
        try
        {
            var jugador = @event?.Player;
            if (jugador == null || !jugador.AmOwner)
            {
                return;
            }

            // Solo el Benefactor y SOLO siendo fantasma entrega modificadores.
            if (jugador.Data == null ||
                !jugador.Data.IsDead ||
                !BenefactorManager.EsBenefactor(jugador))
            {
                return;
            }

            // Una tarea = una recompensa (evita dobles disparos del evento).
            if (@event!.Task != null &&
                !BenefactorManager.RegistrarTareaLocal(@event.Task.Id))
            {
                return;
            }

            BenefactorRpc.SolicitarRecompensa(jugador);
        }
        catch
        {
            // Nunca romper la finalización de la tarea.
        }
    }
}

/// <summary>
///     Aspecto del Benefactor fantasma, con la regla VANILLA de Among Us:
///     un observador muerto (o un rol fantasma) ve a los fantasmas; un vivo no.
///     Sin este patch, shouldAppearInvisible=true (que el motor puede volver a
///     poner al cambiar de rol) dejaba al Benefactor invisible incluso para él
///     mismo y para los demás fantasmas.
/// </summary>
[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.FixedUpdate))]
public static class BenefactorVisualPatch
{
    public static void Postfix(PlayerControl __instance)
    {
        if (__instance == null || __instance.Data == null || __instance.Data.Role == null)
        {
            return;
        }

        if (__instance.Data.Role is not BenefactorRole)
        {
            return;
        }

        var local = PlayerControl.LocalPlayer;
        if (local == null || local.Data == null)
        {
            return;
        }

        // Regla vanilla: los vivos no ven fantasmas; los muertos/afterlife sí.
        var deberiaVerse = local.Data.IsDead ||
                           local.Data.Role is IGhostRole ||
                           local.PlayerId == __instance.PlayerId;

        if (deberiaVerse)
        {
            Mostrar(__instance);
        }
        else
        {
            Ocultar(__instance);
        }
    }

    private static void Mostrar(PlayerControl player)
    {
        player.shouldAppearInvisible = false;

        try
        {
            if (player.Data?.Role != null)
            {
                player.Visible = true;
            }
        }
        catch
        {
            // TOU Mira parchea el setter de Visible y lanza NRE sin rol.
        }

        try { player.gameObject.SetActive(true); } catch { }

        var cosmetics = player.cosmetics;
        if (cosmetics == null)
        {
            return;
        }

        var body = cosmetics.currentBodySprite?.BodySprite;
        if (body != null)
        {
            body.color = body.color.SetAlpha(1f);
        }

        try { cosmetics.ToggleNameVisible(true); } catch { }
        cosmetics.nameText.color = cosmetics.nameText.color.SetAlpha(1f);

        try
        {
            player.SetHatAndVisorAlpha(1f);
            if (cosmetics.currentPet != null && cosmetics.currentPet.gameObject != null)
            {
                cosmetics.currentPet.gameObject.SetActive(true);
            }

            if (cosmetics.skin != null && cosmetics.skin.gameObject != null)
            {
                cosmetics.skin.gameObject.SetActive(true);
            }

            if (cosmetics.hat != null && cosmetics.hat.gameObject != null)
            {
                cosmetics.hat.gameObject.SetActive(true);
            }

            if (cosmetics.visor != null && cosmetics.visor.gameObject != null)
            {
                cosmetics.visor.gameObject.SetActive(true);
            }
        }
        catch
        {
            // Cosmeticos opcionales.
        }

        foreach (var rend in player.transform.GetChild(2)
                     .GetComponentsInChildren<SpriteRenderer>())
        {
            rend.color = rend.color.SetAlpha(1f);
        }
    }

    private static void Ocultar(PlayerControl player)
    {
        player.shouldAppearInvisible = true;

        var cosmetics = player.cosmetics;
        if (cosmetics != null)
        {
            var body = cosmetics.currentBodySprite?.BodySprite;
            if (body != null)
            {
                body.color = body.color.SetAlpha(0f);
            }

            try { cosmetics.ToggleNameVisible(false); } catch { }
            cosmetics.nameText.color = cosmetics.nameText.color.SetAlpha(0f);

            foreach (var rend in player.transform.GetChild(2)
                         .GetComponentsInChildren<SpriteRenderer>())
            {
                rend.color = rend.color.SetAlpha(0f);
            }
        }
    }
}
