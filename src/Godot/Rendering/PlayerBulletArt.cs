using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

/// <summary>按实际渲染倍率准备自机弹贴图，绘制时缩回逻辑尺寸。</summary>
internal sealed class PlayerBulletArt
{
    private const double FireworkStep = .7;
    private readonly Dictionary<(string Path, int Size, int Factor), Texture2D?> _shots = new();
    private readonly Dictionary<(string Path, int Width, int Length, int Factor), Texture2D?> _rays = new();

    public Texture2D? Shot(string path, int size, int factor)
    {
        var key = (path, size, factor);
        if (!_shots.TryGetValue(key, out Texture2D? texture))
            _shots[key] = texture = BuildShot(path, size * factor);
        return texture;
    }

    public Texture2D? Ray(string path, int width, int length, int factor)
    {
        var key = (path, width, length, factor);
        if (!_rays.TryGetValue(key, out Texture2D? texture))
            _rays[key] = texture = BuildRay(path, width, length, factor);
        return texture;
    }

    private static Texture2D? BuildShot(string path, int size)
    {
        if (AssetLibrary.LoadTexture(path) is not { } source)
            return null;

        using Image original = source.GetImage();
        original.ClearMipmaps();
        original.Convert(Image.Format.Rgba8);
        int width = original.GetWidth();
        int height = original.GetHeight();
        int side = Math.Max(width, height);

        // 非方形素材居中补透明边，size 表示方形画布边长。
        using Image square = Image.CreateEmpty(side, side, false, Image.Format.Rgba8);
        square.BlitRect(original, new Rect2I(0, 0, width, height), new Vector2I((side - width) / 2, (side - height) / 2));
        square.FixAlphaEdges();
        square.Resize(size, size, Image.Interpolation.Lanczos);
        return ImageTexture.CreateFromImage(square);
    }

    private static Texture2D? BuildRay(string path, int width, int length, int factor)
    {
        if (AssetLibrary.LoadTexture(path) is not { } source)
            return null;

        int pixelWidth = width * factor;
        int pixelLength = length * factor;
        using Image firework = source.GetImage();
        firework.ClearMipmaps();
        firework.Convert(Image.Format.Rgba8);
        firework.Resize(pixelWidth, pixelWidth, Image.Interpolation.Nearest);

        using Image chain = Image.CreateEmpty(pixelWidth, pixelLength, false, Image.Format.Rgba8);
        var area = new Rect2I(0, 0, pixelWidth, Math.Min(pixelWidth, pixelLength));
        int step = Math.Max(1, (int)Math.Round(width * FireworkStep));
        int last = Math.Max(0, length - width);
        for (int y = 0; y < last; y += step)
            chain.BlendRect(firework, area, new Vector2I(0, y * factor));
        chain.BlendRect(firework, area, new Vector2I(0, last * factor));
        return ImageTexture.CreateFromImage(chain);
    }
}
