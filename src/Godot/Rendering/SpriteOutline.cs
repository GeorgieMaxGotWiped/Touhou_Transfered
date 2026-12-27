using System;
using Godot;

namespace TouhouTransfered.Game.Rendering;

internal static class SpriteOutline
{
    internal static ImageTexture Create(Image image, int padding, float outlineWidth, float glowRadius,
                                        float glowOpacity)
    {
        if (image.GetFormat() != Image.Format.Rgba8)
            image.Convert(Image.Format.Rgba8);
        if (image.HasMipmaps())
            image.ClearMipmaps();

        int sourceWidth = image.GetWidth();
        int sourceHeight = image.GetHeight();
        int width = sourceWidth + padding * 2;
        int height = sourceHeight + padding * 2;
        float[] distances = new float[width * height];
        Array.Fill(distances, float.PositiveInfinity);
        byte[] source = image.GetData();
        for (int y = 0; y < sourceHeight; y++)
        {
            for (int x = 0; x < sourceWidth; x++)
            {
                if (source[(y * sourceWidth + x) * 4 + 3] > 2)
                    distances[(y + padding) * width + x + padding] = 0f;
            }
        }

        // 两遍 chamfer 扫描，求每个像素到最近轮廓的近似距离。
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                int i = y * width + x;
                float d = distances[i];
                if (x > 0) d = Math.Min(d, distances[i - 1] + 1f);
                if (y > 0) d = Math.Min(d, distances[i - width] + 1f);
                if (x > 0 && y > 0) d = Math.Min(d, distances[i - width - 1] + 1.4f);
                if (x < width - 1 && y > 0) d = Math.Min(d, distances[i - width + 1] + 1.4f);
                distances[i] = d;
            }
        }

        using var result = Image.CreateEmpty(width, height, false, Image.Format.Rgba8);
        for (int y = height - 1; y >= 0; y--)
        {
            for (int x = width - 1; x >= 0; x--)
            {
                int i = y * width + x;
                float d = distances[i];
                if (x < width - 1) d = Math.Min(d, distances[i + 1] + 1f);
                if (y < height - 1) d = Math.Min(d, distances[i + width] + 1f);
                if (x < width - 1 && y < height - 1) d = Math.Min(d, distances[i + width + 1] + 1.4f);
                if (x > 0 && y < height - 1) d = Math.Min(d, distances[i + width - 1] + 1.4f);
                distances[i] = d;

                float fade = Mathf.Clamp(1f - (d - outlineWidth) / glowRadius, 0f, 1f);
                float alpha = outlineWidth > 0f && d <= outlineWidth ? 1f : glowOpacity * fade;
                result.SetPixel(x, y, new Color(1f, 1f, 1f, alpha));
            }
        }

        return ImageTexture.CreateFromImage(result);
    }
}
