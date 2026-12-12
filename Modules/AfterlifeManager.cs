using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using MiraAPI.GameOptions;
using MiraAPI.Roles;
using Reactor.Utilities;
using TownOfPlus.Roles.Crewmate.CrewmateAfterlife;
using TownOfPlus.Roles.Impostor.ImpostorAfterlife;
using TownOfPlus.Roles.Impostor.ImpostorConcealing;
using TownOfPlus.Roles.Neutral.NeutralAfterlife;
using TownOfPlus.Options.Impostor.ImpostorConcealing;
using TownOfUs.Modules;
using TownOfUs.Roles;
using TownOfUs.Utilities;
using UnityEngine;

namespace TownOfPlus.Modules;

/// <summary>
///     Conversión a roles Afterlife estilo Haunter/Spectre de TOU Mira.
///     Los roles afterlife NUNCA se asignan al inicio (el patch
///     AfterlifeGhostRolePatch los excluye del pool inicial). La asignación es
///     INMEDIATA en el momento de la muerte, solo en el host:
///     · kill de ronda y adivinado/ejecutado en reunión → 1 s después de morir;
///     · expulsión por votos → 1 s después de arrancar el round siguiente.
///     Se barajan los roles de la facción ORIGINAL del muerto y se tira la
///     probabilidad de cada uno; el primero que acierte lo convierte por RPC.
///     La cantidad (# DE ROL) y la probabilidad (%) salen de los sliders
///     vanilla del rol, leídos con GetAssignData, igual que TOU Mira.
///     El WrapUp queda solo como red de seguridad para muertes no procesadas.
/// </summary>
public static class AfterlifeManager
{
    private static GameManager? _juegoActual;

    /// <summary>
    ///     Anti-doble-disparo del fallback: aunque hoy AlWrapUp solo se
    ///     engancha en ExileController.WrapUp, se conserva el margen para que
    ///     una reunión nunca arranque dos pipelines de respaldo.
    /// </summary>
    private static float _ultimoLanzamiento = -999f;

    /// <summary>Exiliado de la reunión en curso (NUNCA es candidato afterlife:
    /// convertirlo justo tras su expulsión puede interferir con roles que
    /// ganan al ser expulsados, como Jester o el Kamikaze detonado).</summary>
    private static PlayerControl? _exiliadoActual;

    /// <summary>
    ///     Jugadores cuyo arco de victoria especial YA TERMINÓ (la completaron
    ///     y ganaron). NUNCA reciben afterlife: su historia ya se cerró con su
    ///     victoria (Kamikaze detonado, Jester expulsado, ...). Se limpia al
    ///     empezar cada partida.
    /// </summary>
    private static readonly HashSet<int> ArcosTerminados = new();

    /// <summary>
    ///     REGLA DE LA AMALGAMA: SOLO puede existir UNA por partida. Este flag
    ///     se pone a true en cuanto se designa la primera Amalgama y no se
    ///     reinicia aunque esta muera o reviva: si ya existió UNA Amalgama,
    ///     ya no se designa ninguna más en toda la partida.
    /// </summary>
    private static bool _amalgamaAsignada;

    /// <summary>¿Ya se designó la única Amalgama de esta partida?</summary>
    public static bool AmalgamaAsignada => _amalgamaAsignada;

    /// <summary>
    ///     Muertes cuyo afterlife YA se resolvió (se tiró la probabilidad,
    ///     convirtiera o no). El WrapUp actúa solo como red de seguridad y no
    ///     vuelve a tirar por estas muertes.
    /// </summary>
    private static readonly HashSet<int> Resueltos = new();

    /// <summary>Muertes que se están procesando en este instante.</summary>
    private static readonly HashSet<int> EnProceso = new();

    /// <summary>
    ///     Expulsados por votación: NO se convierten durante la reunión ni la
    ///     animación de expulsión. Se guardan aquí y se procesan 1 segundo
    ///     después de arrancar el round siguiente.
    /// </summary>
    private static readonly HashSet<int> ExiliosPendientes = new();

    /// <summary>
    ///     Serializa las conversiones inmediatas: varias muertes pueden caer
    ///     a la vez y no queremos que dos jugadores consuman la misma plaza
    ///     (# DE ROL) por una carrera entre corrutinas.
    /// </summary>
    private static bool _convirtiendo;

    /// <summary>
    ///     Generación de la partida: evita que corrutinas de una partida
    ///     anterior escriban estado en la siguiente (p. ej. marcar como
    ///     "resuelto" un PlayerId reciclado).
    /// </summary>
    private static int _generacion;

    private enum RolAfterlife
    {
        Cerrajero,
        Huesped,
        Benefactor,
        Eco,
        Saboteador,
        Amalgama,
    }

    /// <summary>¿Esta muerte ya fue procesada por la vía inmediata?</summary>
    public static bool YaProcesado(PlayerControl? jugador)
    {
        if (jugador?.Data == null)
        {
            return false;
        }

        return Resueltos.Contains(jugador.PlayerId) ||
               EnProceso.Contains(jugador.PlayerId) ||
               ExiliosPendientes.Contains(jugador.PlayerId);
    }

    /// <summary>Limpia TODO el estado por partida (inicio/fin de partida).</summary>
    public static void ReiniciarPartida()
    {
        _juegoActual = GameManager.Instance;
        _ultimoLanzamiento = -999f;
        _exiliadoActual = null;
        _convirtiendo = false;
        _generacion++;
        ArcosTerminados.Clear();
        Resueltos.Clear();
        EnProceso.Clear();
        ExiliosPendientes.Clear();
        _amalgamaAsignada = false;
    }

    /// <summary>
    ///     Hook del WrapUp (fin de reunión). Arranca la conversión tras un
    ///     pequeño margen, igual que CoSetGhostwalkers en TOU Mira.
    /// </summary>
    public static void AlWrapUp()
    {
        // Nueva partida detectada: reiniciar el contador por partida.
        if (_juegoActual != GameManager.Instance)
        {
            ReiniciarPartida();
        }

        // Anti-doble-disparo: el WrapUp Y el EjectionEvent llegan casi a la
        // vez; solo el primero lanza la conversión (el segundo se ignora).
        if (Time.time - _ultimoLanzamiento < 5f)
        {
            return;
        }

        _ultimoLanzamiento = Time.time;

        // REGLA AFTERLIFE vs ROLES QUE GANAN POR EXPULSIÓN: si el exiliado de
        // esta reunión completó su victoria especial (Kamikaze en la reunión
        // de detonación, Jester, ...), su arco terminó y NO recibe afterlife.
        _exiliadoActual = ExileController.Instance?.initData?.networkedPlayer?.Object;
        RegistrarArcoTerminadoDelExiliado();

        Coroutines.Start(CoConvertirAfterlife());
    }

    // ──────────────────── ASIGNACIÓN INMEDIATA (AL MORIR) ────────────────────

    /// <summary>
    ///     Punto de entrada del PlayerDeathEvent (solo host). Decide CUÁNDO se
    ///     tira el afterlife según el tipo de muerte:
    ///     · Expulsión por votos → se aparca y se procesa 1 segundo después de
    ///       arrancar el round siguiente (RoundStartEvent), cuando la reunión y
    ///       la animación de expulsión ya terminaron de verdad.
    ///     · Cualquier otra muerte (kill de ronda, adivinado/ejecutado en
    ///       reunión, ...) → 1 segundo después de morir.
    /// </summary>
    public static void AlMorir(PlayerControl? jugador, DeathReason motivo)
    {
        try
        {
            if (jugador?.Data == null)
            {
                return;
            }

            if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost)
            {
                return;
            }

            if (AmongUsClient.Instance.GameState != InnerNet.InnerNetClient.GameStates.Started ||
                LobbyBehaviour.Instance != null)
            {
                return;
            }

            if (_juegoActual != GameManager.Instance)
            {
                ReiniciarPartida();
            }

            if (YaProcesado(jugador))
            {
                return;
            }

            if (motivo == DeathReason.Exile)
            {
                RegistrarExilioPendiente(jugador);
                return;
            }

            TownOfPlusPlugin.Instance?.Log.LogInfo(
                $"[Afterlife] Muerte de {jugador.Data.PlayerName} ({motivo}) → tirada inmediata en 1 s.");

            Coroutines.Start(CoAsignarInmediato(jugador.PlayerId, _generacion));
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Afterlife] No se pudo programar la asignación inmediata: {ex.Message}");
        }
    }

    /// <summary>
    ///     Expulsado por votación: NO se convierte en la reunión. Se guarda
    ///     como pendiente y se procesa al arrancar el round siguiente + 1 s.
    /// </summary>
    public static void RegistrarExilioPendiente(PlayerControl? exiliado)
    {
        try
        {
            if (exiliado?.Data == null)
            {
                return;
            }

            if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost)
            {
                return;
            }

            if (_juegoActual != GameManager.Instance)
            {
                ReiniciarPartida();
            }

            if (ExiliosPendientes.Contains(exiliado.PlayerId))
            {
                return;
            }

            // Se marca como resuelto para que el WrapUp no lo convierta durante
            // la animación de expulsión; la vía pendiente lo procesará después.
            Resueltos.Add(exiliado.PlayerId);
            ExiliosPendientes.Add(exiliado.PlayerId);
            RegistrarArcoTerminado(exiliado);

            TownOfPlusPlugin.Instance?.Log.LogInfo(
                $"[Afterlife] {exiliado.Data.PlayerName} fue expulsado → afterlife pendiente al próximo round.");
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Afterlife] No se pudo registrar el exilio pendiente: {ex.Message}");
        }
    }

    /// <summary>
    ///     RoundStartEvent (TriggeredByIntro = false): la reunión y la
    ///     animación de expulsión ya terminaron. Se espera 1 segundo y se
    ///     procesan los expulsados pendientes.
    /// </summary>
    public static void ProcesarExiliosPendientes()
    {
        try
        {
            if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost)
            {
                return;
            }

            if (ExiliosPendientes.Count == 0)
            {
                return;
            }

            Coroutines.Start(CoProcesarExiliosPendientes(_generacion));
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Afterlife] No se pudieron procesar los exilios pendientes: {ex.Message}");
        }
    }

    private static IEnumerator CoProcesarExiliosPendientes(int generacion)
    {
        yield return new WaitForSeconds(1f);

        if (generacion != _generacion)
        {
            yield break;
        }

        if (AmongUsClient.Instance == null ||
            !AmongUsClient.Instance.AmHost ||
            AmongUsClient.Instance.GameState != InnerNet.InnerNetClient.GameStates.Started ||
            LobbyBehaviour.Instance != null)
        {
            yield break;
        }

        foreach (var id in ExiliosPendientes.ToArray())
        {
            ExiliosPendientes.Remove(id);

            if (AmongUsClient.Instance.GameState != InnerNet.InnerNetClient.GameStates.Started)
            {
                yield break;
            }

            while (_convirtiendo)
            {
                yield return null;
            }

            _convirtiendo = true;
            try
            {
                var jugador = ResolverPorId(id);
                if (PuedeConvertirAhora(jugador))
                {
                    AsignarRolInmediato(jugador!);
                }
            }
            catch (Exception ex)
            {
                TownOfPlusPlugin.Instance?.Log.LogWarning(
                    $"[Afterlife] Error al convertir al exiliado pendiente: {ex.Message}");
            }
            finally
            {
                _convirtiendo = false;
            }
        }

        EstadoPartidaSync.ForzarSync();
    }

    private static IEnumerator CoAsignarInmediato(int playerId, int generacion)
    {
        EnProceso.Add(playerId);

        yield return new WaitForSeconds(1f);

        try
        {
            if (generacion != _generacion)
            {
                yield break;
            }

            if (AmongUsClient.Instance == null ||
                !AmongUsClient.Instance.AmHost ||
                AmongUsClient.Instance.GameState != InnerNet.InnerNetClient.GameStates.Started ||
                LobbyBehaviour.Instance != null)
            {
                yield break;
            }

            // Nunca convertir a alguien que revivió durante el margen.
            var jugador = ResolverPorId(playerId);
            if (!PuedeConvertirAhora(jugador))
            {
                TownOfPlusPlugin.Instance?.Log.LogInfo(
                    $"[Afterlife] {jugador?.Data?.PlayerName ?? $"#{playerId}"} ya no es elegible al terminar el margen.");
                yield break;
            }

            // Serializa las conversiones simultáneas para respetar # DE ROL.
            while (_convirtiendo)
            {
                yield return null;
            }

            _convirtiendo = true;
            try
            {
                AsignarRolInmediato(jugador!);
            }
            catch (Exception ex)
            {
                TownOfPlusPlugin.Instance?.Log.LogWarning(
                    $"[Afterlife] Error al convertir a {jugador?.Data?.PlayerName}: {ex.Message}");
            }
            finally
            {
                _convirtiendo = false;
            }

            EstadoPartidaSync.ForzarSync();
        }
        finally
        {
            if (generacion == _generacion)
            {
                EnProceso.Remove(playerId);
                Resueltos.Add(playerId);
            }
        }
    }

    /// <summary>
    ///     Revalidación en el instante exacto de convertir: sigue muerto, no
    ///     desconectado, puede recibir ghost role, no es Jester/Kamikaze y su
    ///     facción original es determinable.
    /// </summary>
    private static bool PuedeConvertirAhora(PlayerControl? jugador)
    {
        try
        {
            if (jugador?.Data == null || !jugador.Data.IsDead || jugador.Data.Disconnected)
            {
                return false;
            }

            if (!jugador.CanGetGhostRole())
            {
                return false;
            }

            if (EsRolDeExpulsion(jugador.GetRoleWhenAlive()))
            {
                return false;
            }

            if (!PuedeRecibirAfterlife(jugador))
            {
                return false;
            }

            return FaccionCuandoVivo(jugador) != null;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    ///     Baraja los roles afterlife elegibles de la facción ORIGINAL del
    ///     muerto y tira la probabilidad de cada uno; el primero que acierte lo
    ///     convierte. El Eco va SIEMPRE al final (prioridad baja) y solo si hay
    ///     un ancla viva. Los afterlife nunca cruzan de facción.
    /// </summary>
    private static bool AsignarRolInmediato(PlayerControl jugador)
    {
        var faccion = FaccionCuandoVivo(jugador);
        if (faccion == null)
        {
            return false;
        }

        var roles = new List<RolAfterlife>();
        switch (faccion.Value)
        {
            case FaccionAfterlife.Tripulante:
                roles.Add(RolAfterlife.Cerrajero);
                roles.Add(RolAfterlife.Huesped);
                roles.Add(RolAfterlife.Benefactor);
                Barajar(roles);
                // El Eco conserva su prioridad baja actual: solo se tira si
                // ninguno de los otros roles crew acertó.
                roles.Add(RolAfterlife.Eco);
                break;

            case FaccionAfterlife.Impostor:
                roles.Add(RolAfterlife.Saboteador);
                break;

            case FaccionAfterlife.Neutral:
                roles.Add(RolAfterlife.Amalgama);
                break;
        }

        foreach (var rol in roles)
        {
            if (!PuedeTirarRol(rol))
            {
                continue;
            }

            TownOfPlusPlugin.Instance?.Log.LogInfo(
                $"[Afterlife] {jugador.Data?.PlayerName} ({faccion}) → {rol} (tirada superada).");

            if (ConvertirRol(rol, jugador))
            {
                return true;
            }
        }

        TownOfPlusPlugin.Instance?.Log.LogInfo(
            $"[Afterlife] {jugador.Data?.PlayerName} ({faccion}) no obtuvo afterlife en esta muerte.");

        return false;
    }

    /// <summary>
    ///     Comprueba contador (# DE ROL) y tira la probabilidad (%) del rol.
    ///     Para la Amalgama respeta el límite de UNA por partida y para el Eco
    ///     usa su propio gate (contador + probabilidad).
    /// </summary>
    private static bool PuedeTirarRol(RolAfterlife rol)
    {
        try
        {
            switch (rol)
            {
                case RolAfterlife.Cerrajero:
                {
                    var data = CustomRoleUtils.GetAssignData((RoleTypes)RoleId.Get<CerrajeroRole>());
                    return data.Count > 0 &&
                           CustomRoleUtils.GetActiveRoles().OfType<CerrajeroRole>().Count() < data.Count &&
                           TiroSuperado(data.Chance);
                }

                case RolAfterlife.Huesped:
                {
                    var data = CustomRoleUtils.GetAssignData((RoleTypes)RoleId.Get<HuespedRole>());
                    return data.Count > 0 &&
                           CustomRoleUtils.GetActiveRoles().OfType<HuespedRole>().Count() < data.Count &&
                           TiroSuperado(data.Chance);
                }

                case RolAfterlife.Benefactor:
                {
                    var data = CustomRoleUtils.GetAssignData((RoleTypes)RoleId.Get<BenefactorRole>());
                    return data.Count > 0 &&
                           CustomRoleUtils.GetActiveRoles().OfType<BenefactorRole>().Count() < data.Count &&
                           TiroSuperado(data.Chance);
                }

                case RolAfterlife.Saboteador:
                {
                    var data = CustomRoleUtils.GetAssignData((RoleTypes)RoleId.Get<SaboteadorRole>());
                    return data.Count > 0 &&
                           CustomRoleUtils.GetActiveRoles().OfType<SaboteadorRole>().Count() < data.Count &&
                           TiroSuperado(data.Chance);
                }

                case RolAfterlife.Amalgama:
                {
                    if (_amalgamaAsignada)
                    {
                        return false;
                    }

                    var data = CustomRoleUtils.GetAssignData((RoleTypes)RoleId.Get<AmalgamaRole>());
                    return data.Count > 0 &&
                           CustomRoleUtils.GetActiveRoles().OfType<AmalgamaRole>().Count() < data.Count &&
                           TiroSuperado(data.Chance);
                }

                case RolAfterlife.Eco:
                    return EcoManager.PuedeAsignarseEco();

                default:
                    return false;
            }
        }
        catch
        {
            return false;
        }
    }

    private static bool TiroSuperado(int chance) =>
        chance >= 100 || HashRandom.Next(101) <= chance;

    private static bool ConvertirRol(RolAfterlife rol, PlayerControl jugador)
    {
        switch (rol)
        {
            case RolAfterlife.Cerrajero:
                ConvertirAfterlife(jugador);
                return true;

            case RolAfterlife.Huesped:
                ConvertirHuesped(jugador);
                return true;

            case RolAfterlife.Benefactor:
                ConvertirBenefactor(jugador);
                return true;

            case RolAfterlife.Saboteador:
                ConvertirSaboteador(jugador);
                return true;

            case RolAfterlife.Amalgama:
                _amalgamaAsignada = true;
                ConvertirAmalgama(jugador);
                return true;

            case RolAfterlife.Eco:
                // PRIMERO existe el rol; el ancla se asigna después y, si no
                // hay ningún vivo, queda pendiente para más adelante.
                return EcoManager.ConvertirEco(jugador);

            default:
                return false;
        }
    }

    private static void Barajar<T>(IList<T> lista)
    {
        for (var i = lista.Count - 1; i > 0; i--)
        {
            var j = HashRandom.Next(i + 1);
            (lista[i], lista[j]) = (lista[j], lista[i]);
        }
    }

    private static PlayerControl? ResolverPorId(int playerId)
    {
        try
        {
            return PlayerControl.AllPlayerControls.ToArray()
                .FirstOrDefault(p => p?.Data != null && p.PlayerId == playerId);
        }
        catch
        {
            return null;
        }
    }

    /// <summary>
    ///     Marca el arco de victoria especial de un jugador concreto como
    ///     terminado (Jester/Kamikaze expulsados, ...). Se usa al registrar la
    ///     expulsión, sin depender de que ExileController siga existiendo.
    /// </summary>
    private static void RegistrarArcoTerminado(PlayerControl exiliado)
    {
        try
        {
            var rol = exiliado.GetRoleWhenAlive();
            if (rol == null)
            {
                return;
            }

            if (rol is KamikazeRole)
            {
                var objetivo = (int)OptionGroupSingleton<KamikazeOptions>
                    .Instance.ReunionDetonacion.Value;

                if (KamikazeManager.DetonacionActivada ||
                    KamikazeManager.ContadorReuniones >= objetivo)
                {
                    ArcosTerminados.Add(exiliado.PlayerId);
                }

                return;
            }

            if (EsRolQueGanaPorExiliacion(rol))
            {
                ArcosTerminados.Add(exiliado.PlayerId);
            }
        }
        catch
        {
            // Nunca romper la expulsión por la comprobación de arcos.
        }
    }

    /// <summary>
    ///     REGLA AFTERLIFE vs ROLES QUE GANAN POR EXPULSIÓN: si el exiliado
    ///     de ESTA reunión completa su victoria especial (Kamikaze expulsado
    ///     en la reunión de detonación; Jester y cualquier rol exile-win),
    ///     su arco terminó → se marca para NO darle afterlife.
    /// </summary>
    private static void RegistrarArcoTerminadoDelExiliado()
    {
        try
        {
            var exiliado = ExileController.Instance?.initData?.networkedPlayer?.Object;
            if (exiliado == null || exiliado.Data == null)
            {
                return;
            }

            var rol = exiliado.GetRoleWhenAlive();
            if (rol == null)
            {
                return;
            }

            // Kamikaze: gana SIEMPRE que sea expulsado DESDE la reunión de
            // detonación (N) en adelante (la opción indica el inicio, no una
            // reunión única). Muerto en ronda o expulsado antes de N = falló →
            // SÍ puede recibir afterlife. Expulsado en N o después = ganó /
            // termina su arco → NO afterlife.
            if (rol is KamikazeRole)
            {
                var objetivo = (int)OptionGroupSingleton<KamikazeOptions>
                    .Instance.ReunionDetonacion.Value;

                if (KamikazeManager.DetonacionActivada ||
                    KamikazeManager.ContadorReuniones >= objetivo)
                {
                    ArcosTerminados.Add(exiliado.PlayerId);
                    TownOfPlusPlugin.Instance?.Log.LogInfo(
                        $"[Afterlife] {exiliado.Data?.PlayerName} (Kamikaze) completó su arco con la expulsión → sin afterlife.");
                }

                return;
            }

            // Jester y cualquier rol exile-win (TOU Mira o compatible):
            // ser expulsado ES su victoria → arco terminado → no afterlife.
            if (EsRolQueGanaPorExiliacion(rol))
            {
                ArcosTerminados.Add(exiliado.PlayerId);
                TownOfPlusPlugin.Instance?.Log.LogInfo(
                    $"[Afterlife] {exiliado.Data?.PlayerName} ({rol.GetType().Name}) ganó al ser expulsado → sin afterlife.");
            }
        }
        catch
        {
            // Nunca romper el WrapUp por la comprobación de arcos.
        }
    }

    /// <summary>
    ///     ¿Gana este rol al ser expulsado? Lista extensible de roles
    ///     "exile-win": el Jester de TOU Mira (y variantes compatibles) es
    ///     el caso clásico. Se detecta por tipo/nombre para cubrir también
    ///     roles exile-win de otros mods TOU compatibles.
    /// </summary>
    public static bool EsRolQueGanaPorExiliacion(RoleBehaviour? rol)
    {
        if (rol == null)
        {
            return false;
        }

        // Jester (cualquier variante: TownOfUs, TOU Mira, ...).
        var nombreTipo = rol.GetType().Name;
        if (nombreTipo.Contains("Jester"))
        {
            return true;
        }

        if (rol is ITownOfUsRole touRol && touRol.RoleName == "Jester")
        {
            return true;
        }

        return false;
    }

    /// <summary>
    ///     ¿Es este un rol que gana al ser expulsado (Jester) o tiene una
    ///     victoria por expulsión (Kamikaze)? Están EXCLUIDOS DE FORMA
    ///     DEFINITIVA de toda asignación afterlife (de Town Of Plus Y de
    ///     TOU Mira: Haunter/Spectre) para que su victoria al ser exiliados
    ///     nunca se pierda.
    /// </summary>
    public static bool EsRolDeExpulsion(RoleBehaviour? rol)
    {
        if (rol == null)
        {
            return false;
        }

        if (rol is KamikazeRole)
        {
            return true;
        }

        var nombreTipo = rol.GetType().Name;
        if (nombreTipo.Contains("Jester"))
        {
            return true;
        }

        return rol is ITownOfUsRole touRol && touRol.RoleName == "Jester";
    }

    /// <summary>
    ///     ¿Puede este jugador MUERTO recibir un afterlife de Town of plus+?
    ///     REGLA: roles con victoria por expulsión/condición especial
    ///     (Kamikaze, Jester, ...) SOLO la reciben si YA FALLARON su
    ///     condición y quedan como fantasma "sin win path":
    ///     - Kamikaze: muerto o expulsado ANTES de la reunión de detonación
    ///       → SÍ afterlife. Expulsado EN la reunión de detonación → NO
    ///       (gana / termina su arco).
    ///     - Jester: matado en ronda (ya no puede ser expulsado) → SÍ
    ///       afterlife. Expulsado (gana como Jester) → NO.
    ///     No rompe el afterlife normal de crew/impostores elegibles.
    /// </summary>
    public static bool PuedeRecibirAfterlife(PlayerControl? jugador)
    {
        if (jugador?.Data == null)
        {
            return false;
        }

        // Ya completó su arco de victoria especial → nunca afterlife.
        if (ArcosTerminados.Contains(jugador.PlayerId))
        {
            return false;
        }

        try
        {
            var rol = jugador.GetRoleWhenAlive();

            if (rol is KamikazeRole)
            {
                // Si la detonación está activada (lo expulsaron en su reunión
                // de detonación), su victoria se está disparando → NO afterlife.
                // Cualquier otra muerte implica que falló → SÍ afterlife.
                return !KamikazeManager.DetonacionActivada;
            }
        }
        catch
        {
            // Ante cualquier error de interop, no bloquear el afterlife.
        }

        return true;
    }

    private static IEnumerator CoConvertirAfterlife()
    {
        // ── 1) MARGEN DE SEGURIDAD DEL FALLBACK ─────────────────────────────
        // Ya no se convierte a nadie aquí salvo que una muerte no haya pasado
        // por la vía inmediata. Este margen deja terminar la animación de
        // expulsión y las victorias especiales (Jester, Kamikaze, ...).
        yield return new WaitForSeconds(1f);

        if (!AmongUsClient.Instance.AmHost || GameManager.Instance == null)
        {
            yield break;
        }

        if (LobbyBehaviour.Instance)
        {
            yield break;
        }

        // ── 2) PUERTA: "¿GANÓ ALGÚN ROL?" ───────────────────────────────────
        // Antes de decidir nada, esperar a que la expulsión y CUALQUIER
        // victoria por expulsión (Jester, Kamikaze en su reunión de
        // detonación, ...) se resuelvan COMPLETAMENTE. Mientras haya reunión
        // o animación de exile activa, los afterlife siguen bloqueados.
        var esperaPuerta = 0f;
        while (MeetingHud.Instance != null || ExileController.Instance != null)
        {
            esperaPuerta += Time.deltaTime;
            if (esperaPuerta > 15f)
            {
                break; // seguridad: nunca colgarnos en bucle infinito.
            }

            yield return null;
        }

        // PREGUNTA CENTRAL: ¿el juego sigue en curso?
        // - SI UN ROL GANÓ (Jester expulsado, Kamikaze detonado, etc.): el
        //   juego YA TERMINÓ → la partida acaba y JAMÁS se ejecutan los
        //   roles afterlife.
        // - SI EL JUEGO SIGUE: nadie ganó por expulsión → ahora sí se puede
        //   asignar afterlife a los elegibles.
        if (AmongUsClient.Instance.GameState != InnerNet.InnerNetClient.GameStates.Started)
        {
            TownOfPlusPlugin.Instance?.Log.LogInfo(
                "[Afterlife] Un rol ganó durante la espera → partida terminada, afterlife cancelado.");
            yield break;
        }

        // Seguridad extra: detonación del Kamikaze activándose (su victoria
        // se dispara al ser expulsado en la reunión de detonación) → nunca
        // convertir a nadie: la victoria debe resolverse primero.
        if (KamikazeManager.DetonacionActivada)
        {
            TownOfPlusPlugin.Instance?.Log.LogInfo(
                "[Afterlife] Detonación del Kamikaze en curso → sin afterlife.");
            yield break;
        }

        // ── 3) EL JUEGO SIGUE → ASIGNAR AFTERLIFE ───────────────────────────
        // IMPORTANTE: cada rol afterlife intenta su conversión de forma
        // INDEPENDIENTE (antes, un yield break de la sección del Cerrajero
        // abortaba la corrutina entera y el Saboteador nunca llegaba a
        // evaluarse si la tirada del Cerrajero fallaba). La compuerta se
        // re-verifica antes de cada conversión por si el juego acaba en medio.
        yield return CoIntentarCerrajero();

        if (AmongUsClient.Instance.GameState != InnerNet.InnerNetClient.GameStates.Started ||
            KamikazeManager.DetonacionActivada)
        {
            TownOfPlusPlugin.Instance?.Log.LogInfo(
                "[Afterlife] El juego terminó durante la conversión → se cancela el resto de afterlife.");
            yield break;
        }

        yield return CoIntentarHuesped();

        if (AmongUsClient.Instance.GameState != InnerNet.InnerNetClient.GameStates.Started ||
            KamikazeManager.DetonacionActivada)
        {
            TownOfPlusPlugin.Instance?.Log.LogInfo(
                "[Afterlife] El juego terminó durante la conversión → se cancela el resto de afterlife.");
            yield break;
        }

        yield return CoIntentarBenefactor();

        if (AmongUsClient.Instance.GameState != InnerNet.InnerNetClient.GameStates.Started ||
            KamikazeManager.DetonacionActivada)
        {
            TownOfPlusPlugin.Instance?.Log.LogInfo(
                "[Afterlife] El juego terminó durante la conversión → se cancela el resto de afterlife.");
            yield break;
        }

        yield return CoIntentarSaboteador();

        if (AmongUsClient.Instance.GameState != InnerNet.InnerNetClient.GameStates.Started ||
            KamikazeManager.DetonacionActivada)
        {
            TownOfPlusPlugin.Instance?.Log.LogInfo(
                "[Afterlife] El juego terminó durante la conversión → se cancela el resto de afterlife.");
            yield break;
        }

        yield return CoIntentarAmalgama();

        // Al terminar la ronda de afterlife, el host fuerza una foto de
        // estado para que los clientes apliquen YA las conversiones (vivo/
        // muerto, rol afterlife y cuerpos) sin esperar al siguiente tick.
        EstadoPartidaSync.ForzarSync();
    }

    /// <summary>
    ///     AMALGAMA (afterlife NEUTRAL): mismo patrón que Cerrajero/Saboteador,
    ///     pero SOLO para jugadores que eran NEUTRALES cuando estaban vivos
    ///     (los afterlife nunca cruzan de facción).
    /// </summary>
    private static IEnumerator CoIntentarAmalgama()
    {
        // REGLA DE LA AMALGAMA: SOLO UNA por partida. Si ya SE DESIGNÓ una
        // (esté viva, muerta o haya revivido), no se designa ninguna más.
        if (_amalgamaAsignada)
        {
            yield break;
        }

        var data = CustomRoleUtils.GetAssignData((RoleTypes)RoleId.Get<AmalgamaRole>());

        if (data.Count <= 0)
        {
            yield break;
        }

        var activos = CustomRoleUtils.GetActiveRoles().OfType<AmalgamaRole>().Count();
        if (activos >= data.Count)
        {
            // Ya existe una Amalgama activa → no designar otra.
            yield break;
        }

        if (data.Chance < 100 && HashRandom.Next(101) > data.Chance)
        {
            yield break;
        }

        var candidatos = PlayerControl.AllPlayerControls.ToArray().Where(x =>
            x != null && x.Data != null && !x.Data.Disconnected &&
            x.Data.IsDead &&
            x != _exiliadoActual &&
            !YaProcesado(x) &&
            !EsRolDeExpulsion(x.GetRoleWhenAlive()) &&
            x.Data.Role is not AmalgamaRole &&
            x.CanGetGhostRole() &&
            EsNeutralCuandoVivo(x) &&
            PuedeRecibirAfterlife(x)).ToList();

        TownOfPlusPlugin.Instance?.Log.LogInfo(
            $"[Amalgama] WrapUp: {candidatos.Count} neutrales muertos elegibles.");

        if (candidatos.Count == 0)
        {
            yield break;
        }

        for (var i = candidatos.Count - 1; i > 0; i--)
        {
            var j = HashRandom.Next(i + 1);
            (candidatos[i], candidatos[j]) = (candidatos[j], candidatos[i]);
        }

        TownOfPlusPlugin.Instance?.Log.LogInfo(
            $"[Amalgama] WrapUp: convirtiendo a {candidatos[0].Data?.PlayerName} en Amalgama.");

        // Se designó la única Amalgama de la partida: aunque luego muera o
        // reviva, ya no se designa ninguna otra.
        _amalgamaAsignada = true;

        ConvertirAmalgama(candidatos[0]);
    }

    private static IEnumerator CoIntentarCerrajero()
    {
        // Leer los sliders vanilla del rol: # DE ROL (Count) y PROBABILIDAD % (Chance).
        var data = CustomRoleUtils.GetAssignData((RoleTypes)RoleId.Get<CerrajeroRole>());

        // 1. Desactivado si el slider # DE ROL está en 0, o ya hay tantos
        //    afterlife convertidos como permite el slider # DE ROL.
        if (data.Count <= 0)
        {
            yield break;
        }

        var activos = CustomRoleUtils.GetActiveRoles().OfType<CerrajeroRole>().Count();
        if (activos >= data.Count)
        {
            yield break;
        }

        // 2-3. Probabilidad del slider PROBABILIDAD % (patrón TOU Mira: HashRandom).
        var chance = data.Chance;
        if (chance < 100 && HashRandom.Next(101) > chance)
        {
            yield break;
        }

        // Filtros de elegibilidad (mismo patrón robusto que el Saboteador/TOU Mira):
        // - muerto (IsDead; el exiliado ya está muerto en el WrapUp)
        // - no desconectado
        // - facción tripulante cuando VIVO (el rol actual de un muerto ya es
        //   su fantasma vanilla, por eso se usa GetRoleWhenAlive)
        // - que no sea ya un afterlife (CanGetGhostRole)
        var candidatos = PlayerControl.AllPlayerControls.ToArray().Where(x =>
            x != null && x.Data != null && !x.Data.Disconnected &&
            x.Data.IsDead &&
            x != _exiliadoActual &&
            !YaProcesado(x) &&
            !EsRolDeExpulsion(x.GetRoleWhenAlive()) &&
            x.Data.Role is not CerrajeroRole &&
            x.CanGetGhostRole() &&
            // REGLA afterlife: Kamikaze/Jester (y roles exile-win similares)
            // solo reciben afterlife si YA FALLARON su condición de victoria.
            PuedeRecibirAfterlife(x) &&
            EsTripulanteCuandoVivo(x)).ToList();

        TownOfPlusPlugin.Instance?.Log.LogInfo(
            $"[Cerrajero] WrapUp: {candidatos.Count} tripulantes muertos elegibles.");

        if (candidatos.Count == 0)
        {
            yield break;
        }

        // Barajado aleatorio y elección de 1 (patrón Shuffle + TakeFirst).
        for (var i = candidatos.Count - 1; i > 0; i--)
        {
            var j = HashRandom.Next(i + 1);
            (candidatos[i], candidatos[j]) = (candidatos[j], candidatos[i]);
        }

        TownOfPlusPlugin.Instance?.Log.LogInfo(
            $"[Cerrajero] WrapUp: convirtiendo a {candidatos[0].Data?.PlayerName} en Cerrajero.");

        ConvertirAfterlife(candidatos[0]);
    }

    /// <summary>
    ///     HUÉSPED (afterlife crew): SÓLO para tripulantes muertos (cuando
    ///     vivos). Mismo patrón que el Cerrajero: filtra con GetRoleWhenAlive,
    ///     CanGetGhostRole y PuedeRecibirAfterlife, baraja y elige 1.
    /// </summary>
    private static IEnumerator CoIntentarHuesped()
    {
        // Leer los sliders vanilla del rol: # DE ROL (Count) y PROBABILIDAD % (Chance).
        var data = CustomRoleUtils.GetAssignData((RoleTypes)RoleId.Get<HuespedRole>());

        // 1. Desactivado si el slider # DE ROL está en 0, o ya hay tantos
        //    Huéspedes convertidos como permite el slider # DE ROL.
        if (data.Count <= 0)
        {
            yield break;
        }

        var activos = CustomRoleUtils.GetActiveRoles().OfType<HuespedRole>().Count();
        if (activos >= data.Count)
        {
            yield break;
        }

        // 2-3. Probabilidad del slider PROBABILIDAD % (patrón TOU Mira: HashRandom).
        var chance = data.Chance;
        if (chance < 100 && HashRandom.Next(101) > chance)
        {
            yield break;
        }

        // Filtros de elegibilidad (mismo patrón robusto que el Cerrajero/TOU Mira):
        // - muerto (IsDead; el exiliado ya está muerto en el WrapUp)
        // - no desconectado
        // - facción tripulante cuando VIVO (GetRoleWhenAlive)
        // - que no sea ya un afterlife (CanGetGhostRole)
        var candidatos = PlayerControl.AllPlayerControls.ToArray().Where(x =>
            x != null && x.Data != null && !x.Data.Disconnected &&
            x.Data.IsDead &&
            x != _exiliadoActual &&
            !YaProcesado(x) &&
            !EsRolDeExpulsion(x.GetRoleWhenAlive()) &&
            x.Data.Role is not HuespedRole &&
            x.Data.Role is not CerrajeroRole &&
            x.CanGetGhostRole() &&
            PuedeRecibirAfterlife(x) &&
            EsTripulanteCuandoVivo(x)).ToList();

        TownOfPlusPlugin.Instance?.Log.LogInfo(
            $"[Huésped] WrapUp: {candidatos.Count} tripulantes muertos elegibles.");

        if (candidatos.Count == 0)
        {
            yield break;
        }

        // Barajado aleatorio y elección de 1 (patrón Shuffle + TakeFirst).
        for (var i = candidatos.Count - 1; i > 0; i--)
        {
            var j = HashRandom.Next(i + 1);
            (candidatos[i], candidatos[j]) = (candidatos[j], candidatos[i]);
        }

        TownOfPlusPlugin.Instance?.Log.LogInfo(
            $"[Huesped] WrapUp: convirtiendo a {candidatos[0].Data?.PlayerName} en Huésped.");

        ConvertirHuesped(candidatos[0]);
    }

    /// <summary>
    ///     BENEFACTOR (afterlife crew): SOLO para tripulantes muertos (cuando
    ///     vivos). Mismo patrón que el Cerrajero/Huésped: filtra con
    ///     GetRoleWhenAlive, CanGetGhostRole y PuedeRecibirAfterlife, baraja y
    ///     elige 1. Luego entrega modificadores al completar tareas.
    /// </summary>
    private static IEnumerator CoIntentarBenefactor()
    {
        // Leer los sliders vanilla del rol: # DE ROL (Count) y PROBABILIDAD % (Chance).
        var data = CustomRoleUtils.GetAssignData((RoleTypes)RoleId.Get<BenefactorRole>());

        // 1. Desactivado si el slider # DE ROL está en 0, o ya hay tantos
        //    Benefactores convertidos como permite el slider # DE ROL.
        if (data.Count <= 0)
        {
            yield break;
        }

        var activos = CustomRoleUtils.GetActiveRoles().OfType<BenefactorRole>().Count();
        if (activos >= data.Count)
        {
            yield break;
        }

        // 2-3. Probabilidad del slider PROBABILIDAD % (patrón TOU Mira: HashRandom).
        var chance = data.Chance;
        if (chance < 100 && HashRandom.Next(101) > chance)
        {
            yield break;
        }

        // Filtros de elegibilidad (patrón de Haunter/Spectre de TOU Mira):
        // - muerto O expulsado en ESTA reunión (x == _exiliadoActual). TOU
        //   Mira usa exactamente (x.Data.IsDead || x == exiled) para sus
        //   ghost roles, así que un tripulante expulsado también puede recibir
        //   el Benefactor en la misma reunión (salvo roles que ganan al ser
        //   expulsados: los bloquean EsRolDeExpulsion/PuedeRecibirAfterlife).
        // - no desconectado
        // - facción tripulante cuando VIVO (GetRoleWhenAlive)
        // - que no sea ya un afterlife (CanGetGhostRole)
        var candidatos = PlayerControl.AllPlayerControls.ToArray().Where(x =>
            x != null && x.Data != null && !x.Data.Disconnected &&
            x.Data.IsDead &&
            x != _exiliadoActual &&
            !YaProcesado(x) &&
            !EsRolDeExpulsion(x.GetRoleWhenAlive()) &&
            x.Data.Role is not BenefactorRole &&
            x.CanGetGhostRole() &&
            PuedeRecibirAfterlife(x) &&
            EsTripulanteCuandoVivo(x)).ToList();

        TownOfPlusPlugin.Instance?.Log.LogInfo(
            $"[Benefactor] WrapUp: {candidatos.Count} tripulantes muertos elegibles.");

        if (candidatos.Count == 0)
        {
            yield break;
        }

        // Barajado aleatorio y elección de 1 (patrón Shuffle + TakeFirst).
        for (var i = candidatos.Count - 1; i > 0; i--)
        {
            var j = HashRandom.Next(i + 1);
            (candidatos[i], candidatos[j]) = (candidatos[j], candidatos[i]);
        }

        TownOfPlusPlugin.Instance?.Log.LogInfo(
            $"[Benefactor] WrapUp: convirtiendo a {candidatos[0].Data?.PlayerName} en Benefactor.");

        ConvertirBenefactor(candidatos[0]);
    }

    private static IEnumerator CoIntentarSaboteador()
    {
        // ── SABOTEADOR (afterlife impostor) ─────────────────────────────────
        // MECÁNICA DE TOU MIRA (GhostRoleEvents.CoSetGhostwalkers): filtrar con
        // GetRoleWhenAlive() + CanGetGhostRole() (NO con Data.Role, que en los
        // muertos ya es ImpostorGhost) y convertir con RpcChangeRole.
        // La probabilidad y el contador son los sliders del rol: no se fuerza
        // ninguna conversión (la tirada inmediata ya respeta ambos valores).
        var dataSabo = CustomRoleUtils.GetAssignData((RoleTypes)RoleId.Get<SaboteadorRole>());

        var activosSabo = CustomRoleUtils.GetActiveRoles().OfType<SaboteadorRole>().Count();

        if (dataSabo.Count <= 0)
        {
            TownOfPlusPlugin.Instance?.Log.LogInfo(
                "[Saboteador] WrapUp: # DE ROL del Saboteador está en 0 → no habrá conversión.");
            yield break;
        }

        if (activosSabo >= dataSabo.Count)
        {
            TownOfPlusPlugin.Instance?.Log.LogInfo(
                $"[Saboteador] WrapUp: ya hay {activosSabo}/{dataSabo.Count} Saboteadores → no convierte a más.");
            yield break;
        }

        if (dataSabo.Chance < 100 && HashRandom.Next(101) > dataSabo.Chance)
        {
            TownOfPlusPlugin.Instance?.Log.LogInfo(
                $"[Saboteador] WrapUp: falló la tirada de probabilidad ({dataSabo.Chance}%) → sin conversión esta reunión.");
            yield break;
        }

        var candidatosSabo = PlayerControl.AllPlayerControls.ToArray().Where(x =>
            x != null && x.Data != null && !x.Data.Disconnected &&
            x.Data.IsDead &&
            x != _exiliadoActual &&
            !YaProcesado(x) &&
            !EsRolDeExpulsion(x.GetRoleWhenAlive()) &&
            x.Data.Role is not SaboteadorRole &&
            // REGLA afterlife: Kamikaze/Jester (y roles exile-win similares)
            // NO reciben afterlife si aún pueden cumplir su victoria especial
            // (expulsión en la reunión de detonación / expulsión Jester).
            // Solo entran si YA FALLARON (ver PuedeRecibirAfterlife). Antes
            // se excluía al Kamikaze de forma incondicional comparando
            // Data.Role (que en un muerto ya es ImpostorGhost): eso nunca
            // filtraba nada y de paso podía convertir a un Kamikaze que aún
            // podía detonar, rompiendo su arco.
            x.CanGetGhostRole() &&
            EsImpostorCuandoVivo(x) &&
            PuedeRecibirAfterlife(x)).ToList();

        TownOfPlusPlugin.Instance?.Log.LogInfo(
            $"[Saboteador] WrapUp: {candidatosSabo.Count} impostores muertos elegibles.");

        if (candidatosSabo.Count == 0)
        {
            yield break;
        }

        for (var i = candidatosSabo.Count - 1; i > 0; i--)
        {
            var j = HashRandom.Next(i + 1);
            (candidatosSabo[i], candidatosSabo[j]) = (candidatosSabo[j], candidatosSabo[i]);
        }

        TownOfPlusPlugin.Instance?.Log.LogInfo(
            $"[Saboteador] WrapUp: convirtiendo a {candidatosSabo[0].Data?.PlayerName} en Saboteador.");

        ConvertirSaboteador(candidatosSabo[0]);
    }

    /// <summary>
    ///     Facción ORIGINAL de un jugador cuando estaba vivo. Los afterlife
    ///     NUNCA cruzan de facción: crew → crew, impostor → impostor,
    ///     neutral → neutral.
    /// </summary>
    public enum FaccionAfterlife
    {
        Tripulante,
        Impostor,
        Neutral,
    }

    /// <summary>
    ///     Facción del jugador CUANDO ESTABA VIVO (patrón TOU Mira: el rol
    ///     ACTUAL de un muerto ya es su fantasma vanilla, así que se usa
    ///     GetRoleWhenAlive, que conserva el rol original). Punto ÚNICO de
    ///     verdad para decidir qué afterlife puede recibir cada jugador; así
    ///     cualquier afterlife futuro hereda el filtro automáticamente.
    ///     Devuelve null si no se puede determinar (nunca se asume neutral).
    /// </summary>
    public static FaccionAfterlife? FaccionCuandoVivo(PlayerControl? jugador)
    {
        if (jugador?.Data == null)
        {
            return null;
        }

        try
        {
            var rol = jugador.GetRoleWhenAlive();
            var faccion = ClasificarFaccion(rol);
            if (faccion.HasValue)
            {
                return faccion;
            }

            // Respaldo: el rol actual (solo fiable para vivos; para un muerto
            // suele ser el fantasma vanilla, por eso solo se usa si
            // GetRoleWhenAlive no dio nada).
            return ClasificarFaccion(jugador.Data.Role);
        }
        catch
        {
            return null;
        }
    }

    private static FaccionAfterlife? ClasificarFaccion(RoleBehaviour? rol)
    {
        if (rol == null)
        {
            return null;
        }

        try
        {
            // Helpers canónicos de TOU: IsImpostor (Team/TeamType 1),
            // IsNeutral (ICustomRole Team 2) e IsCrewmate (Team/TeamType 0).
            if (rol.IsImpostor())
            {
                return FaccionAfterlife.Impostor;
            }

            if (rol.IsNeutral())
            {
                return FaccionAfterlife.Neutral;
            }

            if (rol.IsCrewmate())
            {
                return FaccionAfterlife.Tripulante;
            }

            // Respaldo por Team para roles que no expongan bien las flags.
            if (rol is ITownOfUsRole touRol)
            {
                return touRol.Team switch
                {
                    ModdedRoleTeams.Impostor => FaccionAfterlife.Impostor,
                    ModdedRoleTeams.Custom => FaccionAfterlife.Neutral,
                    ModdedRoleTeams.Crewmate => FaccionAfterlife.Tripulante,
                    _ => null,
                };
            }
        }
        catch
        {
            // Interop roto: no clasificar.
        }

        return null;
    }

    /// <summary>¿Era IMPOSTOR este jugador cuando estaba vivo?</summary>
    public static bool EsImpostorCuandoVivo(PlayerControl jugador) =>
        FaccionCuandoVivo(jugador) == FaccionAfterlife.Impostor;

    /// <summary>¿Era TRIPULANTE este jugador cuando estaba vivo?</summary>
    public static bool EsTripulanteCuandoVivo(PlayerControl jugador) =>
        FaccionCuandoVivo(jugador) == FaccionAfterlife.Tripulante;

    /// <summary>¿Era NEUTRAL este jugador cuando estaba vivo?</summary>
    public static bool EsNeutralCuandoVivo(PlayerControl jugador) =>
        FaccionCuandoVivo(jugador) == FaccionAfterlife.Neutral;

    /// <summary>
    ///     4. RPC de conversión: el host cambia el rol a afterlife; TODOS los
    ///     clientes reciben el cambio (Initialize aplica fantasma + mecánicas).
    ///     El rol queda persistido en los datos de la partida (reconexión OK).
    ///     Usa RpcChangeRole (como ConvertirSaboteador/TOU Mira) para convertir
    ///     a un muerto cuyo rol actual ya es su fantasma vanilla.
    /// </summary>
    public static void ConvertirAfterlife(PlayerControl jugador)
    {
        if (jugador?.Data == null)
        {
            return;
        }

        // REGLA NO NEGOCIABLE: NUNCA asignar afterlife a un jugador VIVO.
        if (!jugador.Data.IsDead)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Afterlife] INTENTO BLOQUEADO: convertir a VIVO {jugador.Data.PlayerName} en Cerrajero afterlife.");
            return;
        }

        jugador.RpcChangeRole(RoleId.Get<CerrajeroRole>());
    }

    /// <summary>
    ///     4. RPC de conversión del Huésped: el host cambia el rol a afterlife;
    ///     TODOS los clientes reciben el cambio (Initialize aplica fantasma +
    ///     mecánicas). Mismo patrón que ConvertirAfterlife (RpcChangeRole).
    /// </summary>
    public static void ConvertirHuesped(PlayerControl jugador)
    {
        if (jugador?.Data == null)
        {
            return;
        }

        // REGLA NO NEGOCIABLE: NUNCA asignar afterlife a un jugador VIVO.
        if (!jugador.Data.IsDead)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Afterlife] INTENTO BLOQUEADO: convertir a VIVO {jugador.Data.PlayerName} en Huésped afterlife.");
            return;
        }

        jugador.RpcChangeRole(RoleId.Get<HuespedRole>());
    }

    /// <summary>
    ///     Conversión de un tripulante muerto a Benefactor por RPC del host.
    ///     Mismo patrón que ConvertirHuesped: RpcChangeRole para convertir un
    ///     muerto cuyo rol actual ya es su fantasma vanilla.
    /// </summary>
    public static void ConvertirBenefactor(PlayerControl jugador)
    {
        if (jugador?.Data == null)
        {
            return;
        }

        // REGLA NO NEGOCIABLE: NUNCA asignar afterlife a un jugador VIVO.
        if (!jugador.Data.IsDead)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Afterlife] INTENTO BLOQUEADO: convertir a VIVO {jugador.Data.PlayerName} en Benefactor afterlife.");
            return;
        }

        jugador.RpcChangeRole(RoleId.Get<BenefactorRole>());
    }

    /// <summary>
    ///     Conversión de un impostor muerto a Saboteador por RPC del host.
    ///     USA RpcChangeRole como TOU Mira (GhostRoleEvents usa
    ///     player.RpcChangeRole(RoleId.Get&lt;HaunterRole&gt;()) para sus
    ///     afterlife): el RpcSetRole vanilla/custom directo fallaba para
    ///     convertir un muerto cuyo rol actual es ImpostorGhost.
    /// </summary>
    public static void ConvertirSaboteador(PlayerControl jugador)
    {
        if (jugador?.Data == null)
        {
            return;
        }

        // REGLA NO NEGOCIABLE: NUNCA asignar afterlife a un jugador VIVO.
        if (!jugador.Data.IsDead)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Afterlife] INTENTO BLOQUEADO: convertir a VIVO {jugador.Data.PlayerName} en Saboteador afterlife.");
            return;
        }

        jugador.RpcChangeRole(RoleId.Get<SaboteadorRole>());
    }

    /// <summary>
    ///     Conversión de CUALQUIER muerto elegible (crew, impostor o neutral
    ///     cuando vivo) a Amalgama (afterlife neutral), por RPC del host.
    /// </summary>
    public static void ConvertirAmalgama(PlayerControl jugador)
    {
        if (jugador?.Data == null)
        {
            return;
        }

        // REGLA NO NEGOCIABLE: NUNCA asignar afterlife a un jugador VIVO.
        if (!jugador.Data.IsDead)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Afterlife] INTENTO BLOQUEADO: convertir a VIVO {jugador.Data.PlayerName} en Amalgama afterlife.");
            return;
        }

        jugador.RpcChangeRole(RoleId.Get<AmalgamaRole>());
    }
}