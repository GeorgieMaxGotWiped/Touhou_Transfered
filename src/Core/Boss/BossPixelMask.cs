using System;
using TouhouTransfered.Core.Config;

namespace TouhouTransfered.Core.Boss;

public class BossPixelMask : IBossMask
{
    private readonly bool[] _bits;

    private readonly int _opaqueMinX;
    private readonly int _opaqueMinY;
    private readonly int _opaqueMaxX;
    private readonly int _opaqueMaxY;

    public BossPixelMask(int width, int height, bool[] bits)
    {
        Width = width;
        Height = height;
        _bits = bits;

        // 不透明像素的包围盒：先拿它粗筛，能挡掉大部分明显不重叠的子弹
        _opaqueMinX = width;
        _opaqueMinY = height;
        _opaqueMaxX = -1;
        _opaqueMaxY = -1;
        for (int y = 0; y < height; y++)
        {
            for (int x = 0; x < width; x++)
            {
                if (!bits[y * width + x])
                    continue;
                _opaqueMinX = Math.Min(_opaqueMinX, x);
                _opaqueMinY = Math.Min(_opaqueMinY, y);
                _opaqueMaxX = Math.Max(_opaqueMaxX, x);
                _opaqueMaxY = Math.Max(_opaqueMaxY, y);
            }
        }
    }

    public int Width { get; }
    public int Height { get; }

    public bool this[int x, int y]
        => x >= 0 && y >= 0 && x < Width && y < Height && _bits[y * Width + x];    /// <summary>
    /// 对齐源版 `Boss.collides_with_bullet`：
    /// 把「半径 round(br) 的实心圆蒙板」按整数偏移叠到贴图蒙板上取重叠。
    /// </summary>
    public bool OverlapCircle(double bulletX, double bulletY, double bulletRadius,
                              double centerX, double centerY)
    {
        double left = centerX - Width / 2.0;
        double top = centerY - Height / 2.0;

        if (_opaqueMaxX < 0)
            return false;

        // 不透明像素的包围盒提前排除（比整张图小得多）
        double opaqueLeft = left + _opaqueMinX;
        double opaqueTop = top + _opaqueMinY;
        double opaqueRight = left + _opaqueMaxX;
        double opaqueBottom = top + _opaqueMaxY;
        if (!(opaqueLeft - bulletRadius <= bulletX && bulletX <= opaqueRight + bulletRadius
              && opaqueTop - bulletRadius <= bulletY && bulletY <= opaqueBottom + bulletRadius))
        {
            return false;
        }

        int r = Math.Max(1, (int)Math.Round(bulletRadius));
        int c = r + 1;
        int offsetX = (int)Math.Round(bulletX - c - left);
        int offsetY = (int)Math.Round(bulletY - c - top);

        int size = r * 2 + 2;
        for (int py = 0; py < size; py++)
        {
            int dy = py - c;
            for (int px = 0; px < size; px++)
            {
                int dx = px - c;
                if (dx * dx + dy * dy > r * r)
                    continue;
                if (this[offsetX + px, offsetY + py])
                    return true;
            }
        }

        return false;
    }

    internal static string ResolvePath(string relative, string artSet, Func<string, bool> exists)
    {
        const string newFolder = "sprites/bosses/new/";
        if (artSet is not ("another" or GameConfig.LatestArtSet) ||
            !relative.StartsWith(newFolder, StringComparison.Ordinal))
            return relative;

        // 按素材的实际文件名匹配，兼容区分大小写的文件系统。
        string filename = AlternateFilename(relative[newFolder.Length..]);
        if (artSet == GameConfig.LatestArtSet)
        {
            const string poseFolder = "sprites/bosses/5th-pose-preview/";
            const string necronRevision = poseFolder + "Necron-v3.png";
            if (filename == "Necron.png" && exists(necronRevision))
                return necronRevision;

            string poseRevision = poseFolder + filename;
            if (exists(poseRevision))
                return poseRevision;
        }

        string alternate = $"sprites/bosses/{artSet}/{filename}";
        return exists(alternate) ? alternate : relative;
    }

    internal static string AlternateFilename(string filename) => filename switch
    {
        "End_Stone_Protector.png" => "end_stone_protector.png",
        "Ender_Dragon.png" => "ender_dragon.png",
        "Storm.png" => "storm.png",
        "The_Watcher.png" => "watcher.png",
        "Thorn.png" => "thorn.png",
        _ => filename,
    };
}
