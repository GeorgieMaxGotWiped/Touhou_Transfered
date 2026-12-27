using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Boss;

/// <summary>
/// 第二面「末地最底层 ~ Dragon's Nest」的 Boss 弹幕：
///
///   · 道中：End Stone Protector —— 专属非符（开合磐石织廊）+ 石符「Immobile Protector's Wraith」（单主轴重砸掀石·震地连弹）
///   · 关底：Ender Dragon —— 一非（正反双旋弯弧鳞弹 × 缓刹双翼光玉）/ 二非（三环晶阵定型翻面旋出 × 侧翼墙反环玉）/
///     三非（双翼镜像螺旋针弹 × 龙冠定型金鳞弧），以及燃符 / 晶符 / 龙符 三张符 + Last Spell 超符「Superiority」
/// </summary>
public static class Stage2Spells
{
    // ---- 石守护者原生素材与原色图集配色（不叠加染色）----
    private const string EndStoneBlockSprite = "backgrounds/stage2/Enchanted_End_Stone.png";
    private static readonly BulletColor EndStoneGold = new(248, 212, 64);
    private static readonly BulletColor EndStoneAmethyst = new(192, 92, 248);
    private static readonly BulletColor VineEmerald = new(48, 224, 96);
    private static readonly BulletColor CrimsonEye = new(236, 52, 62);
    private static readonly double[] ProtectorAnchors = { 288.0, 224.0, 352.0, 248.0, 328.0 };

    internal sealed class ProtectorRock
    {
        public required BulletEntity Bullet;
        public bool IsBoulder;
        public bool Heaved;
    }

    internal sealed class ProtectorState
    {
        public readonly List<ProtectorRock> Rocks = new();
    }

    // ---- 末影龙配色 ----
    private static readonly BulletColor DragonFire = new(255, 140, 48);
    private static readonly BulletColor DragonFireHot = new(255, 92, 28);
    private static readonly BulletColor DragonFirePale = new(255, 214, 120);
    private static readonly BulletColor LightCyan = new(140, 206, 255);
    private static readonly BulletColor CrystalMagenta = new(244, 68, 212);
    private static readonly BulletColor CrystalCyan = new(64, 224, 240);
    private static readonly BulletColor CrystalViolet = new(168, 84, 244);
    private static readonly BulletColor CrystalSilver = new(248, 250, 255);
    private static readonly BulletColor TealDragon = new(96, 216, 208);
    private static readonly BulletColor SuperGold = new(255, 220, 120);
    private static readonly BulletColor SuperGoldDim = new(255, 186, 72);
    private static readonly BulletColor SuperWhite = new(255, 252, 230);

    private const double Tau = Math.PI * 2.0;
    private const double Down = Math.PI / 2.0;
    private const double GoldenPhase = 0.6180339887498949;
    private const double AreaW = BossEntity.AreaWidth;

    // ================= 道中：End Stone Protector =================

    /// <summary>
    /// 道中非符：单主轴「开合磐石织廊」。
    /// 从守卫者双翼弧展并刹停成金色石拱 → 原地转角换色定格预警（翠绿右切 / 绯红左切）
    /// → 平滑加速滑切；偶波双翼合拢交织菱格，奇波中拱分裂横扫两翼。
    /// </summary>
    public static void NonSpellStoneProtector(BossEntity boss, BulletManager manager,
                                              int timer, double playerX, double playerY)
    {
        const int startFrame = 24;
        const int wavePeriod = 50;
        const int windupFrames = 11;
        const int pairCount = 8;
        const int beatInterval = 2;
        const int brakeFrames = 44;
        const int holdFrames = 18;

        boss.MoveSpeed = 1.65;
        boss.TargetY = 112.0 + Math.Sin(timer * 0.025) * 4.0;
        if (timer == 1)
            boss.TargetX = ProtectorAnchors[0];

        int firstWindup = startFrame - windupFrames;
        if (timer >= firstWindup && (timer - firstWindup) % wavePeriod == 0)
            boss.CueGesture(.55);
        if (timer < startFrame)
            return;

        int elapsed = timer - startFrame;
        int wave = elapsed / wavePeriod;
        int local = elapsed % wavePeriod;

        if (local < pairCount * beatInterval && local % beatInterval == 0)
        {
            int beat = local / beatInterval;
            bool closing = wave % 2 == 0;
            int idx = closing ? beat : (pairCount - 1 - beat);
            double t = pairCount <= 1 ? 0.0 : idx / (double)(pairCount - 1);
            double sway = Math.Sin(wave * 1.45) * 0.055;

            EmitProtectorArchPair(boss, manager, t, closing, sway, brakeFrames, holdFrames);
        }

        if (local == pairCount * beatInterval + 4)
            boss.TargetX = ProtectorAnchors[(wave + 1) % ProtectorAnchors.Length];
    }

    private static void EmitProtectorArchPair(BossEntity boss, BulletManager manager,
                                              double t, bool closing, double sway,
                                              int brakeFrames, int holdFrames)
    {
        const int turnFrames = 32;
        int pivotAt = brakeFrames + 1;
        int launchAt = brakeFrames + holdFrames + 1;

        BulletKind kind = closing ? BulletKind.Scale : BulletKind.Arrow;
        double fanAngle = closing ? (0.24 + t * 1.18) : (0.16 + t * 1.05);
        double launchSpeed = closing ? (3.1 + t * 5.6) : (2.8 + t * 4.4);
        double brake = launchSpeed / brakeFrames;
        double baseTurn = closing ? (0.003 + t * 0.005) : (0.0025 + t * 0.0045);
        double maxSpeed = closing ? (2.08 + (1.0 - t) * 0.44) : (2.06 + t * 0.42);

        for (int side = -1; side <= 1; side += 2)
        {
            double launchAngle = Down - side * fanAngle;
            double tilt = closing ? (0.06 + (1.0 - t) * 0.44) : (0.04 + t * 0.44);
            // 偶波左翼向右切、右翼向左切（合翼交叉）；奇波左翼向左切、右翼向右切（展翼扫角）
            double shearSign = closing ? side : -side;
            double shearAngle = Down + shearSign * tilt + sway;
            BulletColor armedColor = Math.Cos(shearAngle) >= 0.0 ? VineEmerald : CrimsonEye;

            BulletEntity shard = BulletEntity.CreateAngle(
                boss.X + side * 12.0, boss.Y + 6.0,
                launchAngle, launchSpeed, kind, 2.4, EndStoneGold, lifetime: 520);
            shard.Brake = brake;
            shard.BrakeFloor = 0.0;
            shard.TurnRate = side * baseTurn;
            shard.TurnFrames = turnFrames;
            shard.OnUpdate = (b, _, _, _) =>
            {
                if (b.Age == pivotAt)
                {
                    b.Vx = 0.0;
                    b.Vy = 0.0;
                    b.Brake = 0.0;
                    b.TurnRate = 0.0;
                    b.TurnFrames = 0;
                    b.Angle = shearAngle;
                    b.Color = armedColor;
                }
                else if (b.Age == launchAt)
                {
                    b.SetVelocity(shearAngle, 0.50);
                    b.Accel = 0.038;
                    b.MaxSpeed = maxSpeed;
                    b.OnUpdate = null;
                }
            };
            manager.AddEnemyBullet(shard);
        }
    }

    /// <summary>
    /// 石符「Immobile Protector's Wraith」：单主轴「重砸掀石 · 震地连弹」。
    /// 守卫者原地不动，按节拍重砸将原生附魔末地石块向上高抛，受真实重力在顶点滞空裂出碎石；
    /// 下一次重砸落地时，中上场下坠中的石块与碎石会被震地统一再掀飞一次，全程零自绘提示、无副轴。
    /// </summary>
    public static void SpellImmobileProtectorWraith(BossEntity boss, BulletManager manager,
                                                    int timer, double dt, double playerX, double playerY)
    {
        const int startFrame = 16;
        const int slamPeriod = 82;
        const int windupFrames = 11;
        const int boulderCount = 6;

        ProtectorState state = boss.Stage2ProtectorPattern ??= new ProtectorState();
        if (timer == 1)
            state.Rocks.Clear();

        // 清理已离场或已进入消弹状态的追踪项
        for (int i = state.Rocks.Count - 1; i >= 0; i--)
        {
            BulletEntity b = state.Rocks[i].Bullet;
            if (!b.Alive || b.CancelTimer > 0)
                state.Rocks.RemoveAt(i);
        }

        // 不动守卫者：锁定中上场，仅在重砸节拍做沉重的下压顿挫
        boss.TargetX = AreaW / 2.0;

        int firstWindup = startFrame - windupFrames;
        if (timer >= firstWindup && (timer - firstWindup) % slamPeriod == 0)
            boss.CueGesture(.55);

        if (timer < startFrame)
        {
            boss.MoveSpeed = 1.6;
            boss.TargetY = 112.0;
            return;
        }

        int elapsed = timer - startFrame;
        int slamIndex = elapsed / slamPeriod;
        int local = elapsed % slamPeriod;

        if (local < 10)
        {
            boss.MoveSpeed = 2.6;
            boss.TargetY = 124.0;
        }
        else
        {
            boss.MoveSpeed = 1.2;
            boss.TargetY = 112.0;
        }

        if (local != 0)
            return;

        // 震地二次掀飞：中上场正在下坠的石块与碎石在重砸瞬间集体向上弹起一次
        foreach (ProtectorRock rock in state.Rocks)
        {
            if (rock.Heaved)
                continue;
            BulletEntity b = rock.Bullet;
            if (!b.Alive || b.CancelTimer > 0)
                continue;
            if (b.Y < 120.0 || b.Y > 390.0 || b.Vy <= 0.25)
                continue;

            rock.Heaved = true;
            b.Vy = rock.IsBoulder ? -1.05 : -1.20;
            double outward = b.X >= AreaW / 2.0 ? 0.16 : -0.16;
            b.Vx = Math.Clamp(b.Vx + outward, -2.05, 2.05);
            b.Angle = Math.Atan2(b.Vy, b.Vx);
            if (!rock.IsBoulder)
                b.Color = EndStoneAmethyst;
        }

        // 本拍重砸：向空中高抛 6 块附魔末地石块，交替错开水平落点相位
        double phaseShift = (slamIndex % 2 == 0 ? -0.14 : 0.14) + Math.Sin(slamIndex * 1.35) * 0.10;
        for (int i = 0; i < boulderCount; i++)
        {
            double u = -1.0 + 2.0 * i / (boulderCount - 1);
            double span = Math.Clamp(u + phaseShift, -1.18, 1.18);
            double vx = span * 1.48;
            double vy = -2.38 + Math.Abs(u) * 0.62;

            LaunchEndStoneBoulder(boss, manager, state, vx, vy);
        }
    }

    private static void LaunchEndStoneBoulder(BossEntity boss, BulletManager manager,
                                              ProtectorState state, double vx, double vy)
    {
        const double boulderGravity = 2.40;
        const double maxBoulderVy = 2.75;
        const double shardGravity = 2.10;
        const double maxShardVy = 2.35;

        double speed = Math.Sqrt(vx * vx + vy * vy);
        double angle = Math.Atan2(vy, vx);
        BulletEntity boulder = BulletEntity.CreateAngle(
            boss.X, boss.Y + 6.0, angle, speed, BulletKind.Big, 5.0, EndStoneGold, lifetime: 620);
        boulder.HasCustomSprite = true;
        boulder.SpritePath = EndStoneBlockSprite;
        boulder.SpriteSize = 26;
        boulder.SpriteGlowColor = EndStoneAmethyst;
        boulder.SpriteGlowPadding = 2;
        boulder.Ay = boulderGravity;
        boulder.BounceLeft = 1;
        boulder.BounceBottom = false;
        boulder.BounceMargin = 14.0;
        boulder.BounceSpeedScale = 0.85;

        bool fractured = false;
        boulder.OnUpdate = (b, _, _, sink) =>
        {
            if (b.Vy > maxBoulderVy)
                b.Vy = maxBoulderVy;

            if (!fractured && b.Vy >= 0.0 && sink != null)
            {
                fractured = true;
                // 到达抛物线顶点时裂出 3 颗受重力拖尾的末地石碎石（仅在未被 Bomb 消弹时执行）
                for (int k = -1; k <= 1; k++)
                {
                    double svx = b.Vx + k * 0.50;
                    double svy = -0.52 - Math.Abs(k) * 0.18;
                    double sspd = Math.Sqrt(svx * svx + svy * svy);
                    double sang = Math.Atan2(svy, svx);

                    BulletEntity shard = BulletEntity.CreateAngle(
                        b.X, b.Y, sang, sspd, BulletKind.Circle, 2.5, EndStoneGold, lifetime: 600);
                    shard.SlotOverride = "g02_00";
                    shard.Ay = shardGravity;
                    shard.BounceLeft = 1;
                    shard.BounceBottom = false;
                    shard.BounceMargin = 10.0;
                    shard.BounceSpeedScale = 0.85;
                    shard.OnUpdate = static (s, _, _, _) =>
                    {
                        if (s.Vy > maxShardVy)
                            s.Vy = maxShardVy;
                    };
                    sink.AddEnemyBullet(shard);
                    state.Rocks.Add(new ProtectorRock { Bullet = shard, IsBoulder = false });
                }
            }
        };

        manager.AddEnemyBullet(boulder);
        state.Rocks.Add(new ProtectorRock { Bullet = boulder, IsBoulder = true });
    }

    // ================= 关底：Ender Dragon 非符 =================

    private static readonly (double X, double Y)[] DragonNonSpell1Anchors =
    {
        (288.0, 110.0), (186.0, 122.0), (376.0, 116.0), (214.0, 124.0), (390.0, 110.0),
    };

    private static readonly (double X, double Y)[] DragonNonSpell2Anchors =
    {
        (288.0, 114.0), (176.0, 128.0), (400.0, 128.0), (242.0, 108.0), (334.0, 108.0),
    };

    private static readonly (double X, double Y)[] DragonNonSpell3Anchors =
    {
        (288.0, 108.0), (192.0, 120.0), (384.0, 120.0), (236.0, 112.0), (340.0, 112.0),
    };

    /// <summary>
    /// 关底一非（位于燃符「Fireball Barrage」之前）：正反双旋弯弧鳞弹 × 缓刹双翼光玉。
    /// 主轴六拍正反交替 12 臂弯弧鳞弹交织出东方风螺旋花瓣格网；副轴双翼三联缓刹紫光玉稳步压场。
    /// </summary>
    public static void NonSpellEnderDragon1(BossEntity boss, BulletManager manager,
                                            int timer, double playerX, double playerY)
    {
        const int cycle = 128;
        int elapsed = Math.Max(0, timer - 1);
        int wave = elapsed / cycle;
        int local = elapsed % cycle;

        boss.MoveSpeed = 2.0;
        if (timer == 1)
            boss.MoveTo(DragonNonSpell1Anchors[0].X, DragonNonSpell1Anchors[0].Y);
        if (local == 0)
            boss.CueGesture(0.65);
        if (local == 72)
        {
            var next = DragonNonSpell1Anchors[(wave + 1) % DragonNonSpell1Anchors.Length];
            boss.MoveTo(next.X, next.Y);
        }

        // 主轴：第 12, 22, 32, 42, 52, 62 帧正反交替展开 12 臂有限弯弧鳞弹（单一部分单一弹形：Scale）
        if (local >= 12 && local <= 62 && (local - 12) % 10 == 0)
        {
            int step = (local - 12) / 10;
            int dir = step % 2 == 0 ? 1 : -1;
            BulletColor col = dir > 0 ? CrystalMagenta : DragonFire;
            const int arms = 12;
            double baseAngle = wave * GoldenPhase * (Tau / arms) + step * (Tau / (arms * 6.0));
            double speed = 1.95 + (step / 2) * 0.28;
            double maxSpeed = 2.65 + (step / 2) * 0.16;

            for (int i = 0; i < arms; i++)
            {
                BulletEntity scale = BulletEntity.CreateAngle(
                    boss.X, boss.Y, baseAngle + i * Tau / arms, speed,
                    BulletKind.Scale, 2.5, col, lifetime: 460);
                scale.TurnRate = dir * 0.011;
                scale.TurnFrames = 36;
                scale.Accel = 0.012;
                scale.MaxSpeed = maxSpeed;
                manager.AddEnemyBullet(scale);
            }
        }

        // 副轴：换位呼吸拍放出双翼缓刹紫光玉（Big / big24）
        if (local == 76)
        {
            double phaseJitter = Math.Sin(wave * 1.15) * 0.08;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int k = 0; k < 3; k++)
                {
                    double angle = Down + side * (0.14 + k * 0.34) + phaseJitter;
                    BulletEntity orb = BulletEntity.CreateAngle(
                        boss.X + side * 28.0, boss.Y + 8.0, angle, 3.20 - k * 0.25,
                        BulletKind.Big, 4.5, CrystalViolet, lifetime: 480);
                    orb.SlotOverride = "big24";
                    orb.Brake = 0.028;
                    orb.BrakeFloor = 1.55 + k * 0.14;
                    manager.AddEnemyBullet(orb);
                }
            }
        }
    }

    /// <summary>
    /// 关底二非（位于晶符「End Crystal Resonance」之前）：三环晶阵定型翻面旋出 × 侧翼墙反环玉。
    /// 主轴先高速展环急刹定格为银白米弹，原地转角亮出青/紫原色再切线旋出；副轴侧翼墙反环玉封底角。
    /// </summary>
    public static void NonSpellEnderDragon2(BossEntity boss, BulletManager manager,
                                            int timer, double playerX, double playerY)
    {
        const int cycle = 120;
        int elapsed = Math.Max(0, timer - 1);
        int wave = elapsed / cycle;
        int local = elapsed % cycle;

        boss.MoveSpeed = 2.1;
        if (timer == 1)
            boss.MoveTo(DragonNonSpell2Anchors[0].X, DragonNonSpell2Anchors[0].Y);
        if (local == 4)
            boss.CueGesture(0.70);
        if (local == 64)
        {
            var next = DragonNonSpell2Anchors[(wave + 1) % DragonNonSpell2Anchors.Length];
            boss.MoveTo(next.X, next.Y);
        }

        // 主轴：三层先摆形定格、再翻面旋出的米弹晶阵（单一部分单一弹形：Rice）
        if (local == 10 || local == 22 || local == 34)
        {
            int ringIdx = (local - 10) / 12;
            const int count = 24;
            const int brakeFrames = 26;
            const int holdFrames = 18;
            double v0 = 6.8 - ringIdx * 1.4;
            double brake = v0 / brakeFrames;
            int twistSign = ((wave + ringIdx) % 2 == 0) ? 1 : -1;
            BulletColor armedColor = twistSign > 0 ? CrystalCyan : CrystalViolet;
            double maxSpeed = 2.70 - ringIdx * 0.22;

            for (int i = 0; i < count; i++)
            {
                double theta = wave * GoldenPhase * (Tau / count) + ringIdx * (Tau / (count * 3.0)) + i * Tau / count;
                double launchAngle = theta + twistSign * 0.42;

                BulletEntity rice = BulletEntity.CreateAngle(
                    boss.X, boss.Y, theta, v0, BulletKind.Rice, 2.4, CrystalSilver, lifetime: 520);
                rice.SlotOverride = "g04_00";
                rice.Brake = brake;
                rice.BrakeFloor = 0.0;
                rice.OnUpdate = (b, _, _, _) =>
                {
                    if (b.CancelTimer > 0 || !b.Alive)
                        return;

                    if (b.Age == brakeFrames + 1)
                    {
                        b.Vx = 0.0;
                        b.Vy = 0.0;
                        b.Brake = 0.0;
                        b.Angle = launchAngle;
                        b.SlotOverride = null;
                        b.Color = armedColor;
                    }
                    else if (b.Age == brakeFrames + holdFrames + 1)
                    {
                        b.SetVelocity(launchAngle, 0.70);
                        b.Accel = 0.036;
                        b.MaxSpeed = maxSpeed;
                        b.BaseSpeed = maxSpeed;
                        b.AuraSlowed = false;
                        b.TurnRate = twistSign * 0.0045;
                        b.TurnFrames = 24;
                        b.OnUpdate = null;
                    }
                };
                manager.AddEnemyBullet(rice);
            }
        }

        // 副轴：侧翼一次反弹环玉（Circle / g02_00）
        if (local == 72)
        {
            double sway = Math.Sin(wave * 1.25) * 0.09;
            for (int side = -1; side <= 1; side += 2)
            {
                for (int k = 0; k < 2; k++)
                {
                    double angle = Down + side * (0.78 + k * 0.24) + sway;
                    BulletEntity orb = BulletEntity.CreateAngle(
                        boss.X + side * 22.0, boss.Y + 6.0, angle, 2.65 + k * 0.25,
                        BulletKind.Circle, 2.5, CrystalMagenta, lifetime: 520);
                    orb.SlotOverride = "g02_00";
                    orb.BounceLeft = 1;
                    orb.BounceBottom = false;
                    orb.BounceMargin = 10.0;
                    orb.BounceSpeedScale = 0.85;
                    manager.AddEnemyBullet(orb);
                }
            }
        }
    }

    /// <summary>
    /// 关底三非（位于龙符「One with the Dragons」之前）：双翼镜像螺旋针弹 × 龙冠定型金鳞弧。
    /// 主轴自龙翼两侧交替旋出镜像 6 臂有限弧度针弹；副轴在头顶摆出白鳞龙冠，转金翻面后集体俯冲。
    /// </summary>
    public static void NonSpellEnderDragon3(BossEntity boss, BulletManager manager,
                                            int timer, double playerX, double playerY)
    {
        const int cycle = 144;
        int elapsed = Math.Max(0, timer - 1);
        int wave = elapsed / cycle;
        int local = elapsed % cycle;

        boss.MoveSpeed = 2.0;
        if (timer == 1)
            boss.MoveTo(DragonNonSpell3Anchors[0].X, DragonNonSpell3Anchors[0].Y);
        if (local == 0)
            boss.CueGesture(0.75, special: true);
        if (local == 82)
        {
            var next = DragonNonSpell3Anchors[(wave + 1) % DragonNonSpell3Anchors.Length];
            boss.MoveTo(next.X, next.Y);
        }

        // 主轴：双翼镜像 6 臂螺旋针弹（单一部分单一弹形：Arrow）
        if (local >= 10 && local <= 66 && (local - 10) % 8 == 0)
        {
            int step = (local - 10) / 8;
            double wingSpin = wave % 2 == 0 ? 1.0 : -1.0;
            double speed = 1.90 + 0.45 * Math.Sin(step * Math.PI / 7.0);
            const int arms = 6;

            for (int side = -1; side <= 1; side += 2)
            {
                double sx = boss.X + side * 46.0;
                double sy = boss.Y + 6.0;
                double baseAngle = Down - side * wingSpin * (step * 0.145) - side * (wave * GoldenPhase * (Tau / arms));
                BulletColor col = side < 0 ? TealDragon : CrystalViolet;

                for (int i = 0; i < arms; i++)
                {
                    BulletEntity needle = BulletEntity.CreateAngle(
                        sx, sy, baseAngle + i * Tau / arms, speed,
                        BulletKind.Arrow, 2.4, col, lifetime: 460);
                    needle.TurnRate = -side * wingSpin * 0.0055;
                    needle.TurnFrames = 32;
                    needle.Accel = 0.008;
                    needle.MaxSpeed = 2.75;
                    manager.AddEnemyBullet(needle);
                }
            }
        }

        // 副轴：头顶摆出 9 枚龙冠白鳞，定格翻金后再齐射俯冲（单一部分单一弹形：Scale）
        if (local == 76)
        {
            const int crownCount = 9;
            const int brakeFrames = 22;
            const int holdFrames = 16;
            double sway = Math.Sin(wave * 1.618) * 0.14;

            for (int k = 0; k < crownCount; k++)
            {
                int offset = k - 4;
                double archAngle = -Down + offset * 0.30;
                const double v0 = 5.6;
                double diveAngle = Down + offset * 0.17 + sway;
                double maxSpeed = 2.60 - Math.Abs(offset) * 0.08;

                BulletEntity scale = BulletEntity.CreateAngle(
                    boss.X, boss.Y - 4.0, archAngle, v0,
                    BulletKind.Scale, 2.5, CrystalSilver, lifetime: 500);
                scale.SlotOverride = "g01_15";
                scale.Brake = v0 / brakeFrames;
                scale.BrakeFloor = 0.0;
                scale.OnUpdate = (b, _, _, _) =>
                {
                    if (b.CancelTimer > 0 || !b.Alive)
                        return;

                    if (b.Age == brakeFrames + 1)
                    {
                        b.Vx = 0.0;
                        b.Vy = 0.0;
                        b.Brake = 0.0;
                        b.Angle = diveAngle;
                        b.SlotOverride = null;
                        b.Color = SuperGold;
                    }
                    else if (b.Age == brakeFrames + holdFrames + 1)
                    {
                        b.SetVelocity(diveAngle, 0.70);
                        b.Accel = 0.028;
                        b.MaxSpeed = maxSpeed;
                        b.BaseSpeed = maxSpeed;
                        b.AuraSlowed = false;
                        b.OnUpdate = null;
                    }
                };
                manager.AddEnemyBullet(scale);
            }
        }
    }

    // ================= 关底符卡 =================

    /// <summary>燃符「Fireball Barrage」：幕1 中央定点蓄爆轰炸阵+侧翼折返火球 / 幕2 绕场巡航焰带+顶部入场封锁带。</summary>
    public static void SpellFireballBarrage(BossEntity boss, BulletManager manager,
                                            int timer, double dt, double playerX, double playerY)
    {
        int elapsed = Math.Max(0, timer - 1);
        int cycle = elapsed % 720;
        int phase = cycle / 360;
        int rounds = elapsed / 720;
        int releaseGap = Math.Max(46, 56 - rounds * 5);

        if (phase == 0)
        {
            if (cycle == 32 || (cycle >= 44 && (cycle - 44) % releaseGap == releaseGap - 12))
                boss.CueGesture(.62);

            if (cycle < 44)
            {
                boss.MoveSpeed = 2.4;
                boss.TargetX = AreaW / 2.0;
                boss.TargetY = 66.0 + Math.Sin(cycle * 0.06) * 4.0;
                return;
            }

            boss.MoveSpeed = 1.4;
            boss.TargetX = AreaW / 2.0;
            boss.TargetY = 66.0 + Math.Sin(timer * 0.05) * 6.0;

            int activeClock = cycle - 44;
            if (activeClock % releaseGap == 0)
            {
                int volley = activeClock / releaseGap;
                const int count = 5;
                double swayX = ((volley % 3) - 1) * 18.0;
                for (int i = 0; i < count; i++)
                {
                    double u = (i - 2) / 2.0;
                    double targetX = Math.Clamp(AreaW / 2.0 + u * 204.0 + swayX, 58.0, AreaW - 58.0);
                    double depthT = Math.Abs(u);
                    double targetY = (volley % 2 == 0)
                        ? 158.0 + (1.0 - depthT) * 118.0
                        : 168.0 + depthT * 116.0;
                    SpawnBombingFireball(manager, boss.X, boss.Y, targetX, targetY, volley, i);
                }
            }

            if (activeClock % 84 == 28)
            {
                for (int side = -1; side <= 1; side += 2)
                    SpawnFlankBounceFireball(manager, boss.X, boss.Y, side);
            }
            return;
        }

        // 幕2：绕场巡航 + 顶部入场火焰封锁带
        int t1 = cycle - 360;
        bool mirror = rounds % 2 == 1;
        double Xm(double x) => mirror ? AreaW - x : x;

        boss.MoveSpeed = 4.6;
        (double X, double Y) wp = t1 switch
        {
            < 60 => (Xm(84.0), 88.0),
            < 160 => (Xm(AreaW - 84.0), 98.0),
            < 230 => (Xm(AreaW - 108.0), 196.0),
            _ => (Xm(108.0), 196.0),
        };
        boss.TargetX = wp.X;
        boss.TargetY = wp.Y;

        if (t1 == 28 || t1 == 178)
            boss.CueGesture(.62);

        if (t1 >= 14 && t1 <= 342 && t1 % 7 == 0)
        {
            int seq = (t1 - 14) / 7;
            SpawnCruiseEmber(manager, boss.X, boss.Y, seq);
        }

        if (t1 == 40 || t1 == 190)
        {
            int waveIdx = t1 == 40 ? 0 : 1;
            double lineY = waveIdx == 0 ? 168.0 : 226.0;
            const int lineCount = 6;
            double step = (AreaW - 96.0) / lineCount;
            double halfStep = step * 0.5;
            double xOffset = waveIdx == 0 ? -halfStep * 0.45 : halfStep * 0.45;
            for (int i = 0; i < lineCount; i++)
            {
                double x = 48.0 + (i + 0.5) * step + xOffset;
                SpawnBarrageLineFireball(manager, x, lineY, waveIdx, i, lineCount);
            }
        }
    }

    private static void SpawnBombingFireball(BulletManager manager, double startX, double startY,
                                             double targetX, double targetY, int volley, int index)
    {
        const int travelFrames = 38;
        const int warnFrames = 18;
        double dx = targetX - startX;
        double dy = targetY - startY;
        double dist = Math.Sqrt(dx * dx + dy * dy);
        double ang = Math.Atan2(dy, dx);
        double v0 = 2.0 * dist / (travelFrames - 1);
        double brake = v0 / travelFrames;

        BulletEntity fireball = BulletEntity.CreateAngle(
            startX, startY, ang, v0, BulletKind.Big, 4.6,
            index % 2 == 0 ? DragonFireHot : DragonFirePale, lifetime: 260);
        fireball.SlotOverride = "big24";
        fireball.Brake = brake;
        fireball.BrakeFloor = 0.0;

        fireball.OnUpdate = (b, _, _, sink) =>
        {
            if (b.CancelTimer > 0 || !b.Alive)
                return;

            if (b.Age == travelFrames)
            {
                b.Vx = 0.0;
                b.Vy = 0.0;
                b.Brake = 0.0;
                b.Color = DragonFirePale;
                return;
            }

            if (b.Age >= travelFrames + 6 && b.Age < travelFrames + warnFrames)
            {
                b.Color = ((b.Age / 3) % 2 == 0) ? SuperWhite : DragonFireHot;
                return;
            }

            if (b.Age == travelFrames + warnFrames)
            {
                if (sink != null)
                {
                    double waveTilt = Math.Sin((volley + 1) * 1.15 + index * 0.45) * 0.14;
                    int curveDir = (volley + index) % 2 == 0 ? 1 : -1;
                    for (int k = -1; k <= 1; k++)
                    {
                        double outerAng = Down + k * 0.50 + waveTilt;
                        BulletEntity outerCircle = BulletEntity.CreateAngle(
                            b.X, b.Y, outerAng, 1.25, BulletKind.Circle, 2.5, DragonFireHot, lifetime: 420);
                        outerCircle.TurnRate = k == 0 ? curveDir * 0.011 : -Math.Sign(k) * 0.015;
                        outerCircle.TurnFrames = 32;
                        outerCircle.Accel = 0.022;
                        outerCircle.MaxSpeed = 2.60;
                        sink.AddEnemyBullet(outerCircle);

                        double innerAng = Down + k * 0.28 - waveTilt * 0.6;
                        BulletEntity innerCircle = BulletEntity.CreateAngle(
                            b.X, b.Y, innerAng, 0.85, BulletKind.Circle, 2.5,
                            k == 0 ? DragonFirePale : DragonFire, lifetime: 420);
                        innerCircle.Accel = 0.026;
                        innerCircle.MaxSpeed = 2.05 + (k == 0 ? 0.42 : 0.16);
                        sink.AddEnemyBullet(innerCircle);
                    }
                }
                b.StartCancel();
            }
        };

        manager.AddEnemyBullet(fireball);
    }

    private static void SpawnFlankBounceFireball(BulletManager manager, double startX, double startY, int side)
    {
        double launchAngle = Down - side * 1.18;
        BulletEntity fireball = BulletEntity.CreateAngle(
            startX, startY, launchAngle, 6.4, BulletKind.Big, 4.2, CrystalMagenta, lifetime: 260);
        fireball.SlotOverride = "big24";
        fireball.Brake = 0.04;
        fireball.BrakeFloor = 0.40;
        fireball.BounceLeft = 1;
        fireball.BounceMargin = 16.0;
        fireball.BounceSpeedScale = 0.80;

        int bouncedAge = -1;
        fireball.OnUpdate = (b, _, _, sink) =>
        {
            if (b.CancelTimer > 0 || !b.Alive)
                return;

            if (b.BounceLeft == 0 && bouncedAge < 0)
            {
                bouncedAge = b.Age;
                b.Brake = 0.18;
                b.BrakeFloor = 0.0;
            }

            if (bouncedAge >= 0 && b.Age >= bouncedAge + 14 && b.Age < bouncedAge + 28)
            {
                b.Color = ((b.Age / 3) % 2 == 0) ? SuperWhite : CrystalMagenta;
                return;
            }

            bool detonate = (bouncedAge >= 0 && b.Age == bouncedAge + 28) || (bouncedAge < 0 && b.Age == 110);
            if (detonate)
            {
                if (sink != null)
                {
                    double inwardAngle = Down + side * 0.32;
                    for (int k = -1; k <= 1; k++)
                    {
                        BulletEntity orb = BulletEntity.CreateAngle(
                            b.X, b.Y, inwardAngle + k * 0.16, 2.05 + (k + 1) * 0.32,
                            BulletKind.Circle, 2.5, k == 0 ? DragonFirePale : DragonFire, lifetime: 420);
                        orb.Accel = 0.012;
                        orb.MaxSpeed = 3.15;
                        sink.AddEnemyBullet(orb);
                    }
                }
                b.StartCancel();
            }
        };

        manager.AddEnemyBullet(fireball);
    }

    private static void SpawnCruiseEmber(BulletManager manager, double startX, double startY, int seq)
    {
        double driftAng = (seq % 2 == 0 ? 0.0 : Math.PI) + seq * 0.35;
        double launchAngle = Down + Math.Sin(seq * 0.55) * 0.34;
        int curveSign = seq % 2 == 0 ? 1 : -1;

        BulletEntity ember = BulletEntity.CreateAngle(
            startX, startY, driftAng, 0.45, BulletKind.Arrow, 2.4, DragonFirePale, lifetime: 460);
        ember.Brake = 0.03;
        ember.BrakeFloor = 0.0;
        ember.OnUpdate = (b, _, _, _) =>
        {
            if (b.CancelTimer > 0 || !b.Alive)
                return;

            if (b.Age == 32)
            {
                b.Vx = 0.0;
                b.Vy = 0.0;
                b.Brake = 0.0;
                b.Angle = launchAngle;
                b.Color = DragonFireHot;
            }
            else if (b.Age == 48)
            {
                b.SetVelocity(launchAngle, 0.65);
                b.Accel = 0.036;
                b.MaxSpeed = 2.75;
                b.TurnRate = curveSign * 0.006;
                b.TurnFrames = 26;
                b.OnUpdate = null;
            }
        };

        manager.AddEnemyBullet(ember);
    }

    private static void SpawnBarrageLineFireball(BulletManager manager, double x, double lineY,
                                                 int waveIdx, int index, int lineCount)
    {
        const double startY = -18.0;
        const int travelFrames = 42;
        double dist = lineY - startY;
        double v0 = 2.0 * dist / (travelFrames - 1);
        double brake = v0 / travelFrames;

        int fuseDelay = (waveIdx == 0 ? index : (lineCount - 1 - index)) * 4;
        int warnStart = travelFrames + fuseDelay;
        int detonateAt = warnStart + 16;

        BulletEntity fireball = BulletEntity.CreateAngle(
            x, startY, Down, v0, BulletKind.Big, 4.4,
            index % 2 == 0 ? DragonFireHot : DragonFirePale, lifetime: 260);
        fireball.SlotOverride = "big24";
        fireball.Brake = brake;
        fireball.BrakeFloor = 0.0;

        fireball.OnUpdate = (b, _, _, sink) =>
        {
            if (b.CancelTimer > 0 || !b.Alive)
                return;

            if (b.Age == travelFrames)
            {
                b.Vx = 0.0;
                b.Vy = 0.0;
                b.Brake = 0.0;
                return;
            }

            if (b.Age >= warnStart && b.Age < detonateAt)
            {
                b.Color = ((b.Age / 3) % 2 == 0) ? SuperWhite : DragonFireHot;
                return;
            }

            if (b.Age == detonateAt)
            {
                if (sink != null)
                {
                    double[] offsets = { -0.34, -0.14, 0.14, 0.34 };
                    for (int k = 0; k < offsets.Length; k++)
                    {
                        bool outer = k == 0 || k == 3;
                        BulletEntity child = BulletEntity.CreateAngle(
                            b.X, b.Y, Down + offsets[k], outer ? 1.15 : 0.95,
                            BulletKind.Circle, 2.5,
                            outer ? DragonFireHot : DragonFirePale, lifetime: 420);
                        child.Accel = outer ? 0.025 : 0.028;
                        child.MaxSpeed = outer ? 2.55 : 2.25;
                        sink.AddEnemyBullet(child);
                    }
                }
                b.StartCancel();
            }
        };

        manager.AddEnemyBullet(fireball);
    }

    // ---- 晶符「End Crystal Resonance」：末影水晶共鸣 ----

    private const int CrystalCycleFrames = 192;
    private const int CrystalBurstStartAge = 138;
    private const int CrystalBurstRingCount = 5;
    private const int CrystalBurstRingInterval = 3;
    private const int CrystalBurstBulletsPerRing = 24;
    private static readonly (double LaunchSpeed, double Brake, double BrakeFloor)[] CrystalBurstRings =
    {
        (4.10, 0.036, 2.85),
        (3.65, 0.036, 2.40),
        (3.25, 0.036, 2.00),
        (2.90, 0.036, 1.65),
        (2.60, 0.036, 1.35),
    };

    internal sealed class CrystalResonanceState
    {
        public readonly List<BulletEntity> Anchors = new();
        public readonly List<BulletEntity> HarmlessWarnings = new();
        public int Cycle;

        public void Clear()
        {
            foreach (BulletEntity b in HarmlessWarnings)
                b.Alive = false;
            HarmlessWarnings.Clear();
            Anchors.Clear();
        }

        public void PruneDeadWarnings()
        {
            for (int i = HarmlessWarnings.Count - 1; i >= 0; i--)
            {
                if (!HarmlessWarnings[i].Alive)
                    HarmlessWarnings.RemoveAt(i);
            }
        }
    }

    private static BulletEntity SpawnCrystalAnchor(BulletManager manager, double startX, double startY,
                                                   double targetX, double targetY, int anchorIndex, int dir)
    {
        BulletEntity crystal = BulletEntity.CreateAngle(startX, startY, 0.0, 0.0,
            BulletKind.Big, 3.8, CrystalViolet, lifetime: 210);
        crystal.SlotOverride = "star0";
        crystal.IgnoreOffscreen = true;
        double burstBaseAngle = 0.0;
        crystal.OnUpdate = (b, playerX, playerY, sink) =>
        {
            // 若已被 Bomb / 消弹清除，立即终止蓄能与后续派生
            if (b.CancelTimer > 0 || !b.Alive)
                return;

            if (b.Age <= 36)
            {
                double t = b.Age / 36.0;
                double ease = 1.0 - (1.0 - t) * (1.0 - t);
                b.X = startX + (targetX - startX) * ease;
                b.Y = startY + (targetY - startY) * ease;
                b.Angle += 0.08;
                if (b.Age == 36)
                {
                    b.Vx = 0.0;
                    b.Vy = 0.0;
                }
                return;
            }

            if (b.Age == 48)
                b.Color = CrystalMagenta;
            else if (b.Age >= 78 && b.Age < 90)
                b.Color = ((b.Age / 3) % 2 == 0) ? CrystalSilver : CrystalMagenta;

            if (b.Age == 90)
            {
                b.Color = CrystalMagenta;
                if (sink != null)
                {
                    double baseAngle = anchorIndex switch
                    {
                        0 => Down - 0.28,
                        1 => Down + 0.28,
                        _ => Down + dir * 0.14,
                    };

                    for (int k = 0; k < 4; k++)
                    {
                        BulletEntity cyanBlade = BulletEntity.CreateAngle(
                            b.X, b.Y, baseAngle + 0.22 + k * 0.10, 1.55 + k * 0.28,
                            BulletKind.Scale, 2.6, CrystalCyan, lifetime: 420);
                        cyanBlade.TurnRate = 0.024 * dir;
                        cyanBlade.TurnFrames = 38;
                        cyanBlade.Accel = 0.025;
                        cyanBlade.MaxSpeed = 3.85;
                        sink.AddEnemyBullet(cyanBlade);

                        BulletEntity violetBlade = BulletEntity.CreateAngle(
                            b.X, b.Y, baseAngle - 0.22 - k * 0.10, 1.45 + k * 0.25,
                            BulletKind.Rice, 2.6, CrystalViolet, lifetime: 420);
                        violetBlade.TurnRate = -0.024 * dir;
                        violetBlade.TurnFrames = 38;
                        violetBlade.Accel = 0.023;
                        violetBlade.MaxSpeed = 3.55;
                        sink.AddEnemyBullet(violetBlade);
                    }
                }
            }
            else if (b.Age >= CrystalBurstStartAge - 12 && b.Age < CrystalBurstStartAge)
            {
                b.Color = ((b.Age / 3) % 2 == 0) ? CrystalSilver : CrystalViolet;
            }
            else if (b.Age >= CrystalBurstStartAge
                     && (b.Age - CrystalBurstStartAge) % CrystalBurstRingInterval == 0)
            {
                int ring = (b.Age - CrystalBurstStartAge) / CrystalBurstRingInterval;
                if (ring < CrystalBurstRingCount)
                {
                    if (ring == 0)
                    {
                        b.Color = CrystalViolet;
                        burstBaseAngle = Math.Atan2(playerY - b.Y, playerX - b.X);
                    }

                    if (sink != null)
                    {
                        var (launchSpeed, brake, brakeFloor) = CrystalBurstRings[ring];
                        double step = Tau / CrystalBurstBulletsPerRing;
                        double ringPhase = burstBaseAngle + (ring % 2 == 1 ? step * 0.5 : 0.0) + dir * (ring / 2) * (step * 0.25);
                        for (int i = 0; i < CrystalBurstBulletsPerRing; i++)
                        {
                            BulletEntity orb = BulletEntity.CreateAngle(
                                b.X, b.Y, ringPhase + i * step, launchSpeed,
                                BulletKind.Circle, 2.5, CrystalViolet, lifetime: 480);
                            orb.Brake = brake;
                            orb.BrakeFloor = brakeFloor;
                            sink.AddEnemyBullet(orb);
                        }
                    }

                    if (ring == CrystalBurstRingCount - 1)
                        b.StartCancel();
                }
            }
        };

        manager.AddEnemyBullet(crystal);
        return crystal;
    }

    private static List<((double X, double Y) A, (double X, double Y) B)> ActiveCrystalLinks(
        BossEntity boss, CrystalResonanceState state, int cycle)
    {
        var links = new List<((double X, double Y) A, (double X, double Y) B)>(3);
        if (state.Anchors.Count < 3)
            return links;

        BulletEntity a0 = state.Anchors[0];
        BulletEntity a1 = state.Anchors[1];
        BulletEntity a2 = state.Anchors[2];
        bool ok0 = a0.Alive && a0.CancelTimer == 0;
        bool ok1 = a1.Alive && a1.CancelTimer == 0;
        bool ok2 = a2.Alive && a2.CancelTimer == 0;

        if (ok0 && ok2)
            links.Add(((a0.X, a0.Y), (a2.X, a2.Y)));
        if (ok1 && ok2)
            links.Add(((a1.X, a1.Y), (a2.X, a2.Y)));
        if (cycle % 2 == 0)
        {
            if (ok0 && ok1)
                links.Add(((a0.X, a0.Y), (a1.X, a1.Y)));
        }
        else if (ok2)
        {
            links.Add(((boss.X, boss.Y), (a2.X, a2.Y)));
        }

        return links;
    }

    /// <summary>晶符「End Crystal Resonance」：末影水晶布锚、牵引激光、共鸣弯弧晶刃与多圈差速圆弹爆裂。</summary>
    public static void SpellEndCrystalResonance(BossEntity boss, BulletManager manager,
                                                int timer, double dt, double playerX, double playerY)
    {
        const int cycleFrames = CrystalCycleFrames;
        if (timer == 1)
        {
            boss.Stage2Pattern?.Clear();
            boss.Stage2Pattern = new CrystalResonanceState();
            boss.MoveSpeed = 2.1;
            boss.MoveTo(AreaW / 2.0, 126.0);
        }

        CrystalResonanceState state = boss.Stage2Pattern ??= new CrystalResonanceState();
        int cycle = (timer - 1) / cycleFrames;
        int phase = (timer - 1) % cycleFrames;
        state.Cycle = cycle;
        int dir = cycle % 2 == 0 ? 1 : -1;

        if (phase == 0 && timer > 1)
            boss.MoveTo(AreaW / 2.0 - dir * 64.0, 118.0);
        else if (phase == 156)
            boss.MoveTo(AreaW / 2.0 + dir * 24.0, 134.0);

        if (phase == 18)
        {
            state.Anchors.Clear();
            double shift = ((cycle % 3) - 1) * 18.0;
            (double X, double Y)[] targets =
            {
                (96.0 + shift * 0.5, 198.0 + (cycle % 2) * 32.0),
                (AreaW - 96.0 + shift * 0.5, 230.0 - (cycle % 2) * 32.0),
                (AreaW / 2.0 + dir * 70.0 + shift * 0.4, 298.0 + ((cycle / 2) % 2) * 28.0),
            };
            for (int i = 0; i < targets.Length; i++)
                state.Anchors.Add(SpawnCrystalAnchor(manager, boss.X, boss.Y, targets[i].X, targets[i].Y, i, dir));
        }

        if (phase == 66)
            boss.CueGesture(1.15, special: true);

        if (phase >= 66 && phase <= 102 && (phase - 66) % 6 == 0)
        {
            state.PruneDeadWarnings();
            int pulse = (phase - 66) / 6;
            BulletColor warnColor = pulse % 2 == 0 ? CrystalCyan : CrystalSilver;
            foreach (var (a, b) in ActiveCrystalLinks(boss, state, cycle))
            {
                double theta = Math.Atan2(b.Y - a.Y, b.X - a.X);
                BulletEntity wForward = BulletEntity.CreateAngle(a.X, a.Y, theta, 11.5,
                    BulletKind.Circle, 2.0, warnColor, lifetime: 26);
                wForward.Harmless = true;
                manager.AddEnemyBullet(wForward);
                state.HarmlessWarnings.Add(wForward);

                BulletEntity wBackward = BulletEntity.CreateAngle(b.X, b.Y, theta + Math.PI, 11.5,
                    BulletKind.Circle, 2.0, warnColor, lifetime: 26);
                wBackward.Harmless = true;
                manager.AddEnemyBullet(wBackward);
                state.HarmlessWarnings.Add(wBackward);
            }
        }

        if (phase == 108 || phase == 124)
        {
            bool reverse = phase == 124;
            BulletColor laserColor = reverse ? CrystalCyan : CrystalMagenta;
            double speed = reverse ? 6.8 : 7.4;
            foreach (var (a, b) in ActiveCrystalLinks(boss, state, cycle))
            {
                double mx = (a.X + b.X) * 0.5;
                double my = (a.Y + b.Y) * 0.5;
                double theta = Math.Atan2(b.Y - a.Y, b.X - a.X) + (reverse ? Math.PI : 0.0);
                manager.AddEnemyBullet(BulletEntity.CreateTravelingLaser(
                    mx, my, theta, speed: speed, radius: 2.8, color: laserColor));
            }
        }
    }

    // ---- 龙符「One with the Dragons」：疏羽展翼、双龙游弋 ----
    internal const int WingBeat = 180;
    private const double WingShoulder = 34;
    private const int WingOpen = 38;
    private const int WingDive = 64;
    private const int WingBrakeFrames = 10;
    private static readonly int[] WingAnchors = { 0, 1, -1, 2, -2, 3, -3 };

    // 一侧龙翼的三层平行羽弧局部坐标（含端点的二次贝塞尔分布）。
    private readonly record struct WingScale(double X, double Y, int Birth, int Tier, double Frac);
    private static readonly WingScale[] DragonWing = BuildDragonWing();

    private static WingScale[] BuildDragonWing()
    {
        var scales = new List<WingScale>(21);
        Arc((44, -2), (134, -76), (262, 22), 9, tier: 0);
        Arc((60, 26), (138, 4), (222, 66), 7, tier: 1);
        Arc((52, 58), (110, 52), (172, 94), 5, tier: 2);
        return scales.ToArray();

        void Arc((double X, double Y) a, (double X, double Y) control,
                 (double X, double Y) b, int count, int tier)
        {
            for (int i = 0; i < count; i++)
            {
                double t = (double)i / (count - 1);
                double u = 1.0 - t;
                double x = u * u * a.X + 2.0 * u * t * control.X + t * t * b.X;
                double y = u * u * a.Y + 2.0 * u * t * control.Y + t * t * b.Y;
                double dx = x - WingShoulder;
                int travel = (int)Math.Ceiling(Math.Sqrt(dx * dx + y * y) / 6.2) + WingBrakeFrames / 2;
                travel = Math.Clamp(travel, WingBrakeFrames, WingOpen);
                scales.Add(new WingScale(x, y, WingOpen - travel, tier, t));
            }
        }
    }

    public static void SpellOneWithTheDragons(BossEntity boss, BulletManager manager,
                                              int timer, double dt, double playerX, double playerY)
    {
        if (timer == 1)
            boss.MoveSpeed = 2.0;

        int beat = (timer - 1) / WingBeat;
        int frame = (timer - 1) % WingBeat;
        // 前两拍左、右翼轮流领飞，第三拍金鳞从两侧同时舒展并向外让出中路。
        int stroke = beat % 3;
        int lead = stroke == 0 ? -1 : 1;
        if (frame == 0)
            boss.CueGesture(WingDive / 60.0, special: true);

        // 收翼后做小幅平稳移位，保证始终居中输出且无固定安地。
        if (frame == WingBeat - 24)
        {
            double anchorX = AreaW / 2.0 + WingAnchors[(beat + 1) % WingAnchors.Length] * 6.0;
            boss.MoveTo(anchorX, beat % 2 == 0 ? 138.0 : 118.0);
        }

        if (frame < WingOpen)
        {
            foreach (WingScale point in DragonWing)
            {
                if (point.Birth != frame)
                    continue;
                LaunchWingScale(boss, manager, point, lead, 0, stroke, beat < 2);
                LaunchWingScale(boss, manager, point, -lead, stroke == 2 ? 0 : 44, stroke, beat < 2);
            }
        }

        // 每侧四颗青玉。第二条游龙稍迟穿过，给领飞的鳞羽让开一拍。
        EmitDragonPearlRibbon(boss, manager, frame, beat, stroke, startFrame: 16, wide: true);
        EmitDragonPearlRibbon(boss, manager, frame, beat, stroke, startFrame: 121, wide: false);
    }

    private static void EmitDragonPearlRibbon(BossEntity boss, BulletManager manager,
                                              int frame, int beat, int stroke,
                                              int startFrame, bool wide)
    {
        if (frame < startFrame || frame >= startFrame + 4 * 9 || (frame - startFrame) % 9 != 0)
            return;

        double period = wide ? 216 + 18 * stroke : 184 + 16 * stroke;
        double amp = wide ? 0.38 : 0.50;
        double phaseShift = (beat * 0.60) % Tau;

        for (int side = -1; side <= 1; side += 2)
        {
            int sign = side;
            var pearl = BulletEntity.CreateAngle(boss.X + side * 40, boss.Y + 18,
                Down, 2.22, BulletKind.Circle, 2.5, BulletColor.White);
            pearl.SlotOverride = "g02_08";
            pearl.OnUpdate = (b, _, _, _) =>
            {
                if (b.CancelTimer > 0 || !b.Alive)
                    return;

                double phase = Tau * b.Age / period + phaseShift;
                double bend = amp * (wide ? Math.Sin(phase) : Math.Cos(phase));
                // 只改航向，保留擦弹和光环造成的减速。
                b.TurnRate = Down - sign * bend - b.Angle;
            };
            manager.AddEnemyBullet(pearl);
        }
    }

    private static void LaunchWingScale(BossEntity boss, BulletManager manager, WingScale point,
                                        int side, int lag, int stroke, bool opening)
    {
        int travel = WingOpen - point.Birth;
        double dx = side * (point.X - WingShoulder);
        // 由下层羽弧率先剥离且略快，上层随后略慢，使三层羽带在空中自然拉开层次不堆叠。
        int ripple = (2 - point.Tier) * 9 + (int)((stroke == 2 ? 1.0 - point.Frac : point.Frac) * 5);
        int dive = WingDive + lag + ripple - point.Birth;
        double heading = Math.Atan2(point.Y, dx);
        // 最后十帧线性收速至零，等效匀速时间减少 5.5 帧。
        double speed = Math.Sqrt(dx * dx + point.Y * point.Y) / (travel - (WingBrakeFrames + 1) * 0.5);
        var scale = BulletEntity.CreateAngle(boss.X + side * WingShoulder, boss.Y, heading, speed,
            BulletKind.Scale, 2.5, BulletColor.White);
        scale.SlotOverride = "g01_03";
        scale.BrakeDelay = travel - WingBrakeFrames;
        scale.Brake = speed / WingBrakeFrames;
        scale.OnUpdate = (b, _, _, _) =>
        {
            if (b.CancelTimer > 0 || !b.Alive)
                return;

            if (b.Age == dive - 20)
            {
                // 先翻面亮鳞并转动指向做足 20 帧预警，再缓慢起步滑翔。
                b.SlotOverride = stroke == 2 ? "g01_13" : lag == 0 ? "g01_04" : "g01_06";
                b.Brake = 0;
                double aim = stroke == 2
                    ? Down - side * (0.04 + point.Frac * 0.14)
                    : Down - side * (0.14 - point.Frac * 0.10);
                b.SetVelocity(aim, 0);
            }
            else if (b.Age == dive)
            {
                b.SetVelocity(b.Angle, 0.90);
                b.Accel = opening ? 0.019 : 0.024;
                b.MaxSpeed = (opening ? 2.05 : 2.22) + point.Tier * 0.14 + point.Frac * 0.10;
                // 光环恢复速度时以滑翔上限为准，避免回到展翼时的高速。
                b.BaseSpeed = b.MaxSpeed;
                b.AuraSlowed = false;
                b.TurnFrames = 72;
                b.TurnRate = stroke == 2
                    ? -side * (0.10 + point.Frac * 0.08) / b.TurnFrames
                    : side * (0.34 * (1.0 - point.Frac) + 0.10 * point.Frac) / b.TurnFrames;
                b.OnUpdate = null;
            }
        };
        manager.AddEnemyBullet(scale);
    }

    // ---- Last Spell 超符「Superiority」 ----
    private const int SuperSpiralInterval = 6;
    private const int SuperBigInterval = SuperSpiralInterval * 2;
    private const double SuperSpiralRate = 0.085;
    private const double SuperBigSpiralRate = SuperSpiralRate * 2.0;
    private const int SuperFastArms = 8;
    private const int SuperBigArms = 6;
    private const double SuperFastSpeed = 2.0;
    private const double SuperFastAccel = 0.010;
    private const double SuperBigSpeed = 6.0;
    private const double SuperBigBrake = 0.018;
    private const double SuperBigBrakeFloor = 1.2;
    private const double SuperBulletRadius = 2.6;
    private const double SuperBigRadius = SuperBulletRadius * 3.0;

    /// <summary>超符「Superiority」：正反双螺旋（正向小弹加速 / 反向大玉减速）。</summary>
    public static void SpellSuperiority(BossEntity boss, BulletManager manager,
                                        int timer, double dt, double playerX, double playerY)
    {
        boss.MoveTo(AreaW / 2.0, 112.0);

        if (timer % SuperSpiralInterval == 0)
        {
            double baseAngle = timer * SuperSpiralRate;
            for (int arm = 0; arm < SuperFastArms; arm++)
            {
                double angle = baseAngle + arm * Tau / SuperFastArms;
                BulletEntity b = BulletEntity.CreateAngle(boss.X, boss.Y, angle,
                    SuperFastSpeed, BulletKind.Circle, SuperBulletRadius,
                    arm % 2 == 0 ? SuperGold : SuperGoldDim, 420);
                b.Accel = SuperFastAccel;
                manager.AddEnemyBullet(b);
            }
        }

        if (timer % SuperBigInterval == 0)
        {
            double reverseBase = -timer * SuperBigSpiralRate + Math.PI / 4.0;
            for (int arm = 0; arm < SuperBigArms; arm++)
            {
                double angle = reverseBase + arm * Tau / SuperBigArms;
                BulletEntity b = BulletEntity.CreateAngle(boss.X, boss.Y, angle,
                    SuperBigSpeed, BulletKind.Big, SuperBigRadius, SuperWhite, 420);
                b.Brake = SuperBigBrake;
                b.BrakeFloor = SuperBigBrakeFloor;
                manager.AddEnemyBullet(b);
            }
        }
    }
}
