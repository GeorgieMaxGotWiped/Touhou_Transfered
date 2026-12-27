using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Display;

namespace TouhouTransfered.Core.Player;

/// <summary>
/// 一发 Bomb 的画面反馈时间轴（震屏 + 蓄力压暗 + 发射爆亮 + 框内泛光 + 黑幕 + 染色）。
///
/// 逐项移植源版 `ui/menu.py::BombFeedback` 与相关常量：强度 / 时长 / 次数全部由
/// 这张符卡自己的「性能」（<see cref="SpellImpact"/>）推出来 —— 总伤害决定振幅与
/// 峰值亮度、卡片总帧数决定演出总长、冲击帧位决定「敲几下」、每次冲击前报的蓄力
/// 帧数决定「压暗多久」。所以三连斩是分明的三下、射线是「蓄力压暗 → 射出时整幅
/// 爆亮 → 一整段平顶泛光」，而不是所有 Bomb 共用同一条固定曲线。
///
/// 每帧取五条包络（都返回 0~1，由调用方各自乘自己的峰值）：
///   · Charge()  蓄力压暗：冲击前贴边一圈越蓄越暗
///   · Burst()   发射爆亮：冲击那一帧整幅亮一下、快速收干
///   · Envelope() 冲击强度：震屏与贴边泛光共用（刚打最亮、一把收干；持续型平顶）
///   · Veil()    整幅黑幕：放出那一帧起迅速压黑、整段压着、演完淡回
///   · Tint()    背景染色：打出后爬满、整段保持、演完后再淡（多一条尾巴）
/// </summary>
public sealed class BombFeedback
{
    // --- 1.0 档基准值（源版 menu.py 顶部常量） ---
    public const int ShakePeak = 14;              // 起始振幅（逻辑像素，单轴最大偏移）
    public const double RefDamage = 1600.0;       // 1.0 档对应的总伤害（非决死常规 Bomb 基准）
    public const double MaxScale = 2.0;           // 档位上限（决死 Bomb 约 1.6~1.9）
    public const int ImpactPulseFrames = 20;      // 单次冲击的衰减帧数
    public const int ImpactAttackFrames = 6;      // 持续型冲击从 0 拉满的帧数
    public const double EasePower = 3.0;          // 衰减曲线幂次（一记打满再一把收干）

    public const int FlashReach = 96;             // 泛光往框内扩散的距离
    public const double FlashPeak = 160.0;        // 1.0 档的贴边亮度（alpha 0~255）
    public static readonly (byte R, byte G, byte B) FlashColor = (255, 238, 206);   // 暖白
    public static readonly (byte R, byte G, byte B) DarkenColor = (6, 8, 16);       // 近黑冷调
    public const double DarkenPeak = 150.0;
    public static readonly (byte R, byte G, byte B) BurstColor = (255, 246, 232);   // 暖白
    public const double BurstPeak = 84.0;
    public const int BurstFrames = 12;
    public const double VeilPeak = 96.0;
    public const int VeilMax = 150;
    public const int VeilAttack = 4;              // 黑幕压到满档用几帧（越小越硬）
    public const double TintPeak = 150.0;
    public const int TintMax = 190;
    public const double TintDeepen = 0.75;        // 染色 = 代表色 × 0.75（浸成深色）
    public const double TintRampFrac = 0.12;      // 爬满用掉卡片总帧数的比例
    public const int TintRelease = 18;            // 演完后染色淡回的帧数

    public readonly int Frames;
    public readonly double Scale;
    public readonly double Amp;                   // 震屏起始振幅
    public readonly double Peak;                  // 贴边泛光峰值亮度
    public readonly double DarkenPeakValue;
    public readonly double BurstPeakValue;
    public readonly double TintPeakValue;
    public readonly double VeilPeakValue;

    private readonly (int Frame, double Strength, int Charge)[] _pulses;
    private readonly (int Start, int End, double Strength, int Charge)? _sustain;
    private readonly (int Start, int End)[] _charges;
    private readonly (int Frame, double Weight)[] _bursts;
    public readonly int VeilStart;
    public readonly int TintRamp;
    public readonly int TintTail;

    public int Timer;

    public BombFeedback(SpellImpact impact)
    {
        Frames = Math.Max(1, impact.Frames);
        Scale = ImpactScale(impact.Damage);
        Amp = ShakePeak * Scale;
        Peak = FlashPeakAlpha(Scale);
        DarkenPeakValue = Math.Min(255, DarkenPeak * Scale);
        BurstPeakValue = Math.Min(255, BurstPeak * Scale);
        TintPeakValue = Math.Min(TintMax, TintPeak * Scale);
        VeilPeakValue = Math.Min(VeilMax, VeilPeak * Scale);

        _pulses = new (int, double, int)[impact.Pulses.Count];
        for (int i = 0; i < impact.Pulses.Count; i++)
            _pulses[i] = (impact.Pulses[i].Frame, impact.Pulses[i].Strength,
                          Math.Max(0, impact.Pulses[i].Charge));

        _sustain = impact.Sustain;

        var charges = new List<(int, int)>();
        var bursts = new List<(int, double)>();
        foreach ((int frame, double weight, int charge) in _pulses)
        {
            if (charge > 0)
                charges.Add((frame - charge, frame));
            bursts.Add((frame, weight));
        }

        if (_sustain is { } sustain)
        {
            (int start, int end, double weight, int charge) = sustain;
            if (charge > 0)
                charges.Add((start - charge, start));
            bursts.Add((start, weight));
        }

        _charges = charges.ToArray();
        _bursts = bursts.ToArray();
        VeilStart = 0;
        foreach ((int frame, _) in _bursts)
            VeilStart = VeilStart == 0 ? frame : Math.Min(VeilStart, frame);
        TintRamp = Math.Max(1, (int)Math.Round(Frames * TintRampFrac));
        TintTail = Math.Max(1, TintRelease);
    }

    /// <summary>反馈总时长（染色比卡片本身多一条淡回尾巴）。</summary>
    public int TotalFrames => Frames + TintTail;

    public bool Done => Timer >= TotalFrames;

    /// <summary>当前帧的蓄力压暗强度（0~1）：从蓄力窗口起点线性爬到发射前的满档。</summary>
    public double Charge()
    {
        int t = Timer;
        double best = 0.0;
        foreach ((int start, int end) in _charges)
        {
            if (start <= t && t < end)
                best = Math.Max(best, (t - start + 1) / (double)Math.Max(1, end - start));
        }
        return Math.Min(1.0, best);
    }

    /// <summary>当前帧的整幅爆亮强度（0~1）：冲击那一帧满档，之后快速收干。</summary>
    public double Burst()
    {
        int t = Timer;
        double best = 0.0;
        foreach ((int start, double weight) in _bursts)
        {
            int age = t - start;
            if (age >= 0 && age < BurstFrames)
            {
                double falloff = 1.0 - age / (double)BurstFrames;
                best = Math.Max(best, weight * Math.Pow(falloff, EasePower));
            }
        }
        return Math.Min(1.0, best);
    }

    /// <summary>
    /// 当前帧的背景染色强度（0~1）：打出后逐渐爬满（先冲后收）、整段保持，
    /// 卡片演完后再用 <see cref="TintTail"/> 帧淡回。
    /// </summary>
    public double Tint()
    {
        int t = Timer;
        if (t < TintRamp)
        {
            double x = (t + 1) / (double)TintRamp;
            return 1.0 - Math.Pow(1.0 - x, EasePower);
        }
        if (t < Frames)
            return 1.0;
        int age = t - Frames;
        if (age >= TintTail)
            return 0.0;
        return Math.Pow(1.0 - age / (double)TintTail, EasePower);
    }

    /// <summary>
    /// 当前帧的整幅黑幕强度（0~1）：放出那一帧起 <see cref="VeilAttack"/> 帧压到满，
    /// 之后整段压着，卡片演完再跟着染色一起淡回。
    /// </summary>
    public double Veil()
    {
        int t = Timer;
        if (t < VeilStart)
            return 0.0;
        int age = t - VeilStart;
        if (age < VeilAttack)
            return (age + 1) / (double)VeilAttack;
        if (t < Frames)
            return 1.0;
        int tail = t - Frames;
        if (tail >= TintTail)
            return 0.0;
        return Math.Pow(1.0 - tail / (double)TintTail, EasePower);
    }

    /// <summary>当前帧的冲击强度（0~1）：所有冲击与持续段里取最大的那一条。</summary>
    public double Envelope()
    {
        int t = Timer;
        double best = 0.0;
        foreach ((int start, double weight, int _) in _pulses)
        {
            int age = t - start;
            if (age >= 0 && age < ImpactPulseFrames)
            {
                double falloff = 1.0 - age / (double)ImpactPulseFrames;
                best = Math.Max(best, weight * Math.Pow(falloff, EasePower));
            }
        }

        if (_sustain is { } sustain)
        {
            (int start, int end, double weight, int _) = sustain;
            if (t >= start)
            {
                if (t < start + ImpactAttackFrames)
                    best = Math.Max(best, weight * (t - start + 1) / (double)ImpactAttackFrames);
                else if (t < end)
                    best = Math.Max(best, weight);
                else if (t < end + ImpactPulseFrames)
                {
                    double falloff = 1.0 - (t - end) / (double)ImpactPulseFrames;
                    best = Math.Max(best, weight * Math.Pow(falloff, EasePower));
                }
            }
        }

        return Math.Min(1.0, best);
    }

    /// <summary>Bomb 的理论总伤害 → 强度档位（1.0 = 正常 Bomb，最高 MaxScale）。</summary>
    public static double ImpactScale(double damage)
    {
        if (damage <= 0)
            return 1.0;
        return Math.Max(1.0, Math.Min(MaxScale, damage / RefDamage));
    }

    /// <summary>强度档位 → 贴边亮度：1.0 档就是 FlashPeak，最高档刚好到 255。</summary>
    public static double FlashPeakAlpha(double scale)
    {
        if (scale <= 1.0)
            return FlashPeak;
        double k = (scale - 1.0) / Math.Max(1e-6, MaxScale - 1.0);
        return FlashPeak + (255 - FlashPeak) * Math.Min(1.0, k);
    }

    /// <summary>染色用的颜色：符卡代表色压深一档（同色相更沉）。</summary>
    public static (byte R, byte G, byte B) TintColor(byte r, byte g, byte b)
    {
        return ((byte)Math.Clamp((int)Math.Round(r * TintDeepen), 0, 255),
                (byte)Math.Clamp((int)Math.Round(g * TintDeepen), 0, 255),
                (byte)Math.Clamp((int)Math.Round(b * TintDeepen), 0, 255));
    }
}
