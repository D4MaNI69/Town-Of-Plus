using System;
using System.Reflection;
using MiraAPI.Events;
using MiraAPI.Events.Mira;
using MiraAPI.Events.Vanilla.Gameplay;
using MiraAPI.Hud;
using TownOfPlus.Modules;
using TownOfPlus.Networking;

namespace TownOfPlus.Patches;

/// <summary>Ciclo de vida del estado de la Anomalía (partida).</summary>
public static class AnomaliaCicloVidaEvents
{
    [RegisterEvent]
    public static void AlEmpezarPartida(IntroBeginEvent _)
    {
        try { AnomaliaManager.ReiniciarPartida(); } catch { }
    }

    [RegisterEvent]
    public static void AlTerminarPartida(GameEndEvent _)
    {
        try { AnomaliaManager.ReiniciarPartida(); } catch { }
    }
}

/// <summary>
///     Inmunidad y conversión de la Anomalía:
///     - Kills: BeforeMurderEvent (vanilla, cuchillo custom y meeting murder).
///     - Botones MiraAPI: MiraButtonClickEvent (Town Of Us, Town Of Plus y
///       soft-compat Divani), resolviendo el objetivo por reflexión.
///     El efecto se CANCELA siempre; el host aplica la conversión y los
///     clientes atacantes solo la piden por RPC.
/// </summary>
public static class AnomaliaInteraccionEvents
{
    /// <summary>
    ///     Cualquier intento de asesinato contra la Anomalía se cancela. Si el
    ///     intento lo originó este cliente, se pide al host la conversión.
    /// </summary>
    [RegisterEvent]
    public static void AlIntentarAsesinar(BeforeMurderEvent @event)
    {
        try
        {
            var anomalia = @event?.Target;
            if (anomalia == null || @event!.IsCancelled || !AnomaliaManager.EsInmune(anomalia))
            {
                return;
            }

            var atacante = @event!.Source;
            if (atacante?.Data == null || atacante == anomalia)
            {
                return;
            }

            // El intento se detecta pero NO se aplica (ni muerte ni efecto).
            @event.Cancel();

            // Si ya hay una conversión en espera, se sigue cancelando la
            // interacción pero no se vuelve a disparar la conversión.
            if (!AnomaliaManager.PuedeConvertirse(anomalia))
            {
                return;
            }

            if (AnomaliaManager.EsHost)
            {
                AnomaliaManager.IntentarConvertir(anomalia, atacante);
            }
            else if (atacante.AmOwner)
            {
                // En kills custom el cliente atacante cancela el RPC de muerte:
                // hay que pedir explícitamente la conversión al host.
                AnomaliaRpc.SolicitarConversion(atacante, anomalia!.PlayerId);
            }
        }
        catch { }
    }

    /// <summary>
    ///     Cualquier botón MiraAPI dirigido a la Anomalía se cancela (sin
    ///     habilidad, sin cooldown ni gasto de usos) y se pide la conversión.
    /// </summary>
    [RegisterEvent]
    public static void AlHacerClicBoton(MiraButtonClickEvent @event)
    {
        try
        {
            var boton = @event?.Button;
            if (boton == null || @event!.IsCancelled || !boton.CanClick())
            {
                return;
            }

            var objetivo = ResolverObjetivoJugador(boton);
            if (!AnomaliaManager.EsInmune(objetivo))
            {
                return;
            }

            var atacante = PlayerControl.LocalPlayer;
            if (atacante?.Data == null || atacante == objetivo)
            {
                return;
            }

            @event!.Cancel();

            // Si ya hay una conversión en espera, se sigue cancelando la
            // habilidad pero no se vuelve a disparar la conversión.
            if (!AnomaliaManager.PuedeConvertirse(objetivo))
            {
                return;
            }

            if (AnomaliaManager.EsHost)
            {
                AnomaliaManager.IntentarConvertir(objetivo, atacante);
            }
            else
            {
                AnomaliaRpc.SolicitarConversion(atacante, objetivo!.PlayerId);
            }
        }
        catch { }
    }

    /// <summary>
    ///     Resuelve el objetivo de un CustomActionButton por reflexión: busca
    ///     una propiedad (o campo) llamada "Target" cuyo tipo sea asignable a
    ///     PlayerControl, cubriendo los botones de TOU, Town Of Plus y Divani.
    /// </summary>
    private static PlayerControl? ResolverObjetivoJugador(CustomActionButton boton)
    {
        const BindingFlags flags =
            BindingFlags.Public | BindingFlags.NonPublic | BindingFlags.Instance;

        for (var tipo = boton.GetType(); tipo != null; tipo = tipo.BaseType)
        {
            try
            {
                var propiedad = tipo.GetProperty("Target", flags);
                if (propiedad != null &&
                    typeof(PlayerControl).IsAssignableFrom(propiedad.PropertyType))
                {
                    return propiedad.GetValue(boton) as PlayerControl;
                }

                var campo = tipo.GetField("Target", flags);
                if (campo != null &&
                    typeof(PlayerControl).IsAssignableFrom(campo.FieldType))
                {
                    return campo.GetValue(boton) as PlayerControl;
                }
            }
            catch
            {
                return null;
            }
        }

        return null;
    }
}
