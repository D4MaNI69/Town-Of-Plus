using System;
using System.Collections.Generic;
using System.Linq;
using MiraAPI.Modifiers;
using MiraAPI.Roles;
using TownOfPlus.Roles.Crewmate.CrewmateAfterlife;
using TownOfUs.Modifiers;
using TownOfUs.Utilities;
using UnityEngine;

namespace TownOfPlus.Modules;

/// <summary>
///     Lógica del Benefactor (afterlife crew):
///     - Pool cerrado de modificadores permitidos (TOU Mira + Divani) que
///       estén HABILITADOS en la sala (cantidad de lobby ≥ 1).
///     - Elige un tripulante VIVO aleatorio (nunca neutral ni impostor) y un
///       modificador aleatorio válido para él.
///     - Nunca entrega un modificador que el objetivo ya tenga.
///     - Lleva un registro GLOBAL por partida de modificadores ya entregados:
///       los únicos (cantidad 1) solo pueden entregarse una vez; los que
///       permiten varias copias (cantidad > 1) hasta esa cantidad.
///     - El host es la autoridad: el cliente Benefactor solo pide la entrega
///       al completar una tarea.
///
///     La detección de tareas se hace con CompleteTaskEvent de MiraAPI, el
///     mismo evento que usa Clockstopper de Divani (sin dependencia dura).
/// </summary>
public static class BenefactorManager
{
    /// <summary>Color del Benefactor — #FFD166.</summary>
    public static readonly Color32 ColorBenefactor = new(0xFF, 0xD1, 0x66, 255);

    /// <summary>Modificadores de TOU Mira permitidos para el Benefactor.</summary>
    private static readonly HashSet<string> NombresTou = new(StringComparer.Ordinal)
    {
        "BaitModifier",
        "AftermathModifier",
        "FrostyModifier",
        "NoisemakerModifier",
        "TorchModifier",
        "DiseasedModifier",
        "CelebrityModifier",
        "FlashModifier",
        "ButtonBarryModifier",
        "TiebreakerModifier",
        "MiniModifier",
        "SleuthModifier",
        "SixthSenseModifier",
        "SpyModifier",
    };

    /// <summary>Modificadores de Divani permitidos (solo si Divani está cargado).</summary>
    private static readonly HashSet<string> NombresDivani = new(StringComparer.Ordinal)
    {
        "SkilledModifier",
        "StrongModifier",
        "MementoModifier",
        "BloodyModifier",
        "BearTrapModifier",
        "ArmoredModifier",
    };

    /// <summary>Veces que el Benefactor ya entregó cada modificador en esta partida.</summary>
    private static readonly Dictionary<Type, int> Entregados = new();

    /// <summary>Tareas locales ya premiadas (evita dobles disparos del evento).</summary>
    private static readonly HashSet<uint> TareasLocalesPremiadas = new();

    private static GameManager? _juegoActual;

    /// <summary>Reinicia el estado al empezar/terminar una partida.</summary>
    public static void ReiniciarPartida()
    {
        Entregados.Clear();
        TareasLocalesPremiadas.Clear();
        _juegoActual = null;
    }

    /// <summary>
    ///     Detecta el cambio de partida aunque no llegue el evento de inicio
    ///     (por ejemplo, al entrar directo a una partida ya empezada).
    /// </summary>
    public static void AsegurarPartida()
    {
        try
        {
            var actual = GameManager.Instance;
            if (!ReferenceEquals(_juegoActual, actual))
            {
                _juegoActual = actual;
                Entregados.Clear();
                TareasLocalesPremiadas.Clear();
            }
        }
        catch
        {
            // Sin GameManager no se puede reiniciar: no romper la partida.
        }
    }

    /// <summary>¿Este jugador es el Benefactor AHORA (rol actual)?</summary>
    public static bool EsBenefactor(PlayerControl? jugador)
    {
        if (jugador?.Data == null)
        {
            return false;
        }

        try
        {
            return jugador.Data.Role is BenefactorRole;
        }
        catch
        {
            return false;
        }
    }

    /// <summary>Limpia el registro de tareas locales al empezar a ser Benefactor.</summary>
    public static void ReiniciarTareasLocales()
    {
        TareasLocalesPremiadas.Clear();
    }

    /// <summary>
    ///     Registra una tarea local completada. Devuelve false si ya estaba
    ///     registrada (el evento se disparó dos veces).
    /// </summary>
    public static bool RegistrarTareaLocal(uint tareaId)
    {
        AsegurarPartida();
        return TareasLocalesPremiadas.Add(tareaId);
    }

    /// <summary>Olvida las tareas locales si el jugador deja de ser Benefactor.</summary>
    public static void OlvidarTareasLocales(byte playerId)
    {
        try
        {
            if (PlayerControl.LocalPlayer != null &&
                PlayerControl.LocalPlayer.PlayerId == playerId)
            {
                TareasLocalesPremiadas.Clear();
            }
        }
        catch
        {
            // Sin jugador local no hay nada que limpiar.
        }
    }

    /// <summary>¿El modificador pertenece al pool cerrado permitido?</summary>
    private static bool EsDelPool(Type tipo)
    {
        var ns = tipo.Namespace ?? string.Empty;

        // Divani: solo si el addon está cargado (sus tipos solo existen entonces).
        if (ns.StartsWith("DivaniMods.Modifiers.Game.", StringComparison.Ordinal))
        {
            return NombresDivani.Contains(tipo.Name);
        }

        // TOU Mira.
        if (ns.StartsWith("TownOfUs.Modifiers.Game.", StringComparison.Ordinal))
        {
            return NombresTou.Contains(tipo.Name);
        }

        return false;
    }

    /// <summary>
    ///     Modificadores del pool que se pueden entregar AHORA a este jugador:
    ///     habilitados (cantidad ≥ 1), válidos para su rol, no repetidos por
    ///     encima de su cantidad de lobby y que el jugador no tenga ya.
    /// </summary>
    private static List<Type> ModifiersValidosPara(PlayerControl objetivo)
    {
        var validos = new List<Type>();
        var rol = objetivo.Data?.Role;
        if (rol == null)
        {
            return validos;
        }

        foreach (var modificador in ModifierManager.Modifiers)
        {
            if (modificador is not TouBaseGameModifier tou)
            {
                continue;
            }

            var tipo = tou.GetType();
            if (!EsDelPool(tipo))
            {
                continue;
            }

            try
            {
                // Mismas condiciones que usa MiraAPI para asignar un
                // modificador en la partida: cantidad > 0 Y probabilidad > 0.
                // Algunos modificadores de TOU (Bait, Celebrity, Button Barry,
                // Tiebreaker) tienen la cantidad fija en 1 y su único
                // interruptor de lobby es la probabilidad; exigir las dos cosas
                // evita entregar modificadores que el host desactivó.
                var cantidad = tou.GetAmountPerGame();
                if (cantidad <= 0 || tou.GetAssignmentChance() <= 0)
                {
                    continue;
                }

                // Fuera de los modos donde MiraAPI no los asigna (Hide and Seek).
                if (!tou.CanSpawnOnCurrentMode())
                {
                    continue;
                }

                // Roles custom que prohíben modificadores (p. ej. algunas
                // transformaciones) no deben recibirlos ni por el Benefactor.
                if (rol is ICustomRole rolCustom && !rolCustom.IsModifierApplicable(tou))
                {
                    continue;
                }

                var yaEntregados = Entregados.TryGetValue(tipo, out var n) ? n : 0;
                if (yaEntregados >= cantidad)
                {
                    continue;
                }

                if (objetivo.HasModifier(tipo))
                {
                    continue;
                }

                if (!tou.IsModifierValidOn(rol))
                {
                    continue;
                }
            }
            catch
            {
                // Modificador sin opciones/registro válido: fuera del pool.
                continue;
            }

            validos.Add(tipo);
        }

        return validos;
    }

    /// <summary>
    ///     Elige un tripulante VIVO aleatorio que pueda recibir al menos un
    ///     modificador y, para él, un modificador aleatorio. Devuelve false si
    ///     no hay ningún tripulante vivo o ningún modificador disponible.
    /// </summary>
    public static bool IntentarElegirRecompensa(out PlayerControl? objetivo, out Type? tipo)
    {
        objetivo = null;
        tipo = null;
        AsegurarPartida();

        List<PlayerControl> vivos;
        try
        {
            vivos = PlayerControl.AllPlayerControls.ToArray()
                .Where(x => x != null &&
                            x.Data != null &&
                            !x.Data.Disconnected &&
                            !x.Data.IsDead &&
                            x.Data.Role != null &&
                            x.IsCrewmate())
                .ToList();
        }
        catch
        {
            return false;
        }

        if (vivos.Count == 0)
        {
            return false;
        }

        // Barajado aleatorio de tripulantes vivos.
        for (var i = vivos.Count - 1; i > 0; i--)
        {
            var j = UnityEngine.Random.Range(0, i + 1);
            (vivos[i], vivos[j]) = (vivos[j], vivos[i]);
        }

        foreach (var jugador in vivos)
        {
            var opciones = ModifiersValidosPara(jugador);
            if (opciones.Count == 0)
            {
                continue;
            }

            objetivo = jugador;
            tipo = opciones[UnityEngine.Random.Range(0, opciones.Count)];
            return true;
        }

        return false;
    }

    /// <summary>
    ///     Registra una entrega REAL (después de que RpcAddModifier se envió
    ///     con éxito) para respetar la unicidad global de la partida.
    /// </summary>
    public static void RegistrarEntrega(Type tipo)
    {
        AsegurarPartida();
        Entregados[tipo] = (Entregados.TryGetValue(tipo, out var n) ? n : 0) + 1;
    }

    /// <summary>Nombre localizado del modificador (para el aviso al receptor).</summary>
    public static string NombreModifier(Type tipo)
    {
        try
        {
            var instancia = ModifierManager.Modifiers.FirstOrDefault(x => x.GetType() == tipo);
            var nombre = instancia?.ModifierName;
            return string.IsNullOrWhiteSpace(nombre) ? tipo.Name : nombre;
        }
        catch
        {
            return tipo.Name;
        }
    }
}
