using HarmonyLib;
using MiraAPI.Events;
using MiraAPI.Events.Vanilla.Meeting;
using MiraAPI.Events.Vanilla.Player;
using TownOfPlus.Modules;
using TownOfPlus.Roles.Neutral.NeutralKilling;
using UnityEngine;

namespace TownOfPlus.Patches;

/// <summary>
///     Eventos del Monokuma:
///     - StartMeetingEvent: aplica el tiempo extra de discusión y prepara la
///       reunión especial (mensaje individual a cada jugador vivo).
///     - VotingComplete (pre-resultado, dentro de la reunión): arranca la
///       secuencia ROTO en cuanto TODOS han votado, sin esperar al cierre.
///     - EjectionEvent: registra si expulsaron al Monokuma o al culpable.
///     - PlayerDeathEvent: resuelve las muertes en ronda y comprueba la
///       victoria automática del dúo.
/// </summary>
public static class MonokumaPatches
{
    [RegisterEvent]
    public static void AlEmpezarReunion(StartMeetingEvent @event)
    {
        try
        {
            MonokumaManager.AsegurarPartida();
            MonokumaManager.AplicarTiempoExtra(@event.MeetingHud);
            MonokumaManager.PrepararReunionEspecial();
        }
        catch
        {
            // Nunca romper una reunión.
        }
    }

    [RegisterEvent]
    public static void AlExpulsar(EjectionEvent @event)
    {
        try
        {
            MonokumaManager.RegistrarExpulsion(@event.ExileController);
        }
        catch
        {
            // Nunca romper la expulsión.
        }
    }

    [RegisterEvent]
    public static void AlMorirJugador(PlayerDeathEvent @event)
    {
        try
        {
            var jugador = @event.Player;
            if (jugador?.Data == null)
            {
                return;
            }

            if (MonokumaManager.EsMonokuma(jugador))
            {
                MonokumaManager.AlMorirMonokuma(jugador);
            }
            else if (MonokumaManager.EsCulpable(jugador))
            {
                MonokumaManager.AlMorirCulpable(jugador);
            }

            MonokumaManager.ComprobarAutoWin();
        }
        catch
        {
            // Nunca romper una muerte.
        }
    }
}

/// <summary>
///     Guarda el resultado exacto de la votación (incluido el salto/empate)
///     antes de que empiece la animación de expulsión y lanza el ROTO en ese
///     mismo instante (pre-resultado, dentro de la reunión). Así el ROTO sabe
///     si expulsaron al Monokuma, al culpable o a un tercero.
/// </summary>
[HarmonyPatch(typeof(MeetingHud), "VotingComplete")]
public static class MonokumaVotoPatch
{
    public static void Postfix(NetworkedPlayerInfo exiled)
    {
        try
        {
            MonokumaManager.RegistrarVoto(exiled);

            // Todos han votado (o venció el tiempo): la votación está completa.
            // El ROTO arranca ya, sin esperar al cierre de la reunión.
            MonokumaManager.IniciarSecuenciaRoto();
        }
        catch
        {
            // Nunca romper el cierre de votación.
        }
    }
}

/// <summary>
///     Solo el Monokuma y su culpable ven los nombres del dúo en #D93882.
///     También revisa periódicamente la victoria automática del dúo.
/// </summary>
[HarmonyPatch(typeof(HudManager), nameof(HudManager.Update))]
public static class MonokumaNombresPatch
{
    public static void Postfix()
    {
        try
        {
            MonokumaManager.ChequeoAutoWinPeriodico();

            var local = PlayerControl.LocalPlayer;
            if (local?.Data == null || local.Data.IsDead)
            {
                return;
            }

            var soyMonokuma = local.Data.Role is MonokumaRole;
            var soyCulpable = MonokumaManager.EsCulpable(local);
            if (!soyMonokuma && !soyCulpable)
            {
                return;
            }

            var color = (Color)MonokumaRole.MonokumaColor;

            if (MeetingHud.Instance != null)
            {
                foreach (var area in MeetingHud.Instance.playerStates)
                {
                    if (area?.NameText == null)
                    {
                        continue;
                    }

                    var jugador = MonokumaManager.JugadorPorId(area.PlayerId);
                    if (MonokumaManager.EsMonokuma(jugador) || MonokumaManager.EsCulpable(jugador))
                    {
                        area.NameText.color = color;
                    }
                }

                return;
            }

            for (var i = 0; i < PlayerControl.AllPlayerControls.Count; i++)
            {
                var jugador = PlayerControl.AllPlayerControls[i];
                if (jugador?.cosmetics?.nameText == null)
                {
                    continue;
                }

                if (MonokumaManager.EsMonokuma(jugador) || MonokumaManager.EsCulpable(jugador))
                {
                    jugador.cosmetics.nameText.color = color;
                }
            }
        }
        catch
        {
            // Nunca romper el HUD.
        }
    }
}
