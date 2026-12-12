using MiraAPI.GameOptions;
using TownOfPlus.Options.General;

namespace TownOfPlus.Modules;

/// <summary>
///     Estado compartido de «MEJORES → Mejores Reuniones».
///
///     La PRIMERA ronda de una partida es el tramo que va desde que termina la
///     intro hasta que ocurre la primera reunión. Mientras ese tramo siga
///     abierto:
///       · El botón de emergencia no se puede usar.
///       · El botón de Button Barry no se puede usar.
///       · Reportar un cuerpo SÍ funciona (es la única forma de cerrar la
///         primera ronda).
///
///     En cuanto la primera reunión empieza, el bloqueo se apaga para siempre
///     durante esa partida: todas las reuniones posteriores se convocan con
///     normalidad.
/// </summary>
public static class MejoresReunionesManager
{
    private static bool _primeraReunionOcurrida;

    /// <summary>¿Está activada la opción «Mejores Reuniones»?</summary>
    public static bool AjusteActivo
    {
        get
        {
            try
            {
                return OptionGroupSingleton<MejoresOptions>.Instance.MejoresReuniones.Value;
            }
            catch
            {
                return false;
            }
        }
    }

    /// <summary>¿La primera reunión de la partida ya ocurrió?</summary>
    public static bool PrimeraReunionOcurrida => _primeraReunionOcurrida;

    /// <summary>
    ///     True si hay que impedir convocar reuniones SIN reportar un cuerpo
    ///     (botón de emergencia, Button Barry, atajos de anfitrión...).
    /// </summary>
    public static bool DebeBloquearReuniones => AjusteActivo && !_primeraReunionOcurrida;

    /// <summary>Nueva partida: vuelve a bloquear la primera ronda.</summary>
    public static void ReiniciarPartida()
    {
        _primeraReunionOcurrida = false;
    }

    /// <summary>
    ///     Primera reunión detectada: se desbloquean los botones para el resto
    ///     de la partida.
    /// </summary>
    public static void MarcarPrimeraReunion()
    {
        _primeraReunionOcurrida = true;
    }
}
