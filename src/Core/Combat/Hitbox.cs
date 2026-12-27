using System;
using TouhouTransfered.Core.Collision;

namespace TouhouTransfered.Core.Combat;

/// <summary>
/// 目标的判定盒，对齐源版两种形状：
///   • 小怪 —— 贴合贴图的**轴对齐椭圆**（半宽/半高不等）
///   • 无贴图对象 / Boss 回退 —— **圆**（半宽 = 半高）
///
/// 源版 `get_hitbox()` 返回的是 `(x, y, 半宽, 半高)` 或 `(x, y, 半径)`，两种长度
/// 混在一个 tuple 里靠 len() 区分；这里用 Rx/Ry 统一表示，圆就是 Rx == Ry。
/// </summary>
public readonly struct Hitbox
{
    public Hitbox(double x, double y, double rx, double ry)
    {
        X = x;
        Y = y;
        Rx = rx;
        Ry = ry;
    }

    public double X { get; }
    public double Y { get; }
    public double Rx { get; }
    public double Ry { get; }

    public static Hitbox Circle(double x, double y, double r) => new(x, y, r, r);

    public static Hitbox Ellipse(double x, double y, double rx, double ry) => new(x, y, rx, ry);

    /// <summary>是否退化成正圆：源版无贴图时走圆形判定，这里据此选函数。</summary>
    public bool IsCircle => Math.Abs(Rx - Ry) < 1e-9;

    /// <summary>圆（子弹）vs 本判定盒。</summary>
    public bool HitCircle(double bx, double by, double br)
        => IsCircle
            ? CollisionMath.CircleCircle(bx, by, br, X, Y, Rx)
            : CollisionMath.CircleEllipse(bx, by, br, X, Y, Rx, Ry);

    public Hitbox MovedTo(double x, double y) => new(x, y, Rx, Ry);
}
