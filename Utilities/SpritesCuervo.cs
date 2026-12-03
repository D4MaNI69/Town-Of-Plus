using System;
using MiraAPI.Utilities.Assets;
using UnityEngine;

namespace TownOfPlus.Utilities;

/// <summary>
///     Sprites del Cuervo: ícono de rol, botón Acecho y flecha blanca (que se
///     tiñe con el color de cada objetivo). Cada sprite puede reemplazarse por
///     un PNG incrustado si existe (Resources/Icons/Cuervo.png,
///     Resources/Buttons/Acecho.png, Resources/Arrows/CuervoArrow.png); si no,
///     se dibuja por código.
/// </summary>
public static class SpritesCuervo
{
    /// <summary>Gris oscuro del cuerpo del cuervo.</summary>
    public static readonly Color32 CuervoGris = new(38, 40, 52, 255);

    /// <summary>Gris claro para alas, pico y patas.</summary>
    public static readonly Color32 CuervoGrisClaro = new(62, 66, 86, 255);

    /// <summary>Rojo del ojo del cuervo.</summary>
    public static readonly Color32 OjoRojo = new(220, 40, 40, 255);

    /// <summary>Blanco de la flecha (se tiñe después).</summary>
    public static readonly Color32 Blanco = new(255, 255, 255, 255);

    /// <summary>Ícono del rol (Resources/Icons/Cuervo.png).</summary>
    public static readonly LoadableAsset<Sprite> IconoRolAsset =
        new SpritePersonalizable("Cuervo", "TownOfPlus.Resources.Icons.Cuervo.png", 200f, IconoRol);

    /// <summary>Sprite del botón Acecho (Resources/Buttons/Acecho.png).</summary>
    public static readonly LoadableAsset<Sprite> BotonAcechoAsset =
        new SpritePersonalizable("Acecho", "TownOfPlus.Resources.Buttons.Acecho.png", 100f, BotonAcecho);

    /// <summary>Flecha blanca de Acecho (Resources/Arrows/CuervoArrow.png).</summary>
    public static readonly LoadableAsset<Sprite> FlechaAsset =
        new SpritePersonalizable("CuervoArrow", "TownOfPlus.Resources.Arrows.CuervoArrow.png", 100f, Flecha);

    public static Sprite IconoRol()
    {
        var tex = Dibujar(256, px =>
        {
            // Cuerpo y cabeza.
            CirculoRelleno(px, 256, 0.48f, 0.46f, 0.30f, CuervoGris);
            CirculoRelleno(px, 256, 0.52f, 0.72f, 0.17f, CuervoGris);

            // Pico.
            TrianguloRelleno(px, 256,
                new Vector2(0.62f, 0.76f),
                new Vector2(0.84f, 0.70f),
                new Vector2(0.62f, 0.63f), CuervoGrisClaro);

            // Ojo rojo.
            CirculoRelleno(px, 256, 0.58f, 0.77f, 0.035f, OjoRojo);

            // Ala.
            TrianguloRelleno(px, 256,
                new Vector2(0.28f, 0.56f),
                new Vector2(0.62f, 0.40f),
                new Vector2(0.32f, 0.28f), CuervoGrisClaro);

            // Cola.
            TrianguloRelleno(px, 256,
                new Vector2(0.24f, 0.42f),
                new Vector2(0.10f, 0.30f),
                new Vector2(0.26f, 0.30f), CuervoGris);

            // Patas.
            Linea(px, 256, new Vector2(0.44f, 0.24f), new Vector2(0.40f, 0.10f),
                0.028f, CuervoGrisClaro);
            Linea(px, 256, new Vector2(0.56f, 0.24f), new Vector2(0.60f, 0.10f),
                0.028f, CuervoGrisClaro);
        });

        return A(tex, 200f);
    }

    public static Sprite BotonAcecho()
    {
        var tex = Dibujar(128, px =>
        {
            // Ojo (contorno).
            Circulo(px, 128, 0.5f, 0.5f, 0.34f, 0.05f, Blanco);

            // Pupila roja.
            CirculoRelleno(px, 128, 0.5f, 0.5f, 0.13f, OjoRojo);

            // Cruz de mira.
            Linea(px, 128, new Vector2(0.06f, 0.5f), new Vector2(0.22f, 0.5f),
                0.03f, Blanco);
            Linea(px, 128, new Vector2(0.78f, 0.5f), new Vector2(0.94f, 0.5f),
                0.03f, Blanco);
            Linea(px, 128, new Vector2(0.5f, 0.06f), new Vector2(0.5f, 0.22f),
                0.03f, Blanco);
            Linea(px, 128, new Vector2(0.5f, 0.78f), new Vector2(0.5f, 0.94f),
                0.03f, Blanco);
        });

        return A(tex, 100f);
    }

    public static Sprite Flecha()
    {
        var tex = Dibujar(128, px =>
        {
            // Cabeza de la flecha (apunta hacia arriba).
            TrianguloRelleno(px, 128,
                new Vector2(0.5f, 0.96f),
                new Vector2(0.14f, 0.54f),
                new Vector2(0.86f, 0.54f), Blanco);

            // Mango.
            Linea(px, 128, new Vector2(0.5f, 0.62f), new Vector2(0.5f, 0.06f),
                0.17f, Blanco);
        });

        return A(tex, 100f);
    }

    // ── DIBUJO PROCEDURAL ───────────────────────────────────────────────────

    private static Texture2D Dibujar(int size, Action<Color32[]> dibujo)
    {
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        var px = new Color32[size * size];
        dibujo(px);
        tex.SetPixels32(px);
        tex.Apply();
        tex.wrapMode = TextureWrapMode.Clamp;
        tex.hideFlags = HideFlags.HideAndDontSave;
        return tex;
    }

    private static Sprite A(Texture2D tex, float ppu) =>
        Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height),
            new Vector2(0.5f, 0.5f), ppu);

    private static void Pintar(Color32[] px, int size, float x, float y, float grosor,
        Color32 color)
    {
        var r = Mathf.Max(1f, grosor * size * 0.5f);
        var cx = x * size;
        var cy = y * size;
        var x0 = Mathf.Max(0, Mathf.FloorToInt(cx - r));
        var x1 = Mathf.Min(size - 1, Mathf.CeilToInt(cx + r));
        var y0 = Mathf.Max(0, Mathf.FloorToInt(cy - r));
        var y1 = Mathf.Min(size - 1, Mathf.CeilToInt(cy + r));
        var rr = r * r;

        for (var yy = y0; yy <= y1; yy++)
        {
            for (var xx = x0; xx <= x1; xx++)
            {
                var dx = xx - cx;
                var dy = yy - cy;
                if ((dx * dx) + (dy * dy) <= rr)
                {
                    px[(yy * size) + xx] = color;
                }
            }
        }
    }

    private static void Linea(Color32[] px, int size, Vector2 a, Vector2 b, float grosor,
        Color32 color)
    {
        var pasos = Mathf.Max(2, Mathf.CeilToInt(Vector2.Distance(a, b) * size * 2f));
        for (var i = 0; i <= pasos; i++)
        {
            var t = i / (float)pasos;
            Pintar(px, size, Mathf.Lerp(a.x, b.x, t), Mathf.Lerp(a.y, b.y, t), grosor, color);
        }
    }

    private static void Circulo(Color32[] px, int size, float cx, float cy, float radio,
        float grosor, Color32 color)
    {
        var pasos = Mathf.Max(24, Mathf.CeilToInt(2f * Mathf.PI * radio * size * 2f));
        for (var i = 0; i <= pasos; i++)
        {
            var ang = i / (float)pasos * Mathf.PI * 2f;
            Pintar(px, size, cx + (Mathf.Cos(ang) * radio), cy + (Mathf.Sin(ang) * radio),
                grosor, color);
        }
    }

    private static void CirculoRelleno(Color32[] px, int size, float cx, float cy, float radio,
        Color32 color)
    {
        var r = radio * size;
        var pxCx = cx * size;
        var pxCy = cy * size;
        var x0 = Mathf.Max(0, Mathf.FloorToInt(pxCx - r));
        var x1 = Mathf.Min(size - 1, Mathf.CeilToInt(pxCx + r));
        var y0 = Mathf.Max(0, Mathf.FloorToInt(pxCy - r));
        var y1 = Mathf.Min(size - 1, Mathf.CeilToInt(pxCy + r));
        var rr = r * r;

        for (var yy = y0; yy <= y1; yy++)
        {
            for (var xx = x0; xx <= x1; xx++)
            {
                var dx = xx - pxCx;
                var dy = yy - pxCy;
                if ((dx * dx) + (dy * dy) <= rr)
                {
                    px[(yy * size) + xx] = color;
                }
            }
        }
    }

    private static void TrianguloRelleno(Color32[] px, int size, Vector2 a, Vector2 b,
        Vector2 c, Color32 color)
    {
        var minX = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.x, Mathf.Min(b.x, c.x)) * size));
        var maxX = Mathf.Min(size - 1, Mathf.CeilToInt(Mathf.Max(a.x, Mathf.Max(b.x, c.x)) * size));
        var minY = Mathf.Max(0, Mathf.FloorToInt(Mathf.Min(a.y, Mathf.Min(b.y, c.y)) * size));
        var maxY = Mathf.Min(size - 1, Mathf.CeilToInt(Mathf.Max(a.y, Mathf.Max(b.y, c.y)) * size));

        for (var yy = minY; yy <= maxY; yy++)
        {
            for (var xx = minX; xx <= maxX; xx++)
            {
                var p = new Vector2((xx + 0.5f) / size, (yy + 0.5f) / size);
                if (DentroTriangulo(p, a, b, c))
                {
                    px[(yy * size) + xx] = color;
                }
            }
        }
    }

    private static bool DentroTriangulo(Vector2 p, Vector2 a, Vector2 b, Vector2 c)
    {
        var d1 = Signo(p, a, b);
        var d2 = Signo(p, b, c);
        var d3 = Signo(p, c, a);

        var hayNegativos = d1 < 0f || d2 < 0f || d3 < 0f;
        var hayPositivos = d1 > 0f || d2 > 0f || d3 > 0f;
        return !(hayNegativos && hayPositivos);
    }

    private static float Signo(Vector2 p1, Vector2 p2, Vector2 p3) =>
        ((p1.x - p3.x) * (p2.y - p3.y)) - ((p2.x - p3.x) * (p1.y - p3.y));
}
