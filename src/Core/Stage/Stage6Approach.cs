using System;
using System.Collections.Generic;
using System.Numerics;
using TouhouTransfered.Core.Boss;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Enemy;
using static TouhouTransfered.Core.Boss.Stage6Spells;

namespace TouhouTransfered.Core.Stage;

internal sealed class Stage6Approach
{
    internal sealed record Ghost(int Start, int Duration, string Name, Vector2 Center, BulletColor Glow)
    {
        public string Sprite => $"sprites/bosses/new/{Name}.png";

        public Vector2 PositionAt(int age) => Name switch
        {
            "Maxor" => new(288f + MathF.Sin(age * 0.024f) * 145f, 114f + MathF.Sin(age * 0.048f) * 18f),
            "Storm" => new(288f - MathF.Sin(age * 0.020f) * 120f, 98f + MathF.Cos(age * 0.040f) * 12f),
            "Goldor" => new(288f + MathF.Sin(age * 0.016f) * 110f, 112f + MathF.Sin(age * 0.032f) * 8f),
            "Necron" => new(288f + MathF.Sin(age * 0.022f) * 52f, 96f + MathF.Sin(age * 0.044f) * 10f),
            _ => Center,
        };
    }

    internal static readonly Ghost[] Ghosts =
    [
        new(69 * 60, 430, "Maxor", new(288, 114), new(255, 130, 60)),
        new(76 * 60 + 30, 430, "Storm", new(288, 98), new(120, 200, 255)),
        new(84 * 60, 430, "Goldor", new(288, 112), new(255, 205, 90)),
        new(91 * 60 + 30, 440, "Necron", new(288, 96), new(190, 60, 235)),
    ];

    internal sealed class EnergyWisp(Vector2 origin, double seed)
    {
        public Vector2 Position = origin;
        public double Seed = seed;
        public int Age;
    }

    internal const int Watch = 64;
    internal const int Lock = 56;
    internal const int Fade = 46;
    private const int Break = 36;
    private const double Down = Math.PI / 2.0;

    private static readonly BulletColor WitherViolet = new(192, 72, 248);
    private static readonly BulletColor WitherCrimson = new(240, 48, 60);
    private static readonly BulletColor WitherCyan = new(46, 224, 240);
    private static readonly BulletColor WitherGold = new(248, 200, 48);
    private static readonly BulletColor WitherEmber = new(255, 128, 44);

    private readonly Random _random = new(600);
    private readonly RandomSource? _wispRandom;
    private readonly RandomSource _combatRandom;
    private readonly List<Stage6Danmaku.BulletTrain> _trains = new();
    private int _nextSkull = 80;
    private int _energyTimer;
    private int _skullBreakAge;
    private int _ghostIndex = -1;

    internal KaemanWatchSkull? Skull { get; private set; }
    internal Vector2 Locked { get; private set; }
    internal string SkullPhase => Skull switch
    {
        null => "none",
        { Alive: false } => "break",
        { Age: < Watch } => "watch",
        { Age: < Watch + Lock } => "lock",
        _ => "fade",
    };
    internal Ghost? CurrentGhost => _ghostIndex < 0 ? null : Ghosts[_ghostIndex];
    internal int GhostAge { get; private set; }
    internal readonly List<EnergyWisp> Energy = new();

    public Stage6Approach(RandomSource? wispRandom = null, RandomSource? combatRandom = null)
    {
        _wispRandom = wispRandom;
        _combatRandom = combatRandom ?? new RandomSource(600);
    }

    public void Tick(int frame, EnemyManager enemies, BulletManager bullets, double px, double py)
    {
        var player = new Vector2((float)px, (float)py);
        Stage6Danmaku.TickTrains(_trains, bullets);
        bool skullWindow = (frame > StageCatalog6.MarchEnd && frame < StageCatalog6.Fortress - 140)
            || frame >= StageCatalog6.FinalDefense + 280;
        TickSkull(enemies, bullets, player, skullWindow);
        TickEnergy(frame, bullets);

        int ghost = Array.FindIndex(Ghosts, g => frame >= g.Start && frame < g.Start + g.Duration);
        if (ghost != _ghostIndex)
        {
            if (CurrentGhost is { } leaving)
            {
                Vector2 endPos = leaving.PositionAt(GhostAge);
                bullets.BurstCancelBullets(endPos.X, endPos.Y, 280, leaving.Glow);
            }
            _ghostIndex = ghost;
        }
        if (CurrentGhost is { } current)
        {
            GhostAge = frame - current.Start;
            if (GhostAge >= 24 && GhostAge <= current.Duration - 64)
                FireGhost(current, bullets, GhostAge);
        }
    }

    public void BreakSkull(KaemanWatchSkull skull, BulletManager bullets)
    {
        _skullBreakAge = skull.Age;
        _trains.RemoveAll(t => t.OwnerId == skull.Id);
        foreach (BulletEntity bullet in bullets.EnemyBullets)
            if (bullet.Alive && bullet.OwnerId == skull.Id)
                bullet.StartCancel(skull.X, skull.Y, accent: skull.Color);
    }

    private void TickSkull(EnemyManager enemies, BulletManager bullets, Vector2 player, bool canSpawn)
    {
        if (Skull == null)
        {
            if (!canSpawn)
                return;
            if (--_nextSkull <= 0)
            {
                Skull = new KaemanWatchSkull(Math.Clamp(player.X, 72f, 504f));
                enemies.AssignId(Skull);
            }
            return;
        }

        KaemanWatchSkull skull = Skull;
        int age = ++skull.Age;
        if (!skull.Alive)
        {
            if (age >= _skullBreakAge + Break)
                RetireSkull();
            return;
        }

        if (age <= Watch)
        {
            skull.X += (player.X - skull.X) * 0.045;
            skull.Y = -110 + age * 172.0 / Watch;
            if (age == Watch)
                Locked = new Vector2(Math.Clamp(player.X, 64f, 512f), Math.Clamp(player.Y, 220f, 610f));
        }
        else if (age <= Watch + Lock)
        {
            skull.Y = 62 + Math.Sin(age * 0.07) * 5;
            if (age == Watch + 16)
            {
                Stage6Danmaku.EmitPolygon(bullets, skull.X, skull.Y, sides: 4, perEdge: 6,
                    rotation: Math.PI / 4.0, baseSpeed: 1.95, BulletKind.Circle, 2.3, WitherViolet,
                    slotOverride: "g02_00", ownerId: skull.Id);
            }
            if (age == Watch + Lock)
            {
                var origin = new Vector2((float)skull.X, (float)skull.Y);
                double gazeAim = Aim(origin, Locked);

                // 连续绯红米弹矛（8 枚长串，Interval=2f）
                _trains.Add(new Stage6Danmaku.BulletTrain
                {
                    OriginX = origin.X,
                    OriginY = origin.Y,
                    Angle = gazeAim,
                    Speed = 4.55,
                    SpeedStep = -0.14,
                    Kind = BulletKind.Rice,
                    Radius = 2.2,
                    Color = WitherCrimson,
                    OwnerId = skull.Id,
                    Interval = 2,
                    Total = 8,
                    Remaining = 8,
                    Lifetime = 520,
                });

                // 镜像 6 枚弯曲紫鳞护翼
                for (int side = -1; side <= 1; side += 2)
                {
                    _trains.Add(new Stage6Danmaku.BulletTrain
                    {
                        OriginX = origin.X,
                        OriginY = origin.Y,
                        Angle = gazeAim + side * 0.18,
                        Speed = 3.85,
                        SpeedStep = -0.10,
                        TurnRate = -side * 0.0072,
                        TurnFrames = 34,
                        Kind = BulletKind.Scale,
                        Radius = 2.3,
                        Color = WitherViolet,
                        OwnerId = skull.Id,
                        Interval = 2,
                        Total = 6,
                        Remaining = 6,
                        Lifetime = 520,
                    });
                }

                // 严格直边冻结紫六芒星（双三角错 60° 刹停定形 -> 对称正反切线旋开！）
                Stage6Danmaku.EmitHexagramPivot(
                    bullets, Locked.X, Locked.Y, perEdge: 6, rotation: -Math.PI / 2.0,
                    expandBaseSpeed: 2.45, brakeFrames: 16, holdFrames: 10,
                    tangentPivot: 0.55, resumeSpeed: 2.55,
                    BulletKind.Knife, 2.3, WitherViolet,
                    ownerId: skull.Id, resumeTurnRate: 0.0055, resumeTurnFrames: 26,
                    spawnOffset: 10.0, lifetime: 540);
            }
        }
        else if (age >= Watch + Lock + Fade)
        {
            RetireSkull();
            return;
        }
        enemies.ActiveEnemies.Add(skull);
    }

    private void RetireSkull()
    {
        Skull = null;
        _nextSkull = 190;
    }

    private void TickEnergy(int frame, BulletManager bullets)
    {
        bool spawnWindow = frame > StageCatalog6.MarchEnd && frame < StageCatalog6.Fortress - 120;
        if (spawnWindow && ++_energyTimer % 64 == 0)
        {
            double xRoll = _random.NextDouble();
            double seedRoll = _random.NextDouble();
            double x = 76 + (_wispRandom?.Next() ?? xRoll) * 72;
            double seed = (_wispRandom?.Next() ?? seedRoll) * Math.Tau;
            Energy.Add(new EnergyWisp(new Vector2((float)x, -24), seed));
            Energy.Add(new EnergyWisp(new Vector2((float)(576.0 - x), -24), seed + Math.PI));
        }

        foreach (EnergyWisp wisp in Energy)
        {
            wisp.Age++;
            wisp.Position += new Vector2((float)Math.Sin(wisp.Age * 0.042 + wisp.Seed) * 1.25f, 1.30f);
            if (wisp.Age % 18 == 9 && wisp.Position.Y is >= 24 and <= 400)
            {
                double side = wisp.Position.X < 288f ? 1.0 : -1.0;
                BulletEntity silk = Fire(bullets, wisp.Position, Down + side * 0.22,
                    2.55, BulletKind.Rice, 2.2, WitherCyan, 480);
                silk.TurnRate = side * 0.0045;
                silk.TurnFrames = 30;
            }
        }
        Energy.RemoveAll(wisp => wisp.Age >= 210 || wisp.Position.Y > 450);
    }

    private static double Aim(Vector2 from, Vector2 at) => Math.Atan2(at.Y - from.Y, at.X - from.X);

    private void FireGhost(Ghost ghost, BulletManager bullets, int t)
    {
        int local = t - 24;
        Vector2 p = ghost.PositionAt(t);

        switch (_ghostIndex)
        {
            case 0:
            {
                // Maxor（仅 Scale + Big/big24）：游走双翼烈焰绸带 + 蓄爆碎裂直边绯红三角
                if (local % 52 < 36 && local % 4 == 0)
                {
                    double sway = Math.Sin(local * 0.08) * 0.12;
                    for (int side = -1; side <= 1; side += 2)
                    {
                        foreach (double spread in new[] { 0.28 + sway, 0.78 + sway })
                        {
                            BulletEntity flame = Fire(bullets, p, Down + side * spread,
                                3.55, BulletKind.Scale, 2.3, WitherEmber, 520);
                            flame.Brake = 0.026;
                            flame.BrakeFloor = 2.15;
                            flame.TurnRate = -side * 0.0055;
                            flame.TurnFrames = 36;
                        }
                    }
                }
                if (local % 56 == 20)
                {
                    int wave = local / 56;
                    double sway = Math.Sin(wave * 1.1) * 0.10;
                    for (int i = 0; i < 3; i++)
                    {
                        double angle = Down + (i - 1) * 0.62 + sway;
                        double v0 = 4.6 - Math.Abs(i - 1) * 0.35;
                        const int brakeFrames = 18;
                        const int burstAge = 24;
                        double rot = wave * 0.35 + i * 0.5;
                        BulletEntity orb = Fire(bullets, p + new Vector2(0, 14), angle, v0,
                            BulletKind.Big, 4.4, WitherEmber, 40);
                        orb.SlotOverride = "big24";
                        orb.Brake = v0 / brakeFrames;
                        orb.BrakeFloor = 0.0;
                        orb.OnUpdate = (b, _, _, sink) =>
                        {
                            if (!b.Alive || b.CancelTimer > 0)
                                return;
                            if (b.Age == brakeFrames)
                            {
                                b.Vx = 0.0;
                                b.Vy = 0.0;
                                b.Brake = 0.0;
                            }
                            else if (b.Age == burstAge)
                            {
                                if (sink is BulletManager bm)
                                {
                                    Stage6Danmaku.EmitPolygon(bm, b.X, b.Y, sides: 3, perEdge: 6,
                                        rotation: rot, baseSpeed: 2.15, BulletKind.Scale, 2.3, WitherCrimson,
                                        lifetime: 500);
                                }
                                b.Alive = false;
                            }
                        };
                    }
                }
                break;
            }
            case 1:
            {
                // Storm（仅 Arrow + Big/star0）：正弦交叉雷光编织 + 10 星平行弯月列阵
                if (local % 60 < 40 && local % 5 == 0)
                {
                    double a1 = 0.18 + 0.58 * Math.Sin(local * 0.09);
                    double a2 = 0.58 + 0.42 * Math.Cos(local * 0.09);
                    for (int side = -1; side <= 1; side += 2)
                    {
                        foreach (double offset in new[] { a1, a2 })
                        {
                            BulletEntity arrow = Fire(bullets, p, Down + side * offset,
                                3.95, BulletKind.Arrow, 2.2, WitherCyan, 540);
                            arrow.Brake = 0.030;
                            arrow.BrakeFloor = 2.55;
                        }
                    }
                }
                if (local % 64 == 16)
                {
                    int wave = local / 64;
                    double tilt = wave % 2 == 0 ? 0.14 : -0.14;
                    Stage6Danmaku.EmitParallelRank(
                        bullets, 288.0, p.Y + 46.0, count: 10, spacingX: 46.0,
                        angle: Down + tilt, holdFrames: 12, initSpeed: 1.2, accel: 0.050, maxSpeed: 3.85,
                        BulletKind.Big, 3.8, WitherCyan, slotOverride: "star0", lifetime: 560, archDrop: 4.5);
                }
                break;
            }
            case 2:
            {
                // Goldor（纯金 g02_00 + Rice）：连续壁面反弹金色大教堂拱带 + 严格直边黄金八芒星
                Vector2 origin = p + new Vector2(0, 14);
                int sub = local % 52;
                if (sub < 28 && sub % 4 == 0)
                {
                    double angle = 0.42 + 0.30 * (sub / 24.0);
                    foreach (double a in new[] { angle, Math.PI - angle })
                    {
                        BulletEntity rice = Fire(bullets, origin, a, 3.45,
                            BulletKind.Rice, 2.2, WitherGold, 580);
                        rice.BounceLeft = 1;
                        rice.BounceBottom = false;
                        rice.BounceMargin = 8.0;
                        rice.BounceSpeedScale = 0.94;
                    }
                }
                if (local % 48 == 24)
                {
                    double rot = (local / 48) * 0.24;
                    Stage6Danmaku.EmitPolygon(bullets, origin.X, origin.Y, sides: 4, perEdge: 6,
                        rotation: rot, baseSpeed: 2.05, BulletKind.Circle, 2.3, WitherGold,
                        slotOverride: "g02_00", lifetime: 560);
                    Stage6Danmaku.EmitPolygon(bullets, origin.X, origin.Y, sides: 4, perEdge: 6,
                        rotation: rot + Math.PI / 4.0, baseSpeed: 2.05, BulletKind.Circle, 2.3, WitherGold,
                        slotOverride: "g02_00", lifetime: 560);
                }
                break;
            }
            case 3:
            {
                // Necron（仅 Scale + Big/big24）：高频不断裂绯红/紫双螺旋绸涡 + 慢启绯红冲击环
                Vector2 origin = p + new Vector2(0, 22);
                if (local % 4 == 0)
                {
                    int beat = local / 4;
                    bool crimsonArm = beat % 2 == 0;
                    double dir = crimsonArm ? 1.0 : -1.0;
                    double spin = beat * 0.11 * dir + Math.Sin(beat * 0.16) * 0.20;
                    BulletColor color = crimsonArm ? WitherCrimson : WitherViolet;
                    for (int i = 0; i < 4; i++)
                    {
                        BulletEntity shot = Fire(bullets, origin, spin + i * Math.Tau / 4.0,
                            3.45, BulletKind.Scale, 2.3, color, 520);
                        shot.Brake = 0.028;
                        shot.BrakeFloor = 2.15;
                        shot.TurnRate = dir * 0.0065;
                        shot.TurnFrames = 34;
                    }
                }
                if (local % 72 == 30)
                {
                    int beat = local / 72;
                    double offset = (beat % 2) * (Math.Tau / 28.0) + beat * 0.11;
                    for (int i = 0; i < 14; i++)
                    {
                        BulletEntity orb = Fire(bullets, origin, offset + i * Math.Tau / 14.0,
                            1.15, BulletKind.Big, 4.4, WitherCrimson, 560);
                        orb.SlotOverride = "big24";
                        orb.Accel = 0.036;
                        orb.MaxSpeed = 3.30;
                    }
                }
                break;
            }
        }
    }

    internal static string PhaseAt(int frame) => frame switch
    {
        < StageCatalog6.MarchEnd => "march",
        < StageCatalog6.Fortress => "interference",
        < StageCatalog6.FinalDefense => "fortress",
        _ => "final_wave",
    };

    public static int DarknessAt(int frame) => (int)Math.Round(frame switch
    {
        <= StageCatalog6.MarchEnd => 66 + 26 * frame / (double)StageCatalog6.MarchEnd,
        <= StageCatalog6.Fortress => 92 + 30 * (frame - StageCatalog6.MarchEnd) / (double)(StageCatalog6.Fortress - StageCatalog6.MarchEnd),
        <= StageCatalog6.FinalDefense => 122 + 30 * (frame - StageCatalog6.Fortress) / (double)(StageCatalog6.FinalDefense - StageCatalog6.Fortress),
        _ => Math.Min(178, 152 + (frame - StageCatalog6.FinalDefense) * (7.0 / 60)),
    });
}
