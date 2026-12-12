using System.Collections.Generic;
using System.Linq;
using MiraAPI.GameOptions;
using TownOfPlus.Options.Crewmate.CrewmateAfterlife;
using TownOfPlus.Roles.Crewmate.CrewmateAfterlife;
using UnityEngine;

namespace TownOfPlus.Modules;

public static class CerrajeroManager
{
    private static PlayerControl? _jugadorLocal;

    public static void Reiniciar(PlayerControl player)
    {
        _jugadorLocal = player;
    }

    public static void Salir(PlayerControl player)
    {
        if (player == _jugadorLocal)
        {
            _jugadorLocal = null;
        }
    }

    public static bool EsCerrajeroLocal
    {
        get
        {
            var local = PlayerControl.LocalPlayer;
            return local != null && local.Data != null && local.Data.Role is CerrajeroRole;
        }
    }

    public static void Actualizar()
    {
    }

    /// <summary>
    ///     Busca la PUERTA MÁS CERCANA al Cerrajero dentro del radio del rol.
    ///     Comportamiento POR PUERTA (nada de salas enteras):
    ///     - filtroAbiertas == false → busca puertas CERRADAS (botón Abrir).
    ///     - filtroAbiertas == true → busca puertas ABIERTAS (botón Cerrar).
    ///     - filtroAbiertas == null → cualquier puerta en rango.
    /// </summary>
    public static OpenableDoor? ObtenerPuertaCercana(bool? filtroAbiertas)
    {
        if (_jugadorLocal == null || ShipStatus.Instance == null)
        {
            return null;
        }

        var pos = _jugadorLocal.GetTruePosition();
        var radio = OptionGroupSingleton<CerrajeroOptions>.Instance.SearchRadius.Value;

        OpenableDoor? mejor = null;
        var mejorDist = float.MaxValue;

        foreach (var door in ShipStatus.Instance.AllDoors)
        {
            if (door == null)
            {
                continue;
            }

            if (filtroAbiertas.HasValue && door.IsOpen != filtroAbiertas.Value)
            {
                continue;
            }

            var dist = Vector2.Distance(pos, door.transform.position);
            if (dist <= radio && dist < mejorDist)
            {
                mejorDist = dist;
                mejor = door;
            }
        }

        return mejor;
    }

    /// <summary>
    ///     Obtiene el ÍNDICE de la puerta en ShipStatus.AllDoors. Es la clave
    ///     de red del Cerrajero: en Skeld el <c>Id</c> de las puertas
    ///     automáticas no es fiable (varias comparten el mismo valor y el
    ///     sistema vanilla ni siquiera lo usa), mientras que el orden de
    ///     AllDoors sí es idéntico en todos los clientes del mismo mapa.
    /// </summary>
    public static bool TryIndicePuerta(OpenableDoor? puerta, out byte indice)
    {
        indice = 0;

        var ship = ShipStatus.Instance;
        if (puerta == null || ship == null || ship.AllDoors == null)
        {
            return false;
        }

        var idx = System.Array.IndexOf(ship.AllDoors, puerta);
        if (idx < 0 || idx > byte.MaxValue)
        {
            return false;
        }

        indice = (byte)idx;
        return true;
    }

    /// <summary>
    ///     Localiza una puerta por su índice en ShipStatus.AllDoors (la misma
    ///     clave de red que envía el Cerrajero).
    /// </summary>
    public static OpenableDoor? PuertaPorIndice(byte indice)
    {
        var ship = ShipStatus.Instance;
        if (ship == null || ship.AllDoors == null || indice >= ship.AllDoors.Length)
        {
            return null;
        }

        return ship.AllDoors[indice];
    }
}
