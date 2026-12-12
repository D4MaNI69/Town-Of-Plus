using HarmonyLib;
using TownOfPlus.Modules;
using TownOfUs.Buttons.Modifiers;

namespace TownOfPlus.Patches;

/// <summary>
///     Parches de «MEJORES → Mejores Reuniones».
///
///     Durante la primera ronda (antes de la primera reunión) se bloquean:
///       · El botón de emergencia del mapa (consola + minijuego).
///       · El RPC de reporte sin cuerpo (CmdReportDeadBody con target null).
///       · Cualquier StartMeeting explícito sin cuerpo (Button Barry, atajo
///         de anfitrión de TOU Mira...).
///
///     Reportar un cuerpo (target != null) NUNCA se bloquea: es la única forma
///     de convocar esa primera reunión con el ajuste activo.
/// </summary>
[HarmonyPatch]
public static class MejoresReunionesPatches
{
    private static bool Bloquear => MejoresReunionesManager.DebeBloquearReuniones;

    /// <summary>Si la consola es el botón de emergencia del mapa.</summary>
    private static bool EsBotonDeReunion(SystemConsole console)
    {
        try
        {
            return console != null &&
                   console.MinigamePrefab != null &&
                   console.MinigamePrefab.TryCast<EmergencyMinigame>() != null;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    ///     La consola del botón de emergencia se muestra como NO usable para
    ///     todos mientras dure la primera ronda.
    /// </summary>
    [HarmonyPatch(typeof(SystemConsole), nameof(SystemConsole.CanUse))]
    [HarmonyPostfix]
    public static void EmergencyConsoleCanUsePostfix(
        SystemConsole __instance,
        ref bool canUse,
        ref bool couldUse)
    {
        if (!Bloquear || !EsBotonDeReunion(__instance))
        {
            return;
        }

        canUse = false;
        couldUse = false;
    }

    /// <summary>
    ///     Si por cualquier motivo el minijuego de emergencia llega a abrirse,
    ///     se cierra inmediatamente.
    /// </summary>
    [HarmonyPatch(typeof(EmergencyMinigame), nameof(EmergencyMinigame.Begin))]
    [HarmonyPrefix]
    public static bool EmergencyMinigameBeginPrefix(EmergencyMinigame __instance)
    {
        if (!Bloquear)
        {
            return true;
        }

        try
        {
            __instance.Close();
        }
        catch
        {
            // Si el minijuego aún no puede cerrarse, el bloqueo del RPC de
            // abajo evita igualmente que la reunión se convoque.
        }

        return false;
    }

    /// <summary>
    ///     Bloquea el reporte sin cuerpo (botón de emergencia) en el cliente
    ///     que lo pulsa. Los reportes de cuerpo reales pasan siempre.
    /// </summary>
    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.CmdReportDeadBody))]
    [HarmonyPrefix]
    public static bool CmdReportDeadBodyPrefix([HarmonyArgument(0)] NetworkedPlayerInfo? target)
    {
        return target != null || !Bloquear;
    }

    /// <summary>
    ///     Bloquea cualquier StartMeeting explícito que no venga de un cuerpo:
    ///     Button Barry, el atajo de anfitrión de TOU Mira, etc.
    /// </summary>
    [HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.RpcStartMeeting))]
    [HarmonyPrefix]
    public static bool RpcStartMeetingPrefix([HarmonyArgument(0)] NetworkedPlayerInfo? info)
    {
        return info != null || !Bloquear;
    }

    /// <summary>
    ///     El botón de Button Barry no convoca la reunión durante la primera
    ///     ronda (se corta antes de abrir la sala de reunión).
    /// </summary>
    [HarmonyPatch(typeof(BarryButton), nameof(BarryButton.CallButtonBarry))]
    [HarmonyPrefix]
    public static bool BarryCallButtonPrefix()
    {
        return !Bloquear;
    }

    /// <summary>El botón de Button Barry se muestra deshabilitado.</summary>
    [HarmonyPatch(typeof(BarryButton), nameof(BarryButton.CanUse))]
    [HarmonyPostfix]
    public static void BarryCanUsePostfix(ref bool __result)
    {
        if (Bloquear)
        {
            __result = false;
        }
    }
}
