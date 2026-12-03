using System;
using Reactor.Networking.Attributes;
using Reactor.Networking.Rpc;
using TownOfPlus.Modules;

namespace TownOfPlus.Networking;

/// <summary>
///     RPC del Analista. El HOST es la autoridad:
///     <list type="number">
///         <item>El cliente del Analista pide indagar un jugador.</item>
///         <item>El host genera/reutiliza el código, hace la tirada de riesgo y
///               difunde el resultado (código + si murió).</item>
///     </list>
///     Solo el Analista local dibuja el PNG y el código sobre el nombre.
/// </summary>
public static class AnalistaRpc
{
    public static void EnviarSolicitarIndagar(PlayerControl analista, byte targetId)
    {
        try
        {
            if (AmongUsClient.Instance.AmHost)
            {
                AnalistaManager.ProcesarSolicitud(analista, targetId);
                return;
            }

            RpcSolicitarIndagar(analista, targetId);
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning($"[Analista] Peticion no enviada: {ex.Message}");
        }
    }

    [MethodRpc((uint)TownOfPlusRpcCalls.AnalistaSolicitarIndagar, LocalHandling = RpcLocalHandling.None)]
    public static void RpcSolicitarIndagar(PlayerControl analista, byte targetId)
    {
        if (!AmongUsClient.Instance.AmHost)
        {
            return;
        }

        AnalistaManager.ProcesarSolicitud(analista, targetId);
    }

    public static void EnviarResultado(PlayerControl analista, byte targetId, string codigo, bool murio)
    {
        try
        {
            RpcResultado(analista, targetId, codigo, murio ? 1 : 0);
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning($"[Analista] Resultado no enviado: {ex.Message}");
        }
    }

    [MethodRpc((uint)TownOfPlusRpcCalls.AnalistaResultado, LocalHandling = RpcLocalHandling.None)]
    public static void RpcResultado(PlayerControl analista, byte targetId, string codigo, int murio)
    {
        if (analista == null)
        {
            return;
        }

        AnalistaManager.AplicarResultado(analista, targetId, codigo, murio != 0);
    }
}
