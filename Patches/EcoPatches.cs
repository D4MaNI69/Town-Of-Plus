using HarmonyLib;
using MiraAPI.Events;
using MiraAPI.Events.Vanilla.Gameplay;
using MiraAPI.Events.Vanilla.Meeting;
using MiraAPI.Events.Vanilla.Meeting.Voting;
using MiraAPI.Roles;
using TownOfPlus.Modules;
using TownOfPlus.Roles.Crewmate.CrewmateAfterlife;
using TownOfUs.Roles;
using TownOfUs.Utilities;
using UnityEngine;

namespace TownOfPlus.Patches;

/// <summary>
///     Inmunidad del Eco: cancela cualquier intento de muerte (vanilla o
///     custom) contra este afterlife (igual que el Huésped).
/// </summary>
public static class EcoImmunityEvents
{
    [RegisterEvent]
    public static void BeforeMurderHandler(BeforeMurderEvent @event)
    {
        if (@event.Target?.Data?.Role is EcoRole)
            @event.Cancel();
    }
}

/// <summary>
///     Visibilidad del Eco fantasma (regla por cliente):
///     · Su ANCLA viva lo ve al 80% de opacidad, con cosméticos propios.
///     · Fantasmas y otros afterlife SÍ lo ven (80% opacidad).
///     · El resto de vivos NO lo ve (invisible total).
///     · El propio Eco siempre se ve a sí mismo (80%).
/// </summary>
[HarmonyPatch(typeof(PlayerControl), nameof(PlayerControl.FixedUpdate))]
public static class EcoVisualPatch
{
    public static void Postfix(PlayerControl __instance)
    {
        if (__instance == null || __instance.Data == null || __instance.Data.Role == null)
            return;
        if (__instance.Data.Role is not EcoRole)
            return;
        // En reunión la visibilidad la decide el chat (filtro de burbujas):
        // no tocar render aquí para no romper los paneles de votación.
        if (MeetingHud.Instance != null)
            return;
        var local = PlayerControl.LocalPlayer;
        if (local == null || local.Data == null)
            return;
        try
        {
            bool localEsAncla = EcoManager.AnclaDe(__instance.PlayerId) == local.PlayerId;
            bool localMuerto = local.Data.IsDead;
            bool localAfterlife = local.Data.Role is IGhostRole;
            bool localEsElEco = local.PlayerId == __instance.PlayerId;
            bool debeVerse = localEsAncla || localMuerto || localAfterlife || localEsElEco;
            if (debeVerse)
                Mostrar(__instance);
            else
                Ocultar(__instance);
        }
        catch { }
    }

    private static void Mostrar(PlayerControl player)
    {
        // shouldAppearInvisible = motor vanilla de invisibilidad: true lo
        // oculta a quien no deba verlo; Visible decide el render final.
        // Se combinan ambos para que el resto de vivos no lo vea y el ancla /
        // fantasmas sí (al 80% de opacidad).
        player.shouldAppearInvisible = false;
        player.Visible = true;
        try { player.gameObject.SetActive(true); } catch { }
        var cosmetics = player.cosmetics;
        if (cosmetics == null)
            return;
        var body = cosmetics.currentBodySprite?.BodySprite;
        if (body != null)
        {
            var c = body.color;
            c.a = EcoManager.Opacidad;
            body.color = c;
        }
        try { player.SetHatAndVisorAlpha(EcoManager.Opacidad); } catch { }
        if (cosmetics.currentPet != null && cosmetics.currentPet.gameObject != null)
        {
            try { cosmetics.currentPet.gameObject.SetActive(true); } catch { }
        }
        try { cosmetics.nameText.color = cosmetics.nameText.color.SetAlpha(EcoManager.Opacidad); } catch { }
    }

    private static void Ocultar(PlayerControl player)
    {
        player.shouldAppearInvisible = true;
        player.Visible = false;
        var sprite = player.cosmetics?.currentBodySprite?.BodySprite;
        if (sprite != null)
        {
            var cc = sprite.color;
            cc.a = 0f;
            sprite.color = cc;
        }
        var boton = player.gameObject?.GetComponent<PassiveButton>();
        if (boton != null) boton.enabled = false;
        var collider = player.gameObject?.GetComponent<BoxCollider2D>();
        if (collider != null) collider.enabled = false;
    }
}

/// <summary>Motor del Eco: watchdog en reunion + atado al ancla.</summary>
[HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
public static class EcoMotorPatch
{
    public static void Postfix()
    {
        try { EcoManager.ActualizarReunion(); } catch { }
        try { EcoManager.Actualizar(); } catch { }
    }
}

/// <summary>Al empezar la reunion: armar vigilancia de muertes EN reunion.</summary>
public static class EcoReunionEvents
{
    [RegisterEvent]
    public static void AlEmpezar(StartMeetingEvent @event)
    {
        try { EcoManager.AlComenzarReunion(); } catch { }
    }
}

/// <summary>El Eco NO vota como vivo: su voto se abstiene (skip).</summary>
public static class EcoVotoEvents
{
    [RegisterEvent]
    public static void AntesDeVotar(BeforeVoteEvent @event)
    {
        try
        {
            if (@event.Player?.Data?.Role is EcoRole)
            {
                @event.Cancel();
                if (MeetingHud.Instance == null || @event.VoteArea == null)
                    return;
                @event.VoteArea.SetVote(252);
                MeetingHud.Instance.Confirm(252);
            }
        }
        catch { }
    }

    [RegisterEvent]
    public static void AlEmpezarPartida(IntroBeginEvent ev)
    {
        try { EcoManager.AlEmpezarPartida(); } catch { }
    }

    [RegisterEvent]
    public static void AlTerminarPartida(GameEndEvent ev)
    {
        try { EcoManager.ReiniciarPartida(); } catch { }
    }
}

/// <summary>
///     Mantenedor del fantasma común devuelto: si ESTE cliente era el Eco y su
///     ancla murió/se desconectó, se le conserva cada frame el aspecto de
///     fantasma normal (capa Ghost, visible para sí mismo y para los muertos,
///     sprites al 100%) porque el motor vanilla lo vuelve a marcar como
///     invisible en cuanto cambia el rol (bug: "no se veía su propio
///     personaje").
/// </summary>
[HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
public static class EcoFantasmaComunMantenerPatch
{
    public static void Postfix()
    {
        try { EcoManager.MantenerFantasmaComunVisible(); } catch { }
    }
}

/// <summary>
///     El Eco NO puede abrir ni usar el chat:
///     · No puede abrir/cerrar el chat (Toggle) ni mostrarlo.
///     · No puede escribir ni enviar nada (texto libre o chat rápido).
///     · No puede abrir el chat rápido ni cerrar avisos por su cuenta.
///     El bloqueo de lectura (burbujas, historial y avisos emergentes) está en
///     <see cref="EcoChatFiltroPatch"/> y <see cref="EcoNotificacionChatPatch"/>,
///     más el ocultado total del objeto de chat en
///     <see cref="EcoManager.MantenerChatBloqueadoLocal"/>.
/// </summary>
[HarmonyPatch]
public static class EcoChatBloqueoPatch
{
    private static bool Bloqueado => EcoManager.EsEcoLocal;

    [HarmonyPrefix]
    [HarmonyPatch(typeof(ChatController), nameof(ChatController.Toggle))]
    public static bool PrefixToggle()
    {
        return !Bloqueado;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(ChatController), nameof(ChatController.SetVisible))]
    public static bool PrefixSetVisible(bool visible)
    {
        // Dejar SIEMPRE cerrar/ocultar; bloquear SOLO la apertura.
        return !Bloqueado || !visible;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(ChatController), "OnFreeChatSubmit")]
    public static bool PrefixOnFreeChatSubmit()
    {
        return !Bloqueado;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(ChatController), "SendFreeChat")]
    public static bool PrefixSendFreeChat()
    {
        return !Bloqueado;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(ChatController), "SendChat")]
    public static bool PrefixSendChat()
    {
        return !Bloqueado;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(ChatController), "OpenQuickChat")]
    public static bool PrefixOpenQuickChat()
    {
        return !Bloqueado;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(ChatController), "OnQuickChatButtonClicked")]
    public static bool PrefixOnQuickChatButtonClicked()
    {
        return !Bloqueado;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(ChatController), "OnQuickChatSubmit")]
    public static bool PrefixOnQuickChatSubmit()
    {
        return !Bloqueado;
    }

    [HarmonyPrefix]
    [HarmonyPatch(typeof(ChatController), "SendQuickChat")]
    public static bool PrefixSendQuickChat()
    {
        return !Bloqueado;
    }

    /// <summary>Notas de chat (p. ej. «X votó»): tampoco se muestran al Eco.</summary>
    [HarmonyPrefix]
    [HarmonyPriority(Priority.First)]
    [HarmonyPatch(typeof(ChatController), nameof(ChatController.AddChatNote))]
    public static bool PrefixAddChatNote()
    {
        return !Bloqueado;
    }

    /// <summary>Avisos del propio chat (límite de mensajes, etc.).</summary>
    [HarmonyPrefix]
    [HarmonyPriority(Priority.First)]
    [HarmonyPatch(typeof(ChatController), nameof(ChatController.AddChatWarning))]
    public static bool PrefixAddChatWarning()
    {
        return !Bloqueado;
    }
}

/// <summary>
///     Chat del Eco:
///     · El Eco NO recibe NINGÚN mensaje en su chat: el AddChat se corta con
///       prioridad máxima (antes de los patches de chat de TOU:Mira), así no
///       se crea burbuja, ni sonido, ni aviso emergente. Además el chat se
///       oculta por completo desde <see cref="EcoManager.MantenerChatBloqueadoLocal"/>.
///     · Mensajes del Eco: SOLO su ancla (ni el propio Eco) los lee.
/// </summary>
[HarmonyPatch(typeof(ChatController), nameof(ChatController.AddChat))]
public static class EcoChatFiltroPatch
{
    [HarmonyPrefix]
    [HarmonyPriority(Priority.First)]
    public static bool Prefix()
    {
        // El Eco no procesa ningún mensaje (vanilla, de fantasmas o de TOU:Mira).
        return !EcoManager.EsEcoLocal;
    }

    public static void Postfix(ChatController __instance, PlayerControl sourcePlayer)
    {
        try
        {
            var local = PlayerControl.LocalPlayer;
            if (local == null || local.Data?.Role == null)
                return;

            // El Eco ya no recibe burbujas (el Prefix corta AddChat).
            if (local.Data.Role is EcoRole)
                return;

            if (sourcePlayer?.Data == null)
                return;
            if (MeetingHud.Instance == null)
                return;
            if (sourcePlayer.Data.Role is EcoRole)
            {
                var ancla = EcoManager.AnclaDe(sourcePlayer.PlayerId);
                bool localPuedeLeer = local.PlayerId == sourcePlayer.PlayerId ||
                    (ancla.HasValue && local.PlayerId == ancla.Value);
                if (!localPuedeLeer)
                    QuitarUltimaBurbuja(__instance);
            }
        }
        catch { }
    }

    private static ChatBubble? UltimaBurbuja(ChatController chat)
    {
        try
        {
            // ChatController guarda las burbujas en chatBubblePool; las activas
            // están en el campo público activeChildren del ObjectPoolBehavior.
            var campo = typeof(ChatController).GetField(
                "chatBubblePool",
                System.Reflection.BindingFlags.Instance |
                System.Reflection.BindingFlags.Public |
                System.Reflection.BindingFlags.NonPublic);
            if (campo?.GetValue(chat) is not ObjectPoolBehavior pool)
                return null;
            var lista = pool.activeChildren;
            if (lista == null || lista.Count == 0)
                return null;
            return lista[lista.Count - 1] as ChatBubble;
        }
        catch
        {
            return null;
        }
    }

    private static void QuitarUltimaBurbuja(ChatController chat)
    {
        try
        {
            var ultima = UltimaBurbuja(chat);
            if (ultima != null && ultima.gameObject != null)
                ultima.gameObject.SetActive(false);
        }
        catch { }
    }
}

/// <summary>
///     Los avisos emergentes de chat (ChatNotification: nombre + texto del
///     último mensaje) NUNCA se muestran al Eco, ni los de mensajes normales
///     ni los de fantasmas o del sistema. Como respaldo, cualquier aviso que
///     llegue a activarse se cierra en el siguiente frame.
/// </summary>
[HarmonyPatch(typeof(ChatNotification))]
public static class EcoNotificacionChatPatch
{
    [HarmonyPrefix]
    [HarmonyPriority(Priority.First)]
    [HarmonyPatch(nameof(ChatNotification.SetUp))]
    public static bool PrefixSetUp()
    {
        return !EcoManager.EsEcoLocal;
    }

    [HarmonyPostfix]
    [HarmonyPatch("Update")]
    public static void PostfixUpdate(ChatNotification __instance)
    {
        if (!EcoManager.EsEcoLocal)
            return;

        try
        {
            if (__instance != null && __instance.gameObject.activeSelf)
                __instance.Close();
        }
        catch { }
    }
}

/// <summary>
///     Visión de TRIPULANTE para el Eco (mismo ajuste de la sala): en vez del
///     radio máximo que la fórmula vanilla da a los muertos/fantasmas, el Eco
///     ve con la MISMA luz que tendría un crewmate vivo parado ahí
///     (ShipStatus.CalculateLightRadius con los datos VIVOS del Eco +
///     CrewLightMod, limitado al MaxLightRadius del mapa). Solo afecta al
///     cliente del Eco.
/// </summary>
[HarmonyPatch(typeof(ShipStatus), nameof(ShipStatus.CalculateLightRadius))]
public static class EcoVisionPatch
{
    public static void Postfix(NetworkedPlayerInfo player, ref float __result)
    {
        try
        {
            var eco = player?.Object;
            if (eco == null || !eco.AmOwner)
                return;
            if (eco.Data?.Role is not EcoRole)
                return;
            if (ShipStatus.Instance == null)
                return;

            // MISMA fórmula que un crewmate: el ajuste de la sala
            // (Visión de tripulantes = CrewLightMod) sobre el radio máximo del
            // mapa. Es el patrón exacto que usa TOU Mira para su visión de
            // tripulante, y reemplaza el radio MÁXIMO que la fórmula vanilla da
            // a los muertos/fantasmas (por eso el Eco veía todo el mapa).
            float crew = 1f;
            try
            {
                crew = GameOptionsManager.Instance.currentNormalGameOptions.CrewLightMod;
            }
            catch { }

            __result = ShipStatus.Instance.MaxLightRadius * crew;
        }
        catch { }
    }
}

/// <summary>Color del equipo en la UI para el Eco.</summary>
[HarmonyPatch(typeof(RoleBehaviour), nameof(RoleBehaviour.TeamColor), MethodType.Getter)]
public static class EcoTeamColorPatch
{
    public static bool Prefix(RoleBehaviour __instance, ref Color __result)
    {
        if (__instance is EcoRole)
        {
            __result = EcoRole.EcoColor;
            return false;
        }
        return true;
    }
}
