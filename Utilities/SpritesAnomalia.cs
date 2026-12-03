using System;
using MiraAPI.Utilities.Assets;
using UnityEngine;

namespace TownOfPlus.Utilities;

/// <summary>
///     Sprites de la Anomalía (color violeta #8064B8): ícono del rol. Se puede
///     reemplazar por un PNG incrustado (Resources/Icons/Anomalia.png) o por el
///     PNG del jugador en plugins/TownOfPlus/Sprites; si no hay ninguno se usa
///     el dibujo procedural (anillo roto con un rayo en el centro).
/// </summary>
public static class SpritesAnomalia
{
    /// <summary>Color violeta de la Anomalía (#8064B8).</summary>
    public static readonly Color32 VioletaAnomalia = new(0x80, 0x64, 0xB8, 255);

    private static readonly Color32 Blanco = new(255, 255, 255, 255);
    private static readonly Color32 VioletaClaro = new(0xC9, 0xBB, 0xEE, 255);

    private static Sprite? _icono;

    /// <summary>Ícono del rol (Resources/Icons/Anomalia.png).</summary>
    public static readonly LoadableAsset<Sprite> IconoRolAsset =
        new SpritePersonalizable("Anomalia", "TownOfPlus.Resources.Icons.Anomalia.png", 200f, IconoRol);

    public static Sprite IconoRol()
    {
        if (_icono != null)
        {
            return _icono;
        }

        var tex = Dibujar(256, 256, (px, w, h) =>
        {
            // Círculo del rol (anillo violeta).
            Circulo(px, w, h, 0.50f, 0.50f, 0.44f, 0.034f, VioletaAnomalia);

            // Anillo interno partido (aspecto "anómalo").
            Circulo(px, w, h, 0.50f, 0.50f, 0.30f, 0.022f, VioletaClaro);

            // Rayo central.
            Linea(px, w, h, new Vector2(0.56f, 0.68f), new Vector2(0.43f, 0.52f), 0.045f, Blanco);
            Linea(px, w, h, new Vector2(0.43f, 0.52f), new Vector2(0.55f, 0.52f), 0.045f, Blanco);
            Linea(px, w, h, new Vector2(0.55f, 0.52f), new Vector2(0.44f, 0.33f), 0.045f, Blanco);

            // Dos pequeñas "partículas" fuera del anillo.
            Pintar(px, w, h, 0.15f, 0.78f, 0.030f, VioletaClaro);
            Pintar(px, w, h, 0.86f, 0.22f, 0.030f, VioletaClaro);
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
