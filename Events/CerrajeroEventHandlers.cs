using HarmonyLib;
using MiraAPI.Events.Vanilla.Meeting;
using TownOfPlus.Modules;

namespace TownOfPlus.Events;

/// <summary>
///     Conversión a Afterlife estilo Haunter/Spectre de TOU Mira:
///     ExileController.WrapUp (fin de reunión) → solo el HOST elige un muerto
///     elegible y lo convierte por RPC (AfterlifeManager).
///     Los roles afterlife NO se asignan al inicio ni al morir directamente.
///     TOU Mira engancha además el EjectionEvent (expulsión): se añade como
///     segundo disparador para no perder ninguna oportunidad de conversión.
/// </summary>
[HarmonyPatch(typeof(ExileController), nameof(ExileController.WrapUp))]
public static class AfterlifeWrapUpPatch
{
    public static void Postfix()
    {
        try
        {
            AfterlifeManager.AlWrapUp();
        }
        catch
        {
            // Nunca romper el WrapUp por un error del rol.
        }
    }
}

/// <summary>
///     Expulsión por votación: NO se convierte durante la reunión ni la
///     animación. Se registra al expulsado como PENDIENTE y el afterlife se
///     asigna 1 segundo después de arrancar el round siguiente
///     (RoundStartEvent → AfterlifeManager.ProcesarExiliosPendientes).
///     Esto evita interferir con victorias por expulsión (Jester/Kamikaze) y
///     con el HUD de la reunión.
/// </summary>
public static class AfterlifeEjectionEvents
{
    [MiraAPI.Events.RegisterEvent]
    public static void AlEyeccion(EjectionEvent ev)
    {
        try
        {
            var exiliado = ev.ExileController?.initData?.networkedPlayer?.Object;
            if (exiliado != null)
            {
                AfterlifeManager.RegistrarExilioPendiente(exiliado);
            }
        }
        catch
        {
            // Nunca romper la expulsión por un error del rol.
        }
    }
}
