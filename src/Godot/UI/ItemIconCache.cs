using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.UI;

/// <summary>
/// 物品图标缓存 + 居中绘制。三处界面（出征 / 休整 / Boss 奖励）共用同一套
/// 「先查 _generated 再回退 items/」的加载口径（源版 `draw_item_icon` 的等价物）。
/// </summary>
public static class ItemIconCache
{
    private static readonly Dictionary<string, Texture2D?> Cache = new();

    public static Texture2D? Get(string itemId)
    {
        if (Cache.TryGetValue(itemId, out Texture2D? cached))
            return cached;

        // 源版图标里有不少「扩展名 png、内容却是 WebP/APNG」的冒名文件，
        // Godot 按扩展名解码会失败；tools/prepare_assets.py 已把它们抽成
        // assets/_generated/items/<id>.png，优先读那一份。
        Texture2D? texture = null;
        string normalized = $"_generated/items/{itemId}.png";
        if (AssetLibrary.Exists(normalized))
            texture = AssetLibrary.LoadTexture(normalized);
        if (texture == null && AssetLibrary.Exists($"items/{itemId}.png"))
            texture = AssetLibrary.LoadTexture($"items/{itemId}.png");

        Cache[itemId] = texture;
        return texture;
    }

    /// <summary>在 box 内等比缩放居中绘制（padding 为逻辑像素内边距）。</summary>
    public static void Draw(Control c, PresentRect r, string itemId, Rect2 box, float padding = 0f)
    {
        Texture2D? texture = Get(itemId);
        if (texture == null)
            return;

        float inner = Math.Min(box.Size.X, box.Size.Y) - padding * 2f;
        if (inner <= 0f)
            return;

        float scale = Math.Min(inner / texture.GetWidth(), inner / texture.GetHeight());
        float w = texture.GetWidth() * scale;
        float h = texture.GetHeight() * scale;
        c.DrawTextureRect(texture,
            UiDraw.Rect(r, box.Position.X + (box.Size.X - w) / 2f,
                        box.Position.Y + (box.Size.Y - h) / 2f, w, h), false);
    }
}
