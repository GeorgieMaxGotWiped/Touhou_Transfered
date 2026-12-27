using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Collision;
using TouhouTransfered.Core.Player;

namespace TouhouTransfered.Core.Boss;

public static partial class Stage5Spells
{
    internal static readonly string[] LividItems =
        ["Warped_Stone", "Dark_Orb", "Livid_Dagger", "Last_Breath", "Shadow_Fury"];

    private static readonly BulletColor[] LividColors =
    [
        new(248, 248, 255), new(255, 70, 225), new(245, 75, 75), new(158, 162, 176),
        new(40, 150, 82), new(158, 225, 68), new(85, 150, 255), new(188, 90, 255), new(255, 235, 90),
    ];

    internal sealed class LividDouble
    {
        public double BaseX, BaseY, X, Y;
        public double PhaseX, PhaseY, AmpX, AmpY, SpeedX, SpeedY;
        public int Item, Offset, ShadowSteps, ShadowTick;
        public BulletColor Color;
        public SpellTarget? Fake;
    }

    internal sealed class LividState(double originalSize)
    {
        public readonly double OriginalSize = originalSize;
        public readonly LividDouble[] Doubles = new LividDouble[8];
        public int Blackout;
    }

    public static void EightfoldExistence(BossEntity boss, BulletManager bullets, int timer, double dt, double px, double py)
    {
        var state = (LividState)(boss.Stage5Pattern ??= StartLivid(boss));
        // 八个分身共用动画时机，换位前的动作不暴露本体。
        if (timer % 300 == 288)
            boss.CueGesture(.78);
        if (timer % 300 == 0)
        {
            state.Blackout = 10;
            bullets.EnemyPauseFrames = 10;
        }
        if (state.Blackout > 0)
        {
            if (--state.Blackout == 0)
            {
                var positions = Array.ConvertAll(state.Doubles, d => (d.X, d.Y));
                Shuffle(positions, boss.Random);
                for (int i = 0; i < state.Doubles.Length; i++)
                {
                    var actor = state.Doubles[i];
                    actor.BaseX = actor.X = positions[i].X;
                    actor.BaseY = actor.Y = positions[i].Y;
                    if (actor.Fake is { } clone)
                    {
                        clone.X = actor.X;
                        clone.Y = actor.Y;
                    }
                    else
                        Place(boss, actor.X, actor.Y);
                }
            }
            return;
        }

        foreach (LividDouble actor in state.Doubles)
        {
            if (actor.Fake is { Alive: false })
                continue;
            if (actor.ShadowSteps == 0)
            {
                actor.X = Math.Clamp(actor.BaseX + Math.Sin(timer * actor.SpeedX + actor.PhaseX) * actor.AmpX, 48, W - 48);
                actor.Y = Math.Clamp(actor.BaseY + Math.Cos(timer * actor.SpeedY + actor.PhaseY) * actor.AmpY, 82, 252);
            }
            LividAttack(boss, bullets, actor, timer + actor.Offset, px, py);
            if (actor.Fake is { } fake)
            {
                fake.X = actor.X;
                fake.Y = actor.Y;
            }
            else
                Place(boss, actor.X, actor.Y);
        }
    }

    private static LividState StartLivid(BossEntity boss)
    {
        boss.MaxHp = boss.Hp = Math.Max(1, boss.Hp * .5);
        RandomSource rng = boss.Random;
        int real = (int)rng.Uniform(0, 8);
        var state = new LividState(boss.Size);
        boss.Size = 11;
        (double X, double Y)[] slots = [(96, 104), (222, 100), (354, 104), (480, 100),
            (96, 176), (222, 180), (354, 176), (480, 180)];
        var availableColors = new List<BulletColor>(LividColors);
        var colors = new BulletColor[slots.Length];
        for (int i = 0; i < colors.Length; i++)
        {
            int chosen = (int)rng.Uniform(0, availableColors.Count);
            colors[i] = availableColors[chosen];
            availableColors.RemoveAt(chosen);
        }
        var items = new int[slots.Length];
        for (int i = 0; i < items.Length; i++)
            items[i] = (int)rng.Uniform(0, LividItems.Length);
        Shuffle(slots, rng);
        for (int i = 0; i < slots.Length; i++)
        {
            state.Doubles[i] = new LividDouble
            {
                BaseX = slots[i].X + rng.Uniform(-18, 18), BaseY = slots[i].Y + rng.Uniform(-8, 8),
                PhaseX = rng.Uniform(0, Math.Tau), PhaseY = rng.Uniform(0, Math.Tau),
                AmpX = rng.Uniform(12, 24), AmpY = rng.Uniform(7, 14),
                SpeedX = rng.Uniform(.016, .030), SpeedY = rng.Uniform(.022, .040),
                Item = items[i], Color = colors[i],
                Offset = (int)rng.Uniform(0, 240),
                Fake = i == real ? null : new SpellTarget(boss.MaxHp * .25, 11 * .85, colors[i], boss),
            };
        }
        return state;
    }

    private static void Shuffle<T>(T[] items, RandomSource rng)
    {
        for (int i = items.Length - 1; i > 0; i--)
        {
            int j = (int)rng.Uniform(0, i + 1);
            (items[i], items[j]) = (items[j], items[i]);
        }
    }

    private static int[] SampleIndices(int population, int count, RandomSource random)
    {
        var pool = new List<int>(population);
        for (int i = 0; i < population; i++)
            pool.Add(i);
        var result = new int[count];
        for (int i = 0; i < count; i++)
        {
            int chosen = (int)random.Uniform(0, pool.Count);
            result[i] = pool[chosen];
            pool.RemoveAt(chosen);
        }
        return result;
    }

    private static void LividAttack(BossEntity boss, BulletManager bullets, LividDouble actor, int t, double px, double py)
    {
        double aim = Aim(actor.X, actor.Y, px, py);
        switch (actor.Item)
        {
            case 0 when t % 224 == 0:
                double direction = boss.Random.Next() < .5 ? -1 : 1;
                double shift = direction * boss.Random.Uniform(62, 108);
                actor.BaseX = actor.X = Math.Clamp(actor.BaseX + shift, 54, W - 54);
                for (int i = 0, count = (int)boss.Random.Uniform(5, 8); i < count; i++)
                    Fire(bullets, actor.X, actor.Y, Down + boss.Random.Uniform(-.3, .3), boss.Random.Uniform(1.5, 2.4),
                        BulletKind.Rice, 2.5, actor.Color).SlotOverride = "g01_00";
                break;
            case 1 when t % 264 == 0:
                int orbs = (int)boss.Random.Uniform(14, 19);
                for (int i = 0; i < orbs; i++)
                    Fire(bullets, actor.X, actor.Y, i * Math.Tau / orbs + boss.Random.Uniform(-.04, .04),
                        1.75, BulletKind.Big, 4, actor.Color);
                break;
            case 2 when t % 68 == 0:
                Fan(bullets, actor.X, actor.Y, aim, 3, .12, 3.05, BulletKind.Knife, 2.5, actor.Color);
                break;
            case 3 when t % 244 == 0:
                Fan(bullets, actor.X, actor.Y, aim, 8, .92 / 7, 2.3, BulletKind.Circle, 3, actor.Color);
                break;
            case 4 when actor.ShadowSteps > 0 && --actor.ShadowTick <= 0:
                actor.X = actor.BaseX = boss.Random.Uniform(90, W - 90);
                actor.Y = actor.BaseY = boss.Random.Uniform(94, 198);
                Fan(bullets, actor.X, actor.Y, boss.Random.Uniform(0, Math.Tau) + Math.PI / 2, 9, Math.PI / 8,
                    2.35, BulletKind.Knife, 2.5, actor.Color);
                actor.ShadowSteps--;
                actor.ShadowTick = 8;
                break;
            case 4 when actor.ShadowSteps == 0 && t % 312 == 0:
                actor.ShadowSteps = 4;
                actor.ShadowTick = 0;
                break;
        }
    }

    internal enum SpiritBeastKind { Chicken, Rabbit, Cow, Bat }
    internal enum ZooStage { Breather, Herd, Bear, BowDrop, BowReady, ArrowFly }

    internal sealed class SpiritBeast(SpiritBeastKind kind, int index, double hp, double radius, BulletColor color)
    {
        public readonly SpiritBeastKind Kind = kind;
        public readonly int Index = index;
        public readonly SpellTarget Target = new(hp, radius, color);
        public double BaseX;
        public double BaseY;
        public int Age;
        public int AttackClock;
        public int PlungeTimer;
        public double X { get => Target.X; set => Target.X = value; }
        public double Y { get => Target.Y; set => Target.Y = value; }
        public bool Alive => Target.Alive;
    }

    internal sealed class SpiritBearActor(double hp)
    {
        public readonly SpellTarget Target = new(hp, 34.0, ZooViolet);
        public int Age;
        public int SlashIndex;
        public int CounterSlashDelay;
        public int CounterSlashDir;
        public double X { get => Target.X; set => Target.X = value; }
        public double Y { get => Target.Y; set => Target.Y = value; }
        public bool Alive => Target.Alive;
    }

    internal sealed class ZooState
    {
        public ZooStage Stage = ZooStage.Herd;
        public int Phase; // 0..3 对应 4 箭命中阶段
        public int HitsLanded;
        public double SpellStartHp;
        public int StageTimer;
        public int HitStun;
        public int MissNoticeTimer;

        // Thorn 巡游状态机：每次中箭提速并缩短停顿
        public int PatrolStep;
        public int PatrolPause;
        public double PatrolTargetX = Center;

        public readonly List<SpiritBeast> Beasts = [];
        public int CowPlungeCursor;
        public int CowPlungeClock;
        public SpiritBearActor? Bear;

        // Spirit Bow & Spirit Arrow（玩家侧机制作战件）
        public double BowX = Center;
        public double BowY = 185.0;
        public int BowDrawTimer;
        public int BowTrickleClock;
        public double ArrowX = Center;
        public double ArrowY = 448.0;
        public double PrevArrowY = 448.0;

        // 灵弓蓄力收束珠与无害准星点（纯原生弹幕表现，无自绘线条）
        public readonly List<BulletEntity> BowChargeBeads = [];
        public readonly List<BulletEntity> BowGuides = [];

        public void ClearBowFx()
        {
            foreach (BulletEntity b in BowChargeBeads)
                b.Alive = false;
            BowChargeBeads.Clear();
            foreach (BulletEntity b in BowGuides)
                b.Alive = false;
            BowGuides.Clear();
        }
    }

    private static readonly BulletColor ZooBone = new(242, 240, 236);
    private static readonly BulletColor ZooEmerald = new(48, 224, 96);
    private static readonly BulletColor ZooCyan = new(46, 224, 240);
    private static readonly BulletColor ZooViolet = new(186, 86, 248);
    private static readonly BulletColor ZooAmber = new(248, 212, 64);
    private static readonly BulletColor ZooCrimson = new(238, 52, 64);

    /// <summary>
    /// Thorn 机制符「Spirit Zoo」：原作 F4 Thorn 机制 × 纯正 STG 单轴弹幕。
    /// - Thorn 对普通自机弹无敌，仅受 Spirit Bow 射出的大箭伤害，固定 4 箭击破；
    /// - 每命中一箭，Thorn 横向巡游提速、停顿缩短，进入下一阶段；
    /// - 任何时刻场上仅存在 1 根弹幕轴（Thorn 本体不发弹，每阶段 1 种上半场可击破灵兽，灵熊登场时灵兽停刷）：
    ///   Phase 1 灵鸡（抛物落蛋 → 悬停变色 → 破壳喷泉）
    ///   Phase 2 灵兔（空中抛物跳跃 → 阶梯二段弹跳足迹 + 壁反星弹）
    ///   Phase 3 灵牛（纵列下压布闸 → 左右交错横向梳齿平推）
    ///   Phase 4 夜蝠（首尾正弦纵队 → 沿波浪丝带依次唤醒弯折曲刃）
    /// - 清空灵兽 → 灵熊（无害暗刃预警的斜向熊爪裂痕）→ 击破灵熊掉落悬停灵弓 →
    ///   自机拾弓后按 X 竖直射击 Thorn（命中全屏消弹喘息，射偏后补打 2 只灵兽重唤灵熊）。
    /// </summary>
    public static void SpiritZoo(BossEntity boss, BulletManager bullets, int timer, double dt, double px, double py)
    {
        var state = (ZooState)(boss.Stage5Pattern ??= new ZooState());
        if (timer == 1)
        {
            state.ClearBowFx();
            state.Stage = ZooStage.Herd;
            state.Phase = 0;
            state.HitsLanded = 0;
            state.SpellStartHp = Math.Max(1.0, boss.Hp);
            state.StageTimer = 0;
            state.HitStun = 0;
            state.MissNoticeTimer = 0;
            state.PatrolStep = 0;
            state.PatrolPause = 0;
            state.PatrolTargetX = Center + 112.0;
            state.Bear = null;
            state.Beasts.Clear();
            SpawnPhaseHerd(state, phase: 0, recovery: false);
        }

        // 兜底超时（4200 帧 / 70 秒）防死锁：主动解除无敌并结符
        if (timer >= 4199)
        {
            state.ClearBowFx();
            boss.Invincible = false;
            boss.Hp = 0;
            boss.EndSpell();
            return;
        }

        // Thorn 符卡期间对普通自机弹完全无敌，仅吃 Spirit Arrow 伤害
        boss.Invincible = true;
        boss.InvincibleTimer = 0;

        if (state.MissNoticeTimer > 0)
            state.MissNoticeTimer--;

        // 施法动作节拍（包含 168 帧以契合 Thorn 施法与收手待机演出）
        if (timer >= 18 && (timer - 18) % 150 == 0)
            boss.CueGesture(.62);

        UpdateThornPatrol(boss, state, timer);
        state.StageTimer++;

        switch (state.Stage)
        {
            case ZooStage.Breather:
                if (--state.HitStun <= 0)
                {
                    state.Stage = ZooStage.Herd;
                    state.StageTimer = 0;
                    SpawnPhaseHerd(state, state.Phase, recovery: false);
                }
                break;

            case ZooStage.Herd:
                UpdateHerdPhase(state, bullets);
                break;

            case ZooStage.Bear:
                UpdateSpiritBearPhase(state, bullets);
                break;

            case ZooStage.BowDrop:
                UpdateBowDropPhase(state, bullets, px, py);
                break;

            case ZooStage.BowReady:
                UpdateBowReadyPhase(state, bullets, px, py);
                break;

            case ZooStage.ArrowFly:
                UpdateArrowFlyPhase(boss, state, bullets);
                break;
        }
    }

    private static void UpdateThornPatrol(BossEntity boss, ZooState state, int timer)
    {
        (double speed, int pauseFrames, double span) = state.Phase switch
        {
            0 => (1.6, 55, 112.0),
            1 => (2.4, 38, 140.0),
            2 => (3.4, 26, 168.0),
            _ => (4.6, 18, 192.0),
        };

        boss.MoveSpeed = speed;
        if (timer == 1)
        {
            state.PatrolStep = 1; // 从中央出发先飞向右锚点，回中央时正好在 t=196..251 静停
            state.PatrolTargetX = Center + span;
            boss.MoveTo(state.PatrolTargetX, 104.0);
            return;
        }

        if (state.PatrolPause > 0)
        {
            state.PatrolPause--;
            if (state.PatrolPause == 0)
            {
                state.PatrolStep = (state.PatrolStep + 1) % 4;
                state.PatrolTargetX = state.PatrolStep switch
                {
                    1 => Center + span,
                    3 => Center - span,
                    _ => Center,
                };
                boss.MoveTo(state.PatrolTargetX, 104.0);
            }
            return;
        }

        if (Math.Abs(boss.X - state.PatrolTargetX) <= 1.0 && Math.Abs(boss.Y - 104.0) <= 1.0)
            state.PatrolPause = pauseFrames;
    }

    private static void SpawnPhaseHerd(ZooState state, int phase, bool recovery)
    {
        state.Beasts.Clear();
        state.CowPlungeCursor = 0;
        state.CowPlungeClock = 18;

        SpiritBeastKind kind = phase switch
        {
            0 => SpiritBeastKind.Chicken,
            1 => SpiritBeastKind.Rabbit,
            2 => SpiritBeastKind.Cow,
            _ => SpiritBeastKind.Bat,
        };

        int count = recovery ? 2 : phase switch
        {
            0 => 3,
            1 => 4,
            2 => 4,
            _ => 5,
        };

        (double hp, double radius, BulletColor fxColor) = kind switch
        {
            SpiritBeastKind.Chicken => (260.0, 20.0, ZooEmerald),
            SpiritBeastKind.Rabbit => (280.0, 20.0, ZooCyan),
            SpiritBeastKind.Cow => (320.0, 22.0, ZooViolet),
            _ => (280.0, 18.0, ZooCrimson),
        };

        for (int i = 0; i < count; i++)
        {
            double frac = count == 1 ? 0.5 : i / (double)(count - 1);
            double bx = 112.0 + frac * (W - 224.0);
            double by = kind switch
            {
                SpiritBeastKind.Chicken => 182.0 + (i % 2) * 24.0,
                SpiritBeastKind.Rabbit => 195.0,
                SpiritBeastKind.Cow => 154.0,
                _ => 184.0,
            };

            var beast = new SpiritBeast(kind, i, hp, radius, fxColor)
            {
                BaseX = bx,
                BaseY = by,
                X = bx,
                Y = by,
                AttackClock = i * (kind == SpiritBeastKind.Chicken ? 21 : 14),
            };
            state.Beasts.Add(beast);
        }
    }

    private static void UpdateHerdPhase(ZooState state, BulletManager bullets)
    {
        int aliveCount = 0;
        foreach (SpiritBeast beast in state.Beasts)
            if (beast.Alive)
                aliveCount++;

        if (aliveCount == 0)
        {
            double bearHp = 520.0 + state.Phase * 120.0;
            state.Bear = new SpiritBearActor(bearHp) { X = Center, Y = -40.0 };
            state.Stage = ZooStage.Bear;
            state.StageTimer = 0;
            return;
        }

        // Phase 3 灵牛采用全局轮流下压布闸节拍，避免多牛同时重叠
        if (state.Phase == 2)
        {
            state.CowPlungeClock--;
            if (state.CowPlungeClock <= 0)
            {
                int tries = state.Beasts.Count;
                for (int k = 0; k < tries; k++)
                {
                    SpiritBeast candidate = state.Beasts[state.CowPlungeCursor % state.Beasts.Count];
                    state.CowPlungeCursor++;
                    if (candidate.Alive && candidate.PlungeTimer <= 0)
                    {
                        candidate.PlungeTimer = 46;
                        break;
                    }
                }
                state.CowPlungeClock = aliveCount <= 2 ? 22 : 24;
            }
        }

        int leadBatIndex = -1;
        if (state.Phase == 3)
        {
            for (int i = 0; i < state.Beasts.Count; i++)
            {
                if (state.Beasts[i].Alive)
                {
                    leadBatIndex = i;
                    break;
                }
            }
        }

        foreach (SpiritBeast beast in state.Beasts)
        {
            if (!beast.Alive)
                continue;

            beast.Age++;
            switch (beast.Kind)
            {
                case SpiritBeastKind.Chicken:
                    UpdateChicken(beast, bullets, aliveCount);
                    break;
                case SpiritBeastKind.Rabbit:
                    UpdateRabbit(beast, bullets, aliveCount);
                    break;
                case SpiritBeastKind.Cow:
                    UpdateCow(beast, bullets);
                    break;
                case SpiritBeastKind.Bat:
                    UpdateBat(beast, bullets, aliveCount, isLead: beast.Index == leadBatIndex);
                    break;
            }
        }
    }

    // ==================== Phase 1：灵鸡 · 抛物落蛋破壳喷泉 ====================

    private static void UpdateChicken(SpiritBeast beast, BulletManager bullets, int aliveCount)
    {
        double phase = beast.Index * 2.1;
        beast.X = Math.Clamp(beast.BaseX + Math.Sin(beast.Age * 0.024 + phase) * 86.0, 56.0, W - 56.0);
        beast.Y = beast.BaseY + Math.Cos(beast.Age * 0.036 + phase) * 16.0;

        int period = aliveCount == 1 ? 50 : 68;
        if (beast.Age >= 18 && (beast.Age + beast.AttackClock) % period == 0)
            SpawnChickenEgg(bullets, beast.X, beast.Y + 14.0, driftSign: (beast.Age / period + beast.Index) % 2 == 0 ? 1 : -1);
    }

    private static void SpawnChickenEgg(BulletManager bullets, double x, double y, int driftSign)
    {
        const int stopAt = 40;
        const int hatchAt = 68;

        BulletEntity egg = BulletEntity.CreateAngle(x, y, Down, 0.0, BulletKind.Big, 4.0, ZooBone, lifetime: 90);
        egg.Vx = driftSign * 0.58;
        egg.Vy = -1.15;
        egg.Ay = 5.4;
        egg.OnUpdate = (b, _, _, sink) =>
        {
            if (!b.Alive || b.CancelTimer > 0)
                return;

            if (b.Age == stopAt)
            {
                b.Vx = 0.0;
                b.Vy = 0.0;
                b.Ay = 0.0;
                b.Color = ZooAmber;
            }
            else if (b.Age == hatchAt && sink != null)
            {
                for (int side = -1; side <= 1; side += 2)
                {
                    for (int k = 0; k < 4; k++)
                    {
                        double vx = side * (0.46 + k * 0.44);
                        double vy = -(1.55 + (3 - k) * 0.40);
                        BulletEntity shard = new(b.X, b.Y, vx, vy)
                        {
                            Kind = BulletKind.Scale,
                            Radius = 2.4,
                            CollisionRadius = BulletEntity.HitboxRadius(BulletKind.Scale, 2.4),
                            Color = k % 2 == 0 ? ZooEmerald : ZooAmber,
                            Lifetime = 420,
                            Ay = 3.85,
                        };
                        shard.OnUpdate = (s, _, _, _) =>
                        {
                            if (!s.Alive || s.CancelTimer > 0)
                                return;
                            if (s.Vy > 3.15)
                            {
                                s.Vy = 3.15;
                                s.Ay = 0.0;
                            }
                            s.Angle = Math.Atan2(s.Vy, s.Vx);
                        };
                        sink.AddEnemyBullet(shard);
                    }
                }
                b.Alive = false;
                b.OnUpdate = null;
            }
        };
        bullets.AddEnemyBullet(egg);
    }

    // ==================== Phase 2：灵兔 · 阶梯二段足迹 + 温和单侧壁反星 ====================

    private static void UpdateRabbit(SpiritBeast beast, BulletManager bullets, int aliveCount)
    {
        int hopPeriod = aliveCount <= 2 ? 40 : 46;
        int local = (beast.Age + beast.AttackClock) % hopPeriod;
        double hopT = local / (double)hopPeriod;
        double sweep = Math.Sin(beast.Age * 0.019 + beast.Index * 1.55);

        beast.X = Math.Clamp(Center + sweep * 212.0, 62.0, W - 62.0);
        beast.Y = 232.0 - Math.Sin(hopT * Math.PI) * 76.0;

        if (beast.Age >= 16 && local == 0)
        {
            double drift = Math.Cos(beast.Age * 0.019 + beast.Index * 1.55) >= 0 ? 1.0 : -1.0;
            SpawnRabbitFootprints(bullets, beast.X, beast.Y, drift);

            // 隔拍向较近侧壁发射 1 枚慢速大倾角星弹，避免双侧高频横穿造成无理封路
            if ((beast.Age / hopPeriod + beast.Index) % 2 == 0)
            {
                int nearWall = beast.X < Center ? -1 : 1;
                EmitFlankBounceStar(bullets, beast.X, beast.Y, side: nearWall,
                    speed: 2.35, angleOffset: 0.68, bounceScale: 0.86);
            }
        }
    }

    private static void SpawnRabbitFootprints(BulletManager bullets, double x, double y, double drift)
    {
        double[] offsetsX = [-40.0, -14.0, 14.0, 40.0];
        double[] offsetsY = [0.0, -18.0, -18.0, 0.0];

        for (int i = 0; i < offsetsX.Length; i++)
        {
            int idx = i;
            double sx = Math.Clamp(x + offsetsX[i], 28.0, W - 28.0);
            double sy = y + offsetsY[i];

            BulletEntity orb = Fire(bullets, sx, sy, Down, 0.0, BulletKind.Circle, 2.6, ZooBone, life: 420);
            orb.SlotOverride = "g02_00";
            orb.OnUpdate = (b, _, _, _) =>
            {
                if (!b.Alive || b.CancelTimer > 0)
                    return;

                if (b.Age == 22)
                {
                    b.Color = ZooCyan;
                    b.Vx = drift * (0.34 + idx * 0.16);
                    b.Vy = -1.45;
                    b.Ay = 4.6;
                }
                else if (b.Age == 64)
                {
                    b.Color = ZooViolet;
                    b.Vy = -1.10;
                    b.Vx = -b.Vx * 0.72;
                }
                else if (b.Age > 64 && b.Vy > 3.2)
                {
                    b.Vy = 3.2;
                    b.Ay = 0.0;
                }
            };
        }
    }

    private static void EmitFlankBounceStar(BulletManager bullets, double x, double y, int side,
        double speed, double angleOffset = 0.78, double bounceScale = 0.90)
    {
        BulletEntity star = Fire(bullets, x, y, Down + side * angleOffset, speed,
            BulletKind.Circle, 3.0, ZooAmber, life: 480);
        star.SlotOverride = "star0";
        star.BounceLeft = 1;
        star.BounceBottom = false;
        star.BounceMargin = 10.0;
        star.BounceSpeedScale = bounceScale;
        star.OnUpdate = (b, _, _, _) =>
        {
            if (!b.Alive || b.CancelTimer > 0)
                return;
            if (b.BounceLeft == 0)
            {
                b.Color = ZooCrimson;
                b.OnUpdate = null;
            }
        };
    }

    // ==================== Phase 3：灵牛 · 纵列布闸与横向梳齿平推 ====================

    private static void UpdateCow(SpiritBeast beast, BulletManager bullets)
    {
        if (beast.PlungeTimer > 0)
        {
            beast.PlungeTimer--;
            int elapsed = 46 - beast.PlungeTimer;
            if (elapsed <= 18)
                beast.Y = 154.0 + (elapsed / 18.0) * 110.0;
            else
                beast.Y = 264.0 - ((elapsed - 18) / 28.0) * 110.0;

            if (elapsed == 12)
                SpawnCowVerticalGate(bullets, beast.X, beast.Y);
        }
        else
        {
            beast.X = Math.Clamp(beast.BaseX + Math.Sin(beast.Age * 0.022 + beast.Index * 1.7) * 42.0, 56.0, W - 56.0);
            beast.Y = 154.0 + Math.Sin(beast.Age * 0.04 + beast.Index) * 6.0;
        }
    }

    private static void SpawnCowVerticalGate(BulletManager bullets, double colX, double startY)
    {
        const int rows = 14;
        const int stopAt = 28;
        const int splitAt = 40;

        // 骨白米弹竖直向下冲出，在 28 帧内刹停成均匀纵闸，随后奇偶交错向左右平推开闸。
        for (int r = 0; r < rows; r++)
        {
            double targetY = 186.0 + r * 26.0;
            double dist = Math.Max(18.0, targetY - startY);
            double initSpeed = 2.0 * dist / stopAt;
            bool goLeft = r % 2 == 0;
            double pushAngle = goLeft ? (Math.PI - 0.14) : 0.14;
            BulletColor pushColor = goLeft ? ZooCyan : ZooViolet;

            BulletEntity bead = Fire(bullets, colX, startY, Down, initSpeed, BulletKind.Rice, 2.4, ZooBone, life: 480);
            bead.Brake = initSpeed / stopAt;
            bead.BrakeFloor = 0.0;
            bead.OnUpdate = (b, _, _, _) =>
            {
                if (!b.Alive || b.CancelTimer > 0)
                    return;

                if (b.Age == stopAt)
                {
                    b.Vx = 0.0;
                    b.Vy = 0.0;
                    b.Brake = 0.0;
                    b.Angle = pushAngle;
                    b.Color = pushColor;
                }
                else if (b.Age == splitAt)
                {
                    b.SetVelocity(pushAngle, 0.60);
                    b.Accel = 0.055;
                    b.MaxSpeed = 2.85;
                    b.OnUpdate = null;
                }
            };
        }

        // 两侧闸柱落矢，防止在单一列下方死站不动
        for (int side = -1; side <= 1; side += 2)
        {
            BulletEntity cap = Fire(bullets, Math.Clamp(colX + side * 26.0, 24.0, W - 24.0), startY,
                Down, 0.80, BulletKind.Arrow, 2.4, ZooAmber, life: 360);
            cap.Accel = 0.050;
            cap.MaxSpeed = 3.15;
        }
    }

    // ==================== Phase 4：夜蝠 · 正弦星带与曲刃收网 ====================

    private static void UpdateBat(SpiritBeast beast, BulletManager bullets, int aliveCount, bool isLead)
    {
        double t = (beast.Age - beast.Index * 16) * 0.034;
        double sweepX = Math.Sin(t);
        double slopeCos = Math.Cos(t);
        beast.X = Center + sweepX * 226.0;
        beast.Y = 180.0 + Math.Sin(t * 2.2) * 44.0;

        int dropInterval = aliveCount <= 2 ? 6 : 8;
        if (beast.Age >= 12 && beast.Age % dropInterval == 0)
        {
            double sweepDir = slopeCos >= 0.0 ? 1.0 : -1.0;
            double normalAngle = Down + Math.Clamp(-slopeCos * 0.36, -0.42, 0.42);
            BulletColor wakeColor = sweepDir > 0 ? ZooViolet : ZooCrimson;

            BulletEntity blade = Fire(bullets, beast.X, beast.Y + 8.0, normalAngle, 0.0,
                BulletKind.Knife, 2.4, ZooBone, life: 420);
            blade.OnUpdate = (b, _, _, _) =>
            {
                if (!b.Alive || b.CancelTimer > 0)
                    return;

                if (b.Age == 22)
                {
                    b.Color = wakeColor;
                    b.SetVelocity(normalAngle, 0.80);
                    b.Accel = 0.052;
                    b.MaxSpeed = 3.20;
                    b.TurnRate = sweepDir * 0.0054;
                    b.TurnFrames = 52;
                    b.OnUpdate = null;
                }
            };

            if (isLead && (beast.Age / dropInterval) % 2 == 0)
                EmitFlankBounceStar(bullets, beast.X, beast.Y, side: sweepDir > 0 ? 1 : -1, speed: 3.35);
        }
    }

    // ==================== 共用终结：灵熊熊爪裂痕 + 悬停灵弓快拉狙杀 ====================

    private static void UpdateSpiritBearPhase(ZooState state, BulletManager bullets)
    {
        SpiritBearActor? bear = state.Bear;
        if (bear == null || !bear.Alive)
        {
            double dropX = bear?.X ?? Center;
            double dropY = bear?.Y ?? 185.0;
            bullets.CancelAllEnemyBullets(dropX, dropY, ZooCyan);
            // 全屏消弹默认跳过无害弹。还在蓄力的熊爪也要一起熄灭，否则会在拾弓时转实。
            foreach (var b in bullets.EnemyBullets)
                if (b.Alive && b.CancelTimer == 0 && b.Harmless && b.Kind == BulletKind.Knife)
                    b.StartCancel(dropX, dropY, accent: ZooCyan);
            state.Bear = null;
            state.BowX = Math.Clamp(dropX, 96.0, W - 96.0);
            state.BowY = Math.Max(150.0, dropY);
            state.BowTrickleClock = 65;
            state.Stage = ZooStage.BowDrop;
            state.StageTimer = 0;
            return;
        }

        bear.Age++;
        if (bear.Y < 182.0)
        {
            bear.Y += (182.0 - bear.Y) * 0.14;
            if (182.0 - bear.Y <= 1.5)
                bear.Y = 182.0;
        }
        else
        {
            bear.X = Center + Math.Sin(bear.Age * 0.025) * 96.0;
            bear.Y = 182.0 + Math.Cos(bear.Age * 0.04) * 10.0;
        }

        if (bear.CounterSlashDelay > 0 && --bear.CounterSlashDelay == 0)
            SpawnBearClawSlash(bullets, bear.X, bear.Y, bear.CounterSlashDir, state.Phase);

        int slashPeriod = 62 - state.Phase * 6;
        if (bear.Age >= 24 && (bear.Age - 24) % slashPeriod == 0)
        {
            int dir = bear.SlashIndex++ % 2 == 0 ? 1 : -1;
            SpawnBearClawSlash(bullets, bear.X, bear.Y, dir, state.Phase);
            if (state.Phase >= 2)
            {
                bear.CounterSlashDelay = 20;
                bear.CounterSlashDir = -dir;
            }
        }
    }

    private static void SpawnBearClawSlash(BulletManager bullets, double bearX, double bearY, int dir, int phase)
    {
        const int warnFrames = 28;
        const int bladesPerClaw = 7;

        // 3 条平行斜向爪痕在中上场（Y = 215..365）以无害骨白暗刃预警，绝不贴脸刷在底区
        double slashAngle = Down + dir * 0.64;
        double ux = Math.Cos(slashAngle);
        double uy = Math.Sin(slashAngle);
        double nx = -uy;
        double ny = ux;
        BulletColor armedColor = dir > 0 ? ZooViolet : ZooCrimson;
        double maxSpeed = 2.82 + phase * 0.28;

        double anchorX = Math.Clamp(bearX + dir * 24.0, 120.0, W - 120.0);
        double anchorY = Math.Max(268.0, bearY + 86.0);

        for (int c = -1; c <= 1; c++)
        {
            for (int k = 0; k < bladesPerClaw; k++)
            {
                double along = (k - (bladesPerClaw - 1) * 0.5) * 26.0;
                double across = c * 38.0;
                double bx = Math.Clamp(anchorX + ux * along + nx * across, 26.0, W - 26.0);
                double by = Math.Clamp(anchorY + uy * along + ny * across, 160.0, 385.0);

                BulletEntity claw = Fire(bullets, bx, by, slashAngle, 0.0, BulletKind.Knife, 2.5, ZooBone, life: 360);
                claw.Harmless = true;
                claw.OnUpdate = (b, _, _, _) =>
                {
                    if (!b.Alive || b.CancelTimer > 0)
                        return;

                    if (b.Age == warnFrames)
                    {
                        b.Harmless = false;
                        b.Color = armedColor;
                        b.SetVelocity(slashAngle, 0.90);
                        b.Accel = 0.058;
                        b.MaxSpeed = maxSpeed;
                        b.OnUpdate = null;
                    }
                };
            }
        }
    }

    // 拾取前后沿用同一计时，不能在切换状态时连发两轮爪击。
    private static void UpdateBowClaws(ZooState state, BulletManager bullets)
    {
        if (--state.BowTrickleClock > 0) return;
        int dir = (state.StageTimer / 40) % 2 == 0 ? 1 : -1;
        SpawnBearClawSlash(bullets, Center + dir * 70.0, 185.0, dir, state.Phase);
        state.BowTrickleClock = 99 - state.Phase * 9;
    }

    private static void UpdateBowDropPhase(ZooState state, BulletManager bullets, double px, double py)
    {
        if (state.BowY < 448.0)
            state.BowY = Math.Min(448.0, state.BowY + 2.8);

        // 悬停待拾期间维持稀疏节拍的斜向爪痕，确保走位拾弓与瞄准仍有真实 STG 压力
        UpdateBowClaws(state, bullets);

        if (Distance(px, py, state.BowX, state.BowY) <= 44.0)
        {
            state.Stage = ZooStage.BowReady;
            state.BowDrawTimer = 0;
            state.BowX = px;
            state.BowY = py - 34.0;
            SpawnBowReadyFx(state, bullets, state.BowX, state.BowY);
        }
    }

    private static void SpawnBowReadyFx(ZooState state, BulletManager bullets, double bx, double by)
    {
        state.ClearBowFx();
        for (int i = 0; i < 4; i++)
        {
            BulletEntity bead = Fire(bullets, bx, by, 0.0, 0.0, BulletKind.Circle, 2.4, ZooCyan, life: 9999);
            bead.Harmless = true;
            bead.IgnoreOffscreen = true;
            state.BowChargeBeads.Add(bead);
        }
    }

    private static void UpdateBowReadyPhase(ZooState state, BulletManager bullets, double px, double py)
    {
        state.BowDrawTimer++;
        state.BowX = px;
        state.BowY = py - 34.0;

        // 4 枚无害青珠环绕弓身提示已持弓就绪，等待玩家按 X 随时射箭
        double radius = 20.0 + Math.Sin(state.BowDrawTimer * 0.14) * 3.0;
        double spin = state.BowDrawTimer * 0.12;
        for (int i = 0; i < state.BowChargeBeads.Count; i++)
        {
            BulletEntity bead = state.BowChargeBeads[i];
            if (!bead.Alive)
                continue;
            double a = spin + i * (Math.Tau / 4.0);
            bead.X = state.BowX + Math.Cos(a) * radius;
            bead.Y = state.BowY + Math.Sin(a) * radius;
            bead.Age = 0;
        }

        // 每 8 帧射出一枚无害骨白米弹作为纯弹幕竖直准星线（零自绘虚线）
        if (state.BowDrawTimer % 8 == 1)
        {
            BulletEntity dot = Fire(bullets, state.BowX, state.BowY - 10.0, -Down, 13.0,
                BulletKind.Rice, 2.0, ZooBone, life: 26);
            dot.Harmless = true;
            state.BowGuides.Add(dot);
            state.BowGuides.RemoveAll(b => !b.Alive);
        }

        // 持弓瞄准期间保持稀疏斜向爪痕，确保走位瞄准有节奏压力
        UpdateBowClaws(state, bullets);
    }

    /// <summary>玩家按 X 键释放已持有的 Spirit Bow（不消耗 Bomb，不脏收卡）。</summary>
    internal static bool TryFireSpiritBow(BossEntity? boss, double px, double py)
    {
        if (boss?.Stage5Pattern is not ZooState { Stage: ZooStage.BowReady } state)
            return false;

        state.ClearBowFx();
        state.ArrowX = px;
        state.ArrowY = py - 50.0;
        state.PrevArrowY = state.ArrowY;
        state.Stage = ZooStage.ArrowFly;
        state.StageTimer = 0;
        return true;
    }

    private static void UpdateArrowFlyPhase(BossEntity boss, ZooState state, BulletManager bullets)
    {
        state.PrevArrowY = state.ArrowY;
        state.ArrowY -= 22.0;

        double dist = CollisionMath.PointSegmentDistance(
            boss.X, boss.Y, state.ArrowX, state.PrevArrowY, state.ArrowX, state.ArrowY);
        if (dist <= 36.0)
        {
            state.HitsLanded++;
            boss.CancelScreenBullets(bullets);
            boss.CueGesture(.75, special: true);

            if (state.HitsLanded >= 4)
            {
                state.ClearBowFx();
                boss.Invincible = false;
                boss.Hp = 0.0;
                boss.EndSpell();
                return;
            }

            boss.Hp = Math.Max(1.0, state.SpellStartHp * (4 - state.HitsLanded) / 4.0);
            state.Phase = state.HitsLanded;
            state.HitStun = 38;
            state.Stage = ZooStage.Breather;
            state.StageTimer = 0;
            return;
        }

        if (state.ArrowY < -48.0)
        {
            state.MissNoticeTimer = 90;
            state.Stage = ZooStage.Herd;
            state.StageTimer = 0;
            SpawnPhaseHerd(state, state.Phase, recovery: true);
        }
    }
}
