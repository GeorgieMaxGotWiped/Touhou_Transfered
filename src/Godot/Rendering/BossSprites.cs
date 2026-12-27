using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Config;
using TouhouTransfered.Core.Dialogue;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

/// <summary>
/// Boss 的像素判定蒙板：把贴图缩到目标高度后，按 alpha &gt; 127 取位图
/// （源版 `pygame.mask.from_surface` 的默认阈值就是 127）。
/// </summary>
public sealed class BossMaskImage(int width, int height, bool[] bits) : BossPixelMask(width, height, bits)
{
    public static BossMaskImage FromImage(Image image)
    {
        int w = image.GetWidth();
        int h = image.GetHeight();
        var bits = new bool[w * h];
        for (int y = 0; y < h; y++)
        {
            for (int x = 0; x < w; x++)
                bits[y * w + x] = image.GetPixel(x, y).A8 > 127;
        }

        return new BossMaskImage(w, h, bits);
    }

}

/// <summary>Boss 立绘与蒙板的加载缓存。</summary>
public static class BossSprites
{
    private const string LatestPortraitFolder = "sprites/bosses/Latest/redrawn-sprites/";
    private const string LatestExpressionFolder = "sprites/bosses/Latest/dialogue-expressions/";
    public const double BannerSpriteHeight = 648.0;
    public const int BannerMaxWidth = 576;
    private const int GlowRadius = 6;
    private static readonly Color GlowTint = new(0.72f, 0.85f, 1f);

    private static readonly Dictionary<(string Path, bool FlipH, bool Trim), Texture2D?> Textures = new();
    private static readonly Dictionary<(string Path, int Height), BossMaskImage?> Masks = new();
    private static readonly Dictionary<string, double> BannerHeights = new();
    private static readonly Dictionary<(Texture2D Texture, int Height), ImageTexture> Glows = new();

    internal static void DrawGlow(CanvasItem canvas, Texture2D? body, Vector2 center, float height)
    {
        if (body == null || height <= 0)
            return;

        int rasterHeight = Math.Max(1, Mathf.RoundToInt(height));
        var key = (body, rasterHeight);
        if (!Glows.TryGetValue(key, out ImageTexture? glow))
        {
            using Image image = body.GetImage();
            if (image.IsCompressed())
                image.Decompress();

            // 以战斗区尺寸生成柔光，切换高分辨率贴图或变身时边缘宽度一致。
            int width = Math.Max(1, Mathf.RoundToInt((float)body.GetWidth() / body.GetHeight() * rasterHeight));
            image.Resize(width, rasterHeight, Image.Interpolation.Trilinear);
            glow = SpriteOutline.Create(image, GlowRadius, 0f, GlowRadius, 0.36f);
            Glows.Add(key, glow);
        }

        Vector2 size = glow.GetSize() * (height / rasterHeight);
        canvas.DrawTextureRect(glow, new Rect2(center - size / 2f, size), false, GlowTint);
    }

    public static string ResolvePath(string relative, string artSet)
    {
        const string original = "sprites/bosses/new/";
        if (artSet == GameConfig.LatestArtSet && relative.StartsWith(original, StringComparison.Ordinal))
        {
            string path = LatestPortraitFolder + BossPixelMask.AlternateFilename(relative[original.Length..]);
            if (AssetLibrary.Exists(path))
                return path;
        }
        return ResolveMaskPath(relative, artSet);
    }

    internal static string DialoguePortraitPath(string portrait, DialogueExpression expression)
    {
        if (!portrait.StartsWith(LatestPortraitFolder, StringComparison.Ordinal))
            return portrait;

        string character = System.IO.Path.GetFileNameWithoutExtension(portrait);
        string path = $"{LatestExpressionFolder}{character}/{expression}.png";
        return AssetLibrary.Exists(path) ? path : portrait;
    }

    internal static string ResolveMaskPath(string relative, string artSet) =>
        BossPixelMask.ResolvePath(relative, artSet, AssetLibrary.Exists);

    /// <summary>
    /// 立绘纹理：直接返回**原始分辨率**的图（Boss 立绘是 1024×1536，二/三倍呈现时
    /// 正好接近 1:1），缩放交给 Sprite2D 的 transform 做。
    /// 早先这里会先把图缩到逻辑高度再建纹理，等于「先压到 500px 再放大 3 倍」，
    /// 立绘放大后必然发虚。
    /// </summary>
    public static Texture2D? Texture(string relative, bool flipH = false, bool trim = false)
    {
        var key = (relative, flipH, trim);
        if (Textures.TryGetValue(key, out Texture2D? cached))
            return cached;

        using Image? source = AssetLibrary.LoadImage(relative);
        Texture2D? texture = null;
        if (source != null)
        {
            Rect2I bounds = trim ? VisibleBounds(source) : default;
            using Image? cropped = bounds.HasArea() && bounds.Size != source.GetSize()
                ? source.GetRegion(bounds) : null;
            Image image = cropped ?? source;
            if (flipH)
                image.FlipX();
            if (!image.HasMipmaps())
                image.GenerateMipmaps();
            texture = ImageTexture.CreateFromImage(image);
        }

        Textures[key] = texture;
        return texture;
    }

    private static Rect2I VisibleBounds(Image image)
    {
        image.Convert(Image.Format.Rgba8);
        int width = image.GetWidth();
        int height = image.GetHeight();
        byte[] pixels = image.GetData();
        int left = width;
        int top = height;
        int right = -1;
        int bottom = -1;
        for (int y = 0; y < height; y++)
        {
            int alpha = y * width * 4 + 3;
            for (int x = 0; x < width; x++, alpha += 4)
            {
                // 忽略导出的极淡透明噪点，保留轮廓周围两像素抗锯齿边。
                if (pixels[alpha] <= 16)
                    continue;
                left = Math.Min(left, x);
                right = Math.Max(right, x);
                top = Math.Min(top, y);
                bottom = y;
            }
        }

        return right < 0 ? default : new Rect2I(left, top, right - left + 1, bottom - top + 1)
            .Grow(2).Intersection(new Rect2I(0, 0, width, height));
    }

    /// <summary>蒙板：与源版同样先缩放到目标高度再取位图。</summary>
    public static BossMaskImage? Mask(string relative, double targetHeight)
    {
        int height = Math.Max(1, (int)Math.Round(targetHeight));
        var key = (relative, height);
        if (Masks.TryGetValue(key, out BossMaskImage? cached))
            return cached;

        BossMaskImage? mask = null;
        Image? image = AssetLibrary.LoadImage(relative);
        if (image != null)
        {
            ScaleToHeight(image, height);
            mask = BossMaskImage.FromImage(image);
        }

        Masks[key] = mask;
        return mask;
    }

    /// <summary>符卡宣言立绘高度：默认 648，但不能超过战斗区宽度。</summary>
    public static double BannerHeight(string relative)
    {
        if (BannerHeights.TryGetValue(relative, out double cached))
            return cached;

        double height = BannerSpriteHeight;
        Image? image = AssetLibrary.LoadImage(relative);
        if (image != null && image.GetHeight() > 0)
        {
            double w = image.GetWidth();
            double h = image.GetHeight();
            height = Math.Min(BannerSpriteHeight, BannerMaxWidth * h / w);
        }

        BannerHeights[relative] = height;
        return height;
    }

    /// <summary>等比缩放到指定高度（源版 `_get_boss_sprite` 的做法）。</summary>
    public static void ScaleToHeight(Image image, double targetHeight)
    {
        int h = image.GetHeight();
        if (h <= 0)
            return;
        int newH = Math.Max(1, (int)Math.Round(targetHeight));
        int newW = Math.Max(1, (int)Math.Round(image.GetWidth() * targetHeight / h));
        if (newW == image.GetWidth() && newH == h)
            return;
        image.Resize(newW, newH, Image.Interpolation.Bilinear);
    }
}

internal sealed class BossBattleSprites
{
    private const string PortraitFolder = "sprites/bosses/new/";
    private static readonly Dictionary<string, string> Folders = new(StringComparer.Ordinal)
    {
        [PortraitFolder + "Arachne.png"] = "arachne",
        [PortraitFolder + "End_Stone_Protector.png"] = "protector",
        [PortraitFolder + "Ender_Dragon.png"] = "dragon",
        [PortraitFolder + "The_Watcher.png"] = "watcher",
        [PortraitFolder + "Bonzo.png"] = "bonzo",
        [PortraitFolder + "Scarf.png"] = "scarf",
        [PortraitFolder + "Sadan.png"] = "sadan",
        [PortraitFolder + "The_Professor.png"] = "professor",
        [PortraitFolder + "Thorn.png"] = "thorn",
        [PortraitFolder + "Livid.png"] = "livid",
        [PortraitFolder + "Maxor.png"] = "maxor",
        [PortraitFolder + "Storm.png"] = "storm",
        [PortraitFolder + "Goldor.png"] = "goldor",
        [PortraitFolder + "Necron.png"] = "necron",
        [PortraitFolder + "Wither_King.png"] = "kaeman",
        [PortraitFolder + "Wizardman.png"] = "wizardman",
        [PortraitFolder + "barry.png"] = "barry",
    };
    private static readonly Dictionary<string, BossBattleSprites> Loaded = new();

    private readonly BossBattleAnimation.Frames? _animation;
    internal bool CanHover { get; }
    internal string? AlternateBody { get; }

    private BossBattleSprites(string folder)
    {
        _animation = BossBattleAnimation.Frames.Load(folder);
        CanHover = folder != "protector";
        AlternateBody = BossBattleAnimation.Frames.AlternateBody(folder);
    }

    public static bool Supports(string portraitPath) => Folders.ContainsKey(portraitPath);

    public static BossBattleSprites? Load(string portraitPath)
    {
        if (Loaded.TryGetValue(portraitPath, out BossBattleSprites? cached))
            return cached;

        if (!Folders.TryGetValue(portraitPath, out string? folder))
            return null;

        var sprites = new BossBattleSprites(folder);
        Loaded.Add(portraitPath, sprites);
        return sprites;
    }

    internal BossBattleAnimation? CreateAnimation() => _animation == null ? null : new(_animation);
}
