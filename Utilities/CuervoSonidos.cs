using UnityEngine;
using Object = UnityEngine.Object;

namespace TownOfPlus.Utilities;

/// <summary>
///     Sonido del Cuervo: Resources/Sound/owl.wav. Se reproduce en 2D y SOLO
///     en los clientes impostores (la comprobación de facción la hace
///     <see cref="Modules.CuervoManager"/> antes de llamar aquí).
/// </summary>
public static class CuervoSonidos
{
    private static AudioClip? _owl;
    private static AudioSource? _fuente;

    public static void ReproducirOwl()
    {
        try
        {
            _owl ??= SonidosTop.CuervoOwl.LoadAsset();
            if (_owl == null)
            {
                return;
            }

            if (_fuente == null)
            {
                var go = new GameObject("CuervoSonidos");
                Object.DontDestroyOnLoad(go);
                _fuente = go.AddComponent<AudioSource>();
                _fuente.playOnAwake = false;
                _fuente.spatialBlend = 0f; // 2D: se oye sin importar la posición
            }

            _fuente.PlayOneShot(_owl, 1f);
        }
        catch
        {
            // Un fallo de audio nunca debe romper la partida.
        }
    }
}
