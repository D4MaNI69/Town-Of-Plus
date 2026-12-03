using System;
using System.Collections.Generic;
using System.Linq;
using MiraAPI.Utilities;
using TMPro;
using TownOfPlus.Networking;
using TownOfPlus.Roles.Crewmate.CrewmateInvestigative;
using TownOfPlus.Utilities;
using TownOfUs.Modules;
using TownOfUs.Networking;
using TownOfUs.Utilities;
using UnityEngine;

namespace TownOfPlus.Modules;

/// <summary>
///     Estado del Analista por partida:
///     <list type="bullet">
///         <item>Códigos de 10 caracteres por jugador (persistentes toda la partida).</item>
///         <item>Jugadores ya indagados por cada Analista (persistentes toda la partida).</item>
///         <item>Usos de Indagar por reunión (se reinician en cada reunión).</item>
///     </list>
///     El HOST es la autoridad: genera el código y hace la tirada de riesgo.
///     El resultado se difunde a todos los clientes; solo el Analista local
///     dibuja el PNG + código sobre los nombres.
/// </summary>
public static class AnalistaManager
{
    private const string Simbolos = "ABCDEFGHIJKLMNOPQRSTUVWXYZ0123456789";

    private static GameManager? _juegoActual;

    /// <summary>Código persistente por jugador (se genera en su primer Indagar).</summary>
    private static readonly Dictionary<byte, string> Codigos = new();

    /// <summary>Jugadores que cada Analista ya indagó (persistente toda la partida).</summary>
    private static readonly Dictionary<byte, HashSet<byte>> IndagadosPorAnalista = new();

    /// <summary>Usos de Indagar de cada Analista en la reunión actual.</summary>
    private static readonly Dictionary<byte, int> UsosPorReunion = new();

    /// <summary>Peticiones en vuelo (evita dobles clics mientras responde el host).</summary>
    private static readonly HashSet<string> PeticionesPendientes = new();

    // ── Esquema de códigos (se fija una vez por partida) ─────────────────────
    private static string? _crewCommon;
    private static string? _nonCrewCommon;
    private static readonly HashSet<char> UnicosUsados = new();
    private static readonly System.Random Rng = new();

    // ── Overlays locales de la reunión ───────────────────────────────────────
    private static MeetingHud? _meetingActual;
    private static readonly Dictionary<byte, GameObject> Overlays = new();
    private static readonly Dictionary<byte, GameObject> Textos = new();

    /// <summary>
    ///     Regla global: la reunión en modo DISCUSIÓN bloquea los botones de
    ///     habilidad de TODOS los roles de Town Of Plus.
    /// </summary>
    public static bool DiscusionActiva =>
        MeetingHud.Instance != null &&
        MeetingHud.Instance.state == MeetingHud.MeetingStates.Discussion;

    // ─────────────────────────────────────────────────────────────────────────
    //  Ciclo de partida / reunión
    // ─────────────────────────────────────────────────────────────────────────

    public static void ChequearNuevaPartida()
    {
        if (_juegoActual == GameManager.Instance)
        {
            return;
        }

        _juegoActual = GameManager.Instance;
        LimpiarTodo();
    }

    public static void ResetEntrePartidas()
    {
        _juegoActual = null;
        LimpiarTodo();
    }

    private static void LimpiarTodo()
    {
        Codigos.Clear();
        IndagadosPorAnalista.Clear();
        UsosPorReunion.Clear();
        PeticionesPendientes.Clear();
        _crewCommon = null;
        _nonCrewCommon = null;
        UnicosUsados.Clear();
        LimpiarOverlays();
    }

    public static void AlInicializarAnalista(PlayerControl analista)
    {
        ChequearNuevaPartida();
        if (analista == null)
        {
            return;
        }

        if (!IndagadosPorAnalista.ContainsKey(analista.PlayerId))
        {
            IndagadosPorAnalista[analista.PlayerId] = new HashSet<byte>();
        }

        UsosPorReunion.TryAdd(analista.PlayerId, 0);
    }

    /// <summary>Se llama al empezar cada reunión: reinicia el riesgo por uso.</summary>
    public static void AlIniciarReunion()
    {
        ChequearNuevaPartida();
        UsosPorReunion.Clear();
        PeticionesPendientes.Clear();
    }

    /// <summary>
    ///     Se llama al cerrar la reunión: los códigos y los jugadores ya
    ///     indagados SE MANTIENEN para las reuniones siguientes.
    /// </summary>
    public static void AlTerminarReunion()
    {
        UsosPorReunion.Clear();
        PeticionesPendientes.Clear();
        LimpiarOverlays();
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Indagación
    // ─────────────────────────────────────────────────────────────────────────

    public static bool YaIndagado(byte analistaId, byte targetId)
    {
        return IndagadosPorAnalista.TryGetValue(analistaId, out var set) && set.Contains(targetId);
    }

    private static void MarcarIndagado(byte analistaId, byte targetId)
    {
        if (!IndagadosPorAnalista.TryGetValue(analistaId, out var set))
        {
            set = new HashSet<byte>();
            IndagadosPorAnalista[analistaId] = set;
        }

        set.Add(targetId);
    }

    public static bool TieneCodigo(byte targetId) =>
        Codigos.TryGetValue(targetId, out var codigo) && !string.IsNullOrEmpty(codigo);

    public static string CodigoDe(byte targetId) =>
        Codigos.TryGetValue(targetId, out var codigo) ? codigo : string.Empty;

    private static string ClavePeticion(byte analistaId, byte targetId) => $"{analistaId}:{targetId}";

    /// <summary>
    ///     Llamado por el cliente del Analista al pulsar Indagar. Si es host,
    ///     resuelve de inmediato; si no, envía la petición al host.
    /// </summary>
    public static void SolicitarIndagar(PlayerControl analista, byte targetId)
    {
        if (analista?.Data == null || analista.Data.IsDead)
        {
            return;
        }

        // No se puede indagar a sí mismo.
        if (analista.PlayerId == targetId)
        {
            return;
        }

        ChequearNuevaPartida();

        if (YaIndagado(analista.PlayerId, targetId))
        {
            return;
        }

        var clave = ClavePeticion(analista.PlayerId, targetId);
        if (!PeticionesPendientes.Add(clave))
        {
            return;
        }

        AnalistaRpc.EnviarSolicitarIndagar(analista, targetId);
    }

    /// <summary>
    ///     Resolución autoritativa en el HOST: valida, genera/reutiliza el
    ///     código, aplica el riesgo del uso y difunde el resultado.
    /// </summary>
    public static void ProcesarSolicitud(PlayerControl analista, byte targetId)
    {
        if (!AmongUsClient.Instance.AmHost)
        {
            return;
        }

        ChequearNuevaPartida();

        if (analista?.Data == null || analista.Data.IsDead || analista.Data.Disconnected)
        {
            return;
        }

        if (analista.Data.Role is not AnalistaRole)
        {
            return;
        }

        // El Analista no puede indagarse a sí mismo (autoridad del host).
        if (analista.PlayerId == targetId)
        {
            return;
        }

        var target = MiscUtils.PlayerById(targetId);
        if (target?.Data == null || target.Data.IsDead || target.Data.Disconnected)
        {
            return;
        }

        if (YaIndagado(analista.PlayerId, targetId))
        {
            return;
        }

        // El código se crea en el PRIMER Indagar del jugador y ya no cambia.
        var codigo = ObtenerOCrearCodigo(target);

        var uso = (UsosPorReunion.TryGetValue(analista.PlayerId, out var usados) ? usados : 0) + 1;
        UsosPorReunion[analista.PlayerId] = uso;

        var riesgo = RiesgoParaUso(uso);
        var murio = riesgo >= 100 || UnityEngine.Random.Range(0, 100) < riesgo;

        // Difundir a todos los clientes (incluido el Analista local).
        AnalistaRpc.EnviarResultado(analista, targetId, codigo, murio);

        // El host no recibe su propio RPC (LocalHandling.None): aplicar aquí.
        AplicarResultado(analista, targetId, codigo, murio);

        if (murio)
        {
            MatarPorMisguess(analista);
        }
    }

    /// <summary>
    ///     Aplica el resultado en cada cliente: guarda el código, marca al
    ///     jugador como indagado (si no murió) y actualiza la UI local.
    /// </summary>
    public static void AplicarResultado(PlayerControl analista, byte targetId, string codigo, bool murio)
    {
        if (analista == null)
        {
            return;
        }

        ChequearNuevaPartida();

        if (!string.IsNullOrEmpty(codigo))
        {
            Codigos[targetId] = codigo;
        }

        if (!murio)
        {
            MarcarIndagado(analista.PlayerId, targetId);
        }

        PeticionesPendientes.Remove(ClavePeticion(analista.PlayerId, targetId));

        if (!analista.AmOwner)
        {
            return;
        }

        if (murio)
        {
            // El Analista muere por misguess: se limpian sus overlays.
            LimpiarOverlays();
            return;
        }

        OcultarBotonIndagar(targetId);
        RefrescarOverlaysReunion();
        MostrarAvisoIndagacion(targetId, codigo);
    }

    /// <summary>
    ///     Riesgo de muerte según el número de uso DENTRO de la reunión:
    ///     1.º 0 %, 2.º 35 %, 3.º 50 %, 4.º 70 %, 5.º 85 %, 6.º+ 100 %.
    /// </summary>
    public static int RiesgoParaUso(int uso)
    {
        return uso switch
        {
            <= 1 => 0,
            2 => 35,
            3 => 50,
            4 => 70,
            5 => 85,
            _ => 100,
        };
    }

    private static void MatarPorMisguess(PlayerControl analista)
    {
        try
        {
            // Misma animación de misguess que el Vigilante/Assassin de TOU Mira:
            // el nombre del Analista muere con la animación de nameplate.
            analista.RpcMeetingMurder(
                analista,
                MeetingAnimation.PlayerNameplateAnimation,
                CustomTouMurderRpcs.GetRandomMeetingAnim(DeathAnimType.Nameplate),
                causeOfDeath: "Misguess");
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning($"[Analista] Misguess no aplicado: {ex.Message}");
        }
    }

    private static void MostrarAvisoIndagacion(byte targetId, string codigo)
    {
        try
        {
            var nombre = MiscUtils.PlayerById(targetId)?.Data?.PlayerName ?? "un tripulante";
            Helpers.CreateAndShowNotification(
                $"<b>Codigo de {nombre}:</b> {codigo}",
                Color.white, new Vector3(0f, 1f, -20f),
                spr: SpritesAnalista.IconoRolAsset.LoadAsset());
        }
        catch
        {
        }
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  Generación de códigos
    // ─────────────────────────────────────────────────────────────────────────
    //
    //  Reglas:
    //   · 10 símbolos A-Z / 0-9, sin repetir dentro del mismo código.
    //   · Dos TRIPULANTES comparten exactamente 9 de 10 símbolos.
    //   · Un IMPOSTOR/NEUTRAL comparte exactamente 8 de 10 con un tripulante
    //     y también exactamente 8 con otro impostor/neutral.
    //
    //  Construcción:
    //   · crewCommon  = 9 símbolos fijos.
    //   · crew        = crewCommon + 1 símbolo único.
    //   · nonCrewCommon = 8 símbolos tomados de crewCommon.
    //   · nonCrew     = nonCrewCommon + 2 símbolos únicos (fuera de crewCommon).
    //  Así las intersecciones son 9 (crew-crew) y 8 (noncrew-crew/noncrew).
    // ─────────────────────────────────────────────────────────────────────────

    private static string ObtenerOCrearCodigo(PlayerControl target)
    {
        if (Codigos.TryGetValue(target.PlayerId, out var existente))
        {
            return existente;
        }

        var esCrew = target.Data?.Role?.IsCrewmate() == true;
        var codigo = GenerarCodigo(esCrew);
        Codigos[target.PlayerId] = codigo;
        return codigo;
    }

    private static string GenerarCodigo(bool esCrew)
    {
        AsegurarEsquema();

        var letras = new List<char>();
        letras.AddRange(esCrew ? _crewCommon! : _nonCrewCommon!);

        // Símbolos ya presentes en ESTE código: nunca se repiten.
        var yaEnCodigo = new HashSet<char>(letras);

        var unicos = esCrew ? 1 : 2;
        for (var i = 0; i < unicos; i++)
        {
            letras.Add(ElegirSimboloUnico(yaEnCodigo));
        }

        // Orden mezclado.
        for (var i = letras.Count - 1; i > 0; i--)
        {
            var j = Rng.Next(i + 1);
            (letras[i], letras[j]) = (letras[j], letras[i]);
        }

        return new string(letras.ToArray());
    }

    private static void AsegurarEsquema()
    {
        if (_crewCommon != null)
        {
            return;
        }

        var disponibles = Simbolos.ToList();
        for (var i = disponibles.Count - 1; i > 0; i--)
        {
            var j = Rng.Next(i + 1);
            (disponibles[i], disponibles[j]) = (disponibles[j], disponibles[i]);
        }

        _crewCommon = new string(disponibles.Take(9).ToArray());
        _nonCrewCommon = new string(_crewCommon.Take(8).ToArray());
    }

    private static char ElegirSimboloUnico(HashSet<char> yaEnCodigo)
    {
        AsegurarEsquema();

        // Los símbolos únicos SIEMPRE salen fuera de crewCommon para mantener
        // la intersección de 8 con los tripulantes y de 8 entre no-tripulantes.
        var baseValidos = Simbolos
            .Where(c => !_crewCommon!.Contains(c) && !yaEnCodigo.Contains(c))
            .ToList();

        // Primero se prefieren símbolos que ningún otro código haya usado.
        var preferidos = baseValidos.Where(c => !UnicosUsados.Contains(c)).ToList();
        var disponibles = preferidos.Count > 0 ? preferidos : baseValidos;

        if (disponibles.Count == 0)
        {
            // Caso extremo (freeplay con muchísimos jugadores): se reutiliza un
            // símbolo no repetido dentro de este código para no romper la partida.
            disponibles = Simbolos.Where(c => !yaEnCodigo.Contains(c)).ToList();
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                "[Analista] Sin símbolos únicos disponibles: código degradado.");
        }

        var elegido = disponibles[Rng.Next(disponibles.Count)];
        UnicosUsados.Add(elegido);
        yaEnCodigo.Add(elegido);
        return elegido;
    }

    // ─────────────────────────────────────────────────────────────────────────
    //  UI de reunión: botones + overlay PNG/código
    // ─────────────────────────────────────────────────────────────────────────

    public static void OcultarBotonIndagar(byte targetId)
    {
        try
        {
            foreach (var menu in MeetingMenu.Instances.ToList())
            {
                if (menu.Owner is not AnalistaRole)
                {
                    continue;
                }

                if (menu.Owner.Player == null || !menu.Owner.Player || !menu.Owner.Player.AmOwner)
                {
                    continue;
                }

                menu.HideSingle(targetId);
            }
        }
        catch
        {
        }
    }

    /// <summary>
    ///     Oculta los botones de los jugadores que el Analista local ya indagó.
    ///     Se llama cada frame de reunión para cubrir resultados que llegan
    ///     después de generar los botones.
    /// </summary>
    private static void OcultarBotonesYaIndagados()
    {
        try
        {
            foreach (var menu in MeetingMenu.Instances.ToList())
            {
                if (menu.Owner is not AnalistaRole)
                {
                    continue;
                }

                var analista = menu.Owner.Player;
                if (analista == null || !analista || !analista.AmOwner)
                {
                    continue;
                }

                foreach (var id in menu.Buttons.Keys.ToList())
                {
                    if (YaIndagado(analista.PlayerId, id))
                    {
                        menu.HideSingle(id);
                    }
                }
            }
        }
        catch
        {
        }
    }

    public static void RefrescarOverlaysReunion()
    {
        ActualizarOverlaysReunion();
    }

    /// <summary>
    ///     Dibuja/limpia los PNG + códigos de la reunión actual. Solo el
    ///     Analista local (vivo) ve los nombres tapados y su código.
    /// </summary>
    public static void ActualizarOverlaysReunion()
    {
        var meeting = MeetingHud.Instance;
        if (meeting == null)
        {
            LimpiarOverlays();
            return;
        }

        if (_meetingActual != meeting)
        {
            _meetingActual = meeting;
            Overlays.Clear();
            Textos.Clear();
        }

        OcultarBotonesYaIndagados();

        var local = PlayerControl.LocalPlayer;
        if (local?.Data == null || local.Data.IsDead || local.Data.Role is not AnalistaRole)
        {
            DestruirOverlaysVisibles();
            return;
        }

        if (!IndagadosPorAnalista.TryGetValue(local.PlayerId, out var indagados) || indagados.Count == 0)
        {
            DestruirOverlaysVisibles();
            return;
        }

        foreach (var area in meeting.playerStates)
        {
            if (area == null)
            {
                continue;
            }

            var id = area.PlayerId;
            if (indagados.Contains(id) &&
                Codigos.TryGetValue(id, out var codigo) &&
                !string.IsNullOrEmpty(codigo))
            {
                MostrarOverlay(area, codigo);
            }
            else
            {
                OcultarOverlay(id);
            }
        }
    }

    private static void MostrarOverlay(PlayerVoteArea area, string codigo)
    {
        var id = area.PlayerId;

        if (Overlays.TryGetValue(id, out var overlay) && overlay != null &&
            Textos.TryGetValue(id, out var texto) && texto != null)
        {
            overlay.SetActive(true);
            texto.SetActive(true);

            var tmp = texto.GetComponent<TextMeshPro>();
            if (tmp != null && tmp.text != codigo)
            {
                tmp.text = codigo;
            }

            return;
        }

        OcultarOverlay(id);
        CrearOverlay(area, codigo);
    }

    private static void CrearOverlay(PlayerVoteArea area, string codigo)
    {
        try
        {
            var nameText = area.NameText;
            if (nameText == null)
            {
                return;
            }

            var parent = area.transform;
            var nameTransform = nameText.transform;
            var localPos = nameTransform.localPosition;

            // Tamaño del nombre en unidades locales del votearea.
            var escalaPadre = parent.lossyScale;
            var tamanoMundo = nameText.bounds.size;
            var anchoLocal = tamanoMundo.x / Mathf.Max(0.0001f, Mathf.Abs(escalaPadre.x));
            var altoLocal = tamanoMundo.y / Mathf.Max(0.0001f, Mathf.Abs(escalaPadre.y));

            // Respaldo si TMP todavía no generó el mesh del nombre: usar el
            // rect del propio texto o un tamaño fijo razonable. Así el PNG
            // aparece SIEMPRE que exista un código.
            if (anchoLocal < 0.05f || altoLocal < 0.01f)
            {
                var rect = nameText.rectTransform;
                anchoLocal = rect != null && rect.sizeDelta.x > 0.05f ? rect.sizeDelta.x : 1.15f;
                altoLocal = rect != null && rect.sizeDelta.y > 0.01f ? rect.sizeDelta.y : 0.32f;
            }

            // Un poco de margen para tapar el nombre completo.
            anchoLocal += 0.12f;
            altoLocal += 0.08f;

            // Referencia de capas: el renderer del nombre (o el fondo del panel).
            var nameRenderer = nameText.GetComponent<MeshRenderer>();
            var backgroundRenderer = area.Background;
            var layerId = nameRenderer != null
                ? nameRenderer.sortingLayerID
                : backgroundRenderer != null
                    ? backgroundRenderer.sortingLayerID
                    : 0;
            var orderBase = nameRenderer != null
                ? nameRenderer.sortingOrder
                : backgroundRenderer != null
                    ? backgroundRenderer.sortingOrder
                    : 0;

            // La capa del nombre es la que la cámara de la reunión sí dibuja.
            // Un GameObject nuevo nace en la capa 0 y puede quedar invisible:
            // copiamos la capa del texto del nombre (y del panel como respaldo).
            var layerJuego = nameText.gameObject.layer;
            if (layerJuego == 0)
            {
                layerJuego = area.gameObject.layer;
            }

            // 1) PNG encima del nombre y debajo del código.
            var overlayObj = new GameObject("AnalistaCodeOverlay");
            overlayObj.layer = layerJuego;
            overlayObj.transform.SetParent(parent, false);
            overlayObj.transform.localPosition = localPos + new Vector3(0f, 0f, -0.05f);

            var sr = overlayObj.AddComponent<SpriteRenderer>();
            sr.sprite = SpritesAnalista.CodeOverlayAsset.LoadAsset();
            sr.color = Color.white;
            sr.sortingLayerID = layerId;
            sr.sortingOrder = orderBase + 1;

            var sprite = sr.sprite;
            var spriteSize = sprite != null ? sprite.bounds.size : new Vector3(1f, 1f, 1f);
            overlayObj.transform.localScale = new Vector3(
                anchoLocal / Mathf.Max(0.0001f, spriteSize.x),
                altoLocal / Mathf.Max(0.0001f, spriteSize.y),
                1f);

            Overlays[area.PlayerId] = overlayObj;

            // 2) Código en negro encima del PNG. Se clona el NameText para
            //    heredar fuente, material y escala exactos.
            var codeObj = UnityEngine.Object.Instantiate(nameText.gameObject, parent);
            codeObj.name = "AnalistaCodeText";
            codeObj.layer = layerJuego;

            for (var i = codeObj.transform.childCount - 1; i >= 0; i--)
            {
                UnityEngine.Object.Destroy(codeObj.transform.GetChild(i).gameObject);
            }

            var tmp = codeObj.GetComponent<TextMeshPro>();
            if (tmp != null)
            {
                tmp.text = codigo;
                tmp.color = Color.black;
                tmp.alignment = TextAlignmentOptions.Center;
                tmp.enableWordWrapping = false;
                tmp.enableAutoSizing = true;
                tmp.fontSizeMin = 0.6f;
                tmp.fontSizeMax = Mathf.Max(1.2f,
                    nameText.fontSizeMax > 0f ? nameText.fontSizeMax : nameText.fontSize);
                tmp.rectTransform.sizeDelta = new Vector2(anchoLocal - 0.06f, altoLocal - 0.04f);
                tmp.margin = Vector4.zero;
            }

            codeObj.transform.localPosition = localPos + new Vector3(0f, 0f, -0.10f);
            codeObj.transform.localScale = nameTransform.localScale;
            codeObj.SetActive(true);

            var codeRenderer = codeObj.GetComponent<MeshRenderer>();
            if (codeRenderer != null)
            {
                codeRenderer.sortingLayerID = layerId;
                codeRenderer.sortingOrder = orderBase + 2;
            }

            Textos[area.PlayerId] = codeObj;
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning($"[Analista] Overlay no creado: {ex.Message}");
        }
    }

    private static void OcultarOverlay(byte id)
    {
        if (Overlays.TryGetValue(id, out var overlay))
        {
            if (overlay != null)
            {
                UnityEngine.Object.Destroy(overlay);
            }

            Overlays.Remove(id);
        }

        if (Textos.TryGetValue(id, out var texto))
        {
            if (texto != null)
            {
                UnityEngine.Object.Destroy(texto);
            }

            Textos.Remove(id);
        }
    }

    private static void DestruirOverlaysVisibles()
    {
        foreach (var overlay in Overlays.Values)
        {
            if (overlay != null)
            {
                UnityEngine.Object.Destroy(overlay);
            }
        }

        foreach (var texto in Textos.Values)
        {
            if (texto != null)
            {
                UnityEngine.Object.Destroy(texto);
            }
        }

        Overlays.Clear();
        Textos.Clear();
    }

    private static void LimpiarOverlays()
    {
        DestruirOverlaysVisibles();
        _meetingActual = null;
    }
}
