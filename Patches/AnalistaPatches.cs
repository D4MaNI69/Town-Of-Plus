using HarmonyLib;
using MiraAPI.Events.Vanilla.Gameplay;
using TownOfPlus.Modules;

namespace TownOfPlus.Patches;

public static class AnalistaEventos
{
    [MiraAPI.Events.RegisterEvent]
    public static void AlEmpezarRonda(RoundStartEvent @event)
    {
        try
        {
            AnalistaManager.ChequearNuevaPartida();
        }
        catch
        {
        }
    }
}

/// <summary>
///     Al empezar cada reunión se reinicia el contador de usos de Indagar
///     (el riesgo es por uso DENTRO de cada reunión).
/// </summary>
[HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Start))]
public static class AnalistaReunionStartPatch
{
    public static void Postfix()
    {
        try
        {
            AnalistaManager.AlIniciarReunion();
        }
        catch
        {
        }
    }
}

/// <summary>
///     Cada frame de reunión: mantiene los PNG + códigos de los jugadores que
///     el Analista local ya indagó y oculta los botones de esos jugadores.
/// </summary>
[HarmonyPatch(typeof(MeetingHud), nameof(MeetingHud.Update))]
public static class AnalistaReunionUpdatePatch
{
    public static void Postfix()
    {
        try
        {
            AnalistaManager.ActualizarOverlaysReunion();
        }
        catch
        {
            // Nunca romper el HUD de la reunión.
        }
    }
}

/// <summary>Al cerrar la reunión se limpian usos y overlays; los códigos quedan.</summary>
[HarmonyPatch(typeof(ExileController), nameof(ExileController.WrapUp))]
public static class AnalistaWrapUpPatch
{
    public static void Postfix()
    {
        try
        {
            AnalistaManager.AlTerminarReunion();
        }
        catch
        {
        }
    }
}

[HarmonyPatch(typeof(AmongUsClient), nameof(AmongUsClient.OnGameEnd))]
public static class AnalistaGameEndPatch
{
    public static void Postfix()
    {
        try
        {
            AnalistaManager.ResetEntrePartidas();
        }
        catch
        {
        }
    }
}
