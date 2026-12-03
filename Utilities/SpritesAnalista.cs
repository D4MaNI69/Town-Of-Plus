using System;
using MiraAPI.Utilities.Assets;
using UnityEngine;

namespace TownOfPlus.Utilities;

/// <summary>
///     Sprites del Analista (color azul #089BDC): ícono de rol, botón
///     <b>Indagar</b> de reunión y el PNG que cubre SOLO el nombre del jugador
///     indagado para dibujar encima su código de 10 caracteres.
///     Cada sprite se puede reemplazar por un PNG incrustado
///     (Resources/Icons/Analista.png, Resources/Buttons/Indagar.png,
///     Resources/code_overlay.png) o por el PNG del jugador en
///     plugins/TownOfPlus/Sprites; si no hay ninguno se usa el dibujo procedural.
/// </summary>
public static class SpritesAnalista
{
    /// <summary>Color azul del Analista (#089BDC).</summary>
    public static readonly Color32 AzulAnalista = new(8, 155, 220, 255);

    private static readonly Color32 Blanco = new(255, 255, 255, 255);
    private static readonly Color32 FondoOverlay = new(244, 251, 255, 255);

    private static Sprite? _icono;
    private static Sprite? _boton;
    private static Sprite? _overlay;

    /// <summary>Ícono del rol (Resources/Icons/Analista.png).</summary>
    public static readonly LoadableAsset<Sprite> IconoRolAsset =
        new SpritePersonalizable("Analista", "TownOfPlus.Resources.Icons.Analista.png", 200f, IconoRol);

    /// <summary>Botón Indagar de reunión (Resources/Buttons/Indagar.png).</summary>
    public static readonly LoadableAsset<Sprite> BotonIndagarAsset =
        new SpritePersonalizable("Indagar", "TownOfPlus.Resources.Buttons.Indagar.png", 100f, BotonIndagar);

    /// <summary>
    ///     PNG que cubre únicamente el nombre del jugador indagado
    ///     (Resources/code_overlay.png). El código se dibuja encima en negro.
    /// </summary>
    public static readonly LoadableAsset<Sprite> CodeOverlayAsset =
        new SpritePersonalizable("code_overlay", "TownOfPlus.Resources.code_overlay.png", 100f, CodeOverlay);

    public static Sprite IconoRol()
    {
        if (_icono != null)
        {
            return _icono;
        }

        var tex = Dibujar(256, 256, (px, w, h) =>
        {
            // Círculo del rol.
            Circulo(px, w, h, 0.50f, 0.50f, 0.44f, 0.032f, AzulAnalista);

            // Lente de la lupa.
            Circulo(px, w, h, 0.42f, 0.58f, 0.18f, 0.032f, AzulAnalista);

            // Mango de la lupa.
            Linea(px, w, h, new Vector2(0.55f, 0.45f), new Vector2(0.74f, 0.26f), 0.050f, AzulAnalista);

            // Código dentro de la lente (tres líneas).
            Linea(px, w, h, new Vector2(0.34f, 0.54f), new Vector2(0.50f, 0.54f), 0.018f, Blanco);
            Linea(px, w, h, new Vector2(0.34f, 0.59f), new Vector2(0.48f, 0.59f), 0.018f, Blanco);
            Linea(px, w, h, new Vector2(0.34f, 0.64f), new Vector2(0.46f, 0.64f), 0.018f, Blanco);
        });

        _icono = A(tex, 200f);
        return _icono;
    }

    public static Sprite BotonIndagar()
    {
        if (_boton != null)
        {
            return _boton;
        }

        var tex = Dibujar(128, 128, (px, w, h) =>
        {
            Circulo(px, w, h, 0.42f, 0.58f, 0.24f, 0.060f, AzulAnalista);
            Linea(px, w, h, new Vector2(0.58f, 0.42f), new Vector2(0.82f, 0.18f), 0.090f, AzulAnalista);
            Linea(px, w, h, new Vector2(0.31f, 0.53f), new Vector2(0.53f, 0.53f), 0.032f, Blanco);
            Linea(px, w, h, new Vector2(0.31f, 0.60f), new Vector2(0.49f, 0.60f), 0.032f, Blanco);
            Linea(px, w, h, new Vector2(0.31f, 0.67f), new Vector2(0.45f, 0.67f), 0.032f, Blanco);
        });

        _boton = A(tex, 100f);
        return _boton;
    }

    public static Sprite CodeOverlay()
    {
        if (_overlay != null)
        {
            return _overlay;
        }

        const int ancho = 512;
        const int alto = 128;

        var tex = Dibujar(ancho, alto, (px, w, h) =>
        {
            // Fondo claro que tapa el nombre.
            for (var y = 8; y < h - 8; y++)
            {
                for (var x = 8; x < w - 8; x++)
                {
                    px[(y * w) + x] = FondoOverlay;
                }
            }

            // Borde azul del rol.
            Linea(px, w, h, new Vector2(0.02f, 0.08f), new Vector2(0.98f, 0.08f), 0.030f, AzulAnalista);
            Linea(px, w, h, new Vector2(0.02f, 0.92f), new Vector2(0.98f, 0.92f), 0.030f, AzulAnalista);
            Linea(px, w, h, new Vector2(0.02f, 0.08f), new Vector2(0.02f, 0.92f), 0.030f, AzulAnalista);
            Linea(px, w, h, new Vector2(0.98f, 0.08f), new Vector2(0.98f, 0.92f), 0.030f, AzulAnalista);
        });

        _overlay = A(tex, 100f);
        return _overlay;
    }

    private static Texture2D Dibujar(int ancho, int alto, Action<Color32[], int, int> dibujo)
    {
        var tex = new Texture2D(ancho, alto, TextureFormat.RGBA32, false);
        var px = new Color32[ancho * alto];
        for (var i = 0; i < px.Length; i++)
        {
            px[i] = new Color32(0, 0, 0, 0);
        }

        dibujo(px, ancho, alto);
        tex.SetPixels32(px);
        tex.Apply();
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.hideFlags = HideFlags.HideAndDontSave;
        return tex;
    }

    private static Sprite A(Texture2D tex, float ppu) =>
        Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height), new Vector2(0.5f, 0.5f), ppu);

    private static void Pintar(Color32[] px, int w, int h, float x, float y, float grosor, Color32 color)
    {
        var r = Mathf.Max(1f, grosor * Mathf.Min(w, h) * 0.5f);
        var cx = x * w;
        var cy = y * h;
        var x0 = Mathf.Max(0, Mathf.FloorToInt(cx - r));
        var x1 = Mathf.Min(w - 1, Mathf.CeilToInt(cx + r));
        var y0 = Mathf.Max(0, Mathf.FloorToInt(cy - r));
        var y1 = Mathf.Min(h - 1, Mathf.CeilToInt(cy + r));
        var rr = r * r;
        for (var yy = y0; yy <= y1; yy++)
        {
            for (var xx = x0; xx <= x1; xx++)
            {
                var dx = xx - cx;
                var dy = yy - cy;
                if ((dx * dx) + (dy * dy) <= rr)
                {
                    px[(yy * w) + xx] = color;
                }
            }
        }
    }

    private static void Linea(Color32[] px, int w, int h, Vector2 a, Vector2 b, float grosor, Color32 color)
    {
        var pasos = Mathf.Max(2, Mathf.CeilToInt(Vector2.Distance(a, b) * Mathf.Max(w, h) * 2f));
        for (var i = 0; i <= pasos; i++)
        {
            var t = i / (float)pasos;
            Pintar(px, w, h, Mathf.Lerp(a.x, b.x, t), Mathf.Lerp(a.y, b.y, t), grosor, color);
        }
    }

    private static void Circulo(Color32[] px, int w, int h, float cx, float cy, float radio, float grosor, Color32 color)
    {
        var pasos = Mathf.Max(32, Mathf.CeilToInt(2f * Mathf.PI * radio * Mathf.Max(w, h) * 2f));
        for (var i = 0; i < pasos; i++)
        {
            var ang = i * Mathf.PI * 2f / pasos;
            Pintar(px, w, h, cx + (Mathf.Cos(ang) * radio), cy + (Mathf.Sin(ang) * radio), grosor, color);
        }
    }
}
