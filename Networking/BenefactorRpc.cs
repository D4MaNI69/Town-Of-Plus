using System;
using System.Linq;
using MiraAPI.GameOptions;
using MiraAPI.Modifiers;
using MiraAPI.Utilities;
using Reactor.Networking.Attributes;
using Reactor.Networking.Rpc;
using Reactor.Utilities;
using TownOfPlus.Assets;
using TownOfPlus.Modules;
using TownOfPlus.Options.Crewmate.CrewmateAfterlife;
using TownOfUs.Utilities;
using UnityEngine;

namespace TownOfPlus.Networking;

/// <summary>
///     RPCs del Benefactor (afterlife crew).
///     Flujo:
///     1) El cliente del Benefactor detecta una tarea completada con
///        CompleteTaskEvent y pide al HOST entregar la recompensa.
///     2) El HOST valida que el emisor sea un Benefactor muerto, elige un
///        tripulante VIVO aleatorio y un modificador válido de su pool y lo
///        aplica con RpcAddModifier (canal oficial de MiraAPI, sincroniza a
///        todos los clientes).
///     3) El HOST difunde RpcRecompensaEntregada: el BENEFACTOR ve el flash
///        dorado #FFD166 al 60 % como confirmación; el tripulante premiado
///        ve, si la opción está activa, la notificación del modificador.
/// </summary>
public static class BenefactorRpc
{
    /// <summary>Punto de entrada del cliente Benefactor al completar una tarea.</summary>
    public static void SolicitarRecompensa(PlayerControl benefactor)
    {
        try
        {
            if (benefactor?.Data == null)
            {
                return;
            }

            if (AmongUsClient.Instance.AmHost)
            {
                EntregarRecompensa(benefactor);
                return;
            }

            RpcSolicitarRecompensa(benefactor);
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Benefactor] Petición de recompensa no enviada: {ex.Message}");
        }
    }

    /// <summary>Petición cliente → host. Solo el host la procesa.</summary>
    [MethodRpc((uint)TownOfPlusRpcCalls.BenefactorSolicitarRecompensa, LocalHandling = RpcLocalHandling.None)]
    public static void RpcSolicitarRecompensa(PlayerControl sender)
    {
        if (sender == null || !AmongUsClient.Instance.AmHost)
        {
            return;
        }

        EntregarRecompensa(sender);
    }

    /// <summary>
    ///     HOST: valida, elige objetivo y modificador, aplica el modificador y
    ///     difunde el aviso/flash al receptor.
    /// </summary>
    private static void EntregarRecompensa(PlayerControl benefactor)
    {
        try
        {
            if (benefactor?.Data == null ||
                AmongUsClient.Instance.GameState != InnerNet.InnerNetClient.GameStates.Started)
            {
                return;
            }

            // Regla no negociable: solo un Benefactor MUERTO entrega premios.
            if (!BenefactorManager.EsBenefactor(benefactor) || !benefactor.Data.IsDead)
            {
                return;
            }

            if (!BenefactorManager.IntentarElegirRecompensa(out var objetivo, out var tipo) ||
                objetivo == null || tipo == null)
            {
                TownOfPlusPlugin.Instance?.Log.LogInfo(
                    "[Benefactor] Sin tripulantes vivos o sin modificadores válidos: no se entrega nada.");
                return;
            }

            // Canal oficial de MiraAPI: sincroniza el modificador a TODOS los
            // clientes (mecánicas reales, no solo visual).
            objetivo.RpcAddModifier(tipo);
            BenefactorManager.RegistrarEntrega(tipo);

            var aviso = false;
            try
            {
                aviso = OptionGroupSingleton<BenefactorOptions>.Instance.AvisoATripulantes.Value;
            }
            catch
            {
                // Sin opciones: por defecto No.
            }

            TownOfPlusPlugin.Instance?.Log.LogInfo(
                $"[Benefactor] {benefactor.Data.PlayerName} entregó {tipo.Name} a " +
                $"{objetivo.Data?.PlayerName}.");

            // Se envía el nombre COMPLETO del tipo (no el id) para que cada
            // cliente resuelva el modificador en su propio registro y muestre el
            // nombre en SU idioma; si un cliente no lo tiene, cae al texto
            // genérico sin romper nada. También viaja el Benefactor para que el
            // destello dorado lo vea ÉL y no el tripulante premiado.
            RpcRecompensaEntregada(objetivo, benefactor, tipo.FullName ?? tipo.Name, aviso);
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Benefactor] Entrega de recompensa falló: {ex.Message}");
        }
    }

    /// <summary>
    ///     Feedback de recompensa (corre en todos los clientes).
    ///     - El DESTELLO dorado #FFD166 al 60 % de opacidad lo ve el BENEFACTOR
    ///       que completó la tarea (confirmación de que la recompensa salió).
    ///     - La notificación con el modificador la ve SOLO el tripulante
    ///       premiado y solo si la opción "Se muestra un aviso a Tripulantes"
    ///       está activa.
    /// </summary>
    [MethodRpc((uint)TownOfPlusRpcCalls.BenefactorRecompensaEntregada, LocalHandling = RpcLocalHandling.Before)]
    public static void RpcRecompensaEntregada(PlayerControl objetivo, PlayerControl benefactor,
        string tipoModificador, bool aviso)
    {
        try
        {
            // Flash SIEMPRE para el Benefactor: #FFD166 al 60 % de opacidad.
            // CoFlash(color, waitfor, alpha): el tercer parámetro es la opacidad.
            if (benefactor != null && benefactor.Data != null && benefactor.AmOwner)
            {
                Coroutines.Start(MiscUtils.CoFlash(
                    new Color32(0xFF, 0xD1, 0x66, 255), 0.6f, 0.6f));
            }

            if (objetivo == null || objetivo.Data == null || !objetivo.AmOwner || !aviso)
            {
                return;
            }

            var nombre = "un modificador";
            try
            {
                var tipo = ModifierManager.Modifiers
                    .FirstOrDefault(x => x.GetType().FullName == tipoModificador)
                    ?.GetType();

                if (tipo != null)
                {
                    nombre = BenefactorManager.NombreModifier(tipo);
                }
            }
            catch
            {
                // Sin nombre se usa el texto genérico.
            }

            Helpers.CreateAndShowNotification(
                $"<b>¡El Benefactor te ha otorgado un modificador!</b>\n{nombre}",
                Color.white, new Vector3(0f, 1f, -20f),
                spr: TownofplusAssets.BenefactorIcon.LoadAsset());
        }
        catch (Exception ex)
        {
            TownOfPlusPlugin.Instance?.Log.LogWarning(
                $"[Benefactor] Aviso de recompensa falló: {ex.Message}");
        }
    }
}
