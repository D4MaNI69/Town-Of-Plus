using System;
using MiraAPI.Utilities.Assets;
using UnityEngine;

namespace TownOfPlus.Utilities;

/// <summary>
///     Sprites del Benefactor (color dorado #FFD166): icono del rol.
///     Se puede reemplazar por un PNG incrustado
///     (Resources/Icons/Benefactor.png) o por el PNG del jugador en
///     plugins/TownOfPlus/Sprites; si no hay ninguno se usa el dibujo
///     procedural (anillo dorado con una chispa central de cuatro puntas).
/// </summary>
public static class SpritesBenefactor
{
    /// <summary>Color dorado del Benefactor (#FFD166).</summary>
    public static readonly Color32 DoradoBenefactor = new(0xFF, 0xD1, 0x66, 255);

    private static readonly Color32 Blanco = new(255, 255, 255, 255);
    private static readonly Color32 DoradoClaro = new(0xFF, 0xEC, 0xBF, 255);
    private static readonly Color32 DoradoOscuro = new(0xD1, 0x9E, 0x2F, 255);

    private static Sprite? _icono;

    /// <summary>Icono del rol (Resources/Icons/Benefactor.png).</summary>
    public static readonly LoadableAsset<Sprite> IconoRolAsset =
        new SpritePersonalizable(
            "Benefactor", "TownOfPlus.Resources.Icons.Benefactor.png", 200f, IconoRol);

    public static Sprite IconoRol()
    {
        if (_icono != null)
        {
            return _icono;
        }

        var tex = Dibujar(256, 256, (px, w, h) =>
        {
            // Anillo exterior dorado.
            Circulo(px, w, h, 0.50f, 0.50f, 0.44f, 0.034f, DoradoBenefactor);

            // Anillo interior claro.
            Circulo(px, w, h, 0.50f, 0.50f, 0.30f, 0.020f, DoradoClaro);

            // Chispa central de cuatro puntas.
            Linea(px, w, h, new Vector2(0.50f, 0.74f), new Vector2(0.50f, 0.26f), 0.050f, Blanco);
            Linea(px, w, h, new Vector2(0.26f, 0.50f), new Vector2(0.74f, 0.50f), 0.050f, Blanco);
            Linea(px, w, h, new Vector2(0.36f, 0.64f), new Vector2(0.64f, 0.36f), 0.026f, DoradoOscuro);
            Linea(px, w, h, new Vector2(0.36f, 0.36f), new Vector2(0.64f, 0.64f), 0.026f, DoradoOscuro);

            // Pequeñas chispas fuera del anillo.
            Pintar(px, w, h, 0.14f, 0.80f, 0.030f, DoradoClaro);
            Pintar(px, w, h, 0.87f, 0.20f, 0.030f, DoradoClaro);
            Pintar(px, w, h, 0.84f, 0.82f, 0.020f, Blanco);
        });

        _icono = A(tex, 200f);
        return _icono;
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
