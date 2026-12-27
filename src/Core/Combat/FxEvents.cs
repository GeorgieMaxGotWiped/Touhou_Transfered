namespace TouhouTransfered.Core.Combat;

/// <summary>
/// 一次自机弹命中的视觉事件（源版 `BulletManager.queue_hit_fx` 的字段口径）。
///
/// 逻辑与画面解耦：命中/击破的结算照旧即时发生，这些短命特效只是「事后补画」，
/// 所以不会拖慢波次与碰撞节奏。
/// </summary>
public readonly struct HitFxEvent
{
    public HitFxEvent(double x, double y, double angle, double damage, double radius,
                      double strength, byte r, byte g, byte b, ICombatTarget target)
    {
        X = x;
        Y = y;
        Angle = angle;
        Damage = damage;
        Radius = radius;
        Strength = strength;
        R = r;
        G = g;
        B = b;
        Target = target;
    }

    public readonly double X;
    public readonly double Y;
    public readonly double Angle;
    public readonly double Damage;
    /// <summary>弹体实际显示半径（源版 visual_radius）。</summary>
    public readonly double Radius;
    public readonly double Strength;
    public readonly byte R;
    public readonly byte G;
    public readonly byte B;
    /// <summary>被打中的目标（给「白色剪影闪一下」用）。</summary>
    public readonly ICombatTarget Target;
}

/// <summary>一次清弹的视觉事件（源版 `queue_clear_fx`）：一圈向外推的涟漪。</summary>
public readonly struct ClearFxEvent
{
    public ClearFxEvent(double x, double y, double radius, int count, double delay,
                        byte r, byte g, byte b)
    {
        X = x;
        Y = y;
        Radius = radius;
        Count = count;
        Delay = delay;
        R = r;
        G = g;
        B = b;
    }

    public readonly double X;
    public readonly double Y;
    public readonly double Radius;
    public readonly int Count;
    public readonly double Delay;
    public readonly byte R;
    public readonly byte G;
    public readonly byte B;
}
