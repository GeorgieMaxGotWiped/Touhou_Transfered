using System;

namespace TouhouTransfered.Core.Bullets;

// 以可见线段为准，绘制和命中检测共用起点、长度和半宽。
internal readonly record struct LaserSpan(double X, double Y, double Length, double Radius);

internal static class LaserMotion
{
    public static double Ease(double progress)
    {
        double t = Math.Clamp(progress, 0, 1);
        return t * t * (3 - 2 * t);
    }

    // age 从 0 起算。首尾先拉伸长度，再平滑展开宽度。
    public static double Reach(int age, int duration, int ramp) =>
        Ease(Math.Min(age + 1, duration - age) / (double)ramp);

    public static void SetBeam(BulletEntity beam, double length, double reach)
    {
        beam.BeamLength = beam.RayLength = length * reach;
        beam.CollisionRadius = beam.Radius * Math.Sqrt(reach);
    }

    public static LaserSpan Segment(BulletEntity b)
    {
        if (b.Kind == BulletKind.Beam)
            return new(b.X, b.Y, b.BeamLength > 0 ? b.BeamLength : b.RayLength, b.CollisionRadius);

        // 飞行激光的头尾分别穿越场边。只保留场内部分，短弦上可能两端同时被裁剪。
        double half = b.LaserHalfLength;
        double tail = -half, head = half;
        if (b.LaserExitDistance > 0)
        {
            tail = Math.Max(tail, half + b.LaserMargin - b.LaserTravelDistance);
            head = Math.Min(head, b.LaserExitDistance - b.LaserTravelDistance - b.LaserMargin - half);
        }
        double length = Math.Max(0, head - tail);
        double width = Math.Sqrt(Ease(length / Math.Max(1, half * .65)));
        return new(b.X + Math.Cos(b.Angle) * tail, b.Y + Math.Sin(b.Angle) * tail,
            length, b.CollisionRadius * width);
    }
}
