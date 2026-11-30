using MiraAPI.GameEnd;
using MiraAPI.Modifiers.Types;
using TownOfPlus.GameOver;
using TownOfUs.Utilities;

namespace TownOfPlus.Modifiers.Neutral;

/// <summary>
///     Co-ganador del Monokuma: marca al culpable para que aparezca en la
///     pantalla final JUNTO al Monokuma.
///     <para>· Se añade SOLO cuando el Monokuma usa Culpar (nunca se reparte
///     al azar: cantidad y probabilidad 0).</para>
///     <para>· <see cref="DidWin"/> sigue el patrón de TOU Mira para aliados
///     (Lover / Survivor / Hada): MiraAPI evalúa los <see cref="GameModifier"/>
///     de cada jugador en el GameOver y añade a los ganadores de
///     <c>EndGameResult.CachedWinners</c>, sin depender del rol vanilla
///     (Crewmate) que tiene el culpable.</para>
///     <para>· Oculto en la UI y en freeplay.</para>
/// </summary>
public sealed class CulpableMonokumaModifier : GameModifier
{
    public override string ModifierName => "Culpable del Monokuma";

    /// <summary>No se muestra en el HUD: es solo un marcador de co-victoria.</summary>
    public override bool HideOnUi => true;

    /// <summary>Nunca aparece en freeplay ni en el sorteo de modificadores.</summary>
    public override bool ShowInFreeplay => false;

    public override bool Unique => true;

    /// <summary>Jamás se reparte en el sorteo inicial de modificadores.</summary>
    public override int GetAssignmentChance() => 0;

    /// <summary>Jamás se reparte en el sorteo inicial de modificadores.</summary>
    public override int GetAmountPerGame() => 0;

    /// <summary>No es válido para el reparto aleatorio en ningún rol.</summary>
    public override bool IsModifierValidOn(RoleBehaviour role) => false;

    /// <summary>
    ///     Prioridad alta: en el GameOver del dúo debe decidir antes que otros
    ///     modificadores del culpable.
    /// </summary>
    public override int Priority() => 100;

    public override bool? DidWin(GameOverReason reason)
    {
        if (reason != CustomGameOver.GameOverReason<MonokumaGameOver>())
        {
            return null;
        }

        // Solo gana si sigue vivo: el dúo solo puede vencer con ambos vivos.
        return Player != null && !Player.HasDied();
    }
}
