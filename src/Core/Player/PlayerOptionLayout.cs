using System;
using System.Collections.Generic;

namespace TouhouTransfered.Core.Player;

/// <summary>悬浮发弹物品（子机 / Option）所属的武器槽类型。</summary>
public enum PlayerOptionKind
{
    Primary,
    Secondary,
    Tracking,
}

/// <summary>计算自机悬浮发弹物品所需的输入快照（纯 Core，无 Godot 依赖）。</summary>
public struct PlayerOptionInput
{
    public string CharacterKey;
    public int Power;
    public bool Focused;
    public int FixedBulletAdd;
    public int TrackingBulletAdd;
    public bool Terminator;
    public bool UseCharacterAbilities;
    public bool ExplosiveReady;
    public int AxeStacks;
}

/// <summary>单个悬浮发弹物品（子机 / Option）的布局与视觉描述。</summary>
public readonly record struct PlayerOptionSlot(
    int Id,
    string SpritePath,
    double OffsetX,
    double OffsetY,
    double AimTiltDeg,
    double BaseAngleDeg,
    double Size,
    bool FlipH,
    bool GlowPulse,
    PlayerOptionKind Kind);

/// <summary>
/// 四台自机的悬浮发弹物品（东方原作子机 / Options）阵型布局表。
///
/// 职责：
///   1) 统一决定「每条固定弹 / 每列追踪弹」的出生点（正式战斗与渲染共用）；
///   2) 为每条发射轨道映射对应的 Skyblock 武器/使魔贴图、转正角与对称翻转；
///   3) 随火力、高低速（Shift）与装备词条动态增减并收束阵型。
/// </summary>
public static class PlayerOptionLayout
{
    public const string FrozenScytheSprite = "sprites/self/options/frozen_scythe.png";
    public const string SpiritSceptreSprite = "sprites/self/options/spirit_sceptre.png";
    public const string HyperionSprite = "sprites/self/Hyperion.png";
    public const string TerminatorSprite = "items/terminator.png";
    public const string JujuShortbowSprite = "sprites/self/options/juju_shortbow.png";
    public const string AxeOfTheShreddedSprite = "sprites/self/options/axe_of_the_shredded.png";
    public const string SoulWhipSprite = "sprites/self/options/soul_whip.png";
    public const string SpiritBowSprite = "items/spirit_bow.png";
    public const string BlazePetSprite = "sprites/self/options/blaze_pet.png";

    private const double BaseYShift = -8.0;

    /// <summary>
    /// 固定弹出生点（相对 `(PlayerX, PlayerY - 8.0)`）。
    /// 对拍或非低速保持源版 `SpawnOffsets`；正式战斗低速时各机体适度向中轴前收。
    /// </summary>
    public static (double Dx, double Dy)[] FixedSpawnOffsets(
        PlayerShotSpec spec, int count, bool focused, bool useCharacterAbilities)
    {
        if (!useCharacterAbilities || !focused)
            return spec.SpawnOffsets(count, focused);

        return spec.Key switch
        {
            "mage" => ArcOffsets(count, 34.0, 110.0, 0.0),
            "archer" or "frozen_blaze" => ArcOffsets(count, 32.0, 100.0, -2.0),
            "tank" => ArcOffsets(count, 32.0, 108.0, -2.0),
            _ => spec.SpawnOffsets(count, focused),
        };
    }

    /// <summary>
    /// 追踪弹出生点（相对 `(PlayerX, PlayerY - 8.0)`，用于正式战斗）。
    /// 高速分布于侧下翼避开主体与判定点，低速收拢为前收锋矢阵。
    /// </summary>
    public static (double Dx, double Dy)[] TrackingSpawnOffsets(
        int trackCount, bool focused, bool useCharacterAbilities)
    {
        trackCount = Math.Max(1, trackCount);
        if (!useCharacterAbilities)
        {
            var fallback = new (double Dx, double Dy)[trackCount];
            double span = trackCount == 1 ? 0.0 : 36.0;
            for (int i = 0; i < trackCount; i++)
            {
                double x = trackCount == 1 ? 0.0 : -span / 2.0 + span * i / (trackCount - 1);
                fallback[i] = (x, -4.0);
            }
            return fallback;
        }

        if (!focused)
        {
            return trackCount switch
            {
                1 => new[] { (0.0, -14.0) },
                2 => new[] { (-32.0, 18.0), (32.0, 18.0) },
                3 => new[] { (-34.0, 18.0), (0.0, -14.0), (34.0, 18.0) },
                _ => TrackingArc(trackCount, 36.0, 18.0, 28.0),
            };
        }

        return trackCount switch
        {
            1 => new[] { (0.0, -14.0) },
            2 => new[] { (-18.0, -6.0), (18.0, -6.0) },
            3 => new[] { (-18.0, -6.0), (0.0, -14.0), (18.0, -6.0) },
            _ => TrackingArc(trackCount, 24.0, -6.0, -14.0),
        };
    }

    /// <summary>计算当前帧应当展示的所有悬浮发弹物品槽位。</summary>
    public static IReadOnlyList<PlayerOptionSlot> Compute(in PlayerOptionInput input)
    {
        string key = PlayerShotSpec.Normalize(input.CharacterKey);
        PlayerShotSpec spec = PlayerShotSpec.Get(key);

        if (input.UseCharacterAbilities)
        {
            var ctx = new PlayerShotContext
            {
                Power = input.Power,
                Focused = input.Focused,
                FixedBulletAdd = input.FixedBulletAdd,
                TrackingBulletAdd = input.TrackingBulletAdd,
                Terminator = input.Terminator,
                UseCharacterAbilities = true,
            };
            spec = PlayerShotEmitter.ApplyCharacterAbilities(spec, ctx);
        }

        if (input.Terminator)
            spec = spec.WithoutTiltVariation(input.Focused);

        int lines = PlayerShotEmitter.FixedLineCount(spec, input.Power, input.FixedBulletAdd, input.UseCharacterAbilities);
        (double Dx, double Dy)[] spawn = FixedSpawnOffsets(spec, lines, input.Focused, input.UseCharacterAbilities);
        (double Dx, double TiltDeg)[] lineInfo = spec.Lines(lines, input.Focused);

        var result = new List<PlayerOptionSlot>(lines + 4);

        switch (key)
        {
            case "mage":
                BuildMage(result, spec, lines, spawn, lineInfo, input);
                break;
            case "archer":
                BuildArcher(result, spec, lines, spawn, lineInfo, input);
                break;
            case "tank":
                BuildTank(result, spec, lines, spawn, lineInfo, input);
                break;
            default:
                BuildFrozenBlaze(result, spec, lines, spawn, lineInfo, input);
                break;
        }

        return result;
    }

    private static void BuildMage(
        List<PlayerOptionSlot> dst,
        PlayerShotSpec spec,
        int lines,
        (double Dx, double Dy)[] spawn,
        (double Dx, double TiltDeg)[] lineInfo,
        in PlayerOptionInput input)
    {
        bool lcm = input.UseCharacterAbilities && input.Focused;

        if (lines == 1)
        {
            dst.Add(new PlayerOptionSlot(
                Id: 0,
                SpritePath: lcm ? HyperionSprite : SpiritSceptreSprite,
                OffsetX: spawn[0].Dx,
                OffsetY: spawn[0].Dy + BaseYShift,
                AimTiltDeg: lineInfo[0].TiltDeg,
                BaseAngleDeg: lcm ? 0.0 : -45.0,
                Size: lcm ? 25.0 : 21.0,
                FlipH: false,
                GlowPulse: lcm,
                Kind: lcm ? PlayerOptionKind.Secondary : PlayerOptionKind.Primary));
            return;
        }

        (double Dx, double Dy)[] rayOffsets = spec.RayOffsets(lines, input.Focused);

        for (int idx = 0; idx < lines; idx++)
        {
            ShotLineStyle? style = spec.LineStyleOf(idx, lines);
            bool isSide = ReferenceEquals(style, spec.Side);

            if (isSide)
            {
                bool isLeft = idx < lines / 2;
                if (lcm && rayOffsets.Length >= 3)
                {
                    (double rdx, double rdy) = isLeft ? rayOffsets[0] : rayOffsets[^1];
                    dst.Add(new PlayerOptionSlot(
                        Id: idx,
                        SpritePath: HyperionSprite,
                        OffsetX: rdx * 0.45,
                        OffsetY: rdy + BaseYShift,
                        AimTiltDeg: isLeft ? -1.5 : 1.5,
                        BaseAngleDeg: 0.0,
                        Size: 25.0,
                        FlipH: false,
                        GlowPulse: true,
                        Kind: PlayerOptionKind.Secondary));
                }
                else
                {
                    dst.Add(new PlayerOptionSlot(
                        Id: idx,
                        SpritePath: FrozenScytheSprite,
                        OffsetX: spawn[idx].Dx,
                        OffsetY: spawn[idx].Dy + BaseYShift,
                        AimTiltDeg: lineInfo[idx].TiltDeg,
                        BaseAngleDeg: -45.0,
                        Size: 22.0,
                        FlipH: isLeft,
                        GlowPulse: false,
                        Kind: PlayerOptionKind.Secondary));
                }
            }
            else
            {
                dst.Add(new PlayerOptionSlot(
                    Id: idx,
                    SpritePath: SpiritSceptreSprite,
                    OffsetX: spawn[idx].Dx,
                    OffsetY: spawn[idx].Dy + BaseYShift,
                    AimTiltDeg: lineInfo[idx].TiltDeg,
                    BaseAngleDeg: -45.0,
                    Size: 21.0,
                    FlipH: false,
                    GlowPulse: false,
                    Kind: PlayerOptionKind.Primary));
            }
        }
    }

    private static void BuildArcher(
        List<PlayerOptionSlot> dst,
        PlayerShotSpec spec,
        int lines,
        (double Dx, double Dy)[] spawn,
        (double Dx, double TiltDeg)[] lineInfo,
        in PlayerOptionInput input)
    {
        int centerIdx = spec.CenterIndex(lines, input.Focused);
        for (int idx = 0; idx < lines; idx++)
        {
            bool isCenter = idx == centerIdx;
            dst.Add(new PlayerOptionSlot(
                Id: idx,
                SpritePath: isCenter ? TerminatorSprite : JujuShortbowSprite,
                OffsetX: spawn[idx].Dx,
                OffsetY: spawn[idx].Dy + BaseYShift,
                AimTiltDeg: lineInfo[idx].TiltDeg,
                BaseAngleDeg: 45.0,
                Size: isCenter ? 24.0 : 21.0,
                FlipH: false,
                GlowPulse: isCenter && input.ExplosiveReady,
                Kind: isCenter ? PlayerOptionKind.Primary : PlayerOptionKind.Secondary));
        }
    }

    private static void BuildTank(
        List<PlayerOptionSlot> dst,
        PlayerShotSpec spec,
        int lines,
        (double Dx, double Dy)[] spawn,
        (double Dx, double TiltDeg)[] lineInfo,
        in PlayerOptionInput input)
    {
        double mid = (lines - 1) / 2.0;
        bool hot = input.AxeStacks >= 6;
        for (int idx = 0; idx < lines; idx++)
        {
            bool flip = lines >= 2 && idx < mid - 1e-6;
            dst.Add(new PlayerOptionSlot(
                Id: idx,
                SpritePath: AxeOfTheShreddedSprite,
                OffsetX: spawn[idx].Dx,
                OffsetY: spawn[idx].Dy + BaseYShift,
                AimTiltDeg: lineInfo[idx].TiltDeg,
                BaseAngleDeg: -45.0,
                Size: 26.0,
                FlipH: flip,
                GlowPulse: hot,
                Kind: PlayerOptionKind.Primary));
        }

        int minTrackPower = input.UseCharacterAbilities
            ? PlayerShotEmitter.CombatTrackingMinPower
            : PlayerShotEmitter.TrackingMinPower;
        if (spec.Tracking && input.Power >= minTrackPower && spec.TrackingColumns > 0)
        {
            int trackCount = Math.Max(1, spec.TrackingColumns + input.TrackingBulletAdd);
            (double Dx, double Dy)[] trackPts = TrackingSpawnOffsets(trackCount, input.Focused, input.UseCharacterAbilities);
            double tMid = (trackCount - 1) / 2.0;
            for (int idx = 0; idx < trackCount; idx++)
            {
                bool flip = trackCount >= 2 && idx < tMid - 1e-6;
                double tilt = trackCount == 1 ? 0.0 : (idx - tMid) * 14.0;
                dst.Add(new PlayerOptionSlot(
                    Id: 100 + idx,
                    SpritePath: SoulWhipSprite,
                    OffsetX: trackPts[idx].Dx,
                    OffsetY: trackPts[idx].Dy + BaseYShift,
                    AimTiltDeg: tilt,
                    BaseAngleDeg: -30.0,
                    Size: 19.0,
                    FlipH: flip,
                    GlowPulse: false,
                    Kind: PlayerOptionKind.Tracking));
            }
        }
    }

    private static void BuildFrozenBlaze(
        List<PlayerOptionSlot> dst,
        PlayerShotSpec spec,
        int lines,
        (double Dx, double Dy)[] spawn,
        (double Dx, double TiltDeg)[] lineInfo,
        in PlayerOptionInput input)
    {
        bool focusEmpower = input.UseCharacterAbilities && input.Focused;
        for (int idx = 0; idx < lines; idx++)
        {
            dst.Add(new PlayerOptionSlot(
                Id: idx,
                SpritePath: SpiritBowSprite,
                OffsetX: spawn[idx].Dx,
                OffsetY: spawn[idx].Dy + BaseYShift,
                AimTiltDeg: lineInfo[idx].TiltDeg,
                BaseAngleDeg: 45.0,
                Size: 22.0,
                FlipH: false,
                GlowPulse: focusEmpower,
                Kind: PlayerOptionKind.Primary));
        }

        int minTrackPower = input.UseCharacterAbilities
            ? PlayerShotEmitter.CombatTrackingMinPower
            : PlayerShotEmitter.TrackingMinPower;
        if (spec.Tracking && input.Power >= minTrackPower && spec.TrackingColumns > 0)
        {
            int trackCount = Math.Max(1, spec.TrackingColumns + input.TrackingBulletAdd);
            (double Dx, double Dy)[] trackPts = TrackingSpawnOffsets(trackCount, input.Focused, input.UseCharacterAbilities);
            for (int idx = 0; idx < trackCount; idx++)
            {
                dst.Add(new PlayerOptionSlot(
                    Id: 100 + idx,
                    SpritePath: BlazePetSprite,
                    OffsetX: trackPts[idx].Dx,
                    OffsetY: trackPts[idx].Dy + BaseYShift,
                    AimTiltDeg: 0.0,
                    BaseAngleDeg: 0.0,
                    Size: 20.0,
                    FlipH: false,
                    GlowPulse: focusEmpower,
                    Kind: PlayerOptionKind.Tracking));
            }
        }
    }

    private static (double Dx, double Dy)[] ArcOffsets(int count, double radius, double arcDeg, double dyOffset)
    {
        count = Math.Max(1, count);
        if (count == 1 || arcDeg <= 0.0)
            return new[] { (0.0, -radius + dyOffset) };

        double start = (-90.0 - arcDeg / 2.0) * Math.PI / 180.0;
        double step = arcDeg * Math.PI / 180.0 / (count - 1);
        var points = new (double Dx, double Dy)[count];
        for (int i = 0; i < count; i++)
        {
            double a = start + i * step;
            points[i] = (Math.Cos(a) * radius, Math.Sin(a) * radius + dyOffset);
        }
        return points;
    }

    private static (double Dx, double Dy)[] TrackingArc(int count, double halfSpan, double edgeY, double centerY)
    {
        var points = new (double Dx, double Dy)[count];
        for (int i = 0; i < count; i++)
        {
            double u = count == 1 ? 0.0 : -1.0 + 2.0 * i / (count - 1);
            double x = u * halfSpan;
            double y = edgeY + (centerY - edgeY) * (1.0 - u * u);
            points[i] = (x, y);
        }
        return points;
    }
}
