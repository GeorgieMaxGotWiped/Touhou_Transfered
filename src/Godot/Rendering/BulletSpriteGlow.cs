using Godot;
using System;
using System.Collections.Generic;

namespace TouhouTransfered.Game.Rendering;

internal static class BulletSpriteGlow
{
    private static readonly Dictionary<(Texture2D Art, int Height, int Padding, int Factor), Texture2D> Cache = new();
    private static readonly (double Radius, int Alpha)[] Layers = [(1, 200), (.66, 150), (.33, 80)];

    public static Texture2D Get(Texture2D art, int height, int padding, int factor)
    {
        var key = (art, height, padding, factor);
        if (Cache.TryGetValue(key, out Texture2D? glow))
            return glow;

        int width = Math.Max(1, (int)Math.Round(art.GetWidth() * (double)height / art.GetHeight())) * factor;
        height *= factor;
        padding *= factor;
        using Image image = art.GetImage();
        image.ClearMipmaps();
        image.Convert(Image.Format.Rgba8);
        image.Resize(width, height, Image.Interpolation.Lanczos);

        byte[] silhouette = image.GetData();
        int paddedWidth = width + 2 * padding;
        int paddedHeight = height + 2 * padding;
        byte[] pixels = new byte[paddedWidth * paddedHeight * 4];
        for (int i = 0; i < pixels.Length; i += 4)
            pixels[i] = pixels[i + 1] = pixels[i + 2] = 255;

        // 源版 _build_sprite_glow：三层遮罩各向八个方向偏移并叠加。
        foreach (var (radius, alpha) in Layers)
        {
            int offset = Math.Max(1, (int)(padding * radius));
            for (int dy = -offset; dy <= offset; dy += offset)
            {
                for (int dx = -offset; dx <= offset; dx += offset)
                {
                    if (dx == 0 && dy == 0)
                        continue;
                    for (int y = 0; y < height; y++)
                    {
                        int src = (y * width) * 4 + 3;
                        int dest = ((y + padding + dy) * paddedWidth + padding + dx) * 4 + 3;
                        for (int x = 0; x < width; x++, src += 4, dest += 4)
                        {
                            if (silhouette[src] > 127)
                                pixels[dest] = (byte)(alpha + (pixels[dest] * (255 - alpha) + 127) / 255);
                        }
                    }
                }
            }
        }

        using Image mask = Image.CreateFromData(paddedWidth, paddedHeight, false, Image.Format.Rgba8, pixels);
        glow = ImageTexture.CreateFromImage(mask);
        Cache[key] = glow;
        return glow;
    }
}
