using MiraAPI.GameOptions;
using MiraAPI.GameOptions.OptionTypes;
using MiraAPI.Utilities;
using TownOfPlus.Roles.Neutral.NeutralKilling;
using UnityEngine;

namespace TownOfPlus.Options.Neutral.NeutralKilling;

/// <summary>
///     Opciones del Monokuma (neutral killing):
///     cooldown de Culpar, tiempo extra de discusión, pistas de rol y
///     permiso para actuar en la primera ronda.
/// </summary>
public sealed class MonokumaOptions : AbstractRoleOptionGroup<MonokumaRole>
{
    public override string GroupName => "Monokuma";
    public override Color GroupColor => MonokumaRole.MonokumaColor;

    /// <summary>Cooldown de Culpar (por defecto 25 s, rango 20–50).</summary>
    public ModdedNumberOption CooldownCulpar { get; } = new(
        "Cooldown de Culpar", 25f, 20f, 50f, 2.5f, MiraNumberSuffixes.Seconds);

    /// <summary>
    ///     Tiempo extra de discusión cuando el lobby no tiene tiempo de
    ///     discusión configurado (por defecto 15 s, rango 15–50).
    /// </summary>
    public ModdedNumberOption TiempoExtraDiscusion { get; } = new(
        "Tiempo extra de discusión", 15f, 15f, 50f, 1f, MiraNumberSuffixes.Seconds);

    /// <summary>¿El mensaje de la reunión muestra el rol anterior del culpable?</summary>
    public ModdedToggleOption PistasMuestraRol { get; } = new("Pistas Muestra Rol", true);

    /// <summary>¿El Monokuma puede usar Culpar en la primera ronda?</summary>
    public ModdedToggleOption PuedeActuarPrimeraRonda { get; } = new("Puede actuar en primera ronda", true);
}
