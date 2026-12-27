using System;
using System.Collections.Generic;

namespace TouhouTransfered.Core.Player;

/// <summary>某一条固定弹的专属弹（源版 spec 里的 side / core 项）。</summary>
public sealed class ShotLineStyle
{
    /// <summary>贴图相对 assets 的路径；null = 用机体默认弹贴图。</summary>
    public string? Sprite;
    public double Angle;
    public int Size = 30;
    public double AimX;
    public double AimRange;
    public double TiltMult = 1.0;

    public ShotLineStyle Clone(double tiltMult) => new()
    {
        Sprite = Sprite,
        Angle = Angle,
        Size = Size,
        AimX = AimX,
        AimRange = AimRange,
        TiltMult = tiltMult,
    };
}

/// <summary>中间那条弹的专属弹（弓手的爆炸箭）。</summary>
public sealed class ShotCenterSpec
{
    public string Sprite = string.Empty;
    public double Angle = 45;
    public double ClearRadius;
    public int Interval;
}

/// <summary>瞬发烟花射线参数（魔法使）。</summary>
public sealed class ShotRaySpec
{
    public string Sprite = string.Empty;
    public int Size = 30;
    public double Length;
    public double Tilt;
    public int Frames = 8;
    public int Interval;
    public double DamageMult = 1.0;

    public ShotRaySpec Clone() => (ShotRaySpec)MemberwiseClone();
}

/// <summary>
/// 四台自机的弹幕差分，逐字段对齐源版 settings.py 的 PLAYER_CHARACTER_SHOTS
/// 与 player_shot_* 系列函数。
///
/// 物品加成（Loving / Terminator / Spirit Bow 等）不在这里——它们属于 M3 的经济系统，
/// 本层只负责「机体原生弹幕」。等物品系统接入时，把加成作为参数传进 Fire()，
/// 不要改写这张表。
/// </summary>
public sealed class PlayerShotSpec
{
    public string Key = "frozen_blaze";

    public int LineBase = 1;
    public int LineStep = 1;
    public int LineMax = 3;

    public double TiltStep = 2.25;
    public double FocusTiltMult = 1.0;
    public double? FocusTiltStep;
    public double XStep = 10.0;

    public bool Pierce;
    public bool Tracking = true;
    public int TrackingColumns = 1;
    public double TrackingSpan = 36.0;
    public double TrackingArc = 100.0;
    public double TrackingDamageMult = 1.0;

    /// <summary>整体伤害系数（乘在每一发自机弹上）。</summary>
    public double DamageMult = 1.0;

    /// <summary>条数 → (横向次序, 倾角倍率) 的例外表（冰焰的 2 条是 ±10 落点、±1 倍倾角）。</summary>
    public Dictionary<int, (double[] Offsets, double[] Tilts)> Layouts = new();

    public ShotLineStyle? Side;
    public ShotLineStyle? Core;
    public ShotCenterSpec? Center;
    public ShotRaySpec? Ray;

    // ---- 源版 settings.py 的几何常量 ----
    public const double SpawnRadius = 34.0;
    public const double SpawnArc = 150.0;
    public const double BulletSpeed = 12.0;
    public const double TiltVy = -11.96;
    public const double TankXStep = 36.0;
    public const double TankFocusTilt = 2.0;
    public const double MageSideSize = 36;
    public const double MageSideTiltMult = 2.0;
    public const double MageBatSize = 30;
    public const double MageBatAimVx = 3.2;
    public const double MageBatAimRange = 32.0;
    public const double ExplosiveClearRadius = 34.0;
    public const int ExplosiveInterval = 240;

    /// <summary>源版 `player_shot_lines`：每条固定弹的 (横向次序, 倾角°) 。</summary>
    public (double Dx, double TiltDeg)[] Lines(int count, bool focused)
    {
        count = Math.Max(1, count);
        double step = TiltStep;

        double[] offsets;
        double[] tilts;
        if (Layouts.TryGetValue(count, out (double[] Offsets, double[] Tilts) layout))
        {
            (offsets, tilts) = layout;
        }
        else
        {
            double mid = (count - 1) / 2.0;
            double xStep = XStep;
            offsets = new double[count];
            tilts = new double[count];
            for (int i = 0; i < count; i++)
            {
                offsets[i] = (i - mid) * xStep;
                tilts[i] = i - mid;
            }
        }

        if (focused)
        {
            // 机体可以单独给低速夹角（重装用它把左右两条朝中线稍微收一点）
            if (FocusTiltStep.HasValue)
                step = FocusTiltStep.Value;
            else
                step *= FocusTiltMult;
        }

        var result = new (double, double)[count];
        for (int i = 0; i < count; i++)
        {
            ShotLineStyle? style = LineStyleOf(i, count);
            double mult = style?.TiltMult ?? 1.0;
            result[i] = (offsets[i], tilts[i] * step * mult);
        }

        return result;
    }

    /// <summary>源版 `player_shot_spawn_offsets`：固定弹出生点落在自机上方一段圆弧上。</summary>
    public (double Dx, double Dy)[] SpawnOffsets(int count, bool focused = false)
    {
        count = Math.Max(1, count);
        double radius = Math.Max(0.0, SpawnRadius);
        double arc = Math.Min(180.0, Math.Max(0.0, SpawnArc));
        if (count == 1 || arc <= 0.0)
            return new[] { (0.0, -radius) };

        double start = (-90.0 - arc / 2.0) * Math.PI / 180.0;
        double step = arc * Math.PI / 180.0 / (count - 1);
        var points = new (double, double)[count];
        for (int i = 0; i < count; i++)
        {
            double a = start + i * step;
            points[i] = (Math.Cos(a) * radius, Math.Sin(a) * radius);
        }

        return points;
    }

    /// <summary>源版 `player_shot_count`：条数随火力阶段提升。</summary>
    public int Count(int powerLevel, int extra = 0)
    {
        double top = LineMax;
        return (int)Math.Max(1, Math.Min(top, LineBase + (double)LineStep * powerLevel + extra));
    }

    public PlayerShotSpec Clone() => (PlayerShotSpec)MemberwiseClone();

    /// <summary>
    /// 源版 Terminator 前缀的覆盖口径（`menu._player_shoot` 里那段 `dict(spec, ...)`）：
    /// 高速 4.5° / 低速 0.5°，低速倍率归 1、机体的低速专属夹角作废，
    /// side / core 的逐条夹角倍率也一起顶掉——否则装了它以后还有弹条走机体自己那套。
    /// </summary>
    public PlayerShotSpec WithoutTiltVariation(bool focused)
    {
        PlayerShotSpec copy = Clone();
        copy.TiltStep = focused ? 0.5 : 4.5;
        copy.FocusTiltMult = 1.0;
        copy.FocusTiltStep = null;
        copy.Side = Side?.Clone(1.0);
        copy.Core = Core?.Clone(1.0);
        return copy;
    }

    /// <summary>源版 `player_shot_velocity`：倾角 0 = 笔直向上。</summary>
    public static (double Vx, double Vy) Velocity(double tiltDeg)
    {
        if (Math.Abs(tiltDeg) < 1e-6)
            return (0.0, -BulletSpeed);
        return (Math.Tan(tiltDeg * Math.PI / 180.0) * 12.0, TiltVy);
    }

    /// <summary>源版 `_line_style_of`：3 条起才有翼弹，2 条与 1 条时那条算核心。</summary>
    public ShotLineStyle? LineStyleOf(int index, int count)
    {
        if (Side == null && Core == null)
            return null;

        double mid = (count - 1) / 2.0;
        bool isSide = count >= 3 && Math.Abs(index - mid) >= mid - 1e-6;
        return isSide ? Side : Core;
    }

    /// <summary>源版 `player_shot_center_index`：倾角最接近 0 的那条（偶数条取靠左）。</summary>
    public int CenterIndex(int count, bool focused)
    {
        (double Dx, double TiltDeg)[] lines = Lines(count, focused);
        int best = 0;
        double bestKey = double.MaxValue;
        for (int i = 0; i < lines.Length; i++)
        {
            double key = Math.Abs(lines[i].TiltDeg);
            if (key < bestKey - 1e-12)
            {
                bestKey = key;
                best = i;
            }
        }

        return best;
    }

    /// <summary>源版 `player_shot_tracking_offsets`：追踪弹各列横向偏移。</summary>
    public double[] TrackingOffsets(int count)
    {
        count = Math.Max(1, count);
        if (count == 1)
            return new[] { 0.0 };

        double start = -TrackingSpan / 2.0;
        double step = TrackingSpan / (count - 1);
        var result = new double[count];
        for (int i = 0; i < count; i++)
            result[i] = start + i * step;
        return result;
    }

    /// <summary>源版 `player_shot_tracking_heading`：第 index 列追踪弹的初始航向。</summary>
    public double TrackingHeading(int index, int count)
    {
        count = Math.Max(1, count);
        if (count == 1)
            return -Math.PI / 2.0;

        double arc = Math.Max(0.0, Math.Min(180.0, TrackingArc));
        double start = -Math.PI / 2.0 - arc * Math.PI / 180.0 / 2.0;
        double step = arc * Math.PI / 180.0 / (count - 1);
        return start + Math.Max(0, Math.Min(count - 1, index)) * step;
    }

    public (double Vx, double Vy) TrackingVelocity(int index, int count)
    {
        double heading = TrackingHeading(index, count);
        return (Math.Cos(heading) * BulletSpeed, Math.Sin(heading) * BulletSpeed);
    }

    /// <summary>源版 `player_shot_ray_offsets`：圆弧最外侧两点 + 正上方一点（左/中/右）。</summary>
    public (double Dx, double Dy)[] RayOffsets(int count, bool focused = false)
    {
        (double Dx, double Dy)[] points = SpawnOffsets(Math.Max(3, count), focused);
        var top = (0.0, -Math.Max(0.0, SpawnRadius));
        if (count < 3)
            return new[] { top };
        return new[] { points[0], top, points[^1] };
    }

    /// <summary>源版 `player_shot_ray_heading`：dx=0 笔直向上，两侧按 dx 符号朝外斜。</summary>
    public double RayHeading(double dx)
    {
        double tilt = Ray == null ? 0.0 : Ray.Tilt;
        tilt = tilt * Math.PI / 180.0;
        double sign = dx > 0 ? 1.0 : (dx < 0 ? -1.0 : 0.0);
        return -Math.PI / 2.0 + tilt * sign;
    }

    private static Dictionary<int, (double[], double[])> Layout(
        params (int Count, double[] Offsets, double[] Tilts)[] entries)
    {
        var map = new Dictionary<int, (double[], double[])>();
        foreach ((int count, double[] offsets, double[] tilts) in entries)
            map[count] = (offsets, tilts);
        return map;
    }

    /// <summary>四台自机的弹幕差分表（源版 PLAYER_CHARACTER_SHOTS）。</summary>
    public static PlayerShotSpec Get(string? key)
    {
        string normalized = Normalize(key);
        return normalized switch
        {
            "mage" => Mage(),
            "archer" => Archer(),
            "tank" => Tank(),
            _ => FrozenBlaze(),
        };
    }

    public static string Normalize(string? key) => (key ?? "frozen_blaze").ToLowerInvariant() switch
    {
        "mage" or "magician" or "魔法使" => "mage",
        "archer" or "弓手" => "archer",
        "tank" or "重装" => "tank",
        _ => "frozen_blaze",
    };

    private static PlayerShotSpec FrozenBlaze() => new()
    {
        Key = "frozen_blaze",
        LineBase = 1,
        LineStep = 1,
        LineMax = 3,
        TiltStep = 2.25,
        FocusTiltMult = 1.0,
        Pierce = false,
        Tracking = true,
        TrackingColumns = 2,
        TrackingDamageMult = 0.5,
        DamageMult = 1.0,
        Layouts = Layout(
            (1, new[] { 0.0 }, new[] { 0.0 }),
            (2, new[] { -10.0, 10.0 }, new[] { -1.0, 1.0 }),
            (3, new[] { -10.0, 0.0, 10.0 }, new[] { -1.0, 0.0, 1.0 })),
    };

    private static PlayerShotSpec Mage() => new()
    {
        Key = "mage",
        LineBase = 1,
        LineStep = 2,
        LineMax = 5,
        TiltStep = 2.25 * 2,
        FocusTiltMult = 1.0,
        Pierce = true,
        Tracking = false,
        DamageMult = 0.85,
        Side = new ShotLineStyle
        {
            Sprite = null,          // 两翼：机体默认冰弹贴图，只是大一圈
            Size = (int)MageSideSize,
            TiltMult = MageSideTiltMult,
        },
        Core = new ShotLineStyle
        {
            Sprite = "Bat.gif",     // 中间三条：蝙蝠，还会朝自机所在 x 横移
            Size = (int)MageBatSize,
            AimX = MageBatAimVx,
            AimRange = MageBatAimRange,
        },
        Ray = new ShotRaySpec
        {
            Sprite = "firework.gif",
            Size = 14,
            Length = 600.0,
            Tilt = 6.0,
            Frames = 6,
            Interval = 12,
            DamageMult = 3.0,
        },
    };

    private static PlayerShotSpec Archer() => new()
    {
        Key = "archer",
        LineBase = 1,
        LineStep = 2,
        LineMax = 5,
        TiltStep = 2.25 * 2,
        FocusTiltMult = 0.5,
        Pierce = false,
        Tracking = false,
        DamageMult = 1.2,
        Center = new ShotCenterSpec
        {
            Sprite = "Explosive_Arrow.png",
            Angle = 45,
            ClearRadius = ExplosiveClearRadius,
            Interval = ExplosiveInterval,
        },
    };

    private static PlayerShotSpec Tank() => new()
    {
        Key = "tank",
        LineBase = 1,
        LineStep = 1,
        LineMax = 3,
        TiltStep = 0.0,
        FocusTiltStep = -TankFocusTilt,   // 低速时左右两条朝中线稍微收
        XStep = TankXStep,
        Pierce = true,
        Tracking = true,
        TrackingColumns = 2,
        TrackingDamageMult = 0.5,
        DamageMult = 0.7,
    };
}
