using MiraAPI.Events;
using MiraAPI.Events.Vanilla.Gameplay;
using MiraAPI.Events.Vanilla.Player;
using MiraAPI.GameOptions;
using TownOfPlus.Modules;
using TownOfUs.Options;

namespace TownOfPlus.Events;

/// <summary>
///     Eventos centrales de los roles afterlife de Town Of Plus+:
///     · PlayerDeathEvent (host) → asignación INMEDIATA: kill de ronda y
///       adivinado/ejecutado en reunión se tiran 1 s después de morir; la
///       expulsión por votos se aparca hasta 1 s después del round siguiente.
///     · RoundStartEvent (TriggeredByIntro = false) → procesa los expulsados
///       pendientes, cuando la reunión y la animación de expulsión ya
///       terminaron de verdad.
///     · IntroBeginEvent / GameEndEvent → reset del estado por partida.
///     · IntroBeginEvent / PlayerJoinEvent (host) → fuerza la opción de TOU
///       Mira «Los muertos conocen roles» a FALSE: ningún fantasma (incluidos
///       los afterlife) puede ver los roles de los vivos.
/// </summary>
public static class AfterlifeEventHandlers
{
    [RegisterEvent]
    public static void AlMorir(PlayerDeathEvent ev)
    {
        AfterlifeManager.AlMorir(ev.Player, ev.DeathReason);
    }

    [RegisterEvent]
    public static void AlEmpezarRonda(RoundStartEvent ev)
    {
        try
        {
            // Refuerzo en cada arranque de round: si alguna sincronización de
            // opciones volvió a activar «los muertos conocen roles», se apaga.
            ForzarMuertosSinRoles();

            if (!ev.TriggeredByIntro)
            {
                AfterlifeManager.ProcesarExiliosPendientes();
            }
        }
        catch
        {
            // Nunca romper el arranque del round por un error del afterlife.
        }
    }

    [RegisterEvent]
    public static void AlEmpezarPartida(IntroBeginEvent ev)
    {
        try
        {
            AfterlifeManager.ReiniciarPartida();
            ForzarMuertosSinRoles();
        }
        catch
        {
            // Nunca romper el inicio de partida por un error del afterlife.
        }
    }

    [RegisterEvent]
    public static void AlTerminarPartida(GameEndEvent ev)
    {
        try
        {
            AfterlifeManager.ReiniciarPartida();
        }
        catch
        {
            // Nunca romper el fin de partida por un error del afterlife.
        }
    }

    [RegisterEvent]
    public static void AlEntrarJugador(PlayerJoinEvent ev)
    {
        // Un cliente que entra después de forzarse la opción debe recibir el
        // mismo valor: si no, volvería a ver los roles de los vivos al morir.
        ForzarMuertosSinRoles();
    }

    /// <summary>
    ///     Fuerza «Los muertos conocen roles» = FALSE en el host y lo difunde
    ///     por RPC. Es la opción central de TOU Mira que decide si los
    ///     fantasmas ven roles/chat de roles.
    /// </summary>
    private static void ForzarMuertosSinRoles()
    {
        try
        {
            if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost)
            {
                return;
            }

            var opcion = OptionGroupSingleton<PostmortemOptions>.Instance.TheDeadKnow;
            if (opcion.Value)
            {
                opcion.SetValue(false);
            }
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Afterlife] No se pudo forzar TheDeadKnow=false: {ex.Message}");
        }
    }
}
