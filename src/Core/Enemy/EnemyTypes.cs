namespace TouhouTransfered.Core.Enemy;

/// <summary>移动模式，对齐源版 `Enemy.move_pattern` 的字符串取值。</summary>
public enum MovePattern
{
    Static,
    Linear,
    Sin,
    Strafe,
    Descend,
}

/// <summary>基础射击模式，对齐源版 `Enemy.shoot_pattern`。</summary>
public enum ShootPattern
{
    None,
    Aimed,
    Spread,
    Circle,
}

/// <summary>顶部入场阶段，对齐源版 `Enemy.drop_phase`（None / dive / slow）。</summary>
public enum DropPhase
{
    None,
    Dive,
    Slow,
}

/// <summary>敌机被击破时的消弹策略。</summary>
public enum EnemyDeathCancelMode
{
    /// <summary>默认：清除周围 Size × 1.5 内的敌弹（与原版小怪一致）。</summary>
    LocalRadius,
    /// <summary>东方普通杂兵：击破时不自动消弹。</summary>
    None,
    /// <summary>东方精英敌机：击破时清除归属于自己的全部敌弹。</summary>
    OwnedBullets,
    /// <summary>东方大型守卫/大妖精：击破时清除归属全弹并附带大半径局部消弹。</summary>
    OwnedAndRadius,
}

/// <summary>源版 cfg.COLOR_* 中敌人会用到的几个（绘制本体/血条用）。</summary>
public static class EnemyColors
{
    public static readonly Bullets.BulletColor Red = new(255, 48, 48);
    public static readonly Bullets.BulletColor Blue = new(48, 192, 255);
    public static readonly Bullets.BulletColor Green = new(48, 255, 128);
    public static readonly Bullets.BulletColor Purple = new(192, 64, 255);
    public static readonly Bullets.BulletColor Orange = new(255, 160, 48);
    public static readonly Bullets.BulletColor Teal = new(96, 224, 200);
}
