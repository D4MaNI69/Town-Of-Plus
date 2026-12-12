using HarmonyLib;
using MiraAPI.Events;
using MiraAPI.Events.Vanilla.Gameplay;
using MiraAPI.Events.Vanilla.Meeting;
using TownOfPlus.Modules;

namespace TownOfPlus.Events;

/// <summary>
///     Fallback del Eco (afterlife crew) en el WrapUp. La vía principal es la
///     asignación INMEDIATA al morir (AfterlifeManager) y admite cualquier tipo
///     de muerte; este patch solo cubre muertes que no hayan pasado por ella,
///     respetando los sliders (# DE ROL y PROBABILIDAD %) y sin tocar muertes
///     ya procesadas. Los Ecos ya existentes se reúnen junto a su ancla tras la
///     reunión (esto ocurre SIEMPRE, aunque hoy no se asigne ningún Eco nuevo).
/// </summary>
[HarmonyPatch(typeof(ExileController), nameof(ExileController.WrapUp))]
public static class EcoWrapUpPatch
{
    public static void Postfix()
    {
        try
        {
            var soyHost = AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost;
            if (soyHost && EcoManager.PuedeAsignarseEco())
            {
                foreach (var candidato in EcoManager.CandidatosEco())
                {
                    // El rol se crea primero; el ancla se busca después.
                    if (EcoManager.ConvertirEco(candidato))
                    {
                        break;
                    }
                }
            }
        }
        catch
        {
            // Nunca romper el WrapUp por el Eco.
        }

        try
        {
            EcoManager.ReunirTrasReunion();
        }
        catch
        {
            // Nunca romper el WrapUp por el Eco.
        }
    }
}
