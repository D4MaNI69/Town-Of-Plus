using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using MiraAPI.GameOptions;
using MiraAPI.Roles;
using Reactor.Utilities;
using TownOfPlus.Networking;
using TownOfPlus.Options.Neutral.NeutralOutlier;
using TownOfPlus.Roles.Neutral.NeutralOutlier;
using TownOfUs.Modules;
using TownOfUs.Roles;
using TownOfUs.Utilities;

namespace TownOfPlus.Modules;

/// <summary>
///     Lógica de la Anomalía (Neutral Outlier):
///     - Mientras el jugador sea Anomalía es inmune a cualquier muerte o
///       habilidad dirigida: los patches cancelan el efecto.
///     - Al PRIMER intento válido el HOST elige un rol ALEATORIO de la MISMA
///       facción del atacante (impostor / tripulante / neutral) del pool de
///       roles habilitados en la sala, excluyendo la propia Anomalía y los
///       roles ya tomados cuando aplica. Si el pool quedara vacío se usa el
///       rol actual del atacante para no bloquear la conversión.
///     - La conversión se aplica con RpcChangeRole de TOU Mira y solo puede
///       ocurrir UNA vez por partida.
/// </summary>
public static class AnomaliaManager
{
    /// <summary>Jugadores que YA se convirtieron en esta partida.</summary>
    private static readonly HashSet<byte> Convertidas = new();

    /// <summary>
    ///     Jugadores con una conversión EN ESPERA: la interacción ya ocurrió,
    ///     pero el rol nuevo todavía no se aplicó (espera configurable).
    /// </summary>
    private static readonly HashSet<byte> Pendientes = new();

    /// <summary>¿Esta instancia es el host?</summary>
    public static bool EsHost =>
        AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost;

    /// <summary>Reinicia el estado al empezar o terminar una partida.</summary>
    public static void ReiniciarPartida()
    {
        Convertidas.Clear();
        Pendientes.Clear();
    }

    /// <summary>¿El jugador tiene (o tenía al estar vivo) el rol Anomalía?</summary>
    public static bool EsAnomalia(PlayerControl? jugador)
    {
        if (jugador?.Data == null)
        {
            return false;
        }

        try
        {
            return jugador.Data.Role is AnomaliaRole ||
                   jugador.GetRoleWhenAlive() is AnomaliaRole;
        }
        catch
        {
            return jugador.Data.Role is AnomaliaRole;
        }
    }

    /// <summary>¿Ya se convirtió en esta partida?</summary>
    public static bool YaSeConvirtio(PlayerControl? jugador) =>
        jugador != null && Convertidas.Contains(jugador.PlayerId);

    /// <summary>
    ///     ¿Sigue siendo una Anomalía viva? Mientras lo sea, cualquier muerte o
    ///     habilidad dirigida debe CANCELARSE, también durante la espera del
    ///     cambio de rol.
    /// </summary>
    public static bool EsInmune(PlayerControl? jugador)
    {
        if (jugador?.Data == null || jugador.Data.IsDead || jugador.Data.Disconnected)
        {
            return false;
        }

        return EsAnomalia(jugador);
    }

    /// <summary>
    ///     ¿Se puede INICIAR la conversión ahora? Debe seguir siendo Anomalía y
    ///     no tener ya una conversión pendiente ni aplicada.
    /// </summary>
    public static bool PuedeConvertirse(PlayerControl? jugador)
    {
        if (!EsInmune(jugador))
        {
            return false;
        }

        return !Convertidas.Contains(jugador!.PlayerId) &&
               !Pendientes.Contains(jugador.PlayerId);
    }

    /// <summary>
    ///     HOST: detecta la interacción válida, elige el rol aleatorio de la
    ///     facción del atacante y programa el cambio para dentro de los
    ///     segundos configurados. Es idempotente: durante la espera no se
    ///     pueden disparar más conversiones.
    /// </summary>
    public static void IntentarConvertir(PlayerControl? anomalia, PlayerControl? atacante)
    {
        if (!EsHost || !PuedeConvertirse(anomalia) || atacante?.Data == null)
        {
            return;
        }

        if (anomalia == atacante)
        {
            return;
        }

        var rolElegido = ElegirRolPorFaccion(atacante);
        if (rolElegido == null)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                "[Anomalia] No se encontró un rol válido para la conversión.");
            return;
        }

        ushort roleId;
        try
        {
            var esCustom = CustomRoleUtils.IsCustomRole(rolElegido);
            roleId = esCustom
                ? RoleId.Get(rolElegido.GetType())
                : (ushort)rolElegido.Role;
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Anomalia] No se pudo resolver el ID del rol elegido: {ex.Message}");
            return;
        }

        // La interacción ya ocurrió: bloquear más triggers durante la espera
        // (la inmunidad sigue activa hasta que el rol cambie de verdad).
        Pendientes.Add(anomalia!.PlayerId);

        var segundos = 5f;
        try
        {
            segundos = OptionGroupSingleton<AnomaliaOptions>.Instance.SegundosCambioRol.Value;
        }
        catch
        {
            // Sin opción disponible: 5 s por defecto.
        }

        segundos = Math.Clamp(segundos, 0f, 10f);

        TownOfPlusPlugin.Instance?.Log.LogInfo(
            $"[Anomalia] Interacción de {atacante.Data.PlayerName}: " +
            $"cambio a {rolElegido.GetType().Name} en {segundos:0.#} s.");

        if (segundos <= 0f)
        {
            AplicarConversion(anomalia, roleId, rolElegido.GetType().Name, atacante.Data.PlayerName);
            return;
        }

        Coroutines.Start(CoConvertirTrasEspera(
            anomalia, roleId, rolElegido.GetType().Name, atacante.Data.PlayerName, segundos));
    }

    /// <summary>
    ///     Espera configurable entre la interacción y el cambio real de rol.
    ///     Al terminar se muestra el aviso y se reasigna el rol aleatorio.
    /// </summary>
    private static IEnumerator CoConvertirTrasEspera(
        PlayerControl anomalia, ushort roleId, string rolNombre, string atacanteNombre, float segundos)
    {
        yield return new UnityEngine.WaitForSeconds(segundos);

        if (!PuedeAplicarConversion(anomalia))
        {
            if (anomalia?.Data != null)
            {
                Pendientes.Remove(anomalia.PlayerId);
            }

            yield break;
        }

        AplicarConversion(anomalia, roleId, rolNombre, atacanteNombre);
    }

    /// <summary>
    ///     Comprobación final antes de aplicar: sigue vivo, sigue siendo
    ///     Anomalía y no se reinició la partida ni se canceló la espera.
    /// </summary>
    private static bool PuedeAplicarConversion(PlayerControl? anomalia)
    {
        return anomalia?.Data != null &&
               !anomalia.Data.Disconnected &&
               !anomalia.Data.IsDead &&
               EsAnomalia(anomalia) &&
               Pendientes.Contains(anomalia.PlayerId);
    }

    /// <summary>HOST: aplica el cambio de rol y difunde el aviso.</summary>
    private static void AplicarConversion(
        PlayerControl anomalia, ushort roleId, string rolNombre, string atacanteNombre)
    {
        if (anomalia?.Data == null)
        {
            return;
        }

        var id = anomalia.PlayerId;
        Pendientes.Remove(id);

        if (Convertidas.Contains(id))
        {
            return;
        }

        Convertidas.Add(id);

        TownOfPlusPlugin.Instance?.Log.LogInfo(
            $"[Anomalia] Host convierte a {anomalia.Data.PlayerName} " +
            $"→ {rolNombre} (facción del atacante {atacanteNombre}).");

        try
        {
            anomalia.RpcChangeRole(roleId, true);
        }
        catch (Exception ex)
        {
            Convertidas.Remove(id);
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Anomalia] RpcChangeRole falló: {ex.Message}");
            return;
        }

        try
        {
            AnomaliaRpc.RpcAnunciarConversion(anomalia);
        }
        catch
        {
            // Sin aviso no se rompe la conversión.
        }
    }

    /// <summary>
    ///     Elige un rol aleatorio del pool habilitado de la MISMA facción que
    ///     el atacante. Nunca devuelve la Anomalía. Si el pool queda vacío,
    ///     devuelve el rol actual del atacante (que ya pertenece a esa facción).
    /// </summary>
    private static RoleBehaviour? ElegirRolPorFaccion(PlayerControl atacante)
    {
        try
        {
            var rolAtacante = atacante.Data?.Role;
            if (rolAtacante == null)
            {
                return null;
            }

            var pool = AmalgamaManager.PoolRolesHabilitados()
                .Where(r => r != null && r is not AnomaliaRole && !r.IsDead)
                .Where(r => MismaFaccion(rolAtacante, r))
                .Where(RolDisponible)
                .ToList();

            if (pool.Count > 0)
            {
                var elegido = pool[UnityEngine.Random.Range(0, pool.Count)];
                TownOfPlusPlugin.Instance?.Log.LogInfo(
                    $"[Anomalia] Rol aleatorio elegido del pool ({pool.Count} disponibles): {elegido.GetType().Name}.");
                return elegido;
            }

            // Respaldo: el rol del atacante para no bloquear la conversión.
            if (rolAtacante is not AnomaliaRole)
            {
                TownOfPlusPlugin.Instance?.Log.LogInfo(
                    "[Anomalia] Pool vacío para la facción: se usa el rol del atacante.");
                return rolAtacante;
            }

            return null;
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Anomalia] Elección del rol por facción falló: {ex.Message}");
            return null;
        }
    }

    /// <summary>¿El rol candidato pertenece a la misma facción que el atacante?</summary>
    private static bool MismaFaccion(RoleBehaviour atacante, RoleBehaviour candidato)
    {
        if (atacante.IsImpostor())
        {
            return candidato.IsImpostor();
        }

        if (atacante.IsNeutral())
        {
            return candidato.IsNeutral();
        }

        if (atacante.IsCrewmate())
        {
            return candidato.IsCrewmate();
        }

        return false;
    }

    /// <summary>
    ///     ¿Queda cupo para este rol? Se excluyen los roles custom/vanilla que
    ///     ya alcanzaron su límite configurado en la sala.
    /// </summary>
    private static bool RolDisponible(RoleBehaviour rol)
    {
        try
        {
            if (rol is ICustomRole)
            {
                // Cantidad CONFIGURADA en la sala (no el tope del slider):
                // evita repetir un rol único que ya está tomado.
                var configurado = CustomRoleUtils.GetAssignData(rol.Role).Count;
                return configurado > 0 && ContarRolEnPartida(rol) < configurado;
            }

            var roleOptions = GameOptionsManager.Instance.currentNormalGameOptions.roleOptions;
            var porPartida = roleOptions.GetNumPerGame(rol.Role);
            return porPartida <= 0 || ContarRolEnPartida(rol) < porPartida;
        }
        catch
        {
            return true;
        }
    }

    /// <summary>Cuenta cuántos jugadores tienen actualmente ese rol.</summary>
    private static int ContarRolEnPartida(RoleBehaviour rol)
    {
        var total = 0;
        foreach (var jugador in PlayerControl.AllPlayerControls)
        {
            if (jugador?.Data == null)
            {
                continue;
            }

            RoleBehaviour? actual = jugador.Data.Role;
            try
            {
                if (jugador.Data.IsDead)
                {
                    actual = jugador.GetRoleWhenAlive() ?? actual;
                }
            }
            catch
            {
                // Sin rol al estar vivo: usar el actual.
            }

            if (actual != null && (ushort)actual.Role == (ushort)rol.Role)
            {
                total++;
            }
        }

        return total;
    }
}
