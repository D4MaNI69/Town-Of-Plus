using HarmonyLib;
using MiraAPI.Events;
using MiraAPI.Events.Vanilla.Gameplay;
using TownOfPlus.Modules;
using UnityEngine;

namespace TownOfPlus.Patches;

/// <summary>
///     MOTOR del Residuo: se ejecuta SIEMPRE desde HudManager.Update, aunque el
///     botón no exista o el HUD esté bloqueado. Mueve el limo del dueño,
///     interpola el de los demás, anima, reproduce el sonido y mantiene el HUD
///     bloqueado mientras dura.
/// </summary>
[HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
public static class ResiduoMotorPatch
{
    public static void Postfix()
    {
        try
        {
            ResiduoManager.Actualizar();
        }
        catch
        {
            // Nunca romper el HUD por un fallo del rol.
        }
    }
}

/// <summary>
///     RALENTIZACIÓN: la víctima atrapada por el limo se mueve al 25% (-75%).
///     El host difunde la víctima a TODOS, así que cada cliente aplica la
///     velocidad correcta al jugador que controla.
/// </summary>
[HarmonyPatch(typeof(LogicOptions), nameof(LogicOptions.GetPlayerSpeedMod))]
public static class ResiduoSlowPatch
{
    public static void Postfix(PlayerControl pc, ref float __result)
    {
        try
        {
            if (pc != null && ResiduoManager.EsVictima(pc.PlayerId))
            {
                __result *= 0.25f;
            }
        }
        catch
        {
            // La velocidad base nunca debe romperse.
        }
    }
}

/// <summary>
///     VISIÓN FIJA del limo: mientras el jugador local controla el limo ve
///     EXACTAMENTE el 50% de la visión de impostor que le corresponde en esa
///     sala/mapa (0.50). Se aplica sobre el resultado ya calculado por el
///     juego/Town of Us, así que respeta el ajuste de la sala y el mapa.
///     Solo afecta a su propio cliente; al salir del limo el parche deja de
///     aplicarse y vuelve la visión de impostor de la sala.
/// </summary>
[HarmonyPatch(typeof(ShipStatus), nameof(ShipStatus.CalculateLightRadius))]
public static class ResiduoVisionPatch
{
    /// <summary>Factor de visión del limo (50% de la visión de impostor).</summary>
    private const float FactorVisionSlime = 0.5f;

    // Priority.Last: se ejecuta DESPUÉS de los postfix de Town of Us (que
    // reescriben el radio con la visión de impostor de la sala). Así el 50%
    // se aplica siempre sobre el valor final.
    [HarmonyPriority(Priority.Last)]
    public static void Postfix(NetworkedPlayerInfo player, ref float __result)
    {
        try
        {
            if (!ResiduoManager.EsSlimeLocal)
            {
                return;
            }

            if (player?.Object == null || !player.Object.AmOwner)
            {
                return;
            }

            __result *= FactorVisionSlime;
        }
        catch
        {
            // La visión nunca debe romper la partida.
        }
    }
}

/// <summary>
///     Si empieza una reunión con un limo activo se limpia TODO (limo,
///     cámara, luz, botones). El cuerpo del Residuo lo expulsa el propio juego
///     al empezar la reunión.
/// </summary>
[HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Start))]
public static class ResiduoMeetingResetPatch
{
    public static void Postfix()
    {
        try
        {
            ResiduoManager.ReiniciarTodo();
        }
        catch
        {
            // La reunión nunca debe romperse.
        }
    }
}

/// <summary>Ciclo de vida del estado del Residuo.</summary>
public static class ResiduoCicloVidaEvents
{
    [RegisterEvent]
    public static void AlEmpezarPartida(IntroBeginEvent _)
    {
        try { ResiduoManager.ReiniciarTodo(); } catch { }
    }

    /// <summary>Respaldo tras cada reunión: cualquier limo residual se limpia.</summary>
    [RegisterEvent]
    public static void AlEmpezarRonda(RoundStartEvent _)
    {
        try { ResiduoManager.ReiniciarTodo(); } catch { }
    }

    [RegisterEvent]
    public static void AlTerminarPartida(GameEndEvent _)
    {
        try { ResiduoManager.ReiniciarTodo(); } catch { }
    }
}
