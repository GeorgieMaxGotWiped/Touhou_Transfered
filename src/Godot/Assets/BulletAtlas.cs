using Godot;
using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Assets;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Game.Assets;

/// <summary>
/// 敌弹图集：把 etama / bullet2 / laser1 按槽位裁成独立纹理。
/// 源版也是逐槽位裁剪后缓存（bullet_atlas.py + SurfaceCache），
/// 这样每颗子弹只用一个普通四边形 + 一张小纹理，批渲染最省。
/// </summary>
public sealed class BulletAtlas
{
    private const int HdScale = 4;

    private static readonly Dictionary<string, (string Original, string? Hd, string? HdFallback)> SheetFiles = new()
    {
        [BulletAtlasLayout.AtlasEtama] = ("sprites/bullets/etama.png", "sprites/bullets/etama_hd.png", null),
        [BulletAtlasLayout.AtlasBullet2] = ("sprites/bullets/bullet2.png", "sprites/bullets/bullet2_hd.svg", "sprites/bullets/bullet2_hd.png"),
        [BulletAtlasLayout.AtlasLaser1] = ("sprites/bullets/laser1.png", null, null),
    };

    private readonly Dictionary<string, Image> _sheets = new();
    private readonly Dictionary<string, Image?> _hdSheets = new();
    private readonly Dictionary<(string Slot, BulletColor? Tint), Texture2D?> _slots = new();

    public Texture2D? Get(string slot, BulletColor? tint = null)
    {
        var key = (slot, tint);
        if (_slots.TryGetValue(key, out Texture2D? cached))
            return cached;

        if (!BulletAtlasLayout.Slots.TryGetValue(slot, out BulletAtlasLayout.Slot rect))
        {
            GD.PushWarning($"[Atlas] 未知槽位：{slot}");
            _slots[key] = null;
            return null;
        }

        Image? hd = HdSheet(rect.Atlas);
        Image? sheet = hd ?? Sheet(rect.Atlas);
        if (sheet == null)
        {
            _slots[key] = null;
            return null;
        }

        int scale = hd == null ? 1 : HdScale;
        Image region = sheet.GetRegion(new Rect2I(rect.X * scale, rect.Y * scale,
                                                 rect.Width * scale, rect.Height * scale));
        if (tint is { } color)
            for (int y = 0; y < region.GetHeight(); y++)
                for (int x = 0; x < region.GetWidth(); x++)
                {
                    Color pixel = region.GetPixel(x, y);
                    if (pixel.A8 == 0 || Math.Min(pixel.R8, Math.Min(pixel.G8, pixel.B8)) >= 180)
                        continue;
                    double level = (.299 * pixel.R8 + .587 * pixel.G8 + .114 * pixel.B8) / 255;
                    region.SetPixel(x, y, Color.Color8((byte)Math.Round(color.R * level),
                        (byte)Math.Round(color.G * level), (byte)Math.Round(color.B * level), (byte)pixel.A8));
                }
        ImageTexture texture = ImageTexture.CreateFromImage(region);
        // 纹理保留高清像素，精灵和批渲染继续按槽位的逻辑尺寸绘制。
        if (hd != null)
            texture.SetSizeOverride(new Vector2I(rect.Width, rect.Height));
        _slots[key] = texture;
        return texture;
    }

    private Image? HdSheet(string atlas)
    {
        if (!SheetFiles.TryGetValue(atlas, out var files) || files.Hd == null)
            return null;
        if (_hdSheets.TryGetValue(atlas, out Image? cached))
            return cached;

        Image? image = LoadHdImage(files.Hd) ?? LoadHdImage(files.HdFallback);
        _hdSheets[atlas] = image;
        return image;
    }

    private static Image? LoadHdImage(string? file)
    {
        if (file == null || !AssetLibrary.Exists(file))
            return null;

        Image? image = AssetLibrary.LoadImage(file);
        int size = 256 * HdScale;
        if (image != null && image.GetSize() != new Vector2I(size, size))
        {
            GD.PushWarning($"[Atlas] 高清弹幕图集尺寸应为 {size}×{size}：{file}");
            image.Dispose();
            return null;
        }

        return image;
    }

    private Image? Sheet(string atlas)
    {
        if (_sheets.TryGetValue(atlas, out Image? sheet))
            return sheet;

        if (!SheetFiles.TryGetValue(atlas, out var files))
            return null;

        sheet = AssetLibrary.LoadImage(files.Original);
        if (sheet != null)
            _sheets[atlas] = sheet;
        return sheet;
    }

    /// <summary>槽位在图集里的原始像素尺寸（绘制缩放用）。</summary>
    public static Vector2 SlotSize(string slot) =>
        BulletAtlasLayout.Slots.TryGetValue(slot, out BulletAtlasLayout.Slot rect)
            ? new Vector2(rect.Width, rect.Height)
            : new Vector2(16, 16);

    // ------------------------------------------------------------------
    // 弹色选格（源版 bullet_atlas.pick_color_slot）
    //
    // etama.png 的同一种弹形在同一排里有多个配色块。源版不是给贴图染色，而是
    // 「在这排里挑一个与原图颜色最接近的格子」——所以绿色蛛网、紫色扇形弹、
    // 橙色自机狙都能保持原画质感。这里照搬：同排候选 + 颜色签名 + HSV 距离。
    // ------------------------------------------------------------------

    private readonly Dictionary<string, Color?> _signatures = new();
    private readonly Dictionary<(string Base, uint Color), string> _colorPicks = new();

    /// <summary>按弹色挑同排最接近的色块；白 / 灰 / 黑直接用基准槽（源版同口径）。</summary>
    public string PickColorSlot(string baseSlot, BulletColor color)
    {
        uint key = (uint)(color.R << 16 | color.G << 8 | color.B);
        var cacheKey = (baseSlot, key);
        if (_colorPicks.TryGetValue(cacheKey, out string? cached))
            return cached;

        int max = Math.Max(color.R, Math.Max(color.G, color.B));
        int min = Math.Min(color.R, Math.Min(color.G, color.B));
        bool coloredOnly = baseSlot.StartsWith("big_orb", StringComparison.Ordinal);

        if (!coloredOnly && (max < 40 || max - min < 20))
        {
            _colorPicks[cacheKey] = baseSlot;
            return baseSlot;
        }

        string chosen = baseSlot;
        double best = double.MaxValue;
        foreach (string slot in Candidates(baseSlot))
        {
            Color? sig = SlotSignature(slot);
            if (sig == null)
                continue;

            double distance = HsvDistance(color, sig.Value);
            if (distance < best)
            {
                best = distance;
                chosen = slot;
            }
        }

        _colorPicks[cacheKey] = chosen;
        return chosen;
    }

    /// <summary>同一弹形的配色变体（源版 _SLOT_GROUPS）：小弹同排 16 格、大弹同带 8 格等。</summary>
    private static IEnumerable<string> Candidates(string slot)
    {
        if (slot.Length >= 5 && slot[0] == 'g' && slot[3] == '_' &&
            int.TryParse(slot.AsSpan(1, 2), out int row))
        {
            for (int col = 0; col < 16; col++)
                yield return $"g{row:00}_{col:00}";
            yield break;
        }

        if (slot.StartsWith("dot", StringComparison.Ordinal) &&
            int.TryParse(slot.AsSpan(3), out _))
        {
            for (int i = 0; i < 16; i++)
                yield return $"dot{i}";
            yield break;
        }

        if (slot.StartsWith("big_orb", StringComparison.Ordinal) &&
            int.TryParse(slot.AsSpan(7), out int orb))
        {
            for (int i = 0; i < 4; i++)
                yield return $"big_orb{i}";
            yield break;
        }

        if (slot.StartsWith("star", StringComparison.Ordinal) &&
            int.TryParse(slot.AsSpan(4), out _))
        {
            for (int i = 0; i < 8; i++)
                yield return $"star{i}";
            yield break;
        }

        if (slot.StartsWith("laser", StringComparison.Ordinal) &&
            int.TryParse(slot.AsSpan(5), out _))
        {
            for (int i = 0; i < 16; i++)
                yield return $"laser{i}";
            yield break;
        }

        if (slot.StartsWith("big", StringComparison.Ordinal) &&
            int.TryParse(slot.AsSpan(3), out int big))
        {
            int band = big / 8;
            for (int i = 0; i < 8; i++)
                yield return $"big{band * 8 + i}";
            yield break;
        }

        yield return slot;
    }

    /// <summary>
    /// 槽位原图的代表色（源版 _slot_color_signature）：只统计有饱和度的像素，
    /// 权重 = 饱和度 ×（0.35 + 0.65 × 亮度/255），全无色相时返回 null。
    /// </summary>
    public Color? SlotSignature(string slot)
    {
        if (_signatures.TryGetValue(slot, out Color? cached))
            return cached;

        Color? result = null;
        if (BulletAtlasLayout.Slots.TryGetValue(slot, out BulletAtlasLayout.Slot rect))
        {
            Image? sheet = Sheet(rect.Atlas);
            if (sheet != null)
            {
                // 小圆点的彩边几乎全是峰值 240 的亮色，只过滤白芯和灰阶。
                bool isDot = slot.StartsWith("dot", StringComparison.Ordinal);
                double swR = 0, swG = 0, swB = 0, total = 0;
                for (int y = 0; y < rect.Height; y++)
                {
                    for (int x = 0; x < rect.Width; x++)
                    {
                        Color pixel = sheet.GetPixel(rect.X + x, rect.Y + y);
                        if (pixel.A8 < 20)
                            continue;

                        int max = Math.Max(pixel.R8, Math.Max(pixel.G8, pixel.B8));
                        int min = Math.Min(pixel.R8, Math.Min(pixel.G8, pixel.B8));
                        if ((!isDot && max >= 235) || max - min <= 10)
                            continue;

                        double saturation = max - min;
                        double weight = saturation * (0.35 + 0.65 * max / 255.0);
                        swR += pixel.R8 * weight;
                        swG += pixel.G8 * weight;
                        swB += pixel.B8 * weight;
                        total += weight;
                    }
                }

                if (total > 0)
                    result = new Color((float)(swR / total / 255.0), (float)(swG / total / 255.0),
                                       (float)(swB / total / 255.0));
            }
        }

        _signatures[slot] = result;
        return result;
    }

    /// <summary>源版 _hsv_distance：色相优先，避免绿色误配成青色。</summary>
    private static double HsvDistance(BulletColor color, Color signature)
    {
        Color a = new(color.R / 255f, color.G / 255f, color.B / 255f);
        double hueA = a.H, hueB = signature.H;
        double hueDelta = Math.Abs(hueA - hueB);
        double hueDistance = Math.Min(hueDelta, 1.0 - hueDelta);
        return hueDistance * 0.7
               + Math.Abs(a.S - signature.S) * 0.25
               + Math.Abs(a.V - signature.V) * 0.5;
    }
}
