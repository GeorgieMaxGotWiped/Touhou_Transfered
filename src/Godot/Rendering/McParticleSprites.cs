using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

/// <summary>
/// 原版 Minecraft 像素粒子贴图集与敌机贴图主色采样器（加载自 `assets/sprites/particles/mc/`）：
///   · <see cref="Poof"/>        8 帧 白色/浅灰生物死亡烟团（generic_7 → generic_0）
///   · <see cref="Explosion"/>   6 帧 爆炸云（explosion_0/3/6/9/12/15）
///   · <see cref="Crit"/>        3 帧 暴击星芒（critical_hit + spark_2 + spark_5）
///   · <see cref="DamageHeart"/> MC 1.9+ 暗红伤害指示心形粒子（damage.png）
///   · <see cref="Crumb"/>       4 枚 4×4 灰度方块碎屑（裁自原版 stone.png）
///   · <see cref="Sparkle"/>     3 帧 闪烁星点（glitter_0/3/6）
/// </summary>
internal static class McParticleSprites
{
    private static readonly Dictionary<Texture2D, (byte R, byte G, byte B)[]> PaletteCache = new();

    private static ImageTexture[]? _poof;
    private static ImageTexture[]? _explosion;
    private static ImageTexture[]? _crit;
    private static ImageTexture? _damageHeart;
    private static ImageTexture[]? _crumb;
    private static ImageTexture[]? _sparkle;

    public static ImageTexture[] Poof => _poof ??= LoadFrames(
        "generic_7.png", "generic_6.png", "generic_5.png", "generic_4.png",
        "generic_3.png", "generic_2.png", "generic_1.png", "generic_0.png");

    public static ImageTexture[] Explosion => _explosion ??= LoadFrames(
        "explosion_0.png", "explosion_3.png", "explosion_6.png",
        "explosion_9.png", "explosion_12.png", "explosion_15.png");

    public static ImageTexture[] Crit => _crit ??= LoadFrames(
        "critical_hit.png", "spark_2.png", "spark_5.png");

    public static ImageTexture DamageHeart => _damageHeart ??= LoadSingle("damage.png");

    public static ImageTexture[] Crumb => _crumb ??= LoadCrumbFrames();

    public static ImageTexture[] Sparkle => _sparkle ??= LoadFrames(
        "glitter_0.png", "glitter_3.png", "glitter_6.png");

    /// <summary>
    /// 从敌机或 Boss 贴图采样代表色，用于生成类似 MC 方块/生物受击碎屑的粒子调色板。
    /// </summary>
    public static (byte R, byte G, byte B)[] SampleSpriteColors(Texture2D? body)
    {
        if (body == null)
            return Array.Empty<(byte R, byte G, byte B)>();

        if (PaletteCache.TryGetValue(body, out var cached))
            return cached;

        (byte R, byte G, byte B)[] result = Array.Empty<(byte R, byte G, byte B)>();
        using Image? image = body.GetImage();
        if (image != null)
        {
            if (image.IsCompressed())
                image.Decompress();
            if (image.GetFormat() != Image.Format.Rgba8)
                image.Convert(Image.Format.Rgba8);
            if (image.HasMipmaps())
                image.ClearMipmaps();

            int width = image.GetWidth();
            int height = image.GetHeight();
            byte[] pixels = image.GetData();
            if (width > 0 && height > 0 && pixels.Length >= width * height * 4)
            {
                int stepX = Math.Max(1, width / 24);
                int stepY = Math.Max(1, height / 24);
                var sampled = new List<(byte R, byte G, byte B)>(64);

                CollectSamples(pixels, width, height, stepX, stepY, skipNearBlack: true, sampled);
                if (sampled.Count < 4)
                {
                    sampled.Clear();
                    CollectSamples(pixels, width, height, stepX, stepY, skipNearBlack: false, sampled);
                }

                if (sampled.Count > 32)
                {
                    var capped = new (byte R, byte G, byte B)[32];
                    for (int i = 0; i < 32; i++)
                    {
                        int idx = i * sampled.Count / 32;
                        capped[i] = sampled[idx];
                    }
                    result = capped;
                }
                else if (sampled.Count > 0)
                {
                    result = sampled.ToArray();
                }
            }
        }

        PaletteCache[body] = result;
        return result;
    }

    /// <summary>贴图不可用或采样为空时，根据基准弹色生成 4 档明暗 MC 调色板。</summary>
    public static (byte R, byte G, byte B)[] BuildFallbackPalette(byte r, byte g, byte b) =>
        new[]
        {
            Shade(r, g, b, 1.25, 42),
            (r, g, b),
            Shade(r, g, b, 0.78, 0),
            Shade(r, g, b, 0.54, 0),
        };

    private static (byte R, byte G, byte B) Shade(byte r, byte g, byte b, double mul, int lift) =>
        ((byte)Math.Clamp((int)Math.Round(r * mul + lift), 0, 255),
         (byte)Math.Clamp((int)Math.Round(g * mul + lift), 0, 255),
         (byte)Math.Clamp((int)Math.Round(b * mul + lift), 0, 255));

    private static void CollectSamples(byte[] pixels, int width, int height,
                                       int stepX, int stepY, bool skipNearBlack,
                                       List<(byte R, byte G, byte B)> dest)
    {
        for (int y = 0; y < height; y += stepY)
        {
            for (int x = 0; x < width; x += stepX)
            {
                int offset = (y * width + x) * 4;
                byte a = pixels[offset + 3];
                if (a < 120)
                    continue;

                byte r = pixels[offset];
                byte g = pixels[offset + 1];
                byte b = pixels[offset + 2];
                if (skipNearBlack && r + g + b < 24)
                    continue;

                dest.Add((r, g, b));
            }
        }
    }

    private static ImageTexture[] LoadFrames(params string[] names)
    {
        var list = new ImageTexture[names.Length];
        for (int i = 0; i < names.Length; i++)
            list[i] = LoadSingle(names[i]);
        return list;
    }

    private static ImageTexture LoadSingle(string name)
    {
        string rel = $"sprites/particles/mc/{name}";
        if (AssetLibrary.Exists(rel))
        {
            using Image? img = AssetLibrary.LoadImage(rel);
            if (img != null)
            {
                if (img.IsCompressed())
                    img.Decompress();
                if (img.GetFormat() != Image.Format.Rgba8)
                    img.Convert(Image.Format.Rgba8);
                return ImageTexture.CreateFromImage(img);
            }
        }

        using Image fallback = Image.CreateEmpty(8, 8, false, Image.Format.Rgba8);
        fallback.Fill(Colors.White);
        return ImageTexture.CreateFromImage(fallback);
    }

    private static ImageTexture[] LoadCrumbFrames()
    {
        const string rel = "sprites/particles/mc/crumb_base.png";
        if (AssetLibrary.Exists(rel))
        {
            using Image? stone = AssetLibrary.LoadImage(rel);
            if (stone != null)
            {
                if (stone.IsCompressed())
                    stone.Decompress();
                if (stone.GetFormat() != Image.Format.Rgba8)
                    stone.Convert(Image.Format.Rgba8);

                if (stone.GetWidth() >= 8 && stone.GetHeight() >= 8)
                {
                    Rect2I[] regions =
                    {
                        new(0, 0, 4, 4),
                        new(4, 0, 4, 4),
                        new(0, 4, 4, 4),
                        new(4, 4, 4, 4),
                    };
                    var frames = new ImageTexture[4];
                    for (int i = 0; i < 4; i++)
                    {
                        using Image sub = stone.GetRegion(regions[i]);
                        // 提升灰度基准，配合着色还原对应敌机材质原色
                        for (int y = 0; y < sub.GetHeight(); y++)
                        {
                            for (int x = 0; x < sub.GetWidth(); x++)
                            {
                                Color px = sub.GetPixel(x, y);
                                float lum = (px.R + px.G + px.B) / 3f;
                                float lifted = Math.Clamp(lum * 0.45f + 0.65f, 0f, 1f);
                                sub.SetPixel(x, y, new Color(lifted, lifted, lifted, px.A));
                            }
                        }
                        frames[i] = ImageTexture.CreateFromImage(sub);
                    }
                    return frames;
                }
            }
        }

        // 兜底：4 枚 4×4 浅灰块
        var fallback = new ImageTexture[4];
        for (int i = 0; i < 4; i++)
        {
            using Image empty = Image.CreateEmpty(4, 4, false, Image.Format.Rgba8);
            empty.Fill(new Color(0.9f, 0.9f, 0.9f, 1f));
            fallback[i] = ImageTexture.CreateFromImage(empty);
        }
        return fallback;
    }
}
