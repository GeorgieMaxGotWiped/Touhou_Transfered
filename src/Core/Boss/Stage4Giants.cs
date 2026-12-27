using System;
using System.Collections.Generic;
using System.Linq;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;

namespace TouhouTransfered.Core.Boss;

public static partial class Stage4Spells
{
    internal enum GiantPhase { Opening, Entering, Attack }

    private const string GiantFolder = "sprites/enemies/stage4/";
    internal const string GiantOneSprite = GiantFolder + "TheGiantOne.png";
    internal const int GiantOneHeight = 320;
    private static readonly BulletColor GiantBladeCyan = new(84, 214, 255);

    private static readonly (double Ux, double Uy)[] DiamondVertices =
    [
        (0.0, -1.0), (1.0 / 3.0, -2.0 / 3.0), (2.0 / 3.0, -1.0 / 3.0),
        (1.0, 0.0), (2.0 / 3.0, 1.0 / 3.0), (1.0 / 3.0, 2.0 / 3.0),
        (0.0, 1.0), (-1.0 / 3.0, 2.0 / 3.0), (-2.0 / 3.0, 1.0 / 3.0),
        (-1.0, 0.0), (-2.0 / 3.0, -1.0 / 3.0), (-1.0 / 3.0, -2.0 / 3.0),
    ];

    internal sealed class Giant(BossEntity boss, string label, string sprite, int height,
        double homeX, double homeY, double phaseOffset, double radius, BulletColor color)
        : ICombatTarget, Player.ISpellTarget
    {
        public readonly string Label = label;
        public readonly string Sprite = GiantFolder + sprite + ".png";
        public readonly int Height = height;
        public readonly double HomeX = homeX;
        public readonly double HomeY = homeY;
        public readonly double PhaseOffset = phaseOffset;
        public double X { get; set; } = homeX;
        public double Y { get; set; } = -200.0;
        public double Hp = 1500;
        public double Alpha = 1.0;
        public bool Alive => Hp > 0;
        public bool Attackable => Alive;
        public double Size => radius;
        public Hitbox Hitbox => Hitbox.Circle(X, Y, radius);
        public BulletColor FxColor => color;

        public bool TakeDamage(double amount)
        {
            if (!Alive)
                return false;
            Hp = Math.Max(0, Hp - amount);
            if (Alive)
                return false;

            if (boss.Stage4Pattern?.Giants is { } state && state.Roster.Contains(this))
            {
                state.Waves.Add(new(X, Y, FxColor, 18, 150, 26, 3));
                if (this == state.Roster[0])
                    state.LassoActive = false;
                else if (this == state.Roster[1])
                    state.DiamondTelegraphAge = -1;
                else if (this == state.Roster[2])
                {
                    state.EyeActive = false;
                    state.EyeLocks.Clear();
                }
                else if (this == state.Roster[3])
                    state.JollyTelegraphAge = -1;

                boss.Hp = Math.Max(0, boss.Hp - 1500);
                if (state.Roster.All(giant => !giant.Alive))
                {
                    double floor = boss.MaxHp * (boss.CurrentSpell?.EndHpThreshold ?? 0);
                    boss.Hp = Math.Max(boss.Hp, floor);
                    boss.EndSpell();
                }
            }
            return true;
        }

        bool ICombatTarget.TakeDamage(double amount, DamageSource source) => TakeDamage(amount);
    }

    internal sealed class HookFlash(double x, double y)
    {
        public readonly double X = x;
        public readonly double Y = y;
        public int Age;
    }

    internal sealed class EyeLock(BulletEntity orb, double aimAngle, int duration)
    {
        public readonly BulletEntity Orb = orb;
        public readonly double AimAngle = aimAngle;
        public readonly int Duration = duration;
        public int Age;
    }

    internal sealed class Giants
    {
        public const double PitX = W * 0.5;
        public const double PitY = 248.0;
        public const double LassoRadius = 78.0;
        public const double EyeRadius = 64.0;

        public readonly Giant[] Roster;
        public GiantPhase Phase;
        public int Age;
        public Giant? Current;

        public readonly List<BulletEntity> PitOrbs = [];
        public readonly HashSet<int> LassoedIds = [];
        public readonly HashSet<int> ScannedIds = [];
        public int PitPulseAge = -1;

        public bool LassoActive;
        public double LassoX = 184.0;
        public double LassoY = 352.0;
        public int LassoedCount;
        public readonly List<HookFlash> LassoFlashes = [];

        public double DiamondShieldX;
        public double DiamondShieldY;
        public int DiamondTelegraphAge = -1;

        public bool EyeActive;
        public double EyeX = W * 0.5;
        public double EyeY = 328.0;
        public int EyeScanCooldown;
        public int ScannedCount;
        public readonly List<EyeLock> EyeLocks = [];

        public int JollyTelegraphAge = -1;

        public int ActiveCycle = -1;
        public int CycleTier;
        public bool CyclePhase2;
        public double CrescentPivotX = W * 0.5;
        public double CrescentPivotY = 142.0;
        public double SlamX = W * 0.5;
        public double SlamWarnProgress;
        public readonly List<BulletEntity> SwordBlades = [];

        public readonly List<Wave> Waves = [];

        public void ExtinguishBeams()
        {
            SwordBlades.Clear();
            SlamWarnProgress = 0.0;
        }

        public Giants(BossEntity boss, bool merged)
        {
            if (merged)
            {
                Current = new Giant(boss, "The Giant One", "TheGiantOne", GiantOneHeight,
                    W * 0.5, 134.0, 0.0, 0.0, new(210, 165, 100))
                {
                    X = W * 0.5,
                    Y = 134.0,
                };
                Roster = [];
            }
            else
            {
                Roster =
                [
                    new(boss, "Bigfoot", "Bigfoot", 152, 78.0, 166.0, 0.0, 40.0, new(226, 156, 86)),
                    new(boss, "The Diamond Giant", "The_Diamond_Giant", 152, 206.0, 128.0, Math.PI * 0.5, 40.0, new(84, 198, 255)),
                    new(boss, "L.A.S.R.", "L.A.S.R", 148, 370.0, 128.0, Math.PI, 40.0, new(244, 72, 82)),
                    new(boss, "Jolly Pink Giant", "Jolly_Pink_Giant", 152, 498.0, 166.0, Math.PI * 1.5, 40.0, new(255, 126, 186)),
                ];
            }
        }
    }

    internal sealed class Wave(double x, double y, BulletColor color, double start, double end, int life, int width)
    {
        public readonly double X = x;
        public readonly double Y = y;
        public readonly BulletColor Color = color;
        public readonly double Start = start;
        public readonly double End = end;
        public readonly int Life = life;
        public readonly int Width = width;
        public int Age;
    }

    internal static bool UsesGiantTargets(BossEntity boss) => boss.CurrentSpell?.Pattern == PrecursorsReturn;

    internal static Giant? CurrentGiantTarget(BossEntity boss) =>
        ActiveGiantTargets(boss).FirstOrDefault();

    internal static IEnumerable<Giant> ActiveGiantTargets(BossEntity boss)
    {
        if (boss.Stage4Pattern?.Giants is not { Phase: GiantPhase.Entering or GiantPhase.Attack } state)
            yield break;
        foreach (Giant g in state.Roster)
        {
            if (g.Alive)
                yield return g;
        }
    }

    /// <summary>
    /// 关底二符（Hypixel SkyBlock F6 召魂深坑 × 四先驱圣遗物改写弹道 · Touhou Normal）：巨符「Precursors' Return」。
    ///   · 同色统一：Sadan's Pit 基底坑弹全部采用纯紫实心圆弹（NecroPurple Circle），每 16 帧高频倾泻 9 枚双速流弹并每 3 拍加发内层高速流；
    ///   · 四名先驱巨人各司其职（各自独立 1500 HP，击破立即解除对应遗物），分别将各自影响弹转变为对应先驱单色：
    ///     - Bigfoot (Bigfoot's Lasso)：琥珀套索旋域加速并强力折弯路过坑弹（g02_00 琥珀）；
    ///     - The Diamond Giant (Diamante's Handle)：每 76 帧于身前下方结出 12 枚冰蓝菱盾圆弹（g02_00 冰蓝），定型后双速加速下压；
    ///     - L.A.S.R. (L.A.S.R.'s Eye)：高频绯红扫描环（冷却 4 帧）定帧锁角并将坑弹以 3.10 px/f 折向自机通道（g02_00 绯红）；
    ///     - Jolly Pink Giant (Jolly Pink Rock)：每 84 帧蓄能后自坑沿投出 4 枚一次壁面反弹粉晶巨玉（Big 粉红）。
    /// </summary>
    public static void PrecursorsReturn(BossEntity boss, BulletManager manager, int timer, double dt, double px, double py)
    {
        State pattern = boss.Stage4Pattern ??= new State();
        Giants state = pattern.Giants ??= new Giants(boss, merged: false);
        boss.MoveTo(W * 0.5 + Math.Sin(timer * 0.005) * 14.0, 74.0 + Math.Sin(timer * 0.009) * 4.0);
        state.Waves.RemoveAll(wave => ++wave.Age >= wave.Life);
        state.LassoFlashes.RemoveAll(flash => ++flash.Age >= 16);
        state.EyeLocks.RemoveAll(l => !l.Orb.Alive || l.Orb.CancelTimer > 0 || ++l.Age >= l.Duration);

        int age = ++state.Age;
        switch (state.Phase)
        {
            case GiantPhase.Opening when age >= 10:
                foreach (Giant g in state.Roster)
                {
                    g.X = g.HomeX;
                    g.Y = -200.0;
                    g.Alpha = 1.0;
                }
                state.Phase = GiantPhase.Entering;
                state.Age = 0;
                break;

            case GiantPhase.Entering:
            {
                const int entryFrames = 22;
                double t = EaseSmooth(age / (double)entryFrames);
                foreach (Giant g in state.Roster)
                {
                    g.X = g.HomeX;
                    g.Y = -200.0 + (g.HomeY - (-200.0)) * t;
                }
                if (age >= entryFrames)
                {
                    foreach (Giant g in state.Roster)
                        state.Waves.Add(new(g.X, g.Y, g.FxColor, 14, 108, 24, 2));
                    state.Phase = GiantPhase.Attack;
                    state.Age = 0;
                }
                break;
            }

            case GiantPhase.Attack:
            {
                foreach (Giant g in state.Roster)
                {
                    if (!g.Alive)
                    {
                        g.Alpha = Math.Max(0.0, g.Alpha - 0.08);
                        continue;
                    }
                    g.X = g.HomeX;
                    g.Y = g.HomeY + Math.Sin(age * 0.04 + g.PhaseOffset) * 4.0;
                }

                state.PitOrbs.RemoveAll(b => !b.Alive || b.CancelTimer > 0);
                if (state.PitOrbs.Count == 0)
                {
                    state.LassoedIds.Clear();
                    state.ScannedIds.Clear();
                }

                if (state.PitPulseAge >= 0 && ++state.PitPulseAge >= 16)
                    state.PitPulseAge = -1;

                // 共有基底：Sadan's Pit 深坑纯紫死灵圆弹流（统一单色 NecroPurple）
                if ((age - 1) % 16 == 0)
                {
                    state.PitPulseAge = 0;
                    const int streamCount = 9;
                    double sway = Math.Sin(age * 0.048) * 0.22;
                    int pulseIndex = (age - 1) / 16;
                    for (int i = 0; i < streamCount; i++)
                    {
                        double offset = -1.05 + 2.10 * i / (streamCount - 1);
                        double angle = Down + offset + sway;
                        double speed = ((i + pulseIndex) % 2 == 0) ? 1.95 : 2.55;
                        BulletEntity orb = Shot(manager, Giants.PitX, Giants.PitY, angle, speed,
                            BulletKind.Circle, 2.2, NecroPurple, 520);
                        state.PitOrbs.Add(orb);
                    }

                    if (pulseIndex % 3 == 2)
                    {
                        const int surgeCount = 5;
                        for (int i = 0; i < surgeCount; i++)
                        {
                            double offset = -0.50 + 1.00 * i / (surgeCount - 1);
                            BulletEntity surge = Shot(manager, Giants.PitX, Giants.PitY, Down + offset + sway, 2.85,
                                BulletKind.Circle, 2.2, NecroPurple, 520);
                            state.PitOrbs.Add(surge);
                        }
                    }
                }

                // Relic 1 — Bigfoot's Lasso：牵引并加速左侧深坑流弹产生有限曲率折流
                Giant bigfoot = state.Roster[0];
                state.LassoActive = bigfoot.Alive;
                if (bigfoot.Alive)
                {
                    state.LassoX = 184.0 + Math.Sin(age * 0.028) * 76.0;
                    state.LassoY = 352.0 + Math.Cos(age * 0.022) * 26.0;
                    double rSq = Giants.LassoRadius * Giants.LassoRadius;

                    foreach (BulletEntity orb in state.PitOrbs)
                    {
                        if (!orb.Alive || orb.CancelTimer > 0)
                            continue;
                        if (state.LassoedIds.Contains(orb.Id) || state.ScannedIds.Contains(orb.Id))
                            continue;
                        double dx = orb.X - state.LassoX;
                        double dy = orb.Y - state.LassoY;
                        if (dx * dx + dy * dy > rSq)
                            continue;

                        state.LassoedIds.Add(orb.Id);
                        orb.Color = bigfoot.FxColor;
                        orb.SlotOverride = "g02_00";
                        double curSpeed = Math.Sqrt(orb.Vx * orb.Vx + orb.Vy * orb.Vy);
                        double boosted = Math.Min(3.05, curSpeed * 1.16);
                        orb.SetVelocity(orb.Angle, boosted);
                        orb.BaseSpeed = boosted;
                        orb.TurnRate = (orb.X < state.LassoX ? 1.0 : -1.0) * 0.0072;
                        orb.TurnFrames = 36;
                        state.LassoedCount++;
                        state.LassoFlashes.Add(new HookFlash(orb.X, orb.Y));
                    }
                }

                // Relic 2 — Diamante's Handle：周期在身前下方结晶 12 枚冰蓝菱盾圆弹，定型后双速加速下压
                Giant diamond = state.Roster[1];
                if (!diamond.Alive)
                {
                    state.DiamondTelegraphAge = -1;
                }
                else if (age % 76 == 24)
                {
                    state.DiamondShieldX = diamond.X;
                    state.DiamondShieldY = diamond.Y + 86.0;
                    state.DiamondTelegraphAge = 0;
                    state.Waves.Add(new(diamond.X, diamond.Y, diamond.FxColor, 14, 118, 24, 2));
                    EmitDiamondHandleShield(manager, diamond, state.DiamondShieldX, state.DiamondShieldY);
                }
                else if (state.DiamondTelegraphAge >= 0 && ++state.DiamondTelegraphAge >= 18)
                {
                    state.DiamondTelegraphAge = -1;
                }

                // Relic 3 — L.A.S.R.'s Eye：绯红扫描环高频巡游，定帧锁角高速折向坑弹
                Giant lasr = state.Roster[2];
                state.EyeActive = lasr.Alive;
                if (!lasr.Alive)
                {
                    state.EyeLocks.Clear();
                }
                else
                {
                    state.EyeX = W * 0.5 + Math.Sin(age * 0.030) * 184.0;
                    state.EyeY = 328.0 + Math.Cos(age * 0.036) * 20.0;
                    if (state.EyeScanCooldown > 0)
                        state.EyeScanCooldown--;

                    if (state.EyeScanCooldown <= 0)
                    {
                        double rSq = Giants.EyeRadius * Giants.EyeRadius;
                        foreach (BulletEntity orb in state.PitOrbs)
                        {
                            if (!orb.Alive || orb.CancelTimer > 0)
                                continue;
                            if (state.ScannedIds.Contains(orb.Id))
                                continue;
                            double dx = orb.X - state.EyeX;
                            double dy = orb.Y - state.EyeY;
                            if (dx * dx + dy * dy > rSq)
                                continue;

                            state.ScannedIds.Add(orb.Id);
                            state.EyeScanCooldown = 4;
                            state.ScannedCount++;

                            orb.Color = lasr.FxColor;
                            orb.SlotOverride = "g02_00";
                            orb.Vx = 0.0;
                            orb.Vy = 0.0;
                            orb.TurnRate = 0.0;
                            orb.TurnFrames = 0;

                            double redirect = Math.Clamp(Aim(orb.X, orb.Y, px, py), Down - 0.90, Down + 0.90);
                            orb.Angle = redirect;
                            state.EyeLocks.Add(new EyeLock(orb, redirect, 12));
                            int freezeUntil = orb.Age + 12;
                            orb.OnUpdate = (b, _, _, _) =>
                            {
                                if (!b.Alive || b.CancelTimer > 0)
                                    return;
                                if (b.Age >= freezeUntil)
                                {
                                    b.SetVelocity(redirect, 3.10);
                                    b.BaseSpeed = 3.10;
                                    b.AuraSlowed = false;
                                    b.OnUpdate = null;
                                }
                            };
                            break;
                        }
                    }
                }

                // Relic 4 — Jolly Pink Rock：蓄能充注坑沿后掷出 4 枚一次反弹粉晶巨玉（Big）
                Giant jolly = state.Roster[3];
                if (!jolly.Alive)
                {
                    state.JollyTelegraphAge = -1;
                }
                else
                {
                    int jollyPhase = age % 84;
                    if (jollyPhase is >= 44 and < 64)
                    {
                        state.JollyTelegraphAge = jollyPhase - 44;
                    }
                    else
                    {
                        state.JollyTelegraphAge = -1;
                        if (jollyPhase == 64)
                        {
                            boss.CueGesture(0.6);
                            state.Waves.Add(new(jolly.X, jolly.Y, jolly.FxColor, 16, 128, 26, 2));
                            for (int side = -1; side <= 1; side += 2)
                            {
                                BulletEntity innerRock = Shot(manager, Giants.PitX + side * 38.0, Giants.PitY + 10.0,
                                    Down + side * 0.62, 2.15, BulletKind.Big, 4.4, jolly.FxColor, 580);
                                innerRock.SlotOverride = "big24";
                                innerRock.BounceLeft = 1;
                                innerRock.BounceSpeedScale = 0.94;

                                BulletEntity outerRock = Shot(manager, Giants.PitX + side * 38.0, Giants.PitY + 10.0,
                                    Down + side * 0.84, 2.55, BulletKind.Big, 4.4, jolly.FxColor, 580);
                                outerRock.SlotOverride = "big24";
                                outerRock.BounceLeft = 1;
                                outerRock.BounceSpeedScale = 0.94;
                            }
                        }
                    }
                }
                break;
            }
        }
    }

    private static void EmitDiamondHandleShield(BulletManager manager, Giant diamond, double cx, double cy)
    {
        const double rx = 52.0;
        const double ry = 40.0;

        for (int k = 0; k < DiamondVertices.Length; k++)
        {
            (double ux, double uy) = DiamondVertices[k];
            double bx = cx + ux * rx;
            double by = cy + uy * ry;
            double outAngle = Down + ux * 0.44;
            double maxSpeed = (k % 2 == 0) ? 2.35 : 2.85;

            BulletEntity orb = Shot(manager, bx, by, outAngle, 0.0,
                BulletKind.Circle, 2.3, diamond.FxColor, 520);
            orb.SlotOverride = "g02_00";
            orb.Angle = outAngle;
            orb.OnUpdate = (b, _, _, _) =>
            {
                if (!b.Alive || b.CancelTimer > 0)
                    return;
                if (b.Age == 18)
                {
                    b.SetVelocity(outAngle, 0.90);
                    b.Accel = 0.065;
                    b.MaxSpeed = maxSpeed;
                    b.BaseSpeed = maxSpeed;
                    b.AuraSlowed = false;
                    b.OnUpdate = null;
                }
            };
        }
    }

    private readonly record struct GiantOneTier(
        int SweepSteps,
        bool FourCrescentLayers,
        double WingSpread,
        double CrescentBaseSpeed,
        double CrescentSpeedStep,
        double CrescentAccel,
        int WakeStepFrames,
        int OuterWingMod,
        double WakeMaxY,
        double InnerWakeFloor,
        double OuterWakeFloor,
        double SwordBaseMaxSpeed,
        double SwordTipBonus,
        int ShatterRankMod,
        int ShatterSpeedTiers,
        double ShardV0,
        double ShardV0Step,
        double ShardAccel,
        double ShardAccelStep,
        double ShardBaseMaxSpeed,
        double ShardMaxSpeedStep,
        double ShardGravity,
        double ShardMaxVy,
        double GuardTipMaxSpeed);

    private static readonly GiantOneTier[] GiantOneTiers =
    [
        // Tier 0: 初段定形 — 3 层弧斩、稀疏气浪与每 3 肋 2 档碎剑，便于看清两段核心结构
        new(
            SweepSteps: 18, FourCrescentLayers: false, WingSpread: 0.34,
            CrescentBaseSpeed: 2.85, CrescentSpeedStep: 0.30, CrescentAccel: 0.074,
            WakeStepFrames: 3, OuterWingMod: 2, WakeMaxY: 290.0, InnerWakeFloor: 2.25, OuterWakeFloor: 1.90,
            SwordBaseMaxSpeed: 8.40, SwordTipBonus: 1.40,
            ShatterRankMod: 3, ShatterSpeedTiers: 2,
            ShardV0: 0.81, ShardV0Step: 0.20, ShardAccel: 0.042, ShardAccelStep: 0.006,
            ShardBaseMaxSpeed: 1.94, ShardMaxSpeedStep: 0.85, ShardGravity: 0.95, ShardMaxVy: 2.15, GuardTipMaxSpeed: 2.84),
        // Tier 1: 二段加压 — 提速弧斩、2 帧步进气浪与每 3 肋 3 档碎剑
        new(
            SweepSteps: 19, FourCrescentLayers: false, WingSpread: 0.38,
            CrescentBaseSpeed: 3.10, CrescentSpeedStep: 0.32, CrescentAccel: 0.082,
            WakeStepFrames: 2, OuterWingMod: 3, WakeMaxY: 320.0, InnerWakeFloor: 2.10, OuterWakeFloor: 1.82,
            SwordBaseMaxSpeed: 8.70, SwordTipBonus: 1.40,
            ShatterRankMod: 3, ShatterSpeedTiers: 3,
            ShardV0: 0.95, ShardV0Step: 0.20, ShardAccel: 0.045, ShardAccelStep: 0.006,
            ShardBaseMaxSpeed: 2.15, ShardMaxSpeedStep: 0.70, ShardGravity: 1.05, ShardMaxVy: 2.30, GuardTipMaxSpeed: 3.45),
        // Tier 2: 三段激化 — 升级为 4 层弧斩，隔 2 肋剥离 3 档变速金鳞
        new(
            SweepSteps: 20, FourCrescentLayers: true, WingSpread: 0.41,
            CrescentBaseSpeed: 3.30, CrescentSpeedStep: 0.25, CrescentAccel: 0.090,
            WakeStepFrames: 2, OuterWingMod: 2, WakeMaxY: 350.0, InnerWakeFloor: 1.98, OuterWakeFloor: 1.74,
            SwordBaseMaxSpeed: 9.00, SwordTipBonus: 1.40,
            ShatterRankMod: 2, ShatterSpeedTiers: 3,
            ShardV0: 1.00, ShardV0Step: 0.20, ShardAccel: 0.048, ShardAccelStep: 0.006,
            ShardBaseMaxSpeed: 2.25, ShardMaxSpeedStep: 0.80, ShardGravity: 1.15, ShardMaxVy: 2.45, GuardTipMaxSpeed: 3.70),
        // Tier 3: 终末断界 — 高密度 4 层弧斩 + 双频侧翼气浪 + 隔 2 肋 4 档黄金弹幕瀑布
        new(
            SweepSteps: 21, FourCrescentLayers: true, WingSpread: 0.44,
            CrescentBaseSpeed: 3.55, CrescentSpeedStep: 0.26, CrescentAccel: 0.098,
            WakeStepFrames: 2, OuterWingMod: 2, WakeMaxY: 380.0, InnerWakeFloor: 1.86, OuterWakeFloor: 1.66,
            SwordBaseMaxSpeed: 9.25, SwordTipBonus: 1.35,
            ShatterRankMod: 2, ShatterSpeedTiers: 4,
            ShardV0: 1.05, ShardV0Step: 0.18, ShardAccel: 0.050, ShardAccelStep: 0.006,
            ShardBaseMaxSpeed: 2.20, ShardMaxSpeedStep: 0.68, ShardGravity: 1.25, ShardMaxVy: 2.55, GuardTipMaxSpeed: 3.95),
    ];

    /// <summary>
    /// 关底三符（巨神剑断界 · 极简双色巨物压迫构图）：王符「The Giant One」。
    ///   · 232 帧换侧重击循环，结合剩余血量与轮次自动推进 4 档难度梯度（Tier 0→3）：
    ///     1) 200° 封顶横扫巨剑斩痕（local 4..74）：3~4 层同心弧刃广角横掠并覆盖左右上角，9 帧短距滑刹定型后交错张翼弧切；
    ///     2) 通天坠剑 · 顿帧颤鸣碎爆（local 50..189）：冰青苦无在 40 帧锁线预警内拼出 418px 长、96px 阔的三缺口巨剑，
    ///        以最高 9.8~10.6 px/f 雷霆下坠并甩出掠过上角的气浪拖尾（Rice），直插底边定格 28 帧（后 14 帧震颤预警），
    ///        随后自剑尖向剑柄逐层剥离 2~4 档变速帝皇金碎剑鳞弹，由初段的稀疏好认平滑攀升至残血终局的高压穿隙。
    /// </summary>
    public static void TheGiantOne(BossEntity boss, BulletManager manager, int timer, double dt, double px, double py)
    {
        const int cycleFrames = 232;
        const int slamWarnStart = 50;
        const int swordLaunchFrame = 90;
        const int impaleFrame = 140;
        const int fractureWarnFrame = 154;

        State pattern = boss.Stage4Pattern ??= new State();
        Giants state = pattern.Giants ??= new Giants(boss, merged: true);
        Giant giant = state.Current!;
        state.Waves.RemoveAll(wave => ++wave.Age >= wave.Life);

        double hpStart = boss.MaxHp * (boss.CurrentSpell?.HpThreshold ?? 1.0);
        double hpEnd = boss.MaxHp * (boss.CurrentSpell?.EndHpThreshold ?? 0.0);
        double progress = hpStart > hpEnd ? Math.Clamp((hpStart - boss.Hp) / (hpStart - hpEnd), 0.0, 1.0) : 0.0;

        int elapsed = Math.Max(0, timer - 1);
        int cycle = elapsed / cycleFrames;
        int local = elapsed % cycleFrames;
        if (state.ActiveCycle != cycle)
        {
            state.ActiveCycle = cycle;
            double escalation = Math.Max(progress, Math.Clamp(cycle / 3.0, 0.0, 1.0));
            state.CycleTier = escalation switch
            {
                >= 0.78 => 3,
                >= 0.48 => 2,
                >= 0.22 => 1,
                _ => 0,
            };
            state.CyclePhase2 = state.CycleTier >= 2;
            state.ExtinguishBeams();
        }

        int tierIdx = Math.Clamp(state.CycleTier, 0, GiantOneTiers.Length - 1);
        GiantOneTier tier = GiantOneTiers[tierIdx];
        int side = cycle % 2 == 0 ? -1 : 1;

        if (local == 0)
        {
            boss.MoveSpeed = 3.8;
            boss.MoveTo(W * 0.5 - side * 48.0, 136.0);
        }
        else if (local == 4)
        {
            boss.MoveSpeed = 3.2;
            boss.MoveTo(W * 0.5 + side * 48.0, 136.0);
            boss.CueGesture(0.80);
            state.CrescentPivotX = W * 0.5 + side * 24.0;
            state.CrescentPivotY = 148.0;
            state.Waves.Add(new(state.CrescentPivotX, state.CrescentPivotY, GiantBladeCyan, 14, 108, 20, 2));
        }
        else if (local == slamWarnStart)
        {
            state.SlamX = Math.Clamp(px, 128.0, W - 128.0);
            boss.MoveSpeed = 4.2;
            // 锁剑后向侧面踏出，玩家顺着 Boss 换位即可让过剑身。靠边时总向场内退。
            int retreat = state.SlamX < 240 ? 1 : state.SlamX > W - 240 ? -1 : -side;
            boss.MoveTo(state.SlamX + retreat * 88.0, 118.0);
            EmitFallingGiantSword(manager, state, tier, swordLaunchFrame - slamWarnStart);
        }
        else if (local == 87)
        {
            boss.MoveSpeed = 9.0;
            boss.MoveTo(boss.TargetX, 152.0);
            boss.CueGesture(1.0, special: true);
        }
        else if (local == 174)
        {
            boss.MoveSpeed = 2.8;
            boss.MoveTo(boss.TargetX, 136.0);
        }

        giant.X = boss.X;
        giant.Y = boss.Y;

        // Phase A: 200° 横扫巨剑斩痕（随梯度由 3 层 18 步逐级升至 4 层 21 步）
        int sweepSteps = tier.SweepSteps;
        if (local >= 4 && local <= 4 + (sweepSteps - 1) * 2 && (local - 4) % 2 == 0)
        {
            int step = (local - 4) / 2;
            EmitCrescentSlashBeat(manager, state, step, sweepSteps, side, local, tier, px, py);
        }

        // 锁线提前，插底、震颤和碎裂仍与气浪同拍。
        if (local is >= slamWarnStart and < swordLaunchFrame)
        {
            state.SlamWarnProgress = state.SwordBlades.Any(b => b.Alive && b.CancelTimer == 0)
                ? (local - slamWarnStart + 1) / (double)(swordLaunchFrame - slamWarnStart) : 0;
        }
        else if (local == swordLaunchFrame)
        {
            state.SlamWarnProgress = 0.0;
        }

        if (local is >= 92 and <= 136 && (local - 92) % tier.WakeStepFrames == 0 &&
            state.SwordBlades.Any(b => b.Alive && b.CancelTimer == 0))
        {
            EmitSwordTrailingWake(manager, state.SlamX, local, tier);
        }

        if (local == impaleFrame && state.SwordBlades.Any(b => b.Alive && b.CancelTimer == 0))
        {
            state.Waves.Add(new(state.SlamX, 640.0, GiantBladeCyan, 24, 340, 26, 3));
            state.Waves.Add(new(state.SlamX, 640.0, NecroGold, 18, 420, 30, 3));
            state.Waves.Add(new(state.SlamX, 380.0, GiantBladeCyan, 16, 240, 22, 2));
        }

        if (local == fractureWarnFrame && state.SwordBlades.Any(b => b.Alive && b.CancelTimer == 0))
        {
            state.Waves.Add(new(state.SlamX, 580.0, NecroGold, 12, 140, 16, 2));
            state.Waves.Add(new(state.SlamX, 410.0, NecroGold, 12, 140, 16, 2));
            state.Waves.Add(new(state.SlamX, 240.0, NecroGold, 12, 140, 16, 2));
        }
    }

    private static void EmitFallingGiantSword(BulletManager manager, Giants state, GiantOneTier tier, int launchAge)
    {
        const int settleFrames = 12;
        int impaleAge = launchAge + 50;
        int trembleStartAge = impaleAge + 14;
        int baseDetonateAge = impaleAge + 28;
        const double tipY = 196.0;

        state.SwordBlades.Clear();

        (double Dy, double[] Xs)[] ranks =
        [
            (0.0, [0.0]),
            (-18.0, [-12.0, 0.0, 12.0]),
            (-36.0, [-24.0, -12.0, 0.0, 12.0, 24.0]),
            (-56.0, [-36.0, -18.0, 0.0, 18.0, 36.0]),
            (-76.0, [-42.0, -21.0, 0.0, 21.0, 42.0]),
            (-96.0, [-27.0, 27.0]),
            (-116.0, [-44.0, -22.0, 0.0, 22.0, 44.0]),
            (-136.0, [-44.0, -22.0, 0.0, 22.0, 44.0]),
            (-156.0, [-46.0, -23.0, 0.0, 23.0, 46.0]),
            (-176.0, [-29.0, 29.0]),
            (-196.0, [-46.0, -23.0, 0.0, 23.0, 46.0]),
            (-216.0, [-48.0, -24.0, 0.0, 24.0, 48.0]),
            (-236.0, [-31.0, 31.0]),
            (-256.0, [-48.0, -24.0, 0.0, 24.0, 48.0]),
            (-276.0, [-48.0, -24.0, 0.0, 24.0, 48.0]),
            (-296.0, [-48.0, -24.0, 0.0, 24.0, 48.0]),
            (-316.0, [-108.0, -90.0, -72.0, -54.0, -36.0, -18.0, 0.0, 18.0, 36.0, 54.0, 72.0, 90.0, 108.0]),
            (-334.0, [-90.0, -72.0, -54.0, -36.0, -18.0, 0.0, 18.0, 36.0, 54.0, 72.0, 90.0]),
            (-354.0, [-14.0, 0.0, 14.0]),
            (-374.0, [-14.0, 0.0, 14.0]),
            (-396.0, [-14.0, 0.0, 14.0]),
            (-418.0, [-24.0, -12.0, 0.0, 12.0, 24.0]),
        ];

        for (int rank = 0; rank < ranks.Length; rank++)
        {
            (double dy, double[] xs) = ranks[rank];
            double tTip = 1.0 - rank / 21.0;
            int detonateAge = baseDetonateAge + rank;

            foreach (double dx in xs)
            {
                double tx = state.SlamX + dx;
                double ty = tipY + dy;
                double sx = tx;
                double sy = ty - 18.0;
                const double dist = 18.0;
                double brake = 2.0 * dist / (settleFrames * (settleFrames - 1));
                double v0Settle = settleFrames * brake;

                double guardDrag = Math.Abs(dx) > 48.0 ? 0.55 : 0.0;
                double v0Plunge = 1.80 + tTip * 1.10 - guardDrag * 0.4;
                double accel = 0.28 + tTip * 0.14;
                double maxSpd = tier.SwordBaseMaxSpeed + tTip * tier.SwordTipBonus - guardDrag;

                BulletEntity blade = Shot(manager, sx, sy, Down, v0Settle,
                    BulletKind.Knife, 2.3, GiantBladeCyan, 240);
                blade.IgnoreOffscreen = true;
                blade.Angle = Down;
                blade.Brake = brake;
                blade.BrakeFloor = 0.0;

                int capturedRank = rank;
                double capturedDx = dx;
                double impaleX = tx;
                blade.OnUpdate = (b, _, _, sink) =>
                {
                    if (!b.Alive || b.CancelTimer > 0)
                        return;
                    if (b.Age == settleFrames)
                    {
                        b.X = tx;
                        b.Y = ty;
                        b.Vx = 0.0;
                        b.Vy = 0.0;
                        b.Brake = 0.0;
                        b.Angle = Down;
                    }
                    else if (b.Age == launchAge)
                    {
                        b.SetVelocity(Down, v0Plunge);
                        b.Accel = accel;
                        b.MaxSpeed = maxSpd;
                        b.BaseSpeed = maxSpd;
                        b.AuraSlowed = false;
                    }
                    else if (b.Age == impaleAge)
                    {
                        impaleX = b.X;
                        b.Vx = 0.0;
                        b.Vy = 0.0;
                        b.Accel = 0.0;
                        b.MaxSpeed = 0.0;
                        b.Y = Math.Min(b.Y, H - 14.0);
                    }
                    else if (b.Age >= trembleStartAge && b.Age < detonateAge)
                    {
                        b.X = impaleX + (b.Age % 2 == 0 ? 1.8 : -1.8);
                    }
                    else if (b.Age == detonateAge)
                    {
                        b.X = impaleX;
                        if (sink != null)
                            EmitSwordShatterShards(sink, b.X, b.Y, capturedDx, capturedRank, tier);
                        b.StartCancel(b.X, b.Y, accent: NecroGold);
                        b.OnUpdate = null;
                    }
                };

                state.SwordBlades.Add(blade);
            }
        }
    }

    private static void EmitSwordTrailingWake(BulletManager manager, double slamX, int local, GiantOneTier tier)
    {
        int beat = (local - 92) / tier.WakeStepFrames;
        double wakeY = Math.Clamp(48.0 + (local - 92) * 6.4, 24.0, tier.WakeMaxY);
        for (int s = -1; s <= 1; s += 2)
        {
            double innerX = Math.Clamp(slamX + s * (28.0 + (beat % 2) * 14.0), 18.0, W - 18.0);
            double innerAngle = Down - s * (0.20 + (beat % 3) * 0.05);
            BulletEntity innerWake = Shot(manager, innerX, wakeY, innerAngle, 3.60, BulletKind.Rice, 2.1, GiantBladeCyan, 360);
            innerWake.Brake = 0.052;
            innerWake.BrakeFloor = tier.InnerWakeFloor;

            if (beat % tier.OuterWingMod == 0)
            {
                int wingIdx = beat / tier.OuterWingMod;
                double outerX = Math.Clamp(slamX + s * (52.0 + (wingIdx % 2) * 14.0), 18.0, W - 18.0);
                double outerY = Math.Max(26.0, wakeY - 14.0);
                double outerAngle = Down - s * (1.02 + (wingIdx % 3) * 0.14);
                BulletEntity outerWake = Shot(manager, outerX, outerY, outerAngle, 3.55, BulletKind.Rice, 2.1, GiantBladeCyan, 360);
                outerWake.Brake = 0.048;
                outerWake.BrakeFloor = tier.OuterWakeFloor;
            }
        }
    }

    private static void EmitSwordShatterShards(IBulletSink sink, double x, double y, double dx, int rank, GiantOneTier tier)
    {
        static void SpawnGoldShard(IBulletSink targetSink, double sx, double sy, int dir, double loft,
            double v0, double accel, double maxSpd, double ay, double maxVy)
        {
            double launchAngle = dir > 0 ? -loft : Math.PI + loft;
            BulletEntity shard = BulletEntity.CreateAngle(sx, sy, launchAngle, v0, BulletKind.Scale, 2.3, NecroGold, 520);
            shard.Accel = accel;
            shard.MaxSpeed = maxSpd;
            shard.BaseSpeed = maxSpd;
            shard.Ay = ay;
            shard.OnUpdate = (b, _, _, _) =>
            {
                if (!b.Alive || b.CancelTimer > 0)
                    return;
                if (b.Vy > maxVy)
                    b.Vy = maxVy;
                b.Angle = Math.Atan2(b.Vy, b.Vx);
            };
            targetSink.AddEnemyBullet(shard);
        }

        if (rank % tier.ShatterRankMod == 0 && Math.Abs(dx) < 0.5)
        {
            double halfW = rank == 0 ? 8.0 : (rank >= 18 ? 18.0 : (rank == 16 ? 52.0 : 42.0));
            double loft = y >= 460.0 ? 0.22 : (y < 240.0 ? 0.38 : 0.14);

            for (int dir = -1; dir <= 1; dir += 2)
            {
                double sx = Math.Clamp(x + dir * halfW, 18.0, W - 18.0);
                for (int i = 0; i < tier.ShatterSpeedTiers; i++)
                {
                    double v0 = tier.ShardV0 + i * tier.ShardV0Step;
                    double accel = tier.ShardAccel + i * tier.ShardAccelStep;
                    double maxSpd = tier.ShardBaseMaxSpeed + i * tier.ShardMaxSpeedStep;
                    SpawnGoldShard(sink, sx, y, dir, loft, v0, accel, maxSpd, tier.ShardGravity, tier.ShardMaxVy);
                }
            }
            return;
        }

        if (rank == 16 && Math.Abs(dx) >= 100.0)
        {
            int dir = Math.Sign(dx);
            double sx = Math.Clamp(x, 18.0, W - 18.0);
            SpawnGoldShard(sink, sx, y, dir, 0.36, 1.20, 0.052, tier.GuardTipMaxSpeed, tier.ShardGravity, tier.ShardMaxVy);
        }
        else if (tier.ShatterSpeedTiers >= 4 && rank == 17 && Math.Abs(dx) >= 88.0)
        {
            int dir = Math.Sign(dx);
            double sx = Math.Clamp(x, 18.0, W - 18.0);
            SpawnGoldShard(sink, sx, y, dir, 0.44, 1.10, 0.048, tier.GuardTipMaxSpeed - 0.35, tier.ShardGravity, tier.ShardMaxVy);
        }
    }

    private static void SpawnBrakedConstruct(BulletManager manager, double sx, double sy, double tx, double ty,
        double holdAngle, int settleFrames, BulletKind kind, double radius, BulletColor color, int lifetime,
        string? slotOverride, int launchAge, double launchSpeed, double launchAccel, double launchMaxSpeed,
        double launchTurnRate = 0.0, int launchTurnFrames = 0, double launchBrake = 0.0, double launchBrakeFloor = 0.0)
    {
        double dx = tx - sx;
        double dy = ty - sy;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        double moveAngle = dist < 0.5 ? holdAngle : Math.Atan2(dy, dx);
        double brake = dist < 0.5 ? 0.0 : 2.0 * dist / (settleFrames * (settleFrames - 1));
        double v0 = settleFrames * brake;

        BulletEntity bullet = Shot(manager, dist < 0.5 ? tx : sx, dist < 0.5 ? ty : sy, moveAngle, v0,
            kind, radius, color, lifetime);
        if (slotOverride != null)
            bullet.SlotOverride = slotOverride;
        bullet.Angle = dist < 0.5 ? holdAngle : moveAngle;
        bullet.Brake = brake;
        bullet.BrakeFloor = 0.0;
        bullet.OnUpdate = (b, _, _, _) =>
        {
            if (!b.Alive || b.CancelTimer > 0)
                return;
            if (b.Age == settleFrames)
            {
                b.X = tx;
                b.Y = ty;
                b.Vx = 0.0;
                b.Vy = 0.0;
                b.Brake = 0.0;
                b.Angle = holdAngle;
            }
            else if (b.Age == launchAge)
            {
                b.SetVelocity(holdAngle, launchSpeed);
                b.Accel = launchAccel;
                b.MaxSpeed = launchMaxSpeed;
                b.BaseSpeed = launchMaxSpeed > 0.0 ? launchMaxSpeed : launchSpeed;
                b.TurnRate = launchTurnRate;
                b.TurnFrames = launchTurnFrames;
                b.Brake = launchBrake;
                b.BrakeFloor = launchBrakeFloor;
                b.AuraSlowed = false;
                b.OnUpdate = null;
            }
        };
    }

    private static void EmitCrescentSlashBeat(BulletManager manager, Giants state,
        int step, int sweepSteps, int side, int local, GiantOneTier tier, double px, double py)
    {
        const int settleFrames = 9;
        double u = step / (double)(sweepSteps - 1);
        double arcAngle = Down + side * (1.74 - 3.48 * u);
        double tangent = arcAngle - side * (Math.PI * 0.5);
        double cosA = Math.Cos(arcAngle);
        double sinA = Math.Sin(arcAngle);
        double cosT = Math.Cos(tangent);
        double sinT = Math.Sin(tangent);

        double wingSpread = tier.WingSpread;
        double s0 = tier.CrescentBaseSpeed;
        double ds = tier.CrescentSpeedStep;
        double accel = tier.CrescentAccel;

        if (!tier.FourCrescentLayers)
        {
            // 3-layer crescent (Tier 0 & Tier 1)
            EmitCrescentNode(235.0, 15.0, arcAngle + side * wingSpread, 54 + step,
                1.15, accel, s0, -side * 0.0034, 36);

            EmitCrescentNode(180.0, 13.0, arcAngle - side * wingSpread, 56 + (sweepSteps - 1 - step),
                1.20, accel + 0.006, s0 + ds, side * 0.0034, 36);

            EmitCrescentNode(125.0, 11.0, arcAngle, 60 + step,
                1.30, accel + 0.012, s0 + ds * 2.0, 0.0, 0);
        }
        else
        {
            // 4-layer grand crescent (Tier 2 & Tier 3)
            EmitCrescentNode(240.0, 15.0, arcAngle + side * wingSpread, 54 + step,
                1.20, accel, s0, -side * 0.0036, 38);

            EmitCrescentNode(198.0, 14.0, arcAngle - side * wingSpread, 56 + (sweepSteps - 1 - step),
                1.24, accel + 0.006, s0 + ds, side * 0.0036, 38);

            EmitCrescentNode(156.0, 12.0, arcAngle + side * (wingSpread * 0.45), 60 + step,
                1.32, accel + 0.012, s0 + ds * 2.0, -side * 0.0022, 34);

            EmitCrescentNode(114.0, 11.0, arcAngle, 64 + (sweepSteps - 1 - step),
                1.42, accel + 0.018, s0 + ds * 3.0, 0.0, 0);
        }

        void EmitCrescentNode(double radius, double skid, double releaseAngle, int launchLocal,
            double v0, double accel, double maxSpeed, double turnRate, int turnFrames)
        {
            double tx = Math.Clamp(state.CrescentPivotX + cosA * radius, 20.0, W - 20.0);
            double ty = Math.Clamp(state.CrescentPivotY + sinA * radius, 22.0, 390.0);
            double dpx = tx - px;
            double dpy = ty - py;
            if (dpx * dpx + dpy * dpy < 96.0 * 96.0)
                return;

            double sx = Math.Clamp(tx - cosT * skid, 8.0, W - 8.0);
            double sy = Math.Clamp(ty - sinT * skid, 8.0, 410.0);

            SpawnBrakedConstruct(manager, sx, sy, tx, ty, releaseAngle, settleFrames,
                BulletKind.Knife, 2.3, GiantBladeCyan, 540, slotOverride: null,
                launchAge: launchLocal - local, launchSpeed: v0, launchAccel: accel, launchMaxSpeed: maxSpeed,
                launchTurnRate: turnRate, launchTurnFrames: turnFrames);
        }
    }
}
