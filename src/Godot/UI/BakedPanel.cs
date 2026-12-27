using System.Collections.Generic;
using Godot;

namespace TouhouTransfered.Game.UI;

/// <summary>
/// 预烤面板缓存，对应源版 `painter.SurfaceCache` + `screen.blit_baked`：
/// 把「每帧重画几百个矩形」的底板（整屏渐变 / 织物纹理 / 噪点分区）画成一张
/// RGBA 图，之后每帧只是一次 DrawTextureRect。key 必须包含所有影响画面的参数，
/// 与源版 SurfaceCache 的约定一致。
/// </summary>
public static class BakedPanel
{
    private static readonly Dictionary<string, Texture2D> Cache = new();

    public static Texture2D Get(string key, int width, int height,
                                System.Action<byte[], int, int> fill)
    {
        if (Cache.TryGetValue(key, out Texture2D? cached))
            return cached;

        var data = new byte[width * height * 4];
        fill(data, width, height);

        using var image = Image.CreateFromData(width, height, false, Image.Format.Rgba8, data);
        Texture2D texture = ImageTexture.CreateFromImage(image);
        Cache[key] = texture;
        return texture;
    }

    public static void Px(byte[] data, int width, int x, int y,
                          int r, int g, int b, int a = 255)
    {
        if (x < 0 || y < 0 || x >= width || y >= data.Length / (width * 4))
            return;
        int offset = (y * width + x) * 4;
        data[offset] = (byte)r;
        data[offset + 1] = (byte)g;
        data[offset + 2] = (byte)b;
        data[offset + 3] = (byte)a;
    }

    /// <summary>实心矩形（含边界），与源版 `painter.bake_rect` 的 width=0 对应。</summary>
    public static void Rect(byte[] data, int width, int x, int y, int w, int h,
                            int r, int g, int b, int a = 255)
    {
        for (int row = y; row < y + h; row++)
        {
            for (int col = x; col < x + w; col++)
                Px(data, width, col, row, r, g, b, a);
        }
    }

    /// <summary>1px 描边，与源版 `bake_rect(..., width=n)` 对应（n 从外向内）。</summary>
    public static void FrameRect(byte[] data, int width, int x, int y, int w, int h,
                                 int r, int g, int b, int a = 255, int thickness = 1)
    {
        for (int i = 0; i < thickness; i++)
        {
            Rect(data, width, x + i, y + i, w - 2 * i, 1, r, g, b, a);
            Rect(data, width, x + i, y + h - 1 - i, w - 2 * i, 1, r, g, b, a);
            Rect(data, width, x + i, y + i, 1, h - 2 * i, r, g, b, a);
            Rect(data, width, x + w - 1 - i, y + i, 1, h - 2 * i, r, g, b, a);
        }
    }
}
