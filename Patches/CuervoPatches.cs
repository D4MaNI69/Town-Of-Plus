using HarmonyLib;
using MiraAPI.Events;
using MiraAPI.Events.Vanilla.Gameplay;
using MiraAPI.Events.Vanilla.Meeting;
using MiraAPI.GameOptions;
using TownOfPlus.Modules;
using TownOfPlus.Networking;
using TownOfPlus.Options.Impostor.ImpostorSupport;
using TownOfPlus.Roles.Impostor.ImpostorSupport;

namespace TownOfPlus.Patches;

/// <summary>
///     Detecta el kill vanilla del Cuervo en el HOST y difunde el aviso a
///     todos los clientes. Solo el host emite el RPC para que el aviso se
///     produzca una única vez por asesinato.
/// </summary>
public static class CuervoKillEvents
{
    [RegisterEvent]
    public static void AlAsesinar(AfterMurderEvent @event)
    {
        try
        {
            if (!AmongUsClient.Instance.AmHost)
            {
                return;
            }

            var cuervo = @event.Source;
            var victima = @event.Target;
            if (cuervo?.Data?.Role is not CuervoRole || victima == null)
            {
                return;
            }

            // Blindaje contra un doble disparo del evento en el mismo kill.
            if (!CuervoManager.RegistrarKill(cuervo.PlayerId, victima.PlayerId))
            {
                return;
            }

            var flecha = false;
            try
            {
                flecha = OptionGroupSingleton<CuervoOptions>.Instance.ImpostoresVenCuervo.Value;
            }
            catch
            {
                // Sin opciones: por defecto No.
            }

            CuervoRpc.EnviarAvisoKill(cuervo, victima, flecha);
        }
        catch
        {
            // El aviso nunca debe romper un asesinato.
        }
    }
}

/// <summary>
///     Reloj del rol: flechas de Acecho y del aviso de kill. Se engancha al
///     PlayerControl.FixedUpdate y solo corre UNA vez por frame (jugador local).
/// </summary>
[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.FixedUpdate))]
public static class CuervoTickPatch
{
    public static void Postfix(PlayerControl __instance)
    {
        var local = PlayerControl.LocalPlayer;
        if (__instance == null || local == null || __instance.PlayerId != local.PlayerId)
        {
            return;
        }

        try
        {
            CuervoManager.Actualizar();
        }
        catch
        {
            // Un tick del rol nunca debe romper la física.
        }
    }
}

/// <summary>Al empezar una reunión: Acecho y flechas del aviso se limpian.</summary>
public static class CuervoReunionEvents
{
    [RegisterEvent]
    public static void AlIniciarReunion(StartMeetingEvent _)
    {
        try
        {
            CuervoManager.TerminarAcecho();
            CuervoManager.LimpiarFlechasKill();
        }
        catch
        {
            // Nunca romper la reunión por un error del rol.
        }
    }
}

/// <summary>
///     Ciclo de vida: al empezar/terminar partida se borran flechas y estados
///     para que nada del Cuervo se cuele en la pantalla de intro o de final.
/// </summary>
public static class CuervoCicloVidaEvents
{
    [RegisterEvent]
    public static void AlEmpezarPartida(IntroBeginEvent _)
    {
        try
        {
            CuervoManager.ReiniciarPartida();
        }
        catch
        {
            // Cosmético: nunca romper la intro.
        }
    }

    [RegisterEvent]
    public static void AlTerminarPartida(GameEndEvent _)
    {
        try
        {
            CuervoManager.ReiniciarPartida();
        }
        catch
        {
            // Cosmético: nunca romper el final de partida.
        }
    }
}
