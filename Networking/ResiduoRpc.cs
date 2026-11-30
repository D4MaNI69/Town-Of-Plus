using System;
using Hazel;
using Reactor.Networking.Attributes;
using Reactor.Networking.Extensions;
using Reactor.Networking.Rpc;
using TownOfPlus.Modules;
using TownOfPlus.Roles.Impostor.ImpostorKilling;
using UnityEngine;

namespace TownOfPlus.Networking;

/// <summary>
///     RPCs del Residuo.
///     <para>· 453 DejarCuerpo: cliente → host (pide dejar el cuerpo en un ducto).</para>
///     <para>· 454 Inicio: host → todos (crea el limo).</para>
///     <para>· 455 Movimiento: dueño → todos, UNRELIABLE (posición del limo).</para>
///     <para>· 456 Victima: host → todos (víctima válida actual o 255).</para>
///     <para>· 457 Fin: host → todos (explosión, fin del limo y kill).</para>
///     Todas las llamadas se bloquean en el lobby: el anticheat de TOU Mira
///     marca los RPC custom en lobby como cheating.
/// </summary>
public static class ResiduoRpc
{
    private static bool EnPartida() => LobbyBehaviour.Instance == null;

    // ── PEDIR DEJAR EL CUERPO (cliente → host) ───────────────────────────────

    public static void EnviarDejarCuerpo(PlayerControl residuo, int ventId)
    {
        try
        {
            RpcDejarCuerpo(residuo, ventId);
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Residuo] RPC DejarCuerpo no enviado: {ex.Message}");
        }
    }

    [MethodRpc((uint)TownOfPlusRpcCalls.ResiduoDejarCuerpo, LocalHandling = RpcLocalHandling.Before)]
    public static void RpcDejarCuerpo(PlayerControl residuo, int ventId)
    {
        if (!EnPartida() || AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost)
        {
            return;
        }

        ResiduoManager.HostSolicitarInicio(residuo, ventId);
    }

    // ── INICIO DEL LIMO (host → todos) ───────────────────────────────────────

    public static void EnviarInicio(PlayerControl residuo, int ventId, Vector2 posicion, float duracion)
    {
        try
        {
            RpcInicio(residuo, ventId, posicion, duracion);
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Residuo] RPC Inicio no enviado: {ex.Message}");
        }
    }

    [MethodRpc((uint)TownOfPlusRpcCalls.ResiduoInicio, LocalHandling = RpcLocalHandling.Before)]
    public static void RpcInicio(PlayerControl residuo, int ventId, Vector2 posicion, float duracion)
    {
        if (!EnPartida() || residuo?.Data == null || residuo.Data.IsDead ||
            residuo.Data.Role is not ResiduoRole)
        {
            return;
        }

        ResiduoManager.IniciarLocal(residuo.PlayerId, ventId, posicion, duracion);
    }

    // ── VÍCTIMA VÁLIDA (host → todos) ────────────────────────────────────────

    public static void EnviarVictima(PlayerControl residuo, byte victima)
    {
        try
        {
            RpcVictima(residuo, victima);
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Residuo] RPC Victima no enviado: {ex.Message}");
        }
    }

    [MethodRpc((uint)TownOfPlusRpcCalls.ResiduoVictima, LocalHandling = RpcLocalHandling.Before)]
    public static void RpcVictima(PlayerControl residuo, byte victima)
    {
        if (!EnPartida() || residuo?.Data == null ||
            !ResiduoManager.ActivoPara(residuo.PlayerId))
        {
            return;
        }

        ResiduoManager.AplicarVictima(residuo.PlayerId, victima);
    }

    // ── FIN DEL LIMO (host → todos) ──────────────────────────────────────────

    public static void EnviarFin(PlayerControl? residuo, byte ownerId, byte victima, Vector2 posicion)
    {
        try
        {
            // Si el Residuo ya no existe (desconexión), se usa el jugador local
            // del host como portador: el handler solo necesita el ownerId.
            var portador = residuo != null && residuo.Data != null && !residuo.Data.Disconnected
                ? residuo
                : PlayerControl.LocalPlayer;
            if (portador == null)
            {
                return;
            }

            RpcFin(portador, ownerId, victima, posicion);
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Residuo] RPC Fin no enviado: {ex.Message}");
        }
    }

    [MethodRpc((uint)TownOfPlusRpcCalls.ResiduoFin, LocalHandling = RpcLocalHandling.Before)]
    public static void RpcFin(PlayerControl portador, byte ownerId, byte victima, Vector2 posicion)
    {
        if (!EnPartida())
        {
            return;
        }

        ResiduoManager.FinalizarLocal(ownerId, victima, posicion);
    }

    // ── CANCELAR DEJAR CUERPO (host ↔ dueño) ─────────────────────────────────

    public static void EnviarCancelar(PlayerControl? portador, byte ownerId)
    {
        try
        {
            var quien = portador != null && portador.Data != null && !portador.Data.Disconnected
                ? portador
                : PlayerControl.LocalPlayer;
            if (quien == null)
            {
                return;
            }

            RpcCancelar(quien, ownerId);
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Residuo] RPC Cancelar no enviado: {ex.Message}");
        }
    }

    [MethodRpc((uint)TownOfPlusRpcCalls.ResiduoCancelar, LocalHandling = RpcLocalHandling.Before)]
    public static void RpcCancelar(PlayerControl portador, byte ownerId)
    {
        if (!EnPartida())
        {
            return;
        }

        if (AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost)
        {
            ResiduoManager.HostCancelar(ownerId);
        }

        ResiduoManager.CancelarEnTodos(ownerId);
    }

    // ── MOVIMIENTO DEL LIMO (dueño → todos, unreliable) ──────────────────────

    public static void EnviarMovimiento(byte residuoId, Vector2 posicion)
    {
        try
        {
            var local = PlayerControl.LocalPlayer;
            if (local == null || local.PlayerId != residuoId)
            {
                return;
            }

            Rpc<ResiduoMovimientoRpc>.Instance.Send(
                local, new ResiduoMovimientoPacket(residuoId, posicion));
        }
        catch
        {
            // El movimiento se reintenta en el siguiente tick.
        }
    }
}

/// <summary>Paquete de posición del limo: dueño + posición exacta.</summary>
internal readonly struct ResiduoMovimientoPacket(byte residuoId, Vector2 posicion)
{
    public byte ResiduoId { get; } = residuoId;
    public Vector2 Posicion { get; } = posicion;
}

/// <summary>
///     Canal de posición del limo (mismo patrón que el input del Huésped):
///     UN RPC UNRELIABLE con <c>RpcLocalHandling.Before</c> que llega a todos
///     los clientes. Cada cliente valida que el remitente sea el dueño real
///     del limo antes de aceptar la posición.
/// </summary>
[RegisterCustomRpc((uint)TownOfPlusRpcCalls.ResiduoMovimiento)]
internal sealed class ResiduoMovimientoRpc(TownOfPlusPlugin plugin, uint id)
    : PlayerCustomRpc<TownOfPlusPlugin, ResiduoMovimientoPacket>(plugin, id)
{
    public override RpcLocalHandling LocalHandling => RpcLocalHandling.Before;

    public override SendOption SendOption => (SendOption)1; // Unreliable

    public override void Write(MessageWriter writer, ResiduoMovimientoPacket data)
    {
        writer.Write(data.ResiduoId);
        writer.Write(data.Posicion);
    }

    public override ResiduoMovimientoPacket Read(MessageReader reader)
    {
        var residuoId = reader.ReadByte();
        var posicion = reader.ReadVector2();
        return new ResiduoMovimientoPacket(residuoId, posicion);
    }

    public override void Handle(PlayerControl sender, ResiduoMovimientoPacket data)
    {
        if (sender == null || !ResiduoManager.ActivoPara(data.ResiduoId) ||
            sender.PlayerId != data.ResiduoId)
        {
            return;
        }

        // El dueño ya simula su limo localmente: no reaplicar su propio paquete.
        var local = PlayerControl.LocalPlayer;
        if (local != null && local.PlayerId == data.ResiduoId)
        {
            return;
        }

        ResiduoManager.RecibirPosicion(data.ResiduoId, data.Posicion);
    }
}
