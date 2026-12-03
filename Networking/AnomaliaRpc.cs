using System;
using System.Linq;
using MiraAPI.Utilities;
using Reactor.Networking.Attributes;
using Reactor.Networking.Rpc;
using TownOfPlus.Modules;
using UnityEngine;

namespace TownOfPlus.Networking;

/// <summary>
///     RPCs de la Anomalía.
///     Flujo:
///     1) El cliente del atacante detecta un intento válido (kill o botón
///        dirigido) contra la Anomalía y pide al HOST la conversión.
///     2) El HOST valida, elige el rol aleatorio de la facción del atacante y
///        aplica el cambio con RpcChangeRole (canal oficial de TOU Mira).
///     3) Se difunde un aviso; solo la Anomalía convertida muestra la
///        notificación local.
/// </summary>
public static class AnomaliaRpc
{
    /// <summary>
    ///     Punto de entrada del cliente atacante. Si ya somos el host se
    ///     resuelve directamente; si no, se envía la petición por RPC.
    /// </summary>
    public static void SolicitarConversion(PlayerControl atacante, byte anomaliaId)
    {
        try
        {
            if (AmongUsClient.Instance == null || atacante == null)
            {
                return;
            }

            if (AmongUsClient.Instance.AmHost)
            {
                AnomaliaManager.IntentarConvertir(BuscarJugador(anomaliaId), atacante);
                return;
            }

            RpcSolicitarConversion(atacante, anomaliaId);
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Anomalia] Petición de conversión no enviada: {ex.Message}");
        }
    }

    /// <summary>
    ///     Petición de conversión (cliente → host). El primer parámetro es el
    ///     objeto del atacante (el jugador que hizo el intento).
    /// </summary>
    [MethodRpc((uint)TownOfPlusRpcCalls.AnomaliaSolicitarConversion, LocalHandling = RpcLocalHandling.None)]
    public static void RpcSolicitarConversion(PlayerControl atacante, byte anomaliaId)
    {
        if (atacante == null || AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost)
        {
            return;
        }

        AnomaliaManager.IntentarConvertir(BuscarJugador(anomaliaId), atacante);
    }

    /// <summary>
    ///     Aviso de conversión difundido por el host. Solo la Anomalía
    ///     convertida (su dueño) muestra la notificación; el resto de
    ///     clientes solo se sincroniza con el RpcChangeRole.
    /// </summary>
    [MethodRpc((uint)TownOfPlusRpcCalls.AnomaliaConvertida, LocalHandling = RpcLocalHandling.Before)]
    public static void RpcAnunciarConversion(PlayerControl anomalia)
    {
        if (anomalia?.Data == null || !anomalia.AmOwner)
        {
            return;
        }

        try
        {
            Helpers.CreateAndShowNotification(
                "<b>¡Has sido alterado!</b>\n" +
                "ahora tienes un rol ",
                Color.white, new Vector3(0f, 1f, -20f),
                spr: TownOfPlus.Assets.TownofplusAssets.AnomaliaIcon.LoadAsset());
        }
        catch
        {
            // Sin notificación no pasa nada.
        }
    }

    private static PlayerControl? BuscarJugador(byte playerId)
    {
        try
        {
            return PlayerControl.AllPlayerControls.ToArray()
                .FirstOrDefault(p => p != null && p.PlayerId == playerId);
        }
        catch
        {
            return null;
        }
    }
}
