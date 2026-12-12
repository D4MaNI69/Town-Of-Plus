using MiraAPI.GameOptions;
using MiraAPI.GameOptions.OptionTypes;

namespace TownOfPlus.Options.General;

/// <summary>
///     Ajustes «MEJORES» de Town Of Plus: mejoras opcionales que cambian
///     reglas del juego sin añadir roles nuevos.
/// </summary>
public sealed class MejoresOptions : AbstractOptionGroup
{
    public override string GroupName => "MEJORES";
    public override uint GroupPriority => 52;

    /// <summary>
    ///     Mejores Reuniones:
    ///     · En la PRIMERA ronda (antes de que ocurra la primera reunión) NADIE
    ///       puede convocar reunión con el botón de emergencia.
    ///     · El botón de Button Barry tampoco funciona en esa primera ronda.
    ///     · Reportar un cuerpo SÍ funciona: es la única forma de convocar la
    ///       primera reunión.
    ///     · En cuanto ocurre esa primera reunión, todos los botones vuelven a
    ///       funcionar con normalidad.
    /// </summary>
    public ModdedToggleOption MejoresReuniones { get; } =
        new("Mejores Reuniones", false);

    /// <summary>
    ///     A) Mejor Sabotaje de Luces:
    ///     Si ON y luces saboteadas: NO impostores ven overlay negro ~70% opacidad,
    ///     con fade de entrada en ~7s al iniciar el sabotaje. Al reparar → normal.
    /// </summary>
    public ModdedToggleOption MejorSabotajeLuces { get; } =
        new("Mejor Sabotaje de Luces", false);

    /// <summary>
    ///     B) Mejor Sabotaje de Reactor:
    ///     Si ON y reactor/lab activo: pantalla de NO impostores tiembla leve (~35%),
    ///     y TODOS (imps incluidos) cambian su velocidad cada 4–7s (-30% o +20%).
    ///     Al terminar → cámara y velocidad normales.
    /// </summary>
    public ModdedToggleOption MejorSabotajeReactor { get; } =
        new("Mejor Sabotaje de Reactor", false);

    /// <summary>
    ///     C) Mejor Sabotaje de O2:
    ///     Si ON y O2 activo: todos -20% velocidad y efecto Drunk (controles invertidos).
    ///     Al reparar O2 → normal.
    /// </summary>
    public ModdedToggleOption MejorSabotajeO2 { get; } =
        new("Mejor Sabotaje de O2", false);
}
