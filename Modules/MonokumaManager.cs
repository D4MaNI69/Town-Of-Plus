using System;
using System.Collections;
using System.Collections.Generic;
using System.Linq;
using AmongUs.GameOptions;
using InnerNet;
using MiraAPI.GameEnd;
using MiraAPI.GameOptions;
using MiraAPI.Hud;
using MiraAPI.Modifiers;
using MiraAPI.Networking;
using MiraAPI.Roles;
using MiraAPI.Utilities;
using Reactor.Utilities;
using TownOfPlus.Assets;
using TownOfPlus.Buttons.Neutral.NeutralKilling;
using TownOfPlus.GameOver;
using TownOfPlus.Options.Neutral.NeutralKilling;
using TownOfPlus.Roles.Neutral.NeutralKilling;
using TownOfPlus.Utilities;
using TownOfUs.Networking;
using TownOfUs.Patches.Options;
using TownOfUs.Roles;
using TownOfUs.Roles.Neutral;
using TownOfUs.Utilities;
using UnityEngine;
using UnityEngine.UI;

namespace TownOfPlus.Modules;

/// <summary>
///     Estado y logica del Monokuma. El estado relevante se sincroniza por RPC
///     (Culpar / Matar) y el resto se calcula localmente en cada cliente a
///     partir de ese estado, de modo que no se envian mensajes ni secuencias
///     por RPC: cada cliente dibuja lo mismo.
/// </summary>
public static class MonokumaManager
{
    public const byte Ninguno = byte.MaxValue;
    public const ushort RolNinguno = ushort.MaxValue;

    private static GameManager? _juegoActual;

    /// <summary>Jugador que usa Culpar (se fija al usar la habilidad).</summary>
    public static byte MonokumaId { get; private set; } = Ninguno;

    /// <summary>Jugador convertido en culpable.</summary>
    public static byte CulpableId { get; private set; } = Ninguno;

    /// <summary>Rol (RoleTypes) que tenia el culpable antes de ser convertido.</summary>
    public static ushort RolAnteriorCulpable { get; private set; } = RolNinguno;

    /// <summary>Culpar solo puede usarse UNA vez por partida.</summary>
    public static bool CulparUsado { get; private set; }

    /// <summary>El culpable solo puede matar UNA vez.</summary>
    public static bool MatarUsado { get; private set; }

    /// <summary>Momento (Time.time) del Matar del culpable.</summary>
    public static float TiempoMuerte { get; private set; } = -1f;

    /// <summary>Posicion donde quedo el cuerpo de la victima del culpable.</summary>
    public static Vector3 UbicacionMuerte { get; private set; }

    /// <summary>La reunion actual es la reunion especial del Monokuma.</summary>
    public static bool ReunionEspecialActiva { get; private set; }

    public static bool ExpulsadoMonokuma { get; private set; }
    public static bool ExpulsadoCulpable { get; private set; }
    public static bool DuoGano { get; private set; }

    private static bool _rotoIniciado;
    private static bool _resolucionAplicada;
    private static bool _mensajeMostrado;
    private static bool _autoWinProgramada;
    private static float _proximoChequeoAutoWin;

    private static GameObject? _rotoRoot;

    /// <summary>Alpha conjunto de las tres capas para el fade final.</summary>
    private static CanvasGroup? _rotoGroup;

    /// <summary>Corrutina del ROTO, para poder cancelarla al reiniciar.</summary>
    private static IEnumerator? _rotoCoroutine;

    /// <summary>
    ///     Tres capas: roto1 y roto2 se quedan visibles hasta que roto3
    ///     desaparece (no se destruyen al aparecer la siguiente).
    /// </summary>
    private static Image[]? _rotoImages;

    // -- Ciclo de partida ----------------------------------------------------

    public static void AsegurarPartida()
    {
        if (_juegoActual == GameManager.Instance)
        {
            return;
        }

        ReiniciarPartida();
    }

    public static void ReiniciarPartida()
    {
        _juegoActual = GameManager.Instance;
        DetenerRoto();
        MonokumaId = Ninguno;
        CulpableId = Ninguno;
        RolAnteriorCulpable = RolNinguno;
        CulparUsado = false;
        MatarUsado = false;
        TiempoMuerte = -1f;
        UbicacionMuerte = Vector3.zero;
        ReunionEspecialActiva = false;
        ExpulsadoMonokuma = false;
        ExpulsadoCulpable = false;
        DuoGano = false;
        _rotoIniciado = false;
        _resolucionAplicada = false;
        _mensajeMostrado = false;
        _autoWinProgramada = false;
        _proximoChequeoAutoWin = 0f;
        DestruirRoto();
    }

    public static void RegistrarMonokuma(PlayerControl? jugador)
    {
        if (jugador?.Data?.Role is MonokumaRole)
        {
            MonokumaId = jugador.PlayerId;
        }
    }

    public static void LimpiarEstadosLocales()
    {
        // NO cortar una secuencia ROTO en curso: se reproduce en TODOS los
        // clientes y debe terminar aunque el rol local cambie (expulsión,
        // conversión a Amnesiac, etc.). Solo se limpian restos.
        if (!_rotoIniciado)
        {
            DestruirRoto();
        }
    }

    // -- Consultas -----------------------------------------------------------

    public static PlayerControl? JugadorPorId(byte id)
    {
        if (id == Ninguno)
        {
            return null;
        }

        return PlayerControl.AllPlayerControls.ToArray()
            .FirstOrDefault(p => p != null && p.PlayerId == id);
    }

    public static bool EsMonokuma(PlayerControl? jugador)
    {
        return jugador?.Data?.Role is MonokumaRole;
    }

    public static bool EsCulpable(PlayerControl? jugador)
    {
        return jugador != null && CulpableId != Ninguno && jugador.PlayerId == CulpableId;
    }

    public static PlayerControl? BuscarMonokumaVivo()
    {
        return PlayerControl.AllPlayerControls.ToArray()
            .FirstOrDefault(p => p?.Data != null && !p.Data.IsDead && p.Data.Role is MonokumaRole);
    }

    public static PlayerControl? CulpableVivo()
    {
        var culpable = JugadorPorId(CulpableId);
        return culpable?.Data != null && !culpable.Data.IsDead ? culpable : null;
    }

    /// <summary>
    ///     ¿Es un rol "killing" de OTRA facción? Para el cierre de partida del
    ///     dúo cuentan impostores, Neutral Killing, Neutral Outlier y
    ///     Crewmate Killing: mientras quede al menos uno, la partida sigue.
    /// </summary>
    public static bool EsRolAsesino(PlayerControl? jugador)
    {
        try
        {
            if (jugador?.Data?.Role == null)
            {
                return false;
            }

            if (jugador.Data.Role.IsImpostor)
            {
                return true;
            }

            return jugador.Is(RoleAlignment.NeutralKilling)
                   || jugador.Is(RoleAlignment.NeutralOutlier)
                   || jugador.Is(RoleAlignment.CrewmateKilling);
        }
        catch
        {
            return false;
        }
    }

    // -- Culpar / Matar ------------------------------------------------------

    public static void AplicarCulpar(PlayerControl monokuma, PlayerControl objetivo, ushort rolAnterior)
    {
        AsegurarPartida();

        MonokumaId = monokuma.PlayerId;
        CulpableId = objetivo.PlayerId;

        // El rol anterior viaja DENTRO del RPC de Culpar: así todos los
        // clientes lo guardan aunque el RpcChangeRole del host llegue antes.
        RolAnteriorCulpable = rolAnterior != RolNinguno
            ? rolAnterior
            : (ushort)objetivo.Data.Role.Role;
        CulparUsado = true;

        // El cambio de rol es un RPC de TOU Mira: lo manda UNA sola vez el
        // HOST y se aplica en todos los clientes.
        if (AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost)
        {
            try
            {
                objetivo.RpcChangeRole((ushort)RoleTypes.Crewmate);
            }
            catch (Exception ex)
            {
                Log($"[Monokuma] No se pudo convertir al culpable: {ex.Message}");
            }

            // Marcador de co-victoria (patrón Lover/aliado de TOU Mira): el
            // GameOver incluye al culpable en CachedWinners junto al Monokuma
            // aunque su rol vanilla sea Crewmate.
            try
            {
                if (!objetivo.HasModifier<Modifiers.Neutral.CulpableMonokumaModifier>())
                {
                    objetivo.RpcAddModifier<Modifiers.Neutral.CulpableMonokumaModifier>();
                }
            }
            catch (Exception ex)
            {
                Log($"[Monokuma] No se pudo marcar al culpable como co-ganador: {ex.Message}");
            }
        }

        OcultarBotonCulpar();
    }

    public static void AplicarMatar(PlayerControl culpable, PlayerControl objetivo)
    {
        if (MatarUsado)
        {
            return;
        }

        MatarUsado = true;
        TiempoMuerte = Time.time;
        UbicacionMuerte = objetivo.transform.position;

        // El asesinato real lo manda SOLO el cliente del culpable; el resto
        // recibe el RPC de muerte de TOU Mira y actualiza el estado.
        if (culpable.AmOwner)
        {
            try
            {
                culpable.RpcSpecialMurder(objetivo, MeetingCheck.OutsideMeeting, teleportMurderer: false);
            }
            catch (Exception ex)
            {
                Log($"[Monokuma] No se pudo ejecutar el Matar del culpable: {ex.Message}");
            }
        }

        OcultarBotonMatar();
    }

    public static void OcultarBotonCulpar()
    {
        try
        {
            var local = PlayerControl.LocalPlayer;
            if (local?.Data?.Role != null)
            {
                CustomButtonSingleton<CulparBoton>.Instance.SetActive(false, local.Data.Role);
            }
        }
        catch
        {
            // Si el boton aun no existe, no pasa nada.
        }
    }

    public static void OcultarBotonMatar()
    {
        try
        {
            var local = PlayerControl.LocalPlayer;
            if (local?.Data?.Role != null)
            {
                CustomButtonSingleton<MatarCulpableBoton>.Instance.SetActive(false, local.Data.Role);
            }
        }
        catch
        {
            // Si el boton aun no existe, no pasa nada.
        }
    }

    // -- Reunion especial ----------------------------------------------------

    public static void AplicarTiempoExtra(MeetingHud? meeting)
    {
        try
        {
            if (meeting == null)
            {
                return;
            }

            // Solo si el lobby NO tiene tiempo de discusion y hay un Monokuma vivo.
            if (BuscarMonokumaVivo() == null)
            {
                return;
            }

            var opciones = GameOptionsManager.Instance?.currentNormalGameOptions;
            if (opciones == null || opciones.DiscussionTime > 0)
            {
                return;
            }

            var extra = OptionGroupSingleton<MonokumaOptions>.Instance.TiempoExtraDiscusion.Value;
            if (extra > 0f)
            {
                meeting.discussionTimer -= extra;
            }
        }
        catch
        {
            // Nunca romper la reunion por el temporizador.
        }
    }

    public static bool EsReunionEspecial()
    {
        return CulpableId != Ninguno
               && MatarUsado
               && BuscarMonokumaVivo() != null
               && CulpableVivo() != null;
    }

    public static void PrepararReunionEspecial()
    {
        if (!EsReunionEspecial())
        {
            ReunionEspecialActiva = false;
            return;
        }

        ReunionEspecialActiva = true;
        _rotoIniciado = false;
        _resolucionAplicada = false;
        _mensajeMostrado = false;
        ExpulsadoMonokuma = false;
        ExpulsadoCulpable = false;
        MostrarMensajeReunion();
    }

    /// <summary>Texto que identifica el aviso dentro de una burbuja del chat.</summary>
    private const string MarcaMensajeActuado = "Monokuma ha actuado";

    public static void MostrarMensajeReunion()
    {
        if (_mensajeMostrado || TiempoMuerte < 0f)
        {
            return;
        }

        try
        {
            var local = PlayerControl.LocalPlayer;
            if (local?.Data == null || local.Data.IsDead)
            {
                // Los muertos no reciben el aviso: no hace falta reintentar.
                _mensajeMostrado = true;
                return;
            }

            // Ya se confirmó en ESTE cliente (la burbuja existe en su chat).
            if (_mensajeMostrado)
            {
                return;
            }

            var chat = HudManager.Instance != null ? HudManager.Instance.Chat : null;

            // Cada cliente comprueba su PROPIO chat, no un flag compartido:
            // si este cliente ya tiene la burbuja, no se duplica.
            if (ChatTieneMensajeActuado())
            {
                _mensajeMostrado = true;
                return;
            }

            // El chat debe estar habilitado. Mientras no lo esté (inicio de
            // reunión / HUD aún montándose), ChequeoAutoWinPeriodico reintenta.
            if (!ChatHabilitado(chat))
            {
                return;
            }

            var segundos = Mathf.Max(0f, Time.time - TiempoMuerte);
            var tiempo = segundos >= 60f
                ? $"{Mathf.FloorToInt(segundos / 60f)} min"
                : $"{Mathf.RoundToInt(segundos)} s";

            var lugar = MiscUtils.GetRoomName(UbicacionMuerte);

            // Mensaje por renglones: 1) título, 2) tiempo, 3) ubicación,
            // 4) rol ANTERIOR del culpable (antes de Culpar).
            var lineas = new List<string>
            {
                "<b><color=#D93882>El Monokuma ha actuado</color></b>",
                $"Hace <b>{tiempo}</b>",
                $"<color=#D93882>Ubicación:</color> <b>{lugar}</b>",
            };

            if (OptionGroupSingleton<MonokumaOptions>.Instance.PistasMuestraRol.Value)
            {
                lineas.Add($"<color=#D93882>Rol anterior:</color> <b>{NombreRolAnteriorColoreado()}</b>");
            }

            var texto = string.Join("\n", lineas);
            MiscUtils.AddFakeChat(local.Data, "<color=#D93882>Monokuma</color>", texto, false, true);

            // Solo se da por enviado cuando la burbuja existe de verdad: si el
            // chat falló a mitad, se reintenta en el siguiente segundo.
            _mensajeMostrado = ChatTieneMensajeActuado();
        }
        catch
        {
            // Si el chat falló, se reintenta en el siguiente chequeo.
            _mensajeMostrado = false;
        }
    }

    /// <summary>
    ///     Comprueba que el chat de ESTE cliente está realmente habilitado:
    ///     HUD y ChatController activos, reunión montada y los contenedores que
    ///     TOU Mira usa para pintar burbujas ya creados. Si algo falta, el
    ///     aviso se reintenta al siguiente segundo en vez de perderse.
    /// </summary>
    private static bool ChatHabilitado(ChatController? chat)
    {
        try
        {
            if (chat == null || chat.gameObject == null || !chat.gameObject.activeInHierarchy)
            {
                return false;
            }

            if (!chat.isActiveAndEnabled)
            {
                return false;
            }

            // El aviso pertenece a la reunión: no enviarlo antes de que exista.
            if (MeetingHud.Instance == null)
            {
                return false;
            }

            // AddFakeChat cuelga las burbujas de estos contenedores; si aún son
            // null, la burbuja se perdería.
            return TeamChatPatches.PublicChatItems != null
                   && TeamChatPatches.MergedChatItems != null;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>
    ///     Busca el aviso en las burbujas reales del chat local (no en un flag):
    ///     así cada cliente sabe si YA lo tiene y solo entonces deja de pedirlo.
    /// </summary>
    private static bool ChatTieneMensajeActuado()
    {
        try
        {
            foreach (var burbuja in TeamChatPatches.PublicChatBubbles)
            {
                if (BurbujaTieneMarca(burbuja))
                {
                    return true;
                }
            }

            foreach (var fusionada in TeamChatPatches.MergedChatBubbles)
            {
                if (fusionada != null && BurbujaTieneMarca(fusionada.Bubble))
                {
                    return true;
                }
            }
        }
        catch
        {
            // Listas aún no inicializadas: se reintenta.
        }

        return false;
    }

    private static bool BurbujaTieneMarca(ChatBubble? burbuja)
    {
        try
        {
            var texto = burbuja != null && burbuja.TextArea != null
                ? burbuja.TextArea.text
                : null;

            return !string.IsNullOrEmpty(texto)
                   && texto.Contains(MarcaMensajeActuado, StringComparison.OrdinalIgnoreCase);
        }
        catch
        {
            return false;

        }
    }

    /// <summary>
    ///     Nombre del rol que tenía el culpable ANTES de Culpar, con el
    ///     formato de TOU Mira (#Sheriff, #Mayor, ...) y el color del rol.
    /// </summary>
    public static string NombreRolAnteriorColoreado()
    {
        try
        {
            if (RolAnteriorCulpable == RolNinguno)
            {
                return "#?";
            }

            var rol = RoleManager.Instance.GetRole((RoleTypes)RolAnteriorCulpable);
            if (rol == null)
            {
                return "#?";
            }

            var nombre = rol.GetRoleName();
            var color = rol.TeamColor;
            return $"<color=#{ColorUtility.ToHtmlStringRGBA(color)}>#{nombre}</color>";
        }
        catch
        {
            return "#?";
        }
    }

    /// <summary>
    ///     Registra el resultado de la votación ANTES de la animación de
    ///     expulsión. Es la única forma fiable de saber si el tercero/salto
    ///     hace ganar al dúo en el momento exacto del ROTO.
    /// </summary>
    public static void RegistrarVoto(NetworkedPlayerInfo? expulsado)
    {
        try
        {
            if (!ReunionEspecialActiva)
            {
                return;
            }

            if (expulsado?.Object == null)
            {
                // Empate o salto: nadie expulsado -> el dúo gana.
                ExpulsadoMonokuma = false;
                ExpulsadoCulpable = false;
                return;
            }

            var jugador = expulsado.Object;
            ExpulsadoMonokuma = jugador.PlayerId == MonokumaId || EsMonokuma(jugador);
            ExpulsadoCulpable = jugador.PlayerId == CulpableId;
        }
        catch
        {
            // Si no se puede leer, se trata como salto (gana el dúo).
            ExpulsadoMonokuma = false;
            ExpulsadoCulpable = false;
        }
    }

    public static void RegistrarExpulsion(ExileController? exile)
    {
        try
        {
            var expulsado = exile?.initData?.networkedPlayer?.Object;
            if (expulsado == null)
            {
                return;
            }

            var esMonokuma = expulsado.PlayerId == MonokumaId || EsMonokuma(expulsado);
            var esCulpable = expulsado.PlayerId == CulpableId;

            if (esMonokuma)
            {
                ExpulsadoMonokuma = true;
            }
            else if (esCulpable)
            {
                ExpulsadoCulpable = true;
            }

            // En una reunion normal (sin mensaje especial) la expulsion se
            // resuelve igual: Monokuma expulsado restaura al culpable y
            // culpable expulsado convierte al Monokuma en Amnesiac.
            if (!ReunionEspecialActiva)
            {
                if (esMonokuma && CulpableId != Ninguno && CulpableVivo() != null)
                {
                    Coroutines.Start(CoRestaurarCulpable());
                }
                else if (esCulpable && BuscarMonokumaVivo() != null)
                {
                    Coroutines.Start(CoConvertirMonokuma());
                }
            }
        }
        catch
        {
            // Si no se puede leer el expulsado, no se resuelve nada.
        }
    }

    // -- Secuencia ROTO ------------------------------------------------------

    public static void IniciarSecuenciaRoto()
    {
        if (!ReunionEspecialActiva || _rotoIniciado)
        {
            return;
        }

        _rotoIniciado = true;
        _rotoCoroutine = Coroutines.Start(CoRoto());
    }

    private static void DetenerRoto()
    {
        if (_rotoCoroutine == null)
        {
            return;
        }

        try
        {
            Coroutines.Stop(_rotoCoroutine);
        }
        catch
        {
            // Si ya terminó, no pasa nada.
        }

        _rotoCoroutine = null;
    }

    /// <summary>Intervalo entre la aparición de cada capa del ROTO.</summary>
    private const float IntervaloRoto = 2.5f;

    /// <summary>Fade final conjunto de las tres capas.</summary>
    private const float DuracionFadeRoto = 3f;

    private static IEnumerator CoRoto()
    {
        // roto1 aparece apenas termina la reunión (ReEnableGameplay/WrapUp).
        MostrarRoto(0, TownofplusAssets.Roto1.LoadAsset());
        AudioTop.Sonar(SonidosTop.Rota1);

        yield return new WaitForSeconds(IntervaloRoto);
        MostrarRoto(1, TownofplusAssets.Roto2.LoadAsset());
        AudioTop.Sonar(SonidosTop.Rota2);

        yield return new WaitForSeconds(IntervaloRoto);
        MostrarRoto(2, TownofplusAssets.Roto3.LoadAsset());
        AudioTop.Sonar(SonidosTop.Rota3);

        // Las tres capas se desvanecen juntas.
        yield return CoFadeRoto(DuracionFadeRoto);

        DestruirRoto();
        _rotoCoroutine = null;

        if (ExpulsadoMonokuma)
        {
            Coroutines.Start(CoRestaurarCulpable());
            yield break;
        }

        if (ExpulsadoCulpable)
        {
            Coroutines.Start(CoConvertirMonokuma());
            yield break;
        }

        DuoGano = true;
        DispararVictoriaDuo();
    }

    private static IEnumerator CoFadeRoto(float duracion)
    {
        var transcurrido = 0f;
        while (transcurrido < duracion)
        {
            transcurrido += Time.deltaTime;
            if (_rotoGroup != null)
            {
                _rotoGroup.alpha = Mathf.Clamp01(1f - (transcurrido / duracion));
            }

            yield return null;
        }

        if (_rotoGroup != null)
        {
            _rotoGroup.alpha = 0f;
        }
    }

    private static void MostrarRoto(int capa, Sprite? sprite)
    {
        try
        {
            if (_rotoRoot == null)
            {
                _rotoRoot = new GameObject("TOP_MonokumaRoto");
                UnityEngine.Object.DontDestroyOnLoad(_rotoRoot);

                var canvas = _rotoRoot.AddComponent<Canvas>();
                canvas.renderMode = RenderMode.ScreenSpaceOverlay;
                canvas.sortingOrder = 3000;

                _rotoGroup = _rotoRoot.AddComponent<CanvasGroup>();
                _rotoGroup.alpha = 1f;

                _rotoImages = new Image[3];
                for (var i = 0; i < _rotoImages.Length; i++)
                {
                    var imagenGo = new GameObject($"Roto{i + 1}");
                    imagenGo.transform.SetParent(_rotoRoot.transform, false);

                    var imagen = imagenGo.AddComponent<Image>();
                    imagen.raycastTarget = false;
                    imagen.preserveAspect = true;
                    imagen.enabled = false;

                    var rt = imagen.rectTransform;
                    rt.anchorMin = Vector2.zero;
                    rt.anchorMax = Vector2.one;
                    rt.offsetMin = Vector2.zero;
                    rt.offsetMax = Vector2.zero;

                    _rotoImages[i] = imagen;
                }
            }

            if (_rotoImages == null || capa < 0 || capa >= _rotoImages.Length)
            {
                return;
            }

            var capaImagen = _rotoImages[capa];
            if (capaImagen == null)
            {
                return;
            }

            capaImagen.sprite = sprite;
            capaImagen.color = sprite != null ? Color.white : Color.clear;
            capaImagen.enabled = sprite != null;
        }
        catch
        {
            // Un fallo visual nunca debe cortar la partida.
        }
    }

    private static void DestruirRoto()
    {
        try
        {
            if (_rotoRoot != null)
            {
                UnityEngine.Object.Destroy(_rotoRoot);
            }
        }
        catch
        {
            // Ignorar.
        }

        _rotoRoot = null;
        _rotoGroup = null;
        _rotoImages = null;
    }

    // -- Resoluciones --------------------------------------------------------

    private static IEnumerator CoRestaurarCulpable()
    {
        yield return new WaitForSeconds(0.5f);

        while (MeetingHud.Instance != null || ExileController.Instance != null)
        {
            yield return null;
        }

        if (_resolucionAplicada)
        {
            yield break;
        }

        _resolucionAplicada = true;

        if (AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost)
        {
            var culpable = JugadorPorId(CulpableId);
            if (culpable?.Data != null && !culpable.Data.IsDead && RolAnteriorCulpable != RolNinguno)
            {
                try
                {
                    culpable.RpcChangeRole(RolAnteriorCulpable);
                }
                catch (Exception ex)
                {
                    Log($"[Monokuma] No se pudo restaurar al culpable: {ex.Message}");
                }
            }
        }

        LimpiarDuo();
    }

    private static IEnumerator CoConvertirMonokuma()
    {
        yield return new WaitForSeconds(0.5f);

        while (MeetingHud.Instance != null || ExileController.Instance != null)
        {
            yield return null;
        }

        if (_resolucionAplicada)
        {
            yield break;
        }

        _resolucionAplicada = true;

        if (AmongUsClient.Instance != null && AmongUsClient.Instance.AmHost)
        {
            var monokuma = BuscarMonokumaVivo();
            if (monokuma != null)
            {
                try
                {
                    monokuma.RpcChangeRole(RoleId.Get<AmnesiacRole>());
                }
                catch (Exception ex)
                {
                    Log($"[Monokuma] No se pudo convertir en Amnesiac: {ex.Message}");
                }
            }
        }

        LimpiarDuo();
    }

    public static void AlMorirMonokuma(PlayerControl muerto)
    {
        AsegurarPartida();

        if (ReunionEspecialActiva || CulpableId == Ninguno || CulpableVivo() == null)
        {
            return;
        }

        Coroutines.Start(CoRestaurarCulpable());
    }

    public static void AlMorirCulpable(PlayerControl muerto)
    {
        AsegurarPartida();

        if (ReunionEspecialActiva || BuscarMonokumaVivo() == null)
        {
            return;
        }

        Coroutines.Start(CoConvertirMonokuma());
    }

    private static void LimpiarDuo()
    {
        CulpableId = Ninguno;
        RolAnteriorCulpable = RolNinguno;
        ReunionEspecialActiva = false;
        ExpulsadoMonokuma = false;
        ExpulsadoCulpable = false;
        _mensajeMostrado = false;
    }

    // -- Victoria ------------------------------------------------------------

    public static void ChequeoAutoWinPeriodico()
    {
        if (Time.time < _proximoChequeoAutoWin)
        {
            return;
        }

        _proximoChequeoAutoWin = Time.time + 1f;

        // Reintento del aviso individual de la reunión especial: si el chat no
        // estaba listo al empezar la reunión, cada cliente vivo lo recibe aquí.
        if (ReunionEspecialActiva)
        {
            MostrarMensajeReunion();
        }

        ComprobarAutoWin();
    }

    public static void ComprobarAutoWin()
    {
        try
        {
            AsegurarPartida();

            if (DuoGano || _autoWinProgramada)
            {
                return;
            }

            var monokuma = BuscarMonokumaVivo();
            var culpable = CulpableVivo();
            if (monokuma == null || culpable == null)
            {
                return;
            }

            if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost)
            {
                return;
            }

            var vivos = PlayerControl.AllPlayerControls.ToArray()
                .Where(p => p?.Data != null && !p.Data.IsDead && !p.Data.Disconnected)
                .ToList();

            var otros = vivos
                .Where(p => p.PlayerId != monokuma.PlayerId && p.PlayerId != culpable.PlayerId)
                .ToList();

            // Solo el duo + como maximo 2 jugadores que NO sean roles asesinos.
            if (otros.Count > 2 || otros.Any(EsRolAsesino))
            {
                return;
            }

            _autoWinProgramada = true;
            Coroutines.Start(CoVictoriaAuto());
        }
        catch
        {
            // Un fallo de comprobacion no debe terminar la partida.
        }
    }

    private static IEnumerator CoVictoriaAuto()
    {
        yield return new WaitForSeconds(1f);

        if (DuoGano)
        {
            yield break;
        }

        DuoGano = true;
        DispararVictoriaDuo();
    }

    /// <summary>
    ///     Añade al culpable a la lista de ganadores de la pantalla final.
    ///     El culpable es un Crewmate vanilla, así que su DidWin() no lo
    ///     incluye; se añade a mano como respaldo (el modificador
    ///     <see cref="Modifiers.Neutral.CulpableMonokumaModifier"/> ya lo hace
    ///     por el pipeline de MiraAPI).
    /// </summary>
    public static void AgregarCulpableAGanadores()
    {
        try
        {
            // GameData sigue disponible en el GameOver aunque PlayerControl ya
            // no esté en AllPlayerControls; es la fuente fiable para el ID.
            var info = CulpableId != Ninguno && GameData.Instance != null
                ? GameData.Instance.GetPlayerById(CulpableId)
                : null;

            if (info == null)
            {
                return;
            }

            foreach (var ganador in EndGameResult.CachedWinners)
            {
                if (ganador.PlayerName == info.PlayerName)
                {
                    return;
                }
            }

            EndGameResult.CachedWinners.Add(new CachedPlayerData(info));
        }
        catch
        {
            // Nunca romper la pantalla final.
        }
    }

    private static void DispararVictoriaDuo()
    {
        try
        {
            if (AmongUsClient.Instance == null || !AmongUsClient.Instance.AmHost)
            {
                return;
            }

            var ganadores = new List<NetworkedPlayerInfo>();
            var monokuma = JugadorPorId(MonokumaId) ?? BuscarMonokumaVivo();
            var culpable = JugadorPorId(CulpableId);

            if (monokuma?.Data != null)
            {
                ganadores.Add(monokuma.Data);
            }

            if (culpable?.Data != null)
            {
                ganadores.Add(culpable.Data);
            }

            if (ganadores.Count == 0)
            {
                return;
            }

            CustomGameOver.Trigger<MonokumaGameOver>(ganadores);
        }
        catch (Exception ex)
        {
            Log($"[Monokuma] No se pudo disparar la victoria: {ex.Message}");
        }
    }

    private static void Log(string mensaje)
    {
        try
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(mensaje);
        }
        catch
        {
            // Ignorar.
        }
    }
}
