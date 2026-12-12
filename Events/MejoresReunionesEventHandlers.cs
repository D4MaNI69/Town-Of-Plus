using MiraAPI.Events;
using MiraAPI.Events.Vanilla.Gameplay;
using MiraAPI.Events.Vanilla.Meeting;
using MiraAPI.Events.Vanilla.Player;
using TownOfPlus.Modules;
using TownOfPlus.Networking;

namespace TownOfPlus.Events;

/// <summary>
///     Eventos de «MEJORES → Mejores Reuniones».
///
///     · IntroBeginEvent / GameEndEvent → resetean la partida: la primera
///       ronda vuelve a estar bloqueada.
///     · StartMeetingEvent → la primera reunión ya ocurrió: se desbloquean los
///       botones para todas las reuniones posteriores.
///     · ReportBodyEvent → si se intenta convocar una reunión SIN cuerpo
///       (botón de emergencia), se cancela en el host (autoritativo).
///     · PlayerJoinEvent → un cliente que entra a mitad de partida recibe el
///       estado por RPC para que su botón no quede bloqueado de más.
/// </summary>
public static class MejoresReunionesEventHandlers
{
    [RegisterEvent]
    public static void AlEmpezarPartida(IntroBeginEvent _)
    {
        try
        {
            MejoresReunionesManager.ReiniciarPartida();
        }
        catch
        {
            // Nunca romper el inicio de partida por este ajuste.
        }
    }

    [RegisterEvent]
    public static void AlTerminarPartida(GameEndEvent _)
    {
        try
        {
            MejoresReunionesManager.ReiniciarPartida();
        }
        catch
        {
            // Nunca romper el fin de partida por este ajuste.
        }
    }

    [RegisterEvent]
    public static void AlIniciarReunion(StartMeetingEvent _)
    {
        try
        {
            MejoresReunionesManager.MarcarPrimeraReunion();
        }
        catch
        {
            // Nunca romper la reunión por este ajuste.
        }
    }

    [RegisterEvent]
    public static void AlReportarCuerpo(ReportBodyEvent @event)
    {
        try
        {
            // Target == null significa reunión de emergencia (sin cuerpo).
            // Los reportes de cuerpo reales (Target != null) siempre pasan.
            if (@event.Target == null && MejoresReunionesManager.DebeBloquearReuniones)
            {
                @event.Cancel();
            }
        }
        catch
        {
            // Nunca romper un reporte por este ajuste.
        }
    }

    [RegisterEvent]
    public static void AlEntrarJugador(PlayerJoinEvent _)
    {
        try
        {
            if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost)
            {
                return;
            }

            // Si la primera reunión ya ocurrió, el que entra tarde debe saberlo
            // para no quedarse con el botón bloqueado hasta la siguiente.
            if (MejoresReunionesManager.PrimeraReunionOcurrida)
            {
                MejoresReunionesRpc.DifundirPrimeraReunionOcurrida();
            }
        }
        catch
        {
            // Nunca romper la entrada de un jugador por este ajuste.
        }
    }
}
