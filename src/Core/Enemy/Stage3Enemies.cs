using System;
using TouhouTransfered.Core.Bullets;

namespace TouhouTransfered.Core.Enemy;

public enum Stage3Phase
{
    Enter,
    Active,
    Retreat,
}

public enum UndeadTrack
{
    ArcSweep,
    DiveAndUturn,
    SideRibbon,
}

public enum UndeadShot
{
    ChainAimedPair,
    Aimed5Way,
    GraveRain,
}

public enum LancerShot
{
    SingleKnifeChain,
    TwinArcCurtain,
}

public enum TombSpiritShot
{
    OddEvenKnife56,
    SteppedBurst4,
    RingSnapDelay,
}

public enum CasterShot
{
    RitualVolley,
    WallEchoRitual,
}

public enum SkeletonPattern
{
    BoneSpiralBurst,
    CatacombHaloWarden,
}

/// <summary>
/// 第三面「地下墓穴」东方原作风格敌机基类：
/// 同构三段 ECL 生命周期（入场 → 驻留/巡航开火 → 主动加速撤离），
/// 支持单发整队弹链（MaxShots）、屏内安全区开火、确定性伪随机扰动与分层消弹。
/// </summary>
public abstract class Stage3ScriptedEnemy : EnemyEntity
{
    private const double FireMinX = 18.0;
    private const double FireMaxX = AreaWidth - 18.0;
    private const double FireMinY = 14.0;
    private const double FireMaxY = 420.0;

    public Stage3Phase BehaviorPhase { get; protected set; } = Stage3Phase.Enter;

    /// <summary>最大开火轮数（0 = 不限；1 = 单发整队弹链）。</summary>
    public int MaxShots;

    protected int ActiveTimer;
    protected bool ManualRetreat;
    protected double RetreatVx;
    protected double RetreatVy = -0.24;
    protected int ShotSerial;
    private readonly uint _seed;

    protected Stage3ScriptedEnemy(double x, double y, int seed = 0) : base(x, y)
    {
        _seed = unchecked((uint)(seed * 747796405 + (int)Math.Round(x * 17.0) * 289133645));
        EntryDone = true;
        EntryTimer = 0;
        Pattern = ShootPattern.None;
        Move = MovePattern.Static;
        DeathCancelMode = EnemyDeathCancelMode.None;
    }

    public override void Update(double dt, double playerX, double playerY)
    {
        Age++;
        StepBehavior();

        if (BehaviorPhase == Stage3Phase.Retreat &&
            (X < -64.0 || X > AreaWidth + 64.0 || Y < -64.0 || Y > AreaHeight + 64.0))
        {
            Alive = false;
            return;
        }

        if (BehaviorPhase == Stage3Phase.Active)
        {
            if (ShootTimer > 0)
                ShootTimer--;
            if (ActiveTimer > 0)
                ActiveTimer--;
            if (ActiveTimer <= 0 && !UsesTimelineTrack)
                BeginRetreat();
        }
    }

    protected virtual bool UsesTimelineTrack => false;

    protected abstract void StepBehavior();

    protected virtual void BeginRetreat()
    {
        if (BehaviorPhase == Stage3Phase.Retreat)
            return;
        BehaviorPhase = Stage3Phase.Retreat;
        ManualRetreat = true;
    }

    public override void TriggerRetreat()
    {
        if (BehaviorPhase == Stage3Phase.Retreat)
        {
            ManualRetreat = true;
            return;
        }

        Vx = 0.0;
        Vy = Math.Min(Vy, -0.8);
        BeginRetreat();
    }

    protected bool IsInsideFireBounds() =>
        X is >= FireMinX and <= FireMaxX && Y is >= FireMinY and <= FireMaxY;

    public override bool CanShoot() =>
        Alive
        && BehaviorPhase == Stage3Phase.Active
        && (MaxShots <= 0 || ShotSerial < MaxShots)
        && IsInsideFireBounds()
        && base.CanShoot();

    public sealed override void Shoot(BulletManager manager, double playerX, double playerY)
    {
        int shot = ShotSerial++;
        OnShoot(manager, playerX, playerY, shot);
    }

    protected abstract void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex);

    protected void EmitBullet(BulletManager manager, BulletEntity bullet)
    {
        if (DeathCancelMode is EnemyDeathCancelMode.OwnedBullets or EnemyDeathCancelMode.OwnedAndRadius)
            bullet.OwnerId = Id;
        manager.AddEnemyBullet(bullet);
    }

    protected double NextUnit(int salt)
    {
        uint z = _seed ^ unchecked((uint)((ShotSerial + 1) * 1664525 + salt * 1013904223));
        z ^= z >> 16;
        z *= 0x7feb352du;
        z ^= z >> 15;
        z *= 0x846ca68bu;
        z ^= z >> 16;
        return (z & 0x00FFFFFFu) / 16777216.0;
    }

    protected static double EaseOutCubic(double t)
    {
        double inv = 1.0 - Math.Clamp(t, 0.0, 1.0);
        return 1.0 - inv * inv * inv;
    }

    protected static double Lerp(double a, double b, double t) => a + (b - a) * t;
}

/// <summary>
/// 墓穴亡灵：三面主力基础妖精潮（HP 34 / Def 1.4），
/// 支持高速双珠狙链、紧凑 5-way 奇扇与慢速墓雨散弹（单形 Circle，击破不自动消弹）。
/// </summary>
public sealed class CatacombUndead : Stage3ScriptedEnemy
{
    private static readonly BulletColor UndeadEmerald = new(48, 224, 96);
    private static readonly BulletColor UndeadCyan = new(64, 224, 240);

    private readonly UndeadTrack _track;
    private readonly UndeadShot _shot;
    private readonly bool _fromLeft;
    private readonly double _startX;
    private readonly double _startY;
    private readonly double _anchorY;
    private readonly int _enterFrames;
    private readonly int _sweepFrames;

    public UndeadTrack Track => _track;
    public UndeadShot ShotMode => _shot;

    public CatacombUndead(double x, double y, UndeadTrack track, UndeadShot shot = UndeadShot.ChainAimedPair,
                          double anchorY = 128.0, int stayFrames = 58,
                          int initialShootDelay = 16, bool cyan = false,
                          int maxShots = 0, int seed = 0)
        : base(x, y, seed)
    {
        _track = track;
        _shot = shot;
        _fromLeft = x < AreaWidth / 2.0;
        _startX = x;
        _startY = y;
        _anchorY = anchorY;
        _enterFrames = track == UndeadTrack.SideRibbon ? 11 : 24;
        _sweepFrames = 136;

        Hp = 34.0;
        MaxHp = 34.0;
        Defense = 1.4;
        Score = 600.0;
        Size = 13.0;
        Color = EnemyColors.Green;
        BulletColor = cyan ? UndeadCyan : UndeadEmerald;
        SpriteSetName = "stage3/undead";
        SpriteHeight = 36.0;
        DeathCancelMode = EnemyDeathCancelMode.None;
        PowerDropCount = 1;
        MaxShots = maxShots;

        ActiveTimer = Math.Max(20, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = track == UndeadTrack.ArcSweep ? 38 : 30;

        if (track == UndeadTrack.SideRibbon)
            RetreatVx = (_fromLeft ? 1 : -1) * 0.06;
        else if (track == UndeadTrack.DiveAndUturn)
            RetreatVx = (_fromLeft ? -1 : 1) * 0.14;
        RetreatVy = -0.25;
    }

    protected override bool UsesTimelineTrack => _track == UndeadTrack.ArcSweep && !ManualRetreat;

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
            case UndeadTrack.ArcSweep:
            {
                double u = Age / (double)_sweepFrames;
                double endX = _fromLeft ? AreaWidth + 56.0 : -56.0;
                X = Lerp(_startX, endX, u);
                Y = _startY + Math.Sin(Math.Min(1.0, u) * Math.PI) * 94.0;
                if (u < 0.14)
                    BehaviorPhase = Stage3Phase.Enter;
                else if (u <= 0.80)
                    BehaviorPhase = Stage3Phase.Active;
                else
                    BehaviorPhase = Stage3Phase.Retreat;
                break;
            }
            case UndeadTrack.DiveAndUturn:
            {
                if (BehaviorPhase == Stage3Phase.Enter)
                {
                    double t = EaseOutCubic(Age / (double)_enterFrames);
                    Y = Lerp(_startY, _anchorY, t);
                    if (Age >= _enterFrames)
                    {
                        Y = _anchorY;
                        BehaviorPhase = Stage3Phase.Active;
                    }
                }
                else if (BehaviorPhase == Stage3Phase.Active)
                {
                    Y += Math.Sin(Age * 0.10) * 0.28;
                }
                break;
            }
            case UndeadTrack.SideRibbon:
            {
                double dir = _fromLeft ? 1.0 : -1.0;
                if (BehaviorPhase == Stage3Phase.Enter)
                {
                    X += dir * 4.5;
                    Y += Math.Sin(Age * 0.07) * 0.50;
                    if (Age >= _enterFrames)
                        BehaviorPhase = Stage3Phase.Active;
                }
                else if (BehaviorPhase == Stage3Phase.Active)
                {
                    X += dir * 4.4;
                    Y += Math.Sin(Age * 0.07) * 0.50;
                }
                break;
            }
        }
    }

    protected override void BeginRetreat()
    {
        base.BeginRetreat();
        if (_track == UndeadTrack.SideRibbon)
        {
            Vx = (_fromLeft ? 1.0 : -1.0) * 4.2;
            Vy = -0.6;
        }
        else
        {
            Vx = 0.0;
            Vy = -0.6;
        }
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        double aim = Math.Atan2(playerY - Y, playerX - X);
        switch (_shot)
        {
            case UndeadShot.ChainAimedPair:
                EmitBullet(manager, BulletEntity.CreateAngle(X, Y, aim, 4.10, BulletKind.Circle, 2.3, BulletColor));
                EmitBullet(manager, BulletEntity.CreateAngle(X, Y, aim, 3.45, BulletKind.Circle, 2.3, BulletColor));
                break;
            case UndeadShot.Aimed5Way:
                for (int i = -2; i <= 2; i++)
                    EmitBullet(manager, BulletEntity.CreateAngle(X, Y, aim + i * 0.14, 3.45, BulletKind.Circle, 2.3, BulletColor));
                break;
            case UndeadShot.GraveRain:
                for (int i = 0; i < 3; i++)
                {
                    double angle = Math.PI / 2.0 + (NextUnit(i * 2) - 0.5) * 1.00;
                    double speed = 1.35 + NextUnit(i * 2 + 1) * 0.60;
                    EmitBullet(manager, BulletEntity.CreateAngle(X, Y, angle, speed, BulletKind.Circle, 2.3, BulletColor));
                }
                break;
        }
    }
}

/// <summary>
/// 幽冥飞刃亡灵：高速侧翼丝带掠空敌机（HP 44 / Def 1.5），96 帧迅速切入并反弯飞离。
///   · SingleKnifeChain：顶点单发高速 4.20 苦无狙，14 连组成犀利斜线弹流（单形 Knife）；
///   · TwinArcCurtain：顶点发一对双速固定下弯弧鳞弹（单形 Scale），用于双翼交叉潮。
/// </summary>
public sealed class CatacombLancer : Stage3ScriptedEnemy
{
    private static readonly BulletColor CrimsonKnife = new(236, 52, 62);
    private static readonly BulletColor CyanScale = new(64, 224, 240);
    private const int SweepFrames = 96;

    private readonly LancerShot _shot;
    private readonly bool _fromLeft;
    private readonly double _startX;
    private readonly double _startY;
    private readonly double _dip;

    public LancerShot ShotMode => _shot;

    public CatacombLancer(double x, double y, LancerShot shot = LancerShot.SingleKnifeChain,
                          double dip = 104.0, int initialShootDelay = 22)
        : base(x, y)
    {
        _shot = shot;
        _fromLeft = x < AreaWidth / 2.0;
        _startX = x;
        _startY = y;
        _dip = dip;

        Hp = 44.0;
        MaxHp = 44.0;
        Defense = 1.5;
        Score = 800.0;
        Size = 14.0;
        Color = EnemyColors.Red;
        BulletColor = shot == LancerShot.SingleKnifeChain ? CrimsonKnife : CyanScale;
        SpriteSetName = "stage3/undead";
        SpriteHeight = 40.0;
        DeathCancelMode = EnemyDeathCancelMode.None;
        PowerDropCount = 1;
        MaxShots = 1;

        ShootTimer = initialShootDelay;
        ShootInterval = 26;
        RetreatVx = (_fromLeft ? 1.0 : -1.0) * 0.14;
        RetreatVy = -0.28;
    }

    protected override bool UsesTimelineTrack => !ManualRetreat;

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

        double u = Age / (double)SweepFrames;
        double endX = _fromLeft ? AreaWidth + 58.0 : -58.0;
        X = Lerp(_startX, endX, u);
        Y = _startY + Math.Sin(Math.Min(1.0, u) * Math.PI) * _dip - Math.Pow(u, 3.0) * (_startY + 72.0);

        if (u < 0.12)
            BehaviorPhase = Stage3Phase.Enter;
        else if (u < 0.76)
            BehaviorPhase = Stage3Phase.Active;
        else
            BehaviorPhase = Stage3Phase.Retreat;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        if (_shot == LancerShot.SingleKnifeChain)
        {
            double aim = Math.Atan2(playerY - Y, playerX - X);
            EmitBullet(manager, BulletEntity.CreateAngle(
                X, Y, aim, 4.20, BulletKind.Knife, 2.3, CrimsonKnife, lifetime: 520));
            return;
        }

        const double down = Math.PI / 2.0;
        foreach (double speed in new[] { 1.55, 1.95 })
        {
            for (int side = -1; side <= 1; side += 2)
            {
                BulletEntity scale = BulletEntity.CreateAngle(
                    X, Y, down + side * 0.44, speed, BulletKind.Scale, 2.3, CyanScale, lifetime: 540);
                scale.TurnRate = -side * 0.006;
                scale.TurnFrames = 32;
                EmitBullet(manager, scale);
            }
        }
    }
}

/// <summary>
/// 墓穴游魂：三面中坚精英（HP 135 / Def 1.7），击破清除己方全部敌弹（OwnedBullets）。
///   · OddEvenKnife56：5/6-way 奇偶飞刀扇交替（单形 Knife）；
///   · SteppedBurst4：4 拍加速箭扇爆发 2.70 → 3.25 → 3.80 → 4.35（单形 Arrow）；
///   · RingSnapDelay：先摆形后运动的 6 箭环锁角射出（单形 Arrow，Bomb 消弹安全）。
/// </summary>
public sealed class TombSoulSpirit : Stage3ScriptedEnemy
{
    private static readonly BulletColor SoulAmethyst = new(192, 92, 248);
    private static readonly BulletColor SoulCyan = new(64, 224, 240);
    private const int EnterFrames = 34;
    private const int SnapBrakeFrames = 15;
    private const int SnapLaunchFrame = 26;

    private readonly TombSpiritShot _shot;
    private readonly double _startY;
    private readonly double _anchorY;
    private int _burstStep;
    private double _burstAim;

    public TombSpiritShot ShotMode => _shot;

    public TombSoulSpirit(double x, double y, TombSpiritShot shot = TombSpiritShot.OddEvenKnife56,
                          double anchorY = 122.0, int stayFrames = 168, int initialShootDelay = 18)
        : base(x, y)
    {
        _shot = shot;
        _startY = y;
        _anchorY = anchorY;

        Hp = 135.0;
        MaxHp = 135.0;
        Defense = 1.7;
        Score = 1900.0;
        Size = 16.0;
        Color = EnemyColors.Purple;
        BulletColor = shot == TombSpiritShot.OddEvenKnife56 ? SoulAmethyst : SoulCyan;
        SpriteSetName = "stage3/soul";
        SpriteHeight = 82.0;
        AnimSpeed = 20;

        DeathCancelMode = EnemyDeathCancelMode.OwnedBullets;
        PowerDropCount = 3;

        ActiveTimer = Math.Max(60, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = shot switch
        {
            TombSpiritShot.OddEvenKnife56 => 48,
            TombSpiritShot.SteppedBurst4 => 58,
            _ => 76,
        };
        RetreatVx = 0.0;
        RetreatVy = -0.24;
    }

    protected override void StepBehavior()
    {
        if (ManualRetreat || BehaviorPhase == Stage3Phase.Retreat)
        {
            Vx += RetreatVx;
            Vy += RetreatVy;
            X += Vx;
            Y += Vy;
            return;
        }

        if (BehaviorPhase == Stage3Phase.Enter)
        {
            double t = EaseOutCubic(Age / (double)EnterFrames);
            Y = Lerp(_startY, _anchorY, t);
            if (Age >= EnterFrames)
            {
                Y = _anchorY;
                BehaviorPhase = Stage3Phase.Active;
            }
            return;
        }

        Y += Math.Sin(Age * 0.05) * 0.28;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        double aim = Math.Atan2(playerY - Y, playerX - X);

        if (_shot == TombSpiritShot.OddEvenKnife56)
        {
            if (shotIndex % 2 == 0)
            {
                for (int idx = -2; idx <= 2; idx++)
                {
                    EmitBullet(manager, BulletEntity.CreateAngle(
                        X, Y, aim + idx * 0.15, 3.55, BulletKind.Knife, 2.2, SoulAmethyst, lifetime: 540));
                }
            }
            else
            {
                foreach (double offset in new[] { -0.35, -0.21, -0.07, 0.07, 0.21, 0.35 })
                {
                    EmitBullet(manager, BulletEntity.CreateAngle(
                        X, Y, aim + offset, 3.05, BulletKind.Knife, 2.2, SoulAmethyst, lifetime: 540));
                }
            }
            return;
        }

        if (_shot == TombSpiritShot.SteppedBurst4)
        {
            if (_burstStep == 0)
                _burstAim = aim;
            double speed = 2.70 + _burstStep * 0.55;
            for (int i = -1; i <= 1; i++)
            {
                EmitBullet(manager, BulletEntity.CreateAngle(
                    X, Y, _burstAim + i * 0.14, speed, BulletKind.Arrow, 2.2, SoulCyan, lifetime: 540));
            }
            if (_burstStep < 3)
            {
                _burstStep++;
                ShootTimer = 6;
            }
            else
            {
                _burstStep = 0;
                ShootTimer = 58;
            }
            return;
        }

        const int ringCount = 6;
        for (int i = 0; i < ringCount; i++)
        {
            double expandAngle = i * Math.Tau / ringCount + shotIndex * 0.25;
            const double expandSpeed = 1.45;
            BulletEntity arrow = BulletEntity.CreateAngle(
                X, Y, expandAngle, expandSpeed, BulletKind.Arrow, 2.2, SoulCyan, lifetime: 540);
            arrow.Brake = expandSpeed / SnapBrakeFrames;
            arrow.BrakeFloor = 0.0;
            arrow.OnUpdate = (b, px, py, _) =>
            {
                if (b.CancelTimer > 0)
                    return;
                if (b.Age == SnapBrakeFrames + 1)
                {
                    b.Vx = 0.0;
                    b.Vy = 0.0;
                    b.Brake = 0.0;
                    b.Angle = Math.Atan2(py - b.Y, px - b.X);
                }
                else if (b.Age == SnapLaunchFrame)
                {
                    double lockAim = Math.Atan2(py - b.Y, px - b.X);
                    b.SetVelocity(lockAim, 0.65);
                    b.Accel = 0.055;
                    b.MaxSpeed = 4.10;
                    b.OnUpdate = null;
                }
            };
            EmitBullet(manager, arrow);
        }
    }
}

/// <summary>
/// 墓穴唤魂者：三面专属精英（HP 190 / Def 1.8），击破清除己方全部敌弹（OwnedBullets）。
///   · RitualVolley：4 连减速柔弧 12 弹环 + 70 帧长休止（单形 Circle）；
///   · WallEchoRitual：向邻近侧墙发射 4 发速度梯度米弹纵列并单次壁面反弹（单形 Rice）。
/// </summary>
public sealed class CatacombCaster : Stage3ScriptedEnemy
{
    private static readonly BulletColor RitualCyan = new(46, 224, 240);
    private static readonly BulletColor RitualEmerald = new(48, 224, 96);
    private static readonly BulletColor EchoCrimson = new(236, 52, 62);
    private const int EnterFrames = 36;

    private readonly CasterShot _shot;
    private readonly double _startY;
    private readonly double _anchorY;
    private int _volleyStep;
    private int _volleyGroup;

    public CasterShot ShotMode => _shot;

    public CatacombCaster(double x, double y, CasterShot shot = CasterShot.RitualVolley,
                          double anchorY = 128.0, int stayFrames = 170, int initialShootDelay = 16)
        : base(x, y)
    {
        _shot = shot;
        _startY = y;
        _anchorY = anchorY;

        Hp = 190.0;
        MaxHp = 190.0;
        Defense = 1.8;
        Score = 2400.0;
        Size = 16.0;
        Color = EnemyColors.Teal;
        BulletColor = shot == CasterShot.RitualVolley ? RitualCyan : EchoCrimson;
        SpriteSetName = "stage3/caster";
        SpriteHeight = 88.0;
        AnimSpeed = 18;

        DeathCancelMode = EnemyDeathCancelMode.OwnedBullets;
        PowerDropCount = 4;

        ActiveTimer = Math.Max(60, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = shot == CasterShot.RitualVolley ? 70 : 68;
        RetreatVx = 0.0;
        RetreatVy = -0.22;
    }

    protected override void StepBehavior()
    {
        if (ManualRetreat || BehaviorPhase == Stage3Phase.Retreat)
        {
            Vx += RetreatVx;
            Vy += RetreatVy;
            X += Vx;
            Y += Vy;
            return;
        }

        if (BehaviorPhase == Stage3Phase.Enter)
        {
            double t = EaseOutCubic(Age / (double)EnterFrames);
            Y = Lerp(_startY, _anchorY, t);
            if (Age >= EnterFrames)
            {
                Y = _anchorY;
                BehaviorPhase = Stage3Phase.Active;
            }
            return;
        }

        Y += Math.Sin(Age * 0.05) * 0.25;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        if (_shot == CasterShot.RitualVolley)
        {
            const int ringCount = 12;
            int dir = _volleyGroup % 2 == 0 ? 1 : -1;
            BulletColor color = _volleyGroup % 2 == 0 ? RitualCyan : RitualEmerald;
            double offset = _volleyStep * dir * 0.14 + _volleyGroup * 0.25;
            for (int i = 0; i < ringCount; i++)
            {
                double angle = offset + i * Math.Tau / ringCount;
                BulletEntity orb = BulletEntity.CreateAngle(
                    X, Y, angle, 2.95, BulletKind.Circle, 2.4, color, lifetime: 540);
                orb.Brake = 0.032;
                orb.BrakeFloor = 1.75;
                orb.TurnRate = dir * 0.004;
                orb.TurnFrames = 26;
                EmitBullet(manager, orb);
            }

            if (_volleyStep < 3)
            {
                _volleyStep++;
                ShootTimer = 7;
            }
            else
            {
                _volleyStep = 0;
                _volleyGroup++;
                ShootTimer = 70;
            }
            return;
        }

        double[] speeds = { 2.15, 2.55, 2.95, 3.35 };
        if (Math.Abs(X - AreaWidth / 2.0) < 20.0)
        {
            FireWallColumn(manager, Math.PI - 0.56, speeds);
            FireWallColumn(manager, 0.56, speeds);
            return;
        }

        double wallAngle = X < AreaWidth / 2.0 ? Math.PI - 0.60 : 0.60;
        FireWallColumn(manager, wallAngle, speeds);
    }

    private void FireWallColumn(BulletManager manager, double angle, double[] speeds)
    {
        foreach (double speed in speeds)
        {
            BulletEntity rice = BulletEntity.CreateAngle(
                X, Y, angle, speed, BulletKind.Rice, 2.3, EchoCrimson, lifetime: 540);
            rice.BounceLeft = 1;
            rice.BounceBottom = false;
            rice.BounceMargin = 8.0;
            EmitBullet(manager, rice);
        }
    }
}

/// <summary>
/// 骸骨镇墓守卫：三面大型核心（HP 460~540 / Def 2.4），限时驻留后主动撤离，击破触发大半径清弹。
///   · BoneSpiralBurst：4 连阶梯 12 臂正反交替柔弧鳞弹爆发（单形 Scale）；
///   · CatacombHaloWarden：10 玉双环错格爆发 + 长休止（单形 Big，Act 6 错半拍部署）。
/// </summary>
public sealed class CryptSkeletonWarden : Stage3ScriptedEnemy
{
    private static readonly BulletColor BoneGold = new(248, 212, 64);
    private static readonly BulletColor CrimsonScale = new(236, 52, 62);
    private static readonly BulletColor CyanOrb = new(64, 224, 240);
    private const int EnterFrames = 40;

    private readonly SkeletonPattern _pattern;
    private readonly double _startY;
    private readonly double _anchorY;
    private double _phaseOffset;
    private int _burstStep;
    private int _burstGroup;

    public SkeletonPattern GuardPattern => _pattern;

    public CryptSkeletonWarden(double x, double y, SkeletonPattern pattern,
                               double anchorY = 124.0, int stayFrames = 340,
                               double hp = 540.0, int initialShootDelay = 18)
        : base(x, y)
    {
        _pattern = pattern;
        _startY = y;
        _anchorY = anchorY;

        Hp = hp;
        MaxHp = hp;
        Defense = 2.4;
        Score = 4800.0;
        Size = 23.0;
        Color = EnemyColors.Orange;
        BulletColor = pattern == SkeletonPattern.BoneSpiralBurst ? BoneGold : CrimsonScale;
        SpriteSetName = "stage3/skeleton";
        SpriteHeight = 98.0;
        AnimSpeed = 28;

        DeathClearAllOwned = true;
        DeathCancelMode = EnemyDeathCancelMode.OwnedAndRadius;
        DeathCancelRadius = 168.0;
        PowerDropCount = 6;

        ActiveTimer = Math.Max(90, stayFrames);
        ShootTimer = initialShootDelay;
        ShootInterval = pattern == SkeletonPattern.BoneSpiralBurst ? 46 : 52;
        RetreatVx = 0.0;
        RetreatVy = -0.18;
    }

    protected override void StepBehavior()
    {
        if (ManualRetreat || BehaviorPhase == Stage3Phase.Retreat)
        {
            Vx += RetreatVx;
            Vy += RetreatVy;
            X += Vx;
            Y += Vy;
            return;
        }

        if (BehaviorPhase == Stage3Phase.Enter)
        {
            double t = EaseOutCubic(Age / (double)EnterFrames);
            Y = Lerp(_startY, _anchorY, t);
            if (Age >= EnterFrames)
            {
                Y = _anchorY;
                BehaviorPhase = Stage3Phase.Active;
            }
            return;
        }

        Y += Math.Sin(Age * 0.03) * 0.22;
    }

    protected override void OnShoot(BulletManager manager, double playerX, double playerY, int shotIndex)
    {
        if (_pattern == SkeletonPattern.BoneSpiralBurst)
        {
            const int arms = 12;
            int dir = _burstGroup % 2 == 0 ? 1 : -1;
            BulletColor color = _burstGroup % 2 == 0 ? BoneGold : CrimsonScale;
            double speed = 1.55 + _burstStep * 0.40;
            double stepOffset = _phaseOffset + _burstStep * dir * 0.08;
            for (int arm = 0; arm < arms; arm++)
            {
                double angle = stepOffset + arm * Math.Tau / arms;
                BulletEntity scale = BulletEntity.CreateAngle(
                    X, Y, angle, speed, BulletKind.Scale, 2.4, color, lifetime: 540);
                scale.TurnRate = dir * 0.005;
                scale.TurnFrames = 32;
                EmitBullet(manager, scale);
            }

            if (_burstStep < 3)
            {
                _burstStep++;
                ShootTimer = 6;
            }
            else
            {
                _burstStep = 0;
                _burstGroup++;
                _phaseOffset += dir * 0.24;
                ShootTimer = 46;
            }
            return;
        }

        const int orbs = 10;
        double step = Math.Tau / orbs;
        bool secondStep = _burstStep == 1;
        BulletColor orbColor = (_burstGroup + _burstStep) % 2 == 0 ? CrimsonScale : CyanOrb;
        double ringOffset = _phaseOffset + (secondStep ? step * 0.5 : 0.0);
        double ringSpeed = secondStep ? 1.95 : 1.58;
        for (int i = 0; i < orbs; i++)
        {
            EmitBullet(manager, BulletEntity.CreateAngle(
                X, Y, ringOffset + i * step, ringSpeed, BulletKind.Big, 4.2, orbColor, lifetime: 560));
        }

        if (_burstStep == 0)
        {
            _burstStep = 1;
            ShootTimer = 8;
        }
        else
        {
            _burstStep = 0;
            _burstGroup++;
            _phaseOffset += Math.Tau / 20.0;
            ShootTimer = 52;
        }
    }
}
