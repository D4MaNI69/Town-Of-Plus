using MiraAPI.GameOptions;
using MiraAPI.GameOptions.OptionTypes;
using MiraAPI.Utilities;
using TownOfPlus.Roles.Impostor.ImpostorKilling;
using UnityEngine;

namespace TownOfPlus.Options.Impostor.ImpostorKilling;

/// <summary>Ajustes del Residuo (impostor killing).</summary>
public sealed class ResiduoOptions : AbstractOptionGroup<ResiduoRole>
{
    public override string GroupName => "Residuo";
    public override Color GroupColor => ResiduoRole.ResiduoColor;

    /// <summary>Cooldown de Dejar Cuerpo. Empieza al terminar el limo.</summary>
    public ModdedNumberOption CooldownDejarCuerpo { get; } = new(
        "Cooldown Dejar Cuerpo", 30f, 15f, 50f, 2.5f, MiraNumberSuffixes.Seconds);

    /// <summary>Cuánto dura el limo antes de explotar.</summary>
    public ModdedNumberOption TiempoSlime { get; } = new(
        "Tiempo de slime", 15f, 5f, 25f, 1f, MiraNumberSuffixes.Seconds);
}
