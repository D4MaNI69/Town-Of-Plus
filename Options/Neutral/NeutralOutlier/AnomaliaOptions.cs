using MiraAPI.GameOptions;
using MiraAPI.GameOptions.OptionTypes;
using MiraAPI.Utilities;
using TownOfPlus.Roles.Neutral.NeutralOutlier;

namespace TownOfPlus.Options.Neutral.NeutralOutlier;

/// <summary>
///     Opciones de la Anomalía (neutral outlier).
/// </summary>
public sealed class AnomaliaOptions : AbstractRoleOptionGroup<AnomaliaRole>
{
    public override string GroupName => "Anomalía";

    /// <summary>
    ///     Segundos que espera la Anomalía desde la interacción que la
    ///     desestabiliza hasta mostrar "Has sido alterado" y recibir el rol
    ///     aleatorio (por defecto 5 s, rango 0–10 s).
    /// </summary>
    public ModdedNumberOption SegundosCambioRol { get; } = new(
        "Segundos para cambiar de rol", 5f, 0f, 10f, 1f, MiraNumberSuffixes.Seconds);
}
