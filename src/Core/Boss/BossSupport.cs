using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

/// <summary>
/// 非符攻击函数，对齐源版 `non_spell_func(boss, bullet_manager, timer, player_x, player_y)`。
/// `timer` 是非符阶段的帧计数（不是全局帧）。
/// </summary>
public delegate void NonSpellPattern(BossEntity boss, BulletManager manager, int timer,
                                      double playerX, double playerY);

/// <summary>
/// Boss 的像素级判定蒙板（源版 `pygame.mask`）。
///
/// 源版是「子弹圆形蒙板 vs 贴图蒙板」做位图重叠，透明区域不参与判定——所以
/// Boss 的判定形状其实是立绘剪影，比圆形判定严得多。Core 只定义契约，
/// 蒙板数据由渲染层从贴图 alpha 生成（见 `Rendering/BossMaskImage.cs`）。
/// </summary>
public interface IBossMask
{
    /// <summary>贴图逻辑尺寸（已缩放到 sprite_height）。</summary>
    int Width { get; }
    int Height { get; }

    /// <summary>圆心 (centerX, centerY) 处的贴图蒙板是否与半径 br 的子弹圆重叠。</summary>
    bool OverlapCircle(double bulletX, double bulletY, double bulletRadius,
                       double centerX, double centerY);
}
