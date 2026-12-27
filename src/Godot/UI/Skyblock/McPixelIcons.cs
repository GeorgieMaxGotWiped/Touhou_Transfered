using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Core.Display;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.UI;

/// <summary>
/// 原版 Minecraft / Hypixel SkyBlock UI 图标与半透明染色玻璃板，
/// 统一从 `assets/gui/mc_icons/*.png` 加载（64×64 最近邻高清预放大）。
/// </summary>
public static class McPixelIcons
{
    private static readonly Dictionary<string, string> Aliases = new(StringComparer.Ordinal)
    {
        ["glass_black"] = "pane_black",
        ["glass_gray"] = "pane_lightgray",
        ["glass_red"] = "pane_red",
        ["glass_lime"] = "pane_lime",
    };

    private static readonly Dictionary<string, Texture2D?> Cache = new(StringComparer.Ordinal);

    public static Texture2D? Get(string name)
    {
        if (string.IsNullOrEmpty(name))
            return null;

        string canonical = Aliases.TryGetValue(name, out string? mapped) ? mapped : name;
        if (Cache.TryGetValue(canonical, out Texture2D? cached))
            return cached;

        string relPath = $"gui/mc_icons/{canonical}.png";
        Texture2D? texture = AssetLibrary.Exists(relPath) ? AssetLibrary.LoadTexture(relPath) : null;
        Cache[canonical] = texture;
        return texture;
    }

    /// <summary>在 box 内等比缩放居中绘制原版像素图标。</summary>
    public static void Draw(Control c, PresentRect r, string iconName, Rect2 box,
                            float padding = 0f, Color? modulate = null)
    {
        Texture2D? texture = Get(iconName);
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
                        box.Position.Y + (box.Size.Y - h) / 2f, w, h),
            false, modulate ?? Colors.White);
    }
}
