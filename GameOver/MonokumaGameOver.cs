using System.Linq;
using MiraAPI.GameEnd;
using MiraAPI.Utilities;
using TMPro;
using TownOfPlus.Modules;
using TownOfPlus.Roles.Neutral.NeutralKilling;
using UnityEngine;

namespace TownOfPlus.GameOver;

/// <summary>
///     Final de partida cuando el Monokuma y su culpable ganan juntos.
/// </summary>
public sealed class MonokumaGameOver : CustomGameOver
{
    public override bool VerifyCondition(PlayerControl playerControl, NetworkedPlayerInfo[] winners)
    {
        return winners is { Length: > 0 };
    }

    public override bool BeforeEndGameSetup(EndGameManager endGameManager)
    {
        // El culpable quedó como Crewmate vanilla: su rol no sabe que ganó
        // con el Monokuma, así que lo añadimos manualmente a los ganadores.
        MonokumaManager.AgregarCulpableAGanadores();
        return true;
    }

    public override void AfterEndGameSetup(EndGameManager endGameManager)
    {
        try
        {
            var color = (Color)MonokumaRole.MonokumaColor;

            if (endGameManager.BackgroundBar != null)
            {
                endGameManager.BackgroundBar.material.SetColor(ShaderID.Color, color);
            }

            var texto = UnityEngine.Object.Instantiate(endGameManager.WinText);
            texto.text = "<size=4>Monokuma</size>";
            texto.color = color;

            var posicion = endGameManager.WinText.transform.localPosition;
            posicion.y = 1.35f;
            texto.transform.position = posicion;
            texto.transform.localScale = Vector3.one;
        }
        catch
        {
            // Nunca romper la pantalla final.
        }
    }
}
