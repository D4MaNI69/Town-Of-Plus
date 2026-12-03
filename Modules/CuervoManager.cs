using MiraAPI.Utilities;
using TownOfPlus.Assets;
using TownOfPlus.Roles.Impostor.ImpostorSupport;
using TownOfPlus.Utilities;
using TownOfUs.Utilities;
using UnityEngine;
using Object = UnityEngine.Object;

namespace TownOfPlus.Modules;

/// <summary>
///     Estado del Cuervo:
///     <para>· Acecho: durante unos segundos el Cuervo ve una flecha hacia
///     cada jugador vivo. Solo él ve esas flechas; el color de cada flecha es
///     el del objetivo, su tamaño crece al acercarse y se oculta cuando el
///     objetivo entra en su campo de visión.</para>
///     <para>· Aviso de kill: al asesinar, todos los impostores (vivos y
///     muertos) oyen owl.wav y ven «EL CUERVO HA ASESINADO»; el propio Cuervo
///     solo oye el graznido. Si la opción está activa, cada impostor ve además
///     una flecha temporal hacia el Cuervo.</para>
/// </summary>
public static class CuervoManager
{
    /// <summary>Duración de la flecha del aviso de kill (4 s).</summary>
    public const float DuracionFlechaKill = 4f;

    /// <summary>Distancia a la que la flecha alcanza su tamaño mínimo.</summary>
    private const float DistanciaMaxEscala = 18f;

    /// <summary>Escala de la flecha cuando el objetivo está muy lejos.</summary>
    private const float EscalaMin = 0.40f;

    /// <summary>Escala de la flecha cuando el objetivo está cerca.</summary>
    private const float EscalaMax = 1.00f;

    // ── ESTADO DE ACECHO (solo lo usa el cliente del Cuervo) ─────────────────
    private static bool _acechoActivo;
    private static float _finAcecho;
    private static byte _cuervoAcechoId = byte.MaxValue;

    private static readonly System.Collections.Generic.Dictionary<byte, ArrowBehaviour> _flechasAcecho = new();

    // ── FLECHAS DEL AVISO DE KILL (una por cliente impostor) ─────────────────
    private static readonly System.Collections.Generic.List<(byte CuervoId, ArrowBehaviour Flecha, float Expira)>
        _flechasKill = new();

    // ── ANTI-DUPLICADO DEL AVISO DE KILL ─────────────────────────────────────
    private static byte _ultimoCuervo = byte.MaxValue;
    private static byte _ultimaVictima = byte.MaxValue;
    private static float _ultimoKillTiempo;

    /// <summary>¿El jugador local es un Cuervo vivo?</summary>
    public static bool EsLocalCuervo
    {
        get
        {
            var local = PlayerControl.LocalPlayer;
            return local != null && local.Data != null && !local.Data.IsDead &&
                   local.Data.Role is CuervoRole;
        }
    }

    /// <summary>Limpia todo al empezar una partida nueva.</summary>
    public static void ReiniciarPartida()
    {
        TerminarAcecho();
        LimpiarFlechasKill();
        _ultimoCuervo = byte.MaxValue;
        _ultimaVictima = byte.MaxValue;
        _ultimoKillTiempo = 0f;
    }

    /// <summary>Limpia los estados puramente locales (muerte/reunión del dueño).</summary>
    public static void LimpiarEstadosLocales()
    {
        TerminarAcecho();
        LimpiarFlechasKill();
    }

    // ── ACECHO ──────────────────────────────────────────────────────────────

    /// <summary>
    ///     Arranca Acecho en este cliente. Solo el cliente del propio Cuervo
    ///     crea flechas; en los demás el estado se guarda pero no se dibuja.
    /// </summary>
    public static void IniciarAcecho(PlayerControl cuervo, float duracion)
    {
        try
        {
            var local = PlayerControl.LocalPlayer;
            if (local?.Data == null || local.Data.IsDead || local.Data.Role is not CuervoRole)
            {
                return;
            }

            if (cuervo == null || local.PlayerId != cuervo.PlayerId)
            {
                return;
            }

            TerminarAcecho();

            _acechoActivo = true;
            _finAcecho = Time.time + Mathf.Clamp(duracion, 1f, 60f);
            _cuervoAcechoId = local.PlayerId;
        }
        catch
        {
            // Una habilidad cosmética nunca debe romper la partida.
        }
    }

    /// <summary>Quita todas las flechas de Acecho y desactiva el estado.</summary>
    public static void TerminarAcecho()
    {
        _acechoActivo = false;
        _finAcecho = 0f;
        _cuervoAcechoId = byte.MaxValue;

        foreach (var flecha in _flechasAcecho.Values)
        {
            Destruir(flecha);
        }

        _flechasAcecho.Clear();
    }

    // ── AVISO DE KILL ───────────────────────────────────────────────────────

    /// <summary>
    ///     Corre en todos los clientes: solo los impostores (vivos o muertos)
    ///     oyen owl.wav. El aviso de texto y la flecha se omiten para el propio
    ///     Cuervo, que únicamente oye el graznido.
    /// </summary>
    public static void AvisarKill(PlayerControl cuervo, PlayerControl victima, bool flecha)
    {
        try
        {
            var local = PlayerControl.LocalPlayer;
            if (local?.Data == null || cuervo?.Data == null)
            {
                return;
            }

            if (LobbyBehaviour.Instance != null || !local.IsImpostorAligned())
            {
                return;
            }

            CuervoSonidos.ReproducirOwl();

            TownOfPlusPlugin.Instance?.Log.LogInfo(
                $"[Cuervo] {cuervo.Data.PlayerName} asesinó a " +
                $"{victima?.Data?.PlayerName ?? "???"}.");

            if (local.PlayerId == cuervo.PlayerId)
            {
                return;
            }

            Helpers.CreateAndShowNotification(
                "<b>EL CUERVO HA ASESINADO</b>", CuervoRole.CuervoColor,
                new Vector3(0f, 2f, -20f), spr: TownofplusAssets.CuervoIcon.LoadAsset());

            if (flecha)
            {
                CrearFlechaKill(cuervo);
            }
        }
        catch
        {
            // El aviso es cosmético: nunca debe romper la partida.
        }
    }

    /// <summary>Evita duplicar el aviso si el evento de kill se dispara dos veces.</summary>
    public static bool RegistrarKill(byte cuervoId, byte victimaId)
    {
        if (cuervoId == _ultimoCuervo && victimaId == _ultimaVictima &&
            Time.time - _ultimoKillTiempo < 1f)
        {
            return false;
        }

        _ultimoCuervo = cuervoId;
        _ultimaVictima = victimaId;
        _ultimoKillTiempo = Time.time;
        return true;
    }

    // ── RELOJ (llamado desde CuervoTickPatch) ───────────────────────────────

    public static void Actualizar()
    {
        try
        {
            ActualizarAcecho();
            ActualizarFlechasKill();
        }
        catch
        {
            // Un tick del rol nunca debe romper la partida.
        }
    }

    private static void ActualizarAcecho()
    {
        if (!_acechoActivo)
        {
            return;
        }

        var local = PlayerControl.LocalPlayer;
        if (local?.Data == null || local.Data.IsDead || local.Data.Role is not CuervoRole ||
            local.PlayerId != _cuervoAcechoId || MeetingHud.Instance != null ||
            LobbyBehaviour.Instance != null)
        {
            TerminarAcecho();
            return;
        }

        if (Time.time >= _finAcecho)
        {
            TerminarAcecho();
            return;
        }

        // Crea las flechas que falten (jugadores vivos, sin contar al Cuervo).
        foreach (var jugador in PlayerControl.AllPlayerControls)
        {
            if (jugador?.Data == null || jugador.Data.IsDead || jugador.Data.Disconnected ||
                jugador.PlayerId == local.PlayerId)
            {
                continue;
            }

            if (!_flechasAcecho.ContainsKey(jugador.PlayerId))
            {
                var flecha = CrearFlecha(jugador.Data.Color);
                if (flecha != null)
                {
                    _flechasAcecho[jugador.PlayerId] = flecha;
                }
            }
        }

        // Actualiza posición, visibilidad y tamaño de cada flecha.
        var eliminar = new System.Collections.Generic.List<byte>();
        foreach (var par in _flechasAcecho)
        {
            var jugador = Resolver(par.Key);
            if (jugador?.Data == null || jugador.Data.IsDead || jugador.Data.Disconnected ||
                par.Value == null)
            {
                Destruir(par.Value);
                eliminar.Add(par.Key);
                continue;
            }

            var posicion = jugador.GetTruePosition();
            var distancia = Vector2.Distance(local.GetTruePosition(), posicion);

            // Regla del rol: si el objetivo ya está en la visión del Cuervo,
            // la flecha se oculta; al salir de la visión vuelve a mostrarse.
            var visible = !EstaEnCampoDeVision(posicion);
            par.Value.gameObject.SetActive(visible);
            if (!visible)
            {
                continue;
            }

            par.Value.target = posicion;
            par.Value.Update();

            // La visibilidad la decide SOLO el FOV de arriba: si el objetivo
            // está fuera de la visión, la flecha debe verse aunque el Update
            // nativo la ocultara por estar en pantalla.
            par.Value.image.enabled = true;

            var escala = Mathf.Lerp(
                EscalaMax, EscalaMin, Mathf.Clamp01(distancia / DistanciaMaxEscala));
            par.Value.transform.localScale = Vector3.one * escala;
        }

        foreach (var id in eliminar)
        {
            _flechasAcecho.Remove(id);
        }
    }

    private static void ActualizarFlechasKill()
    {
        if (_flechasKill.Count == 0)
        {
            return;
        }

        var local = PlayerControl.LocalPlayer;
        if (local?.Data == null || !local.IsImpostorAligned() ||
            MeetingHud.Instance != null || LobbyBehaviour.Instance != null)
        {
            LimpiarFlechasKill();
            return;
        }

        for (var i = _flechasKill.Count - 1; i >= 0; i--)
        {
            var (cuervoId, flecha, expira) = _flechasKill[i];
            if (flecha == null || Time.time > expira)
            {
                Destruir(flecha);
                _flechasKill.RemoveAt(i);
                continue;
            }

            var cuervo = Resolver(cuervoId);
            if (cuervo?.Data == null)
            {
                Destruir(flecha);
                _flechasKill.RemoveAt(i);
                continue;
            }

            flecha.target = cuervo.GetTruePosition();
            flecha.Update();
            flecha.image.enabled = true;
        }
    }

    private static void CrearFlechaKill(PlayerControl cuervo)
    {
        var flecha = CrearFlecha(CuervoRole.CuervoColor);
        if (flecha == null)
        {
            return;
        }

        flecha.target = cuervo.GetTruePosition();
        flecha.Update();
        flecha.image.enabled = true;
        _flechasKill.Add((cuervo.PlayerId, flecha, Time.time + DuracionFlechaKill));
    }

    /// <summary>Destruye todas las flechas del aviso de kill.</summary>
    public static void LimpiarFlechasKill()
    {
        foreach (var (_, flecha, _) in _flechasKill)
        {
            Destruir(flecha);
        }

        _flechasKill.Clear();
    }

    // ── FLECHAS ─────────────────────────────────────────────────────────────

    /// <summary>
    ///     Crea una flecha (blanca, teñida con <paramref name="color"/>) como
    ///     hija de la cámara. Se construye a mano (como el CreateArrow de TOU
    ///     Mira) para no depender de que exista un prefab de flecha en escena.
    /// </summary>
    private static ArrowBehaviour? CrearFlecha(Color color)
    {
        try
        {
            if (Camera.main == null)
            {
                return null;
            }

            // Preferimos el prefab de flecha del juego (MiraAPI) porque trae el
            // material/sorting correctos; si no existe, la construimos a mano
            // igual que MiscUtils.CreateArrow de TOU Mira.
            ArrowBehaviour? flecha = null;
            try
            {
                flecha = Helpers.CreateArrow(Camera.main.transform, color);
            }
            catch
            {
                flecha = null;
            }

            if (flecha == null)
            {
                var go = new GameObject("CuervoArrow");
                go.layer = 5;
                go.transform.SetParent(Camera.main.transform, false);

                var renderer = go.AddComponent<SpriteRenderer>();
                flecha = go.AddComponent<ArrowBehaviour>();
                flecha.image = renderer;
            }

            // Flecha blanca propia, teñida con el color del objetivo.
            var sprite = SpritesCuervo.FlechaAsset.LoadAsset();
            if (sprite != null && flecha.image != null)
            {
                flecha.image.sprite = sprite;
                flecha.image.color = color;
            }

            // Desactivamos el Update automático del componente: nosotros
            // llamamos a Update() en cada tick y, justo después, aplicamos
            // NUESTRA escala por distancia. Si lo dejáramos activo, su Update
            // pisaría la escala al siguiente frame.
            flecha.enabled = false;
            return flecha;
        }
        catch
        {
            return null;
        }
    }

    private static void Destruir(ArrowBehaviour? flecha)
    {
        if (flecha == null)
        {
            return;
        }

        try
        {
            Object.Destroy(flecha.gameObject);
        }
        catch
        {
            // Cosmético: ignorar.
        }
    }

    /// <summary>¿Está la posición dentro del campo de visión del jugador local?</summary>
    private static bool EstaEnCampoDeVision(Vector2 posObjetivo)
    {
        try
        {
            var local = PlayerControl.LocalPlayer;
            if (local == null)
            {
                return false;
            }

            var origen = (Vector2)local.GetTruePosition();
            var distancia = Vector2.Distance(origen, posObjetivo);

            // Radio de luz real (cambia con luz/sabotaje de luces).
            var radio = ShipStatus.Instance != null
                ? ShipStatus.Instance.CalculateLightRadius(local.Data)
                : 0f;
            if (radio <= 0f)
            {
                radio = 4f;
            }

            if (distancia > radio)
            {
                return false;
            }

            // Línea de visión: si algo sólido (paredes/obstáculos) hay en medio,
            // el objetivo no se ve aunque la distancia cuadre.
            var golpe = Physics2D.Linecast(
                origen, posObjetivo, Constants.ShipAndObjectsMask);
            return golpe.collider == null;
        }
        catch
        {
            return true; // ante duda, ocultar (nunca dejar una flecha de más).
        }
    }

    // ── UTILIDADES ──────────────────────────────────────────────────────────

    public static PlayerControl? Resolver(byte id)
    {
        foreach (var p in PlayerControl.AllPlayerControls)
        {
            if (p != null && p.PlayerId == id)
            {
                return p;
            }
        }

        return null;
    }
}
