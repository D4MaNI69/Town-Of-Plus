using MiraAPI.GameOptions;
using MiraAPI.GameOptions.OptionTypes;
using MiraAPI.Utilities;
using TownOfPlus.Roles.Impostor.ImpostorSupport;
using UnityEngine;

namespace TownOfPlus.Options.Impostor.ImpostorSupport;

public sealed class CuervoOptions : AbstractRoleOptionGroup<CuervoRole>
{
    public override string GroupName => "Cuervo";
    public override Color GroupColor => CuervoRole.CuervoColor;

    /// <summary>Cooldown del botón Acecho entre usos (25–60 s).</summary>
    public ModdedNumberOption CooldownAcecho { get; } = new(
        "Cooldown de Acecho", 40f, 25f, 60f, 5f, MiraNumberSuffixes.Seconds);

    /// <summary>Duración de las flechas de Acecho (5–20 s).</summary>
    public ModdedNumberOption DuracionAcecho { get; } = new(
        "Tiempo de Acecho", 10f, 5f, 20f, 1f, MiraNumberSuffixes.Seconds);

    /// <summary>
    ///     Si está activo, cada impostor (vivo o muerto) ve una flecha hacia el
    ///     Cuervo en el momento en que este asesina. Por defecto NO.
    /// </summary>
    public ModdedToggleOption ImpostoresVenCuervo { get; } = new(
        "Los impostores saben dónde está el Cuervo", false, "Sí", "No");
}
