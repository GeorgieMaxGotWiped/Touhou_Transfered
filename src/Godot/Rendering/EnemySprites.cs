using System;
using System.Collections.Generic;
using Godot;
using TouhouTransfered.Core.Enemy;
using TouhouTransfered.Game.Assets;

namespace TouhouTransfered.Game.Rendering;

/// <summary>
/// 敌人贴图与判定盒。Core 层只记「贴图集名 + 目标高度」，这里把名字解析成
/// `assets/sprites/enemies/{set}.png`，并按源版 `_get_enemy_hitbox_radii` 的规则
/// 扫透明像素包围盒，回填到敌人身上。
/// </summary>
public static class EnemySprites
{
    private const byte AlphaThreshold = 32;

    private static readonly Dictionary<string, Texture2D?> Textures = new();
    private static readonly Dictionary<(string Set, int Height), (double Rx, double Ry)?> Hitboxes = new();

    public static string RelativePath(string set) => set.EndsWith(".png", StringComparison.Ordinal)
        ? set : $"sprites/enemies/{set}.png";

    public static Texture2D? Texture(string set)
    {
        if (set.Length == 0)
            return null;
        if (Textures.TryGetValue(set, out Texture2D? cached))
            return cached;

        Texture2D? texture = AssetLibrary.LoadTexture(RelativePath(set));
        Textures[set] = texture;
        return texture;
    }

    /// <summary>把判定盒半宽/半高填进敌人（源版 get_hitbox 第一次调用时算）。</summary>
    public static void ApplyHitbox(EnemyEntity enemy)
    {
        if (enemy.SpriteSetName.Length == 0 || enemy.SpriteHeight <= 0)
            return;
        if (enemy.HitboxHalfWidth > 0)
            return;

        (double Rx, double Ry)? radii = Hitbox(enemy.SpriteSetName, enemy.SpriteHeight);
        if (radii is { } r)
        {
            enemy.HitboxHalfWidth = r.Rx;
            enemy.HitboxHalfHeight = r.Ry;
        }
    }

    /// <summary>
    /// 按贴图不透明像素的包围盒给椭圆半轴（不含发光边缘）。
    /// 源版先等比缩到目标高度再扫，这里同样先 Resize 再扫，避免原始尺寸的差异。
    /// </summary>
    public static (double Rx, double Ry)? Hitbox(string set, double targetHeight)
    {
        int height = Math.Max(1, (int)Math.Round(targetHeight));
        var key = (set, height);
        if (Hitboxes.TryGetValue(key, out (double Rx, double Ry)? cached))
            return cached;

        (double, double)? result = null;
        Image? image = AssetLibrary.LoadImage(RelativePath(set));
        if (image != null)
        {
            int w = image.GetWidth();
            int h = image.GetHeight();
            if (h > 0)
            {
                int newW = Math.Max(1, (int)Math.Round(w * (double)height / h));
                if (newW != w || height != h)
                {
                    image.Resize(newW, height, Image.Interpolation.Bilinear);
                }

                int minX = newW, minY = height, maxX = -1, maxY = -1;
                for (int y = 0; y < height; y++)
                {
                    for (int x = 0; x < newW; x++)
                    {
                        if (image.GetPixel(x, y).A8 > AlphaThreshold)
                        {
                            minX = Math.Min(minX, x);
                            minY = Math.Min(minY, y);
                            maxX = Math.Max(maxX, x);
                            maxY = Math.Max(maxY, y);
                        }
                    }
                }

                if (maxX >= 0)
                    result = ((maxX - minX + 1) / 2.0, (maxY - minY + 1) / 2.0);
            }
        }

        Hitboxes[key] = result;
        return result;
    }
}
