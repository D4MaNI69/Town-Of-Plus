using MiraAPI.GameOptions;
using MiraAPI.GameOptions.OptionTypes;

namespace TownOfPlus.Options.General;

/// <summary>
///     Ajustes generales de Town Of Plus (visibilidad afterlife).
/// </summary>
public sealed class VisibilidadAfterlifeOptions : AbstractOptionGroup
{
    public override string GroupName => "Ajustes Generales TOP";
    public override uint GroupPriority => 50;

    /// <summary>
    ///     True = Haunter y Spectre de TOU Mira INVISIBLES para tripulantes
    ///     vivos (solo los ven Impostores y Neutrales vivos; los muertos /
    ///     afterlife los ven como siempre). False (default) = comportamiento
    ///     normal de TOU Mira.
    /// </summary>
    public ModdedToggleOption SoloImpsNeutrales { get; } =
        new("Haunter/Spectre solo visibles para Imp y Neutral", false);
}

