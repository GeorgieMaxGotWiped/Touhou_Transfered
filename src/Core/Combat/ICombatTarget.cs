namespace TouhouTransfered.Core.Combat;

using TouhouTransfered.Core.Bullets;

/// <summary>命中来源：源版 Boss.take_damage(..., source="main"/"homing")。</summary>
public enum DamageSource
{
    Main,
    Homing,
}

/// <summary>
/// 被自机弹打的东西（小怪、道中 Boss、Boss、可击破大玉）。
///
/// 只暴露碰撞结算真正用到的四件事：活没活、判定盒、逐点判定、掉血。
/// 源版判定里 Boss 会拿贴图 Mask 逐像素比对，那属于具体实现——
/// 这里留成虚方法，Boss 自己覆盖 `CollidesWithBullet` 即可，
/// 碰撞系统不需要知道目标到底是小怪还是 Boss。
/// </summary>
public interface ICombatTarget
{
    bool Alive { get; }

    Hitbox Hitbox { get; }

    /// <summary>
    /// 粗筛用的半宽/半高。小怪就是判定盒本身；Boss 的 Mask 判定可能超出
    /// `get_hitbox()` 的圆形半径，源版给的是整个战斗区，这里同样放宽。
    /// </summary>
    double BroadHalfWidth => Hitbox.Rx;
    double BroadHalfHeight => Hitbox.Ry;

    /// <summary>子弹圆心落在 (bx, by)、半径 br 时是否命中。默认按判定盒。</summary>
    bool CollidesWithBullet(double bx, double by, double br) => Hitbox.HitCircle(bx, by, br);

    /// <summary>扣血，返回是否被击破（源版 `take_damage` 的返回值）。</summary>
    bool TakeDamage(double amount, DamageSource source);

    /// <summary>
    /// 命中火花 / 击破特效的主题色（源版 `bullet_color`，缺省退回 `color`）。
    /// 只影响画面，不参与结算。
    /// </summary>
    BulletColor FxColor => BulletColor.White;

    /// <summary>击破特效用的贴图集名与目标高度（源版 `_get_enemy_art`）。</summary>
    string FxSpriteSet => string.Empty;
    double FxSpriteHeight => 0.0;
}
