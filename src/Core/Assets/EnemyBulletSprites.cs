using System;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Assets;

/// <summary>
/// 敌弹的「弹种 → 图集槽位」映射，逐条对齐源版 settings.py 的
/// ENEMY_BULLET_SPRITE_MAP。
///
/// 这里只取默认格，渲染层再按弹色挑选图集中的原色变体。
/// </summary>
public static class EnemyBulletSprites
{
    /// <summary>ENEMY_BULLET_SPRITE_SCALE = TH08_SCALE：贴图按永夜抄同款占屏比例放大。</summary>
    public const double Scale = 1.5;

    public const string DefaultSlot = "g03_00";

    public static string SlotFor(BulletKind kind) => kind switch
    {
        BulletKind.Circle => "g03_00",   // 小玉：第 4 行（16x16）
        BulletKind.Dot => "dot0",        // 小圆点：左下角（8x8）
        BulletKind.Rice => "g04_00",     // 米弹：第 5 行
        BulletKind.Arrow => "g06_00",    // 针弹：第 7 行
        BulletKind.Scale => "g01_00",
        BulletKind.Knife => "g05_00",    // 苦无：第 6 行
        BulletKind.Big => "big0",        // 中玉：etama 第 8 行 32x32
        BulletKind.BigOrb => "big_orb0", // 大玉：bullet2 底部 64x64
        BulletKind.Laser => "laser0",    // 激光：laser1.png 256x16
        BulletKind.Beam => "g00_00",     // 光束沿用激光图案
        _ => DefaultSlot,
    };

    /// <summary>贴图默认朝上，需要转到运动方向的弹种（源版 _get_atlas_sprite 的 rotate 名单）。</summary>
    public static bool RotatesToHeading(BulletKind kind) =>
        kind is BulletKind.Rice or BulletKind.Arrow or BulletKind.Knife or BulletKind.Scale;
}
