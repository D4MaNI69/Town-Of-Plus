using System;
using Reactor.Networking.Attributes;
using Reactor.Networking.Rpc;
using TownOfPlus.Modules;

namespace TownOfPlus.Networking;

/// <summary>
///     RPC de «MEJORES → Mejores Reuniones».
///
///     El host avisa a todos de que la primera reunión de la partida ya ocurrió.
///     Es necesario para los jugadores que entran a mitad de partida: sin este
///     aviso, su cliente creería que sigue en la primera ronda y mantendría el
///     botón de emergencia bloqueado hasta la siguiente reunión.
/// </summary>
public static class MejoresReunionesRpc
{
    public static void DifundirPrimeraReunionOcurrida()
    {
        try
        {
            if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost)
            {
                return;
            }

            RpcPrimeraReunionOcurrida(PlayerControl.LocalPlayer);
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[MejoresReuniones] No se pudo sincronizar el estado: {ex.Message}");
        }
    }

    [MethodRpc((uint)TownOfPlusRpcCalls.ReunionInicialEstado, LocalHandling = RpcLocalHandling.Before)]
    public static void RpcPrimeraReunionOcurrida(PlayerControl sender)
    {
        try
        {
            MejoresReunionesManager.MarcarPrimeraReunion();
        }
        catch
        {
            // Nunca romper la sincronización por un error del ajuste.
        }
    }
}
