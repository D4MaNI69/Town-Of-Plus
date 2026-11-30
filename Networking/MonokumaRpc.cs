using System;
using Reactor.Networking.Attributes;
using Reactor.Networking.Rpc;
using TownOfPlus.Modules;
using TownOfPlus.Roles.Neutral.NeutralKilling;

namespace TownOfPlus.Networking;

/// <summary>
///     RPCs del Monokuma. Solo el Monokuma puede pedir Culpar y solo el
///     culpable puede pedir Matar; el resto de clientes únicamente registra el
///     estado y deja que el RPC de cambio de rol / asesinato de TOU Mira haga
///     el efecto real.
/// </summary>
public static class MonokumaRpc
{
    private static bool EnPartida()
    {
        return LobbyBehaviour.Instance == null;
    }

    /// <summary>El Monokuma convierte a un jugador vivo en su culpable.</summary>
    public static void EnviarCulpar(PlayerControl monokuma, PlayerControl objetivo)
    {
        try
        {
            // El rol anterior se captura ANTES de convertir al culpable y
            // viaja en el RPC: así todos los clientes lo guardan igual aunque
            // el RpcChangeRole del host llegue antes o después.
            var rolAnterior = objetivo?.Data?.Role != null
                ? (ushort)objetivo.Data.Role.Role
                : MonokumaManager.RolNinguno;

            RpcCulpar(monokuma, objetivo, rolAnterior);
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Monokuma] RPC Culpar no enviado: {ex.Message}");
        }
    }

    [MethodRpc((uint)TownOfPlusRpcCalls.MonokumaCulpar, LocalHandling = RpcLocalHandling.Before)]
    public static void RpcCulpar(PlayerControl sender, PlayerControl objetivo, ushort rolAnterior)
    {
        if (!EnPartida())
        {
            return;
        }

        if (sender?.Data == null || objetivo?.Data == null)
        {
            return;
        }

        if (sender.Data.Role is not MonokumaRole)
        {
            return;
        }

        if (sender.Data.IsDead || objetivo.Data.IsDead || objetivo.Data.Disconnected)
        {
            return;
        }

        if (objetivo == sender || objetivo.Data.Role is MonokumaRole)
        {
            return;
        }

        if (MonokumaManager.CulparUsado)
        {
            return;
        }

        MonokumaManager.AplicarCulpar(sender, objetivo, rolAnterior);
    }

    /// <summary>El culpable usa su único Matar.</summary>
    public static void EnviarMatar(PlayerControl culpable, PlayerControl objetivo)
    {
        try
        {
            RpcMatar(culpable, objetivo);
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Monokuma] RPC Matar no enviado: {ex.Message}");
        }
    }

    [MethodRpc((uint)TownOfPlusRpcCalls.MonokumaMatar, LocalHandling = RpcLocalHandling.Before)]
    public static void RpcMatar(PlayerControl sender, PlayerControl objetivo)
    {
        if (!EnPartida())
        {
            return;
        }

        if (sender?.Data == null || objetivo?.Data == null)
        {
            return;
        }

        if (!MonokumaManager.EsCulpable(sender))
        {
            return;
        }

        if (sender.Data.IsDead || objetivo.Data.IsDead || objetivo.Data.Disconnected)
        {
            return;
        }

        if (objetivo == sender || MonokumaManager.EsMonokuma(objetivo))
        {
            return;
        }

        if (MonokumaManager.MatarUsado)
        {
            return;
        }

        MonokumaManager.AplicarMatar(sender, objetivo);
    }
}
