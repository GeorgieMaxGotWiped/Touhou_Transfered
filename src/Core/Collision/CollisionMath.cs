using System;

namespace TouhouTransfered.Core.Collision;

/// <summary>
/// 碰撞检测，逐行对齐源版 src/engine/collision.py。
///
/// 全是纯函数、没有空间划分——源版就是这样。先 1:1 照抄；等基准显示瓶颈再优化，
/// 而且优化必须能一键关掉，保留这条暴力路径做对拍基线。
/// </summary>
public static class CollisionMath
{
    // 圆与椭圆的 16 点边缘采样固定不变（源版做成常量表，避免每次判定算 16 次三角函数）
    private static readonly (double X, double Y)[] EllipseSamples = BuildEllipseSamples();

    private static (double, double)[] BuildEllipseSamples()
    {
        var samples = new (double, double)[16];
        for (int i = 0; i < 16; i++)
        {
            double a = i * Math.PI * 2.0 / 16.0;
            samples[i] = (Math.Cos(a), Math.Sin(a));
        }
        return samples;
    }

    /// <summary>圆 vs 圆。注意是严格小于（相切不算命中），源版如此。</summary>
    public static bool CircleCircle(double x1, double y1, double r1, double x2, double y2, double r2)
    {
        double dx = x1 - x2;
        double dy = y1 - y2;
        double radius = r1 + r2;
        return dx * dx + dy * dy < radius * radius;
    }

    /// <summary>点到线段的最短距离（电网光束整条判定的基础）。</summary>
    public static double PointSegmentDistance(double px, double py,
                                              double x1, double y1, double x2, double y2)
    {
        double dx = x2 - x1;
        double dy = y2 - y1;
        double lengthSq = dx * dx + dy * dy;
        if (lengthSq <= 1e-9)
            return Math.Sqrt((px - x1) * (px - x1) + (py - y1) * (py - y1));

        double t = Math.Max(0.0, Math.Min(1.0, ((px - x1) * dx + (py - y1) * dy) / lengthSq));
        double cx = x1 + t * dx;
        double cy = y1 + t * dy;
        return Math.Sqrt((px - cx) * (px - cx) + (py - cy) * (py - cy));
    }

    /// <summary>圆 vs 轴对齐椭圆（16 点边缘采样；圆心在椭圆内直接命中）。</summary>
    public static bool CircleEllipse(double cx, double cy, double cr,
                                     double ex, double ey, double rx, double ry)
    {
        bool Inside(double px, double py)
        {
            double dx = (px - ex) / rx;
            double dy = (py - ey) / ry;
            return dx * dx + dy * dy <= 1.0;
        }

        if (Inside(cx, cy))
            return true;

        foreach ((double ux, double uy) in EllipseSamples)
        {
            if (Inside(cx + ux * cr, cy + uy * cr))
                return true;
        }

        return false;
    }

    /// <summary>点是否在矩形内（闭区间）。</summary>
    public static bool PointInRect(double px, double py, double rx, double ry, double rw, double rh)
        => px >= rx && px <= rx + rw && py >= ry && py <= ry + rh;

    /// <summary>矩形 vs 矩形。</summary>
    public static bool RectRect(double x1, double y1, double w1, double h1,
                                double x2, double y2, double w2, double h2)
        => x1 < x2 + w2 && x1 + w1 > x2 && y1 < y2 + h2 && y1 + h1 > y2;
}
