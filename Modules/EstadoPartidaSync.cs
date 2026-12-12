using System;
using System.Collections.Generic;
using System.Globalization;
using System.Linq;
using System.Text;
using MiraAPI.Events;
using MiraAPI.Events.Vanilla.Gameplay;
using MiraAPI.Utilities;
using Reactor.Networking.Attributes;
using Reactor.Networking.Rpc;
using TownOfPlus.Networking;
using TownOfUs.Utilities;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TownOfPlus.Modules;

/// <summary>
///     SINCRONIZACIÓN DE ESTADO VIVO/MUERTO ENTRE CLIENTES.
///
///     La verdad la tiene SIEMPRE el host. Cada cierto tiempo (y tras los
///     eventos importantes) el host envía una "foto" de la partida con el
///     estado de cada jugador:
///     <para>· vivo/muerto (Data.IsDead)</para>
///     <para>· rol actual (RoleTypes, incluidos los afterlife custom)</para>
///     <para>· si su cuerpo (DeadBody) sigue en el mapa y dónde</para>
///
///     Los clientes aplican la foto SOLO cuando hay diferencias, de modo que
///     un kill, una expulsión, una conversión afterlife o un revive que no
///     llegó por el canal normal se corrige en el siguiente tick sin duplicar
///     cuerpos ni romper el flujo normal del juego.
/// </summary>
public static class EstadoPartidaSync
{
    /// <summary>Cada cuánto manda el host una foto completa (segundos).</summary>
    private const float IntervaloEnvio = 1.5f;

    /// <summary>Espera mínima antes de repetir una corrección de rol a un jugador.</summary>
    private const float CooldownRol = 5f;

    private static float _ultimoEnvio = -999f;
    private static readonly Dictionary<byte, float> _ultimoCambioRol = new();

    // ───────────────────────────── HOST ─────────────────────────────

    /// <summary>
    ///     Motor de sincronización (corre desde HudManager.Update en TODOS los
    ///     clientes, pero solo el host envía).
    /// </summary>
    public static void Actualizar()
    {
        try
        {
            if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost)
            {
                return;
            }

            if (!PartidaActiva())
            {
                return;
            }

            if (Time.time - _ultimoEnvio < IntervaloEnvio)
            {
                return;
            }

            _ultimoEnvio = Time.time;
            EnviarSnapshot();
        }
        catch
        {
            // La sincronización nunca debe romper el HUD.
        }
    }

    /// <summary>Fuerza un envío inmediato (se llama tras conversiones/revives).</summary>
    public static void ForzarSync()
    {
        _ultimoEnvio = -999f;
    }

    private static bool PartidaActiva()
    {
        return AmongUsClient.Instance != null &&
               AmongUsClient.Instance.GameState == InnerNet.InnerNetClient.GameStates.Started &&
               GameManager.Instance != null &&
               GameManager.Instance.GameHasStarted &&
               LobbyBehaviour.Instance == null &&
               ShipStatus.Instance != null &&
               MeetingHud.Instance == null &&
               ExileController.Instance == null;
    }

    private static void EnviarSnapshot()
    {
        var sb = new StringBuilder();
        var cuerpos = Object.FindObjectsOfType<DeadBody>();

        foreach (var jugador in PlayerControl.AllPlayerControls.ToArray())
        {
            if (jugador?.Data == null)
            {
                continue;
            }

            var muerto = jugador.Data.IsDead || jugador.Data.Disconnected;
            var rol = jugador.Data.Role != null ? (ushort)jugador.Data.Role.Role : (ushort)0;

            var cuerpo = cuerpos.FirstOrDefault(c => c != null && c.ParentId == jugador.PlayerId);
            var tieneCuerpo = cuerpo != null;

            var posicion = tieneCuerpo
                ? (Vector2)cuerpo!.transform.position
                : jugador.GetTruePosition();

            sb.Append(jugador.PlayerId).Append(',')
                .Append(muerto ? '1' : '0').Append(',')
                .Append(rol).Append(',')
                .Append(tieneCuerpo ? '1' : '0').Append(',')
                .Append(posicion.x.ToString("0.##", CultureInfo.InvariantCulture)).Append(',')
                .Append(posicion.y.ToString("0.##", CultureInfo.InvariantCulture)).Append(';');
        }

        if (sb.Length == 0)
        {
            return;
        }

        try
        {
            RpcEstadoPartida(PlayerControl.LocalPlayer!, sb.ToString());
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[EstadoSync] No se pudo enviar la foto de estado: {ex.Message}");
        }
    }

    // ───────────────────────────── CLIENTES ─────────────────────────────

    [MethodRpc((uint)TownOfPlusRpcCalls.EstadoPartidaSync, LocalHandling = RpcLocalHandling.None)]
    public static void RpcEstadoPartida(PlayerControl sender, string datos)
    {
        try
        {
            if (LobbyBehaviour.Instance != null || string.IsNullOrWhiteSpace(datos))
            {
                return;
            }

            // Solo se acepta la foto del HOST (evita clientes maliciosos).
            if (sender == null || !sender.IsHost())
            {
                return;
            }

            AplicarSnapshot(datos);
        }
        catch
        {
            // Un paquete corrupto no debe romper la partida.
        }
    }

    private static void AplicarSnapshot(string datos)
    {
        var cuerpos = new Dictionary<byte, DeadBody>();
        foreach (var cuerpo in Object.FindObjectsOfType<DeadBody>())
        {
            if (cuerpo != null)
            {
                cuerpos[cuerpo.ParentId] = cuerpo;
            }
        }

        foreach (var entrada in datos.Split(';', StringSplitOptions.RemoveEmptyEntries))
        {
            var campos = entrada.Split(',');
            if (campos.Length < 6)
            {
                continue;
            }

            if (!byte.TryParse(campos[0], out var playerId))
            {
                continue;
            }

            var jugador = MiscUtils.PlayerById(playerId);
            if (jugador?.Data == null || jugador.Data.Disconnected)
            {
                continue;
            }

            var debeEstarMuerto = campos[1] == "1";
            var rolHost = ushort.TryParse(campos[2], out var r) ? r : (ushort)0;
            var hostTieneCuerpo = campos[3] == "1";
            var posX = float.TryParse(campos[4], NumberStyles.Float, CultureInfo.InvariantCulture, out var px) ? px : 0f;
            var posY = float.TryParse(campos[5], NumberStyles.Float, CultureInfo.InvariantCulture, out var py) ? py : 0f;
            var posicion = new Vector2(posX, posY);

            AplicarVida(jugador, debeEstarMuerto);
            AplicarRol(jugador, rolHost);
            AplicarCuerpo(jugador, debeEstarMuerto, hostTieneCuerpo, posicion, cuerpos);
        }
    }

    private static void AplicarVida(PlayerControl jugador, bool debeEstarMuerto)
    {
        if (jugador.Data.IsDead == debeEstarMuerto)
        {
            return;
        }

        try
        {
            if (debeEstarMuerto)
            {
                // El dueño necesita la transición completa a fantasma
                // (colisión, cámara, tareas); el resto solo la marca. Die()
                // aquí NO crea cadáver: los cuerpos los maneja AplicarCuerpo.
                if (jugador.AmOwner)
                {
                    jugador.Die(DeathReason.Kill, false);
                }

                jugador.Data.IsDead = true;
            }
            else
            {
                // Revive() restaura colisión/visibilidad/animación de vivo.
                jugador.Revive();
                jugador.Data.IsDead = false;
            }
        }
        catch
        {
            // Si Revive falla, al menos dejamos la marca coherente.
            try
            {
                jugador.Data.IsDead = debeEstarMuerto;
            }
            catch { }
        }
    }

    private static void AplicarRol(PlayerControl jugador, ushort rolHost)
    {
        if (rolHost == 0 || jugador.Data.Role == null)
        {
            return;
        }

        var rolLocal = (ushort)jugador.Data.Role.Role;
        if (rolLocal == rolHost)
        {
            return;
        }

        // No tocar roles vanilla de jugadores VIVOS: de eso se encarga el
        // juego. Solo reconciliamos roles custom (afterlife/TOU/Plus) y
        // cualquier rol de un MUERTO (los afterlife son el caso crítico).
        var esCustom = rolHost >= 100 || rolLocal >= 100;
        if (!jugador.Data.IsDead && !esCustom)
        {
            return;
        }

        if (_ultimoCambioRol.TryGetValue(jugador.PlayerId, out var ultimo) &&
            Time.time - ultimo < CooldownRol)
        {
            return;
        }

        _ultimoCambioRol[jugador.PlayerId] = Time.time;

        try
        {
            // ChangeRole local (mismo canal que usa TOU Mira para afterlife),
            // sin registrar historial para no ensuciar el resumen final.
            jugador.ChangeRole(rolHost, false);
            TownOfPlusPlugin.Instance?.Log.LogInfo(
                $"[EstadoSync] Rol corregido en {jugador.Data.PlayerName}: " +
                $"{rolLocal} → {rolHost}.");
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[EstadoSync] No se pudo corregir el rol de {jugador.Data.PlayerName}: {ex.Message}");
        }
    }

    private static void AplicarCuerpo(
        PlayerControl jugador,
        bool debeEstarMuerto,
        bool hostTieneCuerpo,
        Vector2 posicion,
        Dictionary<byte, DeadBody> cuerpos)
    {
        var tieneCuerpo = cuerpos.TryGetValue(jugador.PlayerId, out var cuerpo);

        // Vivo o el host ya no tiene su cuerpo (reportado/expulsado): fuera.
        if (!debeEstarMuerto || !hostTieneCuerpo)
        {
            if (tieneCuerpo && cuerpo != null)
            {
                try
                {
                    Object.Destroy(cuerpo.gameObject);
                }
                catch { }
            }

            return;
        }

        // Muerto y el host SÍ tiene cuerpo, pero a este cliente le falta:
        // se recrea con el prefab vanilla, colores y posición del host.
        if (!tieneCuerpo)
        {
            CrearCuerpo(jugador, posicion);
        }
    }

    private static void CrearCuerpo(PlayerControl jugador, Vector2 posicion)
    {
        try
        {
            var prefabs = GameManager.Instance?.deadBodyPrefab;
            if (prefabs == null || prefabs.Length == 0)
            {
                return;
            }

            var cuerpo = Object.Instantiate(prefabs[0]);
            cuerpo.enabled = false;
            cuerpo.ParentId = jugador.PlayerId;

            if (cuerpo.bodyRenderers != null)
            {
                foreach (var render in cuerpo.bodyRenderers)
                {
                    jugador.SetPlayerMaterialColors(render);
                }
            }

            if (cuerpo.bloodSplatter != null)
            {
                jugador.SetPlayerMaterialColors(cuerpo.bloodSplatter);
            }

            cuerpo.transform.position = new Vector3(posicion.x, posicion.y, posicion.y / 1000f);
            cuerpo.enabled = true;

            TownOfPlusPlugin.Instance?.Log.LogInfo(
                $"[EstadoSync] Cuerpo recreado para {jugador.Data?.PlayerName}.");
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[EstadoSync] No se pudo recrear el cuerpo: {ex.Message}");
        }
    }
}

/// <summary>Ejecuta la sincronización de estado en cada frame del HUD.</summary>
[HarmonyLib.HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
public static class EstadoPartidaSyncPatch
{
    public static void Postfix()
    {
        try
        {
            EstadoPartidaSync.Actualizar();
        }
        catch
        {
            // Nunca romper el HUD por la sincronización.
        }
    }
}

/// <summary>
///     Avisos que adelantan la foto de estado: tras un asesinato (el cuerpo y
///     la muerte deben verse igual en todos los clientes) se envía en el
///     siguiente frame en lugar de esperar al intervalo normal.
/// </summary>
public static class EstadoPartidaSyncEvents
{
    [RegisterEvent]
    public static void AlAsesinar(AfterMurderEvent _)
    {
        EstadoPartidaSync.ForzarSync();
    }
}
