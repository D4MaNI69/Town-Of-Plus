using MiraAPI.GameOptions;
using MiraAPI.GameOptions.OptionTypes;
using TownOfPlus.Roles.Crewmate.CrewmateAfterlife;

namespace TownOfPlus.Options.Crewmate.CrewmateAfterlife;

/// <summary>
///     Opciones del Benefactor (afterlife crew).
/// </summary>
public sealed class BenefactorOptions : AbstractRoleOptionGroup<BenefactorRole>
{
    public override string GroupName => "Benefactor";

    /// <summary>
    ///     Aviso local al tripulante que recibe el modificador. Por defecto NO.
    ///     El parpadeo dorado (#FFD166) siempre se muestra; esta opción solo
    ///     controla la notificación de texto.
    /// </summary>
    public ModdedToggleOption AvisoATripulantes { get; } = new(
        "Se muestra un aviso a Tripulantes", false, "Sí", "No");
}
