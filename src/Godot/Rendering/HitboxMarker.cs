using System;
using Godot;
using TouhouTransfered.Core.Player;

namespace TouhouTransfered.Game.Rendering;

/// <summary>
/// 自机判定点：逐项对齐源版 `player.py::draw_hitbox`。
///
///   · 仅在低速（`player.focused`）时显示（按用户要求；源版白点常显，这里收窄）；
///   · 白实心点：半径 = round(hitbox_radius × 3)，默认 1.5×3=4.5 → Python 的
///     round(4.5) 取偶数为 4（不是 5）；
///   · 白点外 1px 红环（源版 COLOR_RED 255,48,48），半径与白点相同；
///   · 最外层 1px 绿色擦弹圈：半径 int(graze_radius)=37（源版 int(37.5)）。
///
/// 源版把这三样画在 1x 画布的弹幕层之上；这里用 ZIndex 3 复现同样的前后关系。
/// 自机周围那圈 6px 柔光不在这里画 —— 它由 BattleView 按整张自机剪影烘出来，
/// 垫在自机贴图下面。
/// </summary>
public partial class HitboxMarker : Node2D
{
    /// <summary>源版 PLAYER_HITBOX_DRAW_RADIUS_FACTOR：判定点绘制半径 = 判定半径 × 3。</summary>
    public const float DrawRadiusFactor = 3f;

    /// <summary>
    /// 当前判定半径（源版 `player.hitbox_radius`，会被 Maxor's Boots 之类的
    /// `hitbox_scale` 缩放）。判定圈画多大就跟着这个值走，不能画死常量。
    /// </summary>
    public float Radius = (float)PlayerState.DefaultHitboxRadius;

    /// <summary>低速（源版 `focused`）：画红环 + 绿色擦弹圈；高速时整个节点隐藏。</summary>
    public bool Focused;

    private static readonly Color White = new(1f, 1f, 1f);
    private static readonly Color Red = new(1f, 48f / 255f, 48f / 255f);
    private static readonly Color Green = new(48f / 255f, 1f, 128f / 255f);

    public override void _Draw()
    {
        // 源版：int(round(1.5 * 3))，Python 的 round 对 .5 取偶数 → 4；
        // 用 ToEven 保持同一口径（不能用 Godot 的 Mathf.Round，它是 .5 向上）。
        int dot = Math.Max(1, (int)Math.Round(Radius * DrawRadiusFactor,
                                              MidpointRounding.ToEven));

        // 源版 draw.circle(..., 0)：实心白点
        DrawCircle(Vector2.Zero, dot, White);

        if (!Focused)
            return;

        // 源版 draw.circle(..., 1)：1px 红环（半径与白点相同）
        DrawArc(Vector2.Zero, dot, 0f, Mathf.Tau, 32, Red, 1f, true);

        // 源版 draw.circle(..., 1)：绿色擦弹圈，半径 int(37.5)=37
        int graze = Math.Max(1, (int)PlayerState.GrazeRadius);
        DrawArc(Vector2.Zero, graze, 0f, Mathf.Tau, 128, Green, 1f, true);
    }
}
