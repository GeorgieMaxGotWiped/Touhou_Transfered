using System;
using System.Collections.Generic;
using TouhouTransfered.Core.Bullets;
using TouhouTransfered.Core.Combat;

namespace TouhouTransfered.Core.Enemy;

public enum Stage6Phase
{
    Enter,
    Active,
    Retreat,
}

public enum VanguardTrack
{
    ArcSweep,
    HorizontalGlide,
    DiveAndUturn,
}

public enum VanguardShot
{
    RibbonCascade,
    ParallelCrimsonRank,
    SingleStreamNeedle,
}

public enum WitherSoulShot
{
    GoldHexagramChoir,
    CyanDiamondPulse,
}

public enum WitherCasterShot
{
    WallEchoRibbon,
    ParallelGoldWing,
}

public enum ColossusMode
{
    StarSanctum,
    ThroneGatekeeper,
}

/// <summary>
/// 六面道中「书法几何」弹幕原语（100% 原创编排，原生图集原色且 Bomb 消弹安全）：
/// 1) BulletTrain：高频连续丝带发射器（绘制不断裂的弧翼、龙枪与壁面反弹拱门）
/// 2) EmitPolygon：严格直边正多边形（speed = baseSpeed / cos(localAngle)，可叠成六芒星/八芒星）
/// 3) EmitHexagramPivot：先刹停定形为直边六芒星，再按双三角正反切线对称旋开（绝不单弹歪斜瞄玩家）
/// 4) EmitParallelRank：先排成整齐横列/斜列停驻，再严格平行齐推加速
/// </summary>
internal static class Stage6Danmaku
{
    internal sealed class BulletTrain
    {
        public double OriginX;
        public double OriginY;
        public double Angle;
        public double Speed;
        public double SpeedStep;
        public double TurnRate;
        public int TurnFrames;
        public BulletKind Kind;
        public double Radius;
        public BulletColor Color;
        public int OwnerId = -1;
        public int Interval = 3;
        public int Remaining;
        public int Total;
        public int Cooldown;
        public int BounceLeft;
        public double BounceSpeedScale = 1.0;
        public int Lifetime = 560;
    }

    public static void TickTrains(List<BulletTrain> trains, BulletManager manager)
    {
        for (int i = trains.Count - 1; i >= 0; i--)
        {
            BulletTrain train = trains[i];
            if (train.Cooldown > 0)
            {
                train.Cooldown--;
                continue;
            }

            int emitted = train.Total - train.Remaining;
            double speed = Math.Max(1.0, train.Speed + emitted * train.SpeedStep);
            BulletEntity b = BulletEntity.CreateAngle(
                train.OriginX, train.OriginY, train.Angle, speed,
                train.Kind, train.Radius, train.Color, train.Lifetime);
            b.OwnerId = train.OwnerId;
            if (train.TurnFrames > 0 && Math.Abs(train.TurnRate) > 1e-6)
            {
                b.TurnRate = train.TurnRate;
                b.TurnFrames = train.TurnFrames;
            }
            if (train.BounceLeft > 0)
            {
                b.BounceLeft = train.BounceLeft;
                b.BounceBottom = false;
                b.BounceMargin = 8.0;
                b.BounceSpeedScale = train.BounceSpeedScale;
            }
            manager.AddEnemyBullet(b);

            train.Remaining--;
            if (train.Remaining <= 0)
                trains.RemoveAt(i);
            else
                train.Cooldown = Math.Max(0, train.Interval - 1);
        }
    }

    public static void EmitPolygon(
        BulletManager manager, double x, double y, int sides, int perEdge,
        double rotation, double baseSpeed, BulletKind kind, double radius,
        BulletColor color, string? slotOverride = null, int ownerId = -1,
        int lifetime = 540, double turnRate = 0.0, int turnFrames = 0)
    {
        int total = sides * perEdge;
        double sector = Math.Tau / sides;
        double halfSector = sector * 0.5;
        for (int i = 0; i < total; i++)
        {
            double frac = i * Math.Tau / total;
            double local = (frac % sector) - halfSector;
            double speed = baseSpeed / Math.Cos(local);
            BulletEntity b = BulletEntity.CreateAngle(x, y, rotation + frac, speed, kind, radius, color, lifetime);
            b.SlotOverride = slotOverride;
            b.OwnerId = ownerId;
            b.TurnRate = turnRate;
            b.TurnFrames = turnFrames;
            manager.AddEnemyBullet(b);
        }
    }

    public static void EmitHexagramPivot(
        BulletManager manager, double x, double y, int perEdge, double rotation,
        double expandBaseSpeed, int brakeFrames, int holdFrames, double tangentPivot,
        double resumeSpeed, BulletKind kind, double radius, BulletColor color,
        string? slotOverride = null, int ownerId = -1,
        double resumeTurnRate = 0.0, int resumeTurnFrames = 0,
        double spawnOffset = 0.0, int lifetime = 560)
    {
        const int sides = 3;
        int total = sides * perEdge;
        double sector = Math.Tau / sides;
        double halfSector = sector * 0.5;
        int launchAge = brakeFrames + holdFrames;

        for (int tri = 0; tri < 2; tri++)
        {
            double sign = tri == 0 ? 1.0 : -1.0;
            double triRot = rotation + tri * halfSector;
            for (int i = 0; i < total; i++)
            {
                double frac = i * Math.Tau / total;
                double local = (frac % sector) - halfSector;
                double angle = triRot + frac;
                double v0 = expandBaseSpeed / Math.Cos(local);
                double sx = x + Math.Cos(angle) * spawnOffset;
                double sy = y + Math.Sin(angle) * spawnOffset;
                double pivotAngle = angle + sign * tangentPivot;
                double turn = sign * resumeTurnRate;

                BulletEntity b = BulletEntity.CreateAngle(sx, sy, angle, v0, kind, radius, color, lifetime);
                b.SlotOverride = slotOverride;
                b.OwnerId = ownerId;
                b.Brake = v0 / brakeFrames;
                b.BrakeFloor = 0.0;
                b.OnUpdate = (bullet, _, _, _) =>
                {
                    if (!bullet.Alive || bullet.CancelTimer > 0)
                        return;
                    if (bullet.Age == brakeFrames)
                    {
                        bullet.Vx = 0.0;
                        bullet.Vy = 0.0;
                        bullet.Brake = 0.0;
                        bullet.Angle = pivotAngle;
                    }
                    else if (bullet.Age == launchAge)
                    {
                        bullet.SetVelocity(pivotAngle, resumeSpeed);
                        bullet.BaseSpeed = resumeSpeed;
                        bullet.AuraSlowed = false;
                        bullet.TurnRate = turn;
                        bullet.TurnFrames = resumeTurnFrames;
                        bullet.OnUpdate = null;
                    }
                };
                manager.AddEnemyBullet(b);
            }
        }
    }

    public static void EmitParallelRank(
        BulletManager manager, double centerX, double centerY, int count, double spacingX,
        double angle, int holdFrames, double initSpeed, double accel, double maxSpeed,
        BulletKind kind, double radius, BulletColor color,
        string? slotOverride = null, int ownerId = -1, int lifetime = 560,
        double archDrop = 3.0)
    {
        double mid = (count - 1) * 0.5;
        for (int i = 0; i < count; i++)
        {
            double x = centerX + (i - mid) * spacingX;
            double y = centerY - Math.Abs(i - mid) * archDrop;
            BulletEntity b = BulletEntity.CreateAngle(x, y, angle, 0.0, kind, radius, color, lifetime);
            b.SlotOverride = slotOverride;
            b.OwnerId = ownerId;
            b.Vx = 0.0;
            b.Vy = 0.0;
            b.Angle = angle;
            b.OnUpdate = (bullet, _, _, _) =>
            {
                if (!bullet.Alive || bullet.CancelTimer > 0)
                    return;
                if (bullet.Age >= holdFrames)
                {
                    bullet.SetVelocity(angle, initSpeed);
                    bullet.Accel = accel;
                    bullet.MaxSpeed = maxSpeed;
                    bullet.BaseSpeed = maxSpeed;
                    bullet.AuraSlowed = false;
                    bullet.OnUpdate = null;
                }
            };
            manager.AddEnemyBullet(b);
        }
    }
}

internal sealed class WitherSoldier : EnemyEntity
{
    internal const string Art = "sprites/enemies/stage6/";
    internal static readonly BulletColor SkeletonPurple = new(170, 100, 230);

    internal enum Rank { Husk, Guard, Miner, Wisp, Colossus, Lord }
    private readonly Rank _rank;
    private readonly int _side;
    private readonly double _deployY;
    private bool _inPosition;
    private int _volleys;

    public WitherSoldier(Rank rank, double x, double y, int side = 0, double deployY = 94) : base(x, y)
    {
        _rank = rank;
        _side = side;
        _deployY = deployY;
        Pattern = ShootPattern.None;
        Move = MovePattern.Descend;
        var stats = rank switch
        {
            Rank.Husk => (95, 700, 14, "undead", 40, 96, 3.0, new BulletColor(170, 90, 130)),
            Rank.Guard => (260, 1800, 20, "skeleton", 92, 100, .7, SkeletonPurple),
            Rank.Miner => (150, 1200, 16, "caster", 84, 105, .8, new BulletColor(90, 160, 130)),
            Rank.Wisp => (70, 400, 13, "soul", 80, 150, .9, new BulletColor(110, 60, 160)),
            Rank.Colossus => (1200, 6000, 30, "The_Diamond_Giant", 120, 72, 1.1, new BulletColor(110, 70, 150)),
            _ => (420, 3000, 22, "skeleton_lord", 108, 6, 7.0, SkeletonPurple),
        };
        (Hp, Score, Size, string sprite, SpriteHeight, ShootInterval, MoveSpeed, Color) = stats;
        MaxHp = Hp;
        SpriteSetName = $"stage6/{sprite}";
        SpritePaths = [Art + sprite + ".png"];
        BulletColor = Color;
        DeathClearAllOwned = rank == Rank.Guard;
        if (rank == Rank.Wisp)
        {
            Move = MovePattern.Sin;
            SinDriftSpeed = .9;
        }

        if (rank is Rank.Colossus or Rank.Lord)
        {
            EntryDone = true;
            return;
        }
        if (y >= 0)
            return;
        (double target, double fast, double slow) = rank switch
        {
            Rank.Husk => (94, 6.6, .70),
            Rank.Guard => (128, 4.6, .34),
            Rank.Miner => (140, 4.7, .36),
            _ => (146, 5.2, .34),
        };
        ConfigureTopDescent(target, fast, slow);
    }

    protected override void MoveCore()
    {
        switch (_rank)
        {
            case Rank.Colossus:
                if (Y < _deployY)
                    Y = Math.Min(_deployY, Y + MoveSpeed);
                else
                    X += Math.Sin(Age * .012) * .35;
                break;
            case Rank.Lord:
                double anchor = _side < 0 ? 150 : AreaWidth - 150;
                if (!_inPosition)
                {
                    X -= _side * MoveSpeed;
                    if ((X - anchor) * _side <= 0)
                    {
                        X = anchor;
                        _inPosition = true;
                        ShootTimer = 6;
                    }
                }
                else
                    Y += Math.Sin(Age * .035) * .45;
                break;
            default:
                base.MoveCore();
                break;
        }
    }

    public override bool CanShoot() =>
        (_rank != Rank.Lord || _inPosition) && (_rank != Rank.Colossus || Y >= _deployY) && base.CanShoot();

    public override void Shoot(BulletManager manager, double playerX, double playerY)
    {
        int volley = _volleys++;
        double aim = Math.Atan2(playerY - Y, playerX - X);
        void Fire(double angle, double speed, BulletKind kind, double radius = 2.5)
        {
            var bullet = BulletEntity.CreateAngle(X, Y, angle, speed, kind, radius, BulletColor);
            if (DeathClearAllOwned)
                bullet.OwnerId = Id;
            manager.AddEnemyBullet(bullet);
        }
        void Ring(int count, double angle, double speed, BulletKind kind, double radius = 2.5)
        {
            for (int i = 0; i < count; i++)
                Fire(angle + Math.Tau * i / count, speed, kind, radius);
        }

        switch (_rank)
        {
            case Rank.Husk:
                Fire(aim, 2.6, BulletKind.Circle);
                break;
            case Rank.Guard:
                if (volley % 2 == 0)
                    Ring(14, Age * .012, 1.6, BulletKind.Circle);
                else
                    for (int i = -1; i <= 1; i++)
                        Fire(aim + i * .18, 2.5, BulletKind.Rice);
                break;
            case Rank.Miner:
                for (int i = -2; i <= 2; i++)
                    Fire(aim + i * .14, 2.2, BulletKind.Rice);
                if (volley % 2 == 1)
                    Fire(Math.PI / 2, 1.1, BulletKind.Big, 5);
                break;
            case Rank.Wisp:
                Fire(aim, 2.1, BulletKind.Circle);
                break;
            case Rank.Colossus:
                if (volley % 2 == 0)
                    Ring(16, Age * .008, 1.5, BulletKind.Circle);
                else
                {
                    Fire(aim, 1.9, BulletKind.Big, 6);
                    Ring(8, Age * .012, 1.2, BulletKind.Rice);
                }
                break;
            case Rank.Lord:
                Ring(5, -_side * volley * 1.10, 4.2, BulletKind.Scale, 5);
                break;
        }
    }
}

internal sealed class KaemanWatchSkull : EnemyEntity
{
    internal const string Sprite = "backgrounds/stage6/Wither_Skull.png";

    public KaemanWatchSkull(double x) : base(x, -110)
    {
        Hp = MaxHp = 620;
        Defense = 2.2;
        Score = 6500;
        Size = 26;
        Color = BulletColor = new(192, 72, 248);
        SpriteSetName = Sprite;
        SpritePaths = [Sprite];
        SpriteHeight = 118;
        EntryDone = true;
        DeathCancelMode = EnemyDeathCancelMode.OwnedBullets;
        PowerDropCount = 6;
    }
}

/// <summary>
/// 六面道中脚本化敌机基类：统一实现 Enter -> Active -> Retreat 三段生命周期、
/// HoldFormation（Final Defense 死守阵型）、安全区开火、连续弹串推进与战术消弹归属。
/// </summary>
public abstract class Stage6ScriptedEnemy : EnemyEntity
{
    private const double FireMinX = 18.0;
    private const double FireMaxX = AreaWidth - 18.0;
    private const double FireMinY = 14.0;
    private const double FireMaxY = 420.0;

    internal static readonly BulletColor WitherViolet = new(192, 72, 248);
    internal static readonly BulletColor WitherCrimson = new(240, 48, 60);
    internal static readonly BulletColor WitherCyan = new(46, 224, 240);
    internal static readonly BulletColor WitherGold = new(248, 200, 48);
    internal static readonly BulletColor WitherEmber = new(255, 128, 44);

    public Stage6Phase BehaviorPhase { get; protected set; } = Stage6Phase.Enter;
    public int MaxShots;
    public bool HoldFormation;

    protected int ActiveTimer;
    protected bool ManualRetreat;
    protected double RetreatVx;
    protected double RetreatVy = -0.25;
    protected int ShotSerial;
    internal readonly List<Stage6Danmaku.BulletTrain> ActiveTrains = new();

    protected Stage6ScriptedEnemy(double x, double y, int seed = 0) : base(x, y)
    {
        _ = seed;
        EntryDone = true;
        EntryTimer = 0;
        Pattern = ShootPattern.None;
        Move = MovePattern.Static;
        DeathCancelMode = EnemyDeathCancelMode.None;
    }

    protected bool IsInsideFireBounds() =>
        X is >= FireMinX and <= FireMaxX && Y is >= FireMinY and <= FireMaxY;

    protected virtual bool UsesTimelineTrack => false;

    public override void Update(double dt, double playerX, double playerY)
    {
        Age++;
        StepBehavior();

        if (BehaviorPhase == Stage6Phase.Retreat &&
            (X < -64.0 || X > AreaWidth + 64.0 || Y < -72.0 || Y > AreaHeight + 48.0))
        {
            ActiveTrains.Clear();
            Alive = false;
            return;
        }

        if (BehaviorPhase == Stage6Phase.Active)
        {
            if (ShootTimer > 0)
                ShootTimer--;
            if (!HoldFormation && !UsesTimelineTrack)
            {
                if (ActiveTimer > 0)
                    ActiveTimer--;
                if (ActiveTimer <= 0)
                    BeginRetreat();
            }
        }
    }

    protected abstract void StepBehavior();

    protected virtual void BeginRetreat()
    {
        if (BehaviorPhase == Stage6Phase.Retreat)
            return;
        BehaviorPhase = Stage6Phase.Retreat;
        ManualRetreat = true;
    }

    public override void TriggerRetreat()
    {
        ActiveTrains.Clear();
        if (BehaviorPhase == Stage6Phase.Retreat)
        {
            ManualRetreat = true;
            return;
        }

        Vx = X < AreaWidth / 2.0 ? -1.8 : 1.8;
        Vy = -4.0;
        RetreatVx = X < AreaWidth / 2.0 ? -0.06 : 0.06;
        RetreatVy = -0.20;
        BeginRetreat();
    }

    public override bool CanShoot()
    {
        if (!Alive)
        {
            ActiveTrains.Clear();
            return false;
        }
        return ActiveTrains.Count > 0 ||
            (BehaviorPhase == Stage6Phase.Active
             && (MaxShots <= 0 || ShotSerial < MaxShots)
             && IsInsideFireBounds()
             && ShootTimer <= 0);
    }

    public sealed override void Shoot(BulletManager manager, double playerX, double playerY)
    {
        if (ActiveTrains.Count > 0)
            Stage6Danmaku.TickTrains(ActiveTrains, manager);

        if (BehaviorPhase == Stage6Phase.Active
            && (MaxShots <= 0 || ShotSerial < MaxShots)
            && IsInsideFireBounds()
            && ShootTimer <= 0)
        {
            ShootTimer = ShootInterval;
            int shot = ShotSerial++;
            OnShoot(manager, playerX, playerY, shot);
        }
    }

    protected abstract void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex);

    protected int OwnedIdOrNone =>
        DeathCancelMode is EnemyDeathCancelMode.OwnedBullets or EnemyDeathCancelMode.OwnedAndRadius ? Id : -1;

    protected static double EaseOutCubic(double t)
    {
        double inv = 1.0 - Math.Clamp(t, 0.0, 1.0);
        return 1.0 - inv * inv * inv;
    }

    protected static double Lerp(double a, double b, double t) => a + (b - a) * t;
}

/// <summary>
/// 凋零先锋（六面轨迹绘弹杂兵，HP 58 / Def 2.0），击破不自动消弹（None），掉落 1 枚 Power。
/// 彻底移除扇形自机狙：
///   · RibbonCascade：大弧掠过时连续洒下固定斜角丝带，织出垂落绸幕；
///   · ParallelCrimsonRank：平飞排布 5 刃平行绯红刀列，停驻后严格平行齐推；
///   · SingleStreamNeedle：单粒星青细针引导线。
/// </summary>
public sealed class WitherVanguard : Stage6ScriptedEnemy
{
    private const int SweepFrames = 112;

    private readonly VanguardTrack _track;
    private readonly VanguardShot _shot;
    private readonly bool _fromLeft;
    private readonly bool _violet;
    private readonly double _startX;
    private readonly double _startY;
    private readonly double _anchorY;
    private readonly int _enterFrames;

    public VanguardTrack Track => _track;
    public VanguardShot ShotMode => _shot;

    public WitherVanguard(double x, double y, VanguardTrack track,
                          VanguardShot shot = VanguardShot.RibbonCascade,
                          double anchorY = 118.0, int stayFrames = 48,
                          int initialShootDelay = 16, int maxShots = 0,
                          bool violet = false, int seed = 0)
        : base(x, y, seed)
    {
        _track = track;
        _shot = shot;
        _violet = violet;
        _fromLeft = x < AreaWidth / 2.0;
        _startX = x;
        _startY = y;
        _anchorY = anchorY;
        _enterFrames = track == VanguardTrack.HorizontalGlide ? 8 : 22;

        Hp = MaxHp = 58.0;
        Defense = 2.0;
        Score = 900.0;
        Size = 14.0;
        Color = shot == VanguardShot.ParallelCrimsonRank ? EnemyColors.Red
            : violet ? EnemyColors.Purple
            : EnemyColors.Blue;
        BulletColor = shot == VanguardShot.ParallelCrimsonRank ? WitherCrimson
            : violet ? WitherViolet
            : WitherCyan;
        SpriteSetName = "stage6/undead";
        SpriteHeight = 40.0;
        DeathCancelMode = EnemyDeathCancelMode.None;
        PowerDropCount = 1;
        MaxShots = maxShots > 0 ? maxShots : shot == VanguardShot.RibbonCascade ? 4 : 1;

        ActiveTimer = Math.Max(20, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = shot == VanguardShot.RibbonCascade ? 8 : 30;
        RetreatVx = (_fromLeft ? -1.0 : 1.0) * 0.12;
        RetreatVy = -0.26;
    }

    protected override bool UsesTimelineTrack => _track == VanguardTrack.ArcSweep && !ManualRetreat;

    protected override void StepBehavior()
    {
        if (ManualRetreat)
        {
            Vx += RetreatVx;
            Vy += RetreatVy;
            X += Vx;
            Y += Vy;
            return;
        }

        switch (_track)
        {
            case VanguardTrack.ArcSweep:
            {
                double u = Age / (double)SweepFrames;
                double endX = _fromLeft ? AreaWidth + 56.0 : -56.0;
                X = Lerp(_startX, endX, u);
                Y = _startY + Math.Sin(Math.Min(1.0, u) * Math.PI) * 96.0 - Math.Pow(u, 3.0) * (_startY + 72.0);
                BehaviorPhase = u < 0.12 ? Stage6Phase.Enter
                    : u <= 0.78 ? Stage6Phase.Active
                    : Stage6Phase.Retreat;
                break;
            }
            case VanguardTrack.HorizontalGlide:
            {
                double dir = _fromLeft ? 1.0 : -1.0;
                X += dir * 4.4;
                Y = _anchorY + Math.Sin(Age * 0.06) * 6.0;
                if (BehaviorPhase == Stage6Phase.Enter && Age >= _enterFrames)
                    BehaviorPhase = Stage6Phase.Active;
                break;
            }
            case VanguardTrack.DiveAndUturn:
            {
                if (BehaviorPhase == Stage6Phase.Enter)
                {
                    double t = EaseOutCubic(Age / (double)_enterFrames);
                    Y = Lerp(_startY, _anchorY, t);
                    if (Age >= _enterFrames)
                    {
                        Y = _anchorY;
                        BehaviorPhase = Stage6Phase.Active;
                    }
                }
                else if (BehaviorPhase == Stage6Phase.Active)
                {
                    Y += Math.Sin(Age * 0.10) * 0.28;
                }
                break;
            }
        }
    }

    protected override void BeginRetreat()
    {
        if (BehaviorPhase == Stage6Phase.Retreat)
            return;
        base.BeginRetreat();
        Vx = _track == VanguardTrack.HorizontalGlide ? (_fromLeft ? 1.0 : -1.0) * 4.2 : 0.0;
        Vy = -0.65;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        const double down = Math.PI / 2.0;
        switch (_shot)
        {
            case VanguardShot.RibbonCascade:
            {
                double angle = down + (_fromLeft ? 0.24 : -0.24);
                BulletKind kind = _violet ? BulletKind.Scale : BulletKind.Rice;
                double radius = _violet ? 2.3 : 2.2;
                BulletEntity b = BulletEntity.CreateAngle(X, Y, angle, 3.65, kind, radius, BulletColor, 540);
                b.Brake = 0.04;
                b.BrakeFloor = 2.45;
                manager.AddEnemyBullet(b);
                break;
            }
            case VanguardShot.ParallelCrimsonRank:
            {
                double angle = down + (_fromLeft ? 0.16 : -0.16);
                Stage6Danmaku.EmitParallelRank(
                    manager, X, Y, count: 5, spacingX: 20.0, angle: angle,
                    holdFrames: 12, initSpeed: 1.0, accel: 0.055, maxSpeed: 4.35,
                    BulletKind.Knife, 2.2, WitherCrimson, lifetime: 540);
                break;
            }
            case VanguardShot.SingleStreamNeedle:
            {
                double aim = Math.Atan2(playerY - Y, playerX - X);
                manager.AddEnemyBullet(BulletEntity.CreateAngle(X, Y, aim, 4.65, BulletKind.Arrow, 2.2, WitherCyan, 520));
                break;
            }
        }
    }
}

/// <summary>
/// 凋零幽魂（六面几何多边形精英，HP 180 / Def 2.3），击破清除归属全弹（OwnedBullets），掉落 3 枚 Power。
///   · GoldHexagramChoir：严格直边金色六芒星（双正三角错 60° 叠合，g02_00 + Rice）；
///   · CyanDiamondPulse：严格直边星青八芒菱星（交替旋转 45°）。
/// </summary>
public sealed class WitherSoul : Stage6ScriptedEnemy
{
    private const int EnterFrames = 32;

    private readonly WitherSoulShot _shot;
    private readonly double _startY;
    private readonly double _anchorY;

    public WitherSoulShot ShotMode => _shot;

    public WitherSoul(double x, double y, WitherSoulShot shot = WitherSoulShot.GoldHexagramChoir,
                      double anchorY = 120.0, int stayFrames = 185, int initialShootDelay = 16)
        : base(x, y)
    {
        _shot = shot;
        _startY = y;
        _anchorY = anchorY;

        Hp = MaxHp = 180.0;
        Defense = 2.3;
        Score = 2400.0;
        Size = 16.0;
        Color = shot == WitherSoulShot.GoldHexagramChoir ? EnemyColors.Orange : EnemyColors.Teal;
        BulletColor = shot == WitherSoulShot.GoldHexagramChoir ? WitherGold : WitherCyan;
        SpriteSetName = "stage6/soul";
        SpriteHeight = 78.0;
        AnimSpeed = 20;

        DeathCancelMode = EnemyDeathCancelMode.OwnedBullets;
        PowerDropCount = 3;

        ActiveTimer = Math.Max(60, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = shot == WitherSoulShot.GoldHexagramChoir ? 66 : 54;
        RetreatVx = 0.0;
        RetreatVy = -0.25;
    }

    protected override void StepBehavior()
    {
        if (ManualRetreat || BehaviorPhase == Stage6Phase.Retreat)
        {
            Vx += RetreatVx;
            Vy += RetreatVy;
            X += Vx;
            Y += Vy;
            return;
        }

        if (BehaviorPhase == Stage6Phase.Enter)
        {
            double t = EaseOutCubic(Age / (double)EnterFrames);
            Y = Lerp(_startY, _anchorY, t);
            if (Age >= EnterFrames)
            {
                Y = _anchorY;
                BehaviorPhase = Stage6Phase.Active;
            }
            return;
        }

        Y += Math.Sin(Age * 0.05) * 0.28;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        int owner = OwnedIdOrNone;
        if (_shot == WitherSoulShot.GoldHexagramChoir)
        {
            double rot = -Math.PI / 2.0 + shotIndex * 0.22;
            Stage6Danmaku.EmitPolygon(manager, X, Y, sides: 3, perEdge: 6,
                rotation: rot, baseSpeed: 2.15, BulletKind.Circle, 2.3, WitherGold,
                slotOverride: "g02_00", ownerId: owner);
            Stage6Danmaku.EmitPolygon(manager, X, Y, sides: 3, perEdge: 6,
                rotation: rot + Math.PI / 3.0, baseSpeed: 2.15, BulletKind.Rice, 2.2, WitherGold,
                ownerId: owner);
            return;
        }

        double diamondRot = (shotIndex % 2) * (Math.PI / 4.0) + shotIndex * 0.14;
        Stage6Danmaku.EmitPolygon(manager, X, Y, sides: 4, perEdge: 6,
            rotation: diamondRot, baseSpeed: 2.45, BulletKind.Arrow, 2.2, WitherCyan,
            ownerId: owner);
    }
}

/// <summary>
/// 凋零骨傀（六面变身几何精英）：一阶段 soul（HP 135 / Def 2.1）释放直边紫方阵，
/// 致命伤变身 skeletor（HP 270 / Def 2.6）炸开双重合紫八芒星（32 枚 g02_00），
/// 二阶段释放镜像弯曲绯红鳞翼长串，超时仍正常上撤。击破清除归属全弹，掉落 5 Power。
/// </summary>
public sealed class WitherSkeletor : Stage6ScriptedEnemy
{
    private const int EnterFrames = 34;

    private readonly double _startY;
    private readonly double _anchorY;
    private bool _transformed;
    private bool _transformBurstPending;

    public bool Transformed => _transformed;

    public WitherSkeletor(double x, double y, double anchorY = 118.0,
                          int stayFrames = 175, int initialShootDelay = 18)
        : base(x, y)
    {
        _startY = y;
        _anchorY = anchorY;

        Hp = MaxHp = 135.0;
        Defense = 2.1;
        Score = 3200.0;
        Size = 17.0;
        Color = EnemyColors.Purple;
        BulletColor = WitherViolet;
        SpriteSetName = "stage6/soul";
        SpriteHeight = 78.0;
        AnimSpeed = 20;

        DeathCancelMode = EnemyDeathCancelMode.OwnedBullets;
        PowerDropCount = 5;

        ActiveTimer = Math.Max(78, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = 50;
        RetreatVx = 0.0;
        RetreatVy = -0.24;
    }

    public override bool TakeDamage(double amount, DamageSource source = DamageSource.Main)
    {
        if (_transformed)
            return base.TakeDamage(amount, source);

        Hp -= amount / Defense;
        if (Hp <= 0.0)
        {
            _transformed = true;
            _transformBurstPending = true;
            Hp = MaxHp = 270.0;
            Defense = 2.6;
            SpriteSetName = "stage6/skeletor";
            SpriteHeight = 94.0;
            HitboxHalfWidth = HitboxHalfHeight = -1;
            if (BehaviorPhase != Stage6Phase.Retreat)
                ActiveTimer = Math.Clamp(ActiveTimer, 78, 148);
            ShootTimer = 0;
            ShootInterval = 44;
        }
        return false;
    }

    public override bool CanShoot() =>
        Alive
        && (ActiveTrains.Count > 0 || (BehaviorPhase == Stage6Phase.Active && IsInsideFireBounds() && (_transformBurstPending || ShootTimer <= 0)));

    protected override void StepBehavior()
    {
        if (ManualRetreat || BehaviorPhase == Stage6Phase.Retreat)
        {
            Vx += RetreatVx;
            Vy += RetreatVy;
            X += Vx;
            Y += Vy;
            return;
        }

        if (BehaviorPhase == Stage6Phase.Enter)
        {
            double t = EaseOutCubic(Age / (double)EnterFrames);
            Y = Lerp(_startY, _anchorY, t);
            if (Age >= EnterFrames)
            {
                Y = _anchorY;
                BehaviorPhase = Stage6Phase.Active;
            }
            return;
        }

        Y += Math.Sin(Age * 0.05) * 0.25;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        int owner = OwnedIdOrNone;
        if (_transformBurstPending)
        {
            _transformBurstPending = false;
            Stage6Danmaku.EmitPolygon(manager, X, Y, sides: 4, perEdge: 4,
                rotation: 0.0, baseSpeed: 1.90, BulletKind.Circle, 2.3, WitherViolet,
                slotOverride: "g02_00", ownerId: owner);
            Stage6Danmaku.EmitPolygon(manager, X, Y, sides: 4, perEdge: 4,
                rotation: Math.PI / 4.0, baseSpeed: 2.55, BulletKind.Circle, 2.3, WitherViolet,
                slotOverride: "g02_00", ownerId: owner);
            ShootTimer = 24;
            return;
        }

        if (!_transformed)
        {
            Stage6Danmaku.EmitPolygon(manager, X, Y, sides: 4, perEdge: 5,
                rotation: shotIndex * 0.28, baseSpeed: 2.20, BulletKind.Circle, 2.3, WitherViolet,
                slotOverride: "g02_00", ownerId: owner);
            return;
        }

        const double down = Math.PI / 2.0;
        for (int side = -1; side <= 1; side += 2)
        {
            ActiveTrains.Add(new Stage6Danmaku.BulletTrain
            {
                OriginX = X,
                OriginY = Y,
                Angle = down + side * 0.34,
                Speed = 3.55,
                SpeedStep = -0.10,
                TurnRate = -side * 0.006,
                TurnFrames = 36,
                Kind = BulletKind.Scale,
                Radius = 2.3,
                Color = WitherCrimson,
                OwnerId = owner,
                Interval = 3,
                Total = 4,
                Remaining = 4,
                Lifetime = 560,
            });
        }
    }
}

/// <summary>
/// 凋零术士（六面建筑拱门精英，HP 240 / Def 2.4），击破清除归属全弹（OwnedBullets），掉落 4 枚 Power。
///   · WallEchoRibbon：连续 7 枚壁面反弹金色米弹丝带，织出金色哥特拱门；
///   · ParallelGoldWing：严格镜像对称的 10 刃金色平行刀翼。
/// </summary>
public sealed class WitherCaster : Stage6ScriptedEnemy
{
    private const int EnterFrames = 34;

    private readonly WitherCasterShot _shot;
    private readonly double _startY;
    private readonly double _anchorY;
    private readonly int _trainCount;

    public WitherCasterShot ShotMode => _shot;

    public WitherCaster(double x, double y, WitherCasterShot shot = WitherCasterShot.WallEchoRibbon,
                        double anchorY = 120.0, int stayFrames = 185, int initialShootDelay = 16,
                        int trainCount = 7, bool holdFormation = false)
        : base(x, y)
    {
        _shot = shot;
        _startY = y;
        _anchorY = anchorY;
        _trainCount = Math.Max(3, trainCount);
        HoldFormation = holdFormation;

        Hp = MaxHp = 240.0;
        Defense = 2.4;
        Score = 2800.0;
        Size = 16.0;
        Color = EnemyColors.Orange;
        BulletColor = WitherGold;
        SpriteSetName = "stage6/caster";
        SpriteHeight = 86.0;
        AnimSpeed = 18;

        DeathCancelMode = EnemyDeathCancelMode.OwnedBullets;
        PowerDropCount = 4;

        ActiveTimer = Math.Max(60, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = shot == WitherCasterShot.WallEchoRibbon ? 58 : 66;
        RetreatVx = 0.0;
        RetreatVy = -0.24;
    }

    protected override void StepBehavior()
    {
        if (ManualRetreat || BehaviorPhase == Stage6Phase.Retreat)
        {
            Vx += RetreatVx;
            Vy += RetreatVy;
            X += Vx;
            Y += Vy;
            return;
        }

        if (BehaviorPhase == Stage6Phase.Enter)
        {
            double t = EaseOutCubic(Age / (double)EnterFrames);
            Y = Lerp(_startY, _anchorY, t);
            if (Age >= EnterFrames)
            {
                Y = _anchorY;
                BehaviorPhase = Stage6Phase.Active;
            }
            return;
        }

        Y += Math.Sin(Age * 0.05) * 0.25;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        if (_shot == WitherCasterShot.WallEchoRibbon)
        {
            if (Math.Abs(X - AreaWidth / 2.0) < 24.0)
            {
                QueueWallTrain(Math.PI - 0.56);
                QueueWallTrain(0.56);
                return;
            }

            QueueWallTrain(X < AreaWidth / 2.0 ? Math.PI - 0.56 : 0.56);
            return;
        }

        const double down = Math.PI / 2.0;
        Stage6Danmaku.EmitParallelRank(
            manager, X - 68.0, Y + 16.0, count: 5, spacingX: 20.0,
            angle: down + 0.14, holdFrames: 14, initSpeed: 1.0, accel: 0.058, maxSpeed: 4.45,
            BulletKind.Knife, 2.2, WitherGold, ownerId: OwnedIdOrNone, archDrop: 2.5);
        Stage6Danmaku.EmitParallelRank(
            manager, X + 68.0, Y + 16.0, count: 5, spacingX: 20.0,
            angle: down - 0.14, holdFrames: 14, initSpeed: 1.0, accel: 0.058, maxSpeed: 4.45,
            BulletKind.Knife, 2.2, WitherGold, ownerId: OwnedIdOrNone, archDrop: 2.5);
    }

    private void QueueWallTrain(double angle)
    {
        ActiveTrains.Add(new Stage6Danmaku.BulletTrain
        {
            OriginX = X,
            OriginY = Y,
            Angle = angle,
            Speed = 3.55,
            SpeedStep = -0.15,
            Kind = BulletKind.Rice,
            Radius = 2.2,
            Color = WitherGold,
            OwnerId = OwnedIdOrNone,
            Interval = 3,
            Total = _trainCount,
            Remaining = _trainCount,
            BounceLeft = 1,
            BounceSpeedScale = 0.94,
            Lifetime = 580,
        });
    }
}

/// <summary>
/// 凋零卫兵（六面星盘重卫，HP 280 / Def 2.5），击破清除归属全弹（OwnedBullets），掉落 5 枚 Power。
/// 每 8 帧连续旋转吐出 3 臂金色星流（Big / star0），在空中绘出双翼天球星盘。
/// </summary>
public sealed class WitherGuard : Stage6ScriptedEnemy
{
    private const int EnterFrames = 34;

    private readonly double _startY;
    private readonly double _anchorY;

    public WitherGuard(double x, double y, double anchorY = 114.0,
                       int stayFrames = 190, int initialShootDelay = 18)
        : base(x, y)
    {
        _startY = y;
        _anchorY = anchorY;

        Hp = MaxHp = 280.0;
        Defense = 2.5;
        Score = 3000.0;
        Size = 20.0;
        Color = EnemyColors.Orange;
        BulletColor = WitherGold;
        SpriteSetName = "stage6/skeleton";
        SpriteHeight = 94.0;
        AnimSpeed = 24;

        DeathCancelMode = EnemyDeathCancelMode.OwnedBullets;
        PowerDropCount = 5;

        ActiveTimer = Math.Max(60, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = 8;
        RetreatVx = 0.0;
        RetreatVy = -0.22;
    }

    protected override void StepBehavior()
    {
        if (ManualRetreat || BehaviorPhase == Stage6Phase.Retreat)
        {
            Vx += RetreatVx;
            Vy += RetreatVy;
            X += Vx;
            Y += Vy;
            return;
        }

        if (BehaviorPhase == Stage6Phase.Enter)
        {
            double t = EaseOutCubic(Age / (double)EnterFrames);
            Y = Lerp(_startY, _anchorY, t);
            if (Age >= EnterFrames)
            {
                Y = _anchorY;
                BehaviorPhase = Stage6Phase.Active;
            }
            return;
        }

        Y += Math.Sin(Age * 0.04) * 0.24;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        double dir = (shotIndex / 12) % 2 == 0 ? 1.0 : -1.0;
        double baseAngle = shotIndex * 0.13 * dir;
        int owner = OwnedIdOrNone;
        for (int i = 0; i < 3; i++)
        {
            BulletEntity star = BulletEntity.CreateAngle(X, Y, baseAngle + i * Math.Tau / 3.0,
                2.95, BulletKind.Big, 3.8, WitherGold, 560);
            star.SlotOverride = "star0";
            star.OwnerId = owner;
            star.Brake = 0.024;
            star.BrakeFloor = 1.95;
            star.TurnRate = dir * 0.0052;
            star.TurnFrames = 38;
            manager.AddEnemyBullet(star);
        }
    }
}

/// <summary>
/// 凋零领主（六面翼带统领，HP 480/560 / Def 2.6），击破清除归属全弹（OwnedBullets），掉落 5 枚 Power。
/// 每拍释放 3 条连续 6 枚镜像弯曲紫鳞羽翼（BulletTrain），正反拱度交替交织出大教堂穹顶。
/// </summary>
public sealed class WitherLordSovereign : Stage6ScriptedEnemy
{
    private const int EnterFrames = 34;

    private readonly int _side;
    private readonly double _startX;
    private readonly double _anchorX;

    public WitherLordSovereign(int side, double y = 116.0, double? anchorX = null,
                               int stayFrames = 220, double hp = 480.0,
                               int initialShootDelay = 16, int shootInterval = 46,
                               bool holdFormation = false)
        : base(side < 0 ? -46.0 : AreaWidth + 46.0, y)
    {
        _side = side < 0 ? -1 : 1;
        _startX = X;
        _anchorX = anchorX ?? (_side < 0 ? 132.0 : AreaWidth - 132.0);
        HoldFormation = holdFormation;

        Hp = MaxHp = hp;
        Defense = 2.6;
        Score = 4500.0;
        Size = 22.0;
        Color = EnemyColors.Purple;
        BulletColor = WitherViolet;
        SpriteSetName = "stage6/skeleton_lord";
        SpriteHeight = 108.0;
        AnimSpeed = 24;

        DeathClearAllOwned = true;
        DeathCancelMode = EnemyDeathCancelMode.OwnedBullets;
        PowerDropCount = 5;

        ActiveTimer = Math.Max(72, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = Math.Max(24, shootInterval);
        RetreatVx = _side * 0.22;
        RetreatVy = -0.05;
    }

    protected override void StepBehavior()
    {
        if (ManualRetreat || BehaviorPhase == Stage6Phase.Retreat)
        {
            Vx += RetreatVx;
            Vy += RetreatVy;
            X += Vx;
            Y += Vy;
            return;
        }

        if (BehaviorPhase == Stage6Phase.Enter)
        {
            double t = EaseOutCubic(Age / (double)EnterFrames);
            X = Lerp(_startX, _anchorX, t);
            if (Age >= EnterFrames)
            {
                X = _anchorX;
                BehaviorPhase = Stage6Phase.Active;
            }
            return;
        }

        Y += Math.Sin(Age * 0.04) * 0.35;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        const double down = Math.PI / 2.0;
        double archDir = (shotIndex % 2 == 0 ? 1.0 : -1.0) * -_side;
        double[] offsets = [0.24, 0.56, 0.88];
        int owner = OwnedIdOrNone;

        for (int i = 0; i < offsets.Length; i++)
        {
            ActiveTrains.Add(new Stage6Danmaku.BulletTrain
            {
                OriginX = X,
                OriginY = Y,
                Angle = down - _side * offsets[i],
                Speed = 3.35,
                SpeedStep = -0.08,
                TurnRate = archDir * 0.0068,
                TurnFrames = 44,
                Kind = BulletKind.Scale,
                Radius = 2.3,
                Color = WitherViolet,
                OwnerId = owner,
                Interval = 3,
                Total = 6,
                Remaining = 6,
                Lifetime = 560,
            });
        }
    }
}

/// <summary>
/// 凋零巨像（六面织网核心，HP 760/1450），击破清除归属全弹并附带 210px 清弹（OwnedAndRadius），掉落 8 枚 Power。
///   · StarSanctum：连续双色藤蔓织网（紫鳞/绯米交替 4 臂）+ 静默拍绽放直边五边形（g02_00）；
///   · ThroneGatekeeper：Final Defense 镇守中枢，交替释放 6 臂紫米螺旋长串与直边金色六芒星（star0）。
/// </summary>
public sealed class WitherColossus : Stage6ScriptedEnemy
{
    private const int EnterFrames = 44;

    private readonly ColossusMode _mode;
    private readonly double _startY;
    private readonly double _anchorY;

    public ColossusMode Mode => _mode;

    public WitherColossus(double x, double y, ColossusMode mode = ColossusMode.StarSanctum,
                          double anchorY = 112.0, int stayFrames = 330, double? hp = null,
                          int initialShootDelay = 18, bool holdFormation = false)
        : base(x, y)
    {
        _mode = mode;
        _startY = y;
        _anchorY = anchorY;
        HoldFormation = holdFormation || mode == ColossusMode.ThroneGatekeeper;

        Hp = MaxHp = hp ?? (mode == ColossusMode.ThroneGatekeeper ? 1450.0 : 760.0);
        Defense = mode == ColossusMode.ThroneGatekeeper ? 3.0 : 2.8;
        Score = 8000.0;
        Size = 30.0;
        Color = EnemyColors.Purple;
        BulletColor = WitherViolet;
        SpriteSetName = "stage6/The_Diamond_Giant";
        SpriteHeight = 122.0;
        AnimSpeed = 28;

        DeathClearAllOwned = true;
        DeathCancelMode = EnemyDeathCancelMode.OwnedAndRadius;
        DeathCancelRadius = 210.0;
        PowerDropCount = 8;

        ActiveTimer = Math.Max(90, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = mode == ColossusMode.ThroneGatekeeper ? 52 : 4;
        RetreatVx = 0.0;
        RetreatVy = -0.18;
    }

    protected override void StepBehavior()
    {
        if (ManualRetreat || BehaviorPhase == Stage6Phase.Retreat)
        {
            Vx += RetreatVx;
            Vy += RetreatVy;
            X += Vx;
            Y += Vy;
            return;
        }

        if (BehaviorPhase == Stage6Phase.Enter)
        {
            double t = EaseOutCubic(Age / (double)EnterFrames);
            Y = Lerp(_startY, _anchorY, t);
            if (Age >= EnterFrames)
            {
                Y = _anchorY;
                BehaviorPhase = Stage6Phase.Active;
            }
            return;
        }

        X += Math.Sin(Age * 0.015) * 0.35;
        Y += Math.Sin(Age * 0.03) * 0.20;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        int owner = OwnedIdOrNone;
        if (_mode == ColossusMode.StarSanctum)
        {
            int cycleBeat = shotIndex % 21; // 21 × 4f = 84f 乐句
            if (cycleBeat < 15)
            {
                bool violet = cycleBeat % 2 == 0;
                double dir = violet ? 1.0 : -1.0;
                double spin = shotIndex * 0.12 * dir;
                BulletKind kind = violet ? BulletKind.Scale : BulletKind.Rice;
                double radius = violet ? 2.3 : 2.2;
                BulletColor color = violet ? WitherViolet : WitherCrimson;
                for (int i = 0; i < 4; i++)
                {
                    BulletEntity b = BulletEntity.CreateAngle(X, Y, spin + i * Math.Tau / 4.0,
                        3.45, kind, radius, color, 540);
                    b.OwnerId = owner;
                    b.Brake = 0.028;
                    b.BrakeFloor = 2.10;
                    b.TurnRate = dir * 0.0062;
                    b.TurnFrames = 36;
                    manager.AddEnemyBullet(b);
                }
            }
            else if (cycleBeat == 16)
            {
                Stage6Danmaku.EmitPolygon(manager, X, Y, sides: 5, perEdge: 6,
                    rotation: -Math.PI / 2.0 + (shotIndex / 21) * 0.22,
                    baseSpeed: 2.15, BulletKind.Circle, 2.3, WitherViolet,
                    slotOverride: "g02_00", ownerId: owner);
            }
            return;
        }

        int step = shotIndex % 3;
        if (step <= 1)
        {
            double dir = step == 0 ? 1.0 : -1.0;
            double baseAngle = shotIndex * 0.24 * dir;
            for (int i = 0; i < 6; i++)
            {
                ActiveTrains.Add(new Stage6Danmaku.BulletTrain
                {
                    OriginX = X,
                    OriginY = Y,
                    Angle = baseAngle + i * Math.Tau / 6.0,
                    Speed = 3.45,
                    SpeedStep = -0.10,
                    TurnRate = dir * 0.0064,
                    TurnFrames = 38,
                    Kind = BulletKind.Rice,
                    Radius = 2.2,
                    Color = WitherViolet,
                    OwnerId = owner,
                    Interval = 3,
                    Total = 5,
                    Remaining = 5,
                    Lifetime = 560,
                });
            }
            return;
        }

        double rot = -Math.PI / 2.0 + shotIndex * 0.16;
        Stage6Danmaku.EmitPolygon(manager, X, Y, sides: 3, perEdge: 5,
            rotation: rot, baseSpeed: 2.10, BulletKind.Big, 3.8, WitherGold,
            slotOverride: "star0", ownerId: owner);
        Stage6Danmaku.EmitPolygon(manager, X, Y, sides: 3, perEdge: 5,
            rotation: rot + Math.PI / 3.0, baseSpeed: 2.10, BulletKind.Big, 3.8, WitherGold,
            slotOverride: "star0", ownerId: owner);
    }
}
