using System;
using System.Collections;
using System.Collections.Generic;
using Il2CppInterop.Runtime.InteropTypes;
using MiraAPI.GameOptions;
using MiraAPI.Hud;
using MiraAPI.Networking;
using MiraAPI.Utilities.Assets;
using Reactor.Utilities;
using TownOfPlus.Buttons.Impostor.ImpostorKilling;
using TownOfPlus.Networking;
using TownOfPlus.Options.Impostor.ImpostorKilling;
using TownOfPlus.Roles.Impostor.ImpostorKilling;
using TownOfPlus.Utilities;
using TownOfUs.Networking;
using TownOfUs.Roles;
using TownOfUs.Utilities;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TownOfPlus.Modules;

/// <summary>
///     ESTADO Y MOTOR DEL RESIDUO (impostor killing).
///
///     FLUJO (host autoritativo, atómico):
///     1. El Residuo pulsa Dejar Cuerpo junto a un ducto. Su cliente entra
///        PRIMERO al ducto con el flujo vanilla (RpcEnterVent) y solo si
///        `inVent` se confirma pide al host dejar el cuerpo (RPC 453).
///     2. El host revalida rol/distancia/ducto, espera 0.5 s y difunde el
///        inicio del limo (RPC 454) con posición, ducto y duración. Si algo
///        falla envía ResiduoCancelar (RPC 462) y NO se gasta cooldown.
///     3. En CADA cliente se crea un GameObject de limo normal (NO es un
///        PlayerControl: nadie puede seleccionarlo, matarlo ni usar
///        habilidades contra él). El dueño lo mueve con WASD y difunde su
///        posición por un RPC unreliable (RPC 455); los demás interpolan.
///     4. El host detecta la víctima válida: EXACTAMENTE 1 jugador vivo no
///        impostor dentro del radio del limo. La difunde (RPC 456) y todos
///        aplican la ralentización del 75% y la animación de baba.
///     5. Al agotarse el tiempo, el host mata a esa víctima con causa
///        "ResiduoRole" (sin teletransportar al asesino) y difunde el fin con
///        la explosión (RPC 457). El dueño sale del MISMO ducto con el flujo
///        vanilla y recupera cámara/luz/visión/control.
///     6. Cada cliente reproduce Explosion.wav y destruye el limo; el dueño
///        arranca el cooldown de Dejar Cuerpo una sola vez. El kill vanilla se
///        reinicia 1 s antes de que el limo explote.
/// </summary>
public static class ResiduoManager
{
    /// <summary>Radio en el que el limo puede atrapar a una víctima.</summary>
    public const float RadioVictima = 1.7f;

    /// <summary>Distancia máxima al ducto para poder usar Dejar Cuerpo.</summary>
    public const float DistanciaVent = 1.35f;

    /// <summary>
    ///     Velocidad del limo en unidades/segundo. Antes 4.0; ahora -40%
    ///     (2.4) para que se sienta como un jugador con velocidad ~0.75:
    ///     ni lento ni demasiado rápido.
    /// </summary>
    private const float VelocidadLimo = 2.4f;

    /// <summary>
    ///     Radio de colisión del limo: se toma del collider real de un
    ///     tripulante (misma hitbox) y la máscara incluye todo lo que bloquea
    ///     a un crew (paredes, mesas, meteoritos, props).
    /// </summary>
    private const float RadioTripulantePorDefecto = 0.2237f;
    private const float TickRed = 0.05f;
    private const float IntervaloVictima = 0.15f;

    /// <summary>
    ///     Desplazamiento inicial del limo respecto al ducto: nace JUSTO
    ///     ENCIMA del mismo ducto (antes nacía por debajo). Es solo el primer
    ///     candidato: el host elige el primer punto libre de la lista.
    /// </summary>
    private const float DesplazamientoSpawn = 0.35f;

    private const float FpsIdle = 0.10f;
    private const float FpsTransicion = 0.045f;
    private const float FpsBaba = 0.40f; // -75% de velocidad (4x más lento que el reposo)

    /// <summary>
    ///     Multiplicador del dibujo del limo sobre el diámetro de su hitbox:
    ///     ×1.5 (todos los PNG de slime/baba se ven un 50% más grandes)
    ///     manteniendo el centrado por alfa sobre la hitbox.
    /// </summary>
    private const float FactorEscalaLimo = 1.5f;

    private enum EstadoLimo
    {
        Entrando = 4,
        Reposo = 0,
        HaciaBaba = 1,
        Baba = 2,
        HaciaReposo = 3,
    }

    private sealed class LimoLocal
    {
        public byte OwnerId;
        public int VentId;
        public Vector2 Pos;
        public Vector2 Objetivo;
        public Vector2 InicioPos;
        public float Duracion;
        public float Inicio;
        public byte Victima = 255;

        public GameObject Objeto = null!;
        public SpriteRenderer Render = null!;
        public AudioSource Audio = null!;
        public ResiduoSlimeVisual Visual = null!;

        /// <summary>Escala fija del dibujo para que quepa dentro del hitbox.</summary>
        public float Escala = 1f;

        public EstadoLimo Estado = EstadoLimo.Reposo;
        public int Frame;
        public float TimerFrame;
        public bool Moviendo;
        public bool KillCdReiniciado;
    }

    private sealed class LimoHost
    {
        public byte OwnerId;
        public int VentId;
        public float Fin;
        public float ProximoChequeo;
        public byte Victima = 255;
    }

    private static readonly Dictionary<byte, LimoLocal> Limos = new();
    private static readonly Dictionary<byte, LimoHost> Host = new();

    private static IEnumerator? _hostLoop;
    private static float _ultimoEnvio;

    /// <summary>
    ///     Hasta este instante se reaplica la restauración de cámara/luz en cada
    ///     frame tras explotar el limo (la salida del ducto puede reescribirla).
    ///     -1 = sin restauración pendiente.
    /// </summary>
    private static float _restauracionHasta = -1f;

    private static bool _hudBloqueado;
    private static bool _esperandoSlime;
    private static int _ventPendiente = -1;
    private static int _mascaraColision = -1;
    private static float _radioColision = -1f;

    /// <summary>
    ///     Datos del dibujo de un sprite: desplazamiento para que el centro de
    ///     los píxeles opacos caiga sobre la hitbox y tamaño visible máximo
    ///     (para escalar el dibujo al hitbox de un tripulante).
    /// </summary>
    private struct InfoSprite
    {
        public Vector2 Offset;
        public float TamanoVisible;
    }

    /// <summary>
    ///     Se calcula una sola vez por sprite leyendo la textura (los PNG
    ///     incrustados son legibles).
    /// </summary>
    private static readonly Dictionary<Sprite, InfoSprite> _infoSprite = new();

    // ── CONSULTAS ────────────────────────────────────────────────────────────

    /// <summary>¿El jugador local está controlando un limo ahora mismo?</summary>
    public static bool EsSlimeLocal
    {
        get
        {
            var local = PlayerControl.LocalPlayer;
            return local != null && Limos.ContainsKey(local.PlayerId);
        }
    }

    /// <summary>¿Hay un Dejar Cuerpo esperando confirmación del host?</summary>
    public static bool EsperandoSlime => _esperandoSlime;

    /// <summary>¿El jugador local es un Residuo?</summary>
    public static bool EsLocalResiduo
    {
        get
        {
            var local = PlayerControl.LocalPlayer;
            return local != null && local.Data != null && local.Data.Role is ResiduoRole;
        }
    }

    /// <summary>¿Hay algún limo activo en este cliente?</summary>
    public static bool Activo => Limos.Count > 0;

    /// <summary>¿Este jugador tiene un limo activo (su cuerpo está en un ducto)?</summary>
    public static bool ActivoPara(byte playerId) => Limos.ContainsKey(playerId);

    /// <summary>¿Este jugador es la víctima válida actual de algún limo?</summary>
    public static bool EsVictima(byte playerId)
    {
        foreach (var limo in Limos.Values)
        {
            if (limo.Victima == playerId)
            {
                return true;
            }
        }

        return false;
    }

    /// <summary>Segundos que le quedan al limo local (0 si no controla ninguno).</summary>
    public static float TiempoRestanteLocal()
    {
        var local = PlayerControl.LocalPlayer;
        if (local == null || !Limos.TryGetValue(local.PlayerId, out var limo))
        {
            return 0f;
        }

        return Mathf.Max(0f, limo.Duracion - (Time.time - limo.Inicio));
    }

    /// <summary>Ducto más cercano dentro del rango de Dejar Cuerpo, o null.</summary>
    public static Vent? VentCercano(PlayerControl jugador)
    {
        if (jugador?.Data == null || ShipStatus.Instance == null)
        {
            return null;
        }

        Vent? mejor = null;
        var mejorDistancia = DistanciaVent;
        var posicion = jugador.GetTruePosition();

        foreach (var vent in ShipStatus.Instance.AllVents)
        {
            if (vent == null)
            {
                continue;
            }

            var posVent = new Vector2(vent.transform.position.x, vent.transform.position.y);
            var distancia = Vector2.Distance(posicion, posVent);
            if (distancia <= mejorDistancia)
            {
                mejor = vent;
                mejorDistancia = distancia;
            }
        }

        return mejor;
    }

    // ── HOST: INICIO ─────────────────────────────────────────────────────────

    /// <summary>
    ///     HOST: valida la petición y arranca el limo 0.5 s DESPUÉS de que el
    ///     cuerpo haya entrado al ducto. El dueño entra primero (vanilla) y
    ///     solo entonces pide el inicio.
    /// </summary>
    public static void HostSolicitarInicio(PlayerControl residuo, int ventId)
    {
        try
        {
            if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost)
            {
                return;
            }

            if (residuo?.Data == null || residuo.Data.IsDead || residuo.Data.Disconnected ||
                residuo.MyPhysics == null)
            {
                return;
            }

            if (residuo.Data.Role is not ResiduoRole)
            {
                return;
            }

            if (LobbyBehaviour.Instance != null || MeetingHud.Instance != null)
            {
                return;
            }

            if (Host.ContainsKey(residuo.PlayerId) || Limos.ContainsKey(residuo.PlayerId))
            {
                return;
            }

            var vent = ObtenerVent(ventId);
            if (vent == null)
            {
                return;
            }

            var posVent = new Vector2(vent.transform.position.x, vent.transform.position.y);
            if (Vector2.Distance(residuo.GetTruePosition(), posVent) > DistanciaVent + 0.5f)
            {
                return;
            }

            Coroutines.Start(CoAprobarInicio(residuo, ventId, posVent));
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning($"[Residuo] Error al iniciar el limo: {ex.Message}");
        }
    }

    /// <summary>
    ///     HOST: espera 0.5 s desde que el cuerpo entró al ducto, revalida y
    ///     recién ahí crea el estado del limo y difunde el inicio.
    /// </summary>
    private static IEnumerator CoAprobarInicio(PlayerControl residuo, int ventId, Vector2 posVent)
    {
        yield return new WaitForSeconds(0.5f);

        if (residuo?.Data == null || residuo.Data.IsDead || residuo.Data.Disconnected ||
            !EstaDentroDelVent(residuo, ventId) || LobbyBehaviour.Instance != null ||
            MeetingHud.Instance != null ||
            Host.ContainsKey(residuo.PlayerId) || Limos.ContainsKey(residuo.PlayerId))
        {
            ResiduoRpc.EnviarCancelar(residuo, residuo != null ? residuo.PlayerId : (byte)255);
            yield break;
        }

        var duracion = Mathf.Max(1f, OptionGroupSingleton<ResiduoOptions>.Instance.TiempoSlime.Value);

        // El HOST decide el punto exacto de aparición (justo encima del ducto
        // y libre de geometría) y lo difunde: todos los clientes coinciden.
        var posSpawn = BuscarSpawnLibre(posVent);

        Host[residuo.PlayerId] = new LimoHost
        {
            OwnerId = residuo.PlayerId,
            VentId = ventId,
            Fin = Time.time + duracion,
            ProximoChequeo = Time.time + 0.25f,
            Victima = 255,
        };

        ResiduoRpc.EnviarInicio(residuo, ventId, posSpawn, duracion);

        if (_hostLoop == null)
        {
            _hostLoop = Coroutines.Start(CoHost());
        }
    }

    /// <summary>HOST: cancela una petición o un limo sin matar a nadie.</summary>
    public static void HostCancelar(byte ownerId)
    {
        try
        {
            // No se difunde Fin: cancelar NUNCA debe aplicar cooldown ni
            // explosión. Los clientes limpian su copia con ResiduoCancelar.
            Host.Remove(ownerId);
        }
        catch
        {
            // Cancelar nunca debe romper la partida.
        }
    }

    /// <summary>
    ///     TODOS: limpia el limo de un jugador sin explosión, kill ni cooldown.
    ///     Si el jugador local es el dueño, además sale del ducto y restaura
    ///     cámara/luz/HUD.
    /// </summary>
    public static void CancelarEnTodos(byte ownerId)
    {
        try
        {
            if (Limos.TryGetValue(ownerId, out var limo))
            {
                Limos.Remove(ownerId);

                try
                {
                    limo.Audio?.Stop();
                }
                catch
                {
                    // Audio opcional.
                }

                try
                {
                    if (limo.Objeto != null)
                    {
                        Object.Destroy(limo.Objeto);
                    }
                }
                catch
                {
                    // Se destruye igual al cambiar de escena.
                }
            }

            CancelarLocal(ownerId);

            if (_hudBloqueado && !EsSlimeLocal && Limos.Count == 0)
            {
                RestaurarHud();
            }
        }
        catch
        {
            // Cancelar nunca debe romper la partida.
        }
    }

    /// <summary>HOST: bucle autoritativo de víctimas y temporizadores.</summary>
    private static IEnumerator CoHost()
    {
        while (Host.Count > 0)
        {
            yield return new WaitForSeconds(0.1f);

            if (LobbyBehaviour.Instance != null || MeetingHud.Instance != null)
            {
                Host.Clear();
                break;
            }

            var ids = new List<byte>(Host.Keys);
            foreach (var ownerId in ids)
            {
                if (!Host.TryGetValue(ownerId, out var limoHost))
                {
                    continue;
                }

                var residuo = Resolver(ownerId);
                if (residuo?.Data == null || residuo.Data.IsDead || residuo.Data.Disconnected)
                {
                    HostTerminar(ownerId, false);
                    continue;
                }

                if (Time.time >= limoHost.Fin)
                {
                    HostTerminar(ownerId, true);
                    continue;
                }

                if (Time.time < limoHost.ProximoChequeo)
                {
                    continue;
                }

                limoHost.ProximoChequeo = Time.time + IntervaloVictima;
                var victima = DetectarVictima(ownerId, limoHost.VentId);
                if (victima == limoHost.Victima)
                {
                    continue;
                }

                limoHost.Victima = victima;
                ResiduoRpc.EnviarVictima(residuo, victima);
            }
        }

        _hostLoop = null;
    }

    /// <summary>
    ///     HOST: termina el limo. Si toca explotar, mata SOLO si hay
    ///     exactamente 1 víctima válida en el radio; después saca el cuerpo
    ///     del ducto y difunde el fin a todos.
    /// </summary>
    private static void HostTerminar(byte ownerId, bool intentarMatar)
    {
        if (!Host.TryGetValue(ownerId, out var limoHost))
        {
            return;
        }

        Host.Remove(ownerId);

        var residuo = Resolver(ownerId);
        var posicion = PosicionActual(ownerId, limoHost.VentId);
        byte victima = 255;

        if (intentarMatar && residuo?.Data != null && !residuo.Data.IsDead)
        {
            victima = DetectarVictima(ownerId, limoHost.VentId);
            if (victima != 255)
            {
                var objetivo = Resolver(victima);
                if (objetivo?.Data != null && !objetivo.Data.IsDead)
                {
                    try
                    {
                        residuo.RpcSpecialMurder(
                            objetivo, MeetingCheck.OutsideMeeting,
                            resetKillTimer: false,
                            teleportMurderer: false,
                            showKillAnim: false,
                            playKillSound: false,
                            causeOfDeath: "ResiduoRole");
                    }
                    catch (Exception ex)
                    {
                        TownOfPlusPlugin.Instance?.Log.LogWarning(
                            $"[Residuo] RpcSpecialMurder falló ({ex.Message}); usando RpcCustomMurder.");
                        try
                        {
                            residuo.RpcCustomMurder(objetivo, MeetingCheck.OutsideMeeting);
                        }
                        catch
                        {
                            // Sin kill: el limo igual explota y termina.
                        }
                    }
                }
                else
                {
                    victima = 255;
                }
            }
        }

        // El cuerpo sale del ducto desde el CLIENTE DEL DUEÑO (FinalizarLocal).
        // El host no puede forzar RpcExitVent por otro jugador sin arriesgar
        // el anticheat del juego.
        ResiduoRpc.EnviarFin(residuo, ownerId, victima, posicion);
    }

    // ── DUEÑO: ENTRADA AL DUCTO ─────────────────────────────────────────────

    /// <summary>
    ///     DUEÑO: entra al ducto con el flujo vanilla y SOLO si la entrada
    ///     funciona pide al host que arranque el limo. No inicia cooldown ni
    ///     temporizador hasta que el limo exista de verdad.
    /// </summary>
    public static void SolicitarDejarCuerpoLocal(PlayerControl local, int ventId)
    {
        if (local?.Data == null || local.Data.IsDead || _esperandoSlime ||
            Limos.ContainsKey(local.PlayerId))
        {
            return;
        }

        _esperandoSlime = true;
        _ventPendiente = ventId;
        Coroutines.Start(CoEsperarEntrada(local, ventId));
    }

    private static IEnumerator CoEsperarEntrada(PlayerControl local, int ventId)
    {
        // Entrada EXACTAMENTE como el botón vanilla de ducto (Engineer/Jester
        // de Town of Us): RpcEnterVent + flechas. Nada de moveable ni de
        // ResetMoveState: eso cortaba la animación vanilla y el cuerpo se
        // quedaba fuera de la alcantarilla.
        try
        {
            if (!local.inVent && local.MyPhysics != null)
            {
                local.MyPhysics.RpcEnterVent(ventId);
                ObtenerVent(ventId)?.SetButtons(true);
            }
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Residuo] No se pudo entrar al ducto: {ex.Message}");
        }

        // Espera a que la animación termine de meter el cuerpo (inVent solo no
        // basta: se activa antes de acabar el caminar hacia el ducto).
        var espera = 0f;
        while (espera < 1.6f && !EntradaConfirmada(local, ventId) &&
               local.Data != null && !local.Data.IsDead)
        {
            espera += Time.deltaTime;
            yield return null;
        }

        if (!EntradaConfirmada(local, ventId))
        {
            CancelarLocal(local.PlayerId);
            yield break;
        }

        // Un frame de asentamiento y revalidación: la animación vanilla ya
        // terminó (EntradaConfirmada exige inVent + distancia al ducto). El
        // host espera después 0.5 s exactos antes de crear el limo.
        yield return null;

        if (local.Data == null || local.Data.IsDead || !EntradaConfirmada(local, ventId))
        {
            CancelarLocal(local.PlayerId);
            yield break;
        }

        // Sin flechas: no puede cambiar de ducto mientras dura el limo.
        ObtenerVent(ventId)?.SetButtons(false);

        // Cuerpo dentro: bloquear HUD mientras el host confirma y aparece el limo.
        BloquearHud();
        ResiduoRpc.EnviarDejarCuerpo(local, ventId);

        // Si el host no arranca en 3 s, se cancela sin gastar cooldown.
        var limite = 0f;
        while (_esperandoSlime && limite < 3f)
        {
            limite += Time.deltaTime;
            yield return null;
        }

        if (_esperandoSlime)
        {
            ResiduoRpc.EnviarCancelar(local, local.PlayerId);
            CancelarLocal(local.PlayerId);
        }
    }

    /// <summary>
    ///     Dueño: el cuerpo está REALMENTE dentro del ducto (inVent, el ducto
    ///     activo es el mismo y ya llegó a su posición). Evita dar por buena la
    ///     entrada antes de que acabe la animación vanilla.
    /// </summary>
    private static bool EntradaConfirmada(PlayerControl local, int ventId)
    {
        if (local?.Data == null || local.Data.IsDead || !local.inVent)
        {
            return false;
        }

        try
        {
            var activo = Vent.currentVent;
            if (activo != null && activo.Id != ventId)
            {
                return false;
            }
        }
        catch
        {
            // Sin ducto activo se usa la distancia.
        }

        var vent = ObtenerVent(ventId);
        if (vent == null)
        {
            return false;
        }

        return Vector2.Distance(local.GetTruePosition(), vent.transform.position) <= 0.75f;
    }

    /// <summary>Dueño: sale del ducto y restaura HUD/control sin cooldown.</summary>
    public static void CancelarLocal(byte ownerId)
    {
        try
        {
            var local = PlayerControl.LocalPlayer;
            if (local == null || local.PlayerId != ownerId)
            {
                return;
            }

            var ventId = _ventPendiente;
            _ventPendiente = -1;
            _esperandoSlime = false;
            Coroutines.Start(CoSalirVentYRestaurar(local, ventId, false));
        }
        catch
        {
            // Cancelar nunca debe romper la partida.
        }
    }

    /// <summary>
    ///     Dueño: sale del ducto vanilla y, cuando ya está fuera, restaura
    ///     cámara, luz y control. `aplicarCooldown` solo al terminar el limo.
    /// </summary>
    private static IEnumerator CoSalirVentYRestaurar(PlayerControl local, int ventId, bool aplicarCooldown)
    {
        // La cámara vuelve YA al cuerpo: no debe quedarse mirando la
        // explosión mientras se procesa la salida del ducto.
        RestaurarCamaraYLuzLocal();

        // Salida EXACTAMENTE como el botón vanilla: se usa el ducto en el que
        // está REALMENTE el cuerpo (Vent.currentVent) y, si no se puede leer,
        // el que se guardó al entrar. Después se ocultan las flechas y se
        // llama RpcExitVent desde el cliente dueño del cuerpo.
        var ventSalida = ventId;
        try
        {
            var actual = Vent.currentVent;
            if (actual != null)
            {
                ventSalida = actual.Id;
            }
        }
        catch
        {
            // Se usa el id guardado al entrar.
        }

        try
        {
            if (ventSalida >= 0)
            {
                ObtenerVent(ventSalida)?.SetButtons(false);
            }
        }
        catch
        {
            // Las flechas se ocultan igual al salir.
        }

        try
        {
            if (local.inVent && local.MyPhysics != null)
            {
                if (ventSalida >= 0)
                {
                    local.MyPhysics.RpcExitVent(ventSalida);
                }
                else
                {
                    local.MyPhysics.ExitAllVents();
                }
            }
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Residuo] No se pudo salir del ducto: {ex.Message}");
        }

        var espera = 0f;
        while (local.inVent && espera < 2f)
        {
            espera += Time.deltaTime;
            yield return null;
        }

        // Red de seguridad: si el RPC no limpió el estado, se fuerza la salida
        // (mismo patrón que Town of Us) para no quedar atrapado en el ducto.
        if (local.inVent)
        {
            try
            {
                local.MyPhysics?.ExitAllVents();
                Vent.currentVent = null;
            }
            catch
            {
                // El juego lo corrige al empezar la ronda.
            }
        }

        _esperandoSlime = false;
        RestaurarControlLocal();

        if (aplicarCooldown)
        {
            ResetearBotonLocal();
        }
        else
        {
            CancelarEfectoBotonLocal();
        }

        if (_hudBloqueado)
        {
            RestaurarHud();
        }
    }

    // ── TODOS LOS CLIENTES: LIMO ─────────────────────────────────────────────

    /// <summary>Crea el limo en este cliente (llega por RPC del host).</summary>
    public static void IniciarLocal(byte ownerId, int ventId, Vector2 posicion, float duracion)
    {
        try
        {
            if (Limos.ContainsKey(ownerId))
            {
                return;
            }

            if (ShipStatus.Instance == null || LobbyBehaviour.Instance != null)
            {
                var localFail = PlayerControl.LocalPlayer;
                if (localFail != null && localFail.PlayerId == ownerId)
                {
                    _esperandoSlime = false;
                    ResiduoRpc.EnviarCancelar(localFail, ownerId);
                    CancelarLocal(ownerId);
                }

                return;
            }

            LimoLocal? limo = null;
            try
            {
                limo = CrearLimo(ownerId, ventId, posicion, duracion);
            }
            catch (Exception ex)
            {
                TownOfPlusPlugin.Instance?.Log.LogWarning(
                    $"[Residuo] No se pudo crear el limo: {ex.Message}");
            }

            if (limo == null)
            {
                var localFail = PlayerControl.LocalPlayer;
                if (localFail != null && localFail.PlayerId == ownerId)
                {
                    _esperandoSlime = false;
                    ResiduoRpc.EnviarCancelar(localFail, ownerId);
                    CancelarLocal(ownerId);
                }

                return;
            }

            Limos[ownerId] = limo;
            _ultimoEnvio = -1f;

            var local = PlayerControl.LocalPlayer;
            if (local == null || local.PlayerId != ownerId)
            {
                return;
            }

            // El cuerpo ya está DENTRO del ducto (entró antes de pedir el
            // limo). El temporizador y el cooldown empiezan recién aquí.
            _esperandoSlime = false;
            _ventPendiente = -1;
            _restauracionHasta = -1f;
            IniciarEfectoBotonLocal(duracion);

            // Cámara, luz y controles pasan al limo.
            BloquearHud();

            try
            {
                if (local.lightSource != null)
                {
                    // La luz se cuelga del limo (mismo patrón que Town of Us
                    // con Medium/Puppeteer). Se restaura colgándola del cuerpo.
                    local.lightSource.transform.SetParent(limo.Objeto.transform, false);
                    local.lightSource.transform.localPosition = Vector3.zero;
                    local.lightSource.transform.localRotation = Quaternion.identity;
                    local.lightSource.Initialize(local.Collider.offset / 2f);
                }
            }
            catch
            {
                // La luz es cosmética: no debe impedir el limo.
            }

            try
            {
                var cam = HudManager.Instance != null ? HudManager.Instance.PlayerCam : null;
                if (cam != null && limo.Visual != null)
                {
                    cam.SetTarget(limo.Visual);
                    // Centra la cámara en el limo de golpe (sin paneo desde el cuerpo).
                    cam.centerPosition = limo.Visual.transform.position;
                }
            }
            catch
            {
                // La cámara se reintenta en Actualizar si falla aquí.
            }

            // NO se toca moveable ni se llama ResetMoveState: eso cortaba la
            // corrutina vanilla CoEnterVent y el cuerpo se quedaba fuera del
            // ducto. Vanilla ya inmoviliza al jugador dentro del vent.
            try
            {
                ObtenerVent(ventId)?.SetButtons(false);
            }
            catch
            {
                // Las flechas se ocultan igual al salir.
            }
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning($"[Residuo] Error al crear el limo: {ex.Message}");
        }
    }

    /// <summary>Actualiza la víctima válida del limo (llega por RPC del host).</summary>
    public static void AplicarVictima(byte ownerId, byte victima)
    {
        if (Limos.TryGetValue(ownerId, out var limo))
        {
            limo.Victima = victima;
        }
    }

    /// <summary>Recibe la posición del dueño (RPC unreliable).</summary>
    public static void RecibirPosicion(byte ownerId, Vector2 posicion)
    {
        if (Limos.TryGetValue(ownerId, out var limo))
        {
            limo.Objetivo = posicion;
        }
    }

    /// <summary>
    ///     Termina el limo en este cliente: explosión, destrucción del objeto
    ///     y (si es el dueño) devolución de cámara/luz/controles y cooldown.
    /// </summary>
    public static void FinalizarLocal(byte ownerId, byte victima, Vector2 posicion)
    {
        try
        {
            if (!Limos.TryGetValue(ownerId, out var limo))
            {
                return;
            }

            Limos.Remove(ownerId);

            try
            {
                if (limo.Audio != null)
                {
                    limo.Audio.Stop();
                }
            }
            catch
            {
                // Audio opcional.
            }

            var local = PlayerControl.LocalPlayer;
            var eraDueno = local != null && local.PlayerId == ownerId;

            // ANTES de destruir el objeto del limo: la luz del cuerpo es hija
            // del limo mientras dura, y si se destruye primero el campo de
            // visión se queda en el punto de la explosión. Se devuelve la
            // cámara y la luz al cuerpo original aquí mismo.
            if (eraDueno)
            {
                RestaurarCamaraYLuzLocal();
                _restauracionHasta = Time.time + 0.8f;
            }

            try
            {
                if (limo.Objeto != null)
                {
                    Object.Destroy(limo.Objeto);
                }
            }
            catch
            {
                // El objeto se destruye igual al cambiar de escena.
            }

            // La explosión suena SIEMPRE al llegar el temporizador a 0.
            ReproducirExplosion(posicion);

            if (eraDueno)
            {
                // Sale del MISMO ducto con el flujo vanilla y, cuando ya está
                // fuera, restaura cámara/FOV/control y aplica el cooldown.
                Coroutines.Start(CoSalirVentYRestaurar(local!, limo.VentId, true));
            }

            // Restaura el HUD del dueño aunque OTRO Residuo siga con su limo.
            if (_hudBloqueado && !eraDueno && Limos.Count == 0)
            {
                RestaurarHud();
            }
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning($"[Residuo] Error al terminar el limo: {ex.Message}");
        }
    }

    /// <summary>Motor por frame (HudManager.Update).</summary>
    public static void Actualizar()
    {
        try
        {
            if (Limos.Count > 0)
            {
                var ids = new List<byte>(Limos.Keys);
                foreach (var ownerId in ids)
                {
                    if (!Limos.TryGetValue(ownerId, out var limo) || limo.Objeto == null)
                    {
                        continue;
                    }

                    var local = PlayerControl.LocalPlayer;
                    var esDueno = local != null && local.PlayerId == ownerId;

                    if (esDueno)
                    {
                        // Red de seguridad: si el FIN del host no llegara
                        // (paquete perdido, host caído), el dueño termina el
                        // limo solo y sale del ducto. Nunca se queda atrapado.
                        if (limo.Duracion > 0f && Time.time - limo.Inicio > limo.Duracion + 2f)
                        {
                            FinalizarLocal(ownerId, limo.Victima, limo.Pos);
                            continue;
                        }

                        ActualizarMovimientoLocal(limo);

                        // 1 s antes de que el limo explote, el kill vanilla
                        // vuelve a quedar con el cooldown configurado en sala.
                        if (!limo.KillCdReiniciado &&
                            limo.Duracion - (Time.time - limo.Inicio) <= 1f)
                        {
                            limo.KillCdReiniciado = true;
                            try
                            {
                                local!.SetKillTimer(local.GetKillCooldown());
                            }
                            catch
                            {
                                // El HUD del kill se corrige solo.
                            }
                        }
                    }
                    else
                    {
                        ActualizarInterpolacion(limo);
                    }

                    ActualizarAnimacion(limo);
                    ActualizarAudio(limo);
                }
            }

            if (EsSlimeLocal || _esperandoSlime)
            {
                BloquearHud();
            }
            else if (_hudBloqueado)
            {
                RestaurarHud();
            }

            // Reaplica cámara/luz al cuerpo durante ~0.8 s tras la explosión:
            // la salida del ducto (o el propio juego) puede reescribir el
            // target de la cámara justo en ese momento y dejar el campo de
            // visión en el punto donde murió el limo.
            if (_restauracionHasta > 0f)
            {
                if (Time.time > _restauracionHasta)
                {
                    _restauracionHasta = -1f;
                }
                else if (!EsSlimeLocal && !_esperandoSlime)
                {
                    RestaurarCamaraYLuzLocal();
                }
            }
        }
        catch
        {
            // El HUD nunca debe romperse por un limo.
        }
    }

    /// <summary>Limpieza total: reunión, fin de partida, cambio de rol, intro.</summary>
    public static void ReiniciarTodo()
    {
        try
        {
            var ventPendiente = _ventPendiente;

            Host.Clear();
            _esperandoSlime = false;
            _ventPendiente = -1;
            _restauracionHasta = -1f;

            // Los datos de colisión dependen del cuerpo local: se recalculan
            // en la ronda siguiente.
            _mascaraColision = -1;
            _radioColision = -1f;

            if (_hostLoop != null)
            {
                try
                {
                    Coroutines.Stop(_hostLoop);
                }
                catch
                {
                    // Si ya terminó, no pasa nada.
                }

                _hostLoop = null;
            }

            var local = PlayerControl.LocalPlayer;
            var eraLocal = local != null && Limos.ContainsKey(local.PlayerId);

            foreach (var limo in Limos.Values)
            {
                try
                {
                    if (limo.Audio != null)
                    {
                        limo.Audio.Stop();
                    }

                    if (limo.Objeto != null)
                    {
                        Object.Destroy(limo.Objeto);
                    }
                }
                catch
                {
                    // Ignorar limpiezas individuales fallidas.
                }
            }

            Limos.Clear();

            if (eraLocal)
            {
                RestaurarControlLocal();
                ResetearBotonLocal();

                // Nunca dejar el cuerpo atrapado en el ducto tras limpiar.
                try
                {
                    if (local != null && local.inVent)
                    {
                        if (ventPendiente >= 0)
                        {
                            ObtenerVent(ventPendiente)?.SetButtons(false);
                        }

                        local.MyPhysics?.ExitAllVents();
                        Vent.currentVent = null;
                    }
                }
                catch
                {
                    // La reunión/ronda lo corrige igual.
                }
            }

            if (_hudBloqueado)
            {
                RestaurarHud();
            }
        }
        catch
        {
            // La limpieza nunca debe romper el juego.
        }
    }

    // ── MOVIMIENTO Y ANIMACIÓN ───────────────────────────────────────────────

    private static LimoLocal CrearLimo(byte ownerId, int ventId, Vector2 posicion, float duracion)
    {
        // El host ya envía el punto exacto de aparición (justo encima del
        // ducto y libre de geometría), así que todos los clientes coinciden.
        var posSpawn = posicion;
        var go = new GameObject($"TOP_ResiduoSlime_{ownerId}");
        go.transform.position = new Vector3(posSpawn.x, posSpawn.y, posSpawn.y / 1000f);
        go.layer = LayerMask.NameToLayer("Players");

        // El SpriteRenderer va en un HIJO: así se puede centrar el dibujo
        // respecto a la hitbox (el padre) sin mover la colisión.
        var spriteGo = new GameObject("Sprite");
        spriteGo.transform.SetParent(go.transform, false);
        var render = spriteGo.AddComponent<SpriteRenderer>();
        // El limo nace con el primer fotograma de la entrada (slime09) y
        // recorre la transición hasta slime01 antes del bucle de reposo.
        render.sprite = SpritesResiduo.TransicionIdle.Length > 0
            ? SpritesResiduo.TransicionIdle[0].LoadAsset()
            : SpritesResiduo.Idle[0].LoadAsset();

        // El dibujo se escala para caber DENTRO del hitbox de tripulante y se
        // agranda un 50% (FactorEscalaLimo); así nunca "atraviesa" visualmente
        // una mesa/pared y el sprite se ve con buen tamaño, centrado por alfa.
        var escala = EscalaParaSprite(render.sprite, RadioColision() * 2f * FactorEscalaLimo);
        render.transform.localScale = new Vector3(escala, escala, 1f);
        render.transform.localPosition = OffsetCentroSprite(render.sprite) * escala;

        // Mismo plano de dibujo que los cuerpos de los jugadores: así el limo
        // queda por DEBAJO del ShadowQuad (oscuridad) y no se ve a través de
        // las paredes desde otros clientes.
        try
        {
            var local = PlayerControl.LocalPlayer;
            var body = local != null && local.cosmetics != null
                ? local.cosmetics.currentBodySprite
                : null;
            var bodySprite = body != null ? body.BodySprite : null;
            if (bodySprite != null)
            {
                render.sortingLayerID = bodySprite.sortingLayerID;
                render.sortingOrder = bodySprite.sortingOrder + 1;
            }
            else
            {
                render.sortingOrder = 5;
            }
        }
        catch
        {
            render.sortingOrder = 5;
        }

        var visual = go.AddComponent<ResiduoSlimeVisual>();

        var audio = go.AddComponent<AudioSource>();
        audio.clip = SonidosTop.SlimeMovimiento.LoadAsset();
        audio.loop = true;
        audio.playOnAwake = false;
        audio.spatialBlend = 1f;
        audio.minDistance = 1.2f;
        audio.maxDistance = 10f;
        audio.rolloffMode = AudioRolloffMode.Linear;
        // Volumen reducido un 40% respecto al 0.9 anterior (0.9 * 0.6 = 0.54).
        audio.volume = 0.54f;

        return new LimoLocal
        {
            OwnerId = ownerId,
            VentId = ventId,
            Pos = posSpawn,
            Objetivo = posSpawn,
            InicioPos = posSpawn,
            Duracion = duracion,
            Inicio = Time.time,
            Objeto = go,
            Render = render,
            Audio = audio,
            Visual = visual,
            Escala = escala,
            Estado = EstadoLimo.Entrando,
            Frame = 0,
            TimerFrame = 0f,
            Moviendo = false,
        };
    }

    private static void ActualizarMovimientoLocal(LimoLocal limo)
    {
        var local = PlayerControl.LocalPlayer;
        if (local?.Data == null || local.Data.IsDead)
        {
            return;
        }

        var direccion = LeerInput();
        if (direccion.sqrMagnitude > 1f)
        {
            direccion.Normalize();
        }

        if (direccion.sqrMagnitude > 0.001f)
        {
            var destino = limo.Pos + (direccion * (VelocidadLimo * Time.deltaTime));
            var anterior = limo.Pos;
            limo.Pos = MoverConColision(limo.Pos, destino);

            if (Mathf.Abs(direccion.x) > 0.01f && limo.Render != null)
            {
                limo.Render.flipX = direccion.x < 0f;
                CentrarSprite(limo);
            }

            limo.Moviendo = Vector2.Distance(anterior, limo.Pos) > 0.0004f;
            AplicarPos(limo);

            if (Time.time - _ultimoEnvio >= TickRed)
            {
                _ultimoEnvio = Time.time;
                ResiduoRpc.EnviarMovimiento(local.PlayerId, limo.Pos);
            }

            return;
        }

        limo.Moviendo = false;
        AplicarPos(limo);
    }

    private static void ActualizarInterpolacion(LimoLocal limo)
    {
        var anterior = limo.Pos;
        limo.Pos = Vector2.Lerp(limo.Pos, limo.Objetivo, Time.deltaTime * 12f);

        if (Vector2.Distance(limo.Pos, limo.Objetivo) < 0.01f)
        {
            limo.Pos = limo.Objetivo;
        }

        limo.Moviendo = Vector2.Distance(anterior, limo.Pos) > 0.0004f;

        if (limo.Render != null && Mathf.Abs(limo.Pos.x - anterior.x) > 0.0008f)
        {
            limo.Render.flipX = limo.Pos.x < anterior.x;
            CentrarSprite(limo);
        }

        AplicarPos(limo);
    }

    private static void AplicarPos(LimoLocal limo)
    {
        if (limo.Objeto == null)
        {
            return;
        }

        limo.Objeto.transform.position = new Vector3(limo.Pos.x, limo.Pos.y, limo.Pos.y / 1000f);
    }

    private static void ActualizarAnimacion(LimoLocal limo)
    {
        if (limo.Render == null)
        {
            return;
        }

        limo.TimerFrame -= Time.deltaTime;

        switch (limo.Estado)
        {
            case EstadoLimo.Entrando:
                // slime09 → slime01 una sola vez; después arranca el bucle
                // de reposo por slime1.
                if (AvanzarUnaVez(limo, SpritesResiduo.TransicionIdle, FpsTransicion))
                {
                    limo.Estado = EstadoLimo.Reposo;
                    limo.Frame = SpritesResiduo.Idle.Length - 1;
                    limo.TimerFrame = 0f;
                    AvanzarCiclo(limo, SpritesResiduo.Idle, FpsIdle);
                }

                break;

            case EstadoLimo.Reposo:
                if (limo.Victima != 255)
                {
                    limo.Estado = EstadoLimo.HaciaBaba;
                    limo.Frame = 0;
                    limo.TimerFrame = 0f;
                }
                else
                {
                    AvanzarCiclo(limo, SpritesResiduo.Idle, FpsIdle);
                }

                break;

            case EstadoLimo.HaciaBaba:
                if (limo.Victima == 255)
                {
                    limo.Estado = EstadoLimo.HaciaReposo;
                    limo.Frame = 0;
                    limo.TimerFrame = 0f;
                    break;
                }

                if (AvanzarUnaVez(limo, SpritesResiduo.TransicionBaba, FpsTransicion))
                {
                    limo.Estado = EstadoLimo.Baba;
                    limo.Frame = 0;
                    limo.TimerFrame = 0f;
                }

                break;

            case EstadoLimo.Baba:
                if (limo.Victima == 255)
                {
                    limo.Estado = EstadoLimo.HaciaReposo;
                    limo.Frame = 0;
                    limo.TimerFrame = 0f;
                    break;
                }

                AvanzarCiclo(limo, SpritesResiduo.Baba, FpsBaba);
                break;

            case EstadoLimo.HaciaReposo:
                if (limo.Victima != 255)
                {
                    limo.Estado = EstadoLimo.HaciaBaba;
                    limo.Frame = 0;
                    limo.TimerFrame = 0f;
                    break;
                }

                if (AvanzarUnaVez(limo, SpritesResiduo.TransicionIdle, FpsTransicion))
                {
                    limo.Estado = EstadoLimo.Reposo;
                    limo.Frame = 0;
                    limo.TimerFrame = 0f;
                }

                break;
        }
    }

    private static void AvanzarCiclo(LimoLocal limo, LoadableAsset<Sprite>[] frames, float duracion)
    {
        if (frames.Length == 0)
        {
            return;
        }

        if (limo.TimerFrame > 0f)
        {
            return;
        }

        limo.Frame = (limo.Frame + 1) % frames.Length;
        limo.TimerFrame = duracion;
        AplicarFrame(limo, frames);
    }

    private static bool AvanzarUnaVez(LimoLocal limo, LoadableAsset<Sprite>[] frames, float duracion)
    {
        if (frames.Length == 0)
        {
            return true;
        }

        if (limo.Frame >= frames.Length)
        {
            return true;
        }

        AplicarFrame(limo, frames);

        if (limo.TimerFrame > 0f)
        {
            return false;
        }

        limo.Frame++;
        limo.TimerFrame = duracion;
        if (limo.Frame >= frames.Length)
        {
            limo.Frame = frames.Length;
            return true;
        }

        return false;
    }

    private static void AplicarFrame(LimoLocal limo, LoadableAsset<Sprite>[] frames)
    {
        try
        {
            var indice = Mathf.Clamp(limo.Frame, 0, frames.Length - 1);
            var sprite = frames[indice].LoadAsset();
            if (sprite != null && limo.Render != null)
            {
                limo.Render.sprite = sprite;
                CentrarSprite(limo);
            }
        }
        catch
        {
            // Un frame roto no debe parar la animación ni el rol.
        }
    }

    /// <summary>
    ///     Aplica escala y desplazamiento del dibujo teniendo en cuenta el
    ///     flipX: el dibujo se reescala en CADA fotograma para que su ancho
    ///     visible quepa siempre dentro del hitbox de tripulante (los PNG del
    ///     limo no tienen todos el mismo encuadre) y al voltear el centro se
    ///     refleja, así que el offset se invierte para que siga coincidiendo
    ///     con la hitbox.
    /// </summary>
    private static void CentrarSprite(LimoLocal limo)
    {
        if (limo.Render == null)
        {
            return;
        }

        var escala = EscalaParaSprite(limo.Render.sprite, RadioColision() * 2f * FactorEscalaLimo);
        if (escala <= 0f)
        {
            escala = limo.Escala > 0f ? limo.Escala : 1f;
        }

        limo.Escala = escala;

        var offset = OffsetCentroSprite(limo.Render.sprite) * escala;
        if (limo.Render.flipX)
        {
            offset.x = -offset.x;
        }

        limo.Render.transform.localScale = new Vector3(escala, escala, 1f);
        limo.Render.transform.localPosition = offset;
    }

    /// <summary>
    ///     Calcula, una sola vez por sprite, cuánto hay que desplazar el dibujo
    ///     para que su centro de píxeles opacos quede sobre la hitbox (el
    ///     origen del GameObject) y su tamaño visible máximo en unidades de
    ///     mundo. Los PNG del limo tienen mucho margen transparente y distintos
    ///     encuadres por frame; sin esto la colisión "no coincide" con lo que
    ///     se ve.
    /// </summary>
    private static InfoSprite InfoDeSprite(Sprite? sprite)
    {
        if (sprite == null)
        {
            return default;
        }

        if (_infoSprite.TryGetValue(sprite, out var cache))
        {
            return cache;
        }

        var info = default(InfoSprite);
        try
        {
            var tex = sprite.texture;
            if (tex != null && tex.isReadable)
            {
                var ancho = tex.width;
                var alto = tex.height;
                var pixeles = tex.GetPixels32();
                var minX = ancho;
                var minY = alto;
                var maxX = -1;
                var maxY = -1;

                for (var y = 0; y < alto; y++)
                {
                    var fila = y * ancho;
                    for (var x = 0; x < ancho; x++)
                    {
                        if (pixeles[fila + x].a <= 16)
                        {
                            continue;
                        }

                        if (x < minX)
                        {
                            minX = x;
                        }

                        if (x > maxX)
                        {
                            maxX = x;
                        }

                        if (y < minY)
                        {
                            minY = y;
                        }

                        if (y > maxY)
                        {
                            maxY = y;
                        }
                    }
                }

                if (maxX >= 0 && maxY >= 0)
                {
                    var centroX = (minX + maxX) * 0.5f;
                    var centroY = (minY + maxY) * 0.5f;
                    var ppu = Mathf.Max(1f, sprite.pixelsPerUnit);
                    info.Offset = new Vector2(
                        ((ancho * 0.5f) - centroX) / ppu,
                        ((alto * 0.5f) - centroY) / ppu);
                    info.TamanoVisible = Mathf.Max(maxX - minX + 1, maxY - minY + 1) / ppu;
                }
            }
        }
        catch
        {
            info = default;
        }

        _infoSprite[sprite] = info;
        return info;
    }

    private static Vector2 OffsetCentroSprite(Sprite? sprite) => InfoDeSprite(sprite).Offset;

    /// <summary>
    ///     Escala uniforme para que el DIBUJO completo quepa dentro del hitbox
    ///     del limo (diámetro = 2 × radio de tripulante). Así el sprite nunca
    ///     se ve encima de una mesa/pared que la hitbox no está tocando.
    /// </summary>
    private static float EscalaParaSprite(Sprite? sprite, float diametro)
    {
        if (sprite == null || diametro <= 0.001f)
        {
            return 1f;
        }

        var info = InfoDeSprite(sprite);
        var tamano = info.TamanoVisible;

        // Si la textura no es legible no hay recorte alfa: se usa el tamaño
        // del QUAD del sprite (incluye márgenes transparentes). Así el dibujo
        // nunca queda más grande que la hitbox aunque no se pueda escanear.
        if (tamano <= 0.001f)
        {
            var bounds = sprite.bounds.size;
            tamano = Mathf.Max(bounds.x, bounds.y);
        }

        if (tamano <= 0.001f)
        {
            return 1f;
        }

        return Mathf.Clamp(diametro / tamano, 0.05f, 4f);
    }

    private static void ActualizarAudio(LimoLocal limo)
    {
        if (limo.Audio == null)
        {
            return;
        }

        try
        {
            if (limo.Moviendo)
            {
                if (!limo.Audio.isPlaying)
                {
                    limo.Audio.Play();
                }
            }
            else if (limo.Audio.isPlaying)
            {
                limo.Audio.Stop();
            }
        }
        catch
        {
            // Audio opcional.
        }
    }

    private static Vector2 LeerInput()
    {
        var x = (Input.GetKey(KeyCode.D) ? 1f : 0f) - (Input.GetKey(KeyCode.A) ? 1f : 0f);
        var y = (Input.GetKey(KeyCode.W) ? 1f : 0f) - (Input.GetKey(KeyCode.S) ? 1f : 0f);
        var teclado = new Vector2(x, y);

        if (teclado.sqrMagnitude > 0.001f)
        {
            return teclado.normalized;
        }

        try
        {
            var joystick = HudManager.Instance != null ? HudManager.Instance.joystick : null;
            if (joystick != null)
            {
                return joystick.DeltaL;
            }
        }
        catch
        {
            // Sin joystick: solo teclado.
        }

        return Vector2.zero;
    }

    private static Vector2 MoverConColision(Vector2 actual, Vector2 deseado)
    {
        // Si el limo quedó dentro de geometría (spawn raro, puerta que se
        // cierra encima), se desatasca hacia el punto libre más cercano. Ya
        // NO se permite atravesar todo cuando la posición actual está pillada:
        // ese bypass era la causa de que cruzara mesas y meteoritos.
        if (!Libre(actual))
        {
            return Desatascar(actual, deseado);
        }

        // Subpasos: ningún salto supera medio radio, así no hay túnel a
        // través de colliders finos.
        var distancia = Vector2.Distance(actual, deseado);
        var pasoMaximo = Mathf.Max(0.02f, RadioColision() * 0.5f);
        var pasos = Mathf.Max(1, Mathf.CeilToInt(distancia / pasoMaximo));
        var pos = actual;

        for (var i = 0; i < pasos; i++)
        {
            var objetivo = Vector2.Lerp(actual, deseado, (i + 1f) / pasos);

            if (Libre(objetivo))
            {
                pos = objetivo;
                continue;
            }

            // Deslizamiento por ejes: bordea paredes sin quedarse clavado al
            // empujar en diagonal.
            var soloX = new Vector2(objetivo.x, pos.y);
            if (Libre(soloX))
            {
                pos = soloX;
                continue;
            }

            var soloY = new Vector2(pos.x, objetivo.y);
            if (Libre(soloY))
            {
                pos = soloY;
                continue;
            }

            break;
        }

        return pos;
    }

    /// <summary>
    ///     Devuelve el punto libre más cercano en 16 direcciones y radios
    ///     crecientes. Solo se usa cuando la posición actual quedó atrapada.
    ///     Nunca salta directamente al punto deseado (eso atravesaba paredes):
    ///     primero busca un hueco contiguo al cuerpo.
    /// </summary>
    private static Vector2 Desatascar(Vector2 actual, Vector2 deseado)
    {
        // Si el propio destino está pegado al cuerpo y libre, se usa.
        if (Vector2.Distance(actual, deseado) <= 0.15f && Libre(deseado))
        {
            return deseado;
        }

        for (var radio = 0.08f; radio <= 0.9f; radio += 0.08f)
        {
            for (var i = 0; i < 16; i++)
            {
                var angulo = i * Mathf.PI * 0.125f;
                var candidato = actual + new Vector2(Mathf.Cos(angulo), Mathf.Sin(angulo)) * radio;
                if (Libre(candidato))
                {
                    return candidato;
                }
            }
        }

        return actual;
    }

    /// <summary>
    ///     Punto de aparición del limo: el primero libre de la lista, empezando
    ///     por "justo encima del ducto". Lo calcula el HOST y lo difunde, así
    ///     todos los clientes lo ven exactamente en el mismo sitio.
    /// </summary>
    private static Vector2 BuscarSpawnLibre(Vector2 posVent)
    {
        // Se prioriza "justo encima del ducto"; si la pared lo impide, se baja
        // lo mínimo necesario hasta encontrar un punto libre.
        var desplazamientos = new[] { DesplazamientoSpawn, 0.2f, 0.5f, 0.7f, 0f, -0.2f, -0.35f, -0.5f, 0.9f, -0.7f };
        foreach (var dy in desplazamientos)
        {
            var candidato = posVent + new Vector2(0f, dy);
            if (Libre(candidato))
            {
                return candidato;
            }
        }

        // Último recurso: desatascar alrededor del ducto.
        var arriba = posVent + new Vector2(0f, DesplazamientoSpawn);
        return Desatascar(arriba, arriba);
    }

    private static bool Libre(Vector2 posicion)
    {
        try
        {
            var mascara = MascaraColision();
            if (mascara == 0)
            {
                return true;
            }

            // Los triggers (ductos, consolas, zonas) NO deben bloquear al
            // limo: un tripulante tampoco choca con ellos.
            var triggersPrevios = Physics2D.queriesHitTriggers;
            Physics2D.queriesHitTriggers = false;

            try
            {
                return Physics2D.OverlapCircle(posicion, RadioColision(), mascara) == null;
            }
            finally
            {
                Physics2D.queriesHitTriggers = triggersPrevios;
            }
        }
        catch
        {
            return true;
        }
    }

    /// <summary>
    ///     Radio de la hitbox del limo: el mismo collider de un tripulante, de
    ///     modo que pase por donde pasa un cuerpo y choque donde choca.
    /// </summary>
    private static float RadioColision()
    {
        if (_radioColision > 0f)
        {
            return _radioColision;
        }

        try
        {
            var local = PlayerControl.LocalPlayer;
            if (local != null && local.Collider != null)
            {
                // Collider2D no expone radio: el ancho de sus bounds es el
                // diámetro real de la hitbox del tripulante.
                var radio = local.Collider.bounds.extents.x;
                if (radio > 0.05f)
                {
                    _radioColision = radio;
                }
            }
        }
        catch
        {
            // Se usa el valor por defecto.
        }

        if (_radioColision <= 0f)
        {
            _radioColision = RadioTripulantePorDefecto;
        }

        return _radioColision;
    }

    /// <summary>
    ///     Máscara EXACTAMENTE igual a la de un tripulante: parte de la fila
    ///     "Players" de la matriz de colisión del juego (lo que bloquea a un
    ///     cuerpo: paredes, mesas, meteoritos y props de cualquier mapa) y
    ///     garantiza las capas sólidas conocidas (Ship, Objects, ShortObjects,
    ///     Default) por si la consulta de la matriz falla. Se excluyen solo
    ///     Players, IgnoreRaycast y UI. Los triggers se ignoran en la consulta,
    ///     así que ductos/consolas no bloquean.
    /// </summary>
    private static int MascaraColision()
    {
        if (_mascaraColision != -1)
        {
            return _mascaraColision;
        }

        var capaJugador = LayerMask.NameToLayer("Players");
        var mascara = 0;

        if (capaJugador >= 0)
        {
            try
            {
                for (var capa = 0; capa < 32; capa++)
                {
                    if (capa == capaJugador || capa == 2 /* Ignore Raycast */ || capa == 5 /* UI */)
                    {
                        continue;
                    }

                    if (!Physics2D.GetIgnoreLayerCollision(capaJugador, capa))
                    {
                        mascara |= 1 << capa;
                    }
                }
            }
            catch
            {
                mascara = 0;
            }
        }

        // Garantía: las capas donde viven paredes, mesas y props.
        mascara |= LayerMask.GetMask("Ship", "Objects", "ShortObjects", "Default");

        if (capaJugador >= 0)
        {
            mascara &= ~(1 << capaJugador);
        }

        // Si por lo que sea quedó vacía, se usa la máscara amplia como respaldo.
        if (mascara == 0)
        {
            for (var capa = 0; capa < 32; capa++)
            {
                if (capa == capaJugador || capa == 1 || capa == 2 || capa == 4 || capa == 5)
                {
                    continue;
                }

                mascara |= 1 << capa;
            }
        }

        _mascaraColision = mascara;
        return mascara;
    }

    // ── VÍCTIMAS Y KILL ──────────────────────────────────────────────────────

    private static byte DetectarVictima(byte ownerId, int ventId)
    {
        var posicion = PosicionActual(ownerId, ventId);
        byte unica = 255;
        var cantidad = 0;

        foreach (var jugador in PlayerControl.AllPlayerControls)
        {
            if (!EsVictimaValida(jugador, ownerId))
            {
                continue;
            }

            if (Vector2.Distance(jugador.GetTruePosition(), posicion) > RadioVictima)
            {
                continue;
            }

            cantidad++;
            unica = jugador.PlayerId;

            if (cantidad > 1)
            {
                return 255;
            }
        }

        return cantidad == 1 ? unica : (byte)255;
    }

    private static bool EsVictimaValida(PlayerControl jugador, byte ownerId)
    {
        return jugador?.Data != null &&
               jugador.PlayerId != ownerId &&
               !jugador.Data.IsDead &&
               !jugador.Data.Disconnected &&
               !jugador.IsImpostorAligned() &&
               jugador.Data.Role is not IGhostRole;
    }

    private static Vector2 PosicionActual(byte ownerId, int ventId)
    {
        if (Limos.TryGetValue(ownerId, out var limo))
        {
            return limo.Pos;
        }

        var vent = ObtenerVent(ventId);
        return vent != null
            ? new Vector2(vent.transform.position.x, vent.transform.position.y)
            : Vector2.zero;
    }

    private static Vent? ObtenerVent(int ventId)
    {
        try
        {
            if (ShipStatus.Instance == null)
            {
                return null;
            }

            foreach (var vent in ShipStatus.Instance.AllVents)
            {
                if (vent != null && vent.Id == ventId)
                {
                    return vent;
                }
            }
        }
        catch
        {
            // Sin mapa no hay ductos.
        }

        return null;
    }

    /// <summary>
    ///     HOST: comprueba que el Residuo siga dentro del ducto. Usa el estado
    ///     sincronizado del jugador (inVent) y, si no está, el sistema de
    ///     ventilación. Si NO se puede confirmar la entrada, se rechaza: nunca
    ///     se crea un limo sin el cuerpo dentro del ducto.
    /// </summary>
    private static bool EstaDentroDelVent(PlayerControl jugador, int ventId)
    {
        if (jugador.inVent)
        {
            return true;
        }

        try
        {
            if (ShipStatus.Instance != null &&
                ShipStatus.Instance.Systems.TryGetValue(SystemTypes.Ventilation, out var raw))
            {
                var sistema = raw.TryCast<VentilationSystem>();
                if (sistema?.PlayersInsideVents != null &&
                    sistema.PlayersInsideVents.TryGetValue(jugador.PlayerId, out var dentro))
                {
                    return dentro == (byte)ventId;
                }
            }
        }
        catch
        {
            // Sin sistema de ventilación no se puede confirmar la entrada.
        }

        return false;
    }

    private static PlayerControl? Resolver(byte playerId)
    {
        foreach (var jugador in PlayerControl.AllPlayerControls)
        {
            if (jugador != null && jugador.PlayerId == playerId)
            {
                return jugador;
            }
        }

        return null;
    }

    // ── CÁMARA, LUZ, HUD Y COOLDOWN ──────────────────────────────────────────

    /// <summary>
    ///     Devuelve cámara, luz y visión al CUERPO original. Es idempotente y se
    ///     puede llamar repetidamente (la salida del ducto la reaplica unos
    ///     frames) para que la cámara y el campo de visión nunca se queden en
    ///     el punto donde explotó el limo.
    /// </summary>
    private static void RestaurarCamaraYLuzLocal()
    {
        var local = PlayerControl.LocalPlayer;
        if (local == null)
        {
            return;
        }

        // 1) Cámara al CUERPO original (no al limo ni a la explosión).
        try
        {
            var cam = HudManager.Instance != null ? HudManager.Instance.PlayerCam : null;
            if (cam != null)
            {
                cam.SetTarget(local);
                cam.centerPosition = local.transform.position;
            }
            else
            {
                MiscUtils.SnapPlayerCamera(local);
            }
        }
        catch
        {
            try
            {
                MiscUtils.SnapPlayerCamera(local);
            }
            catch
            {
                // La cámara vuelve sola al reaparecer.
            }
        }

        // 2) Luz/visión de vuelta al CUERPO. Se cuelga DIRECTAMENTE del
        //    PlayerControl (igual que Town of Us en Medium/Puppeteer): el padre
        //    original puede estar desactivado dentro del ducto o ser el limo ya
        //    destruido, y entonces el campo de visión se quedaba en la
        //    explosión. Al ser hijo del cuerpo, sigue al cuerpo al salir.
        try
        {
            var luz = local.lightSource;
            if (luz != null)
            {
                luz.transform.SetParent(local.transform, false);
                luz.transform.localPosition = Vector3.zero;
                luz.transform.localRotation = Quaternion.identity;
                luz.Initialize(local.Collider.offset / 2f);
                luz.enabled = true;
            }
        }
        catch
        {
            // La luz se reconstruye en la siguiente ronda.
        }

        // No se toca nada más: la luz ya es hija del cuerpo y las llamadas
        // repetidas de la restauración son idempotentes.

        try
        {
            if (HudManager.Instance?.ShadowQuad != null && local.Data != null && !local.Data.IsDead)
            {
                HudManager.Instance.ShadowQuad.gameObject.SetActive(true);
            }
        }
        catch
        {
            // Opcional.
        }
    }

    private static void RestaurarControlLocal()
    {
        var local = PlayerControl.LocalPlayer;
        if (local == null)
        {
            return;
        }

        RestaurarCamaraYLuzLocal();

        try
        {
            // No reactivar el movimiento en reunión/lobby: el propio juego lo
            // gestiona y el Residuo acaba de perder el control del limo.
            if (MeetingHud.Instance == null && LobbyBehaviour.Instance == null)
            {
                local.moveable = true;
            }
        }
        catch
        {
            // Ignorar.
        }
    }

    private static void BloquearHud()
    {
        try
        {
            var hud = HudManager.Instance;
            if (hud == null)
            {
                return;
            }

            var local = PlayerControl.LocalPlayer;
            var rol = local?.Data?.Role;
            if (rol != null)
            {
                foreach (var boton in CustomButtonManager.Buttons)
                {
                    if (boton == null || boton is DejarCuerpoBoton)
                    {
                        // El botón Dejar Cuerpo se mantiene visible para
                        // mostrar la cuenta atrás del limo.
                        continue;
                    }

                    boton.SetActive(false, rol);
                }
            }

            if (hud.KillButton != null)
            {
                hud.KillButton.gameObject.SetActive(false);
            }

            if (hud.UseButton != null)
            {
                hud.UseButton.gameObject.SetActive(false);
            }

            if (hud.ReportButton != null)
            {
                hud.ReportButton.gameObject.SetActive(false);
            }

            if (hud.ImpostorVentButton != null)
            {
                hud.ImpostorVentButton.gameObject.SetActive(false);
            }

            if (hud.SabotageButton != null)
            {
                hud.SabotageButton.gameObject.SetActive(false);
            }

            if (hud.PetButton != null)
            {
                hud.PetButton.gameObject.SetActive(false);
            }

            if (hud.MapButton != null)
            {
                hud.MapButton.gameObject.SetActive(false);
            }

            try
            {
                if (MapBehaviour.Instance != null && MapBehaviour.Instance.gameObject.activeSelf)
                {
                    MapBehaviour.Instance.Close();
                }
            }
            catch
            {
                // El mapa no está abierto.
            }

            _hudBloqueado = true;
        }
        catch
        {
            // Nunca romper el HUD.
        }
    }

    private static void RestaurarHud()
    {
        try
        {
            var hud = HudManager.Instance;
            if (hud == null)
            {
                return;
            }

            if (hud.KillButton != null)
            {
                hud.KillButton.gameObject.SetActive(true);
            }

            if (hud.UseButton != null)
            {
                hud.UseButton.gameObject.SetActive(true);
            }

            if (hud.ReportButton != null)
            {
                hud.ReportButton.gameObject.SetActive(true);
            }

            if (hud.ImpostorVentButton != null)
            {
                hud.ImpostorVentButton.gameObject.SetActive(true);
            }

            if (hud.SabotageButton != null)
            {
                hud.SabotageButton.gameObject.SetActive(true);
            }

            if (hud.PetButton != null)
            {
                hud.PetButton.gameObject.SetActive(true);
            }

            if (hud.MapButton != null)
            {
                hud.MapButton.gameObject.SetActive(true);
            }

            _hudBloqueado = false;
        }
        catch
        {
            // El HUD se recompone solo.
        }
    }

    private static void ResetearBotonLocal()
    {
        try
        {
            var boton = CustomButtonSingleton<DejarCuerpoBoton>.Instance;
            boton?.ResetCooldownAndOrEffect();
        }
        catch
        {
            // Si el botón no existe todavía, el HUD lo corrige.
        }
    }

    /// <summary>
    ///     Dueño: activa el modo efecto SOLO cuando el limo ya existe. Así el
    ///     clic no consume cooldown si la entrada al ducto o el spawn fallan.
    /// </summary>
    private static void IniciarEfectoBotonLocal(float duracion)
    {
        try
        {
            var boton = CustomButtonSingleton<DejarCuerpoBoton>.Instance;
            if (boton == null)
            {
                return;
            }

            boton.EffectActive = true;
            boton.Timer = duracion;
        }
        catch
        {
            // El HUD se corrige solo.
        }
    }

    /// <summary>Dueño: cancela el efecto sin arrancar cooldown (flujo fallido).</summary>
    private static void CancelarEfectoBotonLocal()
    {
        try
        {
            var boton = CustomButtonSingleton<DejarCuerpoBoton>.Instance;
            if (boton == null)
            {
                return;
            }

            boton.EffectActive = false;
            boton.Timer = 0f;
        }
        catch
        {
            // El HUD se corrige solo.
        }
    }

    private static void ReproducirExplosion(Vector2 posicion)
    {
        try
        {
            var clip = SonidosTop.Explosion.LoadAsset();
            if (clip == null)
            {
                return;
            }

            var go = new GameObject("TOP_ResiduoExplosion");
            go.transform.position = new Vector3(posicion.x, posicion.y, 0f);

            var source = go.AddComponent<AudioSource>();
            source.clip = clip;
            source.spatialBlend = 1f;
            source.minDistance = 1.5f;
            source.maxDistance = 26f;
            source.rolloffMode = AudioRolloffMode.Linear;
            source.volume = 1f;
            source.Play();

            Object.Destroy(go, Mathf.Max(0.5f, clip.length));
        }
        catch
        {
            // El sonido es opcional.
        }
    }
}
