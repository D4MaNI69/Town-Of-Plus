using System;
using Reactor.Networking.Attributes;
using Reactor.Networking.Rpc;
using TownOfPlus.Modules;
using TownOfPlus.Roles.Impostor.ImpostorSupport;

namespace TownOfPlus.Networking;

/// <summary>
///     RPCs del Cuervo. Todas validan que el remitente sea realmente un
///     Cuervo para evitar envíos maliciosos.
/// </summary>
public static class CuervoRpc
{
    private static bool RemitenteValido(PlayerControl? jugador)
    {
        // Anticheat de TOU Mira: los RPC custom en el LOBBY disparan el aviso
        // de "cheating". Las habilidades del Cuervo solo existen en partida.
        if (LobbyBehaviour.Instance != null)
        {
            return false;
        }

        return jugador != null && jugador.Data != null && jugador.Data.Role is CuervoRole;
    }

    /// <summary>Acecho: revela flechas hacia todos los vivos (solo al Cuervo).</summary>
    public static void EnviarAcecho(PlayerControl cuervo, float duracion)
    {
        try
        {
            RpcAcecho(cuervo, duracion);
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Cuervo] RPC Acecho no enviado: {ex.Message}");
        }
    }

    [MethodRpc((uint)TownOfPlusRpcCalls.CuervoAcecho, LocalHandling = RpcLocalHandling.Before)]
    public static void RpcAcecho(PlayerControl sender, float duracion)
    {
        if (!RemitenteValido(sender))
        {
            return;
        }

        CuervoManager.IniciarAcecho(sender, duracion);
    }

    /// <summary>
    ///     El HOST difunde el aviso de kill del Cuervo. Cada cliente decide
    ///     localmente si es impostor (y si es el propio Cuervo) para oír el
    ///     graznido, ver el aviso y/o la flecha.
    /// </summary>
    public static void EnviarAvisoKill(PlayerControl cuervo, PlayerControl victima, bool flecha)
    {
        try
        {
            // El remitente del RPC es el HOST (único que detecta y difunde el
            // kill); el Cuervo viaja como dato serializado.
            var host = PlayerControl.LocalPlayer;
            if (host == null)
            {
                return;
            }

            RpcAvisoKill(host, cuervo, victima, flecha);
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Cuervo] RPC AvisoKill no enviado: {ex.Message}");
        }
    }

    [MethodRpc((uint)TownOfPlusRpcCalls.CuervoAvisoKill, LocalHandling = RpcLocalHandling.Before)]
    public static void RpcAvisoKill(PlayerControl sender, PlayerControl cuervo,
        PlayerControl victima, bool flecha)
    {
        // El aviso SOLO puede venir del host (único que detecta el kill), así
        // que un cliente no puede falsificar avisos de asesinatos ajenos.
        if (AmongUsClient.Instance == null || sender == null ||
            sender.OwnerId != AmongUsClient.Instance.HostId)
        {
            return;
        }

        if (cuervo?.Data == null || cuervo.Data.Role is not CuervoRole)
        {
            return;
        }

        CuervoManager.AvisarKill(cuervo, victima, flecha);
    }
}
