using System;
using MiraAPI.Utilities.Assets;
using UnityEngine;

namespace TownOfPlus.Utilities;

/// <summary>
///     Sprites del Residuo (impostor killing, color rojo impostor): ícono del
///     rol, botón Dejar Cuerpo y TODAS las animaciones del limo.
///     Si un PNG incrustado no existe, se genera por código un limo parecido
///     para que el rol nunca se quede sin animación.
///     <para>· Icons/Residuo.png — ícono del rol (200 ppu).</para>
///     <para>· Buttons/DejarCuerpo.png — botón de ronda (100 ppu).</para>
///     <para>· slime/slime1.png … slime10.png — reposo (bucle).</para>
///     <para>· slime/slime01.png … slime09.png — transición hacia baba.</para>
///     <para>· slime/baba1.png … baba5.png — bucle de baba (-75% velocidad).</para>
/// </summary>
public static class SpritesResiduo
{
    /// <summary>Color propio del Residuo (rojo impostor estándar).</summary>
    public static readonly Color32 Rojo = Palette.ImpostorRed;

    // Paleta del limo procedural (solo se usa si falta el PNG).
    private static readonly Color32 Limo = new(0x7C, 0x3F, 0x8C, 255);
    private static readonly Color32 LimoOscuro = new(0x3A, 0x1B, 0x46, 255);
    private static readonly Color32 LimoClaro = new(0xD9, 0x9B, 0xE8, 255);
    private static readonly Color32 Transparente = new(0, 0, 0, 0);

    public static readonly LoadableAsset<Sprite> IconoRolAsset =
        new SpritePersonalizable("Residuo", "TownOfPlus.Resources.Icons.Residuo.png", 200f, IconoRol);

    public static readonly LoadableAsset<Sprite> BotonDejarCuerpoAsset =
        new SpritePersonalizable("DejarCuerpo", "TownOfPlus.Resources.Buttons.DejarCuerpo.png", 100f,
            BotonDejarCuerpo);

    /// <summary>Reposo: slime1 → slime10 en bucle.</summary>
    public static readonly LoadableAsset<Sprite>[] Idle = CrearSerie(false, 1, 10, 0);

    /// <summary>Transición hacia baba: slime01 → slime09.</summary>
    public static readonly LoadableAsset<Sprite>[] TransicionBaba = CrearSerie(true, 1, 9, 1);

    /// <summary>Vuelta a reposo: slime09 → slime01 (inverso de la transición).</summary>
    public static readonly LoadableAsset<Sprite>[] TransicionIdle = Invertir(TransicionBaba);

    /// <summary>Bucle de baba: baba1 → baba5 a -75% de velocidad.</summary>
    public static readonly LoadableAsset<Sprite>[] Baba = CrearSerie(false, 1, 5, 2);

    /// <summary>Ícono del rol: limo con ojos y boca.</summary>
    public static Sprite IconoRol()
    {
        var tex = Dibujar(256, px => DibujarLimo(px, 256, 0.28f, 0.20f, 0.0f, true));
        return A(tex, 200f);
    }

    /// <summary>Botón Dejar Cuerpo: limo saliendo de un cuerpo/ducto.</summary>
    public static Sprite BotonDejarCuerpo()
    {
        var tex = Dibujar(128, px =>
        {
            // Cuerpo abandonado (silueta).
            Elipse(px, 128, 0.34f, 0.38f, 0.16f, 0.28f, LimoOscuro);
            Elipse(px, 128, 0.34f, 0.68f, 0.13f, 0.13f, LimoOscuro);

            // Limo escapando hacia la derecha.
            Elipse(px, 128, 0.68f, 0.34f, 0.24f, 0.19f, Limo);
            Elipse(px, 128, 0.62f, 0.66f, 0.10f, 0.09f, Limo);
            Elipse(px, 128, 0.51f, 0.55f, 0.05f, 0.05f, LimoClaro);

            // Ojos.
            Elipse(px, 128, 0.62f, 0.41f, 0.035f, 0.045f, LimoOscuro);
            Elipse(px, 128, 0.76f, 0.41f, 0.035f, 0.045f, LimoOscuro);
        });
        return A(tex, 100f);
    }

    // ── Series de animación ────────────────────────────────────────────────

    /// <summary>
    ///     Píxeles por unidad de los fotogramas del limo. Los PNG miden
    ///     260x240: a 220 ppu el limo visible queda del tamaño de un
    ///     tripulante (~0.9 unidades), sin escalar el GameObject (la luz
    ///     hereda la escala del objeto y no debe encogerse).
    /// </summary>
    private const float PpuLimo = 220f;

    private static LoadableAsset<Sprite>[] CrearSerie(bool dosDigitos, int desde, int hasta, int familia)
    {
        var cantidad = hasta - desde + 1;
        var serie = new LoadableAsset<Sprite>[cantidad];

        for (var i = 0; i < cantidad; i++)
        {
            var numero = desde + i;
            var carpeta = familia == 2 ? "baba" : "slime";
            var nombreArchivo = familia == 2
                ? $"baba{numero}"
                : dosDigitos
                    ? $"slime{numero:00}"
                    : $"slime{numero}";

            var recurso = $"TownOfPlus.Resources.slime.{nombreArchivo}.png";
            var frame = numero;
            var familiaLocal = familia;

            serie[i] = new SpritePersonalizable(nombreArchivo, recurso, PpuLimo,
                () => Respaldo(frame, familiaLocal));
        }

        return serie;
    }

    private static LoadableAsset<Sprite>[] Invertir(LoadableAsset<Sprite>[] original)
    {
        var invertida = new LoadableAsset<Sprite>[original.Length];
        for (var i = 0; i < original.Length; i++)
        {
            invertida[i] = original[original.Length - 1 - i];
        }

        return invertida;
    }

    // ── Respaldo procedural (si falta el PNG) ──────────────────────────────

    /// <summary>
    ///     Dibuja un limo procedural. La familia 0 es reposo, la 1 es la
    ///     transición (se aplasta poco a poco) y la 2 es baba (charco con
    ///     burbujas).
    /// </summary>
    private static Sprite Respaldo(int frame, int familia)
    {
        var tex = Dibujar(256, px =>
        {
            switch (familia)
            {
                case 1:
                {
                    var t = Mathf.Clamp01((frame - 1) / 8f);
                    DibujarLimo(px, 256, 0.30f + (0.12f * t), 0.30f - (0.17f * t), t, false);
                    break;
                }

                case 2:
                    DibujarBaba(px, 256, frame);
                    break;

                default:
                {
                    var t = Mathf.Repeat(frame / 10f, 1f);
                    DibujarLimo(px, 256, 0.30f + (Mathf.Sin(t * Mathf.PI * 2f) * 0.025f),
                        0.30f + (Mathf.Cos(t * Mathf.PI * 2f) * 0.020f), 0f, false);
                    break;
                }
            }
        });

        return A(tex, PpuLimo);
    }

    private static void DibujarLimo(Color32[] px, int size, float radioX, float radioY, float baba, bool icono)
    {
        var cy = 0.46f - (baba * 0.12f);
        var rx = radioX + (baba * 0.12f);
        var ry = radioY - (baba * 0.16f);

        // Charco inferior.
        Elipse(px, size, 0.50f, 0.24f, rx + 0.08f, Mathf.Max(0.07f, ry * 0.35f), LimoOscuro);

        // Cuerpo principal.
        Elipse(px, size, 0.50f, cy, rx, ry, Limo);
        Elipse(px, size, 0.42f, cy + (ry * 0.34f), rx * 0.38f, ry * 0.28f, LimoClaro);

        // Tentáculos/ondas del borde inferior.
        for (var i = 0; i < 5; i++)
        {
            var x = 0.26f + (i * 0.12f);
            Elipse(px, size, x, 0.27f, 0.06f, 0.045f + (Mathf.Sin(i) * 0.012f), Limo);
        }

        if (baba > 0.55f)
        {
            return;
        }

        // Ojos y boca (solo cuando el limo está entero).
        var ojoY = cy + (ry * 0.22f);
        Elipse(px, size, 0.40f, ojoY, 0.045f, 0.055f, LimoOscuro);
        Elipse(px, size, 0.60f, ojoY, 0.045f, 0.055f, LimoOscuro);

        if (icono)
        {
            Elipse(px, size, 0.40f, ojoY + 0.015f, 0.015f, 0.018f, LimoClaro);
            Elipse(px, size, 0.60f, ojoY + 0.015f, 0.015f, 0.018f, LimoClaro);

            // Boca abierta con dientes.
            Elipse(px, size, 0.50f, cy - (ry * 0.28f), 0.16f, 0.10f, LimoOscuro);
            for (var i = 0; i < 4; i++)
            {
                Linea(px, size, new(0.37f + (i * 0.085f), cy - (ry * 0.17f)),
                    new(0.39f + (i * 0.085f), cy - (ry * 0.33f)), 0.030f, LimoClaro);
            }
        }
        else
        {
            Linea(px, size, new(0.41f, cy - (ry * 0.25f)), new(0.59f, cy - (ry * 0.25f)),
                0.032f, LimoOscuro);
        }
    }

    private static void DibujarBaba(Color32[] px, int size, int frame)
    {
        // Charco aplastado.
        Elipse(px, size, 0.50f, 0.28f, 0.42f, 0.13f, LimoOscuro);
        Elipse(px, size, 0.50f, 0.31f, 0.39f, 0.11f, Limo);

        // Burbujas que cambian con el frame.
        for (var i = 0; i < 4; i++)
        {
            var x = 0.30f + (i * 0.14f);
            var wobble = Mathf.Sin((frame + i) * 0.9f) * 0.015f;
            var radio = 0.035f + (Mathf.Abs(Mathf.Cos((frame * 0.7f) + i)) * 0.020f);
            Elipse(px, size, x + wobble, 0.34f + (wobble * 0.5f), radio, radio * 0.8f, Limo);
            Elipse(px, size, x + wobble - (radio * 0.25f), 0.345f + (wobble * 0.5f),
                radio * 0.35f, radio * 0.28f, LimoClaro);
        }
    }

    // ── Utilidades de dibujo ───────────────────────────────────────────────

    private static Texture2D Dibujar(int size, Action<Color32[]> dibujo)
    {
        var px = new Color32[size * size];
        for (var i = 0; i < px.Length; i++)
        {
            px[i] = Transparente;
        }

        dibujo(px);
        var tex = new Texture2D(size, size, TextureFormat.RGBA32, false);
        tex.SetPixels32(px);
        tex.Apply(false, false);
        tex.hideFlags = HideFlags.HideAndDontSave;
        return tex;
    }

    private static Sprite A(Texture2D tex, float ppu) =>
        Sprite.Create(tex, new Rect(0, 0, tex.width, tex.height),
            new Vector2(0.5f, 0.5f), ppu);

    private static void Pintar(Color32[] px, int size, float x, float y, float grosor, Color32 color)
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

    private static void Linea(Color32[] px, int size, Vector2 a, Vector2 b, float grosor, Color32 color)
    {
        var pasos = Mathf.Max(2, Mathf.CeilToInt(Vector2.Distance(a, b) * size * 2f));
        for (var i = 0; i <= pasos; i++)
        {
            var t = i / (float)pasos;
            Pintar(px, size, Mathf.Lerp(a.x, b.x, t), Mathf.Lerp(a.y, b.y, t), grosor, color);
        }
    }

    private static void Elipse(Color32[] px, int size, float cx, float cy, float rx, float ry, Color32 color)
    {
        var x0 = Mathf.Max(0, Mathf.FloorToInt((cx - rx) * size));
        var x1 = Mathf.Min(size - 1, Mathf.CeilToInt((cx + rx) * size));
        var y0 = Mathf.Max(0, Mathf.FloorToInt((cy - ry) * size));
        var y1 = Mathf.Min(size - 1, Mathf.CeilToInt((cy + ry) * size));

        var rxPx = Mathf.Max(0.0001f, rx * size);
        var ryPx = Mathf.Max(0.0001f, ry * size);

        for (var yy = y0; yy <= y1; yy++)
        {
            for (var xx = x0; xx <= x1; xx++)
            {
                var dx = (xx - (cx * size)) / rxPx;
                var dy = (yy - (cy * size)) / ryPx;
                if ((dx * dx) + (dy * dy) <= 1f)
                {
                    px[(yy * size) + xx] = color;
                }
            }
        }
    }
}
